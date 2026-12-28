#!/usr/bin/env bash
# Writes the token of the Telegram bot which sends messages to players into the .env file next to docker-compose.yml.
#
# Create the bot before: open @BotFather in Telegram, send /newbot and answer the questions. It has to be a new
# bot, not the one which already writes to the staff. This script asks for the token, which it never shows, and saves
# it only when Telegram knows the bot. The game server reads it when its container is created again:
# docker compose up -d openmu-startup
#
# Usage: set-telegram.sh <address of the website> [path of the .env file]
# e.g.   set-telegram.sh https://example.com
set -u -o pipefail
LC_ALL=C

[ "$#" -ge 1 ] || { sed -n '9,10s/^# //p' "$0" >&2; exit 2; }
SITE_URL="${1%/}"
ENV_FILE="${2:-$HOME/openmu/deploy/oldmu/.env}"
API_URL="${TELEGRAM_API_URL:-https://api.telegram.org}"

fail() {
  echo "Not saved: $1" >&2
  exit 1
}

[ -w "$ENV_FILE" ] || fail "$ENV_FILE can't be written."
case "$SITE_URL" in
  https://*[!\!-~]* | *\'* | *\"* | *\\*) fail "the address of the website has a sign which isn't possible." ;;
  https://?*) ;;
  *) fail "the address of the website has to begin with https://" ;;
esac
read -rsp "Token of the new bot from @BotFather (it isn't shown): " token || fail "no input."
echo
# Copied text often has spaces or invisible signs around it.
token="${token//[!\!-~]/}"
[[ "$token" =~ ^[0-9]+:[A-Za-z0-9_-]{30,}$ ]] || fail "this isn't a token. It looks like 123456789:AbC... and is in the message of @BotFather."
if grep -v '^PLAYER_TELEGRAM_BOT_TOKEN=' "$ENV_FILE" | grep -qF -- "$token"; then
  fail "another part of the server uses this bot already. Create a new one with /newbot."
fi

# The token goes through the standard input, so it isn't in the list of processes.
answer="$(printf 'url = "%s/bot%s/getMe"\n' "$API_URL" "$token" | curl --config - --silent --max-time 20)" \
  || fail "Telegram can't be reached."
name="$(sed -n 's/.*"username" *: *"\([A-Za-z0-9_]*\)".*/\1/p' <<< "$answer")"
[ -n "$name" ] || fail "Telegram doesn't know this token. Copy it again from the message of @BotFather."

# The new file replaces the old one in one step, and like the old one, only its owner can read it.
umask 077
temporary="$(mktemp "$ENV_FILE.XXXXXX")" || fail "no temporary file next to $ENV_FILE."
trap 'rm -f "$temporary"' EXIT
{
  grep -vE '^(PLAYER_TELEGRAM_BOT_TOKEN|SITE_URL)=' "$ENV_FILE"
  printf "%s='%s'\n" PLAYER_TELEGRAM_BOT_TOKEN "$token" SITE_URL "$SITE_URL"
} > "$temporary" || fail "the temporary file can't be written."
mv "$temporary" "$ENV_FILE" || fail "$ENV_FILE can't be replaced."

echo "Saved: the bot is @$name. It answers players after the next start of the game server."
