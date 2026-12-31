using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What the Style Sheets panel asks of the engine, from the editor's world: what a rule can set and sets, and an edit done to a sheet's text.</summary>
/// <param name="world">The world, whose interface knows bevy_flair's properties.</param>
public sealed class WorldStyleSheets(World world)
{
    private IReadOnlyList<StyleProperty>? _properties;

    /// <summary>Every property a rule can set; see <see cref="World.StyleProperties"/>.</summary>
    public IReadOnlyList<StyleProperty> Properties() => _properties ??= world.StyleProperties();

    /// <summary>What a rule of a sheet sets; see <see cref="World.StyleRuleValues"/>.</summary>
    public IReadOnlyList<StyleValue> Values(string text, int rule) => world.StyleRuleValues(text, rule);

    /// <summary>A sheet's text with an edit done to it, or why it cannot be; see <see cref="World.EditStyleSheet"/>.</summary>
    public (string Text, bool Done) Edit(string text, string edit) => world.EditStyleSheet(text, edit);

    /// <summary>Why a value is no value of a property, or null; see <see cref="World.StyleValueProblem"/>.</summary>
    public string? ValueProblem(string css, string value) => world.StyleValueProblem(css, value);
}

/// <summary>
/// The Style Sheets panel: the sheets in reach and their rules, added, renamed, duplicated, moved and
/// deleted there, and the selected rule, whose properties the Inspector edits.
/// </summary>
/// <remarks>
/// The editor says what is in reach (<see cref="InReach"/>): with a UI document opened on its own, the
/// sheets it names and the project's theme; otherwise a stylesheet selected in the Project panel. Each
/// is read from its file, and reread when the file changes, whatever changed it. Each change is
/// written at once with the smallest text change (<c>abyss_core::ui::sheet</c>) and is one Ctrl+Z
/// step (<see cref="Edited"/>), the sheet's text before and after. The engine rereads the sheet when
/// its file changes, so the canvas and a running game show it.
/// </remarks>
public sealed class StyleSheetsViewModel
{
    private readonly List<StyleSheetViewModel> _sheets = [];
    private StyleRuleViewModel? _picked;
    private IReadOnlyList<UiMatch>? _matches;

    /// <summary>What answers for the engine; null until the editor gives it its world.</summary>
    public WorldStyleSheets? Engine { get; set; }

    /// <summary>The sheets in reach, by their paths under the asset root.</summary>
    public Func<IReadOnlyList<string>> InReach { get; set; } = () => [];

    /// <summary>The asset root's folder on disk, which a sheet's path is under, as it is now.</summary>
    public Func<string> AssetRoot { get; set; } = () => string.Empty;

    /// <summary>The project's sound files, by their paths under the asset root: what a sound property can play.</summary>
    public Func<IReadOnlyList<string>> SoundFiles { get; set; } = () => [];

    /// <summary>The sheets in reach, each with its rules.</summary>
    public IReadOnlyList<StyleSheetViewModel> Sheets => _sheets;

    /// <summary>The rule picked, which the Inspector shows; null for none.</summary>
    public StyleRuleViewModel? Picked
    {
        get => _picked;
        private set
        {
            if (Assignment.Changed(ref _picked, value))
            {
                PickedChanged?.Invoke(value);
            }
        }
    }

    /// <summary>Raised as a rule is picked, or none is, with it.</summary>
    public event Action<StyleRuleViewModel?>? PickedChanged;

    /// <summary>Raised as a sheet is written: its text before and after, one step of Ctrl+Z.</summary>
    public event Action<FilesChange>? Edited;

    /// <summary>Raised to open a sheet in the code editor at a line: its file, and the line from one.</summary>
    public event Action<string, int>? OpenRequested;

    /// <summary>
    /// Brings the sheets up to what is in reach, and each up to its file: what the panel does each
    /// frame it is drawn.
    /// </summary>
    public void Refresh()
    {
        IReadOnlyList<string> paths = InReach();
        if (!paths.SequenceEqual(_sheets.Select(sheet => sheet.Path), StringComparer.OrdinalIgnoreCase))
        {
            var kept = _sheets.ToDictionary(sheet => sheet.Path, StringComparer.OrdinalIgnoreCase);
            _sheets.Clear();
            foreach (string path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                _sheets.Add(kept.TryGetValue(path, out StyleSheetViewModel? sheet) ? sheet : new StyleSheetViewModel(this, path));
            }

            if (_picked is { } picked && !_sheets.Contains(picked.Sheet))
            {
                Picked = null;
            }
        }

        foreach (StyleSheetViewModel sheet in _sheets)
        {
            if (sheet.Reread() && _picked?.Sheet == sheet)
            {
                Reshow();
            }
        }
    }

    /// <summary>Reads every sheet again from its file, as an undo has written it.</summary>
    public void Reread()
    {
        foreach (StyleSheetViewModel sheet in _sheets)
        {
            sheet.Reread(always: true);
        }

        Reshow();
    }

