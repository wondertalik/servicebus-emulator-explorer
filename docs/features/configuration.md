# Configuration

Nothing is hardcoded. Every setting has a key in `appsettings.json` with its default, a flat environment variable,
and a row in the README's configuration table.

| Setting | Environment variable | Default | Purpose |
|---|---|---|---|
| `Emulator:Host` | `EMULATOR_HOST` | `localhost` | Emulator host name |
| `Emulator:AmqpPort` | `EMULATOR_AMQP_PORT` | `5672` | Data plane: peek, send, receive |
| `Emulator:HttpPort` | `EMULATOR_HTTP_PORT` | `5300` | Admin API and the emulator's `/health` (same name as the emulator's variable) |
| `Explorer:HttpPort` | `EXPLORER_HTTP_PORT` | `8390` | Port the explorer listens on (8080 before 1.1.0) |
| `Explorer:ReadOnly` | `EXPLORER_READONLY` | `false` | [Read-only mode](write-guard.md#read-only-mode) |
| `Explorer:RefreshSeconds` | `EXPLORER_REFRESH_SECONDS` | `5` | Auto-refresh interval of the lists |
| `Explorer:McpEnabled` | `EXPLORER_MCP_ENABLED` | `false` | Maps `/mcp`; see [MCP server](mcp-server.md) |
| `Explorer:McpToken` | `EXPLORER_MCP_TOKEN` | empty | Bearer token for `/mcp` |
| `Explorer:McpAllowedHosts` | `EXPLORER_MCP_ALLOWED_HOSTS` | `localhost;127.0.0.1;[::1]` | Hosts accepted in `Host` and `Origin` of `/mcp` |

## Sources

Lowest to highest precedence:

1. **`appsettings.json`**: every key with its default and nothing else. The only appsettings file (the agent deny
   rules block reading per-environment files). Plain JSON without comments, because the config secret guard reads it
   with `jq`. A unit test asserts that it holds exactly the keys of the options records.
2. **dotnet user-secrets** (Development only): the developer's local overrides. Set by hand; agents never run
   `dotnet user-secrets`.
3. **Environment variables**: how the image is configured. The flat names above map onto the settings; the standard
   `Emulator__Host` form also works.

## Rules

- Connection strings are built from host and ports with the emulator's public key:
  `SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true`.
- `ServiceBusClient` uses `TransportType = AmqpTcp`, set explicitly (the emulator supports nothing else).
- `Explorer:HttpPort` is applied to Kestrel and wins over `ASPNETCORE_HTTP_PORTS` and `ASPNETCORE_URLS`.
- Outside a container Kestrel listens on localhost only; inside one (`DOTNET_RUNNING_IN_CONTAINER=true`) on every
  interface, so the published port works.
- Options are validated at start (`ValidateOnStart`): host not empty, ports 1–65535, refresh 1–3600 seconds, the MCP
  token rules. An invalid value stops the app naming the setting and its environment variable, never a secret value.
- Options records have every member `required`.
- Renaming or removing a setting or variable, or changing a default so an existing compose file behaves differently,
  is a breaking change.
