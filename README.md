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
# Emulator and SQL Server only, then run the explorer from source
docker compose up -d
dotnet run --project src/ServiceBusEmulatorExplorer

# Everything, with the explorer built from the local Dockerfile
docker compose -f docker-compose.yaml -f docker-compose.explorer.yaml up -d --build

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

For local runs from source, override a setting with `dotnet user-secrets`, for example:

```bash
dotnet user-secrets set "Explorer:HttpPort" "5400" --project src/ServiceBusEmulatorExplorer
```

## License

MIT