    /// <summary>
    /// The rule picked shown as its sheet is now: followed where it moved - a move undone, a rule
    /// put back before it - by its selector, to the one of that selector nearest where it was; let
    /// go of where its sheet has no rule there now.
    /// </summary>
    private void Reshow()
    {
        if (_picked is not { } picked)
        {
            return;
        }

        IReadOnlyList<SheetRule> rules = picked.Sheet.Rules;
        if (picked.Rule >= rules.Count || rules[picked.Rule].Selector != picked.PickedAs)
        {
            int? moved = Enumerable.Range(0, rules.Count)
                .Where(at => rules[at].Selector == picked.PickedAs)
                .Select(at => (int?)at)
                .MinBy(at => Math.Abs(at!.Value - picked.Rule));
            if (moved is { } found)
            {
                Picked = new StyleRuleViewModel(this, picked.Sheet, found);
                return;
            }

            if (picked.Rule >= rules.Count)
            {
                Picked = null;
                return;
            }
        }

        picked.Refresh();
    }

    /// <summary>Picks the rule at <paramref name="rule"/> of <paramref name="sheet"/>, or none.</summary>
    public void Pick(StyleSheetViewModel? sheet, int rule)
    {
        if (sheet is null || rule < 0 || rule >= sheet.Rules.Count)
        {
            Picked = null;
            return;
        }

        // Picked again: shown again, where something else was picked meanwhile.
        if (_picked is { } picked && picked.Sheet == sheet && picked.Rule == rule)
        {
            PickedChanged?.Invoke(picked);
            return;
        }

        Picked = new StyleRuleViewModel(this, sheet, rule);
    }

    /// <summary>Opens <paramref name="sheet"/> in the code editor at <paramref name="line"/>.</summary>
    public void Open(StyleSheetViewModel sheet, int line) => OpenRequested?.Invoke(sheet.FullPath, Math.Max(1, line));

    /// <summary>Opens the sheet at <paramref name="sheet"/>, by its path under the asset root, in the code editor at <paramref name="line"/>.</summary>
    public void OpenAt(string sheet, int line) => OpenRequested?.Invoke(FullPathOf(sheet), Math.Max(1, line));

    /// <summary>
    /// Picks the rule of the sheet at <paramref name="sheet"/>, by its path under the asset root,
    /// that begins on <paramref name="line"/>, as a field's violet mark asks; whether there is one.
    /// </summary>
    public bool PickAt(string sheet, int line)
    {
        Refresh();
        StyleSheetViewModel? found = _sheets.FirstOrDefault(each => string.Equals(each.Path, sheet, StringComparison.OrdinalIgnoreCase));
        int at = found is null ? -1 : Enumerable.Range(0, found.Rules.Count)
            .FirstOrDefault(each => found.Rules[each].Line == line && found.Rules[each].Kind == SheetRuleKind.Rule, -1);
        if (found is null || at < 0)
        {
            return false;
        }

        Pick(found, at);
        return true;
    }

    /// <summary>
    /// The rules applying to elements on the canvas now, with the elements each applies to, as they
    /// were last taken; null while no canvas is drawn.
    /// </summary>
    public IReadOnlyList<UiMatch>? Matches => _matches;

    /// <summary>Takes what applies on the canvas now; null while no canvas is drawn.</summary>
    public void TakeMatches(IReadOnlyList<UiMatch>? matches)
    {
        _matches = matches;
    }

    /// <summary>
    /// How many elements on the canvas the rule at <paramref name="rule"/> of <paramref name="sheet"/>
    /// applies to now; null while no canvas is drawn, and for a group or an import.
    /// </summary>
    public int? MatchCount(StyleSheetViewModel sheet, int rule) =>
        _matches is null || rule < 0 || rule >= sheet.Rules.Count || sheet.Rules[rule].Kind != SheetRuleKind.Rule
            ? null
            : MatchOf(sheet.Path, sheet.Rules[rule].Line)?.Elements.Count ?? 0;

    /// <summary>The elements on the canvas the rule picked applies to now, which the canvas outlines.</summary>
    public IReadOnlyList<ulong> PickedMatches =>
        _picked is { } picked && picked.Rule < picked.Sheet.Rules.Count
            ? MatchOf(picked.Sheet.Path, picked.Line)?.Elements ?? []
            : [];

    /// <summary>
    /// <paramref name="value"/> read as a color, as bevy_flair reads one, in sRGB; null for what is no
    /// color, or holds a variable. Asked of the engine once for each value.
    /// </summary>
    internal System.Numerics.Vector4? ColorOf(string value)
    {
        string trimmed = value.Trim();
        if (Engine is not { } engine || trimmed.Length == 0 || trimmed.IndexOfAny([';', '{', '}']) >= 0 || trimmed.Contains("var(", StringComparison.Ordinal))
        {
            return null;
        }

        if (!_colors.TryGetValue(trimmed, out Abyss.Core.Color? color))
        {
            color = engine.Values($".color {{ color: {trimmed}; }}", 0).FirstOrDefault(each => each.Css == "color")?.Color;
            _colors[trimmed] = color;
        }

        return color is { } found ? new System.Numerics.Vector4(found.R, found.G, found.B, found.A) : null;
    }

    private readonly Dictionary<string, Abyss.Core.Color?> _colors = new(StringComparer.Ordinal);

