using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Shared;

public sealed class SendDialogTests : ExplorerComponentTest
{
    private readonly BunitJSModuleInterop _module;

    public SendDialogTests()
    {
        _module = JSInterop.SetupModule(BrowserScript.ModulePath);
        _module.Setup<bool>("write", _ => true).SetResult(true);
        _module.Setup<BrowserTimeZone?>("timeZone").SetResult(new BrowserTimeZone("Asia/Tokyo", 540));
    }

    [Theory]
    [InlineData("utc", "Scheduled a message on queue orders for 2026-12-02 18:00:00 UTC.")]
    [InlineData("local",
        "Scheduled a message on queue orders for 2026-12-03 03:00:00 local time (2026-12-02 18:00:00 UTC).")]
    public async Task Scheduled_confirmation_names_the_form_of_the_time(string time, string expected)
    {
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] == "time").SetResult(time);
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] != "time").SetResult(null);
        await Services.GetRequiredService<UiSettings>().LoadAsync();

        SendConfirmation? sent = await ScheduleAsync("2026-12-02T18:00:00");

        sent.ShouldBe(new SendConfirmation("Message scheduled", expected));
    }

    [Fact]
    public async Task Scheduled_confirmation_is_in_utc_while_the_browser_zone_is_unknown()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        _module.Setup<BrowserTimeZone?>("timeZone").SetResult(null);
        await Services.GetRequiredService<UiSettings>().LoadAsync();

        SendConfirmation? sent = await ScheduleAsync("2026-12-02T18:00:00");

        sent.ShouldBe(new SendConfirmation("Message scheduled",
            "Scheduled a message on queue orders for 2026-12-02 18:00:00 UTC."));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Session_id_is_shown_and_marked_as_required_only_for_a_session_queue(bool requiresSession)
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        IRenderedComponent<SendDialog> dialog = Render<SendDialog>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders"))
            .Add(component => component.RequiresSession, requiresSession));

        // The Fluent field shows a red star after a label that carries the required attribute.
        string[] required = [.. dialog.FindAll("label[required]").Select(label => label.TextContent)];
        required.ShouldBe(requiresSession ? ["Body", "Session ID"] : ["Body"]);
    }

    [Fact]
    public async Task Body_is_marked_as_required_only_while_the_content_type_is_json()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendDialog> dialog = Render<SendDialog>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        IRenderedComponent<FluentTextInput> contentType = dialog.FindComponents<FluentTextInput>()
            .Single(input => input.Instance.Label == "Content type");

        dialog.FindAll("label[required]").ShouldHaveSingleItem().TextContent.ShouldBe("Body");
        await dialog.InvokeAsync(() => contentType.Instance.ValueChanged.InvokeAsync("text/plain"));

        // Any body, an empty one too, is accepted with another content type.
        dialog.FindAll("label[required]").ShouldBeEmpty();
    }

    private async Task<SendConfirmation?> ScheduleAsync(string utc)
    {
        SendConfirmation? sent = null;
        IRenderedComponent<SendDialog> dialog = Render<SendDialog>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders"))
            .Add(component => component.OnSent, text => sent = text));
        await dialog.InvokeAsync(() =>
            dialog.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{\"orderId\":7}"));
        dialog.Find("input[type=datetime-local]").Input(utc);

        IRenderedComponent<FluentButton> send = dialog.FindComponents<FluentButton>()
            .Single(button => button.Instance.Appearance == ButtonAppearance.Primary);
        await dialog.InvokeAsync(() => send.Instance.OnClick.InvokeAsync());
        return sent;
    }
}
