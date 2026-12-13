# Health and container

## Health endpoints

| Endpoint | Meaning | Checks |
|---|---|---|
| `GET /health/live` | The process is up | Nothing external |
| `GET /health/ready` | The explorer can reach the emulator | The emulator's `http://{EMULATOR_HOST}:{EMULATOR_HTTP_PORT}/health`, then the first page of queues through the admin client |

- Both return JSON: overall status, and per check its status, duration and error description.
- The connection badge in the navigation bar follows readiness: Connected, Degraded, Unreachable (reason on hover).
- Stopping the emulator turns readiness and the badge unhealthy within one refresh; liveness and the container's
  health stay healthy.
- Changing a health endpoint path is a breaking change.

## Image

- `ghcr.io/wondertalik/servicebus-emulator-explorer`, linux/amd64 and linux/arm64. Multi-stage `Dockerfile`: runtime
  on the chiseled ASP.NET image, build on the .NET SDK image of the version in `global.json`. Non-root. Exposes
  `Explorer:HttpPort` (8390).
- The chiseled image has no curl or wget, so `HEALTHCHECK` is a self-probe of liveness:
  `CMD ["dotnet", "ServiceBusEmulatorExplorer.dll", "--healthcheck"]`, every 10 s. `--healthcheck` reads
  `EXPLORER_HTTP_PORT`, calls `http://localhost:{port}/health/live`, exits 0 on 200 and 1 otherwise, without starting
  the web host.
- Healthy within 30 s next to a running emulator. The CI `container` job builds the image, starts the compose stack on
  a non-default port, waits for healthy, checks `/health/ready`, and checks `/mcp` with
  `scripts/check-mcp-endpoint.sh`.

## Local stack

The repository carries its own stack, so the project can be checked without any other project.

- **`docker-compose.yaml`**: services `mssql`, `azure-service-bus-emulator` and
  `healthcheck-sidecar-service-bus-emulator`. The emulator cannot run without SQL Server and starts when it is healthy.
  The emulator image has no shell or HTTP client, so a busybox sidecar probes its `/health`.
- **`docker-compose.explorer.yaml`**: overlay that adds `servicebus-emulator-explorer`, built from the local
  Dockerfile, waiting for the sidecar. It publishes `127.0.0.1:${EXPLORER_HTTP_PORT:-8390}` on the same port inside,
  and sets only `EMULATOR_HOST`, `EXPLORER_HTTP_PORT`, `EXPLORER_READONLY`, `EXPLORER_MCP_ENABLED` and
  `EXPLORER_MCP_TOKEN`.
- Own project name and no fixed `container_name`. Host ports are variables with defaults (`SERVICEBUS_AMQP_PORT` 5672,
  `SERVICEBUS_HTTP_PORT` 5300, `EXPLORER_HTTP_PORT` 8390); image tags too (`EMULATOR_IMAGE_TAG`, `MSSQL_IMAGE_TAG`,
  `BUSYBOX_IMAGE_TAG`).
- `MSSQL_SA_PASSWORD` has no default, so compose refuses to start without it. `ACCEPT_EULA` is `"Y"` for SQL Server and
  the emulator. The maintainer keeps a gitignored `.env`; the README section "The `.env` file" lists every variable and
  changes with the compose files. Agents never read or write it.
- **`azure-service-bus-emulator-config.json`** defines entities that exercise every feature:

| Entity | Purpose |
|---|---|
| `orders` queue | Plain queue: peek, send, dead-letter, purge, Receive mode |
| `orders-expiring` queue | TTL of 10 s, dead-lettering on expiration: dead letters appear on their own |
| `orders-sessions` queue | Requires sessions: receive-based actions shown disabled |
| `events` topic | Subscriptions `all` (default rule), `high-priority` (SQL filter), `by-subject` (correlation filter) |

An [Aspire](../aspire.md) AppHost that runs the emulator and the explorer is in `examples/aspire`.
