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
    public void Select_all_checks_every_given_row_and_leaves_rows_of_an_earlier_page()
    {
        MessageSelection selection = new();
        selection.Toggle(1, true);

        selection.SetAll([10, 11], true);

        selection.Checked.Order().ShouldBe([1, 10, 11]);
        selection.AllChecked([10, 11]).ShouldBeTrue();
        selection.Open.ShouldBeNull();
    }

    [Fact]
    public void Select_all_of_a_single_row_shows_that_message()
    {
        MessageSelection selection = new();

        selection.SetAll([10], true);

        selection.Open.ShouldBe(10);
    }

    [Fact]
    public void Unchecking_select_all_unchecks_the_given_rows_only()
    {
        MessageSelection selection = new();
        selection.Toggle(1, true);
        selection.SetAll([10, 11], true);

        selection.SetAll([10, 11], false);

        selection.Checked.ShouldBe([1]);
        selection.AllChecked([10, 11]).ShouldBeFalse();
        selection.Open.ShouldBe(1);
    }

    [Fact]
    public void All_checked_is_false_for_some_rows_and_for_no_rows()
    {
        MessageSelection selection = new();
        selection.Toggle(10, true);

        selection.AllChecked([10, 11]).ShouldBeFalse();
        selection.AllChecked([]).ShouldBeFalse();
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

    [Fact]
    public void Retain_unchecks_the_rows_that_lost_their_checkbox()
    {
        MessageSelection selection = new();
        selection.Toggle(7, true);
        selection.Toggle(8, true);

        selection.Retain([7, 8], [8]);

        selection.Checked.ShouldBe([8]);
        selection.Open.ShouldBe(8);
    }

    [Fact]
    public void Retain_keeps_a_row_opened_without_a_checkbox_while_it_is_among_the_rows()
    {
        MessageSelection selection = new();
        selection.OpenOnly(7, false);

        selection.Retain([7, 8], [8]);

        selection.Open.ShouldBe(7);
    }

    [Fact]
    public void Retain_forgets_a_row_opened_without_a_checkbox_that_is_gone()
    {
        MessageSelection selection = new();
        selection.OpenOnly(7, false);

        selection.Retain([8], [8]);

        selection.Open.ShouldBeNull();
    }
}
