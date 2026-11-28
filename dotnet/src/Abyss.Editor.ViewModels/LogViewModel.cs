using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One line of the Logs panel: an entry, with what a row shows of it worked out once.</summary>
/// <remarks>
/// Worked out when the entry arrives rather than when it is drawn, because a panel is drawn every
/// frame and the same few dozen rows are on screen for most of them.
/// </remarks>
public sealed class LogLineViewModel
{
    internal LogLineViewModel(LogEntry entry)
    {
        Entry = entry;

        DateTimeOffset local = entry.Time.ToLocalTime();
        Time = local.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        Stamp = local.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

        int end = entry.Message.IndexOf('\n', StringComparison.Ordinal);
        Headline = (end < 0 ? entry.Message : entry.Message[..end]).TrimEnd('\r');
        MoreLines = entry.Message.AsSpan().Count('\n');
        More = MoreLines == 1 ? "+1 line" : MoreLines > 1 ? $"+{MoreLines} lines" : string.Empty;
    }

    /// <summary>What was said.</summary>
    public LogEntry Entry { get; }

    /// <summary>How serious it was.</summary>
    public LogSeverity Severity => Entry.Severity;

    /// <summary>When it was said, on this machine's clock, to the second.</summary>
    public string Time { get; }

    /// <summary>
    /// When it was said, with the date and to the millisecond, which is what the details under the
    /// list show: two lines a second apart in a row are often the same moment in the details.
    /// </summary>
    public string Stamp { get; }

    /// <summary>Who said it.</summary>
    public string Source => Entry.Source;

    /// <summary>All of what was said, every line of it.</summary>
    public string Message => Entry.Message;

    /// <summary>Its first line, which is what a row shows.</summary>
    public string Headline { get; }

    /// <summary>How many lines it has after the first.</summary>
    public int MoreLines { get; }

    /// <summary>What a row says of those lines - "+40 lines" - or nothing when there are none.</summary>
    public string More { get; }
}

/// <summary>
/// The Logs panel: what the engine, the editor and the game have said, filtered by how serious it
/// was.
/// </summary>
/// <remarks>
/// <para>
/// <b>A button for each severity</b> that shows or hides it and says how many there are, and a
/// Clear. The counts are of what the panel holds, whichever are hidden, so a hidden error still
/// says it is there.
/// </para>
/// <para>
/// <b>It keeps its own copy</b>, of up to <see cref="Capacity"/> lines, rather than reading the
/// engine's each time: the engine keeps a few thousand for every reader, and a panel somebody
/// scrolls back through wants more than that and wants them to stay put. What either let go of is
/// counted in <see cref="Dropped"/>, so a panel that is not showing everything says so.
/// </para>
/// <para>
/// <b>A line can be picked</b>, and the details under the list show all of it. Picking it again
/// lets go, and so does anything that takes it off the list - its filter, Clear, or its being the
/// oldest past the capacity - because details of a line nobody can see on the list would be
/// details of nothing that is there.
/// </para>
/// </remarks>
public sealed class LogViewModel : ObservableObject
{
    /// <summary>The most lines the panel keeps. The oldest go first.</summary>
    public const int Capacity = 10_000;

    private readonly int _capacity;
    private readonly List<LogLineViewModel> _lines = [];
    private readonly List<LogLineViewModel> _shown = [];
    private readonly List<LogEntry> _pulled = [];
    private readonly int[] _counts = new int[3];
    private readonly bool[] _visible = [true, true, true];
    private long _dropped;
    private LogLineViewModel? _selected;

    /// <summary>A panel that keeps <see cref="Capacity"/> lines.</summary>
    public LogViewModel()
        : this(Capacity)
    {
    }

    /// <summary>A panel that keeps <paramref name="capacity"/> lines, which is what a test wants.</summary>
    public LogViewModel(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _capacity = capacity;
        Clear = new RelayCommand(ClearAll);
    }

    /// <summary>The lines the filters let through, oldest first.</summary>
    public IReadOnlyList<LogLineViewModel> Shown => _shown;

    /// <summary>How many lines the panel holds, shown or not.</summary>
    public int Count => _lines.Count;

    /// <summary>How many of them are information.</summary>
    public int InfoCount => _counts[Slot(LogSeverity.Info)];

    /// <summary>How many of them are warnings.</summary>
    public int WarningCount => _counts[Slot(LogSeverity.Warning)];

    /// <summary>How many of them are errors.</summary>
    public int ErrorCount => _counts[Slot(LogSeverity.Error)];

    /// <summary>
    /// How many lines are not here although they were said: let go of to stay under the capacity,
    /// or by the engine before the panel reached them. Cleared with the panel.
    /// </summary>
    public long Dropped => _dropped;

    /// <summary>Empties the panel, as its Clear button does.</summary>
    public RelayCommand Clear { get; }

    /// <summary>
    /// The line whose details are shown, or <see langword="null"/> when none is and there are no
    /// details to show.
    /// </summary>
    /// <exception cref="ArgumentException">The line is not one of <see cref="Shown"/>.</exception>
    public LogLineViewModel? Selected
    {
        get => _selected;
        set
        {
            if (value is not null && !_shown.Contains(value))
            {
                throw new ArgumentException("Only a line on the list can be picked.", nameof(value));
            }

            Set(ref _selected, value);
        }
    }

