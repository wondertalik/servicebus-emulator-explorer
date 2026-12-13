using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class PanelWidthTests
{
    [Theory]
    [InlineData(10d, 100d, 26d)]
    [InlineData(26d, 100d, 26d)]
    [InlineData(60d, 100d, 60d)]
    [InlineData(95d, 100d, 90d)]
    [InlineData(500d, null, 500d)]
    [InlineData(10d, null, 26d)]
    public void Clamp_keeps_the_width_between_26rem_and_90_percent_of_the_window(double width, double? window,
        double expected)
    {
        PanelWidth.Clamp(width, window).ShouldBe(expected);
    }

    [Fact]
    public void Clamp_on_a_window_narrower_than_the_minimum_keeps_the_minimum()
    {
        // The stylesheet lets the panel fill such a window; the stored width stays a usable one.
        PanelWidth.Clamp(40, 20).ShouldBe(26);
    }

    [Theory]
    [InlineData(null, 44)]
    [InlineData("", 44)]
    [InlineData("abc", 44)]
    [InlineData("NaN", 44)]
    [InlineData("60", 60)]
    [InlineData("60.5", 60.5)]
    [InlineData("10", 26)]
    [InlineData("500", 90)]
    public void Stored_width_is_read_clamped_or_replaced_by_the_default(string? stored, double expected)
    {
        PanelWidth.FromStored(stored, 100).ShouldBe(expected);
    }

    [Fact]
    public void Stored_text_is_invariant_and_round_trips()
    {
        PanelWidth.ToStored(60.5).ShouldBe("60.5");
        PanelWidth.FromStored(PanelWidth.ToStored(60.5), 100).ShouldBe(60.5);
    }
}
