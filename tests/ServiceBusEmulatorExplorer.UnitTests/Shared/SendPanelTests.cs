using Microsoft.JSInterop;
using Microsoft.AspNetCore.Components;
using Azure.Messaging.ServiceBus;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Shared;

public sealed class SendPanelTests : ExplorerComponentTest
{
    private readonly BunitJSModuleInterop _module;

    private readonly ITestContextAccessor _testContextAccessor;

    public SendPanelTests(ITestContextAccessor testContextAccessor)
    {
        _testContextAccessor = testContextAccessor;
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

        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders"))
            .Add(component => component.RequiresSession, requiresSession));

        // The Fluent field shows a red star after a label that carries the required attribute.
        string[] required = [.. panel.FindAll("label[required]").Select(label => label.TextContent)];
        required.ShouldBe(requiresSession ? ["Message body", "Session ID"] : ["Message body"]);
    }

    [Fact]
    public async Task Body_is_marked_as_required_only_while_the_content_type_is_json()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        panel.FindAll("label[required]").ShouldHaveSingleItem().TextContent.ShouldBe("Message body");
        await ChooseContentTypeAsync(panel, "text/plain");

        // Any body, an empty one too, is accepted with another content type.
        panel.FindAll("label[required]").ShouldBeEmpty();
    }

    [Fact]
    public void Panel_is_a_side_panel_titled_with_the_target_and_no_backdrop()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        panel.Find("aside.side-panel.send-panel").GetAttribute("role").ShouldBe("dialog");
        panel.Find("h2").TextContent.ShouldBe("Send messages to queue orders");
        panel.FindAll(".dialog-backdrop").ShouldBeEmpty();
        panel.FindAll(".dialog-note").ShouldBeEmpty();
    }

    [Fact]
    public void Panel_for_a_topic_says_that_every_matching_subscription_gets_a_copy()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Topic("events")));

        panel.Find("h2").TextContent.ShouldBe("Send messages to topic events");
        panel.Find(".dialog-note").TextContent.ShouldContain("Every subscription of the topic whose rules match");
    }

    [Fact]
    public async Task Escape_the_close_button_and_cancel_each_close_the_panel()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        int closed = 0;
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders"))
            .Add(component => component.OnClose, () => closed++));

        await panel.Find("aside").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        await panel.Find("button.side-panel-close").ClickAsync(new MouseEventArgs());
        IRenderedComponent<FluentButton> cancel = panel.FindComponents<FluentButton>()
            .Single(button => button.Find("fluent-button").TextContent.Trim() == "Cancel");
        await panel.InvokeAsync(() => cancel.Instance.OnClick.InvokeAsync());

        closed.ShouldBe(3);
    }

    [Fact]
    public void Content_type_body_broker_and_custom_properties_come_in_the_portal_order()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        string markup = panel.Find(".side-panel-body").InnerHtml;
        int contentType = markup.IndexOf("Content type", StringComparison.Ordinal);
        int body = markup.IndexOf("Message body", StringComparison.Ordinal);
        int broker = markup.IndexOf("Broker properties", StringComparison.Ordinal);
        int custom = markup.IndexOf("Custom properties", StringComparison.Ordinal);
        contentType.ShouldBeGreaterThanOrEqualTo(0);
        body.ShouldBeGreaterThan(contentType);
        broker.ShouldBeGreaterThan(body);
        custom.ShouldBeGreaterThan(broker);
        panel.FindAll(".side-panel-body .side-panel-actions").ShouldBeEmpty();
        panel.Find("aside > .side-panel-actions");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Broker_properties_start_folded_unless_the_queue_needs_a_session(bool requiresSession)
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders"))
            .Add(component => component.RequiresSession, requiresSession));

        panel.Find("details.broker-properties").HasAttribute("open").ShouldBe(requiresSession);
        panel.Find("details.custom-properties").HasAttribute("open").ShouldBeTrue();
    }

    [Fact]
    public async Task Time_to_live_is_sent_only_while_its_checkbox_is_ticked()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        await panel.InvokeAsync(() =>
            panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{\"orderId\":7}"));

        panel.FindComponents<FluentTextInput>()
            .ShouldNotContain(input => input.Instance.Label!.StartsWith("Time to live"));
        panel.Find("input.set-time-to-live").Change(true);
        IRenderedComponent<FluentTextInput> timeToLive = panel.FindComponents<FluentTextInput>()
            .Single(input => input.Instance.Label!.StartsWith("Time to live"));
        await panel.InvokeAsync(() => timeToLive.Instance.ValueChanged.InvokeAsync("00:10:00"));
        panel.Find("input.set-time-to-live").Change(false);
        await ClickSendAsync(panel);

        await Messages.Received(1).SendAsync(SendTarget.Queue("orders"),
            Arg.Is<OutgoingMessage>(message => message.TimeToLive == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ticked_time_to_live_is_sent()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        await panel.InvokeAsync(() =>
            panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{\"orderId\":7}"));

        panel.Find("input.set-time-to-live").Change(true);
        IRenderedComponent<FluentTextInput> timeToLive = panel.FindComponents<FluentTextInput>()
            .Single(input => input.Instance.Label!.StartsWith("Time to live"));
        await panel.InvokeAsync(() => timeToLive.Instance.ValueChanged.InvokeAsync("00:10:00"));
        await ClickSendAsync(panel);

        await Messages.Received(1).SendAsync(SendTarget.Queue("orders"),
            Arg.Is<OutgoingMessage>(message => message.TimeToLive == TimeSpan.FromMinutes(10)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Scheduled_enqueue_time_field_appears_only_after_its_checkbox_is_ticked()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        panel.FindAll("input[type=datetime-local]").ShouldBeEmpty();
        panel.Find("input.set-scheduled").Change(true);

        panel.FindAll("input[type=datetime-local]").ShouldHaveSingleItem();
    }

    [Fact]
    public void Opening_the_panel_moves_focus_to_the_panel_itself_not_to_a_field()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters =>
            parameters.Add(component => component.Target, SendTarget.Queue("orders")));

        // A field focused from code shows its focus ring at once; the panel is reached by Escape and Tab alike.
        JSInterop.VerifyFocusAsyncInvoke().Arguments[0].ShouldBeOfType<ElementReference>();
        JSInterop.Invocations.Count(invocation =>
                invocation.Identifier.Contains("focus", StringComparison.OrdinalIgnoreCase))
            .ShouldBe(1);
        panel.Find("aside").GetAttribute("tabindex").ShouldBe("-1");
    }

    [Fact]
    public void Panel_opens_at_44rem_when_no_width_is_stored()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        panel.WaitForAssertion(() =>
            panel.Find("aside").GetAttribute("style").ShouldBe("--send-panel-width: 44rem"));
    }

    [Fact]
    public void Panel_opens_at_the_stored_width_clamped_to_90_percent_of_the_window()
    {
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] == "sendPanelWidth").SetResult("95");
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] != "sendPanelWidth").SetResult(null);
        _module.Setup<double?>("viewportRem").SetResult(100);

        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        panel.WaitForAssertion(() =>
            panel.Find("aside").GetAttribute("style").ShouldBe("--send-panel-width: 90rem"));
    }

    [Fact]
    public void Resize_handle_is_a_focusable_vertical_separator_that_announces_the_width()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        _module.Setup<double?>("viewportRem").SetResult(100);

        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        panel.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement handle = panel.Find(".panel-resizer");
            handle.GetAttribute("role").ShouldBe("separator");
            handle.GetAttribute("aria-orientation").ShouldBe("vertical");
            handle.GetAttribute("tabindex").ShouldBe("0");
            handle.GetAttribute("aria-label").ShouldBe("Resize the panel");
            handle.GetAttribute("aria-valuemin").ShouldBe("26");
            handle.GetAttribute("aria-valuemax").ShouldBe("90");
            handle.GetAttribute("aria-valuenow").ShouldBe("44");
        });
        _module.VerifyInvoke("trackResize");
    }

    [Fact]
    public async Task Left_arrow_widens_the_panel_by_2rem_and_stores_the_width()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        _module.Setup<double?>("viewportRem").SetResult(100);
        _module.Setup<bool>("write", _ => true).SetResult(true);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        panel.WaitForAssertion(() => panel.Find(".panel-resizer").GetAttribute("aria-valuemax").ShouldBe("90"));

        await panel.Find(".panel-resizer").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowLeft" });

        panel.Find("aside").GetAttribute("style").ShouldBe("--send-panel-width: 46rem");
        panel.Find(".panel-resizer").GetAttribute("aria-valuenow").ShouldBe("46");
        _module.Invocations["write"].ShouldContain(call =>
            (string?) call.Arguments[0] == "sendPanelWidth" && (string?) call.Arguments[1] == "46");
    }

    [Fact]
    public async Task Right_arrow_narrows_the_panel_but_not_below_26rem()
    {
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] == "sendPanelWidth").SetResult("27");
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] != "sendPanelWidth").SetResult(null);
        _module.Setup<double?>("viewportRem").SetResult(100);
        _module.Setup<bool>("write", _ => true).SetResult(true);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        panel.WaitForAssertion(() => panel.Find(".panel-resizer").GetAttribute("aria-valuenow").ShouldBe("27"));

        await panel.Find(".panel-resizer").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowRight" });
        await panel.Find(".panel-resizer").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowRight" });

        panel.Find("aside").GetAttribute("style").ShouldBe("--send-panel-width: 26rem");
    }

    [Fact]
    public async Task Escape_on_the_resize_handle_still_closes_the_panel()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        int closed = 0;
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders"))
            .Add(component => component.OnClose, () => closed++));

        await panel.Find(".panel-resizer").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        closed.ShouldBe(1);
    }

    [Fact]
    public async Task A_finished_drag_is_clamped_and_stored()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        _module.Setup<double?>("viewportRem").SetResult(100);
        _module.Setup<bool>("write", _ => true).SetResult(true);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        panel.WaitForAssertion(() => panel.Find(".panel-resizer").GetAttribute("aria-valuemax").ShouldBe("90"));

        await panel.InvokeAsync(() => panel.Instance.ResizedAsync(120));

        panel.Find("aside").GetAttribute("style").ShouldBe("--send-panel-width: 90rem");
        _module.Invocations["write"].ShouldContain(call =>
            (string?) call.Arguments[0] == "sendPanelWidth" && (string?) call.Arguments[1] == "90");
    }

    [Fact]
    public void Content_type_is_a_list_of_three_types_and_other_with_json_chosen()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        FluentSelect<string, string> select = ContentTypeSelect(panel).Instance;
        select.Label.ShouldBe("Content type");
        select.Items.ShouldBe(["text/plain", "application/xml", "application/json", "Other…"]);
        select.Value.ShouldBe("application/json");
        panel.FindComponents<FluentTextInput>()
            .ShouldNotContain(input => input.Instance.Label == "Custom content type");
    }

    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/xml")]
    public async Task A_chosen_content_type_is_sent(string contentType)
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        await panel.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("hello"));

        await ChooseContentTypeAsync(panel, contentType);
        await ClickSendAsync(panel);

        await Messages.Received(1).SendAsync(SendTarget.Queue("orders"),
            Arg.Is<OutgoingMessage>(message => message.ContentType == contentType), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Other_shows_a_field_whose_json_type_is_still_checked_as_json()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        await panel.InvokeAsync(() =>
            panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{\"id\":"));

        await ChooseContentTypeAsync(panel, "Other…");
        await panel.InvokeAsync(() => CustomContentType(panel).Instance.ValueChanged
            .InvokeAsync("application/cloudevents+json"));
        await ClickSendAsync(panel);

        panel.FindAll("label[required]").Select(label => label.TextContent).ShouldContain("Message body");
        panel.Markup.ShouldContain("not valid JSON");
        await Messages.DidNotReceive()
            .SendAsync(Arg.Any<SendTarget>(), Arg.Any<OutgoingMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_typed_custom_content_type_is_sent_as_typed()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        await panel.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("a,b"));

        await ChooseContentTypeAsync(panel, "Other…");
        await panel.InvokeAsync(() => CustomContentType(panel).Instance.ValueChanged.InvokeAsync("text/csv"));
        await ClickSendAsync(panel);

        await Messages.Received(1).SendAsync(SendTarget.Queue("orders"),
            Arg.Is<OutgoingMessage>(message => message.ContentType == "text/csv"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_empty_custom_content_type_sends_none()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        await panel.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("hello"));

        await ChooseContentTypeAsync(panel, "Other…");
        await ClickSendAsync(panel);

        panel.FindAll("label[required]").ShouldBeEmpty();
        await Messages.Received(1).SendAsync(SendTarget.Queue("orders"),
            Arg.Is<OutgoingMessage>(message => message.ContentType == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Upload_row_offers_a_browse_button_and_no_file_yet()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        panel.Find(".file-upload").TextContent.ShouldContain("Upload file");
        panel.Find(".file-upload").TextContent.ShouldContain("Browse");
        panel.Find(".file-upload input[type=file]");
        panel.FindAll(".file-name").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_json_file_fills_the_body_shows_its_name_and_sets_the_content_type()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        await ChooseContentTypeAsync(panel, "text/plain");

        panel.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("{\"orderId\":7}", "order.json", contentType: "application/json"));

        panel.WaitForAssertion(() =>
        {
            panel.FindComponent<FluentTextArea>().Instance.Value.ShouldBe("{\"orderId\":7}");
            panel.Find(".file-name").TextContent.ShouldBe("order.json");
            ContentTypeSelect(panel).Instance.Value.ShouldBe("application/json");
        });
    }

    [Theory]
    [InlineData("order.xml", "application/xml")]
    [InlineData("NOTES.TXT", "text/plain")]
    [InlineData("rows.csv", "application/json")]
    public void The_file_extension_sets_the_content_type_or_keeps_it(string name, string expected)
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        panel.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("content", name));

        panel.WaitForAssertion(() => ContentTypeSelect(panel).Instance.Value.ShouldBe(expected));
    }

    [Fact]
    public void A_byte_order_mark_is_removed_from_the_body()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        panel.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromBinary([0xEF, 0xBB, 0xBF, (byte) '{', (byte) '}'], "bom.json"));

        panel.WaitForAssertion(() => panel.FindComponent<FluentTextArea>().Instance.Value.ShouldBe("{}"));
    }

    [Fact]
    public async Task A_file_over_256_KB_is_refused_and_the_body_kept()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        await panel.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("kept"));

        panel.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText(new string('a', WriteGuard.MaxMessageBytes + 1), "big.txt"));

        panel.WaitForAssertion(() =>
        {
            panel.Find(".file-warning").TextContent.ShouldBe("big.txt is larger than the emulator's 256 KB limit.");
            panel.FindComponent<FluentTextArea>().Instance.Value.ShouldBe("kept");
            panel.FindAll(".file-name").ShouldBeEmpty();
            ContentTypeSelect(panel).Instance.Value.ShouldBe("application/json");
        });
    }

    [Fact]
    public void A_file_of_exactly_256_KB_is_loaded()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        panel.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText(new string('a', WriteGuard.MaxMessageBytes), "full.txt"));

        panel.WaitForAssertion(() =>
            panel.FindComponent<FluentTextArea>().Instance.Value!.Length.ShouldBe(WriteGuard.MaxMessageBytes));
    }

    [Fact]
    public async Task A_file_that_is_not_utf8_is_refused_and_the_body_kept()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        await panel.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("kept"));

        panel.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromBinary([0x89, 0x50, 0x4E, 0x47, 0xFF, 0xFE], "image.png"));

        panel.WaitForAssertion(() =>
        {
            panel.Find(".file-warning").TextContent.ShouldBe("image.png is not a UTF-8 text file.");
            panel.FindComponent<FluentTextArea>().Instance.Value.ShouldBe("kept");
        });
    }

    [Fact]
    public async Task Clearing_the_file_removes_its_name_and_keeps_the_body()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        panel.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("{}", "order.json"));
        panel.WaitForAssertion(() => panel.Find(".file-name"));

        await panel.Find("button.file-clear").ClickAsync(new MouseEventArgs());

        panel.FindAll(".file-name").ShouldBeEmpty();
        panel.FindComponent<FluentTextArea>().Instance.Value.ShouldBe("{}");
    }

    [Fact]
    public void Neither_the_file_name_nor_its_content_is_logged()
    {
        const string nameMarker = "file-name-marker-7d2a";
        const string contentMarker = "file-content-marker-7d2a";
        CaptureLoggerProvider capture = new();
        Services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(capture));
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));

        panel.FindComponent<InputFile>()
            .UploadFiles(InputFileContent.CreateFromText(contentMarker, nameMarker + ".txt"));
        panel.WaitForAssertion(() => panel.Find(".file-name"));
        panel.FindComponent<InputFile>()
            .UploadFiles(InputFileContent.CreateFromBinary([0xFF, 0xFE], nameMarker + ".bin"));

        panel.WaitForAssertion(() => panel.Find(".file-warning"));
        capture.Entries.ShouldAllBe(entry => !entry.Contains(nameMarker) && !entry.Contains(contentMarker));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Broker_properties_come_in_the_portal_order(bool requiresSession)
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders"))
            .Add(component => component.RequiresSession, requiresSession));

        // With time to live, scheduling and Other… unticked, the broker fields are the only labelled text inputs.
        string?[] labels =
        [
            .. panel.FindComponents<FluentTextInput>().Select(input => input.Instance.Label)
                .Where(label => label is not null)
        ];
        string[] expected =
            ["Correlation ID", "Message ID (optional)", "Reply To", "Reply To Session ID", "Label / Subject", "To"];
        labels.ShouldBe(requiresSession ? [.. expected, "Session ID"] : expected);
    }

    [Fact]
    public async Task Reply_to_to_and_reply_to_session_id_are_sent_and_empty_ones_are_not()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        await panel.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{}"));

        await TypeAsync(panel, "Reply To", "replies");
        await TypeAsync(panel, "To", "billing");
        await ClickSendAsync(panel);

        await Messages.Received(1).SendAsync(SendTarget.Queue("orders"),
            Arg.Is<OutgoingMessage>(message => message.ReplyTo == "replies" && message.To == "billing" &&
                                               string.IsNullOrEmpty(message.ReplyToSessionId)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reply_to_session_id_is_sent()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders")));
        await panel.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{}"));

        await TypeAsync(panel, "Reply To Session ID", "reply-session-1");
        await ClickSendAsync(panel);

        await Messages.Received(1).SendAsync(SendTarget.Queue("orders"),
            Arg.Is<OutgoingMessage>(message => message.ReplyToSessionId == "reply-session-1"),
            Arg.Any<CancellationToken>());
    }

    private static Task TypeAsync(IRenderedComponent<SendPanel> panel, string label, string text)
    {
        IRenderedComponent<FluentTextInput> input =
            panel.FindComponents<FluentTextInput>().Single(candidate => candidate.Instance.Label == label);
        return panel.InvokeAsync(() => input.Instance.ValueChanged.InvokeAsync(text));
    }

    [Fact]
    public async Task Add_custom_property_adds_a_row_of_key_type_and_value_under_headings()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        panel.FindAll(".property-headings").ShouldBeEmpty();

        await AddPropertyAsync(panel, "retries", "Number", "3");

        panel.FindAll(".property-headings span").Select(heading => heading.TextContent)
            .ShouldBe(["Key", "Type", "Value"]);
        PropertyType(panel, 0).Instance.Items.ShouldBe(["String", "Number", "Boolean", "Date"]);
        panel.Find(".property-row:not(.property-headings) fluent-button").GetAttribute("aria-label")
            .ShouldBe("Remove property retries");
    }

    [Fact]
    public async Task A_new_property_is_a_string_by_default()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await AddRowAsync(panel);

        PropertyType(panel, 0).Instance.Value.ShouldBe("String");
    }

    [Fact]
    public async Task Each_property_type_is_sent_with_its_own_value_type()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await panel.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{}"));
        await AddPropertyAsync(panel, "note", "String", "high");
        await AddPropertyAsync(panel, "retries", "Number", "3");
        await AddPropertyAsync(panel, "ratio", "Number", "0.5");
        await AddPropertyAsync(panel, "urgent", "Boolean", "TRUE");
        await AddPropertyAsync(panel, "due", "Date", "2026-12-13T11:00:00+01:00");

        await ClickSendAsync(panel);

        OutgoingMessage sent = (OutgoingMessage) Messages.ReceivedCalls().Single().GetArguments()[1]!;
        sent.ApplicationProperties["note"].ShouldBeOfType<string>().ShouldBe("high");
        sent.ApplicationProperties["retries"].ShouldBeOfType<long>().ShouldBe(3L);
        sent.ApplicationProperties["ratio"].ShouldBeOfType<double>().ShouldBe(0.5d);
        sent.ApplicationProperties["urgent"].ShouldBeOfType<bool>().ShouldBeTrue();
        sent.ApplicationProperties["due"].ShouldBeOfType<DateTimeOffset>()
            .ShouldBe(new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("Number", "value-marker-91c4", "The property \"retries\" is not a number, for example 42 or 2.5.")]
    [InlineData("Number", "", "The property \"retries\" is not a number, for example 42 or 2.5.")]
    [InlineData("Boolean", "value-marker-91c4", "The property \"retries\" is not true or false.")]
    [InlineData("Date", "value-marker-91c4",
        "The property \"retries\" is not a date with Z or an offset, for example 2026-12-13T10:00:00Z.")]
    public async Task A_value_that_does_not_fit_its_type_is_refused_without_repeating_it(string type, string value,
        string refusal)
    {
        CaptureLoggerProvider capture = new();
        Services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(capture));
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await panel.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{}"));
        await AddPropertyAsync(panel, "retries", type, value);

        await ClickSendAsync(panel);

        panel.Find("fluent-message-bar").TextContent.ShouldContain(refusal);
        Messages.ReceivedCalls().ShouldBeEmpty();
        capture.Entries.ShouldAllBe(entry => !entry.Contains("value-marker-91c4"));
    }

    [Fact]
    public async Task Changing_the_type_keeps_the_typed_text()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await AddPropertyAsync(panel, "retries", "String", "3");

        await panel.InvokeAsync(() => PropertyType(panel, 0).Instance.ValueChanged.InvokeAsync("Number"));

        PropertyInput(panel, "Property value", 0).Instance.Value.ShouldBe("3");
    }

    [Fact]
    public async Task A_duplicate_key_is_refused()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await panel.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{}"));
        await AddPropertyAsync(panel, "retries", "String", "a");
        await AddPropertyAsync(panel, "retries", "Number", "1");

        await ClickSendAsync(panel);

        panel.Find("fluent-message-bar").TextContent
            .ShouldContain("The property \"retries\" is listed twice.");
        Messages.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task The_trash_button_removes_its_row()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await AddPropertyAsync(panel, "first", "String", "a");
        await AddPropertyAsync(panel, "second", "String", "b");

        IRenderedComponent<FluentButton> remove = panel.FindComponents<FluentButton>()
            .Single(button => button.Find("fluent-button").GetAttribute("aria-label") == "Remove property first");
        await panel.InvokeAsync(() => remove.Instance.OnClick.InvokeAsync());

        PropertyInput(panel, "Property key", 0).Instance.Value.ShouldBe("second");
        panel.FindComponents<FluentTextInput>().Count(input => input.Instance.AriaLabel == "Property key")
            .ShouldBe(1);
    }

    [Fact]
    public async Task Repeat_send_shows_the_count_and_interval_side_by_side_with_their_defaults()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        panel.FindAll(".repeat-fields").ShouldBeEmpty();

        await TickRepeatAsync(panel);

        panel.FindAll(".repeat-fields fluent-text-input").Count.ShouldBe(2);
        IRenderedComponent<FluentTextInput>[] fields =
        [
            .. panel.FindComponents<FluentTextInput>()
                .Where(input => input.Instance.Label is "Number of messages" or "Interval between messages in ms")
        ];
        fields.Select(field => (field.Instance.Label, field.Instance.Value))
            .ShouldBe([("Number of messages", "1"), ("Interval between messages in ms", "0")]);
    }

    [Fact]
    public async Task Repeat_send_sends_every_copy_with_its_own_message_id_and_reports_the_count()
    {
        SendConfirmation? confirmation = null;
        IRenderedComponent<SendPanel> panel = RenderQueuePanel(sent => confirmation = sent);
        await SetBodyAsync(panel, "{}");
        await TickRepeatAsync(panel);
        await TypeAsync(panel, "Number of messages", "3");

        await ClickSendAsync(panel);

        string?[] ids = [.. SentMessages().Select(message => message.MessageId)];
        ids.Length.ShouldBe(3);
        ids.Where(id => !Guid.TryParse(id, out _)).ShouldBeEmpty();
        ids.Distinct().Count().ShouldBe(3);
        confirmation.ShouldBe(new SendConfirmation("Messages sent", "Sent 3 messages to queue orders."));
    }

    [Fact]
    public async Task A_set_message_id_is_kept_on_every_copy_and_warns_about_duplicate_detection()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, "{}");
        await TypeAsync(panel, "Message ID (optional)", "order-1");
        await TickRepeatAsync(panel);
        await TypeAsync(panel, "Number of messages", "2");

        panel.Find(".repeat-warning").TextContent.ShouldContain("duplicate detection");
        await ClickSendAsync(panel);

        SentMessages().Select(message => message.MessageId).ShouldBe(["order-1", "order-1"]);
    }

    [Fact]
    public async Task Repeat_send_waits_the_interval_between_messages()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, "{}");
        await TickRepeatAsync(panel);
        await TypeAsync(panel, "Number of messages", "3");
        await TypeAsync(panel, "Interval between messages in ms", "500");

        Task sending = ClickSendAsync(panel);

        SentMessages().Length.ShouldBe(1);
        panel.Find(".send-progress").TextContent.ShouldBe("Sent 1 of 3");
        Time.Advance(TimeSpan.FromMilliseconds(499));
        SentMessages().Length.ShouldBe(1);
        Time.Advance(TimeSpan.FromMilliseconds(1));
        panel.WaitForAssertion(() => SentMessages().Length.ShouldBe(2));
        Time.Advance(TimeSpan.FromMilliseconds(500));
        await sending;
        SentMessages().Length.ShouldBe(3);
    }

    [Fact]
    public async Task Stop_ends_the_run_after_the_current_send_and_reports_how_many_were_sent()
    {
        SendConfirmation? confirmation = null;
        IRenderedComponent<SendPanel> panel = RenderQueuePanel(sent => confirmation = sent);
        await SetBodyAsync(panel, "{}");
        await TickRepeatAsync(panel);
        await TypeAsync(panel, "Number of messages", "10");
        await TypeAsync(panel, "Interval between messages in ms", "1000");
        Task sending = ClickSendAsync(panel);
        Time.Advance(TimeSpan.FromSeconds(1));
        panel.WaitForAssertion(() => SentMessages().Length.ShouldBe(2));

        IRenderedComponent<FluentButton> stop = panel.FindComponents<FluentButton>()
            .Single(button => button.Find("fluent-button").TextContent.Trim() == "Stop");
        await panel.InvokeAsync(() => stop.Instance.OnClick.InvokeAsync());
        await sending;

        SentMessages().Length.ShouldBe(2);
        confirmation.ShouldBe(new SendConfirmation("Messages sent", "Sent 2 of 10 messages to queue orders."));
    }

    [Fact]
    public async Task A_broker_error_stops_the_run_keeps_the_panel_open_and_gives_the_count()
    {
        SendConfirmation? confirmation = null;
        IRenderedComponent<SendPanel> panel = RenderQueuePanel(sent => confirmation = sent);
        int calls = 0;
        Messages.SendAsync(Arg.Any<SendTarget>(), Arg.Any<OutgoingMessage>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++calls == 3
                ? throw new ServiceBusException("quota", ServiceBusFailureReason.QuotaExceeded)
                : new SentMessage("id", null));
        await SetBodyAsync(panel, "{}");
        await TickRepeatAsync(panel);
        await TypeAsync(panel, "Number of messages", "5");

        await ClickSendAsync(panel);

        calls.ShouldBe(3);
        confirmation.ShouldBeNull();
        panel.Find(".send-progress").TextContent.ShouldBe("Sent 2 of 5 before the error.");
        panel.FindComponents<ErrorBar>().ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("Number of messages", "0", "Number of messages must be a whole number from 1 to 100.")]
    [InlineData("Number of messages", "101", "Number of messages must be a whole number from 1 to 100.")]
    [InlineData("Number of messages", "two", "Number of messages must be a whole number from 1 to 100.")]
    [InlineData("Interval between messages in ms", "-1",
        "Interval between messages in ms must be a whole number from 0 to 10000.")]
    [InlineData("Interval between messages in ms", "10001",
        "Interval between messages in ms must be a whole number from 0 to 10000.")]
    public async Task A_repeat_value_out_of_range_is_refused_before_the_first_send(string field, string value,
        string refusal)
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, "{}");
        await TickRepeatAsync(panel);
        await TypeAsync(panel, field, value);

        await ClickSendAsync(panel);

        panel.Find("fluent-message-bar").TextContent.ShouldContain(refusal);
        Messages.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Repeat_send_with_a_schedule_schedules_every_copy_for_that_time()
    {
        SendConfirmation? confirmation = null;
        IRenderedComponent<SendPanel> panel = RenderQueuePanel(sent => confirmation = sent);
        await SetBodyAsync(panel, "{}");
        await panel.Find("input.set-scheduled").ChangeAsync(new ChangeEventArgs { Value = true });
        await panel.Find("input[type=datetime-local]")
            .InputAsync(new ChangeEventArgs { Value = "2026-12-14T09:30:00" });
        await TickRepeatAsync(panel);
        await TypeAsync(panel, "Number of messages", "2");

        await ClickSendAsync(panel);

        DateTimeOffset expected = new(2026, 12, 14, 9, 30, 0, TimeSpan.Zero);
        SentMessages().Select(message => message.ScheduledEnqueueTime).ShouldBe([expected, expected]);
        confirmation!.Title.ShouldBe("Messages scheduled");
        confirmation.Text.ShouldStartWith("Scheduled 2 messages on queue orders for ");
    }

    [Fact]
    public async Task Unticking_repeat_send_sends_one_message()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, "{}");
        await TickRepeatAsync(panel);
        await TypeAsync(panel, "Number of messages", "5");
        await TickRepeatAsync(panel);

        await ClickSendAsync(panel);

        SentMessages().Length.ShouldBe(1);
    }

    [Fact]
    public async Task Repeat_send_logs_neither_the_body_nor_a_property_value()
    {
        CaptureLoggerProvider capture = new();
        Services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(capture));
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        int calls = 0;
        Messages.SendAsync(Arg.Any<SendTarget>(), Arg.Any<OutgoingMessage>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++calls == 2
                ? throw new ServiceBusException("quota", ServiceBusFailureReason.QuotaExceeded)
                : new SentMessage("id", null));
        await SetBodyAsync(panel, """{"marker":"body-marker-5e1f"}""");
        await AddPropertyAsync(panel, "note", "String", "property-marker-5e1f");
        await TickRepeatAsync(panel);
        await TypeAsync(panel, "Number of messages", "3");

        await ClickSendAsync(panel);

        capture.Entries.ShouldNotBeEmpty();
        capture.Entries.ShouldAllBe(entry => !entry.Contains("marker-5e1f"));
    }

    [Fact]
    public void Fit_message_body_is_off_by_default_and_the_body_keeps_its_fixed_height()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();

        FitSwitch(panel).Instance.Value.ShouldBeFalse();
        FluentTextArea body = panel.FindComponent<FluentTextArea>().Instance;
        (body.AutoResize, body.Height).ShouldBe((false, "16rem"));
    }

    [Fact]
    public async Task Fit_message_body_grows_the_body_to_its_content()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();

        await panel.InvokeAsync(() => FitSwitch(panel).Instance.ValueChanged.InvokeAsync(true));

        FluentTextArea body = panel.FindComponent<FluentTextArea>().Instance;
        (body.AutoResize, body.Height).ShouldBe((true, null));
    }

    [Fact]
    public async Task Copy_puts_the_whole_body_on_the_clipboard_and_says_so()
    {
        _module.Setup<bool>("copyText", _ => true).SetResult(true);
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, """{"orderId":7}""");

        await panel.InvokeAsync(() => CopyButton(panel).Instance.OnClick.InvokeAsync());

        _module.VerifyInvoke("copyText").Arguments.ShouldBe(["""{"orderId":7}"""]);
        panel.Find(".copy-status").TextContent.ShouldBe("Copied");
    }

    [Fact]
    public async Task Copy_says_when_the_browser_refuses()
    {
        _module.Setup<bool>("copyText", _ => true).SetResult(false);
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, "hello");

        await panel.InvokeAsync(() => CopyButton(panel).Instance.OnClick.InvokeAsync());

        panel.Find(".copy-status").TextContent.ShouldBe("Copy is not available on this address");
    }

    [Fact]
    public async Task Copy_is_disabled_while_the_body_is_empty()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        CopyButton(panel).Instance.Disabled.ShouldBe(true);

        await SetBodyAsync(panel, "x");

        CopyButton(panel).Instance.Disabled.ShouldBe(false);
    }

    [Fact]
    public async Task Copy_does_not_log_the_body()
    {
        CaptureLoggerProvider capture = new();
        Services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(capture));
        _module.Setup<bool>("copyText", _ => true).SetResult(true);
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, "copy-marker-2b8d");

        await panel.InvokeAsync(() => CopyButton(panel).Instance.OnClick.InvokeAsync());

        capture.Entries.ShouldNotBeEmpty();
        capture.Entries.ShouldAllBe(entry => !entry.Contains("copy-marker-2b8d"));
    }

    [Theory]
    [InlineData("application/json", ".json,application/json")]
    [InlineData("application/xml", ".xml,application/xml,text/xml")]
    [InlineData("text/plain", ".txt,text/plain")]
    public async Task Browse_offers_the_files_of_the_chosen_content_type(string contentType, string accept)
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();

        await ChooseContentTypeAsync(panel, contentType);

        panel.Find("input[type=file]").GetAttribute("accept").ShouldBe(accept);
    }

    [Fact]
    public async Task Browse_offers_any_file_for_another_content_type()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();

        await ChooseContentTypeAsync(panel, "Other…");

        panel.Find("input[type=file]").HasAttribute("accept").ShouldBeFalse();
    }

    private static IRenderedComponent<FluentSwitch> FitSwitch(IRenderedComponent<SendPanel> panel)
    {
        return panel.FindComponents<FluentSwitch>().Single(toggle => toggle.Instance.Label == "Fit message body");
    }

    private static IRenderedComponent<FluentButton> CopyButton(IRenderedComponent<SendPanel> panel)
    {
        return panel.FindComponents<FluentButton>()
            .Single(button => button.Find("fluent-button").TextContent.Trim() == "Copy");
    }

    [Fact]
    public async Task A_ticked_schedule_without_a_time_is_refused_instead_of_sent_at_once()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, "{}");
        await panel.Find("input.set-scheduled").ChangeAsync(new ChangeEventArgs { Value = true });

        await ClickSendAsync(panel);

        panel.Find("fluent-message-bar").TextContent
            .ShouldContain("Choose the scheduled enqueue time, or untick Set scheduled enqueue time.");
        Messages.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("half an hour")]
    public async Task A_ticked_time_to_live_that_is_empty_or_unreadable_is_refused(string text)
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, "{}");
        await panel.Find("input.set-time-to-live").ChangeAsync(new ChangeEventArgs { Value = true });
        await TypeAsync(panel, "Time to live (hh:mm:ss, at most 01:00:00)", text);

        await ClickSendAsync(panel);

        panel.Find("fluent-message-bar").TextContent
            .ShouldContain("Write the time to live as hh:mm:ss, for example 00:30:00, or untick Set time to live.");
        Messages.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_run_that_stops_on_an_error_after_some_sends_asks_the_page_to_reload()
    {
        int reloads = 0;
        IRenderedComponent<SendPanel> panel = RenderQueuePanel(onPartlySent: () => reloads++);
        int calls = 0;
        Messages.SendAsync(Arg.Any<SendTarget>(), Arg.Any<OutgoingMessage>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++calls == 3
                ? throw new ServiceBusException("quota", ServiceBusFailureReason.QuotaExceeded)
                : new SentMessage("id", null));
        await SetBodyAsync(panel, "{}");
        await TickRepeatAsync(panel);
        await TypeAsync(panel, "Number of messages", "5");

        await ClickSendAsync(panel);

        reloads.ShouldBe(1);
    }

    [Fact]
    public async Task A_run_that_fails_on_its_first_send_does_not_ask_for_a_reload()
    {
        int reloads = 0;
        IRenderedComponent<SendPanel> panel = RenderQueuePanel(onPartlySent: () => reloads++);
        Messages.SendAsync(Arg.Any<SendTarget>(), Arg.Any<OutgoingMessage>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("quota", ServiceBusFailureReason.QuotaExceeded));
        await SetBodyAsync(panel, "{}");
        await TickRepeatAsync(panel);
        await TypeAsync(panel, "Number of messages", "5");

        await ClickSendAsync(panel);

        reloads.ShouldBe(0);
    }

    [Theory]
    [InlineData("escape")]
    [InlineData("cross")]
    public async Task Escape_or_the_cross_during_a_run_stops_it_instead_of_closing_the_panel(string how)
    {
        SendConfirmation? confirmation = null;
        int closes = 0;
        IRenderedComponent<SendPanel> panel = RenderQueuePanel(sent => confirmation = sent, onClose: () => closes++);
        await SetBodyAsync(panel, "{}");
        await TickRepeatAsync(panel);
        await TypeAsync(panel, "Number of messages", "10");
        await TypeAsync(panel, "Interval between messages in ms", "1000");
        Task sending = ClickSendAsync(panel);
        Time.Advance(TimeSpan.FromSeconds(1));
        panel.WaitForAssertion(() => SentMessages().Length.ShouldBe(2));

        if (how == "escape")
        {
            await panel.Find("aside").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        }
        else
        {
            await panel.Find("button.side-panel-close").ClickAsync(new MouseEventArgs());
        }

        // Without the stop the run would wait for the next interval for ever.
        await sending.WaitAsync(TimeSpan.FromSeconds(5), _testContextAccessor.Current.CancellationToken);

        closes.ShouldBe(0);
        SentMessages().Length.ShouldBe(2);
        confirmation.ShouldBe(new SendConfirmation("Messages sent", "Sent 2 of 10 messages to queue orders."));
    }

    [Fact]
    public async Task A_second_send_while_one_is_running_is_ignored()
    {
        TaskCompletionSource<SentMessage> pending = new();
        Messages.SendAsync(Arg.Any<SendTarget>(), Arg.Any<OutgoingMessage>(), Arg.Any<CancellationToken>())
            .Returns(pending.Task);
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, "{}");

        Task first = ClickSendAsync(panel);
        Task second = ClickSendAsync(panel);
        pending.SetResult(new SentMessage("id", null));
        await Task.WhenAll(first, second);

        SentMessages().Length.ShouldBe(1);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_reported_in_the_panel_and_the_body_kept()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, "kept");
        IBrowserFile file = Substitute.For<IBrowserFile>();
        file.Name.Returns("order.json");
        file.Size.Returns(10);
        file.OpenReadStream(Arg.Any<long>(), Arg.Any<CancellationToken>()).Throws(new IOException("gone"));

        await panel.InvokeAsync(() =>
            panel.FindComponent<InputFile>().Instance.OnChange.InvokeAsync(new InputFileChangeEventArgs([file])));

        panel.Find(".file-warning").TextContent.ShouldBe("order.json could not be read.");
        panel.FindComponent<FluentTextArea>().Instance.Value.ShouldBe("kept");
    }

    [Fact]
    public void After_a_file_is_loaded_the_file_input_is_a_new_one_so_the_same_file_can_be_chosen_again()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        InputFile before = panel.FindComponent<InputFile>().Instance;

        panel.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("{}", "order.json"));

        panel.WaitForAssertion(() => panel.FindComponent<InputFile>().Instance.ShouldNotBeSameAs(before));
    }

    [Fact]
    public async Task Removing_a_property_row_keeps_the_fields_of_the_rows_after_it()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await AddPropertyAsync(panel, "first", "String", "a");
        await AddPropertyAsync(panel, "second", "Number", "2");
        FluentTextInput secondValue = PropertyInput(panel, "Property value", 1).Instance;

        await panel.InvokeAsync(() => panel.FindComponents<FluentButton>()
            .First(button => button.Instance.Title == "Remove property first").Instance.OnClick.InvokeAsync());

        PropertyInput(panel, "Property value", 0).Instance.ShouldBeSameAs(secondValue);
    }

    [Fact]
    public async Task Starting_a_send_moves_focus_to_the_panel_so_Escape_still_reaches_it()
    {
        // The browser drops focus from the Send button when it is disabled, and Escape then goes nowhere.
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, "{}");
        JSInterop.VerifyFocusAsyncInvoke();

        await ClickSendAsync(panel);

        JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2);
    }

    [Fact]
    public async Task The_file_input_is_replaced_only_after_its_file_was_read()
    {
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        TaskCompletionSource gate = new();
        IBrowserFile file = Substitute.For<IBrowserFile>();
        file.Name.Returns("order.json");
        file.Size.Returns(2);
        file.OpenReadStream(Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(new GatedStream("{}"u8.ToArray(), gate.Task));
        InputFile before = panel.FindComponent<InputFile>().Instance;

        Task loading = panel.InvokeAsync(() => before.OnChange.InvokeAsync(new InputFileChangeEventArgs([file])));
        panel.FindComponent<InputFile>().Instance.ShouldBeSameAs(before);
        gate.SetResult();
        await loading;

        panel.FindComponent<InputFile>().Instance.ShouldNotBeSameAs(before);
        panel.FindComponent<FluentTextArea>().Instance.Value.ShouldBe("{}");
    }

    [Fact]
    public void After_a_file_is_loaded_focus_goes_back_to_the_panel()
    {
        // The picker was opened from the input that is replaced; without this, focus falls to the page body.
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        JSInterop.VerifyFocusAsyncInvoke();

        panel.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("{}", "order.json"));

        panel.WaitForAssertion(() => JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2));
    }

    [Fact]
    public async Task A_focus_the_browser_refuses_does_not_turn_a_send_into_an_error()
    {
        JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true).SetException(new JSException("no focus"));
        SendConfirmation? confirmation = null;
        IRenderedComponent<SendPanel> panel = RenderQueuePanel(sent => confirmation = sent);
        await SetBodyAsync(panel, "{}");

        await ClickSendAsync(panel);

        SentMessages().ShouldHaveSingleItem();
        confirmation.ShouldNotBeNull();
        panel.FindAll("fluent-message-bar").ShouldBeEmpty();
    }

    [Fact]
    public async Task After_a_failed_send_focus_goes_back_to_the_send_button()
    {
        Messages.SendAsync(Arg.Any<SendTarget>(), Arg.Any<OutgoingMessage>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("quota", ServiceBusFailureReason.QuotaExceeded));
        IRenderedComponent<SendPanel> panel = RenderQueuePanel();
        await SetBodyAsync(panel, "{}");
        int focusCalls = JSInterop.Invocations.Count(invocation => invocation.Identifier.Contains("focus"));

        await ClickSendAsync(panel);

        // Once on the panel as the send starts, once on the re-enabled Send button.
        panel.WaitForAssertion(() =>
            JSInterop.Invocations.Count(invocation => invocation.Identifier.Contains("focus"))
                .ShouldBe(focusCalls + 2));
    }

    [Fact]
    public async Task A_stop_before_the_first_send_sends_nothing_and_confirms_nothing()
    {
        IRenderedComponent<SendPanel> panel =
            RenderQueuePanel(sent => throw new ShouldAssertException($"Confirmed: {sent}"));
        await SetBodyAsync(panel, "{}");
        // The focus at the start of the send waits here, so Escape lands before the first send.
        JSRuntimeInvocationHandler focus = JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true);
        Task sending = ClickSendAsync(panel);

        await panel.Find("aside").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        focus.SetVoidResult();
        await sending.WaitAsync(TimeSpan.FromSeconds(5), _testContextAccessor.Current.CancellationToken);

        Messages.ReceivedCalls().ShouldBeEmpty();
        panel.FindComponents<FluentButton>().Single(button => button.Instance.Appearance == ButtonAppearance.Primary)
            .Instance.Disabled.ShouldBe(false);
    }

    private OutgoingMessage[] SentMessages()
    {
        return [.. Messages.ReceivedCalls().Select(call => (OutgoingMessage) call.GetArguments()[1]!)];
    }

    private static Task SetBodyAsync(IRenderedComponent<SendPanel> panel, string body)
    {
        return panel.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync(body));
    }

    private static Task TickRepeatAsync(IRenderedComponent<SendPanel> panel)
    {
        bool ticked = panel.Find("input.repeat-send").HasAttribute("checked");
        return panel.Find("input.repeat-send").ChangeAsync(new ChangeEventArgs { Value = !ticked });
    }

    private IRenderedComponent<SendPanel> RenderQueuePanel(Action<SendConfirmation>? onSent = null,
        Action? onPartlySent = null, Action? onClose = null)
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        return Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders"))
            .Add(component => component.OnSent, onSent ?? (_ => { }))
            .Add(component => component.OnPartlySent, onPartlySent ?? (() => { }))
            .Add(component => component.OnClose, onClose ?? (() => { })));
    }

    private static Task AddRowAsync(IRenderedComponent<SendPanel> panel)
    {
        IRenderedComponent<FluentButton> add = panel.FindComponents<FluentButton>()
            .Single(button => button.Find("fluent-button").TextContent.Trim() == "Add custom property");
        return panel.InvokeAsync(() => add.Instance.OnClick.InvokeAsync());
    }

    private static async Task AddPropertyAsync(IRenderedComponent<SendPanel> panel, string key, string type,
        string value)
    {
        await AddRowAsync(panel);
        int row = panel.FindComponents<FluentTextInput>().Count(input => input.Instance.AriaLabel == "Property key") -
                  1;
        await panel.InvokeAsync(() => PropertyInput(panel, "Property key", row).Instance.ValueChanged.InvokeAsync(key));
        await panel.InvokeAsync(() => PropertyType(panel, row).Instance.ValueChanged.InvokeAsync(type));
        await panel.InvokeAsync(() =>
            PropertyInput(panel, "Property value", row).Instance.ValueChanged.InvokeAsync(value));
    }

    private static IRenderedComponent<FluentTextInput> PropertyInput(IRenderedComponent<SendPanel> panel,
        string ariaLabel, int row)
    {
        return panel.FindComponents<FluentTextInput>().Where(input => input.Instance.AriaLabel == ariaLabel)
            .ElementAt(row);
    }

    private static IRenderedComponent<FluentSelect<string, string>> PropertyType(IRenderedComponent<SendPanel> panel,
        int row)
    {
        return panel.FindComponents<FluentSelect<string, string>>()
            .Where(select => select.Instance.Class == "property-type").ElementAt(row);
    }

    private static IRenderedComponent<FluentSelect<string, string>> ContentTypeSelect(
        IRenderedComponent<SendPanel> panel)
    {
        return panel.FindComponents<FluentSelect<string, string>>()
            .Single(select => select.Instance.Label == "Content type");
    }

    private static IRenderedComponent<FluentTextInput> CustomContentType(IRenderedComponent<SendPanel> panel)
    {
        return panel.FindComponents<FluentTextInput>().Single(input => input.Instance.Label == "Custom content type");
    }

    private static Task ChooseContentTypeAsync(IRenderedComponent<SendPanel> panel, string choice)
    {
        return panel.InvokeAsync(() => ContentTypeSelect(panel).Instance.ValueChanged.InvokeAsync(choice));
    }

    private static async Task ClickSendAsync(IRenderedComponent<SendPanel> panel)
    {
        IRenderedComponent<FluentButton> send = panel.FindComponents<FluentButton>()
            .Single(button => button.Instance.Appearance == ButtonAppearance.Primary);
        await panel.InvokeAsync(() => send.Instance.OnClick.InvokeAsync());
    }

    private async Task<SendConfirmation?> ScheduleAsync(string utc)
    {
        SendConfirmation? sent = null;
        IRenderedComponent<SendPanel> panel = Render<SendPanel>(parameters => parameters
            .Add(component => component.Target, SendTarget.Queue("orders"))
            .Add(component => component.OnSent, text => sent = text));
        await panel.InvokeAsync(() =>
            panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{\"orderId\":7}"));
        panel.Find("input.set-scheduled").Change(true);
        panel.Find("input[type=datetime-local]").Input(utc);

        IRenderedComponent<FluentButton> send = panel.FindComponents<FluentButton>()
            .Single(button => button.Instance.Appearance == ButtonAppearance.Primary);
        await panel.InvokeAsync(() => send.Instance.OnClick.InvokeAsync());
        return sent;
    }

    /// <summary>
    /// A file stream whose reads wait for the test to open the gate.
    /// </summary>
    private sealed class GatedStream(byte[] content, Task gate) : Stream
    {
        private readonly MemoryStream _inner = new(content);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            await gate.WaitAsync(cancellationToken);
            return await _inner.ReadAsync(buffer, cancellationToken);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count,
            CancellationToken cancellationToken)
        {
            return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
