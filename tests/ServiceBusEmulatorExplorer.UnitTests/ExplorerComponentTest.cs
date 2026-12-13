using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using ServiceBusEmulatorExplorer.Configuration;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests;

/// <summary>
/// bUnit context with Fluent UI and substituted explorer services.
/// </summary>
public abstract class ExplorerComponentTest : BunitContext
{
    protected ExplorerComponentTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddFluentUIComponents();
        Services.AddSingleton(Entities);
        Services.AddSingleton(Messages);
        Services.AddSingleton(Health);
        Services.AddSingleton(Options.Create(TestOptions.Explorer(refreshSeconds: 1)));
        Services.AddSingleton(Options.Create(new EmulatorOptions
            { Host = "localhost", AmqpPort = 5672, HttpPort = 5300 }));
        Services.AddSingleton<WriteGuard>();
        Services.AddSingleton<TimeProvider>(Time);
        Services.AddScoped<EntityCountState>();
        Services.AddScoped<BrowserScript>();
        Services.AddScoped<UiSettings>();
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([]);
        Entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns([]);
        Entities.GetNamespaceNameAsync(Arg.Any<CancellationToken>()).Returns("sbemulatorns");
        Entities.GetPropertiesAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>())
            .Returns(new EntityProperties
            {
                Kind = EntityKind.Queue,
                Status = "Active",
                DefaultMessageTimeToLive = TimeSpan.FromHours(1),
                RequiresSession = false
            });
        Entities.GetTopicPropertiesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new EntityProperties
                { Kind = EntityKind.Topic, Status = "Active", DefaultMessageTimeToLive = TimeSpan.FromHours(1) });
        Messages.CountAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(MessageCount.Zero, MessageCount.Zero, MessageCount.Zero));
        Messages.PeekAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(), Arg.Any<long?>(), Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns([]);
    }

    /// <summary>
    /// The components' clock: one minute before the lock time of <see cref="ReceivedMessages.LockedUntil"/>.
    /// </summary>
    protected ManualTimeProvider Time { get; } = new(ReceivedMessages.LockedUntil.AddMinutes(-1));

    protected IEntityService Entities { get; } = Substitute.For<IEntityService>();

    /// <summary>
    /// Renders interactively on the server, as the app does, or as the static prerender when false. Call after the
    /// services are set up, right before rendering, because it builds the renderer.
    /// </summary>
    protected void UseRenderer(bool interactive = true)
    {
        SetRendererInfo(interactive ? new RendererInfo("Server", true) : new RendererInfo("Static", false));
    }

    /// <summary>
    /// Runs the components in read-only mode; call before rendering.
    /// </summary>
    protected void UseReadOnlyMode()
    {
        Services.AddSingleton(Options.Create(TestOptions.Explorer(true, 1)));
    }

    protected IMessageService Messages { get; } = Substitute.For<IMessageService>();

    /// <summary>
    /// Renders the toast provider the layout has, so a test can read the toasts a page shows; call before the page.
    /// </summary>
    protected IRenderedComponent<FluentToastProvider> RenderToasts()
    {
        return Render<FluentToastProvider>();
    }

    protected HealthCheckService Health { get; } = Substitute.For<HealthCheckService>();
}
