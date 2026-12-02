using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using ServiceBusEmulatorExplorer.Components.Layout;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Layout;

public sealed class SettingsPanelTests : ExplorerComponentTest
{
    private readonly IThemeService _themes = Substitute.For<IThemeService>();

    private readonly BunitJSModuleInterop _module;

    public SettingsPanelTests()
    {
        Services.AddSingleton(_themes);
        _module = JSInterop.SetupModule(UiSettings.ModulePath);
        _module.Setup<bool>("write", _ => true).SetResult(true);
    }

    [Fact]
    public void Theme_defaults_to_system()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        IRenderedComponent<SettingsPanel> panel = RenderPanel();

        panel.WaitForAssertion(() => CheckedTheme(panel).ShouldBe("System"));
    }

    [Fact]
    public void The_stored_theme_is_checked()
    {
        _module.Setup<string?>("read", _ => true).SetResult("dark");

        IRenderedComponent<SettingsPanel> panel = RenderPanel();

        panel.WaitForAssertion(() => CheckedTheme(panel).ShouldBe("Dark"));
    }

    [Fact]
    public void A_damaged_stored_theme_shows_the_default()
    {
        _module.Setup<string?>("read", _ => true).SetResult("{\"mode\":");

        IRenderedComponent<SettingsPanel> panel = RenderPanel();

        panel.WaitForAssertion(() => CheckedTheme(panel).ShouldBe("System"));
    }

    [Theory]
    [InlineData("Light", ThemeMode.Light, "light")]
    [InlineData("Dark", ThemeMode.Dark, "dark")]
    [InlineData("System", ThemeMode.System, "system")]
    public async Task Choosing_a_theme_applies_it_at_once_and_stores_it(string choice, ThemeMode mode, string stored)
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SettingsPanel> panel = RenderPanel();

        await panel.InvokeAsync(() => panel.Find($"input[name='theme'][value='{choice}']").Change(true));

        await _themes.Received(1).SetThemeAsync(mode);
        _module.VerifyInvoke("write").Arguments.ShouldBe(["theme", stored]);
        CheckedTheme(panel).ShouldBe(choice);
    }

    [Fact]
    public async Task The_close_button_closes_the_panel()
    {
        IRenderedComponent<SettingsPanel> panel = RenderPanel();

        await panel.InvokeAsync(() => panel.FindComponents<FluentButton>()
            .Single(button => button.Markup.Contains("Close")).Instance.OnClick.InvokeAsync());

        IRenderedComponent<FluentProviders> providers = _providers!;
        providers.WaitForAssertion(() => providers.FindComponents<SettingsPanel>().ShouldBeEmpty());
    }

    [Fact]
    public async Task Escape_closes_the_panel()
    {
        IRenderedComponent<SettingsPanel> panel = RenderPanel();

        await panel.InvokeAsync(() => panel.Find(".settings-panel").KeyDown("Escape"));

        IRenderedComponent<FluentProviders> providers = _providers!;
        providers.WaitForAssertion(() => providers.FindComponents<SettingsPanel>().ShouldBeEmpty());
    }

    private IRenderedComponent<FluentProviders>? _providers;

    /// <summary>
    /// Opens the panel as the app does: through the dialog service, as a drawer.
    /// </summary>
    private IRenderedComponent<SettingsPanel> RenderPanel()
    {
        _providers = Render<FluentProviders>();
        IDialogService dialogs = Services.GetRequiredService<IDialogService>();
        _ = _providers.InvokeAsync(() => dialogs.ShowDrawerAsync<SettingsPanel>(options => options.Modal = true));
        _providers.WaitForAssertion(() => _providers.FindComponents<SettingsPanel>().Count.ShouldBe(1));
        return _providers.FindComponent<SettingsPanel>();
    }

    private static string? CheckedTheme(IRenderedComponent<SettingsPanel> panel)
    {
        return panel.FindAll("input[name='theme']").SingleOrDefault(input => input.HasAttribute("checked"))
            ?.GetAttribute("value");
    }
}
