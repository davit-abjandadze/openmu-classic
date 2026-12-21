#!/usr/bin/env bash
set -euo pipefail

OPS_DIR="/home/admini/ops"
STATE_DIR="$OPS_DIR/state"
# shellcheck source=/dev/null
set -a
source "$OPS_DIR/ops.env"
set +a

tg_msg() {
  curl -fsS -m 15 -X POST "https://api.telegram.org/bot${TELEGRAM_BOT_TOKEN}/sendMessage" \
    -d "chat_id=${TELEGRAM_CHAT_ID}" \
    -d "parse_mode=HTML" \
    --data-urlencode "text=$1" >/dev/null || true
}

# Deduplicated state tracker: alerts once on DOWN, once on RECOVERED
CRITICAL_FAIL=0
report_check() {
  local key="$1"
  local ok="$2"
  local fail_msg="$3"
  local ok_msg="$4"
  local state_file="$STATE_DIR/${key}.state"
  local prev="OK"
  [ -f "$state_file" ] && prev=$(cat "$state_file")

  if [ "$ok" = "0" ]; then
    CRITICAL_FAIL=1
    if [ "$prev" != "FAIL" ]; then
      echo "FAIL" > "$state_file"
      tg_msg "🔴 <b>ALERT [${key}]</b>
${fail_msg}"
    fi
  else
    if [ "$prev" = "FAIL" ]; then
      echo "OK" > "$state_file"
      tg_msg "🟢 <b>RECOVERED [${key}]</b>
${ok_msg}"
    else
      echo "OK" > "$state_file"
    fi
  fi
}

# 1. Check required Docker containers
REQUIRED_CONTAINERS=(
  evote-db-1 evote-api-1 evote-web-1 evote-nginx-1 evote-cloudflared-1
  oldmu-database oldmu-server oldmu-website oldmu-backup
)
DOWN_CONTAINERS=""
for c in "${REQUIRED_CONTAINERS[@]}"; do
  status=$(docker inspect -f '{{.State.Running}}|{{if .State.Health}}{{.State.Health.Status}}{{else}}none{{end}}' "$c" 2>/dev/null || echo "missing|none")
  running="${status%%|*}"
  health="${status##*|}"
  if [ "$running" != "true" ] || [ "$health" = "unhealthy" ]; then
    DOWN_CONTAINERS="${DOWN_CONTAINERS} ${c}(${status})"
  fi
done
if [ -n "$DOWN_CONTAINERS" ]; then
  report_check "docker" 0 "Probl. containers:${DOWN_CONTAINERS}" "All containers running & healthy."
else
  report_check "docker" 1 "" "All containers running & healthy."
fi

# 2. Check Public HTTPS Endpoints (via Cloudflare)
check_http() {
  local key="$1"
  local url="$2"
  local code
  code=$(curl -s -o /dev/null -w '%{http_code}' -m 12 "$url" || echo "000")
  if [ "$code" != "000" ] && [ "$code" -lt 500 ]; then
    report_check "$key" 1 "" "${url} is back online (HTTP ${code})."
  else
    # Retry once after 3 seconds to avoid transient blips
    sleep 3
    code=$(curl -s -o /dev/null -w '%{http_code}' -m 12 "$url" || echo "000")
    if [ "$code" != "000" ] && [ "$code" -lt 500 ]; then
      report_check "$key" 1 "" "${url} is back online (HTTP ${code})."
    else
      report_check "$key" 0 "${url} unreachable or 5xx (HTTP ${code})" "${url} is back online."
    fi
  fi
}
check_http "web_evote" "https://evote.ge"
check_http "api_evote" "https://api.evote.ge"
check_http "web_oldmu" "https://oldmu.evote.ge"

# 3. Check OpenMU Game TCP Ports
CLOSED_PORTS=""
for p in 44405 44406 45901 45980; do
  if ! timeout 3 bash -c "echo >/dev/tcp/127.0.0.1/$p" 2>/dev/null; then
    CLOSED_PORTS="${CLOSED_PORTS} $p"
  fi
done
if [ -n "$CLOSED_PORTS" ]; then
  report_check "openmu_ports" 0 "OpenMU TCP ports closed:${CLOSED_PORTS}" "All OpenMU game ports are OPEN."
