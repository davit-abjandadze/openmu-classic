---
title: Logs and monitoring
sidebar_position: 12
description: Read the server logs and reach the metrics and tracing tools.
---

# Logs and monitoring

Where the logs are depends on how the server is hosted. The navigation menu shows
the entries which fit your deployment.

## Log files (all-in-one)

**Navigation:** *Inspect → Log files* — route `/logfiles`

In the all-in-one deployment (and when running from source), the admin panel
shows the log files of the server process itself.

### The file list

The left column lists the log files with their last change time and size, newest
first, and offers:

* a **reload** button to refresh the list,
* a **download** button per file, to get the whole file for a bug report.

### The viewer

Selecting a file opens a terminal-style viewer on the right:

| Control | Effect |
|---|---|
| **Live** switch | Keeps appending new log entries as they are written |
| **Refresh** | Re-reads the file now |
| **Filter** | Shows only the lines which contain your text |
| **Scroll to bottom** | Jumps to the newest entry |
| **Close** | Closes the viewer and shows the full file list again |

Log levels are colour-coded, and the footer shows how many lines are displayed
out of how many were read — the viewer reads the tail of the file, not the whole
file, so a very large log stays fast.

### Trades and sales between players

When a player complains about a trade, look it up in the trade log. Every
finished trade and every sale in a personal store is one line in a file per day,
`trades-2026-12-24.txt` for example, in the same list:

```text
2026-12-24 20:08:42.123 +04:00 [Trade] Knight (account knight01) gave Dragon Armor+11+Luck [0b6e…], 5,000,000 zen | Elf (account elf77) gave 10 x Jewel of Bless | server 0, Lorencia (135, 122)
2026-12-24 20:15:03.480 +04:00 [Store] Elf (account elf77) gave Dragon Helm+9 [77c1…] | Knight (account knight01) gave 3,000,000 zen | server 0, Lorencia (140, 118)
```

Open the file of the day and type the name of a character, an account or an item
into the filter. *Gave nothing* means that this player added nothing to the
trade, so it was a gift, or a promise outside of the trade window. Wearable items
have their ID, so you can find out who has the item now. The time is in the time
zone of the server.

The files are kept for 90 days and never use more than 200 MB together. Change
that, or the directory, in the configuration of the
[plugin](plugins.md) *Trade log*. Deactivate the plugin if you don't want this
log.

### Configuring what is logged

**Navigation:** *Inspect → Logging Configuration* — route
`/logging-configuration`
(administrators only)

Logging is configured in `appsettings.json` with
[Serilog](https://github.com/serilog/serilog-settings-configuration). In the
all-in-one deployment, you can edit it in the admin panel instead of editing the
file. The page shows the path of the file it edits, and offers two tabs:

| Tab | Effect |
|---|---|
| **Log Levels** | The default minimum level, and a table of levels per source. A source is the name of a logger — usually the full name of a class, like `MUnique.OpenMU.ConnectServer.ClientListener` — or a namespace like `MUnique.OpenMU.GameLogic`, which covers all loggers in it. The most specific source wins. |
| **Advanced (JSON)** | The whole `Serilog` section of the file, for everything the table doesn't cover, like sinks, output templates or filters. Invalid JSON is rejected. |

![Log levels of the logging configuration](/img/admin-panel/logging-configuration-levels.png)

![Advanced JSON editor of the logging configuration](/img/admin-panel/logging-configuration-json.png)

**Save** writes the file; the rest of `appsettings.json` stays as it is (comments
in it are lost, though). The server watches the file, so a changed level of the
default or of an existing source applies at once — no restart needed. A newly
added or removed source and everything else in the `Serilog` section take effect
after the next restart. Settings from environment variables or an
`appsettings.<Environment>.json` file override the file, so changing them here
has no effect.

In a docker container, the file lives inside the container: mount it as a
volume, if a change should survive recreating the container.

The server makes good use of log scopes, so you can configure it to log only the
actions of certain players, of a certain server, or of a certain logger. See
[Startup parameters](../deployment/startup-parameters.md#logging).

### Grafana (all-in-one, optional)

When the all-in-one deployment runs with its optional monitoring stack (with
[nginx](../deployment/all-in-one.md#optional-monitoring-with-grafana) or
[Traefik](../deployment/all-in-one-traefik.md#optional-monitoring-with-grafana)),
the server additionally exports its logs, metrics and traces, and the navigation
menu shows the Grafana entries described below next to the log files.

## Distributed deployment

In a [distributed deployment](../deployment/distributed.md), the subsystems run
in their own containers and their logs are collected centrally. The navigation
menu therefore links to the tools instead of showing a log file page:

| Menu entry | Tool | What it is for |
|---|---|---|
| **Logs** | Grafana / Loki | Search the log entries of all containers |
| **Metrics** | Grafana dashboards (Prometheus) | Player counts, resource usage, throughput |
| **Tracing** | Grafana / Tempo | Follow one request through the subsystems |

All subsystems send their logs, metrics and traces with
[OpenTelemetry](https://opentelemetry.io/) (OTLP) to one backend container, which
is part of the distributed docker compose file. Grafana is served by the same
reverse proxy as the admin panel, under `/grafana/`.

Grafana uses the admin panel login: without being signed in to the admin panel,
you're sent to its login page first, and signing out of the admin panel signs you
out of Grafana, too. The role of the admin panel user decides what you may do in
Grafana:

| Admin panel role | Grafana role |
|---|---|
| Administrator | Admin |
| Operator | Editor |
| Viewer | Viewer — can still search logs and traces |

This applies to the optional Grafana of the all-in-one deployment as well.
Like the admin panel itself, Grafana is reachable without a login until the
[first user](authentication.md#the-first-user) exists.

## What to include in a bug report

If you report a problem in
[an issue](https://github.com/MUnique/OpenMU/issues) or on
[Discord](https://discord.gg/2u5Agkd), the useful parts are:

* the OpenMU version or docker image tag, and the deployment you use,
* the game version the database was initialized with,
* the log around the time of the problem — download the file rather than
  copying a screenshot of it,
* what you did in the client or panel right before it happened.
