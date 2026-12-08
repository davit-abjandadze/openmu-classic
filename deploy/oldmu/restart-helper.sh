#!/usr/bin/env bash
# Carries out the restart which an administrator announced in the admin panel (Servers → Server restart).
#
# When its countdown is over, the panel writes control/restart-request. This helper looks for it every
# 5 seconds, takes it away, backs up the database and recreates the server container with the newest
# oldmu-server image. When it can't, it writes the reason into control/restart-failed, which the panel
# shows to the admin and announces to the players as a postponed restart.
#
# cron starts it every minute (see README.md); a lock keeps a second instance from running.
set -u -o pipefail

COMPOSE_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CONTROL_DIR="${RESTART_CONTROL_DIR:-$COMPOSE_DIR/control}"
BACKUP_DIR="${RESTART_BACKUP_DIR:-$COMPOSE_DIR/restart-backups}"
KEEP_BACKUPS="${RESTART_KEEP_BACKUPS:-20}"
NOTIFY_ENV="${RESTART_NOTIFY_ENV:-$HOME/ops/ops.env}"
# With 1, everything but the restart itself runs, and the panel gets "dry run" as the reason.
DRY_RUN="${RESTART_DRY_RUN:-0}"
SERVICE=openmu-startup
CONTAINER=oldmu-server
DATABASE_CONTAINER=oldmu-database
READY_MARKER="Client Listener started, Port 44406"
# A request which waited longer was never picked up in time; the panel has called it off already.
MAX_REQUEST_AGE=120
START_TIMEOUT=300

REQUEST="$CONTROL_DIR/restart-request"
PROCESSING="$CONTROL_DIR/restart-processing"
FAILED="$CONTROL_DIR/restart-failed"

log() {
  echo "$(date -u +%FT%TZ) $*"
}

# Sends a Telegram message with the bot of the server's monitoring, if it is configured.
notify() {
  [ -f "$NOTIFY_ENV" ] || return 0
  (
    set -a
    # shellcheck source=/dev/null
    . "$NOTIFY_ENV"
    set +a
    if [ -n "${TELEGRAM_BOT_TOKEN:-}" ] && [ -n "${TELEGRAM_CHAT_ID:-}" ]; then
      curl -fsS -m 15 -X POST "https://api.telegram.org/bot${TELEGRAM_BOT_TOKEN}/sendMessage" \
        -d "chat_id=${TELEGRAM_CHAT_ID}" --data-urlencode "text=$1" >/dev/null
    fi
  ) || log "The Telegram message couldn't be sent."
}

# Reports a restart which didn't happen. The panel still runs then, reads the reason and announces it.
refuse() {
  log "Not restarted: $1"
  echo "$1" > "$FAILED"
  rm -f "$PROCESSING"
  notify "OldMu: the server was NOT restarted. $1"
}

handle_request() {
  # Taking the file away tells the panel that the host has the request.
  mv "$REQUEST" "$PROCESSING" 2>/dev/null || return 0
  local age=$(( $(date +%s) - $(stat -c %Y "$PROCESSING") ))
  log "Restart request $(head -c 300 "$PROCESSING"), ${age}s old."
  if [ "$age" -gt "$MAX_REQUEST_AGE" ]; then
    log "Ignored, because it's older than ${MAX_REQUEST_AGE}s."
    rm -f "$PROCESSING"
    return 0
  fi

  # "config --images" lists the images of the dependencies too, so the service is picked from the whole configuration.
  local image
  image=$(cd "$COMPOSE_DIR" && docker compose config --format json 2>/dev/null \
    | python3 -c 'import json, sys; print(json.load(sys.stdin)["services"][sys.argv[1]]["image"])' "$SERVICE" 2>/dev/null)
  if [ -z "$image" ] || ! docker image inspect "$image" >/dev/null 2>&1; then
    refuse "The image of the server (${image:-unknown}) doesn't exist."
    return 0
  fi

  mkdir -p "$BACKUP_DIR"
  local dump
  dump="$BACKUP_DIR/before-restart-$(date -u +%Y%m%d-%H%M%S).dump"
  # shellcheck disable=SC2016 # The variable belongs to the database container.
  if ! docker exec "$DATABASE_CONTAINER" sh -c 'pg_dump -U "$POSTGRES_USER" -Fc openmu' > "$dump.part"; then
    rm -f "$dump.part"
    refuse "The backup of the database failed."
    return 0
  fi

  mv "$dump.part" "$dump"
  log "Backed up the database to $dump."
  ls -1t "$BACKUP_DIR"/before-restart-*.dump 2>/dev/null | tail -n +"$((KEEP_BACKUPS + 1))" | xargs -r rm -f

  local old_image new_image
  old_image=$(docker inspect -f '{{.Image}}' "$CONTAINER" 2>/dev/null || true)
  new_image=$(docker image inspect -f '{{.Id}}' "$image")
  if [ "$DRY_RUN" = "1" ]; then
    refuse "Dry run: $CONTAINER would be recreated with $image (${new_image:7:12}, running ${old_image:7:12})."
    return 0
  fi

  if [ -n "$old_image" ] && [ "$old_image" != "$new_image" ]; then
    # The image which ran before, to go back to with OLDMU_TAG=previous.
    docker tag "$old_image" oldmu-server:previous
    log "Tagged the image which ran so far ($old_image) as oldmu-server:previous."
  fi

  log "Recreating $CONTAINER with $image ($new_image)."
  # The server saves the online players when it gets stopped (stop_grace_period in docker-compose.yml).
  if ! (cd "$COMPOSE_DIR" && docker compose up -d --no-deps --force-recreate "$SERVICE"); then
    refuse "docker compose couldn't recreate the server."
    return 0
  fi

  rm -f "$PROCESSING"
  local waited=0
  while [ "$waited" -lt "$START_TIMEOUT" ]; do
    sleep 5
    waited=$((waited + 5))
    if [ "$(docker inspect -f '{{.State.Running}}' "$CONTAINER" 2>/dev/null)" != "true" ]; then
      break
    fi

    if docker logs "$CONTAINER" 2>&1 | grep -qF "$READY_MARKER"; then
      log "The server is back after ${waited}s."
      notify "OldMu: the server restarted and is online again after ${waited}s (image ${new_image:7:12}). Backup: $(basename "$dump")"
      return 0
    fi
  done

  log "The server didn't come back. Check: docker logs $CONTAINER"
  notify "OldMu: the server was restarted, but it isn't online after ${waited}s. Check: docker logs $CONTAINER"
}

mkdir -p "$CONTROL_DIR"
exec 9> "${XDG_RUNTIME_DIR:-/tmp}/oldmu-restart-helper.lock"
flock -n 9 || exit 0

# cron starts this every minute; checking every 5 seconds makes the restart follow the countdown closely.
# It has to end before the next start: a run which still holds the lock then makes the next one exit
# right away, which would leave every second minute without a helper.
deadline=$(( $(date +%s) + 55 ))
while [ "$(date +%s)" -lt "$deadline" ]; do
  if [ -f "$REQUEST" ]; then
    handle_request
  fi

  sleep 5
done