    /// <summary>
    /// The variables the sheets in reach say, each once by its name: of <paramref name="own"/> rule
    /// first, then of a <c>:root</c> rule, then of any other, each in the order it is written.
    /// </summary>
    internal IReadOnlyList<StyleVariable> VariablesInReach(StyleSheetViewModel sheet, int own)
    {
        IEnumerable<StyleVariable> Said(StyleSheetViewModel each, int rule) =>
            rule < each.Rules.Count
                ? each.Rules[rule].Declarations
                    .Where(declared => declared.Name.StartsWith("--", StringComparison.Ordinal))
                    .Select(declared => new StyleVariable(declared.Name, declared.Value, each, rule))
                : [];

        IEnumerable<StyleVariable> roots = _sheets.SelectMany(each => Enumerable.Range(0, each.Rules.Count)
            .Where(rule => each.Rules[rule].Selector == ":root" && !(each == sheet && rule == own))
            .SelectMany(rule => Said(each, rule)));
        IEnumerable<StyleVariable> others = _sheets.SelectMany(each => Enumerable.Range(0, each.Rules.Count)
            .Where(rule => each.Rules[rule].Selector != ":root" && !(each == sheet && rule == own))
            .SelectMany(rule => Said(each, rule)));
        return [.. Said(sheet, own).Concat(roots).Concat(others).DistinctBy(each => each.Name, StringComparer.Ordinal)];
    }

    /// <summary>
    /// The sounds the sheets in reach give names by their <c>@sound</c> rules, and the sheets they
    /// import, each once: what a rule's sound property can name, as a document styled by them plays.
    /// </summary>
    internal IReadOnlyList<string> SoundsInReach()
    {
        var names = new List<string>();
        var read = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void From(string path, string css, int depth)
        {
            // Bounded, so sheets that import each other stop.
            if (depth > 16 || !read.Add(path))
            {
                return;
            }

            foreach (string imported in SceneReferences.Imported(css).Select(written => StyleSheetFiles.Resolved(path, written)))
            {
                string file = FullPathOf(imported);
                if (!imported.Contains("://", StringComparison.Ordinal) && File.Exists(file))
                {
                    From(imported, File.ReadAllText(file), depth + 1);
                }
            }

            names.AddRange(StyleSheetFiles.SoundNamesIn(css));
        }

        foreach (StyleSheetViewModel sheet in _sheets)
        {
            From(sheet.Path, sheet.Text, 0);
        }

        return [.. names.Distinct(StringComparer.Ordinal)];
    }

    private UiMatch? MatchOf(string sheet, int line) =>
        _matches?.FirstOrDefault(each => each.Line == line && string.Equals(each.Sheet, sheet, StringComparison.OrdinalIgnoreCase));

    internal string FullPathOf(string path) =>
        System.IO.Path.Combine(AssetRoot(), path.Replace('/', System.IO.Path.DirectorySeparatorChar));

    /// <summary>
    /// Does <paramref name="edit"/> to <paramref name="sheet"/>: written to its file and told as one
    /// step of Ctrl+Z named <paramref name="name"/>; or, refused, why said on the sheet.
    /// </summary>
    internal bool Apply(StyleSheetViewModel sheet, string edit, string name)
    {
        if (Engine is not { } engine)
        {
            return false;
        }

        string before = sheet.Text;
        (string after, bool done) = engine.Edit(before, edit);
        if (!done)
        {
            sheet.Problem = after;
            return false;
        }

        sheet.Problem = null;
        if (after == before)
        {
            return true;
        }

        File.WriteAllText(sheet.FullPath, after);
        sheet.Took(after);
        Edited?.Invoke(new FilesChange([new FileText(sheet.FullPath, before, after)], name));
        return true;
    }

    /// <summary>The rule picked, at <paramref name="rule"/> of <paramref name="sheet"/> now, or none, after an edit moved it.</summary>
    internal void Repick(StyleSheetViewModel sheet, int? rule)
    {
        if (_picked?.Sheet != sheet)
        {
            return;
        }

        Picked = null;
        if (rule is { } at)
        {
            Pick(sheet, at);
        }
    }
}

/// <summary>A stylesheet in the Style Sheets panel: its rules, and what is done to them.</summary>
public sealed class StyleSheetViewModel
{
    private readonly StyleSheetsViewModel _panel;
    private DateTime _written;
    private string _adding = string.Empty;
    private string? _problem;

    internal StyleSheetViewModel(StyleSheetsViewModel panel, string path)
    {
        _panel = panel;
        Path = path;
        Reread(always: true);
    }

    /// <summary>Its path under the asset root.</summary>
    public string Path { get; }

    /// <summary>Its file on disk.</summary>
    public string FullPath => _panel.FullPathOf(Path);

    /// <summary>Its file's name.</summary>
    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>Its text, as its file has it.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>Its rules, in the order they are written.</summary>
    public IReadOnlyList<SheetRule> Rules { get; private set; } = [];

