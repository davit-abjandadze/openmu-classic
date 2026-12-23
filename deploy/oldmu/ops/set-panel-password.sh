#!/usr/bin/env bash
# Changes the password of the admin panel's user in the .env file next to docker-compose.yml.
#
# It asks for the new password twice and never shows it. The panel reads the password when its container
# is created, so the new one works after the next restart (admin panel: Servers → Server restart).
#
# Usage: set-panel-password.sh [path of the .env file]
set -u -o pipefail

ENV_FILE="${1:-$HOME/openmu/deploy/oldmu/.env}"
KEY=OPENMU_ADMIN_PASSWORD
MINIMUM_LENGTH=12

fail() {
  echo "Not changed: $1" >&2
  exit 1
}

[ -w "$ENV_FILE" ] || fail "$ENV_FILE can't be written."
[ "$(grep -c "^$KEY=" "$ENV_FILE")" = 1 ] || fail "$ENV_FILE has no line, or more than one, with $KEY."

read -rsp "New password of the admin panel (at least $MINIMUM_LENGTH characters): " password || fail "no input."
echo
read -rsp "The same password again: " repeated || fail "no input."
echo

[ "$password" = "$repeated" ] || fail "the two passwords are different."
[ "${#password}" -ge "$MINIMUM_LENGTH" ] || fail "it is shorter than $MINIMUM_LENGTH characters."
# Within single quotes, docker compose takes everything else as it is, also $ and #.
LC_ALL=C
case "$password" in
  *[!\!-~]* | *\'* | *\\*) fail "use only English letters, digits and signs, without spaces, ' and \\." ;;
esac

# The new file replaces the old one in one step, and like the old one, only its owner can read it.
umask 077
temporary="$(mktemp "$ENV_FILE.XXXXXX")" || fail "no temporary file next to $ENV_FILE."
trap 'rm -f "$temporary"' EXIT
while IFS= read -r line || [ -n "$line" ]; do
  case "$line" in
    "$KEY="*) printf "%s='%s'\n" "$KEY" "$password" ;;
    *) printf '%s\n' "$line" ;;
  esac
done < "$ENV_FILE" > "$temporary" || fail "the temporary file can't be written."
mv "$temporary" "$ENV_FILE" || fail "$ENV_FILE can't be replaced."

echo "Saved. The new password works after the next restart of the server (admin panel: Servers → Server restart)."
