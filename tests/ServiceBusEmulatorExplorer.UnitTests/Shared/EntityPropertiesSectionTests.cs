using System.Text.RegularExpressions;
using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Shared;

public sealed class EntityPropertiesSectionTests : ExplorerComponentTest
{
    private static readonly EntityProperties Queue = new()
    {
        Kind = EntityKind.Queue,
        Status = "Active",
        LockDuration = TimeSpan.FromMinutes(1),
        MaxDeliveryCount = 5,
        DefaultMessageTimeToLive = TimeSpan.FromHours(1),
        DeadLetteringOnMessageExpiration = true,
        RequiresSession = false,
        ForwardTo = null,
        ForwardDeadLetteredMessagesTo = "audit",
        MaxSizeInMegabytes = 100,
        RequiresDuplicateDetection = false,
        DuplicateDetectionHistoryTimeWindow = TimeSpan.FromMinutes(10)
    };

    [Fact]
    public void EntityProperties_of_a_queue_show_every_field_with_dashes_for_empty_forwards()
    {
        IRenderedComponent<EntityPropertiesSection> section = Render<EntityPropertiesSection>(parameters =>
            parameters.Add(component => component.Properties, Queue));

        Rows(section).ShouldBe(
        [
            ("Status", "Active"),
            ("Lock duration", "00:01:00"),
            ("Max delivery count", "5"),
            ("Default message time to live", "01:00:00"),
            ("Dead-lettering on message expiration", "Yes"),
            ("Requires session", "No"),
            ("Forward to", "—"),
            ("Forward dead-lettered messages to", "audit"),
            ("Max size (MB)", "100"),
            ("Requires duplicate detection", "No"),
            ("Duplicate detection history window", "00:10:00")
        ]);
        string note = Regex.Replace(section.Find(".properties-note").TextContent, @"\s+", " ").Trim();
        note.ShouldBe(
            "What the emulator reports through its admin API. This can differ from the emulator's config file: for " +
            "example, for an entity without duplicate detection it reports the duplicate detection window as " +
            "00:10:00 whatever the file says; with duplicate detection on, it reports the configured window.");
    }

    [Fact]
    public void EntityProperties_show_only_the_fields_of_a_topic_or_a_subscription()
    {
        EntityProperties topic = new()
        {
            Kind = EntityKind.Topic, Status = "Active", DefaultMessageTimeToLive = TimeSpan.FromHours(1),
            MaxSizeInMegabytes = 100, RequiresDuplicateDetection = false,
            DuplicateDetectionHistoryTimeWindow = TimeSpan.FromMinutes(10)
        };
        EntityProperties subscription = new()
        {
            Kind = EntityKind.Subscription, Status = "Active", LockDuration = TimeSpan.FromSeconds(30),
            MaxDeliveryCount = 3,
            DefaultMessageTimeToLive = TimeSpan.FromHours(1), DeadLetteringOnMessageExpiration = false,
            RequiresSession = true
        };

        EntityPropertiesSection.Rows(topic).Select(row => row.Name).ShouldBe(
        [
            "Status", "Default message time to live", "Max size (MB)", "Requires duplicate detection",
            "Duplicate detection history window"
        ]);
        EntityPropertiesSection.Rows(subscription).Select(row => row.Name).ShouldBe(
        [
            "Status", "Lock duration", "Max delivery count", "Default message time to live",
            "Dead-lettering on message expiration", "Requires session", "Forward to",
            "Forward dead-lettered messages to"
        ]);
    }

    [Fact]
    public void EntityProperties_are_collapsed_by_default_and_say_when_they_load_or_fail()
    {
        IRenderedComponent<EntityPropertiesSection> loading = Render<EntityPropertiesSection>();
        IRenderedComponent<EntityPropertiesSection> failed = Render<EntityPropertiesSection>(parameters =>
            parameters.Add(component => component.Error,
                new EmulatorError("The emulator did not answer at localhost:5300.", "detail")));
        IRenderedComponent<EntityPropertiesSection> loaded = Render<EntityPropertiesSection>(parameters =>
            parameters.Add(component => component.Properties, Queue));

        loaded.FindComponent<FluentAccordionItem>().Instance.Expanded.ShouldBeFalse();
        loaded.FindComponent<FluentAccordionItem>().Instance.Header.ShouldBe("Properties");
        loading.FindComponent<FluentAccordionItem>().Instance.Header.ShouldBe("Properties (loading…)");
        failed.FindComponent<FluentAccordionItem>().Instance.Header.ShouldBe("Properties (could not be read)");
        failed.FindComponent<ErrorBar>().Instance.Error.Summary
            .ShouldBe("The emulator did not answer at localhost:5300.");
    }

    private static IReadOnlyList<(string, string)> Rows(IRenderedComponent<EntityPropertiesSection> section)
    {
        return section.FindAll("dl.properties dt")
            .Select(term => (term.TextContent.Trim(), term.NextElementSibling!.TextContent.Trim()))
            .ToList();
    }
}