    /// <summary>
    /// The selectors the Add box offers for an element named by <paramref name="named"/> and called
    /// <paramref name="label"/>: each of its classes, its name and its kind, then each class with a
    /// state after it; those that begin with what is typed, that bevy_flair reads, and that the sheet
    /// has no rule of. None for no element.
    /// </summary>
    public IReadOnlyList<SelectorSuggestion> Suggestions(UiNamed? named, string label)
    {
        if (named is null)
        {
            return [];
        }

        List<SelectorSuggestion> offered = [.. named.Classes.Select(each => new SelectorSuggestion($".{Ident(each)}", $"a class of {label}"))];
        if (named.Name is { Length: > 0 } name)
        {
            offered.Add(new SelectorSuggestion($"#{Ident(name)}", "its name"));
        }

        if (named.Kind is { Length: > 0 } kind)
        {
            offered.Add(new SelectorSuggestion(kind, "its kind"));
        }

        offered.AddRange(named.Classes.SelectMany(each => SelectorSuggestion.States.Select(state => new SelectorSuggestion($".{Ident(each)}{state}", "with a state"))));
        string typed = _adding.Trim();
        var taken = Rules.Select(rule => rule.Selector).ToHashSet(StringComparer.Ordinal);
        return [.. offered
            .Where(each => each.Selector.StartsWith(typed, StringComparison.OrdinalIgnoreCase) && !taken.Contains(each.Selector))
            .Where(each => StyleSheetText.SelectorProblem(each.Selector) is null)
            .DistinctBy(each => each.Selector)];
    }

    /// <summary>
    /// A name as a selector writes it: each character but a letter, a digit, a hyphen, an underscore
    /// or one past ASCII escaped by a backslash, so <c>Main Menu</c> is one name and not two.
    /// </summary>
    private static string Ident(string name) =>
        string.Concat(name.Select(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '_' || letter > (char)127 ? letter.ToString() : "\\" + letter));

    /// <summary>Adds an empty rule of <paramref name="selector"/>, offered by the Add box, at the sheet's end, and picks it.</summary>
    public bool AddSuggested(string selector)
    {
        Adding = selector;
        return Add();
    }

    /// <summary>Whether its file could be read.</summary>
    public bool Found { get; private set; }

    /// <summary>What is typed into its Add New Selector box.</summary>
    public string Adding
    {
        get => _adding;
        set
        {
            if (Assignment.Changed(ref _adding, value ?? string.Empty))
            {
                AddProblem = _adding.Trim().Length == 0 ? null : StyleSheetText.SelectorProblem(_adding);
            }
        }
    }

    /// <summary>Why what is typed into the box is no selector bevy_flair reads; null where it is one, or nothing is typed.</summary>
    public string? AddProblem { get; private set; }

    /// <summary>Why the last edit could not be done; null where it was.</summary>
    public string? Problem
    {
        get => _problem;
        internal set => _problem = value;
    }

    /// <summary>Adds an empty rule of what is typed into the box at the sheet's end, and picks it.</summary>
    public bool Add()
    {
        string selector = _adding.Trim();
        if (selector.Length == 0 || AddProblem is not null
            || !_panel.Apply(this, StyleSheetText.Add(selector), $"Add {selector} to {Name}"))
        {
            return false;
        }

        Adding = string.Empty;
        _panel.Pick(this, Rules.Count - 1);
        return true;
    }

    /// <summary>Writes the rule at <paramref name="rule"/>'s selector as <paramref name="selector"/>.</summary>
    public bool Rename(int rule, string selector)
    {
        string named = selector.Trim();
        if (rule < 0 || rule >= Rules.Count || named == Rules[rule].Selector)
        {
            return false;
        }

        bool done = _panel.Apply(this, StyleSheetText.Rename(rule, named), $"Rename {Rules[rule].Selector} to {named}");
        if (done)
        {
            _panel.Repick(this, rule);
        }

        return done;
    }

    /// <summary>Copies the rule at <paramref name="rule"/>, its comment with it, right after it, and picks the copy.</summary>
    public bool Duplicate(int rule)
    {
        if (rule < 0 || rule >= Rules.Count)
        {
            return false;
        }

        int copy = rule + Span(rule);
        bool done = _panel.Apply(this, StyleSheetText.Duplicate(rule), $"Duplicate {Rules[rule].Selector}");
        if (done)
        {
            _panel.Pick(this, copy);
        }

        return done;
    }

    /// <summary>Takes the rule at <paramref name="rule"/>, its comment and what is in it with it, out.</summary>
    public bool Delete(int rule)
    {
        if (rule < 0 || rule >= Rules.Count)
        {
            return false;
        }

        bool done = _panel.Apply(this, StyleSheetText.Delete(rule), $"Delete {Rules[rule].Selector}");
        if (done)
        {
            _panel.Repick(this, null);
        }

        return done;
    }

    /// <summary>
    /// Moves the rule at <paramref name="rule"/>, with what is in it, before the rule at
    /// <paramref name="before"/> beside it, or to the end with null; and keeps it picked.
    /// </summary>
    public bool Move(int rule, int? before)
    {
        if (rule < 0 || rule >= Rules.Count || before == rule)
        {
            return false;
        }

        int span = Span(rule);
        int landed = before switch
        {
            null => Rules.Count - span,
            { } at when at > rule => at - span,
            { } at => at,
        };
        bool done = _panel.Apply(this, StyleSheetText.Move(rule, before), $"Move {Rules[rule].Selector}");
        if (done)
        {
            _panel.Repick(this, landed);
        }

        return done;
    }

