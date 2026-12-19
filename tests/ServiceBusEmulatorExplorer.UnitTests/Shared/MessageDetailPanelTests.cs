using Bogus;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Shared;

public sealed class MessageDetailPanelTests : ExplorerComponentTest
{
    private static readonly EntityAddress Queue = EntityAddress.ForQueue("orders");

    private readonly Faker _faker = new() { Random = new Randomizer(1903) };

    [Fact]
    public void MessageDetail_body_that_looks_like_markup_is_shown_as_text()
    {
        const string body = "<script>alert('x')</script><b>not bold</b>";
        DetailReturns(Detail(BinaryData.FromString(body)));

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() =>
        {
            panel.Find("pre.message-body").TextContent.ShouldBe(body);
            panel.FindAll("script").ShouldBeEmpty();
            panel.FindAll("pre.message-body b").ShouldBeEmpty();
        });
    }

    [Fact]
    public void MessageDetail_shows_properties_and_the_dead_letter_reason()
    {
        DetailReturns(Detail(BinaryData.FromString("""{"id":1}""")) with
        {
            CorrelationId = "corr-1",
            ApplicationProperties = new Dictionary<string, string> { ["priority"] = "high" },
            DeadLetterReason = "TTLExpiredException",
            DeadLetterErrorDescription = "Message expired"
        });

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel(SubQueueKind.DeadLetter);

        panel.WaitForAssertion(() =>
        {
            Properties(panel).ShouldContain(("Reason", "TTLExpiredException"));
            Properties(panel).ShouldContain(("Description", "Message expired"));
            Properties(panel).ShouldContain(("Correlation ID", "corr-1"));
            Properties(panel).ShouldContain(("priority", "high"));
            panel.Find("pre.message-body").TextContent.ShouldBe("{\n  \"id\": 1\n}");
        });
    }

    [Fact]
    public async Task MessageDetail_large_body_is_truncated_until_show_all()
    {
        string body = string.Concat(Enumerable.Range(0, 4000).Select(_ => _faker.Lorem.Word() + " "));
        body = body.PadRight(200 * 1024, 'x');
        DetailReturns(Detail(BinaryData.FromString(body)));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() =>
            panel.Find("pre.message-body").TextContent.Length.ShouldBe(BodyFormatter.DisplayLimit));

        IRenderedComponent<FluentButton> showAll = panel.FindComponents<FluentButton>()
            .Single(button => button.Markup.Contains("Show all"));
        await panel.InvokeAsync(() => showAll.Instance.OnClick.InvokeAsync());

        panel.WaitForAssertion(() => panel.Find("pre.message-body").TextContent.Length.ShouldBe(body.Length));
    }

    [Fact]
    public void MessageDetail_without_its_own_time_to_live_shows_the_entity_default_and_the_expiry_it_gives()
    {
        DetailReturns(Detail(BinaryData.FromString("x")) with
        {
            TimeToLive = TimeSpan.MaxValue,
            ExpiresAt = DateTimeOffset.MaxValue
        });
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel(entityDefault: TimeSpan.FromMinutes(30));

        panel.WaitForAssertion(() =>
        {
            Properties(panel).ShouldContain(("Expires", "2026-12-01 10:30:00.000 UTC (entity default)"));
            Properties(panel)
                .ShouldContain(("Time to live", "Not set on the message; the entity default 00:30:00 applies"));
            panel.Markup.ShouldNotContain("Never");
        });
    }

    [Fact]
    public void MessageDetail_without_its_own_time_to_live_names_the_entity_default_when_it_is_not_known()
    {
        DetailReturns(Detail(BinaryData.FromString("x")) with
        {
            TimeToLive = TimeSpan.MaxValue,
            ExpiresAt = DateTimeOffset.MaxValue
        });
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel(entityDefault: null);

        panel.WaitForAssertion(() =>
        {
            Properties(panel).ShouldContain(("Expires", "By the entity's default time to live"));
            Properties(panel).ShouldContain(("Time to live", "Not set on the message; the entity's default applies"));
        });
    }

    [Fact]
    public void MessageDetail_with_its_own_time_to_live_shows_it()
    {
        DetailReturns(Detail(BinaryData.FromString("x")));

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() =>
        {
            Properties(panel).ShouldContain(("Expires", "2026-12-01 11:00:00.000 UTC"));
            Properties(panel).ShouldContain(("Time to live", "01:00:00"));
        });
    }

    [Fact]
    public void MessageDetail_of_a_message_that_is_gone_says_so()
    {
        Messages.GetDetailAsync(Queue, SubQueueKind.Main, 42, Arg.Any<CancellationToken>())
            .Returns((MessageDetail?) null);

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() => panel.Markup.ShouldContain("Message 42 is no longer here."));
    }

    [Fact]
    public async Task MessageDetail_without_a_message_shows_the_placeholder_and_reads_nothing()
    {
        IRenderedComponent<MessageDetailPanel> panel = Render<MessageDetailPanel>(parameters => parameters
            .Add(component => component.Entity, Queue));

        panel.Find(".message-detail-empty").TextContent.Trim().ShouldBe("Select a message to see its details.");
        panel.FindAll("h2").ShouldBeEmpty();
        panel.FindAll("pre.message-body").ShouldBeEmpty();
        await Messages.DidNotReceive().GetDetailAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(),
            Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MessageDetail_whose_message_is_closed_goes_back_to_the_placeholder()
    {
        DetailReturns(Detail(BinaryData.FromString("x")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));

        await panel.InvokeAsync(() => panel.Render(parameters => parameters
            .Add(component => component.SequenceNumber, null)));

        panel.Find(".message-detail-empty");
        panel.FindAll("pre.message-body").ShouldBeEmpty();
    }

    [Fact]
    public void The_panel_opens_on_the_message_body_tab()
    {
        DetailReturns(Detail(BinaryData.FromString("x")));

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() => panel.Find("pre.message-body"));
        Tab(panel, "Message Body").GetAttribute("aria-selected").ShouldBe("true");
        Tab(panel, "Message Properties").GetAttribute("aria-selected").ShouldBe("false");
        panel.Find(".detail-body").HasAttribute("hidden").ShouldBeFalse();
        panel.Find(".detail-properties").HasAttribute("hidden").ShouldBeTrue();
        panel.Find("[role=tabpanel]").GetAttribute("aria-labelledby").ShouldBe("detail-tab-body");
    }

    [Fact]
    public async Task The_message_properties_tab_shows_the_properties_and_hides_the_body_and_its_switch()
    {
        CopyModule(true);
        DetailReturns(Detail(BinaryData.FromString("x")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find(".copy-button"));

        await panel.InvokeAsync(() => Tab(panel, "Message Properties").Click());

        Tab(panel, "Message Properties").GetAttribute("aria-selected").ShouldBe("true");
        panel.Find(".detail-body").HasAttribute("hidden").ShouldBeTrue();
        panel.Find(".detail-properties").HasAttribute("hidden").ShouldBeFalse();
        panel.Find("[role=tabpanel]").GetAttribute("aria-labelledby").ShouldBe("detail-tab-properties");
        panel.FindComponents<FluentSwitch>().ShouldBeEmpty();
        panel.FindAll(".detail-properties .property-group h3").Select(heading => heading.TextContent)
            .ShouldBe(["System properties", "Application properties"]);
    }

    [Fact]
    public async Task Only_the_chosen_tab_is_a_tab_stop()
    {
        DetailReturns(Detail(BinaryData.FromString("{}")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));

        await panel.InvokeAsync(() => Tab(panel, "Message Properties").Click());

        Tab(panel, "Message Properties").GetAttribute("tabindex").ShouldBe("0");
        Tab(panel, "Message Body").GetAttribute("tabindex").ShouldBe("-1");
    }

    [Fact]
    public void The_tabs_are_where_the_script_module_looks_for_them()
    {
        DetailReturns(Detail(BinaryData.FromString("{}")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));

        // The key handling of wwwroot/explorer.js finds the tabs of a panel by these two selectors.
        panel.FindAll(".detail-tabs [role=tab]").Select(tab => tab.TextContent.Trim())
            .ShouldBe(["Message Body", "Message Properties"]);
    }

    [Fact]
    public async Task The_chosen_tab_stays_when_another_message_opens()
    {
        DetailReturns(Detail(BinaryData.FromString("x")));
        Messages.GetDetailAsync(Queue, Arg.Any<SubQueueKind>(), 43, Arg.Any<CancellationToken>())
            .Returns(Detail(BinaryData.FromString("y")) with { SequenceNumber = 43, MessageId = "message-43" });
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));
        await panel.InvokeAsync(() => Tab(panel, "Message Properties").Click());

        await panel.InvokeAsync(() => panel.Render(parameters => parameters
            .Add(component => component.SequenceNumber, 43L)));

        panel.WaitForAssertion(() => Properties(panel).ShouldContain(("Message ID", "message-43")));
        Tab(panel, "Message Properties").GetAttribute("aria-selected").ShouldBe("true");
        panel.Find(".detail-properties").HasAttribute("hidden").ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, "Select a message to see its details.")]
    [InlineData(3, "Selected 3 messages. Select one message to see its details.")]
    public async Task Without_a_message_the_tabs_stay_and_either_tab_shows_the_note(int checkedCount, string note)
    {
        IRenderedComponent<MessageDetailPanel> panel = Render<MessageDetailPanel>(parameters => parameters
            .Add(component => component.Entity, Queue)
            .Add(component => component.CheckedCount, checkedCount));
        panel.Find(".message-detail-empty").TextContent.Trim().ShouldBe(note);

        await panel.InvokeAsync(() => Tab(panel, "Message Properties").Click());

        panel.Find(".message-detail-empty").TextContent.Trim().ShouldBe(note);
        panel.FindAll("[role=tab]").Count.ShouldBe(2);
        panel.FindAll(".copy-button").ShouldBeEmpty();
    }

    [Fact]
    public void Fit_message_body_is_off_when_the_panel_opens()
    {
        DetailReturns(Detail(BinaryData.FromString("x")));

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() => panel.Find("pre.message-body"));
        FitSwitch(panel).Instance.Value.ShouldBeFalse();
        panel.Find(".fit-state").TextContent.ShouldBe("Off");
        panel.Find(".message-detail").ClassList.ShouldNotContain("fit-body");
    }

    [Fact]
    public async Task Fit_message_body_makes_the_panel_as_tall_as_the_body_and_only_on_the_body_tab()
    {
        DetailReturns(Detail(BinaryData.FromString("x")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));

        await panel.InvokeAsync(() => FitSwitch(panel).Instance.ValueChanged.InvokeAsync(true));

        panel.Find(".fit-state").TextContent.ShouldBe("On");
        panel.Find(".message-detail").ClassList.ShouldContain("fit-body");

        await panel.InvokeAsync(() => Tab(panel, "Message Properties").Click());

        panel.FindComponents<FluentSwitch>().ShouldBeEmpty();
        panel.FindAll(".fit-state").ShouldBeEmpty();
        panel.Find(".message-detail").ClassList.ShouldNotContain("fit-body");

        await panel.InvokeAsync(() => Tab(panel, "Message Body").Click());

        FitSwitch(panel).Instance.Value.ShouldBeTrue();
        panel.Find(".message-detail").ClassList.ShouldContain("fit-body");
    }

    [Fact]
    public async Task Fit_message_body_is_hidden_and_the_panel_pinned_when_no_message_is_shown()
    {
        DetailReturns(Detail(BinaryData.FromString("x")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));
        await panel.InvokeAsync(() => FitSwitch(panel).Instance.ValueChanged.InvokeAsync(true));

        await panel.InvokeAsync(() => panel.Render(parameters => parameters
            .Add(component => component.SequenceNumber, null)
            .Add(component => component.CheckedCount, 2)));

        panel.FindComponents<FluentSwitch>().ShouldBeEmpty();
        panel.Find(".message-detail").ClassList.ShouldNotContain("fit-body");
        panel.Find(".message-detail-empty").TextContent.ShouldContain("Selected 2 messages.");
    }

    [Fact]
    public async Task Show_all_still_shows_the_whole_body_with_fit_message_body_on()
    {
        string big = new('a', BodyFormatter.DisplayLimit + 100);
        DetailReturns(Detail(BinaryData.FromString(big)));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));
        await panel.InvokeAsync(() => FitSwitch(panel).Instance.ValueChanged.InvokeAsync(true));
        panel.Find("pre.message-body").TextContent.Length.ShouldBeLessThan(big.Length);

        await panel.InvokeAsync(() => panel.FindComponents<FluentButton>()
            .Single(button => button.Markup.Contains("Show all")).Instance.OnClick.InvokeAsync());

        panel.Find("pre.message-body").TextContent.ShouldBe(big);
        panel.Find(".message-detail").ClassList.ShouldContain("fit-body");
    }

    [Fact]
    public async Task The_chevron_collapses_the_panel_to_its_header_and_opens_it_again()
    {
        BunitJSModuleInterop module = StorageModule(null);
        DetailReturns(Detail(BinaryData.FromString("x")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));
        AngleSharp.Dom.IElement chevron = panel.Find("button.detail-collapse");
        chevron.GetAttribute("aria-expanded").ShouldBe("true");
        chevron.GetAttribute("title").ShouldBe("Hide the message");
        chevron.GetAttribute("aria-controls").ShouldBe("detail-tabpanel");

        await panel.InvokeAsync(() => panel.Find("button.detail-collapse").Click());

        panel.WaitForAssertion(() => panel.Find(".message-detail").ClassList.ShouldContain("collapsed"));
        chevron = panel.Find("button.detail-collapse");
        chevron.GetAttribute("aria-expanded").ShouldBe("false");
        chevron.GetAttribute("title").ShouldBe("Show the message");
        chevron.GetAttribute("aria-label").ShouldBe("Show the message");
        panel.Find("#detail-tabpanel").HasAttribute("hidden").ShouldBeTrue();
        panel.FindAll("[role=tab]").Count.ShouldBe(2);
        panel.FindComponents<FluentSwitch>().ShouldBeEmpty();
        panel.FindAll(".copy-button").ShouldBeEmpty();
        module.VerifyInvoke("write").Arguments.ShouldBe(["detail-collapsed", "true"]);

        await panel.InvokeAsync(() => panel.Find("button.detail-collapse").Click());

        panel.WaitForAssertion(() => panel.Find(".message-detail").ClassList.ShouldNotContain("collapsed"));
        panel.Find("#detail-tabpanel").HasAttribute("hidden").ShouldBeFalse();
        panel.Find("pre.message-body").TextContent.ShouldBe("x");
        module.Invocations["write"].Last().Arguments.ShouldBe(["detail-collapsed", "false"]);
    }

    [Fact]
    public async Task A_panel_stored_as_collapsed_stays_collapsed_when_a_message_opens()
    {
        StorageModule("true");
        Messages.GetDetailAsync(Queue, Arg.Any<SubQueueKind>(), 43, Arg.Any<CancellationToken>())
            .Returns(Detail(BinaryData.FromString("y")) with { SequenceNumber = 43 });
        IRenderedComponent<MessageDetailPanel> panel = Render<MessageDetailPanel>(parameters => parameters
            .Add(component => component.Entity, Queue));
        panel.WaitForAssertion(() => panel.Find(".message-detail").ClassList.ShouldContain("collapsed"));

        await panel.InvokeAsync(() => panel.Render(parameters => parameters
            .Add(component => component.SequenceNumber, 43L)));

        panel.WaitForAssertion(() => panel.Find("pre.message-body").TextContent.ShouldBe("y"));
        panel.Find(".message-detail").ClassList.ShouldContain("collapsed");
        panel.Find("#detail-tabpanel").HasAttribute("hidden").ShouldBeTrue();
        panel.Find("button.detail-collapse").GetAttribute("aria-expanded").ShouldBe("false");
    }

    [Fact]
    public void The_panel_says_when_the_stored_settings_are_read_so_the_first_paint_rule_ends()
    {
        StorageModule("true");
        DetailReturns(Detail(BinaryData.FromString("{}")));

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() =>
        {
            panel.Find("section.message-detail").ClassList.ShouldContain("settings-loaded");
            panel.Find("section.message-detail").ClassList.ShouldContain("collapsed");
        });
    }

    [Fact]
    public async Task A_collapsed_panel_is_not_as_tall_as_the_body()
    {
        StorageModule(null);
        DetailReturns(Detail(BinaryData.FromString("x")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));
        await panel.InvokeAsync(() => FitSwitch(panel).Instance.ValueChanged.InvokeAsync(true));

        await panel.InvokeAsync(() => panel.Find("button.detail-collapse").Click());

        panel.WaitForAssertion(() => panel.Find(".message-detail").ClassList.ShouldContain("collapsed"));
        panel.Find(".message-detail").ClassList.ShouldNotContain("fit-body");
    }

    /// <summary>
    /// Browser storage that holds this value as the collapsed state and nothing else.
    /// </summary>
    private BunitJSModuleInterop StorageModule(string? collapsed)
    {
        BunitJSModuleInterop module = JSInterop.SetupModule(BrowserScript.ModulePath);
        module.Setup<string?>("read", call => (string?) call.Arguments[0] == "detail-collapsed").SetResult(collapsed);
        module.Setup<string?>("read", call => (string?) call.Arguments[0] != "detail-collapsed").SetResult(null);
        module.Setup<bool>("write", _ => true).SetResult(true);
        module.Setup<BrowserTimeZone?>("timeZone").SetResult(null);
        return module;
    }

    private static IRenderedComponent<FluentSwitch> FitSwitch(IRenderedComponent<MessageDetailPanel> panel)
    {
        return panel.FindComponents<FluentSwitch>().Single(toggle => toggle.Instance.Label == "Fit message body");
    }

    private static AngleSharp.Dom.IElement Tab(IRenderedComponent<MessageDetailPanel> panel, string name)
    {
        return panel.FindAll("[role=tab]").Single(tab => tab.TextContent.Trim() == name);
    }

    [Fact]
    public async Task Times_follow_the_time_setting_with_the_other_form_as_hover_text()
    {
        BunitJSModuleInterop module = JSInterop.SetupModule(BrowserScript.ModulePath);
        module.Setup<string?>("read", _ => true).SetResult(null);
        module.Setup<bool>("write", _ => true).SetResult(true);
        module.Setup<BrowserTimeZone?>("timeZone").SetResult(new BrowserTimeZone("Asia/Tokyo", 540));
        DetailReturns(Detail(BinaryData.FromString("{}")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() =>
        {
            Properties(panel).ShouldContain(("Enqueued", "2026-12-01 19:00:00.000"));
            Properties(panel).ShouldContain(("Expires", "2026-12-01 20:00:00.000"));
            Hover(panel, "Enqueued").ShouldBe("2026-12-01 10:00:00.000 UTC");
        });

        await panel.InvokeAsync(() => Services.GetRequiredService<UiSettings>().SetTimeAsync(TimeDisplay.Utc));

        panel.WaitForAssertion(() =>
        {
            Properties(panel).ShouldContain(("Enqueued", "2026-12-01 10:00:00.000 UTC"));
            Hover(panel, "Enqueued").ShouldBe("2026-12-01 19:00:00.000 local");
        });
    }

    [Fact]
    public async Task Copy_of_a_json_body_copies_the_pretty_printed_json()
    {
        BunitJSModuleInterop module = CopyModule(true);
        DetailReturns(Detail(BinaryData.FromString("""{"id":1,"name":"widget"}""")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        await ClickCopyAsync(panel, "Copy");

        CopiedText(module).ShouldBe("{\n  \"id\": 1,\n  \"name\": \"widget\"\n}");
        panel.WaitForAssertion(() => panel.Find(".copy-status").TextContent.ShouldBe("Copied"));
    }

    [Fact]
    public async Task Copy_of_a_text_body_copies_the_text()
    {
        BunitJSModuleInterop module = CopyModule(true);
        DetailReturns(Detail(BinaryData.FromString("plain text, not json")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        await ClickCopyAsync(panel, "Copy");

        CopiedText(module).ShouldBe("plain text, not json");
    }

    [Fact]
    public async Task Copy_of_a_body_that_is_not_utf8_copies_base64_of_the_bytes()
    {
        BunitJSModuleInterop module = CopyModule(true);
        byte[] bytes = [0xff, 0xfe, 0x00, 0x41, 0xc3];
        DetailReturns(Detail(BinaryData.FromBytes(bytes)));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        await ClickCopyAsync(panel, "Copy as base64");

        CopiedText(module).ShouldBe(Convert.ToBase64String(bytes));
    }

    [Fact]
    public async Task Copy_of_a_truncated_body_copies_the_whole_body()
    {
        BunitJSModuleInterop module = CopyModule(true);
        string body = string.Concat(Enumerable.Range(0, 4000).Select(_ => _faker.Lorem.Word() + " "))
            .PadRight(100 * 1024, 'x');
        DetailReturns(Detail(BinaryData.FromString(body)));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() =>
            panel.Find("pre.message-body").TextContent.Length.ShouldBe(BodyFormatter.DisplayLimit));

        await ClickCopyAsync(panel, "Copy");

        CopiedText(module).ShouldBe(body);
    }

    [Fact]
    public async Task Copy_of_a_256_kb_body_passes_the_whole_body_to_the_browser()
    {
        BunitJSModuleInterop module = CopyModule(true);
        string body = new('a', 256 * 1024);
        DetailReturns(Detail(BinaryData.FromString(body)));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        await ClickCopyAsync(panel, "Copy");

        CopiedText(module).Length.ShouldBe(256 * 1024);
        panel.WaitForAssertion(() => panel.Find(".copy-status").TextContent.ShouldBe("Copied"));
    }

    [Fact]
    public void Copy_is_not_offered_for_an_empty_body()
    {
        CopyModule(true);
        DetailReturns(Detail(BinaryData.FromBytes([])));

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() =>
        {
            panel.Markup.ShouldContain("Empty body.");
            panel.FindAll(".copy-button").ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Copy_refused_by_the_browser_says_it_is_not_available_and_nothing_else()
    {
        CopyModule(false);
        DetailReturns(Detail(BinaryData.FromString("refused body")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        await ClickCopyAsync(panel, "Copy");

        panel.WaitForAssertion(() =>
            panel.Find(".copy-status").TextContent.ShouldBe("Copy is not available on this address"));
        panel.FindAll("fluent-message-bar").ShouldBeEmpty();
        panel.Find("pre.message-body").TextContent.ShouldBe("refused body");
    }

    [Fact]
    public async Task Copy_that_throws_in_the_browser_says_it_is_not_available()
    {
        BunitJSModuleInterop module = CopyModule(true);
        module.Setup<bool>("copyText", _ => true).SetException(new JSException("denied"));
        DetailReturns(Detail(BinaryData.FromString("thrown body")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        await ClickCopyAsync(panel, "Copy");

        panel.WaitForAssertion(() =>
            panel.Find(".copy-status").TextContent.ShouldBe("Copy is not available on this address"));
    }

    [Fact]
    public async Task Copied_goes_away_after_about_two_seconds()
    {
        CopyModule(true);
        DetailReturns(Detail(BinaryData.FromString("short")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        await ClickCopyAsync(panel, "Copy");

        panel.WaitForAssertion(() => panel.Find(".copy-status").TextContent.ShouldBe("Copied"));
        panel.WaitForAssertion(() => panel.Find(".copy-status").TextContent.ShouldBeEmpty(),
            TimeSpan.FromSeconds(4));
    }

    [Fact]
    public async Task Copied_does_not_follow_to_the_other_tab()
    {
        CopyModule(true);
        DetailReturns(Detail(BinaryData.FromString("short")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        await ClickCopyAsync(panel, "Copy");
        panel.WaitForAssertion(() => panel.Find(".copy-status").TextContent.ShouldBe("Copied"));

        await panel.InvokeAsync(() => Tab(panel, "Message Properties").Click());

        panel.Find(".copy-status").TextContent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Copied_does_not_follow_to_another_message()
    {
        CopyModule(true);
        DetailReturns(Detail(BinaryData.FromString("short")));
        Messages.GetDetailAsync(Queue, Arg.Any<SubQueueKind>(), 43, Arg.Any<CancellationToken>())
            .Returns(Detail(BinaryData.FromString("other")) with { SequenceNumber = 43, MessageId = "message-43" });
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        await ClickCopyAsync(panel, "Copy");
        panel.Find(".copy-status").TextContent.ShouldBe("Copied");

        await panel.InvokeAsync(() => panel.Render(parameters => parameters
            .Add(component => component.SequenceNumber, 43L)));

        panel.WaitForAssertion(() => panel.Find("pre.message-body").TextContent.ShouldBe("other"));
        panel.Find(".copy-status").TextContent.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_copy_answered_after_a_tab_switch_says_nothing_on_the_other_tab()
    {
        BunitJSModuleInterop module = JSInterop.SetupModule(BrowserScript.ModulePath);
        module.Mode = JSRuntimeMode.Loose;
        JSRuntimeInvocationHandler<bool> pending = module.Setup<bool>("copyText", _ => true);
        DetailReturns(Detail(BinaryData.FromString("short")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        Task copy = ClickCopyAsync(panel, "Copy");
        await panel.InvokeAsync(() => Tab(panel, "Message Properties").Click());
        pending.SetResult(true);
        await copy;

        panel.Find(".copy-status").TextContent.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_copy_answered_after_another_message_opened_says_nothing_and_its_trace_names_the_copied_one()
    {
        CaptureLoggerProvider capture = new();
        Services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(capture));
        BunitJSModuleInterop module = JSInterop.SetupModule(BrowserScript.ModulePath);
        module.Mode = JSRuntimeMode.Loose;
        JSRuntimeInvocationHandler<bool> pending = module.Setup<bool>("copyText", _ => true);
        DetailReturns(Detail(BinaryData.FromString("short")));
        Messages.GetDetailAsync(Queue, Arg.Any<SubQueueKind>(), 43, Arg.Any<CancellationToken>())
            .Returns(Detail(BinaryData.FromString("other")) with { SequenceNumber = 43, MessageId = "message-43" });
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        Task copy = ClickCopyAsync(panel, "Copy");
        await panel.InvokeAsync(() => panel.Render(parameters => parameters
            .Add(component => component.SequenceNumber, 43L)));
        panel.WaitForAssertion(() => panel.Find("pre.message-body").TextContent.ShouldBe("other"));
        pending.SetResult(true);
        await copy;

        panel.Find(".copy-status").TextContent.ShouldBeEmpty();
        capture.Entries.ShouldContain(entry => entry.Contains("Copy of message 42"));
        capture.Entries.ShouldNotContain(entry => entry.Contains("Copy of message 43"));
    }

    [Fact]
    public async Task Copy_on_the_properties_tab_copies_all_properties_as_json()
    {
        BunitJSModuleInterop module = CopyModule(true);
        MessageDetail detail = Detail(BinaryData.FromString("body text")) with
        {
            DeadLetterReason = "Rejected",
            ApplicationProperties = new Dictionary<string, string> { ["tenant"] = "north" }
        };
        DetailReturns(detail);
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel(SubQueueKind.DeadLetter, TimeSpan.FromDays(14));
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));
        await panel.InvokeAsync(() => Tab(panel, "Message Properties").Click());

        await ClickCopyAsync(panel, "Copy");

        string copied = CopiedText(module);
        copied.ShouldBe(MessagePropertiesJson.Format(detail, TimeSpan.FromDays(14)));
        copied.ShouldContain("\"deadLetter\"");
        copied.ShouldContain("\"tenant\": \"north\"");
        copied.ShouldNotContain("body text");
        panel.WaitForAssertion(() => panel.Find(".copy-status").TextContent.ShouldBe("Copied"));
    }

    [Fact]
    public async Task Copy_on_the_properties_tab_says_so_when_the_browser_refuses()
    {
        CopyModule(false);
        DetailReturns(Detail(BinaryData.FromString("x")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));
        await panel.InvokeAsync(() => Tab(panel, "Message Properties").Click());

        await ClickCopyAsync(panel, "Copy");

        panel.WaitForAssertion(() =>
            panel.Find(".copy-status").TextContent.ShouldBe("Copy is not available on this address"));
    }

    [Fact]
    public async Task An_empty_body_has_no_copy_on_the_body_tab_and_one_on_the_properties_tab()
    {
        CopyModule(true);
        DetailReturns(Detail(BinaryData.FromBytes([])));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));
        panel.FindAll(".copy-button").ShouldBeEmpty();

        await panel.InvokeAsync(() => Tab(panel, "Message Properties").Click());

        panel.FindAll(".copy-button").Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Copy_of_the_properties_writes_no_property_value_into_any_log_line_at_trace_level(bool accepted)
    {
        CaptureLoggerProvider capture = new();
        Services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(capture));
        BunitJSModuleInterop module = CopyModule(accepted);
        if (!accepted)
        {
            module.Setup<bool>("copyText", _ => true).SetException(new JSException("value-marker-91c2"));
        }

        DetailReturns(Detail(BinaryData.FromString("x")) with
        {
            Subject = "value-marker-91c2",
            DeadLetterErrorDescription = "value-marker-91c2",
            ApplicationProperties = new Dictionary<string, string> { ["tenant"] = "value-marker-91c2" }
        });
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() => panel.Find("pre.message-body"));
        await panel.InvokeAsync(() => Tab(panel, "Message Properties").Click());

        await ClickCopyAsync(panel, "Copy");

        panel.WaitForAssertion(() => panel.Find(".copy-status").TextContent.ShouldNotBeEmpty());
        capture.Entries.ShouldNotBeEmpty();
        capture.Entries.ShouldAllBe(entry => !entry.Contains("value-marker-91c2"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Copy_writes_no_body_text_into_any_log_line_at_trace_level(bool accepted)
    {
        CaptureLoggerProvider capture = new();
        Services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(capture));
        BunitJSModuleInterop module = CopyModule(accepted);
        if (!accepted)
        {
            module.Setup<bool>("copyText", _ => true).SetException(new JSException("body-marker-7f3a"));
        }

        DetailReturns(Detail(BinaryData.FromString("""{"secret":"body-marker-7f3a"}""")));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        await ClickCopyAsync(panel, "Copy");

        panel.WaitForAssertion(() => panel.Find(".copy-status").TextContent.ShouldNotBeEmpty());
        capture.Entries.ShouldNotBeEmpty();
        capture.Entries.ShouldAllBe(entry => !entry.Contains("body-marker-7f3a"));
    }

    private BunitJSModuleInterop CopyModule(bool accepted)
    {
        BunitJSModuleInterop module = JSInterop.SetupModule(BrowserScript.ModulePath);
        module.Mode = JSRuntimeMode.Loose;
        module.Setup<bool>("copyText", _ => true).SetResult(accepted);
        return module;
    }

    private static async Task ClickCopyAsync(IRenderedComponent<MessageDetailPanel> panel, string label)
    {
        panel.WaitForAssertion(() => panel.Find(".copy-button").TextContent.Trim().ShouldBe(label));
        IRenderedComponent<FluentButton> copy = panel.FindComponents<FluentButton>()
            .Single(button => button.Instance.Class == "copy-button");
        await panel.InvokeAsync(() => copy.Instance.OnClick.InvokeAsync());
    }

    private static string CopiedText(BunitJSModuleInterop module)
    {
        return (string) module.VerifyInvoke("copyText").Arguments[0]!;
    }

    private static string? Hover(IRenderedComponent<MessageDetailPanel> panel, string property)
    {
        return panel.FindAll("dl.properties dt").Single(term => term.TextContent.Trim() == property)
            .NextElementSibling!.GetAttribute("title");
    }

    [Fact]
    public async Task MessageDetail_shows_a_message_it_is_given_without_reading_it_from_the_emulator()
    {
        MessageDetail received = Detail(BinaryData.FromString("""{"id":7}""")) with { DeliveryCount = 2 };

        IRenderedComponent<MessageDetailPanel> panel = Render<MessageDetailPanel>(parameters => parameters
            .Add(component => component.Entity, Queue)
            .Add(component => component.SequenceNumber, 42L)
            .Add(component => component.Detail, received));

        panel.Find("pre.message-body").TextContent.ShouldBe("{\n  \"id\": 7\n}");
        Properties(panel).ShouldContain(("Delivery count", "2"));
        await Messages.DidNotReceive().GetDetailAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(),
            Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    private IRenderedComponent<MessageDetailPanel> RenderPanel(
        SubQueueKind subQueue = SubQueueKind.Main,
        TimeSpan? entityDefault = null)
    {
        return Render<MessageDetailPanel>(parameters => parameters
            .Add(component => component.Entity, Queue)
            .Add(component => component.SubQueue, subQueue)
            .Add(component => component.SequenceNumber, 42L)
            .Add(component => component.EntityDefaultTimeToLive, entityDefault));
    }

    private void DetailReturns(MessageDetail detail)
    {
        Messages.GetDetailAsync(Queue, Arg.Any<SubQueueKind>(), 42, Arg.Any<CancellationToken>()).Returns(detail);
    }

    private static IReadOnlyList<(string, string)> Properties(IRenderedComponent<MessageDetailPanel> panel)
    {
        return panel.FindAll("dl.properties dt")
            .Select(term => (term.TextContent.Trim(), term.NextElementSibling!.TextContent.Trim()))
            .ToArray();
    }

    private static MessageDetail Detail(BinaryData body)
    {
        DateTimeOffset enqueued = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        return new MessageDetail
        {
            SequenceNumber = 42,
            MessageId = "message-42",
            State = "Active",
            DeliveryCount = 0,
            EnqueuedTime = enqueued,
            ScheduledEnqueueTime = default,
            ExpiresAt = enqueued.AddHours(1),
            TimeToLive = TimeSpan.FromHours(1),
            ContentType = "application/json",
            CorrelationId = null,
            SessionId = null,
            PartitionKey = null,
            ReplyTo = null,
            To = null,
            Subject = "order-created",
            Body = body,
            ApplicationProperties = new Dictionary<string, string>(),
            DeadLetterReason = null,
            DeadLetterErrorDescription = null,
            DeadLetterSource = null
        };
    }
}
