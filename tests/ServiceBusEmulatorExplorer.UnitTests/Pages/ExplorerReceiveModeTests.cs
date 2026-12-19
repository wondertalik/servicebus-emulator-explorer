using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using ServiceBusEmulatorExplorer.Components.Pages;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;
using static ServiceBusEmulatorExplorer.UnitTests.ReceivedMessages;

namespace ServiceBusEmulatorExplorer.UnitTests.Pages;

public sealed class ExplorerReceiveModeTests : ExplorerComponentTest
{
    private static readonly EntityAddress Orders = EntityAddress.ForQueue("orders");

    [Fact]
    public void The_explorer_opens_in_peek_mode()
    {
        IRenderedComponent<Explorer> page = RenderOrders();

        ModeSwitch(page).Instance.Value.ShouldBe("Peek mode");
        ModeSwitch(page).Instance.Label.ShouldBeNull();
        ModeSwitch(page).Instance.AriaLabel.ShouldBe("Mode");
        ModeSwitch(page).Instance.Disabled.ShouldBe(false);
        page.FindComponents<ReceiveView>().ShouldBeEmpty();
        page.FindComponents<MessageGrid>().Count.ShouldBe(2);
    }

    [Fact]
    public void ReadOnly_mode_renders_no_mode_switch()
    {
        UseReadOnlyMode();
        UseRenderer();

        IRenderedComponent<Explorer> page =
            Render<Explorer>(parameters => parameters.Add(explorer => explorer.QueueName, "orders"));

        page.WaitForAssertion(() => page.FindComponents<MessageGrid>().Count.ShouldBe(2));
        page.FindComponents<FluentSelect<string, string>>().ShouldBeEmpty();
    }

    [Fact]
    public void A_session_entity_disables_the_mode_switch_and_says_why()
    {
        Entities.GetPropertiesAsync(Orders, Arg.Any<CancellationToken>()).Returns(new EntityProperties
        {
            Kind = EntityKind.Queue, Status = "Active", DefaultMessageTimeToLive = TimeSpan.FromHours(1),
            RequiresSession = true
        });

        IRenderedComponent<Explorer> page = RenderOrders();

        ModeSwitch(page).Instance.Disabled.ShouldBe(true);
        page.Find("span.mode-switch").GetAttribute("title").ShouldNotBeNull().ShouldContain("requires sessions");
    }

    [Fact]
    public async Task Receive_mode_replaces_the_open_tabs_list_and_its_actions_and_leaves_the_address_alone()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        string address = Navigation.Uri;

        await SwitchAsync(page, "receive");

        IRenderedComponent<ReceiveView> view = page.FindComponent<ReceiveView>();
        (view.Instance.Entity, view.Instance.SubQueue).ShouldBe((Orders, SubQueueKind.Main));
        // No peeked list in either tab: the other tab's list would show for a moment when that tab is opened.
        page.FindComponents<MessageGrid>().ShouldBeEmpty();
        ButtonTexts(page).ShouldContain("Receive messages");
        ButtonTexts(page).ShouldContain("Send message");
        ButtonTexts(page).ShouldNotContain(text => text.StartsWith("Dead-letter selected"));
        ButtonTexts(page).ShouldNotContain("Purge");
        Navigation.Uri.ShouldBe(address);
        await Messages.DidNotReceive().ReceiveAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(),
            Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_panel_names_the_lock_duration_and_the_max_delivery_count_of_the_entity()
    {
        Entities.GetPropertiesAsync(Orders, Arg.Any<CancellationToken>()).Returns(new EntityProperties
        {
            Kind = EntityKind.Queue, Status = "Active", DefaultMessageTimeToLive = TimeSpan.FromHours(1),
            RequiresSession = false, LockDuration = TimeSpan.FromSeconds(30), MaxDeliveryCount = 5
        });
        IRenderedComponent<Explorer> page = RenderOrders();
        await SwitchAsync(page, "receive");

        await ClickAsync(page, "Receive messages");

        string text = page.FindComponent<ReceivePanel>().Find(".side-panel-body").TextContent;
        text.ShouldContain("30 seconds");
        text.ShouldContain("max delivery count 5");
    }

    [Fact]
    public async Task Going_back_to_peek_mode_releases_the_held_messages_and_peeks_again()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        IReceivedBatch batch = await ReceiveAsync(page, Received(7));
        Messages.ClearReceivedCalls();

