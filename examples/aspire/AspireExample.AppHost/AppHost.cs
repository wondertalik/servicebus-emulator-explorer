using Aspire.Hosting.Azure;

IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

IResourceBuilder<AzureServiceBusResource> serviceBus = builder.AddAzureServiceBus("messaging")
    .RunAsEmulator();
serviceBus.AddServiceBusQueue("orders");
IResourceBuilder<AzureServiceBusTopicResource> events = serviceBus.AddServiceBusTopic("events");
events.AddServiceBusSubscription("audit");
events.AddServiceBusSubscription("billing");

// Fills the emulator with sample messages once it is healthy, then exits.
builder.AddDotnetProject("sender", "../AspireExample.Sender/AspireExample.Sender.csproj")
    .WithReference(serviceBus)
    .WaitFor(serviceBus);

// <explorer>
// RunAsEmulator does nothing in publish mode, so the emulator's endpoints exist only when running.
if (builder.ExecutionContext.IsRunMode)
{
    // Aspire resolves these for the explorer's network: inside a container they are the emulator's
    // container name with ports 5672 (AMQP) and 5300 (management and health).
    EndpointReference amqp = serviceBus.GetEndpoint("emulator");
    EndpointReference management = serviceBus.GetEndpoint("emulatorhealth");

    builder
        .AddContainer("servicebus-explorer", "ghcr.io/wondertalik/servicebus-emulator-explorer",
            "1.2.0") // x-release-please-version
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

await builder.Build().RunAsync();