    /// <summary>The rule the rule at <paramref name="rule"/> is in - a group, or a rule it is nested in - or null for one at the top.</summary>
    public int? Parent(int rule)
    {
        int depth = Rules[rule].Depth;
        for (int at = rule - 1; at >= 0; at--)
        {
            if (Rules[at].Depth < depth)
            {
                return at;
            }
        }

        return null;
    }

    /// <summary>How many rules the rule at <paramref name="rule"/> is, itself and those in it.</summary>
    public int Span(int rule)
    {
        int depth = Rules[rule].Depth;
        int end = rule + 1;
        while (end < Rules.Count && Rules[end].Depth > depth)
        {
            end++;
        }

        return end - rule;
    }

    /// <summary>Reads its file again where it changed since it was read, or <paramref name="always"/>; whether it did.</summary>
    internal bool Reread(bool always = false)
    {
        DateTime written = File.Exists(FullPath) ? File.GetLastWriteTimeUtc(FullPath) : DateTime.MinValue;
        if (!always && written == _written)
        {
            return false;
        }

        _written = written;
        Found = written != DateTime.MinValue;
        Took(Found ? File.ReadAllText(FullPath) : string.Empty, read: written);
        return true;
    }

    /// <summary>Its text now <paramref name="text"/>, as it was just written.</summary>
    internal void Took(string text, DateTime? read = null)
    {
        Text = text;
        Rules = StyleSheetText.Outline(text);
        _written = read ?? (File.Exists(FullPath) ? File.GetLastWriteTimeUtc(FullPath) : _written);
    }
}

/// <summary>A selector the Add box offers for the element picked, and why it does: <c>a class of Resume</c>.</summary>
/// <param name="Selector">The selector, as it is written.</param>
/// <param name="Why">What of the element it names.</param>
public sealed record SelectorSuggestion(string Selector, string Why)
{
    /// <summary>The states a class is offered with, as bevy_flair reads them.</summary>
    public static readonly string[] States = [":hover", ":active", ":focus", ":checked", ":disabled"];
}

/// <summary>
/// A rule of a stylesheet, picked in the Style Sheets panel, as the Inspector shows it: every property
/// a rule can set, in groups, what it sets marked; each changed written into the sheet.
/// </summary>
public sealed class StyleRuleViewModel : InspectedFileViewModel
{
    private readonly StyleSheetsViewModel _panel;
    private readonly Dictionary<string, string> _problems = new(StringComparer.Ordinal);
    private IReadOnlyList<StyleValue> _values = [];

    internal StyleRuleViewModel(StyleSheetsViewModel panel, StyleSheetViewModel sheet, int rule)
    {
        _panel = panel;
        Sheet = sheet;
        Rule = rule;
        PickedAs = Selector;
        Refresh();
    }

    /// <summary>Its selector as it was picked, which it is followed by where its sheet changes under it.</summary>
    internal string PickedAs { get; }

    /// <summary>The sheet it is in.</summary>
    public StyleSheetViewModel Sheet { get; }

    /// <summary>Its place among its sheet's rules.</summary>
    public int Rule { get; }

    /// <inheritdoc/>
    public override string Path => Sheet.Path;

    /// <inheritdoc/>
    public override string Kind => "Style Rule";

    /// <summary>Its selector as written.</summary>
    public string Selector => Rule < Sheet.Rules.Count ? Sheet.Rules[Rule].Selector : string.Empty;

    /// <summary>The line its selector is on, from one.</summary>
    public int Line => Rule < Sheet.Rules.Count ? Sheet.Rules[Rule].Line : 1;

    /// <summary>Whether it is a rule with properties to edit: not a group, nor an import.</summary>
    public bool Editable => Rule < Sheet.Rules.Count && Sheet.Rules[Rule].Kind == SheetRuleKind.Rule;

    /// <summary>Every property a rule can set, in its group, in the order they are shown.</summary>
    public IReadOnlyList<StyleGroup> Groups { get; private set; } = [];

    /// <summary>Why the value last given a property was refused, by its name.</summary>
    public IReadOnlyDictionary<string, string> Problems => _problems;

    /// <summary>What the rule sets, as the engine reads it.</summary>
    public IReadOnlyList<StyleValue> Values => _values;

    /// <summary>Sets <paramref name="css"/> to <paramref name="value"/>; refused, why kept under its name.</summary>
    public bool Set(string css, string value)
    {
        ArgumentNullException.ThrowIfNull(css);
        ArgumentNullException.ThrowIfNull(value);
        if (_panel.Engine is not { } engine)
        {
            return false;
        }

        if (engine.ValueProblem(css, value) is { } problem)
        {
            _problems[css] = problem;
            return false;
        }

        _problems.Remove(css);
        bool done = _panel.Apply(Sheet, StyleSheetText.Set(Rule, css, value.Trim()), $"Set {css} in {Selector}");
        Refresh();
        return done;
    }

    /// <summary>Makes the rule set <paramref name="css"/> no more.</summary>
    public bool Unset(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        _problems.Remove(css);
        bool done = _panel.Apply(Sheet, StyleSheetText.Unset(Rule, css), $"Unset {css} in {Selector}");
        Refresh();
        return done;
    }

