#!/bin/sh
# Keeps the DNS record play.evote.ge (A, not proxied) on the current public IP of this machine.
# The game server resolves PUBLIC_HOST only when it starts, so it is restarted after a change.
# Token: Cloudflare API token with Zone / DNS / Edit for evote.ge, in ./cloudflare-token (mode 600).
set -eu
dir=$(cd "$(dirname "$0")" && pwd)
zone_name=evote.ge
record_name=play.evote.ge
log="$dir/ddns.log"
token=$(cat "$dir/cloudflare-token")
api=https://api.cloudflare.com/client/v4

say() { echo "$(date -u +%FT%TZ) $*" >> "$log"; }
cf() { curl -sS -m 20 -H "Authorization: Bearer $token" -H "Content-Type: application/json" "$@"; }
json() { python3 -c "import json,sys; d=json.load(sys.stdin); r=d.get('result') or []; r=r if isinstance(r,list) else [r]; print(r[0].get('$1','') if r else '')"; }

ip=$(curl -sS -m 10 https://1.1.1.1/cdn-cgi/trace | sed -n 's/^ip=//p')
case "$ip" in
  *[!0-9.]*|'') say "no IPv4 from trace: '$ip'"; exit 1 ;;
esac

zone_id=$(cf "$api/zones?name=$zone_name" | json id)
[ -n "$zone_id" ] || { say "zone $zone_name not found (token?)"; exit 1; }

record=$(cf "$api/zones/$zone_id/dns_records?type=A&name=$record_name")
record_id=$(echo "$record" | json id)
current=$(echo "$record" | json content)

body="{\"type\":\"A\",\"name\":\"$record_name\",\"content\":\"$ip\",\"ttl\":60,\"proxied\":false,\"comment\":\"Old MU game server, updated by ~/openmu/ddns\"}"
if [ -z "$record_id" ]; then
  cf -X POST "$api/zones/$zone_id/dns_records" --data "$body" | grep -q '"success":true' \
    && say "created $record_name -> $ip" || { say "create failed"; exit 1; }
elif [ "$current" != "$ip" ]; then
  cf -X PATCH "$api/zones/$zone_id/dns_records/$record_id" --data "$body" | grep -q '"success":true' \
    && say "updated $record_name $current -> $ip" || { say "update failed"; exit 1; }
  # Let the record propagate (ttl 60), then make the game server announce the new address.
  sleep 90
  docker restart oldmu-server >/dev/null && say "restarted oldmu-server"
fi