else
  report_check "openmu_ports" 1 "" "All OpenMU game ports are OPEN."
fi

# 4. Check CPU Temperature (>80C alert)
MAX_TEMP=0
for f in /sys/class/thermal/thermal_zone*/temp; do
  [ -r "$f" ] || continue
  t=$(cat "$f" 2>/dev/null || echo 0)
  t=$((t / 1000))
  [ "$t" -gt "$MAX_TEMP" ] && MAX_TEMP="$t"
done
if [ "$MAX_TEMP" -ge 80 ]; then
  report_check "cpu_temp" 0 "CPU temperature high: ${MAX_TEMP}°C (threshold 80°C)" "CPU temperature normalized: ${MAX_TEMP}°C."
else
  report_check "cpu_temp" 1 "" "CPU temperature normalized: ${MAX_TEMP}°C."
fi

# 5. Check SSD Disk Usage (>85% alert)
DISK_PCT=$(df / | awk 'NR==2 {gsub("%",""); print $5}')
if [ "$DISK_PCT" -ge 85 ]; then
  report_check "ssd_space" 0 "SSD usage high: ${DISK_PCT}% (threshold 85%)" "SSD usage normalized: ${DISK_PCT}%."
else
  report_check "ssd_space" 1 "" "SSD usage normalized: ${DISK_PCT}%."
fi

# 6. Check Available RAM (<450 MiB alert)
AVAIL_MB=$(free -m | awk '/^Mem:/ {print $7}')
if [ "$AVAIL_MB" -lt 450 ]; then
  report_check "ram_low" 0 "Low available RAM: ${AVAIL_MB} MiB (threshold 450 MiB)" "Available RAM recovered: ${AVAIL_MB} MiB."
else
  report_check "ram_low" 1 "" "Available RAM recovered: ${AVAIL_MB} MiB."
fi

# 7. Check Backup Freshness (>28 hours stale alert)
STALE_BACKUPS=""
for label_glob in "eVote:/home/admini/Referendum/backups/evote-*.dump" "OpenMU:/home/admini/openmu/deploy/oldmu/backups/openmu-*.dump"; do
  label="${label_glob%%:*}"
  glob="${label_glob#*:}"
  newest=$(ls -t $glob 2>/dev/null | head -n1 || true)
  if [ -z "$newest" ]; then
    STALE_BACKUPS="${STALE_BACKUPS} ${label}(missing)"
  else
    age_sec=$(( $(date +%s) - $(stat -c %Y "$newest") ))
    if [ "$age_sec" -gt 100800 ]; then
      STALE_BACKUPS="${STALE_BACKUPS} ${label}($((age_sec/3600))h old)"
    fi
  fi
done
if [ -n "$STALE_BACKUPS" ]; then
  report_check "backup_age" 0 "Stale/missing local DB backups:${STALE_BACKUPS}" "DB backups are fresh again."
else
  report_check "backup_age" 1 "" "DB backups are fresh again."
fi

# 8. Optional External Dead-Man's Switch (Healthchecks.io)
if [ -n "${HEALTHCHECKS_PING_URL:-}" ]; then
  if [ "$CRITICAL_FAIL" = "0" ]; then
    curl -fsS -m 10 --retry 2 "$HEALTHCHECKS_PING_URL" >/dev/null || true
  else
    curl -fsS -m 10 --retry 2 "${HEALTHCHECKS_PING_URL}/fail" >/dev/null || true
  fi
fi

# Send summary if invoked with --notify
if [ "${1:-}" = "--notify" ]; then
  tg_msg "✅ <b>Home-Server Watchdog აქტიურია</b>
• ყველა კონტეინერი (eVote + OpenMU): OK
• საჯარო საიტები (evote.ge, api, oldmu): OK
• თამაშის პორტები (44405/44406/45901/45980): OPEN
• CPU: ${MAX_TEMP}°C | SSD: ${DISK_PCT}% | Free RAM: ${AVAIL_MB} MiB
⏱ შემოწმება ყოველ 5 წუთში | 🔐 დაშიფრული ბექაფი ყოველდღე 03:45-ზე"
fi
