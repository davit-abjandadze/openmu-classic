#!/usr/bin/env bash
set -euo pipefail

OPS_DIR="/home/admini/ops"
# shellcheck source=/dev/null
set -a
source "$OPS_DIR/ops.env"
set +a

TMPDIR=$(mktemp -d /tmp/offsite-backup.XXXXXX)
trap 'rm -rf "$TMPDIR"' EXIT

tg_msg() {
  curl -fsS -m 20 -X POST "https://api.telegram.org/bot${TELEGRAM_BOT_TOKEN}/sendMessage" \
    -d "chat_id=${TELEGRAM_CHAT_ID}" \
    -d "parse_mode=HTML" \
    --data-urlencode "text=$1" >/dev/null || true
}

EVOTE_DUMP=$(ls -t /home/admini/Referendum/backups/evote-*.dump 2>/dev/null | head -n1 || true)
OPENMU_DUMP=$(ls -t /home/admini/openmu/deploy/oldmu/backups/openmu-*.dump 2>/dev/null | head -n1 || true)

if [ -z "$EVOTE_DUMP" ] || [ -z "$OPENMU_DUMP" ]; then
  tg_msg "⚠️ <b>Off-site Backup FAILED</b>
Missing dump file!
eVote: ${EVOTE_DUMP:-NONE}
OpenMU: ${OPENMU_DUMP:-NONE}"
  exit 1
fi

STAMP=$(date -u +%Y%m%d-%H%M)
STAGE="$TMPDIR/backup-$STAMP"
mkdir -p "$STAGE/db" "$STAGE/configs"

cp "$EVOTE_DUMP" "$STAGE/db/"
cp "$OPENMU_DUMP" "$STAGE/db/"

# The Olympiad (heroes, rankings, handed out rewards) is kept in files; the oldmu-backup container archives them next to the dumps.
OLYMPIAD_ARCHIVE=$(ls -t /home/admini/openmu/deploy/oldmu/backups/olympiad-*.tgz 2>/dev/null | head -n1 || true)
if [ -n "$OLYMPIAD_ARCHIVE" ]; then
  cp "$OLYMPIAD_ARCHIVE" "$STAGE/db/"
fi

# The website data (donation orders and settings, registrations, keys) is a docker volume which the database dumps don't contain.
# The photos and videos of the support chats stay out: a single video would make the archive too large for Telegram.
# A failure here doesn't stop the backup of the databases; the caption tells it.
WEBSITE_ARCHIVE="$STAGE/db/website-data-$STAMP.tgz"
if docker run --rm --network none -v oldmu_website-data:/d:ro alpine tar czf - -C /d --exclude=support-files . > "$WEBSITE_ARCHIVE" && [ -s "$WEBSITE_ARCHIVE" ]; then
  WEBSITE_LINE="• OldMu website data: $(basename "$WEBSITE_ARCHIVE") ($(du -h "$WEBSITE_ARCHIVE" | awk '{print $1}'))"
else
  rm -f "$WEBSITE_ARCHIVE"
  WEBSITE_LINE="⚠️ OldMu website data: archive FAILED"
fi

if [ -n "$OLYMPIAD_ARCHIVE" ]; then
  OLYMPIAD_LINE="• OldMu Olympiad: $(basename "$OLYMPIAD_ARCHIVE")"
else
  OLYMPIAD_LINE="⚠️ OldMu Olympiad: no archive"
fi

# Include key non-secret infrastructure configs for fast disaster recovery
cp /home/admini/Referendum/docker-compose.yml "$STAGE/configs/evote-docker-compose.yml" 2>/dev/null || true
cp /home/admini/Referendum/nginx/default.conf "$STAGE/configs/evote-nginx.conf" 2>/dev/null || true
cp /home/admini/openmu/deploy/oldmu/docker-compose.yml "$STAGE/configs/oldmu-docker-compose.yml" 2>/dev/null || true
cp /etc/sysctl.d/99-server-tuning.conf "$STAGE/configs/99-server-tuning.conf" 2>/dev/null || true
cp /usr/local/sbin/docker-user-firewall.sh "$STAGE/configs/docker-user-firewall.sh" 2>/dev/null || true

TAR_FILE="$TMPDIR/homeserver-backup-${STAMP}.tar.gz"
ENC_FILE="$TMPDIR/homeserver-backup-${STAMP}.tar.gz.enc"

tar -czf "$TAR_FILE" -C "$TMPDIR" "backup-$STAMP"
openssl enc -aes-256-cbc -pbkdf2 -iter 100000 -salt -in "$TAR_FILE" -out "$ENC_FILE" -pass env:BACKUP_ENC_KEY

# Self-verify decryption integrity before uploading
openssl enc -d -aes-256-cbc -pbkdf2 -iter 100000 -in "$ENC_FILE" -pass env:BACKUP_ENC_KEY | tar -tzf - >/dev/null

SIZE_BYTES=$(stat -c %s "$ENC_FILE")
SIZE_HUMAN=$(du -h "$ENC_FILE" | awk '{print $1}')
EVOTE_SIZE=$(du -h "$EVOTE_DUMP" | awk '{print $1}')
OPENMU_SIZE=$(du -h "$OPENMU_DUMP" | awk '{print $1}')
SHA256=$(sha256sum "$ENC_FILE" | awk '{print substr($1,1,16)}')
DISK_USE=$(df -h / | awk 'NR==2 {print $5 " (" $4 " free)"}')

# Telegram Bot API limit is 50 MB
if [ "$SIZE_BYTES" -gt 49000000 ]; then
  tg_msg "⚠️ <b>Off-site Backup WARNING</b>
Archive too large for Telegram (${SIZE_HUMAN}). Please migrate to Cloudflare R2 / Google Drive."
  exit 1
fi

CAPTION="🔐 <b>Home-Server Encrypted Backup</b>
📅 ${STAMP} UTC
📦 Archive: ${SIZE_HUMAN} (SHA256: <code>${SHA256}</code>)
• eVote DB: $(basename "$EVOTE_DUMP") (${EVOTE_SIZE})
• OpenMU DB: $(basename "$OPENMU_DUMP") (${OPENMU_SIZE})
${OLYMPIAD_LINE}
${WEBSITE_LINE}
• + Infra configs (compose, nginx, sysctl, firewall)
💾 SSD: ${DISK_USE}"

if curl -fsS -m 60 -X POST "https://api.telegram.org/bot${TELEGRAM_BOT_TOKEN}/sendDocument" \
  -F "chat_id=${TELEGRAM_CHAT_ID}" \
  -F "document=@${ENC_FILE}" \
  -F "parse_mode=HTML" \
  -F "caption=${CAPTION}" >/dev/null; then
  echo "$(date -Is) OK uploaded $(basename "$ENC_FILE") (${SIZE_HUMAN}) sha256=${SHA256}"
else
  tg_msg "🔴 <b>Off-site Backup FAILED</b>
Telegram upload failed for ${STAMP}."
  exit 1
fi
