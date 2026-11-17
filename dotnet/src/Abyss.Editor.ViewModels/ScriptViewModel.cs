using System.Text;

namespace Abyss.Editor.ViewModels;

/// <summary>A component a script declares: its struct, and what a scene calls it.</summary>
/// <param name="Type">The struct's name.</param>
/// <param name="Name">What a scene calls it, which is the struct's name unless its attribute gives another.</param>
public sealed record ScriptComponent(string Type, string Name);

/// <summary>
/// What the editor knows of a game's scripts that a file's text alone does not say: which assembly
/// they are built into, which components a text declares, and whether the build it has loaded has
/// one.
/// </summary>
/// <remarks>
/// Given to the Project panel by the editor, which has the game's build and the C# compiler's
/// parser; these view models have neither, and are tested without them.
/// </remarks>
/// <param name="assembly">The file the game's last build made, by its name alone, or null when it has not built.</param>
/// <param name="declared">The components a C# text declares, in the order it declares them.</param>
/// <param name="built">Whether the build the editor has loaded has a component called this.</param>
public sealed class ScriptReading(
    Func<string?> assembly,
    Func<string, IReadOnlyList<ScriptComponent>> declared,
    Func<string, bool> built)
{
    /// <summary>The file the game's last build made, or null when it has not built.</summary>
    public string? Assembly => assembly();

    /// <summary>The components <paramref name="text"/> declares.</summary>
    public IReadOnlyList<ScriptComponent> Declared(string text) => declared(text);

    /// <summary>Whether the build the editor has loaded has a component called <paramref name="name"/>.</summary>
    public bool Built(string name) => built(name);
}

/// <summary>One component a script declares, as the inspector lists it.</summary>
public sealed class ScriptComponentViewModel
{
    private readonly ScriptReading _reading;

    internal ScriptComponentViewModel(ScriptComponent declared, ScriptReading reading)
    {
        Type = declared.Type;
        Name = declared.Name;
        _reading = reading;
    }

    /// <summary>The struct's name.</summary>
    public string Type { get; }

    /// <summary>What a scene calls it, and what it is added by.</summary>
    public string Name { get; }

    /// <summary>
    /// Whether the build the editor has loaded has it, asked each time: a script made, or changed,
    /// is declared as soon as it is written and there to add once its build has loaded.
    /// </summary>
    public bool Built => _reading.Built(Name);

    /// <summary>What to say under it when it is not there yet.</summary>
    public string NotBuilt => $"{Name} is not in the build the editor has loaded yet";
}

/// <summary>
/// A script, as the inspector shows one picked in the Project panel: the assembly it is built
/// into, the components it declares, and its text, which is not edited here.
/// </summary>
/// <remarks>
/// <para>
/// <b>The assembly and the text.</b> The inspector names the assembly the script belongs to and
/// shows a preview of what it says, which cannot be edited there; <b>Open</b> does what a double
/// click on the script in the Project panel does. A game's scripts are built into the game's assembly,
/// and a package's into its package's, so that is the one named.
/// </para>
/// <para>
/// <b>The components it declares</b>, because here a script is a file of components rather than
/// one: each struct marked <c>[AbyssComponent]</c>, by what a scene calls it, read from the text as
/// it is on disk, and marked when the build the editor has loaded does not have it yet.
/// </para>
/// <para>
/// <b>Read again when the file changes</b> (<see cref="Refresh"/>): a script is edited in another
/// program, or rewritten by a rename of its component, and a preview of what it said when it was
/// picked would be a preview of nothing.
/// </para>
/// </remarks>
public sealed class ScriptViewModel : InspectedFileViewModel
{
    /// <summary>How many lines are shown at most; a file longer than that says how many more it has.</summary>
    public const int MostLines = 10_000;

    /// <summary>How many columns a tab moves on to the next multiple of, as a code editor's does by default.</summary>
    public const int TabWidth = 4;

    private readonly ScriptReading? _reading;
    private readonly Action<string> _open;
    private string? _text;
    private (DateTime Written, long Length) _stamp;
    private IReadOnlyList<string> _lines = [];
    private int _more;
    private IReadOnlyList<ScriptComponentViewModel> _components = [];
    private string _note = string.Empty;
    private readonly string _kind;
    private readonly string? _package;

