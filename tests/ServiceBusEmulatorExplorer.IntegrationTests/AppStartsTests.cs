using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ServiceBusEmulatorExplorer.IntegrationTests;

public sealed class AppStartsTests(ITestContextAccessor testContextAccessor) : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory = new();

    [Theory]
    [InlineData("/")]
    [InlineData("/queues")]
    [InlineData("/topics")]
    [InlineData("/queues/orders")]
    [InlineData("/topics/events")]
    [InlineData("/topics/events/subscriptions/all")]
    public async Task Page_returns_200(string path)
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        using HttpClient client = _factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path, cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    public void Dispose()
    {
        _factory.Dispose();
    }
}
