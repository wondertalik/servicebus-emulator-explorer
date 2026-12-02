using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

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
        { "EXPLORER_REFRESH_SECONDS", "3601", "Explorer:RefreshSeconds" }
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
    public async Task Boundary_values_are_valid()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        IConfiguration configuration = ConfigurationTestHost.BuildConfiguration(
            flatEnvironment: new Dictionary<string, string>
            {
                ["EMULATOR_AMQP_PORT"] = "1",
                ["EMULATOR_HTTP_PORT"] = "65535",
                ["EXPLORER_HTTP_PORT"] = "65535",
                ["EXPLORER_REFRESH_SECONDS"] = "3600"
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
