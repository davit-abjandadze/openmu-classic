#!/usr/bin/env bash
# Writes the access to the mail service, for the letters to players, into the .env file next to docker-compose.yml.
#
# It asks for the SMTP login and the SMTP key, which it never shows, and sends a letter with them to an address
# of yours. Only when the mail service accepts that letter, the access is saved. The game server reads it when its
# container is created again: docker compose up -d openmu-startup
#
# Usage: set-mail.sh <SMTP host> <sender address> <address of the website> [path of the .env file]
# e.g.   set-mail.sh smtp.example.com noreply@example.com https://example.com
set -u -o pipefail
LC_ALL=C

[ "$#" -ge 3 ] || { sed -n '8,9s/^# //p' "$0" >&2; exit 2; }
HOST="$1"
FROM="$2"
SITE_URL="${3%/}"
ENV_FILE="${4:-$HOME/openmu/deploy/oldmu/.env}"
PORT="${MAIL_PORT:-587}"

fail() {
  echo "Not saved: $1" >&2
  exit 1
}

# Within single quotes, docker compose takes everything else as it is, also $ and #.
check() {
  case "$2" in
    "" | *[!\!-~]* | *\'* | *\"* | *\\*) fail "the $1 is empty or has a space, a quote or another sign which isn't possible." ;;
  esac
}

[ -w "$ENV_FILE" ] || fail "$ENV_FILE can't be written."
read -rp "Your own address for the test letter: " recipient || fail "no input."
read -rp "SMTP login: " login || fail "no input."
read -rsp "SMTP key (it isn't shown): " key || fail "no input."
echo
# Copied text often has spaces or invisible signs around it. None of the three can contain them.
recipient="${recipient//[!\!-~]/}"
login="${login//[!\!-~]/}"
key="${key//[!\!-~]/}"
check "SMTP host" "$HOST"
check "sender address" "$FROM"
check "address of the website" "$SITE_URL"
check "SMTP login" "$login"
check "SMTP key" "$key"
check "address for the test letter" "$recipient"

echo "Sending the test letter to $recipient..."
umask 077
letter="$(mktemp)" || fail "no temporary file."
temporary=""
trap 'rm -f "$letter" "$temporary"' EXIT
{
  printf 'From: <%s>\r\nTo: <%s>\r\nSubject: Test letter of the game server\r\nDate: %s\r\n' "$FROM" "$recipient" "$(date -R)"
  printf 'MIME-Version: 1.0\r\nContent-Type: text/plain; charset=utf-8\r\n\r\nThe letters to players work.\r\n%s\r\n' "$SITE_URL"
} > "$letter"
# The login and the key go through the standard input, so they aren't in the list of processes.
printf 'user = "%s:%s"\n' "$login" "$key" | curl --config - --silent --show-error --max-time 40 --ssl-reqd \
  --url "smtp://$HOST:$PORT" --mail-from "$FROM" --mail-rcpt "$recipient" --upload-file "$letter" \
  || fail "the mail service didn't take the test letter, see the line above."

# The new file replaces the old one in one step, and like the old one, only its owner can read it.
temporary="$(mktemp "$ENV_FILE.XXXXXX")" || fail "no temporary file next to $ENV_FILE."
{
  grep -vE '^(MAIL_HOST|MAIL_PORT|MAIL_USER|MAIL_PASSWORD|MAIL_FROM|SITE_URL)=' "$ENV_FILE"
  printf "%s='%s'\n" MAIL_HOST "$HOST" MAIL_PORT "$PORT" MAIL_USER "$login" MAIL_PASSWORD "$key" MAIL_FROM "$FROM" SITE_URL "$SITE_URL"
} > "$temporary" || fail "the temporary file can't be written."
mv "$temporary" "$ENV_FILE" || fail "$ENV_FILE can't be replaced."

echo "Saved. Look whether the test letter arrived, also in the spam folder."
