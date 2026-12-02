using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ServiceBusEmulatorExplorer.IntegrationTests;

public sealed class AppStartsTests(ITestContextAccessor testContextAccessor) : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory = new();

    [Fact]
    public async Task Home_page_returns_200()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        using HttpClient client = _factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/", cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    public void Dispose()
    {
        _factory.Dispose();
    }
}
