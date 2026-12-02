using Bunit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class UiSettingsTests
{
    private readonly BunitJSInterop _interop = new();

    private readonly BunitJSModuleInterop _module;

    public UiSettingsTests()
    {
        _module = _interop.SetupModule(UiSettings.ModulePath);
        _module.Setup<bool>("write", _ => true).SetResult(true);
    }

    [Fact]
    public async Task Nothing_stored_gives_the_defaults()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        UiSettings settings = await LoadAsync();

        settings.Theme.ShouldBe(ThemeChoice.System);
    }

    [Theory]
    [InlineData("light", ThemeChoice.Light)]
    [InlineData("dark", ThemeChoice.Dark)]
    [InlineData("system", ThemeChoice.System)]
    [InlineData("purple", ThemeChoice.System)]
    [InlineData("Dark", ThemeChoice.System)]
    [InlineData("1", ThemeChoice.System)]
    [InlineData("", ThemeChoice.System)]
    public async Task A_stored_theme_is_read_and_a_damaged_one_falls_back(string stored, ThemeChoice expected)
    {
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] == "theme").SetResult(stored);

        UiSettings settings = await LoadAsync();

        settings.Theme.ShouldBe(expected);
    }

    [Fact]
    public async Task Storage_that_throws_gives_the_defaults()
    {
        _module.Setup<string?>("read", _ => true).SetException(new JSException("blocked"));

        UiSettings settings = await LoadAsync();

        settings.Theme.ShouldBe(ThemeChoice.System);
    }

    [Fact]
    public async Task Choosing_a_theme_keeps_it_stores_it_and_raises_changed()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        UiSettings settings = await LoadAsync();
        int changes = 0;
        settings.Changed += () => changes++;

        await settings.SetThemeAsync(ThemeChoice.Dark);

        settings.Theme.ShouldBe(ThemeChoice.Dark);
        changes.ShouldBe(1);
        _module.VerifyInvoke("write").Arguments.ShouldBe(["theme", "dark"]);
    }

    [Fact]
    public async Task Loading_twice_reads_once()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        UiSettings settings = new(_interop.JSRuntime, NullLogger<UiSettings>.Instance);

        await settings.LoadAsync();
        await settings.LoadAsync();

        _module.VerifyInvoke("read", 1);
    }

    private async Task<UiSettings> LoadAsync()
    {
        UiSettings settings = new(_interop.JSRuntime, NullLogger<UiSettings>.Instance);
        await settings.LoadAsync();
        return settings;
    }
}
