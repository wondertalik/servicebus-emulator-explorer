using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using ServiceBusEmulatorExplorer.Mcp;

namespace ServiceBusEmulatorExplorer.UnitTests.Mcp;

public sealed class McpRequestGuardTests
{
    // Invented for the tests; not a credential anywhere.
    private const string InventedToken = "test-only-token-4f2a9c71e0b84d3a95c6d1e2f3a4b5c6";

    [Theory]
    [InlineData("localhost")]
    [InlineData("localhost:5400")]
    [InlineData("LocalHost:5400")]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1:8080")]
    [InlineData("[::1]")]
    [InlineData("[::1]:5400")]
    public void McpRequestGuard_accepts_the_default_hosts_with_or_without_port(string host)
    {
        Guard().Check(new HostString(host), StringValues.Empty, StringValues.Empty).ShouldBe(McpRequestCheck.Allowed);
    }

    [Theory]
    [InlineData("evil.example")]
    [InlineData("evil.example:5400")]
    [InlineData("localhost.evil.example")]
    [InlineData("127.0.0.2")]
    [InlineData("[::2]:5400")]
    [InlineData("explorer:8080")]
    [InlineData("")]
    public void McpRequestGuard_refuses_any_other_host(string host)
    {
        Guard().Check(new HostString(host), StringValues.Empty, StringValues.Empty)
            .ShouldBe(McpRequestCheck.HostRefused);
    }

    [Theory]
    [InlineData("explorer:8080")]
    [InlineData("EXPLORER")]
    public void McpRequestGuard_accepts_a_service_name_added_to_the_setting(string host)
    {
        Guard(allowedHosts: "localhost;explorer").Check(new HostString(host), StringValues.Empty, StringValues.Empty)
            .ShouldBe(McpRequestCheck.Allowed);
    }

    [Fact]
    public void McpRequestGuard_accepts_an_allowed_host_written_with_a_port_in_the_setting()
    {
        Guard(allowedHosts: "explorer:8080").Check(new HostString("explorer:5400"), StringValues.Empty,
            StringValues.Empty).ShouldBe(McpRequestCheck.Allowed);
    }

    [Theory]
    [InlineData("http://localhost:5400")]
    [InlineData("https://127.0.0.1")]
    [InlineData("http://[::1]:5400")]
    [InlineData("http://LOCALHOST")]
    public void McpRequestGuard_accepts_an_origin_on_an_allowed_host(string origin)
    {
        Guard().Check(new HostString("localhost"), origin, StringValues.Empty).ShouldBe(McpRequestCheck.Allowed);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("http://evil.example")]
    [InlineData("http://localhost.evil.example:5400")]
    [InlineData("file://localhost")]
    [InlineData("localhost")]
    [InlineData("")]
    public void McpRequestGuard_refuses_an_origin_that_is_null_foreign_or_not_a_web_origin(string origin)
    {
        Guard().Check(new HostString("localhost"), origin, StringValues.Empty)
            .ShouldBe(McpRequestCheck.OriginRefused);
    }

    [Fact]
    public void McpRequestGuard_refuses_two_origin_headers()
    {
        Guard().Check(new HostString("localhost"), new StringValues(["http://localhost", "http://localhost"]),
            StringValues.Empty).ShouldBe(McpRequestCheck.OriginRefused);
    }

    [Fact]
    public void McpRequestGuard_without_a_token_configured_accepts_requests_without_authorization()
    {
        Guard().Check(new HostString("localhost"), StringValues.Empty, StringValues.Empty)
            .ShouldBe(McpRequestCheck.Allowed);
    }

