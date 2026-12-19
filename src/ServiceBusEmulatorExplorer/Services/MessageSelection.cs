namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// The checked rows of one message grid and the row opened without a checkbox. The checked rows are what the
/// actions work on, and they decide which message the detail panel shows.
/// </summary>
public sealed class MessageSelection
{
    private readonly HashSet<long> _checked = [];

    private long? _openedWithoutCheckbox;

    /// <summary>
    /// Sequence numbers of the checked rows, on the page shown and on earlier pages.
    /// </summary>
    public IReadOnlyCollection<long> Checked => _checked;

    /// <summary>
    /// The one message to show: the only checked row, or a row opened without a checkbox while none is checked.
    /// Null when nothing is selected and when several rows are checked.
    /// </summary>
    public long? Open => _checked.Count switch
    {
        0 => _openedWithoutCheckbox,
        1 => _checked.Single(),
        _ => null
    };

    public bool IsChecked(long sequenceNumber)
    {
        return _checked.Contains(sequenceNumber);
    }

    /// <summary>
    /// A click on a row: its message opens and it is the only checked row, if it has a checkbox at all.
    /// </summary>
    public void OpenOnly(long sequenceNumber, bool hasCheckbox)
    {
        _checked.Clear();
        _openedWithoutCheckbox = null;
        if (hasCheckbox)
        {
            _checked.Add(sequenceNumber);
        }
        else
        {
            _openedWithoutCheckbox = sequenceNumber;
        }
    }

    /// <summary>
    /// A click on a checkbox: only that row changes.
    /// </summary>
    public void Toggle(long sequenceNumber, bool isChecked)
    {
        _openedWithoutCheckbox = null;
        if (isChecked)
        {
            _checked.Add(sequenceNumber);
        }
        else
        {
            _checked.Remove(sequenceNumber);
        }
    }

    /// <summary>
    /// The select-all checkbox: checks or unchecks the given rows of the page shown and leaves rows of earlier
    /// pages as they are.
    /// </summary>
    public void SetAll(IEnumerable<long> sequenceNumbers, bool isChecked)
    {
        _openedWithoutCheckbox = null;
        if (isChecked)
        {
            _checked.UnionWith(sequenceNumbers);
        }
        else
        {
            _checked.ExceptWith(sequenceNumbers);
        }
    }

    /// <summary>
    /// Whether every one of the given rows is checked; false when there is none.
    /// </summary>
    public bool AllChecked(IEnumerable<long> sequenceNumbers)
    {
        bool any = false;
        foreach (long sequenceNumber in sequenceNumbers)
        {
            if (!_checked.Contains(sequenceNumber))
            {
                return false;
            }

            any = true;
        }

        return any;
    }

    /// <summary>
    /// After the rows changed: unchecks the rows that no longer have a checkbox, such as a received message that is
    /// no longer locked, and forgets a row opened without a checkbox that is no longer among the rows.
    /// </summary>
    public void Retain(IEnumerable<long> rows, IEnumerable<long> withCheckbox)
    {
        _checked.IntersectWith(withCheckbox);
        if (_openedWithoutCheckbox is { } opened && !rows.Contains(opened))
        {
            _openedWithoutCheckbox = null;
        }
    }

    public void Clear()
    {
        _checked.Clear();
        _openedWithoutCheckbox = null;
    }
}