    /// <summary>Reads a script.</summary>
    /// <param name="path">The file, as the Project panel names it: from the game's folder.</param>
    /// <param name="onDisk">The whole path to the file.</param>
    /// <param name="reading">What the editor knows of the game's scripts, or null with no game.</param>
    /// <param name="open">Opens the file, given its whole path, as a double-click on its row does.</param>
    /// <param name="kind">What the file is called in the header: a script, or a shader, which is text the same way.</param>
    /// <param name="package">
    /// The assembly a package's script is built into, its package's, <c>Acme.Demo.dll</c>; null for
    /// the game's own, which the game's build names.
    /// </param>
    public ScriptViewModel(string path, string onDisk, ScriptReading? reading, Action<string> open, string kind = "script", string? package = null)
    {
        _kind = kind;
        _package = package;
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(onDisk);
        ArgumentNullException.ThrowIfNull(open);

        Path = path;
        OnDisk = onDisk;
        _reading = reading;
        _open = open;
        Open = new RelayCommand(() => _open(OnDisk));
        Reread();
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <summary>The whole path to the file.</summary>
    public string OnDisk { get; }

    /// <inheritdoc/>
    public override string Kind => _kind;

    /// <summary>
    /// The assembly the script is built into: the file the game's last build made, or its package's,
    /// built with the game; a note when the game has not built, or empty with no game.
    /// </summary>
    public string Assembly => _reading switch
    {
        null => string.Empty,
        { Assembly: { Length: > 0 } built } => _package ?? built,
        _ => "none yet: the game has not built",
    };

    /// <summary>The components it declares, in the order it declares them.</summary>
    public IReadOnlyList<ScriptComponentViewModel> Components => _components;

    /// <summary>What to say when it declares none, or empty when it declares some or nothing reads it.</summary>
    public string NoComponents => _components.Count == 0 && _reading is not null && _text is not null
        ? "declares no component"
        : string.Empty;

    /// <summary>Its lines, a tab as spaces to the next of every <see cref="TabWidth"/> columns; at most <see cref="MostLines"/>.</summary>
    public IReadOnlyList<string> Lines => _lines;

    /// <summary>How many lines past <see cref="MostLines"/> are not shown.</summary>
    public int More => _more;

    /// <summary>Why the text is not shown, or empty.</summary>
    public string Note
    {
        get => _note;
        private set => Set(ref _note, value);
    }

    /// <summary>Opens the script, as a double-click on its row does.</summary>
    public RelayCommand Open { get; }

    /// <summary>
    /// Reads the file again if its time or its length on the disk is not what it was when it was
    /// last read: what the inspector asks a few times a second while it shows the script.
    /// </summary>
    /// <returns>Whether it says something else now.</returns>
    /// <remarks>
    /// Asked of the file itself, because nothing else hears of an edit: the project's watch is for
    /// files coming and going, not for what is in them (<see cref="ProjectWatcher"/>), and a script
    /// is written by a code editor, or by a rename of its component, as it stays where it is.
    /// </remarks>
    public bool Refresh() => Stamp() != _stamp && Reread();

    /// <summary>Reads the file again, and what it declares with it.</summary>
    /// <returns>Whether it says something else now.</returns>
    public bool Reread()
    {
        // Before the text, so a write while it is read is read the next time.
        _stamp = Stamp();

        string? text;
        try
        {
            text = File.ReadAllText(OnDisk);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            text = null;
            Note = $"could not be read: {error.Message}";
        }

        if (text is not null)
        {
            Note = string.Empty;
        }

        if (text == _text)
        {
            return false;
        }

        _text = text;
        (_lines, _more) = text is null ? ([], 0) : Split(text);
        _components = text is null || _reading is null
            ? []
            : [.. _reading.Declared(text).Select(declared => new ScriptComponentViewModel(declared, _reading))];

        Notify(nameof(Lines));
        Notify(nameof(More));
        Notify(nameof(Components));
        Notify(nameof(NoComponents));
        return true;
    }

    /// <summary>When the file was last written and how long it is, or nothing for a file that is not there.</summary>
    private (DateTime Written, long Length) Stamp()
    {
        var file = new FileInfo(OnDisk);
        return file.Exists ? (file.LastWriteTimeUtc, file.Length) : default;
    }

    /// <summary>A text's lines, its tabs as spaces, without the empty one after a last line break.</summary>
    private static (IReadOnlyList<string> Lines, int More) Split(string text)
    {
        string[] all = text.Split('\n');
        int count = all.Length > 0 && all[^1].Length == 0 ? all.Length - 1 : all.Length;
        int shown = Math.Min(count, MostLines);

        var lines = new string[shown];
        for (int at = 0; at < shown; at++)
        {
            lines[at] = Expanded(all[at].TrimEnd('\r'));
        }

        return (lines, count - shown);
    }

    /// <summary>A line with each tab made the spaces to the next tab stop.</summary>
    private static string Expanded(string line)
    {
        if (!line.Contains('\t', StringComparison.Ordinal))
        {
            return line;
        }

        var spaced = new StringBuilder(line.Length + TabWidth);
        foreach (char c in line)
        {
            if (c == '\t')
            {
                spaced.Append(' ', TabWidth - (spaced.Length % TabWidth));
            }
            else
            {
                spaced.Append(c);
            }
        }

        return spaced.ToString();
    }
}
