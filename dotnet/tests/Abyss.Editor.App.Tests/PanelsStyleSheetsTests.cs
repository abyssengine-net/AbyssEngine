using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Style Sheets panel: opened behind the hierarchy as a document is, listing the rules of the
/// sheets it names; a rule clicked shown in the Inspector, the groups it sets open; and a rule dragged
/// before another written so, one step of Ctrl+Z.
/// </summary>
public sealed partial class PanelsTests
{
    private const string StyledDocument = """
        {
          "abyssScene": 1,
          "ui": { "class": "Menu" },
          "assets": [],
          "entities": [
            { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Percent": 100.0 } }, "UiStyleSheets": { "sheets": [ { "css": "ui/menu.css" } ] } } },
            { "id": 2, "name": "Title", "parent": 0, "components": { "Text": { "0": "Menu" } } }
          ]
        }
        """;

    private const string StyledSheet = ".a {\n    width: 10px;\n}\n\n.b {\n    color: red;\n}\n";

    /// <summary>
    /// A document opened opens the Style Sheets panel behind the hierarchy, the hierarchy left in
    /// front; brought forward, it lists the rules of the sheet the document names, then the theme's.
    /// A rule clicked is what the Inspector shows, a group it sets open and one it does not closed;
    /// dragged before the rule above it, it is written there and kept picked, and Ctrl+Z puts it back,
    /// the pick following it; and a value is unset from the menu a right-click on its row opens.
    /// </summary>
    [Fact]
    public void TheStyleSheetsPanelListsADocumentsRulesAndTheInspectorEditsOne()
    {
        using var folder = new Folders("ui/");
        File.WriteAllText(Path.Combine(folder.Root, "ui", "menu.css"), StyledSheet);
        File.WriteAllText(Path.Combine(folder.Root, "ui", "theme.css"), ".title {\n    color: white;\n}\n");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, document: StyledDocument);
        editor.StyleSheets.Engine = new WorldStyleSheets(world);
        editor.Ui.SetTheme("ui/theme.css");
        Assert.False(panels.IsOpen(Panels.StyleSheetsPanel), "it starts closed");

        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        Assert.True(panels.IsOpen(Panels.StyleSheetsPanel));
        Assert.True(panels.IsShowing(Panels.Hierarchy), "the hierarchy left in front");
        Assert.False(panels.IsShowing(Panels.StyleSheetsPanel));
        Assert.Equal(panels.DockOf(Panels.Hierarchy), panels.DockOf(Panels.StyleSheetsPanel));

        panels.Show(Panels.StyleSheetsPanel);
        Settle(gui, panels);
        Assert.True(panels.IsShowing(Panels.StyleSheetsPanel));
        Assert.Equal(["ui/menu.css", "ui/theme.css"], editor.StyleSheets.Sheets.Select(each => each.Path));
        StyleSheetViewModel sheet = editor.StyleSheets.Sheets[0];
        Assert.Equal([".a", ".b"], sheet.Rules.Select(rule => rule.Selector));
        (Vector2 Min, Vector2 Max) a = panels.StylePlaces["rule:ui/menu.css:0"];
        (Vector2 Min, Vector2 Max) b = panels.StylePlaces["rule:ui/menu.css:1"];
        Assert.True(b.Min.Y >= a.Max.Y, "in the order they are written");

        ClickAt(gui, panels, (b.Min + b.Max) / 2f);
        StyleRuleViewModel picked = Assert.IsType<StyleRuleViewModel>(editor.Inspector.File);
        Assert.Equal(".b", picked.Selector);
        Settle(gui, panels);
        Assert.True(panels.StylePlaces.ContainsKey("row:color"), "the Text group it sets open");
        Assert.False(panels.StylePlaces.ContainsKey("row:width"), "the Size group it does not closed");

        // Long enough after the click for the press not to be a double click, which renames it.
        for (int wait = 0; wait < 6; wait++)
        {
            Settle(gui, panels);
        }

        DragRow(gui, panels, (b.Min + b.Max) / 2f, (a.Min + a.Max) / 2f);
        Settle(gui, panels);
        Assert.Null(sheet.Problem);
        string menu = File.ReadAllText(Path.Combine(folder.Root, "ui", "menu.css"));
        Assert.True(menu.IndexOf(".b {", StringComparison.Ordinal) < menu.IndexOf(".a {", StringComparison.Ordinal), menu);
        Assert.Equal((0, ".b"), (editor.StyleSheets.Picked!.Rule, editor.StyleSheets.Picked.Selector));
        Assert.Equal("Undo Move .b", editor.History.UndoName);

        editor.History.Undo.Execute();
        Assert.Equal(StyledSheet, File.ReadAllText(Path.Combine(folder.Root, "ui", "menu.css")));
        Assert.Equal([".a", ".b"], sheet.Rules.Select(rule => rule.Selector));
        Assert.Equal((1, ".b"), (editor.StyleSheets.Picked!.Rule, editor.StyleSheets.Picked.Selector));

