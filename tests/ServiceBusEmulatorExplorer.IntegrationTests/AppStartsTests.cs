using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests;

public sealed class AppStartsTests(ITestContextAccessor testContextAccessor) : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory = new();

    [Theory]
    [InlineData("/")]
    [InlineData("/queues")]
    [InlineData("/topics")]
    [InlineData("/queues/orders")]
    [InlineData("/queues/orders/dead-letter")]
    [InlineData("/topics/events")]
    [InlineData("/topics/events/subscriptions/all")]
    [InlineData("/topics/events/subscriptions/all/dead-letter")]
    public async Task Page_returns_200(string path)
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        using HttpClient client = _factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path, cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public void The_blazor_hub_takes_a_message_body_at_the_emulator_limit_even_fully_escaped()
    {
        // A field's value reaches the server in one hub message; above the limit it is dropped without a word.
        Type hub = Type.GetType(
            "Microsoft.AspNetCore.Components.Server.ComponentHub, Microsoft.AspNetCore.Components.Server", true)!;
        Type options = typeof(IOptions<>).MakeGenericType(typeof(HubOptions<>).MakeGenericType(hub));
        object configured = _factory.Services.GetRequiredService(options);

        HubOptions value = (HubOptions) options.GetProperty("Value")!.GetValue(configured)!;

        // Every character escaped as \uXXXX takes six bytes in the JSON of the message.
        value.MaximumReceiveMessageSize.ShouldNotBeNull().ShouldBeGreaterThanOrEqualTo(6L * WriteGuard.MaxMessageBytes);
    }

    public void Dispose()
    {
        _factory.Dispose();
    }
}
