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
    public void Checkbox_click_keeps_the_other_rows_checked()
    {
        MessageSelection selection = new();
        selection.OpenOnly(1, hasCheckbox: true);

        selection.Toggle(2, true);

        selection.Checked.Order().ShouldBe([1, 2]);
    }

    [Fact]
    public void Two_checked_rows_show_no_message()
    {
        MessageSelection selection = new();
        selection.Toggle(1, true);
        selection.Open.ShouldBe(1);

        selection.Toggle(2, true);

        selection.Open.ShouldBeNull();
    }

    [Fact]
    public void Unchecking_down_to_one_row_shows_that_message()
    {
        MessageSelection selection = new();
        selection.Toggle(1, true);
        selection.Toggle(2, true);

        selection.Toggle(1, false);

        selection.Open.ShouldBe(2);
    }

    [Fact]
    public void Unchecking_the_last_row_shows_no_message()
    {
        MessageSelection selection = new();
        selection.Toggle(1, true);

        selection.Toggle(1, false);

        selection.Open.ShouldBeNull();
        selection.Checked.ShouldBeEmpty();
    }

    [Fact]
    public void A_checkbox_click_closes_a_message_opened_without_a_checkbox()
    {
        MessageSelection selection = new();
        selection.OpenOnly(5, hasCheckbox: false);
        selection.Toggle(1, true);

        selection.Toggle(1, false);

        selection.Open.ShouldBeNull();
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
