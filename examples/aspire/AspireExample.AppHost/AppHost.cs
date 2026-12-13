using Aspire.Hosting.Azure;
using AspireExample.AppHost;

IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);
ExampleSettings settings = ExampleSettings.Read(builder.Configuration);

IResourceBuilder<AzureServiceBusResource> serviceBus = builder.AddAzureServiceBus("messaging")
    .RunAsEmulator(emulator =>
    {
        if (settings.PersistentEmulator)
        {
            // Survives AppHost restarts. Its containers and network stay until they are removed by hand.
            emulator.WithLifetime(ContainerLifetime.Persistent);
        }
    });
serviceBus.AddServiceBusQueue("orders");
IResourceBuilder<AzureServiceBusTopicResource> events = serviceBus.AddServiceBusTopic("events");
events.AddServiceBusSubscription("audit");
events.AddServiceBusSubscription("billing");

// Fills the emulator with sample messages once it is healthy, then exits.
builder.AddDotnetProject("sender", "../AspireExample.Sender/AspireExample.Sender.csproj")
    .WithReference(serviceBus)
    .WaitFor(serviceBus);

// RunAsEmulator does nothing in publish mode, so the emulator's endpoints exist only when running.
if (builder.ExecutionContext.IsRunMode)
{
    switch (settings.ExplorerMode)
    {
        case ExplorerMode.Image:
            AddServiceBusExplorer(builder, serviceBus)
                .WithExampleSettings(builder, settings);
            break;

        // The working copy of this repository, built into an image (slow the first time).
        case ExplorerMode.Dockerfile:
            builder.AddDockerfile("servicebus-explorer", "../../..", "src/ServiceBusEmulatorExplorer/Dockerfile")
                .WithHttpEndpoint(targetPort: 8390, env: "EXPLORER_HTTP_PORT")
                .WithEmulator(serviceBus)
                .WithExampleSettings(builder, settings);
            break;

        // The working copy of this repository, run on the host; the launch profile's fixed port is left out.
        case ExplorerMode.Source:
            builder.AddDotnetProject("servicebus-explorer",
                    "../../../src/ServiceBusEmulatorExplorer/ServiceBusEmulatorExplorer.csproj",
                    options => options.ExcludeLaunchProfile = true)
                .WithHttpEndpoint(env: "EXPLORER_HTTP_PORT")
                .WithEmulator(serviceBus)
                .WithExampleSettings(builder, settings);
            break;
    }
}

await builder.Build().RunAsync();

// <explorer>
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
            "1.2.1") // x-release-please-version
        .WithHttpEndpoint(targetPort: 8390, env: "EXPLORER_HTTP_PORT")
        .WithEnvironment("EMULATOR_HOST", amqp.Property(EndpointProperty.Host))
        .WithEnvironment("EMULATOR_AMQP_PORT", amqp.Property(EndpointProperty.Port))
        .WithEnvironment("EMULATOR_HTTP_PORT", management.Property(EndpointProperty.Port))
        // Ready means the explorer reaches the emulator; WaitFor starts it after the emulator's own health check.
        .WithHttpHealthCheck("/health/ready")
        .WaitFor(serviceBus)
        .WithParentRelationship(serviceBus);
}
// </explorer>
