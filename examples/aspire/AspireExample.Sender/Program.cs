using AspireExample.Sender;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

// "messaging" is the name of the Service Bus resource in the AppHost; WithReference passes its connection.
builder.AddAzureServiceBusClient("messaging");
builder.Services.AddHostedService<SampleSender>();
// The Service Bus client logs every link it opens and closes at Information.
builder.Logging.AddFilter("Azure", LogLevel.Warning);

await builder.Build().RunAsync();
