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
        _module = _interop.SetupModule(BrowserScript.ModulePath);
        _module.Setup<bool>("write", _ => true).SetResult(true);
        _module.Setup<BrowserTimeZone?>("timeZone").SetResult(null);
    }

    [Fact]
    public async Task Nothing_stored_gives_the_defaults()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        UiSettings settings = await LoadAsync();

        settings.Theme.ShouldBe(ThemeChoice.System);
        settings.DetailCollapsed.ShouldBeFalse();
        settings.Loaded.ShouldBeTrue();
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("TRUE", false)]
    [InlineData("1", false)]
    [InlineData("", false)]
    public async Task The_stored_collapsed_state_is_read_and_a_damaged_one_means_open(string stored, bool expected)
    {
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] == "detail-collapsed").SetResult(stored);
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] != "detail-collapsed").SetResult(null);

        UiSettings settings = await LoadAsync();

        settings.DetailCollapsed.ShouldBe(expected);
    }

    [Fact]
    public async Task Collapsing_the_message_panel_keeps_it_stores_it_and_raises_changed()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        UiSettings settings = await LoadAsync();
        int changed = 0;
        settings.Changed += () => changed++;

        await settings.SetDetailCollapsedAsync(true);

        settings.DetailCollapsed.ShouldBeTrue();
        changed.ShouldBe(1);
        _module.VerifyInvoke("write").Arguments.ShouldBe(["detail-collapsed", "true"]);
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
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] != "theme").SetResult(null);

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

    [Theory]
    [InlineData(null, TimeDisplay.Local)]
    [InlineData("local", TimeDisplay.Local)]
    [InlineData("utc", TimeDisplay.Utc)]
    [InlineData("UTC+2", TimeDisplay.Local)]
    public async Task The_stored_time_display_is_read_and_a_damaged_one_falls_back(string? stored, TimeDisplay expected)
    {
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] == "time").SetResult(stored);
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] != "time").SetResult(null);

        UiSettings settings = await LoadAsync();

        settings.Time.ShouldBe(expected);
    }

    [Fact]
    public async Task Choosing_utc_stores_it()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        UiSettings settings = await LoadAsync();

        await settings.SetTimeAsync(TimeDisplay.Utc);

        settings.Time.ShouldBe(TimeDisplay.Utc);
        _module.VerifyInvoke("write").Arguments.ShouldBe(["time", "utc"]);
    }

    [Fact]
    public async Task The_browser_zone_is_resolved_by_its_name()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        _module.Setup<BrowserTimeZone?>("timeZone").SetResult(new BrowserTimeZone("Asia/Tokyo", 540));

        UiSettings settings = await LoadAsync();

        settings.Zone!.BaseUtcOffset.ShouldBe(TimeSpan.FromHours(9));
        settings.ZoneLabel.ShouldBe("Asia/Tokyo");
    }

    [Theory]
    [InlineData("Not/AZone", 330, "UTC+05:30")]
    [InlineData(null, -180, "UTC-03:00")]
    [InlineData("", 0, "UTC+00:00")]
    public void A_zone_the_server_does_not_know_falls_back_to_the_browser_offset(string? name, int offsetMinutes,
        string label)
    {
        (TimeZoneInfo? zone, string? zoneLabel) = UiSettings.ResolveZone(new BrowserTimeZone(name, offsetMinutes));

        zone!.BaseUtcOffset.ShouldBe(TimeSpan.FromMinutes(offsetMinutes));
        zoneLabel.ShouldBe(label);
    }

    [Fact]
    public void An_unknown_browser_zone_leaves_the_zone_unknown()
    {
        UiSettings.ResolveZone(null).ShouldBe((null, null));
    }

    [Fact]
    public async Task An_old_stored_page_size_is_neither_read_nor_removed()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        await LoadAsync();

        _module.Invocations.Select(call => call.Arguments.FirstOrDefault() as string).ShouldNotContain("page-size");
        _module.VerifyNotInvoke("write");
    }

    [Fact]
    public async Task Loading_twice_reads_once()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        UiSettings settings = new(new BrowserScript(_interop.JSRuntime, NullLogger<BrowserScript>.Instance));

        await settings.LoadAsync();
        await settings.LoadAsync();

        _module.VerifyInvoke("timeZone", 1);
    }

    private async Task<UiSettings> LoadAsync()
    {
        UiSettings settings = new(new BrowserScript(_interop.JSRuntime, NullLogger<BrowserScript>.Instance));
        await settings.LoadAsync();
        return settings;
    }
}
