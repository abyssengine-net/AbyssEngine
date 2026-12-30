using System.Text.RegularExpressions;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A UI document selected in the Project panel, as the Inspector shows it: the class the build makes
/// of it, with its elements by name and the handlers the game's half can implement, and the script
/// for that half, opened or made from here; its stylesheets and each element's classes; and its
/// focus navigation (the element focused first, and where each direction goes from each element).
/// </summary>
/// <remarks>
/// <para>
/// The class is the link: a document keeps its class's name, the build writes one half of the class
/// from it, the game's script declares the other, and C# joins them by name, so the file names are
/// free. Renaming it here renames the document's class and the one its script declares, so the
/// halves still meet; other references are the game's to change, and the build says where.
/// </para>
/// <para>
/// Stylesheets, element classes and navigation are written to the document as each changes (a sheet
/// added, removed or moved, a class box released, the first element ticked, a direction chosen). A
/// later sheet's rule beats an earlier one of equal specificity, and all of them beat the project's
/// theme.
/// </para>
/// </remarks>
public sealed class UiDocumentFileViewModel : InspectedFileViewModel
{
    private readonly string _file;
    private readonly string _home;
    private readonly ScriptTemplate? _scripts;
    private readonly string? _scriptsFolder;
    private readonly string? _space;
    private readonly Action<string> _open;
    private readonly Action<string> _made;
    private UiDocumentCode _code = new(string.Empty, [], []);
    private IReadOnlyList<UiSheetReference> _sheets = [];
    private IReadOnlyList<UiElementClasses> _elements = [];
    private IReadOnlyList<UiElementNavigation> _navigation = [];

