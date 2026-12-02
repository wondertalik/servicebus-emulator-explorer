using Microsoft.AspNetCore.Mvc.Testing;
using ModelContextProtocol.Client;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

/// <summary>
/// The SDK's MCP client talking to an explorer app in process, over the factory's <see cref="HttpClient"/>.
/// </summary>
public sealed class McpTestClient : IAsyncDisposable
{
    private readonly HttpClientTransport _transport;

    private McpTestClient(McpClient client, HttpClientTransport transport)
    {
        Client = client;
        _transport = transport;
    }

    public McpClient Client { get; }

    /// <summary>
    /// Connects to <c>/mcp</c>; <paramref name="protocolVersion"/> pins the revision, <paramref name="token"/> is sent
    /// as a bearer token.
    /// </summary>
    public static async Task<McpTestClient> ConnectAsync(WebApplicationFactory<Program> factory,
        CancellationToken cancellationToken, string? protocolVersion = null, string? token = null)
    {
        HttpClient http = factory.CreateClient();
        HttpClientTransport transport = new(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, "mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = token is null
                    ? null
                    : new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" }
            },
            http,
            loggerFactory: null,
            ownsHttpClient: true);
        try
        {
            McpClient client = await McpClient.CreateAsync(transport,
                new McpClientOptions { ProtocolVersion = protocolVersion }, cancellationToken: cancellationToken);
            return new McpTestClient(client, transport);
        }
        catch
        {
            await transport.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync();
        await _transport.DisposeAsync();
    }
}