    /// <summary>Opens its sheet in the code editor at its line.</summary>
    public void Open() => _panel.Open(Sheet, Line);

    /// <summary>The sounds the sheets in reach name, which its sound properties can play: see <see cref="StyleSheetsViewModel.SoundsInReach"/>.</summary>
    public IReadOnlyList<string> Sounds { get; private set; } = [];

    /// <summary>The project's sound files, which its sound properties can play.</summary>
    public IReadOnlyList<string> SoundFiles() => _panel.SoundFiles();

    /// <summary>Sets the sound property <paramref name="css"/> to play <paramref name="path"/>, a sound file under the asset root, named from its sheet's folder.</summary>
    public bool SetSoundFile(string css, string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Set(css, $"url(\"{StyleSheetFiles.FromSheet(Sheet.Path, path)}\")");
    }

    /// <summary>
    /// Why <paramref name="row"/>, a sound property, plays nothing: it names a sound no sheet in reach
    /// gives that name. Null for any other row, and for none, a file or a variable.
    /// </summary>
    public string? SoundProblem(StyleRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        string named = row.Value?.Text.Trim() ?? string.Empty;
        bool isName = named.Length > 0 && named.All(letter => char.IsLetterOrDigit(letter) || letter is '-' or '_');
        return StyleGroup.Of(row.Property.Css) == StyleGroup.Sound && isName && named != "none" && !Sounds.Contains(named, StringComparer.Ordinal)
            ? $"No sheet in reach has an @sound called {named}, so it plays nothing"
            : null;
    }

    /// <summary>
    /// The variables its Inspector lists: its own, then those of the <c>:root</c> rules of the sheets
    /// in reach, which every element of a document can use; each with a color to pick where it is one.
    /// </summary>
    public IReadOnlyList<StyleVariable> Variables { get; private set; } = [];

    /// <summary>Every variable the sheets in reach say, by its name, for a value to use.</summary>
    public IReadOnlyList<StyleVariable> Available { get; private set; } = [];

    /// <summary>The variables <paramref name="css"/> can be set to: those whose value bevy_flair reads for it.</summary>
    public IReadOnlyList<StyleVariable> UsableFor(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        return _panel.Engine is not { } engine
            ? []
            : [.. Available.Where(each => engine.ValueProblem(css, each.Value) is null)];
    }

    /// <summary>Sets <paramref name="css"/> to the variable <paramref name="name"/>: <c>var(--accent)</c>.</summary>
    public bool UseVariable(string css, string name) => Set(css, $"var({name})");

    /// <summary>
    /// Sets <paramref name="css"/>, set to a variable, to the variable's value in its place, so it
    /// looks as it did; unset where the variable is said nowhere in reach.
    /// </summary>
    public bool RemoveVariableFrom(string css)
    {
        string? used = _values.FirstOrDefault(each => each.Css == css) is { } value ? VariableIn(value.Text) : null;
        if (used is null)
        {
            return false;
        }

        return Available.FirstOrDefault(each => each.Name == used) is { } said ? Set(css, said.Value) : Unset(css);
    }

    /// <summary>Writes <paramref name="variable"/>'s value as <paramref name="value"/>, in the rule that says it; refused, why kept under its name.</summary>
    public bool SetVariable(StyleVariable variable, string value)
    {
        ArgumentNullException.ThrowIfNull(variable);
        ArgumentNullException.ThrowIfNull(value);
        if (_panel.Engine is not { } engine)
        {
            return false;
        }

        string? problem = value.Trim().Length == 0 ? $"{variable.Name} is given nothing" : engine.ValueProblem(variable.Name, value);
        if (problem is not null)
        {
            _problems[variable.Name] = problem;
            return false;
        }

        _problems.Remove(variable.Name);
        bool done = _panel.Apply(variable.Sheet, StyleSheetText.Set(variable.Rule, variable.Name, value.Trim()), $"Set {variable.Name} in {variable.Selector}");
        Refresh();
        return done;
    }

    /// <summary>Takes <paramref name="variable"/> out of the rule that says it.</summary>
    public bool RemoveVariable(StyleVariable variable)
    {
        ArgumentNullException.ThrowIfNull(variable);
        _problems.Remove(variable.Name);
        bool done = _panel.Apply(variable.Sheet, StyleSheetText.Unset(variable.Rule, variable.Name), $"Remove {variable.Name} from {variable.Selector}");
        Refresh();
        return done;
    }

    /// <summary>
    /// Adds a variable to this rule: <paramref name="name"/>, its two hyphens put before it where they
    /// are not, given <paramref name="value"/>. Why it cannot be, or null where it is added.
    /// </summary>
    public string? AddVariable(string name, string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        string named = name.Trim();
        named = named.StartsWith("--", StringComparison.Ordinal) ? named : $"--{named}";
        if (named.Length <= 2 || !named[2..].All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '_' || letter > (char)127))
        {
            return $"\"{name.Trim()}\" is no variable's name: letters, digits, - and _ after its --";
        }

        if (Variables.Any(each => each.Name == named && each.Sheet == Sheet && each.Rule == Rule))
        {
            return $"{Selector} says {named} already";
        }

