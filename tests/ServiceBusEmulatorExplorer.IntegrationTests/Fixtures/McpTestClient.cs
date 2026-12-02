using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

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

    /// <summary>
    /// Calls a tool and returns its result, error or not.
    /// </summary>
    public Task<CallToolResult> CallAsync(string tool, IReadOnlyDictionary<string, object?> arguments,
        CancellationToken cancellationToken)
    {
        return Client.CallToolAsync(tool, arguments, cancellationToken: cancellationToken).AsTask();
    }

    /// <summary>
    /// The structured content of a successful result, also checked to equal the JSON of its single text block.
    /// </summary>
    public static JsonElement Structured(CallToolResult result)
    {
        result.IsError.ShouldNotBe(true, string.Concat(result.Content.OfType<TextContentBlock>().Select(b => b.Text)));
        JsonElement structured = JsonSerializer.SerializeToElement(result.StructuredContent);
        string text = result.Content.OfType<TextContentBlock>().ShouldHaveSingleItem().Text;
        JsonSerializer.Serialize(JsonDocument.Parse(text).RootElement)
            .ShouldBe(JsonSerializer.Serialize(structured));
        return structured;
    }

    /// <summary>
    /// The structured content as the app's own result record.
    /// </summary>
    public static T Read<T>(CallToolResult result)
    {
        return Structured(result).Deserialize<T>(JsonSerializerOptions.Web)!;
    }

    /// <summary>
    /// The text of an error result.
    /// </summary>
    public static string ErrorText(CallToolResult result)
    {
        result.IsError.ShouldBe(true);
        return result.Content.OfType<TextContentBlock>().ShouldHaveSingleItem().Text;
    }

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync();
        await _transport.DisposeAsync();
    }
}
