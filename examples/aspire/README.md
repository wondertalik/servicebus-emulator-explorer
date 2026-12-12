# Aspire example

An Aspire AppHost that runs the Azure Service Bus emulator, a sender that fills it with sample messages, and the explorer. How to add the explorer to your own AppHost is in [`docs/aspire.md`](../../docs/aspire.md).

Last run with Aspire 17.0.1 and the .NET SDK 11.0.101, on 2026-12-13.

## You need

- The .NET SDK from the repository's [`global.json`](../../global.json).
- Docker, running.
- The [Aspire CLI](https://aspire.dev) 17.

Running the example accepts the licence terms of the Service Bus emulator and of SQL Server: Aspire sets `ACCEPT_EULA=Y` for both.

## Run it

From this folder:

```bash
aspire run
```

Open the dashboard link that `aspire run` prints. It shows:

- `messaging`, the emulator, with its SQL Server `messaging-mssql`, and the queue `orders` and the topic `events` with the subscriptions `audit` and `billing`;
- `sender`, which sends 10 orders to `orders` and 4 events to `events` once the emulator is healthy, then shows as finished;
- `servicebus-explorer`, under `messaging`. Its link opens the explorer: `orders` holds 10 messages, `audit` and `billing` 4 each.

Press Ctrl+C to stop. The containers are removed, unless the emulator is persistent (see below).

## Settings

Change them in `AspireExample.AppHost/appsettings.json`, or set them for one run as environment variables:

| Setting | Variable | Default | Effect |
|---|---|---|---|
| `Example:ExplorerMode` | `Example__ExplorerMode` | `image` | `image`: the published image. `dockerfile`: an image built from this repository's Dockerfile. `source`: the explorer project, run on your machine. |
| `Example:ReadOnly` | `Example__ReadOnly` | `false` | Starts the explorer read-only |
| `Example:McpEnabled` | `Example__McpEnabled` | `false` | Turns on the explorer's MCP endpoint, with the token from the parameter `explorer-mcp-token` |
| `Example:PersistentEmulator` | `Example__PersistentEmulator` | `false` | Keeps the emulator and its SQL Server between runs |

An invalid value stops the AppHost with a message naming the setting.

```bash
# The explorer as you have it in this repository, built into an image (slow the first time)
Example__ExplorerMode=dockerfile aspire run

# The explorer project from source, for example to debug it
Example__ExplorerMode=source aspire run

# MCP, with a token for this run
Example__McpEnabled=true Parameters__explorer-mcp-token="$(openssl rand -hex 32)" aspire run
```

- With MCP on and no token set, the explorer waits and the dashboard shows the parameter as `ValueMissing`. To keep a token, store it in the AppHost's user secrets: `dotnet user-secrets set "Parameters:explorer-mcp-token" "<token>" --project AspireExample.AppHost`.
- A persistent emulator keeps its containers and the network `aspire-persistent-network-...-AspireExample` after Ctrl+C. The sender sends its messages again on every run, so the counts grow. Remove them by hand when you are done: `docker ps -a` and `docker network ls` show their names, then `docker rm -f <names>` and `docker network rm <name>`.

## Build it

The example has its own solution and package versions (`Directory.Packages.props`); the root build settings apply. From the repository root:

```bash
dotnet restore examples/aspire/AspireExample.slnx --locked-mode
dotnet build examples/aspire/AspireExample.slnx --configuration Release
scripts/format-csharp.sh -s examples/aspire/AspireExample.slnx
```

CI does the same in the `example-aspire` workflow. It does not run the AppHost: after an Aspire update, run it once with `aspire run` and update the line above with the version and date.