        var made = new StyleVariable(named, value, Sheet, Rule);
        return SetVariable(made, value) ? null : _problems.GetValueOrDefault(named) ?? $"{named} could not be added";
    }

    /// <summary>The variable a value is, <c>--accent</c> of <c>var(--accent)</c>; null for a value that is not one alone.</summary>
    internal static string? VariableIn(string value)
    {
        string trimmed = value.Trim();
        if (!trimmed.StartsWith("var(", StringComparison.Ordinal) || !trimmed.EndsWith(')'))
        {
            return null;
        }

        string inside = trimmed[4..^1].Trim();
        return inside.StartsWith("--", StringComparison.Ordinal) && inside.Length > 2
            && inside.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '_' || letter > (char)127)
            ? inside
            : null;
    }

    /// <summary>A variable's row: a color's with a color to pick, written into the rule that says it as the picker closes.</summary>
    private StyleVariable VariableRow(StyleVariable variable)
    {
        if (_panel.ColorOf(variable.Value) is not { } color)
        {
            return variable;
        }

        LinearColor shown = CssColor.Linear(color.X, color.Y, color.Z, color.W);
        LinearColor? picked = null;
        ColorViewModel? picker = null;
        picker = new ColorViewModel(
            variable.Name,
            shown,
            set: color =>
            {
                if (picker is { Editing: true })
                {
                    picked = color;
                }
                else
                {
                    SetVariable(variable, CssColor.Of(color));
                }
            },
            held: open =>
            {
                if (!open && picked is { } chosen)
                {
                    picked = null;
                    if (chosen != shown)
                    {
                        SetVariable(variable, CssColor.Of(chosen));
                    }
                }
            });
        return variable with { Color = picker };
    }

    /// <summary>
    /// A property's row: a color's with a color to pick, held while it is picked and written into
    /// the sheet once as the picker closes, not at every step.
    /// </summary>
    private StyleRow Row(StyleProperty property, StyleValue? value)
    {
        if (value is not null && VariableIn(value.Text) is { } used)
        {
            string? said = Available.FirstOrDefault(each => each.Name == used)?.Value;
            return new StyleRow(property, value)
            {
                Variable = used,
                VariableValue = said,
                VariableColor = said is null ? null : _panel.ColorOf(said),
            };
        }

        if (property.Kind != StylePropertyKind.Color)
        {
            return new StyleRow(property, value);
        }

        LinearColor shown = value?.Color is { } color
            ? CssColor.Linear(color.R, color.G, color.B, color.A)
            : ColorSpace.TryHex(property.Initial, out (double R, double G, double B, double? A) initial)
                ? CssColor.Linear(initial.R, initial.G, initial.B, initial.A ?? 1)
                : new LinearColor(0, 0, 0, 0);
        LinearColor? picked = null;
        string css = property.Css;
        ColorViewModel? picker = null;
        picker = new ColorViewModel(
            StyleRow.Words(css),
            shown,
            set: color =>
            {
                // Picked in the picker: held until it closes. Pasted: written now.
                if (picker is { Editing: true })
                {
                    picked = color;
                }
                else
                {
                    Set(css, CssColor.Of(color));
                }
            },
            held: open =>
            {
                // Put back as it was, as Escape does: nothing written.
                if (!open && picked is { } chosen)
                {
                    picked = null;
                    if (chosen != shown)
                    {
                        Set(css, CssColor.Of(chosen));
                    }
                }
            });
        return new StyleRow(property, value) { Color = picker };
    }

    /// <summary>Reads what it sets again, from its sheet as it is now.</summary>
    internal void Refresh()
    {
        if (_panel.Engine is not { } engine)
        {
            return;
        }

        _values = Editable ? engine.Values(Sheet.Text, Rule) : [];
        Available = Editable ? _panel.VariablesInReach(Sheet, Rule) : [];
        Sounds = Editable ? _panel.SoundsInReach() : [];
        Variables = [.. Available
            .Where(each => (each.Sheet == Sheet && each.Rule == Rule) || each.Selector == ":root")
            .Select(VariableRow)];
        var set = _values.ToDictionary(value => value.Css, StringComparer.Ordinal);
        Groups = [.. engine.Properties()
            .Select(property => Row(property, set.GetValueOrDefault(property.Css)))
            .GroupBy(row => StyleGroup.Of(row.Property.Css))
            .OrderBy(group => Array.IndexOf(StyleGroup.Order, group.Key))
            .Select(group => new StyleGroup(group.Key, [.. group]))];
    }
}

/// <summary>A variable a stylesheet says: its name, its value, and the rule saying it.</summary>
/// <param name="Name">Its name, with its two hyphens: <c>--accent</c>.</param>
/// <param name="Value">Its value, as written.</param>
/// <param name="Sheet">The sheet saying it.</param>
/// <param name="Rule">The rule saying it, by its place among the sheet's rules.</param>
public sealed record StyleVariable(string Name, string Value, StyleSheetViewModel Sheet, int Rule)
{
    /// <summary>For a color, what picks it; null for anything else.</summary>
    public ColorViewModel? Color { get; init; }

    /// <summary>The selector of the rule saying it.</summary>
    public string Selector => Rule < Sheet.Rules.Count ? Sheet.Rules[Rule].Selector : string.Empty;
}

