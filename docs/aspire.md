# Running the explorer with Aspire

[Aspire](https://aspire.dev) can run the Service Bus emulator for you (`AddAzureServiceBus(...).RunAsEmulator()`). This page shows how to add the explorer to the same AppHost, so it starts with the emulator, connects to it on its own, and appears in the Aspire dashboard. It applies to Aspire 17 with a C# AppHost.

A complete AppHost to run or copy from is in [`examples/aspire`](../examples/aspire/README.md).

## What the explorer needs

The explorer needs the emulator's host and two ports. `RunAsEmulator()` gives the emulator resource two named endpoints for them:

| Endpoint of the emulator resource | Port in the container | Explorer variable |
|---|---|---|
| `emulator` | 5672 (AMQP) | `EMULATOR_HOST`, `EMULATOR_AMQP_PORT` |
| `emulatorhealth` | 5300 (management and health) | `EMULATOR_HTTP_PORT` |

Pass them as endpoint references, never as fixed values. Aspire fills them in for the network the explorer runs in:

- In a container they become the emulator's container name and the ports 5672 and 5300.
- In a process on your machine they become `localhost` and the host ports Aspire picked.

`WithReference(serviceBus)` alone is not enough. It passes a connection string, which the explorer does not read, and Aspire leaves the `emulatorhealth` endpoint out of references.

## Add it to your AppHost

Copy this function to the end of your AppHost file (`AppHost.cs` or `Program.cs`):

<!-- explorer block: the same text as between the explorer markers in examples/aspire/AspireExample.AppHost/AppHost.cs -->
```csharp
// Adds the explorer's published image, connected to the Service Bus emulator. Call it only in run mode.
static IResourceBuilder<ContainerResource> AddServiceBusExplorer(IDistributedApplicationBuilder builder,
    IResourceBuilder<AzureServiceBusResource> serviceBus)
{
    // Aspire resolves these for the explorer's network: inside a container they are the emulator's
    // container name with ports 5672 (AMQP) and 5300 (management and health).
    EndpointReference amqp = serviceBus.GetEndpoint("emulator");
    EndpointReference management = serviceBus.GetEndpoint("emulatorhealth");

    return builder
        .AddContainer("servicebus-explorer", "ghcr.io/wondertalik/servicebus-emulator-explorer",
            "2.0.0") // x-release-please-version
        .WithHttpEndpoint(targetPort: 8390, env: "EXPLORER_HTTP_PORT")
        .WithEnvironment("EMULATOR_HOST", amqp.Property(EndpointProperty.Host))
        .WithEnvironment("EMULATOR_AMQP_PORT", amqp.Property(EndpointProperty.Port))
        .WithEnvironment("EMULATOR_HTTP_PORT", management.Property(EndpointProperty.Port))
        // Ready means the explorer reaches the emulator; WaitFor starts it after the emulator's own health check.
        .WithHttpHealthCheck("/health/ready")
        .WaitFor(serviceBus)
        .WithParentRelationship(serviceBus);
}
```

Then call it after the emulator, only in run mode:

```csharp
using Aspire.Hosting.Azure;

IResourceBuilder<AzureServiceBusResource> serviceBus = builder.AddAzureServiceBus("messaging")
    .RunAsEmulator();

// RunAsEmulator does nothing in publish mode, so the emulator's endpoints exist only when running.
if (builder.ExecutionContext.IsRunMode)
{
    AddServiceBusExplorer(builder, serviceBus);
}
```

Open the explorer from its link in the dashboard. It sits under the emulator resource.

- **Why only in run mode.** When you publish or deploy, `RunAsEmulator()` does nothing, so the emulator's endpoints do not exist. Without the check, a publish that deploys containers (Docker Compose, for example) fails with `KeyNotFoundException: ... AzureServiceBusResource`. With it, the explorer is simply left out.
- **Health.** The explorer starts after the emulator's own health check passes. Its dashboard health is `/health/ready`, so it turns unhealthy when it cannot reach the emulator.
- **Port.** The explorer's port is chosen by Aspire on each run, so it never collides with another explorer on 8390. For a fixed address, for example to register the MCP endpoint once, give the endpoint a host port: `.WithHttpEndpoint(port: 8390, targetPort: 8390, env: "EXPLORER_HTTP_PORT")`.
- **Who can reach it.** Aspire publishes container ports on `127.0.0.1` only, so the explorer, which has no login, stays on your machine.
- **Your own emulator config.** Queues and topics declared with `AddServiceBusQueue` and `AddServiceBusTopic`, or loaded with `WithConfigurationFile(...)`, all show up: the explorer reads them from the emulator.

## Settings

The explorer's settings are environment variables (see the [README](../README.md#configuration)). Add them to the chain with `.WithEnvironment(...)`.

### Read-only

```csharp
AddServiceBusExplorer(builder, serviceBus)
    .WithEnvironment("EXPLORER_READONLY", "true");
```

### MCP endpoint

Keep the token in a secret parameter, not in code or `appsettings.json`:

```csharp
IResourceBuilder<ParameterResource> mcpToken = builder.AddParameter("explorer-mcp-token", secret: true);

AddServiceBusExplorer(builder, serviceBus)
    .WithEnvironment("EXPLORER_MCP_ENABLED", "true")
    .WithEnvironment("EXPLORER_MCP_TOKEN", mcpToken);
```

- Set the value in the AppHost's user secrets, from the AppHost's folder:
  `dotnet user-secrets set "Parameters:explorer-mcp-token" "$(openssl rand -hex 32)"`. Or set the environment
  variable `Parameters__explorer-mcp-token` before `aspire run`.
- Without a value the dashboard shows the parameter as `ValueMissing`, and the explorer waits and does not start.
- The endpoint is `<explorer URL>/mcp`. The default `EXPLORER_MCP_ALLOWED_HOSTS` accepts it, because Aspire serves the
  explorer on `localhost`.
- Registering it in Claude Code and the tools are in [`docs/mcp-server.md`](mcp-server.md).

### Persistent emulator

`RunAsEmulator(emulator => emulator.WithLifetime(ContainerLifetime.Persistent))` keeps the emulator and its SQL Server running between AppHost runs. The explorer can keep the default lifetime and still reaches it.

- Persistent containers and their network (`aspire-persistent-network-...`) stay after the AppHost stops. Remove them with `docker rm -f` and `docker network rm` when you are done.
- A persistent container does not keep messages across its own restart: the emulator keeps nothing then.
- Whatever sends messages at start sends them again on every run, into the same emulator.

## Things to know

- **Connections.** The explorer holds one AMQP connection to the emulator for its whole life. The emulator allows 10 by default.
- **Other AppHost languages.** TypeScript and Go AppHosts have equivalent calls (adding a container, environment variables from endpoint references, waiting for a resource). They are not shown or tested here.
- **Tag.** The image tag in the function is the explorer's release at the time of writing. Releases update it on this page and in the example.

## The example

[`examples/aspire`](../examples/aspire/README.md) runs the emulator with a queue and a topic, a sender that fills them with sample messages, and the explorer. A setting switches the explorer between the published image, an image built from this repository's Dockerfile, and the project run from source. Read-only, MCP and a persistent emulator are settings too.
