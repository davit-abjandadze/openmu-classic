# Old MU production deployment

Runs the Old MU server (this fork, classic Season 1 content for the Season 6
client) with Docker Compose on a single Linux server:

| Container | What it does |
|---|---|
| `oldmu-server` | The server, built from `src/Startup/Dockerfile` of this repository |
| `oldmu-website` | The public website with the registration form, port 80 (`website/OldMuSite`) |
| `oldmu-database` | PostgreSQL 18, not reachable from outside |
| `oldmu-backup` | `pg_dump` every 6 hours into `./backups`, keeps 14 days |

## First start

1. Install Docker with the compose plugin on the server and clone this
   repository on the `classic-season1` branch.
2. In this folder, copy `.env.example` to `.env` and fill it in. `PUBLIC_HOST`
   is the domain or public IP which the game client connects to. Create the
   settings file of the server from its default, as the user with the id 1000
   (the user of the server container). Without it, `docker compose up` stops
   with an error:

   ```bash
   cp ../../src/Startup/appsettings.json appsettings.json
   chmod 600 appsettings.json
   ```
3. Open the firewall for the game ports only (example for `ufw`):

   ```bash
   ufw allow 22/tcp
   ufw allow 80/tcp
   ufw allow 44405:44406/tcp
   ufw allow 45901:45906/tcp
   ufw allow 45980/tcp
   ufw enable
   ```

   Docker publishes ports past `ufw`, so the compose file itself binds the admin
   panel to `127.0.0.1` and doesn't publish the database at all.
4. Build and start:

   ```bash
   docker compose up -d --build
   docker compose logs -f openmu-startup
   ```

   An empty database is created and initialized with the classic data on the
   first start; that takes a few minutes. Unlike a development start, it gets
   no test accounts (`CREATE_TEST_ACCOUNTS`), so create the first player
   accounts in the admin panel.

## Admin panel

The admin panel listens on `127.0.0.1:8080` of the server only. Open it through
an SSH tunnel from your own computer:

```bash
ssh -L 8080:127.0.0.1:8080 user@your-server
```

and then browse to <http://localhost:8080>. Log in with `OPENMU_ADMIN_USER` /
`OPENMU_ADMIN_PASSWORD`.

To change the password, run `ops/set-panel-password.sh` on the server (`ssh -t`, so that it can ask for it).
The new one works after the next restart of the server, e.g. with *Servers → Server restart* in the panel.

### Restart button

*Servers → Server restart* announces a restart to all players (5, 3 and 1
minutes, 30 and 10 seconds before) and then restarts the whole server. Only
administrators see it. The server can't swap its own container for a newer
image, so `restart-helper.sh` on the host does the restart: the panel writes
`control/restart-request` when the countdown is over, and the helper

1. backs up the database into `restart-backups/` (keeps the newest 20),
2. tags the image which ran so far as `oldmu-server:previous`, if it changes,
3. recreates `oldmu-server` from the image of the compose file
   (`oldmu-server:latest`), which saves the online players first,
4. sends a Telegram message, if `~/ops/ops.env` has `TELEGRAM_BOT_TOKEN` and
   `TELEGRAM_CHAT_ID`.

When it can't restart the server, the panel shows the reason and tells the
players that the restart is postponed. Set it up once, as the user with the id
1000 (the user of the server container):

```bash
mkdir -p control
chmod +x restart-helper.sh
crontab -e
# * * * * * /home/<user>/openmu/deploy/oldmu/restart-helper.sh >> /home/<user>/openmu/deploy/oldmu/restart-helper.log 2>&1
```

To deploy a new version with it: build or tag the new image as
`oldmu-server:latest`, then press the button. To go back, start the old image
with `OLDMU_TAG=previous docker compose up -d openmu-startup`.

### Discord bot

*System → Discord* in the admin panel sets up the bot, see
[Discord](../../docs-website/docs/server-features/discord.md). It saves the
token of the bot into `appsettings.json` in this folder, which is mounted into
the server container, so the settings stay when the container is recreated. The
token is a password: keep the file at `chmod 600`; Git ignores it.

The mounted file replaces the one of the image. When a new version changes
`src/Startup/appsettings.json`, copy the change into it. Edit it in place: the
container doesn't see a file which was replaced by a new one until it's
recreated.

## Website and registration

