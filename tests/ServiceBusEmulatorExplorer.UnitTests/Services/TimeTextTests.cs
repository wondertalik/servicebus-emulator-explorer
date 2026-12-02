using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class TimeTextTests
{
    private static readonly DateTimeOffset Winter = new(2026, 1, 15, 9, 30, 5, 123, TimeSpan.Zero);

    private static readonly DateTimeOffset Summer = new(2026, 7, 15, 9, 30, 5, 123, TimeSpan.Zero);

    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private static readonly TimeZoneInfo Tokyo = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");

    [Fact]
    public void Local_shows_the_browser_zone_and_utc_in_the_hover_text()
    {
        TimeText text = TimeText.Format(Winter, TimeDisplay.Local, Tokyo);

        text.Shown.ShouldBe("2026-01-15 18:30:05");
        text.Hover.ShouldBe("2026-01-15 09:30:05.123 UTC");
    }

    [Fact]
    public void The_same_instant_differs_by_zone()
    {
        TimeText.Format(Winter, TimeDisplay.Local, Berlin).Shown.ShouldBe("2026-01-15 10:30:05");
        TimeText.Format(Winter, TimeDisplay.Local, Tokyo).Shown.ShouldBe("2026-01-15 18:30:05");
    }

    [Fact]
    public void Local_follows_daylight_saving_time_of_the_instant()
    {
        TimeText.Format(Winter, TimeDisplay.Local, Berlin).Shown.ShouldBe("2026-01-15 10:30:05");
        TimeText.Format(Summer, TimeDisplay.Local, Berlin).Shown.ShouldBe("2026-07-15 11:30:05");
    }

    [Fact]
    public void Utc_shows_utc_and_the_local_time_in_the_hover_text()
    {
        TimeText text = TimeText.Format(Summer, TimeDisplay.Utc, Berlin);

        text.Shown.ShouldBe("2026-07-15 09:30:05 UTC");
        text.Hover.ShouldBe("2026-07-15 11:30:05.123 local");
    }

    [Fact]
    public void Milliseconds_are_shown_when_asked_for()
    {
        TimeText.Format(Winter, TimeDisplay.Local, Tokyo, true).Shown.ShouldBe("2026-01-15 18:30:05.123");
        TimeText.Format(Winter, TimeDisplay.Utc, Tokyo, true).Shown.ShouldBe("2026-01-15 09:30:05.123 UTC");
    }

    [Fact]
    public void Without_a_known_zone_local_shows_utc()
    {
        TimeText text = TimeText.Format(Winter, TimeDisplay.Local, null);

        text.Shown.ShouldBe("2026-01-15 09:30:05 UTC");
        text.Hover.ShouldBe("2026-01-15 09:30:05.123 UTC");
    }
}