        await SwitchAsync(page, "peek");

        page.WaitForAssertion(() => page.FindComponents<MessageGrid>().Count.ShouldBe(2));
        page.FindComponents<ReceiveView>().ShouldBeEmpty();
        await batch.Received(1).DisposeAsync();
        await Messages.Received().PeekAsync(Orders, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Switching_the_tab_releases_the_held_messages_and_receive_mode_follows_to_the_new_tab()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        IReceivedBatch batch = await ReceiveAsync(page, Received(7));

        await page.InvokeAsync(() => Navigation.NavigateTo("queues/orders/dead-letter"));

        page.WaitForAssertion(() =>
            page.FindComponent<ReceiveView>().Instance.SubQueue.ShouldBe(SubQueueKind.DeadLetter));
        await batch.Received(1).DisposeAsync();
        page.FindAll(".received-status").ShouldBeEmpty();
    }

    [Fact]
    public async Task Leaving_the_page_releases_the_held_messages()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        IReceivedBatch batch = await ReceiveAsync(page, Received(7));

        await DisposeComponentsAsync();

        await batch.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task Another_entity_on_the_same_page_starts_in_peek_mode_and_releases_the_held_messages()
    {
        UseRenderer();
        Navigation.NavigateTo("queues/orders");
        IRenderedComponent<Explorer> page =
            Render<Explorer>(parameters => parameters.Add(explorer => explorer.QueueName, "orders"));
        page.WaitForAssertion(() => ModeSwitch(page).Instance.Disabled.ShouldBe(false));
        IReceivedBatch batch = await ReceiveAsync(page, Received(7));

        Navigation.NavigateTo("queues/invoices");
        page.Render(parameters => parameters.Add(explorer => explorer.QueueName, "invoices"));

        page.WaitForAssertion(() => page.FindComponents<MessageGrid>().Count.ShouldBe(2));
        page.FindComponents<ReceiveView>().ShouldBeEmpty();
        ModeSwitch(page).Instance.Value.ShouldBe("Peek mode");
        await batch.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task Receive_mode_has_no_message_panel_until_messages_are_received()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        await SwitchAsync(page, "receive");
        page.Find("section.message-detail").HasAttribute("hidden").ShouldBeTrue();

        await ReceiveAsync(page, Received(7));

        page.WaitForAssertion(() => page.Find("section.message-detail").HasAttribute("hidden").ShouldBeFalse());
    }

    [Fact]
    public async Task A_received_message_opens_from_what_the_page_holds_without_a_peek_or_a_change_of_address()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        await ReceiveAsync(page, Received(7), Received(8));
        string address = Navigation.Uri;

        await page.InvokeAsync(() => page.Row(8).Click());

        IRenderedComponent<MessageDetailPanel> panel = page.FindComponent<MessageDetailPanel>();
        panel.Instance.SequenceNumber.ShouldBe(8);
        panel.Find("pre.message-body").TextContent.ShouldBe("{\n  \"id\": 8\n}");
        page.FindAll(".explorer-messages + .message-detail").Count.ShouldBe(1);
        Navigation.Uri.ShouldBe(address);
        await Messages.DidNotReceive().GetDetailAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(),
            Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Two_checked_received_rows_show_the_selected_count_instead_of_a_message()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        await ReceiveAsync(page, Received(7), Received(8));
        await page.InvokeAsync(() => page.Row(7).Click());

        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 8']").Change(true));