    [Theory]
    [InlineData("Bearer " + InventedToken)]
    [InlineData("bearer " + InventedToken)]
    public void McpRequestGuard_with_a_token_accepts_the_bearer_token(string authorization)
    {
        Guard(InventedToken).Check(new HostString("localhost"), StringValues.Empty, authorization)
            .ShouldBe(McpRequestCheck.Allowed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Bearer")]
    [InlineData("Bearer ")]
    [InlineData("Bearer wrong-token")]
    [InlineData("Bearer " + InventedToken + " ")]
    [InlineData("Bearer " + InventedToken + "x")]
    [InlineData("Basic " + InventedToken)]
    [InlineData(InventedToken)]
    public void McpRequestGuard_with_a_token_refuses_a_missing_or_wrong_authorization(string? authorization)
    {
        Guard(InventedToken)
            .Check(new HostString("localhost"), StringValues.Empty, authorization ?? StringValues.Empty)
            .ShouldBe(McpRequestCheck.TokenRefused);
    }

    [Fact]
    public void McpRequestGuard_refuses_two_authorization_headers()
    {
        string valid = "Bearer " + InventedToken;
        Guard(InventedToken)
            .Check(new HostString("localhost"), StringValues.Empty, new StringValues([valid, valid]))
            .ShouldBe(McpRequestCheck.TokenRefused);
    }

    [Fact]
    public void McpRequestGuard_checks_host_then_origin_then_token()
    {
        McpRequestGuard guard = Guard(InventedToken);

        guard.Check(new HostString("evil.example"), "null", StringValues.Empty).ShouldBe(McpRequestCheck.HostRefused);
        guard.Check(new HostString("localhost"), "null", StringValues.Empty).ShouldBe(McpRequestCheck.OriginRefused);
        guard.Check(new HostString("localhost"), StringValues.Empty, StringValues.Empty)
            .ShouldBe(McpRequestCheck.TokenRefused);
    }

    [Theory]
    [InlineData("evil.example", null, null, 403)]
    [InlineData("localhost", "null", null, 403)]
    [InlineData("localhost", null, null, 401)]
    [InlineData("localhost", null, "Bearer wrong-token", 401)]
    public async Task McpRequestGuard_answers_a_refusal_without_calling_the_endpoint_or_showing_the_token(
        string host, string? origin, string? authorization, int status)
    {
        DefaultHttpContext http = Context(host, origin, authorization);
        bool called = false;

        object? result = await Guard(InventedToken).InvokeAsync(
            EndpointFilterInvocationContext.Create(http),
            _ =>
            {
                called = true;
                return ValueTask.FromResult<object?>(null);
            });
        await result.ShouldBeAssignableTo<IResult>()!.ExecuteAsync(http);

        called.ShouldBeFalse();
        http.Response.StatusCode.ShouldBe(status);
        string body = await Body(http);
        body.ShouldNotBeEmpty();
        body.ShouldNotContain(InventedToken);
        if (status == 401)
        {
            http.Response.Headers.WWWAuthenticate.ToString().ShouldBe("Bearer");
        }
    }

    [Fact]
    public async Task McpRequestGuard_passes_an_allowed_request_to_the_endpoint()
    {
        DefaultHttpContext http = Context("localhost:5400", "http://localhost:5400", "Bearer " + InventedToken);
        object marker = new();

        object? result = await Guard(InventedToken).InvokeAsync(
            EndpointFilterInvocationContext.Create(http), _ => ValueTask.FromResult<object?>(marker));

        result.ShouldBeSameAs(marker);
    }

    [Fact]
    public async Task McpRequestGuard_never_reads_a_token_from_the_query_string()
    {
        DefaultHttpContext http = Context("localhost", null, null);
        http.Request.QueryString = new QueryString($"?access_token={InventedToken}&token={InventedToken}");

        object? result = await Guard(InventedToken).InvokeAsync(
            EndpointFilterInvocationContext.Create(http), _ => ValueTask.FromResult<object?>(null));
        await result.ShouldBeAssignableTo<IResult>()!.ExecuteAsync(http);

        http.Response.StatusCode.ShouldBe(401);
    }

    private static McpRequestGuard Guard(string token = "", string allowedHosts = "localhost;127.0.0.1;[::1]")
    {
        return new McpRequestGuard(
            Options.Create(TestOptions.Explorer() with { McpToken = token, McpAllowedHosts = allowedHosts }),
            NullLogger<McpRequestGuard>.Instance);
    }

    private static DefaultHttpContext Context(string host, string? origin, string? authorization)
    {
        DefaultHttpContext http = new()
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider()
        };
        http.Request.Method = HttpMethods.Post;
        http.Request.Host = new HostString(host);
        if (origin is not null)
        {
            http.Request.Headers.Origin = origin;
        }

        if (authorization is not null)
        {
            http.Request.Headers.Authorization = authorization;
        }

        http.Response.Body = new MemoryStream();
        return http;
    }

    private static async Task<string> Body(HttpContext http)
    {
        http.Response.Body.Position = 0;
        using StreamReader reader = new(http.Response.Body);
        return await reader.ReadToEndAsync();
    }
}
