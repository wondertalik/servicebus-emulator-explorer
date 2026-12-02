using System.Reflection;
using System.Text.Json;
using Bogus;
using Microsoft.Extensions.Configuration;
using ServiceBusEmulatorExplorer.Configuration;

namespace ServiceBusEmulatorExplorer.UnitTests.Configuration;

public sealed class OptionsBindingTests
{
    // Invented for the test; not a credential anywhere.
    private const string InventedToken = "test-only-token-0123456789abcdef0123456789";

    private readonly Faker _faker = new() { Random = new Randomizer(20261201) };

    [Fact]
    public void Defaults_come_from_appsettings_json()
    {
        IConfiguration configuration = ConfigurationTestHost.BuildConfiguration();

        ConfigurationTestHost.Emulator(configuration).ShouldBe(new EmulatorOptions
        {
            Host = "localhost",
            AmqpPort = 5672,
            HttpPort = 5300
        });
        ConfigurationTestHost.Explorer(configuration).ShouldBe(new ExplorerOptions
        {
            HttpPort = 8080,
            ReadOnly = false,
            RefreshSeconds = 5,
            McpEnabled = false,
            McpToken = "",
            McpAllowedHosts = "localhost;127.0.0.1;[::1]"
        });
    }

    [Fact]
    public void Appsettings_json_lists_exactly_the_options_keys()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(ConfigurationTestHost.AppSettingsPath));
        string[] fileKeys = document.RootElement.EnumerateObject()
            .SelectMany(section => section.Value.EnumerateObject().Select(setting => $"{section.Name}:{setting.Name}"))
            .Order()
            .ToArray();

        string[] optionsKeys = OptionsKeys<EmulatorOptions>(EmulatorOptions.SectionName)
            .Concat(OptionsKeys<ExplorerOptions>(ExplorerOptions.SectionName))
            .Order()
            .ToArray();

        fileKeys.ShouldBe(optionsKeys);
    }

    [Fact]
    public void Every_options_member_has_a_flat_variable()
    {
        string[] mappedKeys = ExplorerSettings.All.Select(setting => setting.Key).Order().ToArray();

        string[] optionsKeys = OptionsKeys<EmulatorOptions>(EmulatorOptions.SectionName)
            .Concat(OptionsKeys<ExplorerOptions>(ExplorerOptions.SectionName))
            .Order()
            .ToArray();

        mappedKeys.ShouldBe(optionsKeys);
    }

    [Fact]
    public void Readme_configuration_table_lists_every_setting_with_its_variable_and_default()
    {
        IConfiguration appSettings = new ConfigurationBuilder()
            .AddJsonFile(ConfigurationTestHost.AppSettingsPath, optional: false)
            .Build();
        string[] expected = ExplorerSettings.All
            .Select(setting => $"{setting.Key} {setting.Variable} {appSettings[setting.Key]?.ToLowerInvariant()}")
            .ToArray();

        string[] table = File.ReadAllLines(Path.Combine(ConfigurationTestHost.RepositoryRoot, "README.md"))
            .SkipWhile(line => !line.StartsWith("| Setting (`appsettings.json`)", StringComparison.Ordinal))
            .Skip(2)
            .TakeWhile(line => line.StartsWith('|'))
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries))
            .Select(cells => $"{cells[1].Trim('`')} {cells[2].Trim('`')} {DefaultCell(cells[3])}")
            .ToArray();

        table.ShouldBe(expected);
    }

    [Fact]
    public void Flat_variables_override_every_emulator_setting()
    {
        string host = _faker.Internet.DomainWord();
        int amqpPort = _faker.Random.Int(1, 65535);
        int httpPort = _faker.Random.Int(1, 65535);

        IConfiguration configuration = ConfigurationTestHost.BuildConfiguration(
            flatEnvironment: new Dictionary<string, string>
            {
                ["EMULATOR_HOST"] = host,
                ["EMULATOR_AMQP_PORT"] = amqpPort.ToString(),
                ["EMULATOR_HTTP_PORT"] = httpPort.ToString()
            });

        ConfigurationTestHost.Emulator(configuration).ShouldBe(new EmulatorOptions
        {
            Host = host,
            AmqpPort = amqpPort,
            HttpPort = httpPort
        });
    }

    [Fact]
    public void Flat_variables_override_every_explorer_setting()
    {
        int httpPort = _faker.Random.Int(1, 65535);
        int refreshSeconds = _faker.Random.Int(1, 3600);

        IConfiguration configuration = ConfigurationTestHost.BuildConfiguration(
            flatEnvironment: new Dictionary<string, string>
            {
                ["EXPLORER_HTTP_PORT"] = httpPort.ToString(),
                ["EXPLORER_READONLY"] = "true",
                ["EXPLORER_REFRESH_SECONDS"] = refreshSeconds.ToString(),
                ["EXPLORER_MCP_ENABLED"] = "true",
                ["EXPLORER_MCP_TOKEN"] = InventedToken,
                ["EXPLORER_MCP_ALLOWED_HOSTS"] = "localhost;explorer"
            });

        ConfigurationTestHost.Explorer(configuration).ShouldBe(new ExplorerOptions
        {
            HttpPort = httpPort,
            ReadOnly = true,
            RefreshSeconds = refreshSeconds,
            McpEnabled = true,
            McpToken = InventedToken,
            McpAllowedHosts = "localhost;explorer"
        });
    }

    [Fact]
    public void Standard_keys_override_appsettings_json()
    {
        IConfiguration configuration = ConfigurationTestHost.BuildConfiguration(new Dictionary<string, string?>
        {
            ["Emulator:Host"] = "standard-host"
        });

        ConfigurationTestHost.Emulator(configuration).Host.ShouldBe("standard-host");
    }

    [Fact]
    public void Flat_variable_wins_over_the_standard_key()
    {
        IConfiguration configuration = ConfigurationTestHost.BuildConfiguration(
            new Dictionary<string, string?> { ["Emulator:AmqpPort"] = "6000" },
            new Dictionary<string, string> { ["EMULATOR_AMQP_PORT"] = "7000" });

        ConfigurationTestHost.Emulator(configuration).AmqpPort.ShouldBe(7000);
    }

    [Fact]
    public void Unset_flat_variables_leave_lower_sources_alone()
    {
        IConfiguration configuration = ConfigurationTestHost.BuildConfiguration(
            new Dictionary<string, string?> { ["Explorer:RefreshSeconds"] = "30" });

        ConfigurationTestHost.Explorer(configuration).RefreshSeconds.ShouldBe(30);
    }

    /// <summary>
    /// A README default cell: a code span, or "(empty)" for an empty string.
    /// </summary>
    private static string DefaultCell(string cell)
    {
        return cell == "(empty)" ? "" : cell.Trim('`');
    }

    private static IEnumerable<string> OptionsKeys<T>(string section)
    {
        return typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanWrite)
            .Select(property => $"{section}:{property.Name}");
    }
}
