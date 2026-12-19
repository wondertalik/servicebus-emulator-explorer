using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Components.Pages;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Pages;

public sealed class ExplorerPageTests : ExplorerComponentTest
{
    private static readonly EntityAddress Queue = EntityAddress.ForQueue("orders");

    [Fact]
    public async Task Explorer_peeks_from_start_then_next_and_says_when_there_are_no_more()
    {
        Messages.CountAsync(Queue, Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(2, false), MessageCount.Zero, new MessageCount(1, false)));
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(7), Summary(8)]);
        Messages.PeekAsync(Queue, SubQueueKind.Main, 9, 25, Arg.Any<CancellationToken>()).Returns([]);
        Messages.PeekAsync(Queue, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);

        IRenderedComponent<Explorer> page = RenderAt("queues/orders");
        page.WaitForAssertion(() =>
        {
            page.Markup.ShouldContain("Messages (2)");
            page.Markup.ShouldContain("Dead-letter (1)");
            SequenceNumbers(page.FindComponents<MessageGrid>()[0]).ShouldBe(["7", "8"]);
            SequenceNumbers(page.FindComponents<MessageGrid>()[1]).ShouldBe(["3"]);
        });

        IRenderedComponent<MessageGrid> main = page.FindComponents<MessageGrid>()[0];
        IRenderedComponent<FluentButton> next = main.FindComponents<FluentButton>()
            .Single(button => button.Markup.Contains("Peek next"));
        await page.InvokeAsync(() => next.Instance.OnClick.InvokeAsync());

        page.WaitForAssertion(() =>
        {
            main.Markup.ShouldContain("There are no more messages.");
            SequenceNumbers(main).ShouldBe(["7", "8"]);
        });
    }

    [Fact]
    public async Task Explorer_opens_the_detail_panel_for_the_selected_message()
    {
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(7)]);
        IRenderedComponent<Explorer> page = RenderAt("queues/orders");
        page.WaitForAssertion(() => SequenceNumbers(page.FindComponents<MessageGrid>()[0]).ShouldBe(["7"]));

        await page.InvokeAsync(() => page.Row(7).Click());

        page.WaitForAssertion(() =>
        {
            IRenderedComponent<MessageDetailPanel> panel = page.FindComponent<MessageDetailPanel>();
            panel.Instance.SequenceNumber.ShouldBe(7);
            panel.Instance.SubQueue.ShouldBe(SubQueueKind.Main);
        });
        await Messages.Received().GetDetailAsync(Queue, SubQueueKind.Main, 7, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Explorer_without_an_open_message_shows_the_placeholder_under_the_list()
    {
        IRenderedComponent<Explorer> page = RenderWithRows(7);

        page.Find(".explorer-messages + .message-detail").TextContent
            .ShouldContain("Select a message to see its details.");
        OpenMessage(page).ShouldBeNull();
    }

    [Fact]
    public void The_page_asks_the_browser_for_the_keys_of_its_rows_and_panel_tabs()
    {
        BunitJSModuleInterop module = JSInterop.SetupModule(BrowserScript.ModulePath);
        module.Mode = JSRuntimeMode.Loose;

        IRenderedComponent<Explorer> page = RenderAt("queues/orders");

        page.WaitForAssertion(() => module.VerifyInvoke("listenForKeys"));
    }

    [Fact]
    public void An_empty_list_has_no_message_panel_under_it()
    {
        IRenderedComponent<Explorer> page = RenderAt("queues/orders");

        page.WaitForAssertion(() => page.Markup.ShouldContain("No messages."));
        PanelShown(page).ShouldBeFalse();
    }

    [Fact]
    public void An_empty_list_still_shows_the_message_the_address_names()
    {
        IRenderedComponent<Explorer> page = RenderAt("queues/orders?message=7");

        page.WaitForAssertion(() => page.Markup.ShouldContain("No messages."));
        OpenMessage(page).ShouldBe(7);
        PanelShown(page).ShouldBeTrue();
    }

    [Fact]
    public async Task The_message_panel_goes_away_on_a_tab_with_an_empty_list_and_comes_back_with_the_rows()
    {
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8);

        await SwitchTabAsync(page, "tab-dead-letter");
        page.WaitForAssertion(() => PanelShown(page).ShouldBeFalse());

        await SwitchTabAsync(page, "tab-messages");
        page.WaitForAssertion(() => PanelShown(page).ShouldBeTrue());
    }

    [Fact]
    public async Task Rows_checked_on_an_earlier_page_keep_the_panel_and_its_count_over_an_empty_page()
    {
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8);
        await CheckAsync(page, 7, true);
        await CheckAsync(page, 8, true);
        IRenderedComponent<MessageGrid> main = page.FindComponents<MessageGrid>()[0];
        Messages.PeekAsync(Queue, SubQueueKind.Main, 900, 25, Arg.Any<CancellationToken>()).Returns([]);

        await page.InvokeAsync(() => main.FindComponent<FluentTextInput>().Instance.ValueChanged.InvokeAsync("900"));
        await page.InvokeAsync(() => main.FindComponents<FluentButton>()
            .First(button => button.Markup.Contains("Peek from sequence number")).Instance.OnClick.InvokeAsync());
        page.WaitForAssertion(() => page.Markup.ShouldContain("No messages from sequence number 900."));

        PanelShown(page).ShouldBeTrue();
        page.Find(".message-detail").TextContent
            .ShouldContain("Selected 2 messages. Select one message to see its details.");
    }

    [Fact]
    public async Task The_chosen_panel_tab_stays_while_the_panel_is_out_of_sight_over_an_empty_list()
    {
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8);
        await page.InvokeAsync(() => page.Find("#detail-tab-properties").Click());

        await SwitchTabAsync(page, "tab-dead-letter");
        page.WaitForAssertion(() => PanelShown(page).ShouldBeFalse());
        await SwitchTabAsync(page, "tab-messages");

        page.WaitForAssertion(() => PanelShown(page).ShouldBeTrue());
        page.Find("#detail-tab-properties").GetAttribute("aria-selected").ShouldBe("true");
    }

    [Fact]
    public async Task Two_checked_rows_show_the_selected_count_instead_of_a_message()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8, 9);
        await page.InvokeAsync(() => page.Row(7).Click());
        navigation.Uri.ShouldEndWith("/queues/orders?message=7");

        await CheckAsync(page, 8, true);

        OpenMessage(page).ShouldBeNull();
        page.Find(".message-detail").TextContent
            .ShouldContain("Selected 2 messages. Select one message to see its details.");
        navigation.Uri.ShouldEndWith("/queues/orders");
        navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeTrue();
    }

    [Fact]
    public async Task Unchecking_down_to_one_row_shows_that_message()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8);
        await CheckAsync(page, 7, true);
        await CheckAsync(page, 8, true);

        await CheckAsync(page, 7, false);

        page.WaitForAssertion(() => OpenMessage(page).ShouldBe(8));
        navigation.Uri.ShouldEndWith("/queues/orders?message=8");
    }

    [Fact]
    public async Task Unchecking_the_last_row_shows_the_placeholder()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8);
        await page.InvokeAsync(() => page.Row(7).Click());

        await CheckAsync(page, 7, false);

        OpenMessage(page).ShouldBeNull();
        page.Find(".message-detail").TextContent.ShouldContain("Select a message to see its details.");
        navigation.Uri.ShouldEndWith("/queues/orders");
    }

    [Fact]
    public async Task Select_all_of_several_rows_shows_the_selected_count()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8, 9);
        await page.InvokeAsync(() => page.Row(7).Click());

        await page.InvokeAsync(() => page.Find("input.select-all-messages").Change(true));

        OpenMessage(page).ShouldBeNull();
        page.Find(".message-detail").TextContent
            .ShouldContain("Selected 3 messages. Select one message to see its details.");
        navigation.Uri.ShouldEndWith("/queues/orders");
        page.Markup.ShouldContain("Dead-letter selected (3)");
    }

    [Fact]
    public async Task A_linked_message_checks_nothing_and_gives_way_to_a_checked_row()
    {
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(7), Summary(8)]);
        IRenderedComponent<Explorer> page = RenderAt("queues/orders?message=7");
        page.WaitForAssertion(() => page.Find("input[aria-label='Select message 8']"));
        page.FindAll("input.select-message").ShouldAllBe(box => !box.HasAttribute("checked"));
        OpenMessage(page).ShouldBe(7);

        await CheckAsync(page, 8, true);

        page.WaitForAssertion(() => OpenMessage(page).ShouldBe(8));
    }

    private IRenderedComponent<Explorer> RenderWithRows(params long[] sequenceNumbers)
    {
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns(sequenceNumbers.Select(Summary).ToArray());
        IRenderedComponent<Explorer> page = RenderAt("queues/orders");
        page.WaitForAssertion(() =>
            page.Find($"input[aria-label='Select message {sequenceNumbers[^1]}']"));
        return page;
    }

    private static Task CheckAsync(IRenderedComponent<Explorer> page, long sequenceNumber, bool isChecked)
    {
        return page.InvokeAsync(() =>
            page.Find($"input[aria-label='Select message {sequenceNumber}']").Change(isChecked));
    }

    [Fact]
    public async Task Changing_the_queue_in_the_route_resets_counts_selection_and_messages()
    {
        EntityAddress invoices = EntityAddress.ForQueue("invoices");
        Messages.CountAsync(Queue, Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(2, false), MessageCount.Zero, new MessageCount(1, false)));
        Messages.CountAsync(invoices, Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(9, false), MessageCount.Zero, new MessageCount(4, false)));
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(7)]);
        Messages.PeekAsync(invoices, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(40)]);
        IRenderedComponent<Explorer> page = RenderAt("queues/orders");
        page.WaitForAssertion(() => page.Markup.ShouldContain("Messages (2)"));
        await page.InvokeAsync(() => page.Row(7).Click());
        page.WaitForAssertion(() => OpenMessage(page).ShouldBe(7));

        // As the router does: the new queue's address, which has no open message, then its route parameter.
        Services.GetRequiredService<NavigationManager>().NavigateTo("queues/invoices");
        page.Render(parameters => parameters.Add(explorer => explorer.QueueName, "invoices"));

        page.WaitForAssertion(() =>
        {
            page.Find("h1").TextContent.ShouldBe("invoices");
            page.Markup.ShouldContain("Messages (9)");
            page.Markup.ShouldContain("Dead-letter (4)");
            OpenMessage(page).ShouldBeNull();
            SequenceNumbers(page.FindComponents<MessageGrid>()[0]).ShouldBe(["40"]);
        });
    }

    [Fact]
    public void Changing_the_queue_in_the_route_loads_the_new_queue_properties()
    {
        EntityAddress invoices = EntityAddress.ForQueue("invoices");
        Entities.GetPropertiesAsync(Queue, Arg.Any<CancellationToken>()).Returns(Properties(TimeSpan.FromSeconds(30)));
        Entities.GetPropertiesAsync(invoices, Arg.Any<CancellationToken>())
            .Returns(Properties(TimeSpan.FromMinutes(5)));
        IRenderedComponent<Explorer> page = RenderAt("queues/orders");
        page.WaitForAssertion(() => LockDuration(page).ShouldBe("00:00:30"));

        page.Render(parameters => parameters.Add(explorer => explorer.QueueName, "invoices"));

        page.WaitForAssertion(() => LockDuration(page).ShouldBe("00:05:00"));
        Entities.Received(1).GetPropertiesAsync(invoices, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Properties_that_cannot_be_read_leave_the_messages_grid_working()
    {
        Entities.GetPropertiesAsync(Queue, Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Connection refused"));
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(7)]);

        IRenderedComponent<Explorer> page = RenderAt("queues/orders");

        page.WaitForAssertion(() =>
        {
            page.FindComponent<EntityPropertiesSection>().FindComponent<ErrorBar>().Instance.Error.Summary
                .ShouldBe("The emulator did not answer at localhost:5300.");
            SequenceNumbers(page.FindComponents<MessageGrid>()[0]).ShouldBe(["7"]);
        });
    }

    [Fact]
    public async Task Explorer_reads_the_entity_once_and_gives_its_default_time_to_live_to_the_detail_panel()
    {
        Entities.GetPropertiesAsync(Queue, Arg.Any<CancellationToken>()).Returns(Properties(TimeSpan.FromMinutes(1)));
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(7), Summary(8)]);
        IRenderedComponent<Explorer> page = RenderAt("queues/orders");
        page.WaitForAssertion(() => SequenceNumbers(page.FindComponents<MessageGrid>()[0]).ShouldBe(["7", "8"]));

        await page.InvokeAsync(() => page.Row(7).Click());
        await page.InvokeAsync(() => page.Row(8).Click());

        page.WaitForAssertion(() =>
            page.FindComponent<MessageDetailPanel>().Instance.EntityDefaultTimeToLive.ShouldBe(TimeSpan.FromHours(1)));
        await Entities.Received(1).GetPropertiesAsync(Queue, Arg.Any<CancellationToken>());
    }

    private static EntityProperties Properties(TimeSpan lockDuration)
    {
        return new EntityProperties
        {
            Kind = EntityKind.Queue, Status = "Active", LockDuration = lockDuration, MaxDeliveryCount = 10,
            DefaultMessageTimeToLive = TimeSpan.FromHours(1), DeadLetteringOnMessageExpiration = false,
            RequiresSession = false
        };
    }

    private static string LockDuration(IRenderedComponent<Explorer> page)
    {
        return page.FindAll(".entity-properties dl.properties dt").Single(term => term.TextContent == "Lock duration")
            .NextElementSibling!.TextContent;
    }

    [Fact]
    public void Explorer_for_a_subscription_peeks_the_subscription()
    {
        EntityAddress subscription = EntityAddress.ForSubscription("events", "all");
        Messages.PeekAsync(subscription, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(11)]);

        UseRenderer();
        IRenderedComponent<Explorer> page = Render<Explorer>(parameters => parameters
            .Add(explorer => explorer.TopicName, "events")
            .Add(explorer => explorer.SubscriptionName, "all"));

        page.WaitForAssertion(() =>
        {
            page.Find("h1").TextContent.ShouldBe("all");
            page.Find("a[href='topics/events']").TextContent.ShouldBe("Topic events");
            SequenceNumbers(page.FindComponents<MessageGrid>()[0]).ShouldBe(["11"]);
        });
    }

    [Fact]
    public void The_dead_letter_url_opens_the_dead_letter_tab()
    {
        IRenderedComponent<Explorer> page = RenderAt("queues/orders/dead-letter");

        page.FindComponent<FluentTabs>().Instance.ActiveTabId.ShouldBe("tab-dead-letter");
    }

    [Fact]
    public void The_url_without_a_suffix_opens_the_messages_tab()
    {
        IRenderedComponent<Explorer> page = RenderAt("queues/orders");

        page.FindComponent<FluentTabs>().Instance.ActiveTabId.ShouldBe("tab-messages");
    }

    [Fact]
    public async Task Switching_the_tab_changes_the_address_with_a_history_entry()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<Explorer> page = RenderAt("topics/events/subscriptions/all");

        await SwitchTabAsync(page, "tab-dead-letter");
        navigation.Uri.ShouldEndWith("/topics/events/subscriptions/all/dead-letter");
        navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeFalse();

        await SwitchTabAsync(page, "tab-messages");
        navigation.Uri.ShouldEndWith("/topics/events/subscriptions/all");
    }

    [Theory]
    [InlineData("queues/orders?message=8", 8L)]
    [InlineData("queues/orders", null)]
    public async Task An_address_restored_from_history_wins_over_the_checked_row(string restored, long? shown)
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8);
        await page.InvokeAsync(() => page.Row(7).Click());
        navigation.Uri.ShouldEndWith("/queues/orders?message=7");

        // Back or Forward: the address changes without a click in the list.
        await page.InvokeAsync(() => navigation.NavigateTo(restored));

        page.WaitForAssertion(() =>
        {
            OpenMessage(page).ShouldBe(shown);
            page.FindAll("input.select-message").ShouldAllBe(box => !box.HasAttribute("checked"));
            page.Markup.ShouldContain("Dead-letter selected (0)");
        });
    }

    [Fact]
    public async Task A_late_answer_to_the_page_s_own_address_leaves_a_row_clicked_since_then_checked()
    {
        LateNavigationManager navigation = new();
        Services.AddSingleton<NavigationManager>(navigation);
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8);
        navigation.Holds = true;

        // The second click comes before the browser has told of the address of the first one.
        await page.InvokeAsync(() => page.Row(7).Click());
        await page.InvokeAsync(() => page.Row(8).Click());
        await page.InvokeAsync(navigation.TellNext);
        await page.InvokeAsync(navigation.TellNext);

        navigation.Uri.ShouldEndWith("/queues/orders?message=8");
        page.WaitForAssertion(() =>
        {
            OpenMessage(page).ShouldBe(8);
            page.Find("input[aria-label='Select message 8']").HasAttribute("checked").ShouldBeTrue();
            page.Markup.ShouldContain("Dead-letter selected (1)");
        });
    }

    [Fact]
    public async Task A_row_unchecked_before_the_answer_to_its_address_leaves_no_message_open()
    {
        LateNavigationManager navigation = new();
        Services.AddSingleton<NavigationManager>(navigation);
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8);
        navigation.Holds = true;

        await page.InvokeAsync(() => page.Row(7).Click());
        await CheckAsync(page, 7, false);
        navigation.Asked.ShouldBe(2);
        await page.InvokeAsync(navigation.TellNext);
        await page.InvokeAsync(navigation.TellNext);

        navigation.Uri.ShouldEndWith("/queues/orders");
        page.WaitForAssertion(() =>
        {
            OpenMessage(page).ShouldBeNull();
            page.Markup.ShouldContain("Dead-letter selected (0)");
        });
    }

    [Fact]
    public async Task A_row_clicked_right_after_a_tab_switch_is_named_on_the_new_tab()
    {
        Messages.PeekAsync(Queue, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);
        LateNavigationManager navigation = new();
        Services.AddSingleton<NavigationManager>(navigation);
        IRenderedComponent<Explorer> page = RenderWithRows(7);
        navigation.Holds = true;

        await SwitchTabAsync(page, "tab-dead-letter");
        await page.InvokeAsync(() => page.Row(3).Click());
        await page.InvokeAsync(navigation.TellNext);
        await page.InvokeAsync(navigation.TellNext);

        navigation.Uri.ShouldEndWith("/queues/orders/dead-letter?message=3");
    }

    [Fact]
    public async Task An_address_restored_from_history_without_a_message_keeps_several_checked_rows()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8);
        await CheckAsync(page, 7, true);
        await CheckAsync(page, 8, true);

        await page.InvokeAsync(() => navigation.NavigateTo("queues/orders/dead-letter"));
        await page.InvokeAsync(() => navigation.NavigateTo("queues/orders"));

        page.WaitForAssertion(() => page.Markup.ShouldContain("Dead-letter selected (2)"));
    }

    [Fact]
    public void Back_and_forward_switch_the_tab()
    {
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        IRenderedComponent<Explorer> page = RenderAt("queues/orders");

        navigation.NavigateTo("queues/orders/dead-letter");
        page.WaitForAssertion(() =>
            page.FindComponent<FluentTabs>().Instance.ActiveTabId.ShouldBe("tab-dead-letter"));
        navigation.NavigateTo("queues/orders");

        page.WaitForAssertion(() => page.FindComponent<FluentTabs>().Instance.ActiveTabId.ShouldBe("tab-messages"));
    }

    [Fact]
    public async Task Checked_messages_and_loaded_pages_stay_across_a_tab_switch()
    {
        Messages.PeekAsync(Queue, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3), Summary(4)]);
        IRenderedComponent<Explorer> page = RenderAt("queues/orders/dead-letter");
        page.WaitForAssertion(() => page.FindAll("input.select-message").Count.ShouldBe(2));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 4']").Change(true));

        await SwitchTabAsync(page, "tab-messages");
        await SwitchTabAsync(page, "tab-dead-letter");

        page.Find("input[aria-label='Select message 4']").HasAttribute("checked").ShouldBeTrue();
        page.Markup.ShouldContain("Re-send selected (1)");
        await Messages.Received(1).PeekAsync(Queue, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_dead_letter_opens_in_the_detail_panel_from_the_dead_letter_tab()
    {
        Messages.PeekAsync(Queue, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);
        IRenderedComponent<Explorer> page = RenderAt("queues/orders/dead-letter");
        page.WaitForAssertion(() => page.Row(3));

        await page.InvokeAsync(() => page.Row(3).Click());

        page.WaitForAssertion(() =>
        {
            IRenderedComponent<MessageDetailPanel> panel = page.FindComponent<MessageDetailPanel>();
            panel.Instance.SequenceNumber.ShouldBe(3);
            panel.Instance.SubQueue.ShouldBe(SubQueueKind.DeadLetter);
        });
        Services.GetRequiredService<BunitNavigationManager>().Uri.ShouldEndWith("/queues/orders/dead-letter?message=3");
        await Messages.Received().GetDetailAsync(Queue, SubQueueKind.DeadLetter, 3, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Opening_a_message_puts_its_number_in_the_address_without_a_history_entry()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(7)]);
        IRenderedComponent<Explorer> page = RenderAt("queues/orders");
        page.WaitForAssertion(() => page.Row(7));

        await page.InvokeAsync(() => page.Row(7).Click());

        navigation.Uri.ShouldEndWith("/queues/orders?message=7");
        navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeTrue();
        page.WaitForAssertion(() => page.FindComponent<MessageDetailPanel>().Instance.SequenceNumber.ShouldBe(7));
    }

    [Fact]
    public async Task Closing_the_message_removes_the_parameter_without_a_history_entry()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        Messages.PeekAsync(Queue, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(7)]);
        IRenderedComponent<Explorer> page = RenderAt("queues/orders/dead-letter?message=7");
        page.WaitForAssertion(() => page.Find("input[aria-label='Select message 7']"));
        await CheckAsync(page, 7, true);

        // There is no Close button: unchecking the row closes its message.
        await CheckAsync(page, 7, false);

        navigation.Uri.ShouldEndWith("/queues/orders/dead-letter");
        navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeTrue();
        page.WaitForAssertion(() => OpenMessage(page).ShouldBeNull());
    }

    [Fact]
    public void A_link_with_a_message_opens_the_tab_and_the_message_even_when_it_is_not_on_the_first_page()
    {
        Messages.PeekAsync(Queue, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);

        IRenderedComponent<Explorer> page = RenderAt("queues/orders/dead-letter?message=900");

        page.FindComponent<FluentTabs>().Instance.ActiveTabId.ShouldBe("tab-dead-letter");
        IRenderedComponent<MessageDetailPanel> panel = page.FindComponent<MessageDetailPanel>();
        panel.Instance.SubQueue.ShouldBe(SubQueueKind.DeadLetter);
        panel.Instance.SequenceNumber.ShouldBe(900);
        page.WaitForAssertion(() =>
            Messages.Received().GetDetailAsync(Queue, SubQueueKind.DeadLetter, 900, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void A_linked_message_that_is_gone_shows_the_tab_with_a_note()
    {
        Messages.GetDetailAsync(Queue, SubQueueKind.Main, 900, Arg.Any<CancellationToken>())
            .Returns((MessageDetail?) null);

        IRenderedComponent<Explorer> page = RenderAt("queues/orders?message=900");

        page.WaitForAssertion(() => page.Markup.ShouldContain("Message 900 is no longer here."));
        page.FindComponents<MessageGrid>().Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-4")]
    [InlineData("")]
    public void A_message_value_that_is_not_a_number_is_ignored(string value)
    {
        IRenderedComponent<Explorer> page = RenderAt($"queues/orders?message={value}");

        OpenMessage(page).ShouldBeNull();
        page.FindComponents<MessageGrid>().Count.ShouldBe(2);
    }

    [Fact]
    public async Task Switching_the_tab_drops_the_message_parameter()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<Explorer> page = RenderAt("queues/orders?message=7");
        OpenMessage(page).ShouldBe(7);

        await SwitchTabAsync(page, "tab-dead-letter");

        navigation.Uri.ShouldEndWith("/queues/orders/dead-letter");
        page.WaitForAssertion(() => OpenMessage(page).ShouldBeNull());
    }

    [Fact]
    public async Task Switching_back_to_a_tab_with_one_checked_row_names_its_message_in_the_address()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8);
        await page.InvokeAsync(() => page.Row(7).Click());
        await SwitchTabAsync(page, "tab-dead-letter");
        navigation.Uri.ShouldEndWith("/queues/orders/dead-letter");

        await SwitchTabAsync(page, "tab-messages");

        navigation.Uri.ShouldEndWith("/queues/orders?message=7");
        page.WaitForAssertion(() => OpenMessage(page).ShouldBe(7));
    }

    [Fact]
    public async Task Switching_back_to_a_tab_with_two_checked_rows_names_no_message()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<Explorer> page = RenderWithRows(7, 8);
        await CheckAsync(page, 7, true);
        await CheckAsync(page, 8, true);
        await SwitchTabAsync(page, "tab-dead-letter");

        await SwitchTabAsync(page, "tab-messages");

        navigation.Uri.ShouldEndWith("/queues/orders");
        OpenMessage(page).ShouldBeNull();
        page.Find(".message-detail").TextContent.ShouldContain("Selected 2 messages.");
    }

    [Theory]
    [InlineData("queues/orders")]
    [InlineData("queues/orders/dead-letter")]
    public void Queue_page_has_no_breadcrumb_and_no_link_above_its_heading(string url)
    {
        IRenderedComponent<Explorer> page = RenderAt(url);

        page.FindAll(".breadcrumbs, .parent-topic").ShouldBeEmpty();
        page.FindAll("a[href='queues'], a[href='topics'], a[href='']").ShouldBeEmpty();
        page.Find("h1").TextContent.ShouldBe("orders");
    }

    [Theory]
    [InlineData("topics/events/subscriptions/all")]
    [InlineData("topics/events/subscriptions/all/dead-letter")]
    public void Subscription_page_has_one_link_to_its_topic_and_no_breadcrumb(string url)
    {
        IRenderedComponent<Explorer> page = RenderAt(url);

        page.FindAll(".breadcrumbs").ShouldBeEmpty();
        page.FindAll("a[href='topics'], a[href='queues']").ShouldBeEmpty();
        AngleSharp.Dom.IElement topic = page.Find("a.parent-topic");
        topic.GetAttribute("href").ShouldBe("topics/events");
        topic.TextContent.Trim().ShouldBe("Topic events");
        page.FindAll("a[href='topics/events']").Count.ShouldBe(1);
        page.Markup.ShouldNotContain("/ subscriptions");
        page.Find("h1").TextContent.ShouldBe("all");
    }

    [Fact]
    public void The_topic_link_escapes_the_topic_name()
    {
        IRenderedComponent<Explorer> page = RenderAt("topics/events%2Feu/subscriptions/all");

        page.Find("a.parent-topic").GetAttribute("href").ShouldBe("topics/events%2Feu");
        page.Find("a.parent-topic").TextContent.Trim().ShouldBe("Topic events/eu");
    }

    /// <summary>
    /// Renders the explorer as the router would for the URL: the address first, then the route's parameters.
    /// </summary>
    [Theory]
    [InlineData("topics")]
    [InlineData("queues")]
    [InlineData("")]
    [InlineData("queues/invoices")]
    public async Task A_tab_change_reported_after_the_address_left_the_page_does_not_navigate(string away)
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<Explorer> page = RenderAt("queues/orders");
        navigation.NavigateTo(away);

        await SwitchTabAsync(page, "tab-dead-letter");
        await SwitchTabAsync(page, "tab-messages");

        navigation.History.Count.ShouldBe(2);
        navigation.ToBaseRelativePath(navigation.Uri).ShouldBe(away);
    }

    [Fact]
    public async Task Leaving_the_page_does_not_switch_its_tab()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<Explorer> page = RenderAt("queues/orders/dead-letter");

        navigation.NavigateTo("topics");

        page.Instance.DeadLetterTab.ShouldBeTrue();
        page.FindComponent<FluentTabs>().Instance.ActiveTabId.ShouldBe("tab-dead-letter");
    }

    [Fact]
    public async Task Opening_or_closing_a_message_after_the_address_left_the_page_does_not_navigate()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(7)]);
        IRenderedComponent<Explorer> page = RenderAt("queues/orders?message=3");
        page.WaitForAssertion(() => page.Row(7));
        page.WaitForAssertion(() => page.Find("input[aria-label='Select message 7']"));
        AngleSharp.Dom.IElement box = page.Find("input[aria-label='Select message 7']");
        Func<Task> close = () => box.ChangeAsync(new ChangeEventArgs { Value = false });
        Func<Task> open = () => page.Row(7).ClickAsync(new MouseEventArgs());
        navigation.NavigateTo("topics");

        await page.InvokeAsync(open);
        await page.InvokeAsync(close);

        navigation.History.Count.ShouldBe(2);
        navigation.ToBaseRelativePath(navigation.Uri).ShouldBe("topics");
    }

    [Theory]
    [InlineData("queues/orders")]
    [InlineData("queues/orders/dead-letter")]
    [InlineData("queues/orders?message=7")]
    public async Task Tearing_the_page_down_does_not_navigate(string url)
    {
        IRenderedComponent<Explorer> page = RenderAt(url);
        page.WaitForAssertion(() => page.FindComponents<MessageGrid>().Count.ShouldBe(2));
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        int before = navigation.History.Count;

        await DisposeComponentsAsync();

        navigation.History.Count.ShouldBe(before);
        navigation.Uri.ShouldEndWith("/" + url);
    }

    [Theory]
    [InlineData("queues/orders")]
    [InlineData("queues/orders/dead-letter")]
    [InlineData("queues/orders?message=7")]
    public async Task A_static_render_does_not_navigate_while_it_renders_or_is_torn_down(string url)
    {
        IRenderedComponent<Explorer> page = RenderAt(url, false);
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        int before = navigation.History.Count;

        await SwitchTabAsync(page, url.Contains("dead-letter") ? "tab-messages" : "tab-dead-letter");
        await DisposeComponentsAsync();

        navigation.History.Count.ShouldBe(before);
    }

    private IRenderedComponent<Explorer> RenderAt(string url, bool interactive = true)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(url);
        string[] segments = url.Split('?')[0].Split('/').Select(Uri.UnescapeDataString).ToArray();
        UseRenderer(interactive);
        return segments[0] == "queues"
            ? Render<Explorer>(parameters => parameters.Add(explorer => explorer.QueueName, segments[1]))
            : Render<Explorer>(parameters => parameters
                .Add(explorer => explorer.TopicName, segments[1])
                .Add(explorer => explorer.SubscriptionName, segments[3]));
    }

    private static Task SwitchTabAsync(IRenderedComponent<Explorer> page, string tab)
    {
        IRenderedComponent<FluentTabs> tabs = page.FindComponent<FluentTabs>();
        return page.InvokeAsync(() => tabs.Instance.ActiveTabIdChanged.InvokeAsync(tab));
    }

    /// <summary>
    /// A navigation manager that, as in a browser, tells of a new address later than it was asked for.
    /// </summary>
    private sealed class LateNavigationManager : NavigationManager
    {
        private readonly Queue<string> _asked = new();

        public LateNavigationManager()
        {
            Initialize("http://localhost/", "http://localhost/");
        }

        public bool Holds { get; set; }

        public int Asked => _asked.Count;

        public void TellNext()
        {
            Uri = _asked.Dequeue();
            NotifyLocationChanged(false);
        }

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            _asked.Enqueue(ToAbsoluteUri(uri).AbsoluteUri);
            if (!Holds)
            {
                TellNext();
            }
        }
    }

    private static long? OpenMessage(IRenderedComponent<Explorer> page)
    {
        return page.FindComponent<MessageDetailPanel>().Instance.SequenceNumber;
    }

    private static bool PanelShown(IRenderedComponent<Explorer> page)
    {
        return !page.Find("section.message-detail").HasAttribute("hidden");
    }

    private static string[] SequenceNumbers(IRenderedComponent<MessageGrid> grid)
    {
        return grid.SequenceNumbers();
    }

    private static MessageSummary Summary(long sequenceNumber)
    {
        return new MessageSummary(sequenceNumber, $"message-{sequenceNumber}", DateTimeOffset.UtcNow, 0, "Active", 12,
            "subject");
    }
}