/// <summary>A color as CSS writes it: <c>#rrggbb</c>, and its alpha after where it is not whole.</summary>
internal static class CssColor
{
    /// <summary><paramref name="color"/>, as light adds up, as CSS writes it in sRGB.</summary>
    public static string Of(LinearColor color)
    {
        string rgb = ColorSpace.Hex(ColorSpace.ToSrgb(color.R), ColorSpace.ToSrgb(color.G), ColorSpace.ToSrgb(color.B));
        int alpha = (int)Math.Round(Math.Clamp(color.A, 0, 1) * 255);
        return alpha >= 255
            ? $"#{rgb.ToLowerInvariant()}"
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"#{rgb.ToLowerInvariant()}{alpha:x2}");
    }

    /// <summary>A color in sRGB, zero to one, as light adds up.</summary>
    public static LinearColor Linear(double r, double g, double b, double a) =>
        new(ColorSpace.ToLinear(r), ColorSpace.ToLinear(g), ColorSpace.ToLinear(b), a);
}

/// <summary>A group of properties as the Inspector shows a rule's: Layout, Size, Spacing, Text.</summary>
/// <param name="Name">What it is headed.</param>
/// <param name="Rows">Its properties, in the order bevy_flair has them.</param>
public sealed record StyleGroup(string Name, IReadOnlyList<StyleRow> Rows)
{
    /// <summary>The group of the sounds a rule gives an element: <c>sound-enter</c> and the others.</summary>
    public const string Sound = "Sound";

    /// <summary>The groups, in the order the Inspector shows them, as an element's sections go.</summary>
    public static readonly string[] Order =
        ["Layout", "Size", "Position", "Flex", "Grid", "Spacing", "Border", "Background", "Image", "Text", "Transform", Sound, "Other"];

    /// <summary>The group a property is shown in.</summary>
    public static string Of(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        return css switch
        {
            "visibility" or "display" or "box-sizing" or "position" or "overflow-x" or "overflow-y"
                or "-bevy-scrollbar-width" or "overflow-clip-margin" or "direction" or "z-index" => "Layout",
            "width" or "height" or "min-width" or "min-height" or "max-width" or "max-height" or "aspect-ratio" => "Size",
            "left" or "right" or "top" or "bottom" => "Position",
            _ when css.StartsWith("flex", StringComparison.Ordinal) || css.StartsWith("align-", StringComparison.Ordinal)
                || css.StartsWith("justify-", StringComparison.Ordinal) || css is "row-gap" or "column-gap" => "Flex",
            _ when css.StartsWith("grid", StringComparison.Ordinal) => "Grid",
            _ when css.StartsWith("margin", StringComparison.Ordinal) || css.StartsWith("padding", StringComparison.Ordinal) => "Spacing",
            _ when css.StartsWith("border", StringComparison.Ordinal) || css.StartsWith("outline", StringComparison.Ordinal) => "Border",
            "background-color" or "-bevy-background-gradient" or "box-shadow" => "Background",
            _ when css.StartsWith("-bevy-image", StringComparison.Ordinal) => "Image",
            "color" or "line-height" or "letter-spacing" or "text-align" or "content" or "text-shadow" or "-bevy-font-smooth" or "-bevy-line-break" => "Text",
            _ when css.StartsWith("font", StringComparison.Ordinal) || css.StartsWith("text-", StringComparison.Ordinal) => "Text",
            "translate" or "scale" or "rotate" => "Transform",
            _ when css.StartsWith("sound-", StringComparison.Ordinal) => Sound,
            _ => "Other",
        };
    }
}

/// <summary>A property in a rule's Inspector: what it is, and what the rule sets it to, where it does.</summary>
/// <param name="Property">The property.</param>
/// <param name="Value">What the rule sets it to; null where it sets it not.</param>
public sealed record StyleRow(StyleProperty Property, StyleValue? Value)
{
    /// <summary>For a color, what picks it; null for anything else, and for one set to a variable.</summary>
    public ColorViewModel? Color { get; init; }

    /// <summary>The variable it is set to, <c>--accent</c>; null where it is set to no variable alone.</summary>
    public string? Variable { get; init; }

    /// <summary>The value of the variable it is set to, as the sheets in reach say it; null where none says it.</summary>
    public string? VariableValue { get; init; }

    /// <summary>The color of the variable it is set to, in sRGB, where that is a color.</summary>
    public System.Numerics.Vector4? VariableColor { get; init; }

    /// <summary>Whether the rule sets it.</summary>
    public bool IsSet => Value is not null;

    /// <summary>What it is shown as: what the rule sets it to, or what it starts as.</summary>
    public string Shown => Value?.Text ?? Property.Initial;

    /// <summary>Whether a shorthand sets it, not its own declaration.</summary>
    public bool FromShorthand => Value is { } value && value.From != Property.Css;

    /// <summary>Its name as words: <c>padding-left</c> as Padding Left; <c>-bevy-image-mode</c> as Image Mode.</summary>
    public string Label => Words(Property.Css);

    /// <summary>A property's name as words.</summary>
    public static string Words(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        string plain = css.StartsWith("-bevy-", StringComparison.Ordinal) ? css["-bevy-".Length..] : css;
        return string.Join(' ', plain.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
    }
}