    /// <summary>The document at <paramref name="path"/> under the asset folder, read from <paramref name="file"/>.</summary>
    /// <param name="path">The document, as the Project panel names it.</param>
    /// <param name="assetPath">The document, under the asset folder.</param>
    /// <param name="file">The document on the disk.</param>
    /// <param name="home">The game's folder, which its scripts folder is in.</param>
    /// <param name="scripts">What a script is made from, and where; null with no game open.</param>
    /// <param name="open">Opens a file on the disk in the code editor.</param>
    /// <param name="made">Told a script made, by its path under the game's folder.</param>
    /// <param name="scriptsFolder">
    /// The scripts folder its class's script is in, from the game's folder: the game's, or a
    /// package's for a package's document, <c>packages/acme.demo/scripts</c>; the game's where null.
    /// </param>
    /// <param name="space">The namespace that script is written in: the package's for a package's document; the game's where null.</param>
    public UiDocumentFileViewModel(string path, string assetPath, string file, string home, ScriptTemplate? scripts, Action<string> open, Action<string> made, string? scriptsFolder = null, string? space = null)
    {
        Path = path;
        AssetPath = assetPath;
        _file = file;
        _home = home;
        _scripts = scripts;
        _scriptsFolder = scriptsFolder ?? scripts?.Folder;
        _space = space;
        _open = open;
        _made = made;
        Read();
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <inheritdoc/>
    public override string Kind => "UI Document";

    /// <summary>The document, under the asset folder.</summary>
    public string AssetPath { get; }

    /// <summary>Why the document cannot be read, or null where it can.</summary>
    public string? Problem { get; private set; }

    /// <summary>The class the build makes of the document.</summary>
    public string Class => _code.Class;

    /// <summary>Each named element's member, as the class has it: <c>Title</c>, <c>Play</c>.</summary>
    public IReadOnlyList<string> Members => _code.Members;

    /// <summary>The handlers the game's half can implement, each a <c>partial void</c> as it is declared: <c>OnPlayClicked()</c>, <c>OnMusicToggled(bool on)</c>, <c>OnShown()</c>.</summary>
    public IReadOnlyList<string> Handlers => _code.Handlers;

    /// <summary>The stylesheets offered to add: every one under the assets, by its path there.</summary>
    public Func<IReadOnlyList<string>> SheetChoices { get; init; } = () => [];

    /// <summary>The identity a file under the assets is known by, by its path there: what a sheet is named by beside its path.</summary>
    public Func<string, AssetGuid> IdOf { get; init; } = _ => AssetGuid.None;

    /// <summary>The stylesheets it is styled by, in order, each by its path under the assets.</summary>
    public IReadOnlyList<string> Sheets => [.. _sheets.Select(sheet => sheet.Path)];

    /// <summary>Its elements in its order, each with its name, how deep it is and its classes.</summary>
    public IReadOnlyList<UiElementClasses> Elements => _elements;

    /// <summary>Has it styled by the sheet at <paramref name="path"/> under the assets as well, after the others; one it is styled by already stays where it is.</summary>
    /// <returns>Why it was not, or null where it was, or was already.</returns>
    public string? AddSheet(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return _sheets.Any(sheet => sheet.Path == path)
            ? null
            : WriteSheets([.. _sheets, new UiSheetReference(path, IdOf(path))], $"{path} added to the style sheets");
    }

    /// <summary>Has it styled by its sheet at <paramref name="index"/> no more.</summary>
    /// <returns>Why it was not, or null where it was.</returns>
    public string? RemoveSheet(int index)
    {
        if (index < 0 || index >= _sheets.Count)
        {
            return null;
        }

        List<UiSheetReference> kept = [.. _sheets];
        string gone = kept[index].Path;
        kept.RemoveAt(index);
        return WriteSheets(kept, $"{gone} taken from the style sheets");
    }

    /// <summary>Moves its sheet at <paramref name="from"/> to <paramref name="to"/>, above those before it there.</summary>
    /// <returns>Why it was not, or null where it was, or stayed.</returns>
    public string? MoveSheet(int from, int to)
    {
        if (from < 0 || from >= _sheets.Count || to < 0 || to >= _sheets.Count || from == to)
        {
            return null;
        }

        List<UiSheetReference> moved = [.. _sheets];
        UiSheetReference sheet = moved[from];
        moved.RemoveAt(from);
        moved.Insert(to, sheet);
        return WriteSheets(moved, $"{sheet.Path} moved in the style sheets");
    }

    /// <summary>Its elements that can have focus, in its order, and how focus comes to each and goes from it.</summary>
    public IReadOnlyList<UiElementNavigation> Navigation => _navigation;

    /// <summary>Ticks its element at <paramref name="index"/> to have focus first, every other let go of; or not, where <paramref name="first"/> is false.</summary>
    /// <returns>Why it was not, or null where it was, or was so already.</returns>
    public string? SetFocusFirst(int index, bool first) =>
        Write(text => UiDocumentFiles.WithFocusFirst(text, index, first), first ? "focus first" : "focus first taken away");

    /// <summary>Has <paramref name="direction"/> from its element at <paramref name="index"/> go to the element of id <paramref name="to"/>; 0, to where the guess takes it.</summary>
    /// <returns>Why it was not, or null where it was, or went there already.</returns>
    public string? SetDirection(int index, UiDirection direction, ulong to) =>
        Write(text => UiDocumentFiles.WithDirection(text, index, direction, to), $"{direction} to {(to == 0 ? "Automatic" : LabelOf(to))}");

    /// <summary>
    /// What a direction to the element of id <paramref name="id"/> is shown as: its name, followed by how
    /// many of that name there are up to it where an earlier one has it too (<c>Play 2</c>), as two elements
    /// of one name are two; <c>(no name)</c> for one with none, and <c>Missing</c> for an id no element
    /// that can have focus has, such as one deleted.
    /// </summary>
    public string LabelOf(ulong id)
    {
        int at = -1;
        for (int each = 0; each < _navigation.Count; each++)
        {
            if (_navigation[each].Id == id)
            {
                at = each;
                break;
            }
        }

        if (at < 0)
        {
            return "Missing";
        }

        string name = _navigation[at].Name;
        if (name.Length == 0)
        {
            return "(no name)";
        }

        int before = 0;
        for (int each = 0; each < at; each++)
        {
            before += _navigation[each].Name == name ? 1 : 0;
        }

        return before == 0 ? name : $"{name} {before + 1}";
    }

    /// <summary>Gives its element at <paramref name="index"/> the classes <paramref name="classes"/>, apart by spaces.</summary>
    /// <returns>Why it was not, or null where it was, or had them already.</returns>
    public string? SetClasses(int index, string classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        return Write(text => UiDocumentFiles.WithClasses(text, index, classes), $"classes \"{classes}\"");
    }

    private string? WriteSheets(IReadOnlyList<UiSheetReference> sheets, string what) => Write(text => UiDocumentFiles.WithSheets(text, sheets), what);

    /// <summary>
    /// Says that an edit made here wrote the files it lists, for the editor to keep, to take back and
    /// to do again; none where nothing keeps them.
    /// </summary>
    public Action<FilesChange>? Edited { get; init; }

    /// <summary>
    /// Whether the document is open on its own, its elements a draft the hierarchy edits, which its
    /// saving writes over the file: nothing here is changed meanwhile.
    /// </summary>
    public Func<bool> IsOpen { get; init; } = () => false;

    /// <summary>Why nothing here can be changed now, or null where it can.</summary>
    public string? WhyNotChanged => Problem is not null ? "The document cannot be read"
        : IsOpen() ? $"{System.IO.Path.GetFileName(AssetPath)} is open on its own: its elements are edited in the Hierarchy and the Inspector, and this once it is closed"
        : null;

    /// <summary>Reads the document again, as its file is written by an undo or a redo.</summary>
    public void Reread()
    {
        Read();
    }

    /// <summary>
    /// Writes what <paramref name="change"/> makes of the document's text, says it as
    /// <paramref name="what"/> for the editor to keep, and reads it again.
    /// </summary>
    private string? Write(Func<string, string?> change, string what)
    {
        if (WhyNotChanged is { } why)
        {
            return why;
        }

        try
        {
            string before = File.ReadAllText(_file);
            if (change(before) is { } changed && changed != before)
            {
                File.WriteAllText(_file, changed);
                Edited?.Invoke(new FilesChange([new FileText(_file, before, changed)], $"{what} in {System.IO.Path.GetFileName(AssetPath)}"));
            }
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return refused.Message;
        }

        Read();
        return null;
    }

    /// <summary>The script declaring the class's other half, by its path under the game's folder; null where none does.</summary>
    public string? Script { get; private set; }

    /// <summary>Why no script can be made or opened here, or null where one can.</summary>
    public string? WhyNoScript => _scripts is not { Document: not null } ? "No game is open, and a script is made in its scripts folder"
        : Problem is not null ? "The document cannot be read"
        : null;

    /// <summary>
    /// Names the document's class <paramref name="name"/>, with View after it where it does not end
    /// in View, as every document's class does; and the class its script declares with it.
    /// </summary>
    /// <returns>Why it was not, or null where it was, or was named so already.</returns>
    public string? Rename(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        name = name.Trim();
        if (name.Length > 0)
        {
            name = UiDocumentFiles.Viewed(name);
        }

        if (name == Class)
        {
            return null;
        }

        if (WhyNotChanged is { } why)
        {
            return why;
        }

        if (!UiDocumentFiles.IsClassName(name))
        {
            return $"'{name}' cannot name a class: a C# identifier, letters, digits and underscores, starting with no digit, and no keyword";
        }

        try
        {
            string text = File.ReadAllText(_file);
            if (UiDocumentFiles.WithClass(text, name) is not { } named)
            {
                return "The document cannot be read";
            }

            string was = Class;
            List<FileText> written = [new FileText(_file, text, named)];
            File.WriteAllText(_file, named);
            if (Script is { } script && Declares(was).Match(File.ReadAllText(OnDisk(script))) is { Success: true })
            {
                string declared = File.ReadAllText(OnDisk(script));
                string renamed = Declares(was).Replace(declared, match => match.Value[..^was.Length] + name, 1);
                File.WriteAllText(OnDisk(script), renamed);
                written.Add(new FileText(OnDisk(script), declared, renamed));
            }

            Edited?.Invoke(new FilesChange(written, $"{System.IO.Path.GetFileName(AssetPath)}'s class to {name}"));
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return refused.Message;
        }

        Read();
        return null;
    }

    /// <summary>Opens the class's script in the code editor, making it first where there is none.</summary>
    /// <returns>Why it was not, or null where it was.</returns>
    public string? OpenScript()
    {
        if (WhyNoScript is { } why)
        {
            return why;
        }

        if (Script is null)
        {
            string text = _scripts!.Document!(_space ?? _scripts.Namespace(), Class, AssetPath, Handlers);
            if (AssetFiles.MakeFile(_home, _scriptsFolder!, Class, ".cs", text, out string made) is { } refused)
            {
                return refused;
            }

            Script = made;
            _made(made);
        }

        _open(OnDisk(Script));
        return null;
    }

    /// <summary>Reads the document again: its class, what the class has, and the script declaring it.</summary>
    private void Read()
    {
        try
        {
            string text = File.ReadAllText(_file);
            _code = UiDocumentFiles.CodeOf(SceneJson.Parse(text), AssetPath);
            _sheets = UiDocumentFiles.SheetsIn(text);
            _elements = UiDocumentFiles.ElementsIn(text);
            _navigation = UiDocumentFiles.NavigationIn(text);
            Problem = null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or SceneFormatException)
        {
            Problem = unread.Message;
            _code = new UiDocumentCode(UiDocumentFiles.ClassFor(AssetPath), [], []);
            _sheets = [];
            _elements = [];
            _navigation = [];
        }

        Script = Find(Class);
    }

    /// <summary>The script under the scripts folder declaring a class called <paramref name="name"/>, partial; null where none does.</summary>
    private string? Find(string name)
    {
        if (_scripts is null || _scriptsFolder is null || _home.Length == 0)
        {
            return null;
        }

        string folder = System.IO.Path.Combine(_home, _scriptsFolder);
        try
        {
            if (!Directory.Exists(folder))
            {
                return null;
            }

            Regex declares = Declares(name);
            foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                if (declares.IsMatch(File.ReadAllText(file)))
                {
                    return System.IO.Path.GetRelativePath(_home, file).Replace('\\', '/');
                }
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            // A script that cannot be read declares nothing that can be found.
        }

        return null;
    }

    private string OnDisk(string path) => System.IO.Path.Combine(_home, path.Replace('/', System.IO.Path.DirectorySeparatorChar));

    /// <summary>A partial class of the name declared: <c>partial class MainMenu</c>.</summary>
    private static Regex Declares(string name) => new($@"\bpartial\s+class\s+{Regex.Escape(name)}\b", RegexOptions.CultureInvariant);
}
