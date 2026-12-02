using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ServiceBusEmulatorExplorer.Configuration;

namespace ServiceBusEmulatorExplorer.UnitTests.Configuration;

public sealed class OptionsValidationTests(ITestContextAccessor testContextAccessor)
{
    public static TheoryData<string, string, string> InvalidValues => new()
    {
        { "EMULATOR_HOST", " ", "Emulator:Host" },
        { "EMULATOR_AMQP_PORT", "0", "Emulator:AmqpPort" },
        { "EMULATOR_AMQP_PORT", "65536", "Emulator:AmqpPort" },
        { "EMULATOR_HTTP_PORT", "0", "Emulator:HttpPort" },
        { "EMULATOR_HTTP_PORT", "70000", "Emulator:HttpPort" },
        { "EXPLORER_HTTP_PORT", "-1", "Explorer:HttpPort" },
        { "EXPLORER_HTTP_PORT", "65536", "Explorer:HttpPort" },
        { "EXPLORER_REFRESH_SECONDS", "0", "Explorer:RefreshSeconds" },
        { "EXPLORER_REFRESH_SECONDS", "3601", "Explorer:RefreshSeconds" },
        { "EXPLORER_MCP_TOKEN", "invented-short-token", "Explorer:McpToken" },
        { "EXPLORER_MCP_ALLOWED_HOSTS", " ; ", "Explorer:McpAllowedHosts" }
    };

    [Theory]
    [MemberData(nameof(InvalidValues))]
    public async Task Invalid_value_fails_startup_naming_the_setting_and_its_variable(string variable, string value,
        string key)
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        IConfiguration configuration = ConfigurationTestHost.BuildConfiguration(
            flatEnvironment: new Dictionary<string, string> { [variable] = value });
        using ServiceProvider services = ConfigurationTestHost.BuildServices(configuration);

        OptionsValidationException exception = await Should.ThrowAsync<OptionsValidationException>(() =>
            services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(cancellationToken));

        exception.Message.ShouldContain(key);
        exception.Message.ShouldContain(variable);
    }

    [Fact]
    public async Task Short_mcp_token_fails_startup_without_showing_the_token()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        const string invented = "invented-short-token-value";
        IConfiguration configuration = ConfigurationTestHost.BuildConfiguration(
            flatEnvironment: new Dictionary<string, string> { ["EXPLORER_MCP_TOKEN"] = invented });
        using ServiceProvider services = ConfigurationTestHost.BuildServices(configuration);

        OptionsValidationException exception = await Should.ThrowAsync<OptionsValidationException>(() =>
            services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(cancellationToken));

        exception.Message.ShouldContain("Explorer:McpToken (EXPLORER_MCP_TOKEN) must be at least 32 characters");
        exception.Message.ShouldContain($"got {invented.Length}");
        exception.Message.ShouldNotContain(invented);
    }

    /// <summary>
    /// The HTTP stack trims header values, so a token with surrounding whitespace could never match.
    /// </summary>
    [Theory]
    [InlineData(" ", "")]
    [InlineData("", " ")]
    [InlineData("\t", "")]
    [InlineData("", "\n")]
    public async Task Mcp_token_with_surrounding_whitespace_fails_startup_without_showing_the_token(string before,
        string after)
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        const string invented = "invented-token-with-whitespace-0123456789abcdef";
        IConfiguration configuration = ConfigurationTestHost.BuildConfiguration(
            flatEnvironment: new Dictionary<string, string> { ["EXPLORER_MCP_TOKEN"] = before + invented + after });
        using ServiceProvider services = ConfigurationTestHost.BuildServices(configuration);

        OptionsValidationException exception = await Should.ThrowAsync<OptionsValidationException>(() =>
            services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(cancellationToken));

        exception.Message.ShouldContain(
            "Explorer:McpToken (EXPLORER_MCP_TOKEN) must not start or end with whitespace");
        exception.Message.ShouldNotContain(invented);
    }

    [Fact]
    public void Explorer_options_as_text_never_show_the_token()
    {
        const string invented = "invented-token-for-to-string-0123456789abcdef";
        ExplorerOptions with = TestOptions.Explorer() with { McpToken = invented };
        ExplorerOptions without = TestOptions.Explorer();

        with.ToString().ShouldNotContain(invented);
        $"{with}".ShouldNotContain(invented);
        with.ToString().ShouldBe(
            "ExplorerOptions { HttpPort = 8390, ReadOnly = False, RefreshSeconds = 5, McpEnabled = False, " +
            "McpToken = (set), McpAllowedHosts = localhost;127.0.0.1;[::1] }");
        without.ToString().ShouldContain("McpToken = (not set)");
    }

    [Fact]
    public async Task Boundary_values_are_valid()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        IConfiguration configuration = ConfigurationTestHost.BuildConfiguration(
            flatEnvironment: new Dictionary<string, string>
            {
                ["EMULATOR_AMQP_PORT"] = "1",
                ["EMULATOR_HTTP_PORT"] = "65535",
                ["EXPLORER_HTTP_PORT"] = "65535",
                ["EXPLORER_REFRESH_SECONDS"] = "3600",
                ["EXPLORER_MCP_TOKEN"] = new string('t', 32)
            });
        using ServiceProvider services = ConfigurationTestHost.BuildServices(configuration);

        await Should.NotThrowAsync(() =>
            services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(cancellationToken));
    }

    [Fact]
    public async Task Default_configuration_is_valid()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        using ServiceProvider services =
            ConfigurationTestHost.BuildServices(ConfigurationTestHost.BuildConfiguration());

        await Should.NotThrowAsync(() =>
            services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(cancellationToken));
    }
}