    /// <summary>
    /// What a click on a line does: picks it, or lets go of it if it is the one already picked.
    /// </summary>
    public void Click(LogLineViewModel line)
    {
        ArgumentNullException.ThrowIfNull(line);
        Selected = ReferenceEquals(line, _selected) ? null : line;
    }

    /// <summary>Lets go of the picked line, if there is one.</summary>
    public void Deselect() => Selected = null;

    /// <summary>
    /// What Copy puts on the clipboard: all of the picked line's message, every line of it, and a
    /// line break after it; null while none is picked.
    /// </summary>
    public string? Copied => _selected is { } line ? line.Message + Environment.NewLine : null;

    /// <summary>
    /// Picks the line <paramref name="by"/> lines on from the picked one - down the list for a
    /// positive number, up it for a negative - stopping at either end, as the arrow keys do.
    /// </summary>
    /// <returns>Whether a different line is picked now. Nothing picked, nothing moves.</returns>
    public bool Step(int by)
    {
        if (_selected is null)
        {
            return false;
        }

        int at = _shown.IndexOf(_selected);
        int to = Math.Clamp(at + by, 0, _shown.Count - 1);

        if (to == at)
        {
            return false;
        }

        Selected = _shown[to];
        return true;
    }

    /// <summary>Where the picked line is in <see cref="Shown"/>, or -1 when none is.</summary>
    public int SelectedIndex => _selected is null ? -1 : _shown.IndexOf(_selected);

    /// <summary>Whether information is shown.</summary>
    public bool ShowInfo
    {
        get => Shows(LogSeverity.Info);
        set => Show(LogSeverity.Info, value);
    }

    /// <summary>Whether warnings are shown.</summary>
    public bool ShowWarnings
    {
        get => Shows(LogSeverity.Warning);
        set => Show(LogSeverity.Warning, value);
    }

    /// <summary>Whether errors are shown.</summary>
    public bool ShowErrors
    {
        get => Shows(LogSeverity.Error);
        set => Show(LogSeverity.Error, value);
    }

    /// <summary>Whether lines of a severity are shown.</summary>
    public bool Shows(LogSeverity severity) => _visible[Slot(severity)];

    /// <summary>How many lines of a severity the panel holds.</summary>
    public int CountOf(LogSeverity severity) => _counts[Slot(severity)];

    /// <summary>Shows or hides lines of a severity.</summary>
    public void Show(LogSeverity severity, bool shown)
    {
        int slot = Slot(severity);

        if (_visible[slot] == shown)
        {
            return;
        }

        _visible[slot] = shown;
        _shown.Clear();
        _shown.AddRange(_lines.Where(line => Shows(line.Severity)));

        if (!shown && _selected?.Severity == severity)
        {
            Deselect();
        }

        Notify(severity switch
        {
            LogSeverity.Warning => nameof(ShowWarnings),
            LogSeverity.Error => nameof(ShowErrors),
            _ => nameof(ShowInfo),
        });
        Notify(nameof(Shown));
    }

    /// <summary>Reads whatever the engine has said since the last pull, and keeps it.</summary>
    /// <returns>How many lines arrived.</returns>
    /// <remarks>Cheap when there is nothing new - one call that finds nothing - so it can run every frame.</remarks>
    public int Pull(LogReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        long missed = reader.Missed;
        _pulled.Clear();
        int read = reader.Read(_pulled);

        _dropped += reader.Missed - missed;
        Add(_pulled);
        return read;
    }

    /// <summary>Keeps lines, letting go of the oldest past the capacity.</summary>
    public void Add(IEnumerable<LogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        bool added = false;

        foreach (LogEntry entry in entries)
        {
            var line = new LogLineViewModel(entry);
            _lines.Add(line);
            _counts[Slot(line.Severity)]++;

            if (Shows(line.Severity))
            {
                _shown.Add(line);
            }

            added = true;
        }

        if (!added)
        {
            return;
        }

        Trim();
        Notify(nameof(Shown));
        Counted();
    }

    private void Trim()
    {
        int excess = _lines.Count - _capacity;

        if (excess <= 0)
        {
            return;
        }

        long last = _lines[excess - 1].Entry.Sequence;

        for (int at = 0; at < excess; at++)
        {
            _counts[Slot(_lines[at].Severity)]--;
        }

        _lines.RemoveRange(0, excess);

        // What was shown of them is the start of what is shown, because both are in order.
        int shown = 0;
        while (shown < _shown.Count && _shown[shown].Entry.Sequence <= last)
        {
            shown++;
        }

        _shown.RemoveRange(0, shown);
        _dropped += excess;
        Notify(nameof(Dropped));

        if (_selected is not null && _selected.Entry.Sequence <= last)
        {
            Deselect();
        }
    }

    private void ClearAll()
    {
        _lines.Clear();
        _shown.Clear();
        Array.Clear(_counts);
        _dropped = 0;
        Deselect();

        Notify(nameof(Shown));
        Notify(nameof(Dropped));
        Counted();
    }

    private void Counted()
    {
        Notify(nameof(Count));
        Notify(nameof(InfoCount));
        Notify(nameof(WarningCount));
        Notify(nameof(ErrorCount));
    }

    private static int Slot(LogSeverity severity) => severity switch
    {
        LogSeverity.Warning => 1,
        LogSeverity.Error => 2,
        _ => 0,
    };
}