The home page reads boss timers from `/api/bosses`. The active boss markers plugin
writes `bosses-<channel>.json` about every five seconds to the existing
`Olympiad/public` share. The site ignores snapshots older than 25 seconds.
If the share is mounted elsewhere, set `OLDMU_BOSS_DIRECTORY` on the game server
and `Site__BossDirectory` on the website to their respective mount paths.

The header language switch opens the same page in English or Russian. The Russian pages live
under `/ru/` and keep that language as visitors follow links within the site.

The website runs on port 80 (`WEBSITE_PORT`). Registration asks for a login, an e-mail
address and a password; it creates the account through the server's API (`POST /api/accounts`) with an API key:

1. Log in to the admin panel (`OPENMU_ADMIN_USER`, see below), open the **API keys** page
   (`/api-keys`) and create a key for the application "website" with the role **Registration**
   ("Account registration (and viewer)"). It can create accounts and read the status and the
   rankings, but not change, ban or disconnect accounts like an Operator key, so a broken website
   can't do more than that.
2. Put the key into `.env` as `WEBSITE_API_KEY`, set `DOWNLOAD_URL` (and `DISCORD_URL`), and
   restart the site: `docker compose up -d --no-deps website`. Without `--no-deps`, compose also
   recreates the game server when its part of the compose file or its image changed, and that
   disconnects the players.

Without the key the site works, but registration answers "not available right now".

Protection against mass registration, all in the website (`website/OldMuSite/appsettings.json`,
overridable with `Site__…` variables):

* the browser has to solve a proof of work first (`ProofOfWorkBits`, 21 = about a second on a
  PC); a solved check can be used once, not sooner than 3 seconds and not later than 20 minutes
  after the page got it,
* one IP address (an IPv6 /64) may create 3 accounts in a row (`AccountsPerIpInARow`) and then
  has to wait 10 minutes (`MinutesBetweenAccountsPerIp`),
* there is no limit per day and none for all visitors together. Against a flood through many
  proxies, switch them on with `AccountsPerIpPerDay` (per IP and 24 hours) and
  `AccountsPerHourTotal` (closes the registration for everybody until the hour is over),
* at most 10 form submissions per IP in 10 minutes, and a hidden field that only bots fill in.

The limits are kept in the `website-data` volume, so a restart doesn't reset them. The game
server additionally lets only 10 accounts per IP be online (the plugin "Maximum connections per IP" in the admin panel).

For HTTPS put a reverse proxy like Caddy in front, publish the site only to it
(`WEBSITE_PORT=127.0.0.1:8081`) and set `WEBSITE_BEHIND_PROXY=true`, otherwise every visitor
gets the proxy's address and shares its limits.

### Letters to players

A player confirms the e-mail address with a link, and can then set a new password on `/recover`
after forgetting the old one. The game server sends these letters, not the website: the website
never sees a link, so its API key isn't enough to take an account over.

1. Create an account at a mail service with SMTP access and verify your domain there. It tells you
   the DNS records (SPF, DKIM, DMARC) to add; without them the letters land in the spam folder.
2. Run `ops/set-mail.sh <SMTP host> <sender address> <address of the website>` on the server (`ssh -t`,
   so that it can ask for the login and the key). It sends a test letter and then writes `MAIL_HOST`,
   `MAIL_USER`, `MAIL_PASSWORD`, `MAIL_FROM` and `SITE_URL` into `.env`. The connection needs STARTTLS,
   usually on port 587 (`MAIL_PORT`); port 465 isn't supported.
3. Recreate the game server: `docker compose up -d openmu-startup`. This disconnects the players.

One address gets at most 5 letters per day, with 2 minutes between them, and the server sends at
most `MAIL_MAXIMUM_PER_DAY` (250) letters per day; set it below the limit of the mail service.
Waiting letters are only in memory, so a restart loses them, and the player asks again. The links
are valid for 3 days (address) and 1 hour (password), and none works after the password changed.
Accounts of game masters can't be recovered this way.

Without these settings the site works, but `/recover` answers that no letters can be sent.

### Messages to players in Telegram

Players can get a message when their character died, and when the server was restarted: whether the
character came back and goes on hunting, or dropped out of the game. They turn it on at `/account`;
the guide (`/guide#notifications`) explains it step by step. In Discord the same works with the
existing bot, without any setup. For Telegram:

1. In Telegram, open **@BotFather**, send `/newbot`, and answer the two questions: the name (e.g. `Old MU`)
   and the user name, which has to end with `bot`. It answers with a token. Don't use the bot which
   writes to the staff: only one program can read the messages of a bot.
