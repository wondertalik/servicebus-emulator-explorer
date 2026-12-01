using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.UnitTests.Models;

public sealed class MessageCountsTests
{
    [Fact]
    public void MessageCounts_below_the_limit_are_exact()
    {
        MessageCounts counts = new(new MessageCount(12, false), new MessageCount(3, false), new MessageCount(4, false));

        (counts.Active.ToString(), counts.Scheduled.ToString(), counts.DeadLetter.ToString(), counts.Total.ToString())
            .ShouldBe(("12", "3", "4", "19"));
    }

    [Fact]
    public void MessageCounts_of_a_capped_main_sub_queue_read_as_lower_bounds()
    {
        // 1000 messages peeked from the main sub-queue and more remain: 990 active and 10 scheduled seen so far.
        MessageCounts counts = new(new MessageCount(990, true), new MessageCount(10, true), new MessageCount(5, false));

        counts.Active.ToString().ShouldBe("990+");
        counts.Scheduled.ToString().ShouldBe("10+");
        counts.DeadLetter.ToString().ShouldBe("5");
        counts.Total.ToString().ShouldBe("1005+");
    }

    [Fact]
    public void MessageCounts_total_is_a_lower_bound_when_only_the_dead_letter_queue_is_capped()
    {
        MessageCounts counts = new(new MessageCount(3, false), MessageCount.Zero, new MessageCount(1000, true));

        counts.DeadLetter.ToString().ShouldBe("1000+");
        counts.Total.ToString().ShouldBe("1003+");
    }
}
