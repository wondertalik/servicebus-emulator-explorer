using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class MessageSelectionTests
{
    [Fact]
    public void Nothing_is_checked_or_open_at_first()
    {
        MessageSelection selection = new();

        selection.Checked.ShouldBeEmpty();
        selection.Open.ShouldBeNull();
    }

    [Fact]
    public void Row_click_opens_the_message_and_checks_only_that_row()
    {
        MessageSelection selection = new();
        selection.Toggle(1, true);
        selection.Toggle(2, true);

        selection.OpenOnly(3, hasCheckbox: true);

        selection.Checked.ShouldBe([3]);
        selection.Open.ShouldBe(3);
    }

    [Fact]
    public void Row_without_checkbox_opens_but_checks_nothing()
    {
        MessageSelection selection = new();
        selection.Toggle(1, true);

        selection.OpenOnly(3, hasCheckbox: false);

        selection.Checked.ShouldBeEmpty();
        selection.IsChecked(3).ShouldBeFalse();
        selection.Open.ShouldBe(3);
    }

    [Fact]
    public void Clear_unchecks_every_row_and_closes_the_message()
    {
        MessageSelection selection = new();
        selection.OpenOnly(3, hasCheckbox: false);
        selection.Toggle(4, true);

        selection.Clear();

        selection.Checked.ShouldBeEmpty();
        selection.Open.ShouldBeNull();
    }
}