2. Run `ops/set-telegram.sh <address of the website>` on the server (`ssh -t`, so that it can ask for
   the token). It asks Telegram for the name of the bot and then writes `PLAYER_TELEGRAM_BOT_TOKEN` and
   `SITE_URL` into `.env`.
3. Recreate the game server: `docker compose up -d openmu-startup`. This disconnects the players.

The characters in the game are saved every 5 seconds next to the Olympiad data (`characters-in-game-*.json`), so the
messages about a restart come from the second restart on. Without a token, `/account` doesn't show Telegram.

## Updating

On the classic server, Triple Shot costs 5 mana with regular or upgraded arrows.
Infinity Arrow adds 10 mana per cast while the buff is active. The MU Helper
can fire with exactly the required mana.

```bash
git pull
docker compose up -d --build
```

Mandatory data updates are applied automatically at the start. Take a backup
first (see below) — a failed update can't be undone otherwise.

## Backups

Every 6 hours, dumps land in `./backups` as `openmu-<utc time>.dump`, next to an archive of the
Olympiad files (volume `oldmu_olympiad`: heroes, rankings, handed out rewards) as
`olympiad-<utc time>.tgz`. Backups older than `BACKUP_KEEP_DAYS` (14) are deleted, but the
`BACKUP_KEEP_MIN` (28) newest always stay. Copy them to another machine regularly — a backup on
the same disk doesn't help when the server is lost.

An Olympiad archive is restored with the server stopped, e.g.
`docker run --rm -i -v oldmu_olympiad:/d alpine tar xzf - -C /d < olympiad-<time>.tgz`.

Take one right now:

```bash
docker compose exec backup sh -c 'pg_dump -Fc -d openmu -f /backups/openmu-manual.dump'
```

Restore one (stops the server, replaces the whole database):

```bash
docker compose stop openmu-startup
docker compose exec backup sh -c 'dropdb --force openmu && createdb openmu && pg_restore -d openmu /backups/openmu-<time>.dump'
docker compose start openmu-startup
```

A dump doesn't contain the login roles of the database. When you restore it into a **new**
PostgreSQL (e.g. after losing the server), create them first, otherwise the server can't connect:

```sql
create role config  with login password 'config';
create role account with login password 'account';
create role friend  with login password 'friend';
create role guild   with login password 'guild';
```

### A copy on a Windows PC

