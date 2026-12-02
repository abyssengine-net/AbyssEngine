using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Style Sheets panel: the sheets in reach read into their rules and read again as their files
/// change; selectors added where bevy_flair reads them, renamed, duplicated, moved and deleted; a
/// rule's properties shown as the engine reads them, set and unset in place; a color written once as
/// its picker closes; and each edit written at once, one step of Ctrl+Z.
/// </summary>
public sealed class StyleSheetsTests : IDisposable
{
    /// <summary>A sheet much as a person writes one: an import, comments, a shorthand, a nested rule and a group.</summary>
    private static readonly string Sheet = """
        @import "theme.css";

        /* The look of the menu. */

        .panel {
            padding: 24px;
            background-color: #10131bcc;
        }

        /* Lifts a little under the pointer. */
        .button:hover {
            background-color: #ffd56e;
            margin: 4px 8px;
            border: 3px solid #f3efe6 !important;

            & .label {
                color: #1b1f2b;
            }
        }

        @media (max-width: 800px) {
            .panel {
                padding: 12px;
            }
        }

        """.ReplaceLineEndings("\n");

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-style-sheets-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];
    private readonly List<FilesChange> _told = [];
    private IReadOnlyList<string> _reach = ["ui/menu.css"];

    public StyleSheetsTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "ui"));
        File.WriteAllText(MenuFile, Sheet);
    }

    private string Assets => Path.Combine(_game, "assets");

    private string MenuFile => Path.Combine(Assets, "ui", "menu.css");

    private string Menu => File.ReadAllText(MenuFile);

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A world with bevy_flair's properties registered, as they are once its first frame has run.</summary>
    private World Flaired()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        world.RunBevyFrame();
        return world;
    }

    private StyleSheetsViewModel Panel()
    {
        var panel = new StyleSheetsViewModel
        {
            Engine = new WorldStyleSheets(Flaired()),
            InReach = () => _reach,
            AssetRoot = () => Assets,
        };
        panel.Edited += _told.Add;
        panel.Refresh();
        return panel;
    }

    /// <summary>The menu's file written as <paramref name="text"/> by somebody else, its write time moved on.</summary>
    private void Rewrite(string text)
    {
        DateTime before = File.GetLastWriteTimeUtc(MenuFile);
        File.WriteAllText(MenuFile, text);
        File.SetLastWriteTimeUtc(MenuFile, before.AddSeconds(2));
    }

    private static StyleRow Row(StyleRuleViewModel rule, string css) =>
        rule.Groups.SelectMany(group => group.Rows).Single(row => row.Property.Css == css);

    private static string[] Selectors(StyleSheetViewModel sheet) => [.. sheet.Rules.Select(rule => rule.Selector)];

    /// <summary>
    /// The sheets in reach are read into their rules in the order they are written, each with its
    /// kind, its depth, its line and its declarations; one not found is listed and said to be. A sheet
    /// written meanwhile is read again, the same sheet, the rule picked followed by its selector; and
    /// let go of as its sheet goes out of reach, or no longer has it.
    /// </summary>
    [Fact]
    public void TheSheetsInReachAreReadIntoTheirRulesAndReadAgainAsTheyChange()
    {
        _reach = ["ui/menu.css", "ui/gone.css"];
        StyleSheetsViewModel panel = Panel();
        Assert.Equal(["ui/menu.css", "ui/gone.css"], panel.Sheets.Select(sheet => sheet.Path));
        StyleSheetViewModel menu = panel.Sheets[0];
        Assert.Equal(("menu.css", true, MenuFile), (menu.Name, menu.Found, menu.FullPath));
        Assert.False(panel.Sheets[1].Found);
        Assert.Empty(panel.Sheets[1].Rules);

        Assert.Equal(["@import \"theme.css\"", ".panel", ".button:hover", "& .label", "@media (max-width: 800px)", ".panel"], Selectors(menu));
        Assert.Equal(
            [SheetRuleKind.Other, SheetRuleKind.Rule, SheetRuleKind.Rule, SheetRuleKind.Rule, SheetRuleKind.Group, SheetRuleKind.Rule],
            menu.Rules.Select(rule => rule.Kind));
        Assert.Equal([0, 0, 0, 1, 0, 1], menu.Rules.Select(rule => rule.Depth));
        Assert.Equal([1, 5, 11, 16, 21, 22], menu.Rules.Select(rule => rule.Line));
        Assert.All(menu.Rules, rule => Assert.True(rule.Valid));
        Assert.Equal(
            [new SheetDeclaration("background-color", "#ffd56e", false), new SheetDeclaration("margin", "4px 8px", false), new SheetDeclaration("border", "3px solid #f3efe6", true)],
            menu.Rules[2].Declarations);
        Assert.Equal(((int?)2, (int?)null, (int?)4), (menu.Parent(3), menu.Parent(4), menu.Parent(5)));
        Assert.Equal((1, 2, 2), (menu.Span(1), menu.Span(2), menu.Span(4)));

        panel.Pick(menu, 2);
        Assert.Equal(".button:hover", panel.Picked!.Selector);
        Rewrite(".panel {\n}\n\n.button:hover {\n}\n\n.toggle {\n}\n");
        panel.Refresh();
        Assert.Same(menu, panel.Sheets[0]);
        Assert.Equal([".panel", ".button:hover", ".toggle"], Selectors(menu));
        Assert.Equal((1, ".button:hover"), (panel.Picked!.Rule, panel.Picked.Selector));

        Rewrite(".panel {\n}\n");
        panel.Refresh();
        Assert.Null(panel.Picked);

        panel.Pick(menu, 0);
        _reach = ["ui/gone.css"];
        panel.Refresh();
        Assert.Equal(["ui/gone.css"], panel.Sheets.Select(sheet => sheet.Path));
        Assert.Null(panel.Picked);
        panel.Pick(menu, 9);
        Assert.Null(panel.Picked);
        Assert.Empty(_told);
    }

    /// <summary>
    /// A selector typed is said not to be one where bevy_flair reads none, and is not added; one it
    /// reads is added at the sheet's end, written at once and told as one step, the box emptied and
    /// the new rule picked.
    /// </summary>
    [Fact]
    public void ASelectorIsAddedWhereFlairReadsItAndPicked()
    {
        StyleSheetsViewModel panel = Panel();
        StyleSheetViewModel menu = panel.Sheets[0];
        var picks = new List<StyleRuleViewModel?>();
        panel.PickedChanged += picks.Add;

        menu.Adding = ".a??";
        Assert.Contains("not a selector", menu.AddProblem, StringComparison.Ordinal);
        Assert.False(menu.Add());
        Assert.Equal(Sheet, Menu);
        menu.Adding = "   ";
        Assert.Null(menu.AddProblem);
        Assert.False(menu.Add());

        menu.Adding = ".toggle:checked > .box";
        Assert.Null(menu.AddProblem);
        Assert.True(menu.Add());
        Assert.EndsWith("    }\n}\n\n.toggle:checked > .box {\n}\n", Menu, StringComparison.Ordinal);
        Assert.Equal(string.Empty, menu.Adding);
        Assert.Equal(".toggle:checked > .box", menu.Rules[^1].Selector);

        FilesChange added = Assert.Single(_told);
        Assert.Equal("Add .toggle:checked > .box to menu.css", added.Name);
        FileText written = Assert.Single(added.Files);
        Assert.Equal((MenuFile, Sheet, Menu), (written.File, written.Before, written.After));
        StyleRuleViewModel picked = Assert.IsType<StyleRuleViewModel>(Assert.Single(picks));
        Assert.Same(panel.Picked, picked);
        Assert.Equal((6, ".toggle:checked > .box", 27), (picked.Rule, picked.Selector, picked.Line));
    }

    /// <summary>
    /// A rule is renamed in place, kept picked; duplicated right after itself and what is in it, the
    /// copy picked; moved before another beside it or to the end, kept picked where it lands; and
    /// deleted, picked no more. A move out of its group, or a name flair does not read, is refused and
    /// why said, nothing written; each edit done is one step.
    /// </summary>
    [Fact]
    public void RulesAreRenamedDuplicatedMovedAndDeletedThePickKept()
    {
        StyleSheetsViewModel panel = Panel();
        StyleSheetViewModel menu = panel.Sheets[0];
        panel.Pick(menu, 2);

        Assert.True(menu.Rename(2, " .button:active "));
        Assert.Contains("*/\n.button:active {\n", Menu, StringComparison.Ordinal);
        Assert.Equal((2, ".button:active"), (panel.Picked!.Rule, panel.Picked.Selector));
        Assert.False(menu.Rename(2, ".button:active"), "named so already");
        string named = Menu;
        Assert.False(menu.Rename(2, ".a??"));
        Assert.Contains("not a selector", menu.Problem, StringComparison.Ordinal);
        Assert.Equal(named, Menu);

        Assert.True(menu.Duplicate(2));
        Assert.Null(menu.Problem);
        Assert.Equal(["@import \"theme.css\"", ".panel", ".button:active", "& .label", ".button:active", "& .label", "@media (max-width: 800px)", ".panel"], Selectors(menu));
        Assert.Equal(4, panel.Picked!.Rule);

        Assert.True(menu.Move(4, 1));
        Assert.Equal(["@import \"theme.css\"", ".button:active", "& .label", ".panel", ".button:active", "& .label", "@media (max-width: 800px)", ".panel"], Selectors(menu));
        Assert.Equal(1, panel.Picked!.Rule);
        Assert.True(menu.Move(1, null));
        Assert.Equal(["@import \"theme.css\"", ".panel", ".button:active", "& .label", "@media (max-width: 800px)", ".panel", ".button:active", "& .label"], Selectors(menu));
        Assert.Equal((6, ".button:active"), (panel.Picked!.Rule, panel.Picked.Selector));

        string moved = Menu;
        Assert.False(menu.Move(3, 1));
        Assert.Contains("beside", menu.Problem, StringComparison.Ordinal);
        Assert.Equal(moved, Menu);
        Assert.False(menu.Move(1, 1), "where it is");

        Assert.True(menu.Delete(6));
        Assert.Null(panel.Picked);
        Assert.Equal(["@import \"theme.css\"", ".panel", ".button:active", "& .label", "@media (max-width: 800px)", ".panel"], Selectors(menu));
        Assert.False(menu.Delete(9));

        panel.Pick(menu, 1);
        Assert.True(menu.Move(1, 4));
        Assert.Equal(["@import \"theme.css\"", ".button:active", "& .label", ".panel", "@media (max-width: 800px)", ".panel"], Selectors(menu));
        Assert.Equal((3, ".panel"), (panel.Picked!.Rule, panel.Picked.Selector));

        Assert.Equal(
            ["Rename .button:hover to .button:active", "Duplicate .button:active", "Move .button:active", "Move .button:active", "Delete .button:active", "Move .panel"],
            _told.Select(change => change.Name));
        Assert.All(_told.Zip(_told.Skip(1)), pair => Assert.Equal(pair.First.Files[0].After, pair.Second.Files[0].Before));
        Assert.Equal(Menu, _told[^1].Files[0].After);
    }

    /// <summary>
    /// A rule picked shows every property a rule can set, in groups, what it sets marked and read as
    /// flair reads it - a shorthand's sides from the shorthand - and the rest at what they are where
    /// nothing sets them. A value set is written where it stands, one flair does not read refused and
    /// why kept under its name; one unset is taken out, a part of a shorthand refused. A group or an
    /// import has nothing to set.
    /// </summary>
    [Fact]
    public void ARulesPropertiesAreShownSetAndUnset()
    {
        StyleSheetsViewModel panel = Panel();
        StyleSheetViewModel menu = panel.Sheets[0];
        panel.Pick(menu, 2);
        StyleRuleViewModel rule = panel.Picked!;
        Assert.Equal(("Style Rule", "ui/menu.css", 11, true), (rule.Kind, rule.Path, rule.Line, rule.Editable));

        string[] groups = [.. rule.Groups.Select(group => group.Name)];
        Assert.Equal(groups.OrderBy(name => Array.IndexOf(StyleGroup.Order, name)), groups);
        Assert.Contains(rule.Groups.Single(group => group.Name == "Spacing").Rows, row => row.Property.Css == "margin-left");
        Assert.True(rule.Groups.Sum(group => group.Rows.Count) >= 90);

        StyleRow left = Row(rule, "margin-left");
        Assert.Equal((true, true, "8px", "Margin Left"), (left.IsSet, left.FromShorthand, left.Shown, left.Label));
        StyleRow color = Row(rule, "background-color");
        Assert.Equal((true, false), (color.IsSet, color.FromShorthand));
        Assert.NotNull(color.Color);
        StyleRow width = Row(rule, "width");
        Assert.Equal((false, "auto"), (width.IsSet, width.Shown));
        Assert.Null(width.Color);

        Assert.True(rule.Set("margin-left", "12px"));
        Assert.Contains("    margin: 4px 8px 4px 12px;\n", Menu, StringComparison.Ordinal);
        Assert.Equal("12px", Row(rule, "margin-left").Shown);

        string before = Menu;
        Assert.False(rule.Set("padding-left", "red"));
        Assert.Contains("padding-left", rule.Problems["padding-left"], StringComparison.Ordinal);
        Assert.Equal(before, Menu);
        Assert.True(rule.Set("padding-left", " 6px "));
        Assert.False(rule.Problems.ContainsKey("padding-left"));
        Assert.Contains("    border: 3px solid #f3efe6 !important;\n    padding-left: 6px;\n", Menu, StringComparison.Ordinal);

        before = Menu;
        Assert.False(rule.Unset("border-top-width"));
        Assert.Contains("border", menu.Problem, StringComparison.Ordinal);
        Assert.Equal(before, Menu);
        Assert.True(rule.Unset("background-color"));
        Assert.Null(menu.Problem);
        Assert.False(Row(rule, "background-color").IsSet);
        Assert.Contains(".button:hover {\n    margin:", Menu, StringComparison.Ordinal);

        Assert.Equal(["Set margin-left in .button:hover", "Set padding-left in .button:hover", "Unset background-color in .button:hover"], _told.Select(change => change.Name));

        panel.Pick(menu, 4);
        Assert.False(panel.Picked!.Editable);
        Assert.Empty(panel.Picked.Values);
        panel.Pick(menu, 0);
        Assert.False(panel.Picked!.Editable);
        Assert.False(panel.Picked.Set("color", "red"));
        Assert.Equal(3, _told.Count);
    }

    /// <summary>
    /// A color picked is held while its picker is open and written once as it closes; put back as
    /// it was, nothing is written, a color written by its name keeping it. A color pasted, with no
    /// picker open, is written at once.
    /// </summary>
    [Fact]
    public void AColorIsWrittenOnceAsItsPickerCloses()
    {
        StyleSheetsViewModel panel = Panel();
        panel.Pick(panel.Sheets[0], 1);
        ColorViewModel color = Row(panel.Picked!, "background-color").Color!;

        color.Editing = true;
        color.Set(new LinearColor(1, 0, 0, 1));
        color.Set(new LinearColor(0, 0, 1, 1));
        Assert.Equal(Sheet, Menu);
        color.Editing = false;
        Assert.Contains(".panel {\n    padding: 24px;\n    background-color: #0000ff;\n}", Menu, StringComparison.Ordinal);
        Assert.Equal("Set background-color in .panel", Assert.Single(_told).Name);

        color = Row(panel.Picked!, "background-color").Color!;
        Assert.Equal(new LinearColor(0, 0, 1, 1), color.Value);
        color.Editing = true;
        color.Set(new LinearColor(1, 0, 0, 1));
        color.Set(new LinearColor(0, 0, 1, 1));
        color.Editing = false;
        color.Editing = true;
        color.Editing = false;
        Assert.Single(_told);

        Assert.True(color.Paste("#00FF0080"));
        Assert.Contains("    background-color: #00ff0080;\n", Menu, StringComparison.Ordinal);
        Assert.Equal(2, _told.Count);

        // A color written by its name, picked and put back, keeps its name.
        Rewrite(".a {\n    color: white;\n}\n");
        panel.Refresh();
        panel.Pick(panel.Sheets[0], 0);
        color = Row(panel.Picked!, "color").Color!;
        LinearColor white = color.Value;
        color.Editing = true;
        color.Set(new LinearColor(1, 0, 0, 1));
        color.Set(white);
        color.Editing = false;
        Assert.Equal(".a {\n    color: white;\n}\n", Menu);
        Assert.Equal(2, _told.Count);
    }

    /// <summary>
    /// In the editor, a stylesheet picked in the Project panel is in reach; its rule picked is what
    /// the Inspector shows, again where it is picked again, and let go of, shows nothing. An edit is a step of Ctrl+Z, undone and done
    /// again by writing the sheet, the rule read again each time.
    /// </summary>
    [Fact]
    public void InTheEditorAnEditIsUndoneAndTheRuleReadAgain()
    {
        World world = Flaired();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), []);
        editor.StyleSheets.Engine = new WorldStyleSheets(world);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/ui")!);
        editor.Project.Click(editor.Project.Contents.Single(item => item.Path == "assets/ui/menu.css"));
        editor.StyleSheets.Refresh();
        StyleSheetViewModel menu = Assert.Single(editor.StyleSheets.Sheets);
        Assert.Equal("ui/menu.css", menu.Path);

        editor.StyleSheets.Pick(menu, 1);
        StyleRuleViewModel rule = editor.StyleSheets.Picked!;
        Assert.Same(rule, editor.Inspector.File);
        editor.Inspector.Inspect((InspectedFileViewModel?)null);
        editor.StyleSheets.Pick(menu, 1);
        Assert.Same(rule, editor.Inspector.File);
        Assert.True(rule.Set("padding", "30px"));
        Assert.Equal("Undo Set padding in .panel", editor.History.UndoName);
        Assert.Equal("30px", Row(rule, "padding-top").Shown);

        editor.History.Undo.Execute();
        Assert.Equal(Sheet, Menu);
        Assert.Equal("24px", Row(rule, "padding-top").Shown);
        editor.History.Redo.Execute();
        Assert.Contains("    padding: 30px;\n", Menu, StringComparison.Ordinal);
        Assert.Equal("30px", Row(rule, "padding-top").Shown);

        editor.StyleSheets.Pick(null, 0);
        Assert.Null(editor.Inspector.File);
    }

    /// <summary>
    /// What applies on the canvas is counted for each rule - nothing said while no canvas is drawn,
    /// nor for a group or an import - and the rule picked has its elements; a rule is picked by its
    /// sheet and line, as a mark asks, and nothing is where there is none; a sheet is opened at a line.
    /// </summary>
    [Fact]
    public void WhatARuleAppliesToIsCountedAndARuleIsPickedByItsLine()
    {
        StyleSheetsViewModel panel = Panel();
        StyleSheetViewModel menu = panel.Sheets[0];
        Assert.Null(panel.MatchCount(menu, 1));
        Assert.Empty(panel.PickedMatches);

        panel.TakeMatches([new UiMatch("ui/menu.css", 11, [7, 9]), new UiMatch("UI/Menu.css", 5, [3]), new UiMatch("ui/other.css", 5, [4])]);
        Assert.Equal(((int?)1, (int?)2, (int?)0), (panel.MatchCount(menu, 1), panel.MatchCount(menu, 2), panel.MatchCount(menu, 3)));
        Assert.Null(panel.MatchCount(menu, 0));
        Assert.Null(panel.MatchCount(menu, 4));
        Assert.Null(panel.MatchCount(menu, 9));

        Assert.True(panel.PickAt("ui/menu.css", 11));
        Assert.Equal((2, ".button:hover"), (panel.Picked!.Rule, panel.Picked.Selector));
        Assert.Equal([7UL, 9UL], panel.PickedMatches);
        Assert.False(panel.PickAt("ui/menu.css", 21), "a group's line");
        Assert.False(panel.PickAt("ui/menu.css", 12));
        Assert.False(panel.PickAt("ui/gone.css", 11));
        Assert.Equal(2, panel.Picked!.Rule);
        panel.TakeMatches(null);
        Assert.Empty(panel.PickedMatches);

        (string File, int Line)? opened = null;
        panel.OpenRequested += (file, line) => opened = (file, line);
        panel.OpenAt("ui/menu.css", 0);
        Assert.Equal((MenuFile, 1), opened);
    }

    /// <summary>
    /// The Add box offers the element's classes, its name and its kind, then each class with a
    /// state: those that begin with what is typed, that the sheet has no rule of, and that flair reads;
    /// none for no element. One offered is added and picked.
    /// </summary>
    [Fact]
    public void TheAddBoxOffersTheElementsOwnSelectors()
    {
        StyleSheetsViewModel panel = Panel();
        StyleSheetViewModel menu = panel.Sheets[0];
        var named = new UiNamed("button", "Resume", ["button", "wide"]);
        string[] Offered() => [.. menu.Suggestions(named, "Resume").Select(each => each.Selector)];

        Assert.Empty(menu.Suggestions(null, "Resume"));
        Assert.Equal(
            [".button", ".wide", "#Resume", "button", ".button:active", ".button:focus", ".button:checked", ".button:disabled",
             ".wide:hover", ".wide:active", ".wide:focus", ".wide:checked", ".wide:disabled"],
            Offered());
        Assert.Equal(new SelectorSuggestion(".wide", "a class of Resume"), menu.Suggestions(named, "Resume")[1]);
        Assert.Equal("its name", menu.Suggestions(named, "Resume")[2].Why);
        Assert.Equal("its kind", menu.Suggestions(named, "Resume")[3].Why);

        menu.Adding = ".WIDE:";
        Assert.Equal([".wide:hover", ".wide:active", ".wide:focus", ".wide:checked", ".wide:disabled"], Offered());
        menu.Adding = string.Empty;
        Assert.Equal([@".a\.b", @"#Main\ Menu"], menu.Suggestions(new UiNamed(null, "Main Menu", ["a.b"]), "it").Select(each => each.Selector).Take(2));
        Assert.DoesNotContain(menu.Suggestions(new UiNamed(null, null, ["9lives"]), "it"), each => each.Selector.StartsWith(".9", StringComparison.Ordinal));

        Assert.True(menu.AddSuggested("#Resume"));
        Assert.Equal("#Resume", panel.Picked!.Selector);
        Assert.EndsWith("\n\n#Resume {\n}\n", Menu, StringComparison.Ordinal);
        Assert.DoesNotContain("#Resume", Offered());
    }

    /// <summary>
    /// A rule's variables are its own, then those of the :root rules of the sheets in reach, a color's
    /// with a color to pick; each written in the rule that says it, taken out, or added to the rule,
    /// a name or a value flair does not read refused. A property set to a variable shows it with its
    /// value, or that none says it; it is set to one whose value flair reads for it, and has one taken
    /// out by its value written in its place.
    /// </summary>
    [Fact]
    public void VariablesAreListedUsedAndEditedWhereTheyAreSaid()
    {
        File.WriteAllText(MenuFile, ".panel {\n    padding: var(--gap);\n    background-color: var(--accent);\n    --shade: black;\n}\n\n.label {\n    color: var(--missing);\n}\n");
        string theme = Path.Combine(Assets, "ui", "theme.css");
        File.WriteAllText(theme, ":root {\n    --accent: #5583ef;\n    --gap: 12px;\n}\n");
        _reach = ["ui/menu.css", "ui/theme.css"];
        StyleSheetsViewModel panel = Panel();
        panel.Pick(panel.Sheets[0], 0);
        StyleRuleViewModel rule = panel.Picked!;

        Assert.Equal(["--shade", "--accent", "--gap"], rule.Variables.Select(each => each.Name));
        Assert.Equal((":root", "theme.css"), (rule.Variables[1].Selector, rule.Variables[1].Sheet.Name));
        Assert.Equal((true, true, false), (rule.Variables[0].Color is not null, rule.Variables[1].Color is not null, rule.Variables[2].Color is not null));
        StyleRow gap = Row(rule, "padding-left");
        Assert.Equal(("--gap", "12px"), (gap.Variable, gap.VariableValue));
        StyleRow accent = Row(rule, "background-color");
        Assert.Equal("--accent", accent.Variable);
        Assert.Null(accent.Color);
        Assert.Equal(0.937f, accent.VariableColor!.Value.Z, 2);
        Assert.Equal(["--gap"], rule.UsableFor("width").Select(each => each.Name));
        Assert.Equal(["--shade", "--accent"], rule.UsableFor("color").Select(each => each.Name));

        // Used, and written where it is said.
        Assert.True(rule.UseVariable("width", "--gap"));
        Assert.Contains("    width: var(--gap);\n", Menu, StringComparison.Ordinal);
        Assert.True(rule.SetVariable(rule.Variables[1], "#ff0000"));
        Assert.Equal(":root {\n    --accent: #ff0000;\n    --gap: 12px;\n}\n", File.ReadAllText(theme));
        Assert.Equal(1f, Row(rule, "background-color").VariableColor!.Value.X, 2);
        Assert.Equal(["Set width in .panel", "Set --accent in :root"], _told.Select(change => change.Name));
        Assert.Equal(theme, _told[^1].Files[0].File);
        Assert.False(rule.SetVariable(rule.Variables[2], " "));
        Assert.Contains("given nothing", rule.Problems["--gap"], StringComparison.Ordinal);

        // A color put back as it was keeps its name; one picked is written once as it closes, in
        // the rule that says it.
        int told = _told.Count;
        ColorViewModel shade = rule.Variables[0].Color!;
        LinearColor black = shade.Value;
        shade.Editing = true;
        shade.Set(new LinearColor(0, 0, 1, 1));
        shade.Set(black);
        shade.Editing = false;
        Assert.Contains("    --shade: black;\n", Menu, StringComparison.Ordinal);
        Assert.Equal(told, _told.Count);
        shade = rule.Variables[0].Color!;
        shade.Editing = true;
        shade.Set(new LinearColor(0, 1, 0, 1));
        shade.Editing = false;
        Assert.Contains("    --shade: #00ff00;\n", Menu, StringComparison.Ordinal);
        Assert.True(rule.Variables[1].Color!.Paste("#0000FF"));
        Assert.Contains("    --accent: #0000ff;\n", File.ReadAllText(theme), StringComparison.Ordinal);
        Assert.True(rule.SetVariable(rule.Variables[1], "#ff0000"));

        // Taken out of a value, its value in its place; taken out of the rule; added to it.
        Assert.True(rule.RemoveVariableFrom("background-color"));
        Assert.Contains("    background-color: #ff0000;\n", Menu, StringComparison.Ordinal);
        Assert.False(rule.RemoveVariableFrom("background-color"), "set to no variable");
        Assert.True(rule.RemoveVariable(rule.Variables[0]));
        Assert.DoesNotContain("--shade", Menu, StringComparison.Ordinal);
        Assert.Null(rule.AddVariable("radius", "4px"));
        Assert.Contains("    --radius: 4px;\n}", Menu, StringComparison.Ordinal);
        Assert.Equal("--radius", rule.Variables[0].Name);
        Assert.Contains("already", rule.AddVariable("--radius", "5px"), StringComparison.Ordinal);
        Assert.Contains("no variable's name", rule.AddVariable("two words", "1px"), StringComparison.Ordinal);
        Assert.Contains("fallback", rule.AddVariable("soft", "var(--gap, 2px)"), StringComparison.Ordinal);
        Assert.Contains("given nothing", rule.AddVariable("empty", ""), StringComparison.Ordinal);

        // A variable none says.
        panel.Pick(panel.Sheets[0], 1);
        StyleRow missing = Row(panel.Picked!, "color");
        Assert.Equal(("--missing", (string?)null), (missing.Variable, missing.VariableValue));
        Assert.True(panel.Picked!.RemoveVariableFrom("color"), "unset, as none says it");
        Assert.False(Row(panel.Picked!, "color").IsSet);

        Assert.Equal("--a", StyleRuleViewModel.VariableIn(" var( --a ) "));
        Assert.Null(StyleRuleViewModel.VariableIn("var(--a) 2px"));
        Assert.Null(StyleRuleViewModel.VariableIn("calc(var(--a))"));
        Assert.Null(StyleRuleViewModel.VariableIn("var(a)"));
        Assert.Null(StyleRuleViewModel.VariableIn("var(abc)"));
    }

    /// <summary>
    /// A rule's sounds are in a group of their own, none to begin with: set to a sound an
    /// <c>@sound</c> of the sheets in reach names - their own, and those of what they import - or to a
    /// sound file named from the sheet's folder; a name none of them gives is said to play nothing.
    /// </summary>
    [Fact]
    public void ARulesSoundsAreThoseOfTheSheetsInReachOrAFile()
    {
        File.WriteAllText(Path.Combine(Assets, "ui", "theme.css"), "@sound hover { src: url(\"hover.ogg\"); }\n");
        File.WriteAllText(Path.Combine(Assets, "ui", "sounds.css"), "/* @sound old { } */\n@sound tap { src: url(\"tap.ogg\"); }\n");
        _reach = ["ui/menu.css", "ui/sounds.css"];
        StyleSheetsViewModel panel = Panel();
        panel.SoundFiles = () => ["audio/click.ogg"];
        panel.Pick(panel.Sheets[0], 2);
        StyleRuleViewModel rule = panel.Picked!;

        Assert.Equal(["hover", "tap"], rule.Sounds);
        Assert.Equal(["audio/click.ogg"], rule.SoundFiles());
        StyleGroup sounds = rule.Groups.Single(group => group.Name == StyleGroup.Sound);
        Assert.Equal(["sound-enter", "sound-leave", "sound-change", "sound-submit"], sounds.Rows.Select(row => row.Property.Css));
        Assert.Equal((false, "none"), (Row(rule, "sound-enter").IsSet, Row(rule, "sound-enter").Shown));
        Assert.Null(rule.SoundProblem(Row(rule, "sound-enter")));

        Assert.True(rule.Set("sound-enter", "missing"));
        Assert.Contains("missing", rule.SoundProblem(Row(rule, "sound-enter")), StringComparison.Ordinal);
        Assert.True(rule.Set("sound-enter", "tap"));
        Assert.Null(rule.SoundProblem(Row(rule, "sound-enter")));
        Assert.Contains("    sound-enter: tap;\n", Menu, StringComparison.Ordinal);

        Assert.True(rule.SetSoundFile("sound-leave", "audio/click.ogg"));
        Assert.Contains("    sound-leave: url(\"../audio/click.ogg\");\n", Menu, StringComparison.Ordinal);
        Assert.Null(rule.SoundProblem(Row(rule, "sound-leave")));
        Assert.False(rule.Set("sound-change", "12px"), "no sound");
        Assert.Null(rule.SoundProblem(Row(rule, "margin-left")));

        // What a game's folder tells VS Code of the engine's CSS is every sound property the engine reads.
        Assert.Equal(sounds.Rows.Select(row => row.Property.Css), CodeEditorSettings.CssProperties.Select(each => each.Name));
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
