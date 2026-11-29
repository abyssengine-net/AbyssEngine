namespace Abyss.Editor.App;

/// <summary>
/// A message held on screen long enough to read.
/// </summary>
/// <remarks>
/// The line along the bottom is rewritten several times a second with the world's readout (what is
/// drawn, how many entities and triangles), so "saved 582 entities" written into it would vanish
/// before anyone read it. A notice takes the line for a few seconds and then the readout returns;
/// both share the one line, since a second status line would be empty most of the time.
/// </remarks>
internal sealed class Notice
{
    /// <summary>How long something stays up. Long enough to read a sentence, twice.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(6);

    private readonly Func<DateTimeOffset> _clock;
    private string _text = string.Empty;
    private DateTimeOffset _until;

    /// <summary>A notice that reads the real clock.</summary>
    public Notice()
        : this(() => DateTimeOffset.UtcNow)
    {
    }

    /// <summary>A notice that reads whatever clock it is given, which is what a test wants.</summary>
    public Notice(Func<DateTimeOffset> clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
    }

    /// <summary>Whether something is being said right now.</summary>
    public bool Saying => _text.Length > 0 && _clock() < _until;

    /// <summary>Says something, replacing whatever was being said.</summary>
    /// <remarks>
    /// Replacing rather than queueing: the thing somebody has just done is the thing they want to
    /// read about, and a queue would show them the answer to the question before last.
    /// </remarks>
    public void Say(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        _text = text;
        _until = _clock() + Patience;
    }

    /// <summary>Stops saying anything, so the readout comes back at once.</summary>
    public void Clear()
    {
        _text = string.Empty;
        _until = default;
    }

    /// <summary>What the status line should read: the notice, or the readout behind it.</summary>
    public string Over(string readout)
    {
        ArgumentNullException.ThrowIfNull(readout);
        return Saying ? _text : readout;
    }
}