`Pull-OldMuBackups.ps1` copies the dumps which aren't copied yet and an archive of the website data
(volume `oldmu_website-data`: donation orders and settings, registrations, keys — the backup container
doesn't save it) over SSH to a folder of a Windows PC, `D:\OldMuBackups` by default, and deletes copies
older than 60 days. Each run writes a line into `backup.log` there.

To run it four times a day (30 minutes after the server backups, while you're logged on, without a
window), register the scheduled task once from this folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\Register-OldMuBackupTask.ps1
```

Remove it with `Unregister-ScheduledTask -TaskName 'Old MU backup to D'`. The website data archive is
restored by extracting it into the volume, e.g.
`docker run --rm -i -v oldmu_website-data:/d alpine tar xzf - -C /d < website-data-<time>.tgz`.
The script also copies the Olympiad archives into `D:\OldMuBackups\olympiad`.

### Monitoring and off-site backup

[`ops/`](ops) holds copies of the files which exist only on the server. Two scripts run from `~/ops` (they also watch and
back up the eVote project on the same machine):

* `watchdog.sh` (cron every 5 minutes) checks the containers, the public websites, the game ports,
  the disk and the age of the newest dumps, and sends a Telegram message when something fails and
  when it's fine again.
* `offsite-backup.sh` (cron daily at 03:45) packs the newest dumps, the newest Olympiad archive, an
  archive of the website data and some infrastructure configs, encrypts them with AES-256 and sends
  them to the Telegram chat.

Both read `TELEGRAM_BOT_TOKEN`, `TELEGRAM_CHAT_ID`, `BACKUP_ENC_KEY` and optionally
`HEALTHCHECKS_PING_URL` from `~/ops/ops.env` (mode 600), which is never committed. The server's copies
are the ones which run: after changing a script here, copy it to `~/ops` and check it with `bash -n`.

```cron
*/5 * * * * /home/admini/ops/watchdog.sh >> /home/admini/ops/logs/watchdog.log 2>&1
45 3 * * * /home/admini/ops/offsite-backup.sh >> /home/admini/ops/logs/backup.log 2>&1
```

Two more files belong to the home server:

* `play-ddns.sh` (cron every 5 minutes, in `~/openmu/ddns`) keeps the DNS record of the game on the current public
  address of the server, and restarts the game server after a change, because it resolves `PUBLIC_HOST` only at the
  start. It reads the Cloudflare token from the file `cloudflare-token` beside it (mode 600), which is never committed.
* `docker-compose.override.yml` (beside `docker-compose.yml`) mounts the client ZIP and the update feed of the launcher
  into the website.

```cron
*/5 * * * * /home/admini/openmu/ddns/play-ddns.sh >/dev/null 2>&1
```

An off-site archive is decrypted with
`openssl enc -d -aes-256-cbc -pbkdf2 -iter 100000 -in homeserver-backup-<time>.tar.gz.enc -pass env:BACKUP_ENC_KEY | tar xzf -`.

## Launcher

Set `Host` in the launcher's `launcher.json` to `PUBLIC_HOST` and keep
`Port` 44406.

### Publishing a client patch

The launcher checks the signed feed every time it opens. **Start** works only
after that check succeeded, so an unreachable feed keeps players out of the game
until it is back. While a game window is open, the launcher only compares the
client with the feed: if nothing changed, **Start** opens another window; if an
update is waiting, the player has to close the game and press **Update**. The feed is at `/updates/manifest.json` on
`WebsiteUrl`. On the home server, the website mounts `~/openmu/updates` at
`/app/wwwroot/updates`. Put changed distribution files in a ZIP with names
relative to `OldMu/Client/` (for example `OldMu/Client/Data/Interface/example.OZJ`).
From `~/openmu`, run one publication at a time:

```sh
python3 publish-client-update.py patch.zip updates update-signing.pem
```

The publisher retains earlier entries so players can skip releases. It writes
content-addressed downloads first and replaces the signed manifest last.
Back up the private signing key separately from the web directory. The matching
public key is embedded in the launcher. Include the same files in the full
client ZIP when refreshing the download for new players.

### Publishing an Android release

The Android app (`android/` of the client) reads the same feed at every start. Client
patches from `publish-client-update.py` reach it as they reach the launcher: it installs
the `Data/`, `fonts/` and `shaders/` files of `manifest.json` and skips the rest (for
example `Main.exe`). It also reads the signed `/updates/android-release.json`: a higher
`versionCode` is downloaded and offered to Android's installer, which asks the player
once; the release's game data archive is what a new installation downloads on its first
start. Only the Android-only files (the touch controls) come with the APK.

Every APK must be signed with the same Android release key (`oldmu.signing` in the
client's `android/local.properties`); installed apps refuse an update signed with
another. Back that key up as you back up `update-signing.pem`. Raise `versionCode` and
`versionName` in `android/app/build.gradle`, build with `gradlew assembleRelease`, copy
the APK to the home server and run from `~/openmu`:

```sh
python3 publish-android-update.py app-release.apk updates update-signing.pem
```

The first release, and any release whose game data changed in a way patches don't
cover, adds `--data game-data.zip` (made by the client's `android/bundle-data.py` from a
client folder with `Data`, `fonts`, `shaders` and `config.ini.template`). The publisher
reads the version from the APK, refuses a `versionCode` not higher than the published
one, keeps the previous game data archive when none is given, and also replaces
`/updates/OldMu.apk` for manual downloads.

### Publishing a launcher update

Since version 1.1.0 the launcher updates itself: at every start, before the
client, it reads the signed `/updates/launcher-release.json`. If that names a
higher version, it downloads it, checks its hash and version, puts it in place of
itself and restarts. A failed launcher update never blocks the game; it is
retried at the next start. Raise `<Version>` in
`launcher/OldMuLauncher/OldMuLauncher.csproj`, publish the launcher as
`New-ClientPackage.ps1` does, copy it to the home server and run from
`~/openmu`:

```sh
python3 publish-launcher-update.py OldMuLauncher.exe 1.2.0 updates update-signing.pem
```

The publisher refuses a file whose version resource differs from the given
version, and any version not higher than the published one. It also replaces
`/updates/OldMuLauncher.exe` for manual downloads. Put the same launcher into the
full client ZIP.

Launchers before 1.1.0 don't read the release file. Their players download
`/updates/OldMuLauncher.exe` once and replace the launcher beside their
`launcher.json` while it is closed. Cloudflare keeps `.exe` files for up to four
hours, so share that link with the version as query, e.g.
`/updates/OldMuLauncher.exe?v=1.1.0`. The full client ZIP includes the launcher
for new installations.