        // Unset from the menu a right-click on its name opens.
        Settle(gui, panels);
        (Vector2 Min, Vector2 Max) color = panels.StylePlaces["row:color"];
        RightClick(gui, panels, new Vector2(color.Min.X + 20f, (color.Min.Y + color.Max.Y) / 2f));
        (Vector2 Min, Vector2 Max) unset = panels.StylePlaces["unset"];
        ClickAt(gui, panels, (unset.Min + unset.Max) / 2f);
        Assert.Equal(".a {\n    width: 10px;\n}\n\n.b {\n}\n", File.ReadAllText(Path.Combine(folder.Root, "ui", "menu.css")));
        Assert.Equal("Undo Unset color in .b", editor.History.UndoName);
    }

    /// <summary>
    /// A rule giving an element a sound is shown with its Sound group open, the sound it names drawn,
    /// and one none of the sheets in reach names said to play nothing.
    /// </summary>
    [Fact]
    public void ARulesSoundsAreShownInTheirOwnGroup()
    {
        using var folder = new Folders("ui/");
        File.WriteAllText(Path.Combine(folder.Root, "ui", "menu.css"), "@sound tap { src: url(\"tap.ogg\"); }\n\n.b {\n    sound-enter: tap;\n    sound-leave: gone;\n}\n");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, document: StyledDocument);
        editor.StyleSheets.Engine = new WorldStyleSheets(world);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        panels.Show(Panels.StyleSheetsPanel);
        Settle(gui, panels);

        (Vector2 Min, Vector2 Max) b = panels.StylePlaces["rule:ui/menu.css:1"];
        ClickAt(gui, panels, (b.Min + b.Max) / 2f);
        Settle(gui, panels);
        StyleRuleViewModel picked = Assert.IsType<StyleRuleViewModel>(editor.Inspector.File);
        Assert.Equal(["tap"], picked.Sounds);
        Assert.True(panels.StylePlaces.ContainsKey("row:sound-enter"), "the Sound group it sets open");
        Assert.True(panels.StylePlaces.ContainsKey("row:sound-change"));
        StyleRow leave = picked.Groups.SelectMany(group => group.Rows).Single(row => row.Property.Css == "sound-leave");
        Assert.Contains("gone", picked.SoundProblem(leave), StringComparison.Ordinal);
    }

    /// <summary>
    /// On a document's canvas each rule says how many elements it applies to, and the one picked has
    /// them outlined; a field's violet mark picks the rule that sets it, the panel brought forward,
    /// and with Ctrl opens its sheet at the rule; the Add box offers the element's own selectors but
    /// those the sheet has, and one clicked is added and picked, the rule under it left alone.
    /// </summary>
    [Fact]
    public void ARulesReachIsShownAndAMarkOrASuggestionPicksARule()
    {
        using var folder = new Folders("ui/");
        string menu = Path.Combine(folder.Root, "ui", "menu.css");
        File.WriteAllText(menu, StyledSheet);
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var overlay = new CanvasStandIn(new WorldOverlay(world));
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, overlay, StyledDocument);
        editor.StyleSheets.Engine = new WorldStyleSheets(world);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong title = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Title").Id;
        overlay.Matches = [new UiMatch("ui/menu.css", 5, [title])];
        panels.Show(Panels.StyleSheetsPanel);
        for (int wait = 0; wait < 4; wait++)
        {
            Settle(gui, panels);
        }

        StyleSheetViewModel sheet = editor.StyleSheets.Sheets[0];
        Assert.Equal(((int?)0, (int?)1), (editor.StyleSheets.MatchCount(sheet, 0), editor.StyleSheets.MatchCount(sheet, 1)));
        Assert.True(panels.StylePlaces.ContainsKey("count:ui/menu.css:1"));

        // A rule picked: what it applies to outlined on the canvas.
        ClickAt(gui, panels, Center(panels.StylePlaces["rule:ui/menu.css:1"]));
        Settle(gui, panels);
        Assert.Equal([title], panels.CanvasMatched);

        // A field's mark picks the rule setting it, the panel brought forward; with Ctrl it opens the sheet.
        ComponentId node = Assert.NotNull(world.ComponentByName("Node"));
        overlay.Rules = [new UiRule(node, "Node", "display", "display", "flex", "ui/menu.css", ".b", 5)];
        ClickAt(gui, panels, Center(panels.StylePlaces["rule:ui/menu.css:0"]));
        editor.Hierarchy.PickInScene([title]);
        panels.Show(Panels.Hierarchy);
        Shown(editor, gui, panels);
        Assert.False(panels.IsShowing(Panels.StyleSheetsPanel));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("rule:Node.display"))));
        Settle(gui, panels);
        Assert.Equal((1, ".b"), (editor.StyleSheets.Picked!.Rule, editor.StyleSheets.Picked.Selector));
        Assert.Same(editor.StyleSheets.Picked, editor.Inspector.File);
        Assert.True(panels.IsShowing(Panels.StyleSheetsPanel));

        (string File, int Line)? opened = null;
        editor.StyleSheets.OpenRequested += (file, line) => opened = (file, line);
        editor.Hierarchy.PickInScene([title]);
        Shown(editor, gui, panels);
        ClickAt(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("rule:Node.display"))), GuiInputProbe.Shortcut);
        Assert.Equal((menu, 5), opened);

        // The Add box offers the element's own selectors, but those the sheet has.
        overlay.Names[title] = new UiNamed("text", "Title", ["b"]);
        panels.Show(Panels.StyleSheetsPanel);
        Settle(gui, panels);
        ClickAt(gui, panels, Center(panels.StylePlaces["add:ui/menu.css"]));
        Settle(gui, panels);
        Assert.True(panels.StylePlaces.ContainsKey("suggest:#Title"));
        Assert.True(panels.StylePlaces.ContainsKey("suggest:text"));
        Assert.True(panels.StylePlaces.ContainsKey("suggest:.b:hover"));
        Assert.False(panels.StylePlaces.ContainsKey("suggest:.b"), "the sheet has it");
        ClickAt(gui, panels, Center(panels.StylePlaces["suggest:#Title"]));
        Settle(gui, panels);
        Assert.EndsWith("\n\n#Title {\n}\n", File.ReadAllText(menu), StringComparison.Ordinal);
        Assert.Equal("#Title", editor.StyleSheets.Picked!.Selector);
    }

    /// <summary>
    /// A rule's Inspector lists the variables of the theme's :root first; a row's menu sets the
    /// property to one whose value flair reads for it, the row then showing the variable; and a
    /// variable typed into the Add Variable row is added to the rule.
    /// </summary>
    [Fact]
    public void ARulesVariablesAreListedUsedAndAdded()
    {
        using var folder = new Folders("ui/");
        string menu = Path.Combine(folder.Root, "ui", "menu.css");
        File.WriteAllText(menu, StyledSheet);
        File.WriteAllText(Path.Combine(folder.Root, "ui", "theme.css"), ":root {\n    --gap: 12px;\n    --ink: #ff0000;\n}\n");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, document: StyledDocument);
        editor.StyleSheets.Engine = new WorldStyleSheets(world);
        editor.Ui.SetTheme("ui/theme.css");
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        panels.Show(Panels.StyleSheetsPanel);
        Settle(gui, panels);
        ClickAt(gui, panels, Center(panels.StylePlaces["rule:ui/menu.css:0"]));
        Settle(gui, panels);
        Assert.True(panels.StylePlaces.ContainsKey("variables"));
        Assert.True(panels.StylePlaces["var:--gap"].Min.Y < panels.StylePlaces["var:--ink"].Min.Y);
        Assert.True(panels.StylePlaces["var:--ink"].Max.Y <= panels.StylePlaces["variable-name"].Min.Y);

        // A row's menu: Use Variable, offering what flair reads for it.
        (Vector2 Min, Vector2 Max) width = panels.StylePlaces["row:width"];
        RightClick(gui, panels, new Vector2(width.Min.X + 20f, (width.Min.Y + width.Max.Y) / 2f));
        Vector2 offer = Center(panels.StylePlaces["use-variable"]);
        for (int frame = 0; frame < 20; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(offer.X, offer.Y));
        }

        Assert.True(panels.StylePlaces.ContainsKey("use:--gap"));
        Assert.False(panels.StylePlaces.ContainsKey("use:--ink"), "a color is no width");
        ClickAt(gui, panels, Center(panels.StylePlaces["use:--gap"]));
        Settle(gui, panels);
        Assert.Contains("    width: var(--gap);\n", File.ReadAllText(menu), StringComparison.Ordinal);
        Assert.Equal("--gap", Assert.Single(editor.StyleSheets.Picked!.Groups.SelectMany(group => group.Rows), row => row.Property.Css == "width").Variable);
        Assert.True(panels.StylePlaces.ContainsKey("variable-used:width"), "shown in lime");

        // A variable typed and added.
        ClickAt(gui, panels, Center(panels.StylePlaces["variable-name"]));
        Type(gui, panels, "pad");
        ClickAt(gui, panels, Center(panels.StylePlaces["variable-value"]));
        Type(gui, panels, "3px");
        ClickAt(gui, panels, Center(panels.StylePlaces["variable-add"]));
        Settle(gui, panels);
        Assert.Contains("    --pad: 3px;\n}", File.ReadAllText(menu), StringComparison.Ordinal);
        Assert.True(panels.StylePlaces.ContainsKey("var:--pad"));
    }
}
