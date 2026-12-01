using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;
using ServiceBusEmulatorExplorer.Components.Shared;

namespace ServiceBusEmulatorExplorer.UnitTests.Shared;

public sealed class AutoRefreshTests(ITestContextAccessor testContextAccessor) : ExplorerComponentTest
{
    private int _refreshes;

    [Fact]
    public async Task AutoRefresh_is_off_by_default()
    {
        IRenderedComponent<AutoRefresh> toggle = RenderToggle();

        await Task.Delay(TimeSpan.FromSeconds(1.5), testContextAccessor.Current.CancellationToken);

        toggle.FindComponent<FluentSwitch>().Instance.Value.ShouldBeFalse();
        _refreshes.ShouldBe(0);
    }

    [Fact]
    public async Task AutoRefresh_reloads_every_interval_once_switched_on()
    {
        IRenderedComponent<AutoRefresh> toggle = RenderToggle();

        await SwitchAsync(toggle, true);

        (await RefreshesReachAsync(2)).ShouldBeTrue();
    }

    [Fact]
    public async Task AutoRefresh_stops_when_switched_off_or_when_the_page_is_left()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        IRenderedComponent<AutoRefresh> toggle = RenderToggle();
        await SwitchAsync(toggle, true);
        (await RefreshesReachAsync(1)).ShouldBeTrue();

        await SwitchAsync(toggle, false);
        int afterOff = _refreshes;
        await Task.Delay(TimeSpan.FromSeconds(1.5), cancellationToken);
        Volatile.Read(ref _refreshes).ShouldBe(afterOff);

        await SwitchAsync(toggle, true);
        (await RefreshesReachAsync(afterOff + 1)).ShouldBeTrue();
        await DisposeComponentsAsync();
        int afterLeaving = _refreshes;
        await Task.Delay(TimeSpan.FromSeconds(1.5), cancellationToken);
        Volatile.Read(ref _refreshes).ShouldBe(afterLeaving);
    }

    // Refreshes do not re-render the toggle, so poll instead of WaitForAssertion.
    private async Task<bool> RefreshesReachAsync(int count)
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        while (Volatile.Read(ref _refreshes) < count && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50, cancellationToken);
        }

        return Volatile.Read(ref _refreshes) >= count;
    }

    private IRenderedComponent<AutoRefresh> RenderToggle()
    {
        return Render<AutoRefresh>(parameters => parameters.Add(component => component.OnRefresh, () =>
        {
            Interlocked.Increment(ref _refreshes);
            return Task.CompletedTask;
        }));
    }

    private static Task SwitchAsync(IRenderedComponent<AutoRefresh> toggle, bool on)
    {
        IRenderedComponent<FluentSwitch> fluentSwitch = toggle.FindComponent<FluentSwitch>();
        return toggle.InvokeAsync(() => fluentSwitch.Instance.ValueChanged.InvokeAsync(on));
    }
}