        page.FindComponent<MessageDetailPanel>().Instance.SequenceNumber.ShouldBeNull();
        page.Find(".message-detail").TextContent
            .ShouldContain("Selected 2 messages. Select one message to see its details.");
    }

    [Fact]
    public async Task Closing_a_received_message_takes_the_detail_panel_away_and_keeps_the_rows()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        IReceivedBatch batch = await ReceiveAsync(page, Received(7), Received(8));
        await page.InvokeAsync(() => page.Row(8).Click());
        page.FindComponent<MessageDetailPanel>().Instance.SequenceNumber.ShouldBe(8);

        // There is no Close button: unchecking the row closes its message.
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 8']").Change(false));

        page.FindComponent<MessageDetailPanel>().Instance.SequenceNumber.ShouldBeNull();
        page.Find(".message-detail").TextContent.ShouldContain("Select a message to see its details.");
        page.FindAll(".received-status").Count.ShouldBe(2);
        await batch.DidNotReceive().DisposeAsync();
    }

    [Fact]
    public async Task The_panel_names_a_lock_duration_of_whole_minutes_in_minutes()
    {
        Entities.GetPropertiesAsync(Orders, Arg.Any<CancellationToken>()).Returns(new EntityProperties
        {
            Kind = EntityKind.Queue, Status = "Active", DefaultMessageTimeToLive = TimeSpan.FromHours(1),
            RequiresSession = false, LockDuration = TimeSpan.FromMinutes(5), MaxDeliveryCount = 5
        });
        IRenderedComponent<Explorer> page = RenderOrders();
        await SwitchAsync(page, "receive");

        await ClickAsync(page, "Receive messages");

        page.FindComponent<ReceivePanel>().Find(".side-panel-body").TextContent.ShouldContain("locked for 5 minutes");
    }

    [Fact]
    public async Task Entering_receive_mode_takes_an_open_message_out_of_the_address()
    {
        UseRenderer();
        Navigation.NavigateTo("queues/orders?message=3");
        IRenderedComponent<Explorer> page =
            Render<Explorer>(parameters => parameters.Add(explorer => explorer.QueueName, "orders"));
        page.Instance.Message.ShouldBe("3");
        page.WaitForAssertion(() => ModeSwitch(page).Instance.Disabled.ShouldBe(false));

        await SwitchAsync(page, "receive");

        Navigation.Uri.ShouldEndWith("queues/orders");
    }

    [Fact]
    public async Task An_action_in_receive_mode_counts_the_tabs_again()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        Messages.ClearReceivedCalls();

        await ReceiveAsync(page, Received(7));

        await Messages.Received().CountAsync(Orders, Arg.Any<CancellationToken>());
    }

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    private IRenderedComponent<Explorer> RenderOrders()
    {
        UseRenderer();
        Navigation.NavigateTo("queues/orders");
        IRenderedComponent<Explorer> page =
            Render<Explorer>(parameters => parameters.Add(explorer => explorer.QueueName, "orders"));
        page.WaitForAssertion(() => page.FindComponents<MessageGrid>().Count.ShouldBe(2));
        page.WaitForAssertion(() => ModeSwitch(page).ShouldNotBeNull());
        return page;
    }

    /// <summary>
    /// Switches to Receive mode and receives these messages; returns the handle that holds them.
    /// </summary>
    private async Task<IReceivedBatch> ReceiveAsync(IRenderedComponent<Explorer> page,
        params ReceivedMessage[] received)
    {
        IReceivedBatch batch = Batch(() => received);
        Messages.ReceiveAsync(Orders, Arg.Any<SubQueueKind>(), Arg.Any<ReceiveOptions>(),
            Arg.Any<CancellationToken>()).Returns(batch);
        await SwitchAsync(page, "receive");
        await ClickAsync(page, "Receive messages");
        await ClickAsync(page.FindComponent<ReceivePanel>(), "Receive");
        page.WaitForAssertion(() => page.FindAll(".received-status").Count.ShouldBe(received.Length));
        return batch;
    }

    private static Task SwitchAsync(IRenderedComponent<Explorer> page, string mode)
    {
        string option = mode == "receive" ? "Receive mode" : "Peek mode";
        return page.InvokeAsync(() => ModeSwitch(page).Instance.ValueChanged.InvokeAsync(option));
    }

    private static IRenderedComponent<FluentSelect<string, string>> ModeSwitch(IRenderedComponent<Explorer> page)
    {
        return page.FindComponent<FluentSelect<string, string>>();
    }

    private static async Task ClickAsync<T>(IRenderedComponent<T> component, string text)
        where T : class, IComponent
    {
        IRenderedComponent<FluentButton> button = component.FindComponents<FluentButton>()
            .First(candidate => candidate.Find("fluent-button").TextContent.Trim() == text);
        await component.InvokeAsync(() => button.Instance.OnClick.InvokeAsync());
    }

    private static IReadOnlyList<string> ButtonTexts(IRenderedComponent<Explorer> page)
    {
        return page.FindComponents<FluentButton>().Select(button => button.Find("fluent-button").TextContent.Trim())
            .ToList();
    }
}
