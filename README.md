# servicebus-emulator-explorer

A web UI for the [Azure Service Bus emulator](https://github.com/Azure/azure-service-bus-emulator-installer): queues, topics and subscriptions with message counts, message peeking, dead-letter inspection, sending and re-sending. It runs as a Docker image next to the emulator.

> Status: in development. The specification is in [`tasks/spec.md`](tasks/spec.md).

This project is not affiliated with or endorsed by Microsoft.

## Local stack

The repository has its own docker-compose stack, so the explorer can be checked on its own:

- `docker-compose.yaml`: SQL Server and the Service Bus emulator (the emulator needs SQL Server to run).
- `docker-compose.explorer.yaml`: adds the explorer, built from the local `Dockerfile`.

Starting the stack accepts the licence terms of the Service Bus emulator and of SQL Server, because the compose file sets `ACCEPT_EULA=Y` for both.

### The `.env` file

Create a file named `.env` in the repository root before starting the stack. It is gitignored and must never be committed.

Required. Compose refuses to start when it is missing:

```dotenv
# Password of the SQL Server "sa" account. SQL Server and the emulator both read it.
# At least 8 characters, with three of: upper case, lower case, digit, symbol.
# Avoid $ in the value, or write it as $$, because compose treats $ as a variable.
MSSQL_SA_PASSWORD=<choose-a-strong-password>
```

Optional. Add a line only to change the default:

```dotenv
# Host ports. Change them when another emulator already uses 5672 and 5300.
EMULATOR_AMQP_HOST_PORT=5672
EMULATOR_HTTP_HOST_PORT=5300
EXPLORER_HOST_PORT=5400

# Emulator HTTP port inside the compose network; the emulator and the explorer both read it
EMULATOR_HTTP_PORT=5300

# Explorer settings (docker-compose.explorer.yaml only)
EXPLORER_HTTP_PORT=8080
EXPLORER_READONLY=false
EXPLORER_REFRESH_SECONDS=5

# Image tags
EMULATOR_IMAGE_TAG=2.0.1
MSSQL_IMAGE_TAG=2022-latest
# busybox sidecar that probes the emulator's /health (the emulator image has no shell or HTTP client)
BUSYBOX_IMAGE_TAG=1.37.0
```

### Start

```bash
# Emulator and SQL Server only, then run the explorer from source (http://localhost:8080)
docker compose up -d
dotnet run --project src/ServiceBusEmulatorExplorer

# Everything, with the explorer built from the local Dockerfile (http://localhost:5400)
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml up -d --build
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml ps   # explorer shows "healthy"

# Stop and remove
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml down
```

## Configuration

| Setting (`appsettings.json`) | Environment variable | Default | Purpose |
|---|---|---|---|
| `Emulator:Host` | `EMULATOR_HOST` | `localhost` | Emulator hostname |
| `Emulator:AmqpPort` | `EMULATOR_AMQP_PORT` | `5672` | Emulator AMQP port |
| `Emulator:HttpPort` | `EMULATOR_HTTP_PORT` | `5300` | Emulator management and health port |
| `Explorer:HttpPort` | `EXPLORER_HTTP_PORT` | `8080` | Port the explorer listens on |
| `Explorer:ReadOnly` | `EXPLORER_READONLY` | `false` | Hides send, re-send and purge |
| `Explorer:RefreshSeconds` | `EXPLORER_REFRESH_SECONDS` | `5` | Auto-refresh interval for message counts |

Sources, lowest to highest precedence: `appsettings.json`, then `dotnet user-secrets` (Development only), then environment variables. Both the flat names in the table and the standard form (`Emulator__Host`) work; the flat name wins when both are set.

- `Explorer:HttpPort` is the port Kestrel listens on. It wins over `ASPNETCORE_URLS` and `ASPNETCORE_HTTP_PORTS`.
- Run from source, the explorer listens on localhost only. In a container (the official .NET images set `DOTNET_RUNNING_IN_CONTAINER=true`) it listens on every interface, so the published port works.
- Settings are checked at startup: the host must not be empty, every port must be in 1–65535 and the refresh interval in 1–3600 seconds. An invalid value stops the explorer with a message naming the setting and its variable, for example `Explorer:HttpPort (EXPLORER_HTTP_PORT) must be between 1 and 65535, got 0`.

For local runs from source, override a setting with `dotnet user-secrets`, for example:

```bash
dotnet user-secrets set "Explorer:HttpPort" "5400" --project src/ServiceBusEmulatorExplorer
```

## Message counts and peeking

- Counts are computed by peeking, because the emulator's admin API reports 0 for them. Active and scheduled come from the entity (deferred messages are counted as active), dead-letter from its dead-letter sub-queue; total is the sum.
- Counting stops at 1000 messages per sub-queue. A count with a `+`, such as `1000+` or `990+`, means there are at least that many. The explorer counts one entity at a time over its single AMQP connection, so a namespace with full queues takes a moment to fill in.
- Peeking never locks, receives or moves a message, and never raises its delivery count. It also works on session-enabled entities, without a session.
- Message bodies are shown as text: JSON is pretty-printed, other text is shown as it is, and a body that is not valid UTF-8 is shown as hex. The display stops at 64 KB until you choose "Show all".
- Messages live at most one hour on the emulator, and the emulator moves expired messages to the dead-letter queue in a sweep that runs about every 30 to 40 seconds, so an expired message can take that long to appear there.

## Sending, re-sending and purging

These actions are hidden, and refused by the explorer itself, when `EXPLORER_READONLY=true`.

- **Send** to a queue, or to a topic from the topic page or a subscription. The dialog checks the emulator's limits before sending: at most 256 KB (UTF-8 bytes of the body and properties), a time to live of at most 1 hour, and valid JSON when the content type is JSON. A session-enabled queue needs a session ID.
- **Re-send** selected messages from the Dead-letter tab. Each copy is sent first and the dead-lettered message is removed only after that, so a failed send keeps it. If the copy went out but the original could not be removed, the result says so: that message is then on the entity and still in the dead-letter queue. The result lists every selected message as re-sent, re-sent with the original kept, failed, not found, or not processed (when the re-send was stopped). For a subscription the copy goes to the topic, so every subscription of that topic whose rules match receives it. Other dead-lettered messages read along the way are released again; Azure Service Bus raises their delivery count by one, the emulator does not.
- **Purge** a queue, subscription or dead-letter queue: every message that can be received is removed and the number removed is reported. Scheduled and deferred messages stay.
- Purge and re-send are not available on session-enabled entities, because they need a session-aware receive.

## Health

| Endpoint | Meaning |
|---|---|
| `GET /health/live` | The explorer process is up. It never calls the emulator. |
| `GET /health/ready` | The emulator answers on `http://{EMULATOR_HOST}:{EMULATOR_HTTP_PORT}/health` and its admin API lists queues. Returns 503 with the failing check and its error otherwise. |

Both return JSON: the overall status and one entry per check with its status, duration and description.

The image's Docker `HEALTHCHECK` runs `dotnet ServiceBusEmulatorExplorer.dll --healthcheck`, which calls `/health/live` on `EXPLORER_HTTP_PORT` and exits 0 or 1. The container stays healthy while the emulator is down; `/health/ready` reports that.

## Docker image

The image runs as a non-root user on the chiseled .NET 11 ASP.NET runtime and listens on `EXPLORER_HTTP_PORT` (default 8080). Build it from the repository root:

```bash
docker build -f src/ServiceBusEmulatorExplorer/Dockerfile -t servicebus-emulator-explorer:local .
```

## License

MIT
