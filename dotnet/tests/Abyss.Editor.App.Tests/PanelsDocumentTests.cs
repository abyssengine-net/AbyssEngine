using System.Numerics;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;
using UiLength = Abyss.Editor.ViewModels.UiLength;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A UI document opened on its own, as a prefab is: the scene set aside and given back, the
/// document's elements what the hierarchy lists and the inspector edits, its controls made from the
/// hierarchy's menu and styled by the theme, its text typed in the inspector, its canvas in the Scene
/// panel picking what is drawn there, and every edit taken back and saved.
/// </summary>
public sealed partial class PanelsTests
{
    private const string MenuDocument = """
        {
          "abyssScene": 1,
          "ui": { "class": "Menu" },
          "assets": [],
          "entities": [
            { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Percent": 100.0 }, "height": { "Percent": 100.0 }, "flex_direction": "Column" } } },
            { "id": 2, "name": "Title", "parent": 0, "components": { "Text": { "0": "Menu" } } },
            { "id": 3, "name": "Play", "parent": 0, "components": { "Node": {}, "Button": {} } },
            { "id": 4, "name": "Label", "parent": 2, "components": { "Text": { "0": "Play" } } }
          ]
        }
        """;

    /// <summary>
    /// A game's project with a menu document in it, a scene with a cube open and changed, and the
    /// editor showing both, a world beneath; what opens and closes the document beside them.
    /// </summary>
    private static (EditorViewModel Editor, Panels Panels, Documents Documents) Staging(World world, GuiRuntime gui, Folders folder, ISceneOverlay? overlay = null, string document = MenuDocument)
    {
        File.WriteAllText(Path.Combine(folder.Root, "ui", "menu.ui"), document);
        var scene = new Scene(world);
        var editor = new EditorViewModel(new Immediately(world)) { Maker = (_, document) => scene.Make(document) };
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        editor.Ui.Open(folder.Home);
        scene.Make(NewEntity.Cube.Document("Cube", atTop: true));
        editor.History.MarkUnsaved();

        var panels = new Panels(editor) { Overlay = overlay ?? new WorldOverlay(world) };
        Shown(editor, gui, panels);
        return (editor, panels, new Documents(editor, scene, world));
    }

    /// <summary>The world captured and shown, and a few frames drawn.</summary>
    private static void Shown(EditorViewModel editor, GuiRuntime gui, Panels panels)
    {
        editor.Refresh();
        editor.Show();
        Settle(gui, panels);
    }

    /// <summary>Every row the hierarchy holds, by its label.</summary>
    private static string[] Labels(EditorViewModel editor) => [.. editor.Hierarchy.Entities.Select(row => row.Label)];

    /// <summary>
    /// A document opened on its own is what the hierarchy lists, under a way back to the scene it set
    /// aside, with a history of its own, unchanged, and its canvas in the Scene panel in place of the
    /// scene's view; closed, the scene is listed again with its changes and its history.
    /// </summary>
    [Fact]
    public void AUiDocumentOpensOnItsOwnTheSceneSetAside()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder);
        Assert.Contains("Cube", Labels(editor));
        Assert.NotNull(panels.Scene);

        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);

        Assert.Equal(["Label", "Play", "Screen", "Title"], Labels(editor).Order(StringComparer.Ordinal));
        Assert.Equal("menu.ui", editor.OpenSceneName);
        Assert.Equal("Menu", editor.Stage?.Class);
        Assert.False(editor.History.Unsaved, "the document's own history, from its file");
        Assert.NotNull(panels.PlaceOfHierarchyItem("back"));
        Assert.Null(panels.Scene);
        Assert.Equal(new Vector2(1920f, 1080f), panels.CanvasView?.Screen);
        Assert.NotNull(panels.PlaceOnCanvas("canvas"));

        // Moved in the Project panel, it is written where it went.
        editor.MoveStage("ui/main menu.ui");
        Assert.Equal("ui/main menu.ui", editor.Stage?.Path);
        Assert.Equal("ui/main menu.ui", editor.Project.OpenDocument);

        documents.Close();
        Shown(editor, gui, panels);
        Assert.Equal(["Cube"], Labels(editor));
        Assert.Null(editor.Project.OpenDocument);
        Assert.True(editor.History.Unsaved, "the scene's changes kept");
        Assert.Null(editor.Stage);
        Assert.Null(panels.PlaceOfHierarchyItem("back"));
        Assert.Null(panels.CanvasView);
        Assert.NotNull(panels.Scene);
    }

    /// <summary>
    /// A control made from the hierarchy's menu in a document is its elements, under the document's
    /// top element, given a class the theme styles - a theme sheet made for it and named in Project
    /// Settings, its rules added once - and taken back by Ctrl+Z, the sheet and its naming with it,
    /// which a redo brings back. Nothing of a scene's is made in one.
    /// </summary>
    [Fact]
    public void AControlIsMadeInADocumentAndStyledByTheTheme()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);

        string sheet = Path.Combine(folder.Root, "ui", "theme.css");
        Assert.Equal(new ThemeRules(UiControls.ThemePath, null, UiControls.ThemeHeader.TrimEnd() + "\n" + UiControls.RulesOf(UiControls.Button), true), editor.RulesFor(UiControls.Button));
        Assert.True(editor.Hierarchy.Edits.Create(UiControls.Button, null));
        Shown(editor, gui, panels);

        EntityViewModel screen = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen");
        EntityViewModel button = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Button");
        Assert.Equal(screen.Id, button.Parent);
        Assert.Contains(editor.Hierarchy.Entities, row => row.Label == "Label" && row.Parent == button.Id);
        Assert.Equal("\"button\"", world.ChoicesIn(button.Id, world.ComponentByName("UiClasses")!.Value)["0"]);
        Assert.True(editor.History.Unsaved);

        string theme = File.ReadAllText(sheet);
        Assert.Contains(".button {", theme, StringComparison.Ordinal);
        Assert.Contains(".button-label {", theme, StringComparison.Ordinal);
        Assert.Equal(UiControls.ThemePath, editor.Ui.Theme);
        Assert.Null(editor.RulesFor(UiControls.Button));

        Assert.False(editor.Hierarchy.Edits.Create(NewEntity.Cube, null), "nothing of a scene's");
        EntityViewModel title = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Title");
        Assert.NotNull(editor.Hierarchy.Edits.WhyNotMadeUnder(title));

        // Nor dragged under text, nor out from under the top element, which is what is shown.
        EntityViewModel play = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Play");
        Assert.NotNull(editor.Hierarchy.Edits.DropAt(play, title, DropSide.Onto)?.Refused);
        Assert.NotNull(editor.Hierarchy.Edits.DropAt(play, screen, DropSide.Above)?.Refused);
        Assert.Null(editor.Hierarchy.Edits.DropAt(play, title, DropSide.Above)?.Refused);

        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Assert.DoesNotContain("Button", Labels(editor));
        Assert.False(editor.History.Unsaved);
        Assert.False(File.Exists(sheet), "the sheet made for it taken away");
        Assert.Null(editor.Ui.Theme);

        editor.History.Redo.Execute();
        Shown(editor, gui, panels);
        Assert.Contains("Button", Labels(editor));
        Assert.Equal(theme, File.ReadAllText(sheet));
        Assert.Equal(UiControls.ThemePath, editor.Ui.Theme);
    }

    /// <summary>
    /// Undoing the first control of a kind takes its rules out of a theme the project had, leaving
    /// the rest; a theme edited outside the editor since keeps them, and the edit.
    /// </summary>
    [Fact]
    public void UndoingAControlTakesItsRulesOutOfTheTheme()
    {
        using var folder = new Folders("ui/");
        string sheet = Path.Combine(folder.Root, "ui", "look.css");
        const string Own = ".title { color: #ffcc00; }\n";
        File.WriteAllText(sheet, Own);
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder);
        editor.Ui.SetTheme("ui/look.css");
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);

        Assert.True(editor.Hierarchy.Edits.Create(UiControls.Toggle, null));
        Shown(editor, gui, panels);
        string styled = File.ReadAllText(sheet);
        Assert.StartsWith(".title {", styled, StringComparison.Ordinal);
        Assert.Contains(".toggle {", styled, StringComparison.Ordinal);

        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Assert.Equal(Own, File.ReadAllText(sheet));
        Assert.Equal("ui/look.css", editor.Ui.Theme);

        editor.History.Redo.Execute();
        Shown(editor, gui, panels);
        Assert.Equal(styled, File.ReadAllText(sheet));

        string edited = styled + ".toggle-box { width: 30px; }\n";
        File.WriteAllText(sheet, edited);
        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Assert.DoesNotContain("Toggle", Labels(editor));
        Assert.Equal(edited, File.ReadAllText(sheet));
    }

    /// <summary>
    /// Every control the UI menu makes is made whole, its parts under it, and its rules are added to
    /// the theme; saved, the document holds them all.
    /// </summary>
    [Fact]
    public void EveryControlIsMadeWhole()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);

        foreach (NewEntity control in UiControls.All)
        {
            Assert.True(editor.Hierarchy.Edits.Create(control, null), control.Name);
        }

        Shown(editor, gui, panels);
        string[] labels = Labels(editor);
        Assert.Equal(["Panel", "Text", "Image", "Button", "Toggle", "Slider", "Dropdown", "Scroll View", "Text Field", "Number Field"], UiControls.All.Select(control => control.Name));
        foreach (string made in UiControls.All.Select(control => control.Name))
        {
            Assert.Contains(made, labels);
        }

        Assert.Contains("Handle", labels);
        Assert.Contains("Box", labels);
        Assert.Contains("Item", labels);
        Assert.Contains("Option C", labels);
        string[] icons = [.. UiControls.All.Select(Panels.IconOf)];
        Assert.Equal(icons.Length, icons.Distinct().Count());
        Assert.DoesNotContain(Icons.Square, icons);
        string theme = File.ReadAllText(Path.Combine(folder.Root, "ui", "theme.css"));
        foreach (string rule in new[] { ".panel {", ".text {", ".image {", ".button {", ".toggle {", ".slider-handle {", ".dropdown {", ".dropdown-list.centered {", ".scroll-view {", ".text-field {", ".number-field {" })
        {
            Assert.Contains(rule, theme, StringComparison.Ordinal);
        }

        documents.Save(folder.Root);
        JsonNode saved = JsonNode.Parse(File.ReadAllText(Path.Combine(folder.Root, "ui", "menu.ui")))!;
        string[] names = [.. saved["entities"]!.AsArray().Select(entity => entity!["name"]!.GetValue<string>())];
        Assert.Contains("Text Field", names);
        Assert.Contains("Handle", names);
    }

    /// <summary>
    /// An image dropped on a document makes an element drawing it, under its top element, named after
    /// it: its inspector's Image section shows it, a slot, as a sprite's does; and the document saved
    /// keeps it, as the file it is.
    /// </summary>
    [Fact]
    public void AnImageDroppedOnADocumentMakesAnImage()
    {
        using var folder = new Folders("ui/");
        SheetImage.WriteCoins(Path.Combine(folder.Root, "ui", "coins.tga"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Drawing("ui/coins.tga"), null));
        Shown(editor, gui, panels);
        EntityViewModel coins = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "coins");
        EntityViewModel screen = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen");
        Assert.Equal(screen.Id, coins.Parent);
        Assert.Contains(world.ComponentByName("ImageNode")!.Value, world.ComponentsOf(coins.Id));

        editor.Hierarchy.Reveal(coins.Id);
        Shown(editor, gui, panels);
        // Its image a layer of its Node's background, drawn at its own size as the Image control is.
        Assert.DoesNotContain(editor.Inspector.Sections, section => section.Title == "Image");
        LayerRow image = Assert.Single(editor.Inspector.Sections.Single(section => section.Title == "Node").Rows!.OfType<LayerRow>(), layer => layer.Code == "ImageNode");
        Assert.True(image.Present);
        Assert.Equal("ui/coins.tga", Assert.IsType<SpriteImageRow>(image.Rows[0]).Image);
        Assert.Equal("Auto", Assert.IsType<WordsRow>(image.Rows[1]).Choice.Variant);

        documents.Save(folder.Root);
        JsonNode saved = JsonNode.Parse(File.ReadAllText(Path.Combine(folder.Root, "ui", "menu.ui")))!;
        JsonNode drawn = saved["entities"]!.AsArray().Single(entity => entity!["name"]!.GetValue<string>() == "coins")!;
        Assert.Equal("ui/coins.tga", drawn["components"]!["ImageNode"]!["image"]!["image"]!.GetValue<string>());
    }

    /// <summary>
    /// A document's top element lists the stylesheets it is styled by in its inspector, a sheet added,
    /// moved and taken away there as a change of the element's that Ctrl+Z takes back.
    /// </summary>
    [Fact]
    public void ATopElementsStyleSheetsAreAListInItsInspector()
    {
        const string styled = """
            {
              "abyssScene": 1,
              "ui": { "class": "Menu" },
              "assets": [],
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": {}, "UiStyleSheets": { "sheets": [ { "css": "ui/menu.css" } ] } } }
              ]
            }
            """;
        using var folder = new Folders("ui/", "ui/menu.css", "ui/more.css");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, document: styled);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        EntityViewModel screen = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen");
        editor.Hierarchy.Reveal(screen.Id);
        Shown(editor, gui, panels);

        StyleSheetsRow Row() => Assert.IsType<StyleSheetsRow>(Assert.Single(Assert.Single(editor.Inspector.Sections, section => section.Title == "Style Sheets").Rows!));
        ComponentId sheets = world.ComponentByName("UiStyleSheets")!.Value;
        Assert.Equal(["ui/menu.css"], Row().Sheets);

        Row().Add("ui/more.css");
        Shown(editor, gui, panels);
        Assert.Equal(["ui/menu.css", "ui/more.css"], Row().Sheets);
        Assert.Contains("ui/more.css", world.ChoicesIn(screen.Id, sheets)["sheets"], StringComparison.Ordinal);
        Row().Move(1, 0);
        Shown(editor, gui, panels);
        Assert.Equal(["ui/more.css", "ui/menu.css"], Row().Sheets);
        Row().Remove(1);
        Shown(editor, gui, panels);
        Assert.Equal(["ui/more.css"], Row().Sheets);
        Assert.NotNull(panels.PlaceOfInspectorItem("ui-add-sheet"));

        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Assert.Equal(["ui/menu.css"], Row().Sheets);
    }

    /// <summary>
    /// A UI element's rotation is one box of degrees in its inspector - a cosine of 1 beside a sine
    /// of 0.15 shown as the 8.5 degrees they make - and dragged, it turns the element as one change,
    /// its cosine and sine one long again.
    /// </summary>
    [Fact]
    public void AnElementsRotationIsOneAngleInItsInspector()
    {
        const string turned = """
            {
              "abyssScene": 1,
              "ui": { "class": "Menu" },
              "assets": [],
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": {} } },
                { "id": 2, "name": "Title", "parent": 0, "components": { "Text": { "0": "Menu" }, "UiTransform": { "rotation.sin": 0.15 } } }
              ]
            }
            """;
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, document: turned);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        editor.Hierarchy.Reveal(Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Title").Id);
        Shown(editor, gui, panels);

        TurnRow rotation = Assert.IsType<TurnRow>(Assert.Single(editor.Inspector.Sections, section => section.Title == "UI Transform").Rows![1]);
        Assert.Equal(8.53, rotation.Degrees, 2);

        // Far down the inspector, under the element's other sections: scrolled to.
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfInspectorItem("turn:rotation"));
        for (int turn = 0; turn < 60 && min.Y > 500f; turn++)
        {
            Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(min.X, 300f), -5f), []);
            Settle(gui, panels);
            (min, max) = Assert.NotNull(panels.PlaceOfInspectorItem("turn:rotation"));
        }

        Drag(gui, panels, min.X + 10f, (min.Y + max.Y) / 2f);
        Shown(editor, gui, panels);

        Assert.Equal(1, editor.History.Count);
        Assert.True(rotation.Degrees > 15, $"turned by the drag: {rotation.Degrees}");
        FieldViewModel held = editor.Inspector.Components.Single(component => component.Name == "UiTransform").Fields.Single(field => field.Name == "rotation");
        (double cos, double sin) = (held.Values.Single(value => value.Label == "cos").Value, held.Values.Single(value => value.Label == "sin").Value);
        Assert.Equal(1, (cos * cos) + (sin * sin), 5);
        Assert.Equal(rotation.Degrees, Math.Atan2(sin, cos) * 180 / Math.PI, 2);
    }

    /// <summary>
    /// A UI element's length is its number and its unit on one row, as the engine describes Bevy's
    /// <c>Val</c>; its Aspect Ratio, an optional number, a number or auto; and its Display its words
    /// side by side, one clicked chosen as one change.
    /// </summary>
    [Fact]
    public void AnElementsLengthIsOneRowAndItsDisplayWords()
    {
        const string sized = """
            {
              "abyssScene": 1,
              "ui": { "class": "Menu" },
              "assets": [],
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Px": 320.0 } } } }
              ]
            }
            """;
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, document: sized);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        editor.Hierarchy.Reveal(Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen").Id);
        Shown(editor, gui, panels);

        ChoiceViewModel Choice(string path) => editor.Inspector.Components.Single(component => component.Name == "Node").Choices.Single(choice => choice.Path == path);
        Assert.Equal("px", Choice("width").Unit?.Label);
        Assert.Equal(["auto", "number"], Choice("aspect_ratio").Units!.Select(unit => unit.Label));
        Assert.Equal("None", Choice("aspect_ratio").Variant);
        Assert.True(Choice("aspect_ratio").CanChooseUnit(Choice("aspect_ratio").Units![0]));
        Assert.True(Choice("aspect_ratio").SetNumber(1.5));
        Shown(editor, gui, panels);
        Assert.Equal("Some", Choice("aspect_ratio").Variant);
        Assert.Equal(1.5, Assert.Single(Choice("aspect_ratio").Fields).Shown.Single().Value, 5);
        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Assert.Equal("None", Choice("aspect_ratio").Variant);
        Assert.True(Choice("display").AsWords);

        // Down the inspector, under the element's other rows: scrolled to.
        (Vector2 Min, Vector2 Max) Place(string key)
        {
            (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfInspectorItem(key));
            for (int turn = 0; turn < 60 && (min.Y > 500f || min.Y < 60f); turn++)
            {
                Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(min.X, 300f), min.Y > 500f ? -5f : 5f), []);
                Settle(gui, panels);
                (min, max) = Assert.NotNull(panels.PlaceOfInspectorItem(key));
            }

            return (min, max);
        }

        (Vector2 number, _) = Place("length:width");
        (Vector2 unit, _) = Assert.NotNull(panels.PlaceOfInspectorItem("choice:width"));
        Assert.Equal(number.Y, unit.Y, 1);
        Assert.True(unit.X > number.X, "the unit after the number");

        // A unit picked from the list keeps the number.
        (Vector2 list, Vector2 listEnd) = Assert.NotNull(panels.PlaceOfInspectorItem("choice:width"));
        ClickAt(gui, panels, (list + listEnd) / 2f);
        (Vector2 percent, Vector2 percentEnd) = Assert.NotNull(panels.PlaceOfInspectorItem("unit:width.Percent"));
        ClickAt(gui, panels, (percent + percentEnd) / 2f);
        Shown(editor, gui, panels);
        Assert.Equal("%", Choice("width").Unit?.Label);
        Assert.Equal(320.0, Assert.Single(Choice("width").Fields).Shown.Single().Value, 5);
        Assert.Equal(1, editor.History.Count);

        // A number typed into a length holding none, auto, gives it one.
        (Vector2 none, Vector2 noneEnd) = Place("length:aspect_ratio");
        ClickAt(gui, panels, (none + noneEnd) / 2f);
        Type(gui, panels, "2");
        Press(gui, panels, Key.Enter);
        Shown(editor, gui, panels);
        Assert.Equal("Some", Choice("aspect_ratio").Variant);
        Assert.Equal(2.0, Assert.Single(Choice("aspect_ratio").Fields).Shown.Single().Value, 5);
        Assert.Equal(2, editor.History.Count);

        (Vector2 min, Vector2 max) = Place("word:display.Grid");
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.Equal(3, editor.History.Count);
        Assert.Equal("Grid", Choice("display").Variant);
    }

    /// <summary>
    /// A UI element's Node is in groups, in the order a layout is thought through: Position folded
    /// for an element that flows, Width beside Height and Grow beside Shrink on one line each, a
    /// Margin typed for all four sides as one change and its arrow opening each, and a group closed
    /// taking its rows away.
    /// </summary>
    [Fact]
    public void ANodeIsInGroupsAndItsMarginIsOneLength()
    {
        const string sized = """
            {
              "abyssScene": 1,
              "ui": { "class": "Menu" },
              "assets": [],
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Px": 320.0 }, "height": { "Px": 132.0 } } } }
              ]
            }
            """;
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, document: sized);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        editor.Hierarchy.Reveal(Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen").Id);
        Shown(editor, gui, panels);
        ChoiceViewModel Choice(string path) => editor.Inspector.Components.Single(component => component.Name == "Node").Choices.Single(choice => choice.Path == path);

        string[] groups = ["Display", "Position", "Flex", "Align", "Size", "Margin & Padding", "Border", "Grid"];
        float[] downs = [.. groups.Select(group => Assert.NotNull(panels.PlaceOfInspectorItem($"group:{group}")).Min.Y)];
        Assert.Equal(downs.Order(), downs);
        Assert.Null(panels.PlaceOfInspectorItem("length:left"));

        (Vector2 width, _) = InspectorPlace(gui, panels, "length:width");
        (Vector2 height, _) = Assert.NotNull(panels.PlaceOfInspectorItem("length:height"));
        Assert.Equal(width.Y, height.Y, 1);
        Assert.True(height.X > width.X, "Height beside Width");
        (Vector2 shrink, _) = InspectorPlace(gui, panels, "number:flex_shrink");
        (Vector2 grow, _) = Assert.NotNull(panels.PlaceOfInspectorItem("number:flex_grow"));
        Assert.Equal(shrink.Y, grow.Y, 1);
        Assert.True(grow.X > shrink.X, "Grow beside Shrink");

        (Vector2 min, Vector2 max) = InspectorPlace(gui, panels, "sides:margin");
        DoubleClickAt(gui, panels, (min + max) / 2f);
        Type(gui, panels, "4");
        Press(gui, panels, Key.Enter);
        Shown(editor, gui, panels);
        Assert.All(
            new[] { "margin.top", "margin.right", "margin.bottom", "margin.left" },
            side => Assert.Equal((4.0, "px"), (Assert.Single(Choice(side).Fields).Shown.Single().Value, Choice(side).Unit?.Label)));
        Assert.Equal(1, editor.History.Count);

        Assert.Null(panels.PlaceOfInspectorItem("length:margin.top"));
        (min, max) = InspectorPlace(gui, panels, "fold:margin");
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.NotNull(panels.PlaceOfInspectorItem("length:margin.top"));

        (min, max) = InspectorPlace(gui, panels, "group:Size");
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.Null(panels.PlaceOfInspectorItem("length:width"));
        Assert.NotNull(panels.PlaceOfInspectorItem("sides:padding"));

        // Justify Content's pictures, one clicked; and Align Items' Baseline, behind its three dots.
        (min, max) = InspectorPlace(gui, panels, "icon:justify_content.SpaceBetween");
        (Vector2 start, _) = Assert.NotNull(panels.PlaceOfInspectorItem("icon:justify_content.FlexStart"));
        Assert.Equal(start.Y, min.Y, 1);
        Assert.True(min.X > start.X, "Space Between after Start");
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.Equal("SpaceBetween", Choice("justify_content").Variant);
        Assert.Equal(2, editor.History.Count);

        Assert.Null(panels.PlaceOfInspectorItem("rare:align_items.Baseline"));
        (min, max) = InspectorPlace(gui, panels, "more:align_items");
        ClickAt(gui, panels, (min + max) / 2f);
        (min, max) = Assert.NotNull(panels.PlaceOfInspectorItem("rare:align_items.Baseline"));
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.Equal("Baseline", Choice("align_items").Variant);
        Assert.Equal(3, editor.History.Count);
        Assert.Null(panels.PlaceOfInspectorItem("rare:align_items.Baseline"));

        // Drawn for a row, Justify Content's Start is packed to the left and its End to the right.
        (min, max) = InspectorPlace(gui, panels, "icon:justify_content.FlexStart");
        (int Left, int Right, int Top, int Bottom) packed = Ink(min, max);
        Assert.True(packed.Left > packed.Right, $"Start drawn {packed}");
        (min, max) = Assert.NotNull(panels.PlaceOfInspectorItem("icon:justify_content.FlexEnd"));
        packed = Ink(min, max);
        Assert.True(packed.Right > packed.Left, $"End drawn {packed}");

        // And turned for a column, its Start packed to the top.
        (min, max) = InspectorPlace(gui, panels, "icon:flex_direction.Column");
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.Equal("Column", Choice("flex_direction").Variant);
        (min, max) = InspectorPlace(gui, panels, "icon:justify_content.FlexStart");
        packed = Ink(min, max);
        Assert.True(packed.Top > packed.Bottom, $"Start drawn for a column {packed}");

        // Direction's own: Row's arrow across, Column's up and down, whichever the element runs.
        (min, max) = InspectorPlace(gui, panels, "icon:flex_direction.Row");
        Vector2 across = Spread(min, max);
        (min, max) = Assert.NotNull(panels.PlaceOfInspectorItem("icon:flex_direction.Column"));
        Vector2 upright = Spread(min, max);
        Assert.True(across.X > across.Y && upright.Y > upright.X, $"Row {across}, Column {upright}");

        // A reversed row's Start packed to the right.
        (min, max) = Assert.NotNull(panels.PlaceOfInspectorItem("icon:flex_direction.RowReverse"));
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.Equal("RowReverse", Choice("flex_direction").Variant);
        (min, max) = InspectorPlace(gui, panels, "icon:justify_content.FlexStart");
        packed = Ink(min, max);
        Assert.True(packed.Right > packed.Left, $"Start drawn for a reversed row {packed}");
    }

    /// <summary>How far apart, across and up and down, the last frame's vertices in the text's color are in the box from <paramref name="min"/> to <paramref name="max"/>.</summary>
    private static Vector2 Spread(Vector2 min, Vector2 max)
    {
        uint ink = ImGui.GetColorU32(ImGuiCol.Text);
        Vector2 low = new(float.MaxValue);
        Vector2 high = new(float.MinValue);
        ImDrawDataPtr data = ImGui.GetDrawData();
        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int at = 0; at < vertices.Size; at++)
            {
                Vector2 point = vertices[at].pos;
                if (vertices[at].col == ink && point.X >= min.X && point.X <= max.X && point.Y >= min.Y && point.Y <= max.Y)
                {
                    low = Vector2.Min(low, point);
                    high = Vector2.Max(high, point);
                }
            }
        }

        return Vector2.Max(Vector2.Zero, high - low);
    }

    /// <summary>How many of the last frame's vertices in the text's color are in each half of the box from <paramref name="min"/> to <paramref name="max"/>.</summary>
    private static (int Left, int Right, int Top, int Bottom) Ink(Vector2 min, Vector2 max)
    {
        uint ink = ImGui.GetColorU32(ImGuiCol.Text);
        Vector2 middle = (min + max) / 2f;
        (int left, int right, int top, int bottom) = (0, 0, 0, 0);
        ImDrawDataPtr data = ImGui.GetDrawData();
        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int at = 0; at < vertices.Size; at++)
            {
                Vector2 point = vertices[at].pos;
                if (vertices[at].col != ink || point.X < min.X || point.X > max.X || point.Y < min.Y || point.Y > max.Y)
                {
                    continue;
                }

                left += point.X < middle.X ? 1 : 0;
                right += point.X > middle.X ? 1 : 0;
                top += point.Y < middle.Y ? 1 : 0;
                bottom += point.Y > middle.Y ? 1 : 0;
            }
        }

        return (left, right, top, bottom);
    }

    /// <summary>
    /// A UI element's background is layers of its Node, put on from the Background group's +: a
    /// color made to show, an image starting stretched, its 9-slice taken by the engine as the editor
    /// starts it, and the image taken away with what came with it and put back by Ctrl+Z; and the
    /// border's color from the Border group's.
    /// </summary>
    [Fact]
    public void AnElementsBackgroundIsLayersOfItsNode()
    {
        const string plain = """
            {
              "abyssScene": 1,
              "ui": { "class": "Menu" },
              "assets": [],
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Px": 320.0 }, "height": { "Px": 132.0 } } } },
                { "id": 2, "name": "Title", "parent": 0, "components": { "Text": { "0": "Menu" } } }
              ]
            }
            """;
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, document: plain);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong screen = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen").Id;
        editor.Hierarchy.Reveal(screen);
        Shown(editor, gui, panels);
        Assert.Equal(["Node"], editor.Inspector.Sections.Where(section => section.Title is "Node" or "Background Color" or "Border Color" or "Image").Select(section => section.Title));
        IReadOnlyDictionary<string, string> Held(string component) => world.ChoicesIn(screen, world.ComponentByName(component)!.Value);

        void Put(string group, string layer)
        {
            (Vector2 min, Vector2 max) = InspectorPlace(gui, panels, $"add:{group}");
            ClickAt(gui, panels, (min + max) / 2f);
            (min, max) = Assert.NotNull(panels.PlaceOfInspectorItem($"layer:{group}.{layer}"));
            ClickAt(gui, panels, (min + max) / 2f);
            Shown(editor, gui, panels);
        }

        Assert.Null(panels.PlaceOfInspectorItem("remove:BackgroundColor"));
        Put("Background", "Color");
        Assert.Contains("\"alpha\":1", Held("BackgroundColor")["0"], StringComparison.Ordinal);
        (Vector2 remove, _) = Assert.NotNull(panels.PlaceOfInspectorItem("remove:BackgroundColor"));
        (Vector2 swatch, Vector2 swatchEnd) = Assert.NotNull(panels.PlaceOfInspectorItem("swatch:Color"));
        Assert.Equal(swatch.Y, remove.Y, 1);
        Assert.True(remove.X >= swatchEnd.X, "the cross after the swatch, not over it");

        ComponentId[] before = [.. world.ComponentsOf(screen).OrderBy(id => id.Value)];
        Put("Background", "Image");
        Assert.Contains(world.ComponentByName("ImageNode")!.Value, world.ComponentsOf(screen));
        Assert.Equal("\"Stretch\"", Held("ImageNode")["image_mode"]);

        (Vector2 slice, Vector2 sliceEnd) = InspectorPlace(gui, panels, "word:image_mode.Sliced");
        float stretched = Assert.NotNull(panels.PlaceOfInspectorItem("swatch:Tint")).Min.Y - slice.Y;
        ClickAt(gui, panels, (slice + sliceEnd) / 2f);
        Shown(editor, gui, panels);
        Assert.StartsWith("{\"Sliced\":", Held("ImageNode")["image_mode"], StringComparison.Ordinal);
        Assert.Contains("\"min_inset\":[8.0,8.0],\"max_inset\":[8.0,8.0]", Held("ImageNode")["image_mode"], StringComparison.Ordinal);

        // The slicer's numbers under the words, between them and the tint.
        float sliced = Assert.NotNull(panels.PlaceOfInspectorItem("swatch:Tint")).Min.Y - Assert.NotNull(panels.PlaceOfInspectorItem("word:image_mode.Sliced")).Min.Y;
        Assert.True(sliced > stretched + (2f * ImGui.GetFrameHeight()), $"insets shown: {stretched} then {sliced}");

        (Vector2 cross, Vector2 crossEnd) = InspectorPlace(gui, panels, "remove:ImageNode");
        ClickAt(gui, panels, (cross + crossEnd) / 2f);
        Shown(editor, gui, panels);
        string[] left = [.. world.ComponentsOf(screen).Except(before).Select(world.NameOf)];
        Assert.True(left.Length == 0, $"left on with the image gone: {string.Join(", ", left)}");
        Assert.Equal(before, world.ComponentsOf(screen).OrderBy(id => id.Value));
        Assert.Null(panels.PlaceOfInspectorItem("word:image_mode.Sliced"));

        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Assert.StartsWith("{\"Sliced\":", Held("ImageNode")["image_mode"], StringComparison.Ordinal);

        Put("Border", "Color");
        Assert.All(new[] { "top", "right", "bottom", "left" }, side => Assert.Contains("\"alpha\":1", Held("BorderColor")[side], StringComparison.Ordinal));
        Assert.Equal(4, editor.History.Count);
        Assert.Null(panels.PlaceOfInspectorItem("swatch:Top"));
        (Vector2 fold, Vector2 foldEnd) = InspectorPlace(gui, panels, "fold:BorderColor");
        ClickAt(gui, panels, (fold + foldEnd) / 2f);
        Shown(editor, gui, panels);
        Assert.NotNull(panels.PlaceOfInspectorItem("swatch:Top"));

        // A text's color, a component that is one color, is called Color, not by its field, 0.
        editor.Hierarchy.Reveal(Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Title").Id);
        Shown(editor, gui, panels);
        InspectorPlace(gui, panels, "swatch:Color");
        Assert.Null(panels.PlaceOfInspectorItem("swatch:0"));
    }

    /// <summary>
    /// A UI element's gradients, put on from the Background group's +, are held by the engine as
    /// Bevy's list: a stop added where the bar is clicked, dragged along it, and dragged down off it
    /// taken away; one taken away by Delete with the bar last clicked, one by the x by its color, and
    /// one lifted up off the bar; the last two kept, dragged off or by their x; the gradient made
    /// radial; another added and taken away again.
    /// </summary>
    [Fact]
    public void AnElementsGradientsAreEditedOnABar()
    {
        const string plain = """
            {
              "abyssScene": 1,
              "ui": { "class": "Menu" },
              "assets": [],
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Px": 320.0 }, "height": { "Px": 132.0 } } } }
              ]
            }
            """;
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, document: plain);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong screen = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen").Id;
        editor.Hierarchy.Reveal(screen);
        Shown(editor, gui, panels);
        JsonArray Held() => (JsonArray)JsonNode.Parse(world.ChoicesIn(screen, world.ComponentByName("BackgroundGradient")!.Value)["0"])!;
        JsonArray Stops(int gradient = 0) => (JsonArray)((JsonObject)Held()[gradient]!).First().Value!["stops"]!;
        float[] Percents() => [.. Stops().Select(stop => MathF.Round(stop!["point"]!["Percent"]!.GetValue<float>()))];

        (Vector2 min, Vector2 max) = InspectorPlace(gui, panels, "add:Background");
        ClickAt(gui, panels, (min + max) / 2f);
        (min, max) = Assert.NotNull(panels.PlaceOfInspectorItem("layer:Background.Gradient"));
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.Equal("Linear", ((JsonObject)Assert.Single(Held())!).First().Key);
        Assert.Equal(2, Stops().Count);

        // A stop added where the bar is clicked, halfway along.
        (Vector2 bar, Vector2 barEnd) = InspectorPlace(gui, panels, "gradient:BackgroundGradient.0.bar");
        ClickAt(gui, panels, new Vector2(bar.X + ((barEnd.X - bar.X) * 0.5f), (bar.Y + barEnd.Y) / 2f));
        Shown(editor, gui, panels);
        Assert.Equal([0f, 50f, 100f], Stops().Select(stop => MathF.Round(stop!["point"]!["Percent"]!.GetValue<float>())));

        // The middle one dragged a quarter of the way along, and then down off the bar.
        (Vector2 handle, Vector2 handleEnd) = InspectorPlace(gui, panels, "gradient:BackgroundGradient.0.stop.1");
        (bar, barEnd) = Assert.NotNull(panels.PlaceOfInspectorItem("gradient:BackgroundGradient.0.bar"));
        Vector2 middle = (handle + handleEnd) / 2f;
        CanvasDrag(gui, panels, middle, new Vector2(bar.X + ((barEnd.X - bar.X) * 0.25f), middle.Y));
        Shown(editor, gui, panels);
        Assert.Equal(25f, MathF.Round(Stops()[1]!["point"]!["Percent"]!.GetValue<float>()));
        (handle, handleEnd) = Assert.NotNull(panels.PlaceOfInspectorItem("gradient:BackgroundGradient.0.stop.1"));
        middle = (handle + handleEnd) / 2f;
        CanvasDrag(gui, panels, middle, middle + new Vector2(0f, 80f));
        Shown(editor, gui, panels);
        Assert.Equal(2, Stops().Count);

        // The last two kept: one dragged off stays, and the x by its color does nothing.
        (handle, handleEnd) = Assert.NotNull(panels.PlaceOfInspectorItem("gradient:BackgroundGradient.0.stop.0"));
        middle = (handle + handleEnd) / 2f;
        CanvasDrag(gui, panels, middle, middle + new Vector2(0f, 80f));
        Shown(editor, gui, panels);
        (min, max) = InspectorPlace(gui, panels, "gradient:BackgroundGradient.0.stop.remove");
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.Equal([0f, 100f], Percents());

        // One added and taken away by Delete, the bar clicked last.
        (bar, barEnd) = InspectorPlace(gui, panels, "gradient:BackgroundGradient.0.bar");
        ClickAt(gui, panels, new Vector2(bar.X + ((barEnd.X - bar.X) * 0.5f), (bar.Y + barEnd.Y) / 2f));
        Shown(editor, gui, panels);
        Assert.Equal([0f, 50f, 100f], Percents());
        Press(gui, panels, Key.Delete);
        Shown(editor, gui, panels);
        Assert.Equal([0f, 100f], Percents());

        // Another added, and the first, its handle clicked, taken away by Delete.
        ClickAt(gui, panels, new Vector2(bar.X + ((barEnd.X - bar.X) * 0.75f), (bar.Y + barEnd.Y) / 2f));
        Shown(editor, gui, panels);
        (handle, handleEnd) = Assert.NotNull(panels.PlaceOfInspectorItem("gradient:BackgroundGradient.0.stop.0"));
        ClickAt(gui, panels, (handle + handleEnd) / 2f);
        Press(gui, panels, Key.Delete);
        Shown(editor, gui, panels);
        Assert.Equal([75f, 100f], Percents());

        // Another added before them, and the last, its handle clicked, taken away by the x by its color.
        ClickAt(gui, panels, new Vector2(bar.X + ((barEnd.X - bar.X) * 0.25f), (bar.Y + barEnd.Y) / 2f));
        Shown(editor, gui, panels);
        (handle, handleEnd) = Assert.NotNull(panels.PlaceOfInspectorItem("gradient:BackgroundGradient.0.stop.2"));
        ClickAt(gui, panels, (handle + handleEnd) / 2f);
        (min, max) = Assert.NotNull(panels.PlaceOfInspectorItem("gradient:BackgroundGradient.0.stop.remove"));
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.Equal([25f, 75f], Percents());

        // Another added between them, and lifted up off the bar.
        ClickAt(gui, panels, new Vector2(bar.X + ((barEnd.X - bar.X) * 0.5f), (bar.Y + barEnd.Y) / 2f));
        Shown(editor, gui, panels);
        Assert.Equal([25f, 50f, 75f], Percents());
        (handle, handleEnd) = Assert.NotNull(panels.PlaceOfInspectorItem("gradient:BackgroundGradient.0.stop.1"));
        middle = (handle + handleEnd) / 2f;
        CanvasDrag(gui, panels, middle, middle - new Vector2(0f, 80f));
        Shown(editor, gui, panels);
        Assert.Equal([25f, 75f], Percents());

        // Made radial, its stops kept, and Delete with the kind clicked last taking none away; another
        // added and taken away again.
        ClickAt(gui, panels, new Vector2(bar.X + ((barEnd.X - bar.X) * 0.5f), (bar.Y + barEnd.Y) / 2f));
        (min, max) = InspectorPlace(gui, panels, "gradient:BackgroundGradient.0.kind.Radial");
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.Equal("Radial", ((JsonObject)Held()[0]!).First().Key);
        Press(gui, panels, Key.Delete);
        Shown(editor, gui, panels);
        Assert.Equal([25f, 50f, 75f], Percents());
        (min, max) = InspectorPlace(gui, panels, "gradient:BackgroundGradient.another");
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.Equal(2, Held().Count);
        (min, max) = InspectorPlace(gui, panels, "gradient:BackgroundGradient.1.remove");
        ClickAt(gui, panels, (min + max) / 2f);
        Shown(editor, gui, panels);
        Assert.Single(Held());

        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Assert.Equal(2, Held().Count);
    }

    /// <summary>Where something of the inspector is, scrolled to first where it is above or below what the panel shows.</summary>
    private static (Vector2 Min, Vector2 Max) InspectorPlace(GuiRuntime gui, Panels panels, string key)
    {
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfInspectorItem(key));
        for (int turn = 0; turn < 60 && (min.Y > 500f || min.Y < 60f); turn++)
        {
            Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(min.X, 300f), min.Y > 500f ? -5f : 5f), []);
            Settle(gui, panels);
            (min, max) = Assert.NotNull(panels.PlaceOfInspectorItem(key));
        }

        return (min, max);
    }

    /// <summary>An element's Aspect Ratio set in its Inspector is kept in its document's file, and read back as it is opened again.</summary>
    [Fact]
    public void AnAspectRatioSetIsKeptInTheDocument()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ChoiceViewModel Ratio()
        {
            editor.Hierarchy.Reveal(Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen").Id);
            Shown(editor, gui, panels);
            return editor.Inspector.Components.Single(component => component.Name == "Node").Choices.Single(choice => choice.Path == "aspect_ratio");
        }

        Assert.True(Ratio().SetNumber(1.5));
        Shown(editor, gui, panels);
        documents.Save(folder.Root);
        string written = File.ReadAllText(Path.Combine(folder.Root, "ui", "menu.ui"));
        documents.Close();
        Shown(editor, gui, panels);

        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        Assert.True(Ratio().Variant == "Some", written);
        Assert.Equal(1.5, Assert.Single(Ratio().Fields).Shown.Single().Value, 5);
    }

    /// <summary>
    /// What is pasted in a document with nothing picked, or beside its top element, goes under that
    /// element, as a document is shown from it.
    /// </summary>
    [Fact]
    public void WhatIsPastedInADocumentGoesUnderItsTopElement()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        EntityViewModel title = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Title");
        EntityViewModel screen = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen");

        Assert.True(editor.Hierarchy.Edits.Copy(title));
        editor.Hierarchy.Deselect();
        Assert.True(editor.Hierarchy.Edits.Paste());
        editor.Hierarchy.Reveal(screen.Id);
        Assert.True(editor.Hierarchy.Edits.Paste());
        Shown(editor, gui, panels);

        Assert.Equal(3, editor.Hierarchy.Entities.Count(row => row.Label.StartsWith("Title", StringComparison.Ordinal)));
        Assert.All(editor.Hierarchy.Entities.Where(row => row.Label.StartsWith("Title", StringComparison.Ordinal)), row => Assert.Equal(screen.Id, row.Parent));
    }

    /// <summary>
    /// A document saved is written to its file from its elements as they are, its class kept, and is
    /// unchanged after; an element renamed in it and saved is named so in the file.
    /// </summary>
    [Fact]
    public void ADocumentIsSavedWithItsClass()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);

        EntityViewModel title = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Title");
        Assert.True(editor.Hierarchy.Edits.BeginRename(title));
        editor.Hierarchy.Edits.RenameText = "Heading";
        Assert.True(editor.Hierarchy.Edits.EndRename(give: true));
        Shown(editor, gui, panels);
        Assert.True(editor.History.Unsaved);

        documents.Save(folder.Root);
        Assert.False(editor.History.Unsaved);
        JsonNode saved = JsonNode.Parse(File.ReadAllText(Path.Combine(folder.Root, "ui", "menu.ui")))!;
        Assert.Equal("Menu", saved["ui"]!["class"]!.GetValue<string>());
        Assert.Equal(["Screen", "Heading", "Play", "Label"], saved["entities"]!.AsArray().Select(entity => entity!["name"]!.GetValue<string>()));
    }

    /// <summary>
    /// An element's text is typed where the inspector shows it, given as the box is let go of, as one
    /// change Ctrl+Z takes back.
    /// </summary>
    [Fact]
    public void AnElementsTextIsTypedInTheInspector()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);

        EntityViewModel title = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Title");
        editor.Hierarchy.Reveal(title.Id);
        Shown(editor, gui, panels);
        ComponentId text = world.ComponentByName("Text")!.Value;

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("text:Text.0"))));
        Chord(gui, panels, Key.A);
        Type(gui, panels, "Options");
        Assert.Equal("\"Menu\"", world.ChoicesIn(title.Id, text)["0"]);
        Press(gui, panels, Key.Enter);
        Shown(editor, gui, panels);
        Assert.Equal("\"Options\"", world.ChoicesIn(title.Id, text)["0"]);

        editor.History.Undo.Execute();
        Assert.Equal("\"Menu\"", world.ChoicesIn(title.Id, text)["0"]);
    }

    /// <summary>
    /// A document's own inspector's edits are taken back and done again, its file written whole each
    /// time; while it is open on its own, they cannot be made, as its saving writes over the file.
    /// </summary>
    [Fact]
    public void ADocumentsInspectorEditsAreTakenBack()
    {
        using var folder = new Folders("ui/", "ui/menu.css");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder);
        string file = Path.Combine(folder.Root, "ui", "menu.ui");
        editor.Project.Rescan();
        Shown(editor, gui, panels);

        var inspector = new UiDocumentFileViewModel("assets/ui/menu.ui", "ui/menu.ui", file, folder.Home, null, _ => { }, _ => { })
        {
            Edited = change => editor.History.Record(change),
            IsOpen = () => editor.Project.OpenDocument == "ui/menu.ui",
        };
        Assert.Null(inspector.WhyNotChanged);
        Assert.Null(inspector.AddSheet("ui/menu.css"));
        Assert.Equal(["ui/menu.css"], inspector.Sheets);
        Assert.Equal("Undo ui/menu.css added to the style sheets in menu.ui", editor.History.UndoName);

        editor.History.Undo.Execute();
        Assert.Equal(MenuDocument, File.ReadAllText(file));
        editor.History.Redo.Execute();
        Assert.Contains("ui/menu.css", File.ReadAllText(file), StringComparison.Ordinal);

        documents.Open(folder.Root, "ui/menu.ui");
        Assert.NotNull(inspector.WhyNotChanged);
        Assert.NotNull(inspector.RemoveSheet(0));
        Assert.Contains("ui/menu.css", File.ReadAllText(file), StringComparison.Ordinal);
    }

    /// <summary>
    /// A click on the canvas picks what is drawn there, asking where as a share of the screen drawn;
    /// what is picked is outlined, and a click on nothing picks nothing.
    /// </summary>
    [Fact]
    public void AClickOnTheCanvasPicksWhatIsDrawnThere()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var overlay = new CanvasStandIn(new WorldOverlay(world));
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, overlay);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        EntityViewModel play = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Play");
        EntityViewModel screen = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen");

        overlay.Hits = [play.Id, screen.Id];
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOnCanvas("canvas"))));
        Assert.Equal([play.Id], editor.Hierarchy.PickedIds);
        Vector2 asked = overlay.Asked[^1];
        Assert.InRange(asked.X, 0.45f, 0.55f);
        Assert.InRange(asked.Y, 0.45f, 0.55f);

        // Outlined as it is picked, with the pointer gone from the canvas, which draws no line for
        // what the pointer is over.
        overlay.Outlined.Clear();
        Settle(gui, panels);
        Assert.Contains(play.Id, overlay.Outlined);

        overlay.Hits = [];
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOnCanvas("canvas"))));
        Assert.Empty(editor.Hierarchy.PickedIds);
    }

    private const string PlacedDocument = """
        {
          "abyssScene": 1,
          "ui": { "class": "Placed" },
          "assets": [],
          "entities": [
            { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Percent": 100.0 }, "height": { "Percent": 100.0 } } } },
            { "id": 2, "name": "Box", "parent": 0, "components": { "Node": { "position_type": "Absolute", "left": { "Px": 300.0 }, "top": { "Px": 40.0 }, "width": { "Px": 200.0 }, "height": { "Px": 100.0 } } } }
          ]
        }
        """;

    /// <summary>
    /// An element placed by its insets, dragged on the canvas, is picked and moved by them, in the
    /// document's pixels, one step of Ctrl+Z however far it went; Escape before letting go puts it
    /// back with nothing to take back, and picks nothing.
    /// </summary>
    [Fact]
    public void AnElementPlacedByItsInsetsIsDraggedOnTheCanvas()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var overlay = new CanvasStandIn(new WorldOverlay(world));
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, overlay, PlacedDocument);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong box = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Box").Id;
        ulong screen = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen").Id;
        overlay.Hits = [box, screen];
        overlay.Laid[box] = new UiCanvasLaid(box, new Vector2(200f, 100f), new Vector2(300f, 40f), new Vector2(1920f, 1080f), 1f);
        var held = new WorldOverlay(world);

        Vector2 middle = Center(Assert.NotNull(panels.PlaceOnCanvas("canvas")));
        CanvasDrag(gui, panels, middle, middle + new Vector2(40f, -20f));
        float zoom = CanvasZoom(panels);
        Assert.Equal([box], editor.Hierarchy.PickedIds);
        Assert.Equal(new UiLength(UiUnit.Px, MathF.Round(300f + (40f / zoom))), UiLength.Read(held.Choice(box, "Node", "left")?.Value));
        Assert.Equal(new UiLength(UiUnit.Px, MathF.Round(40f - (20f / zoom))), UiLength.Read(held.Choice(box, "Node", "top")?.Value));

        Assert.IsType<ManyChange>(TakenBack(editor));
        Assert.Equal(300f, UiLength.Read(held.Choice(box, "Node", "left")?.Value)?.Value);

        // Escape before letting go: as it was, nothing to take back, and no click.
        editor.Hierarchy.PickInScene([]);
        CanvasDrag(gui, panels, middle, middle + new Vector2(40f, 0f), escape: true);
        Assert.Equal(300f, UiLength.Read(held.Choice(box, "Node", "left")?.Value)?.Value);
        Assert.Equal(0, editor.History.Count);
        Assert.Equal([box], editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// The one element picked is sized by the dots round it: its right edge dragged, its width; one
    /// placed by its insets sized by its left edge too, its left going with it.
    /// </summary>
    [Fact]
    public void AnElementPickedIsSizedByItsEdges()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var overlay = new CanvasStandIn(new WorldOverlay(world));
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, overlay, PlacedDocument);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong box = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Box").Id;
        overlay.Hits = [box];
        overlay.Laid[box] = new UiCanvasLaid(box, new Vector2(200f, 100f), new Vector2(300f, 40f), new Vector2(1920f, 1080f), 1f);
        var held = new WorldOverlay(world);

        Assert.Null(panels.PlaceOnCanvas("grips"));
        editor.Hierarchy.PickInScene([box]);
        Settle(gui, panels);
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOnCanvas("grips"));
        float zoom = CanvasZoom(panels);

        var right = new Vector2(max.X, (min.Y + max.Y) / 2f);
        CanvasDrag(gui, panels, right, right + new Vector2(30f, 0f));
        Assert.Equal(new UiLength(UiUnit.Px, MathF.Round(200f + (30f / zoom))), UiLength.Read(held.Choice(box, "Node", "width")?.Value));
        Assert.Equal(300f, UiLength.Read(held.Choice(box, "Node", "left")?.Value)?.Value);
        Assert.IsType<ChoiceChange>(TakenBack(editor));

        var left = new Vector2(min.X, (min.Y + max.Y) / 2f);
        CanvasDrag(gui, panels, left, left + new Vector2(30f, 0f));
        float sized = MathF.Round(200f - (30f / zoom));
        Assert.Equal(new UiLength(UiUnit.Px, sized), UiLength.Read(held.Choice(box, "Node", "width")?.Value));
        Assert.Equal(new UiLength(UiUnit.Px, 300f + 200f - sized), UiLength.Read(held.Choice(box, "Node", "left")?.Value));
        Assert.Equal([box], editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// An element in its parent's flow, dragged on the canvas, goes where it is let go of among what
    /// is in it - after the last, last - one step of Ctrl+Z; dragged over the middle of text it goes
    /// beside it, as text holds nothing but its text.
    /// </summary>
    [Fact]
    public void AnElementInTheFlowIsCarriedOnTheCanvas()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var overlay = new CanvasStandIn(new WorldOverlay(world));
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, overlay);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong Id(string label) => Assert.Single(editor.Hierarchy.Entities, row => row.Label == label).Id;
        (ulong screen, ulong title, ulong play, ulong label) = (Id("Screen"), Id("Title"), Id("Play"), Id("Label"));
        overlay.Lay(screen, new(0f, 0f), new(1f, 1f));
        overlay.Lay(title, new(0.3f, 0.1f), new(0.7f, 0.2f));
        overlay.Lay(play, new(0.3f, 0.3f), new(0.7f, 0.4f));
        overlay.Lay(label, new(0.4f, 0.32f), new(0.6f, 0.38f));
        string[] Order() => [.. editor.Hierarchy.ChildrenOf(screen).Select(row => row.Label)];
        Assert.Equal(["Title", "Play"], Order());

        (Vector2 from, Vector2 to) = CanvasFramed(panels);
        Vector2 At(float x, float y) => from + (new Vector2(x, y) * (to - from));

        CanvasDrag(gui, panels, At(0.5f, 0.15f), At(0.5f, 0.6f));
        Shown(editor, gui, panels);
        Assert.Equal(["Play", "Title"], Order());
        Assert.Equal([title], editor.Hierarchy.PickedIds);
        Assert.IsType<MoveChange>(TakenBack(editor));
        Shown(editor, gui, panels);
        Assert.Equal(["Title", "Play"], Order());

        // A button picked is dragged by its label, which is drawn over it, as a click picks the label.
        editor.Hierarchy.PickInScene([play]);
        CanvasDrag(gui, panels, At(0.5f, 0.35f), At(0.5f, 0.05f));
        Shown(editor, gui, panels);
        Assert.Equal(["Play", "Title"], Order());
        Assert.Equal(["Label"], editor.Hierarchy.ChildrenOf(play).Select(row => row.Label));
        Assert.IsType<MoveChange>(TakenBack(editor));
        Shown(editor, gui, panels);

        // Over the middle of text, beside it: before it, on its upper half.
        CanvasDrag(gui, panels, At(0.35f, 0.35f), At(0.5f, 0.14f));
        Shown(editor, gui, panels);
        Assert.Equal(["Play", "Title"], Order());
        Assert.Empty(editor.Hierarchy.ChildrenOf(title));
    }

    /// <summary>
    /// A double click on text drawn on the canvas opens a box over it to type its text into: Enter
    /// gives it, one step of Ctrl+Z; Escape leaves it as it was; a click elsewhere gives it too.
    /// </summary>
    [Fact]
    public void TextIsTypedWhereItIsDrawn()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var overlay = new CanvasStandIn(new WorldOverlay(world));
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, overlay);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong screen = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen").Id;
        ulong title = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Title").Id;
        overlay.Lay(screen, new(0f, 0f), new(1f, 1f));
        overlay.Lay(title, new(0.3f, 0.1f), new(0.7f, 0.2f));
        var held = new WorldOverlay(world);
        (Vector2 from, Vector2 to) = CanvasFramed(panels);
        Vector2 on = from + (new Vector2(0.5f, 0.15f) * (to - from));
        Vector2 off = from + (new Vector2(0.5f, 0.8f) * (to - from));

        DoubleClickAt(gui, panels, on);
        Assert.NotNull(panels.PlaceOnCanvas("text"));
        Assert.Equal([title], editor.Hierarchy.PickedIds);
        Type(gui, panels, "Main");
        Press(gui, panels, Key.Enter);
        Assert.Null(panels.PlaceOnCanvas("text"));
        Assert.Equal("\"Main\"", held.Choice(title, "Text", "0")?.Value);
        Assert.Equal(1, editor.History.Count);

        DoubleClickAt(gui, panels, on);
        Type(gui, panels, "Lost");
        Press(gui, panels, Key.Escape);
        Assert.Null(panels.PlaceOnCanvas("text"));
        Assert.Equal("\"Main\"", held.Choice(title, "Text", "0")?.Value);
        Assert.Equal(1, editor.History.Count);

        // A click in the box is the box's, not the canvas's: it stays open.
        DoubleClickAt(gui, panels, on);
        Type(gui, panels, "Kept");
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOnCanvas("text"))));
        Assert.NotNull(panels.PlaceOnCanvas("text"));
        Click(gui, panels, off);
        Assert.Null(panels.PlaceOnCanvas("text"));
        Assert.Equal("\"Kept\"", held.Choice(title, "Text", "0")?.Value);
        Assert.Equal(2, editor.History.Count);
    }

    /// <summary>
    /// The rows of the element picked a stylesheet's rule sets are marked, and what the rules set that
    /// it holds no row for is listed after its sections, by its CSS name and its value: a click on a
    /// mark picks the rule, and where the sheet has none of it opens the sheet at its line. With
    /// several picked, or none, nothing is asked.
    /// </summary>
    [Fact]
    public void WhatAStylesheetSetsIsMarkedInTheInspector()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var overlay = new CanvasStandIn(new WorldOverlay(world));
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, overlay);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong play = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Play").Id;
        ulong title = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Title").Id;
        ComponentId node = Assert.NotNull(world.ComponentByName("Node"));
        ComponentId textColor = Assert.NotNull(world.ComponentByName("TextColor"));
        var display = new UiRule(node, "Node", "display", "display", "flex", "ui/theme.css", ".button", 3);
        var color = new UiRule(textColor, "TextColor", "0", "color", "#ff0000", "ui/theme.css", ".button:hover", 7);
        var grow = new UiRule(node, "Node", "flex_grow", "flex-grow", "1", "ui/theme.css", ".button", 3);
        var justify = new UiRule(node, "Node", "justify_content", "justify-content", "center", "ui/theme.css", ".button", 4);
        overlay.Rules = [display, color, grow, justify];

        editor.Hierarchy.PickInScene([play]);
        Shown(editor, gui, panels);
        Assert.Contains(play, overlay.RulesAsked);
        Assert.NotNull(panels.PlaceOfInspectorItem("rule:Node.display"));
        Assert.True(
            panels.PlaceOfInspectorItem("rule:Node.justify_content")!.Value.Min.Y < panels.PlaceOfInspectorItem("ruled")!.Value.Min.Y,
            "an icon row marked where it is");
        Assert.NotNull(panels.PlaceOfInspectorItem("ruled"));
        Assert.NotNull(panels.PlaceOfInspectorItem("rule:TextColor.0"));
        Assert.True(
            panels.PlaceOfInspectorItem("rule:Node.flex_grow")!.Value.Min.Y < panels.PlaceOfInspectorItem("ruled")!.Value.Min.Y,
            "a number's row marked where it is");
        Assert.True(
            panels.PlaceOfInspectorItem("ruled")!.Value.Min.Y > panels.PlaceOfInspectorItem("rule:Node.display")!.Value.Min.Y,
            "listed after the element's sections");
        Assert.Equal(
            "Set by .button:hover in ui/theme.css, line 7, to #ff0000: the rule is what is drawn. Setting it here sets it over the rule, for this element. Click to edit the rule; Ctrl+click to open the sheet at it.",
            Panels.RuleTip(color));
        Assert.StartsWith("Set by a rule of ui/theme.css, to flex", Panels.RuleTip(display with { Selector = null, Line = 0 }), StringComparison.Ordinal);

        (string File, int Line)? opened = null;
        editor.StyleSheets.OpenRequested += (file, line) => opened = (file, line);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("rule:Node.display"))));
        Assert.Equal((Path.Combine(folder.Root, "ui", "theme.css"), 3), opened);

        // Several picked: nothing asked, nothing marked.
        overlay.RulesAsked.Clear();
        editor.Hierarchy.PickInScene([title], toggle: true);
        Shown(editor, gui, panels);
        Assert.Empty(overlay.RulesAsked);
        Assert.Equal(2, editor.Hierarchy.PickedIds.Count);
        Assert.Null(panels.PlaceOfInspectorItem("ruled"));

        // A scene's entity picked: nothing asked.
        documents.Close();
        Shown(editor, gui, panels);
        editor.Hierarchy.PickInScene([Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Cube").Id]);
        Shown(editor, gui, panels);
        Assert.Empty(overlay.RulesAsked);
    }

    /// <summary>
    /// The canvas's row holds the one element picked in :hover, :focus, :active and :checked, each a
    /// button lit while it holds it, kept for the element while the document is open; with none
    /// picked, the buttons hold nothing.
    /// </summary>
    [Fact]
    public void AnElementIsHeldInAStateFromTheCanvasRow()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var overlay = new CanvasStandIn(new WorldOverlay(world));
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, overlay);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong play = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Play").Id;
        Vector2 State(string name) => Center(Assert.NotNull(panels.PlaceOnCanvas($"state:{name}")));
        foreach (string name in (string[])["hover", "focus", "active", "checked", "open", "phone"])
        {
            Assert.NotNull(panels.PlaceOnCanvas($"state:{name}"));
        }

        Click(gui, panels, State("hover"));
        Assert.Empty(overlay.Holds);

        editor.Hierarchy.PickInScene([play]);
        Settle(gui, panels);
        Click(gui, panels, State("hover"));
        Assert.Equal((play, UiStates.Hover), overlay.Holds[^1]);
        Click(gui, panels, State("checked"));
        Assert.Equal((play, UiStates.Hover | UiStates.Checked), overlay.Holds[^1]);
        Assert.Equal(UiStates.Hover | UiStates.Checked, editor.Stage!.Held[play]);
        Click(gui, panels, State("hover"));
        Click(gui, panels, State("focus"));
        Click(gui, panels, State("active"));
        Assert.Equal((play, UiStates.Checked | UiStates.Focus | UiStates.Active), overlay.Holds[^1]);
        Click(gui, panels, State("focus"));
        Click(gui, panels, State("active"));
        Click(gui, panels, State("checked"));
        Assert.Equal((play, UiStates.None), overlay.Holds[^1]);
        Assert.Empty(editor.Stage.Held);

        // The document as on a phone is held on its top, whatever is picked; .open on what is.
        ulong screen = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen").Id;
        Click(gui, panels, State("phone"));
        Assert.Equal((screen, UiStates.Phone), overlay.Holds[^1]);
        Click(gui, panels, State("open"));
        Assert.Equal((play, UiStates.Open), overlay.Holds[^1]);
        Assert.Equal(UiStates.Phone, editor.Stage.Held[screen]);
        Click(gui, panels, State("open"));
        Click(gui, panels, State("phone"));
        Assert.Equal((screen, UiStates.None), overlay.Holds[^1]);
        Assert.Empty(editor.Stage.Held);

        // With nothing picked, the phone is still the top's to hold.
        editor.Hierarchy.PickInScene([]);
        Settle(gui, panels);
        Click(gui, panels, State("phone"));
        Assert.Equal((screen, UiStates.Phone), overlay.Holds[^1]);
    }

    /// <summary>
    /// A dropdown's inspector lists its Picked from its own options, by their words, the one picked
    /// shown; one picked from the list is written, one step of Ctrl+Z, and Opens names its places.
    /// </summary>
    [Fact]
    public void ADropdownPicksFromItsOwnOptionsInTheInspector()
    {
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        Assert.True(editor.Hierarchy.Edits.Create(UiControls.Dropdown, null));
        Shown(editor, gui, panels);
        ulong dropdown = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Dropdown").Id;
        editor.Hierarchy.Reveal(dropdown);
        Shown(editor, gui, panels);

        InspectorSection section = Assert.Single(editor.Inspector.Sections, found => found.Title == "UI Dropdown");
        PickedRow picked = Assert.IsType<PickedRow>(section.Rows![0]);
        Assert.Equal(["Option A", "Option B", "Option C"], picked.Options);
        Assert.Equal("Option A", picked.Shown);
        Assert.Equal("Under the Field", Assert.IsType<ChoiceRow>(section.Rows[1]).NameOf("UnderTheField"));

        // Far down the inspector, under the element's other sections: scrolled to.
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfInspectorItem("picked"));
        for (int turn = 0; turn < 60 && min.Y > 500f; turn++)
        {
            Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(min.X, 300f), -5f), []);
            Settle(gui, panels);
            (min, max) = Assert.NotNull(panels.PlaceOfInspectorItem("picked"));
        }

        Click(gui, panels, Center((min, max)));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("picked:2"))));
        Shown(editor, gui, panels);
        Assert.Equal(2, picked.Picked);
        Assert.Equal("Option C", picked.Shown);

        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Assert.Equal("Option A", picked.Shown);
    }

    /// <summary>
    /// A material file dragged from the Project panel onto the canvas draws what is drawn on top
    /// there with it, one step of Ctrl+Z, and the document saved keeps it, as the file it is; its
    /// section's slot then names it, and lists the project's materials running a UI shader alone.
    /// </summary>
    [Fact]
    public void AMaterialDroppedOnTheCanvasDrawsWhatIsThere()
    {
        using var folder = new Folders("ui/", "fill.mat", "red.mat");
        Directory.CreateDirectory(Path.Combine(folder.Home, "shaders"));
        File.WriteAllText(Path.Combine(folder.Home, "shaders", "fill.wgsl"), Abyss.Editor.ViewModels.ShaderTemplates.Ui);
        File.WriteAllText(Path.Combine(folder.Root, "fill.mat"), """{ "abyssMaterial": 1, "shader": "shaders/fill.wgsl" }""");
        File.WriteAllText(Path.Combine(folder.Root, "red.mat"), """{ "abyssMaterial": 1, "shader": "standard" }""");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var overlay = new CanvasStandIn(new WorldOverlay(world));
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, overlay);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong play = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Play").Id;
        overlay.Hits = [play];

        DragTo(gui, panels, Middle(panels, "assets/fill.mat"), Center(Assert.NotNull(panels.PlaceOnCanvas("canvas"))));
        Assert.Equal(world.LoadMaterial("fill.mat"), world.MaterialOf(play));
        Assert.Equal(1, editor.History.Count);

        documents.Save(folder.Root);
        JsonNode saved = JsonNode.Parse(File.ReadAllText(Path.Combine(folder.Root, "ui", "menu.ui")))!;
        JsonNode drawn = saved["entities"]!.AsArray().Single(entity => entity!["name"]!.GetValue<string>() == "Play")!;
        Assert.Equal("fill.mat", drawn["components"]!["MaterialNode<ShaderMaterial>"]!["material"]!["material"]!.GetValue<string>());

        editor.Hierarchy.PickInScene([play]);
        Shown(editor, gui, panels);

        // The Material section is a button's last, below the inspector's edge: scrolled to.
        (Vector2 Min, Vector2 Max) button = Assert.NotNull(panels.PlaceOfSection("Button"));
        for (int turn = 0; turn < 80 && Assert.NotNull(panels.PlaceOfMaterialItem("ui-material-slot:pick")).Max.Y > Height - 80f; turn++)
        {
            gui.BeginFrame(1f / 60f, Width, Height, GuiInputProbe.Scrolled(GuiInputProbe.At(button.Min.X + 8f, button.Max.Y + 8f), -2f));
            panels.Draw(false);
            gui.EndFrame();
            Settle(gui, panels);
        }

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("ui-material-slot:pick"))));
        Assert.NotNull(panels.PlaceOfMaterialItem("ui-material-slot:fill.mat"));
        Assert.Null(panels.PlaceOfMaterialItem("ui-material-slot:red.mat"));
    }

    /// <summary>
    /// A document's element animated in the Animation window: Create gives the top element a clip,
    /// and the canvas shows it at the playhead; the row has Record, which lights the ruler, and Add
    /// Property, which lists the elements the Animator moves and each one's values, a value picked
    /// put on the clip as curves named by its element.
    /// </summary>
    [Fact]
    public void ADocumentsElementIsAnimatedInTheAnimationWindow()
    {
        using var folder = new Folders("ui/");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong screen = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Screen").Id;
        editor.Hierarchy.PickInScene([screen]);
        panels.Show(Panels.AnimationPanel);
        Shown(editor, gui, panels);
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.True(window.IsElement);

        // Made in the folder the Project panel has open: the document's, which it was opened from.
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/ui")!);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("create"))));
        for (int capture = 0; capture < 4; capture++)
        {
            Shown(editor, gui, panels);
        }

        Assert.Equal("ui/Screen.anim", window.Clip?.Path);
        Assert.True(window.HasAnimator);
        Assert.True(window.Previewing, "the canvas shows the clip at the playhead");

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("record"))));
        Assert.True(window.Recording);
        Settle(gui, panels);

        // The list the Pick buttons open: its search has the keyboard, and narrows it to what is typed.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("add-property"))));
        Assert.NotNull(panels.PlaceOfInspectorItem("add-property:search"));
        Type(gui, panels, "text color");
        Assert.Null(panels.PlaceOfInspectorItem("add-property:Title|BackgroundColor|Background Color"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("add-property:Title|TextColor|Text Color"))));
        Assert.Null(panels.PlaceOfInspectorItem("add-property:search"));
        Shown(editor, gui, panels);
        Assert.Equal(["TextColor.r", "TextColor.g", "TextColor.b", "TextColor.a"], window.Document!.Curves.Select(curve => curve.Field));
        Assert.All(window.Document.Curves, curve => Assert.Equal("Title", curve.Path));
        Assert.NotNull(panels.PlaceOfAnimationItem("name:prop:Title:Text Color"));

        // Title picked, the Animator above it still shown; its text faded out half a second in, keyed
        // there, the document as it was. (The canvas showing it so is the engine's, proven there: a
        // world with no renderer lays no copy out.)
        ulong title = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Title").Id;
        editor.Hierarchy.PickInScene([title]);
        Shown(editor, gui, panels);
        Assert.Equal(screen, window.Entity);
        window.SeekFrame(0.5f);
        ComponentId text = world.ComponentByName("TextColor")!.Value;
        string before = world.ChoicesIn(title, text)["0"];
        editor.Do(new ChoiceChange(title, text, "0", before, """{"Srgba":{"red":1.0,"green":1.0,"blue":1.0,"alpha":0.0}}""", "fade"));
        for (int capture = 0; capture < 4; capture++)
        {
            Shown(editor, gui, panels);
        }

        Assert.Equal([new CurveKey(0f, 1f), new CurveKey(0.5f, 0f)], window.Document!.Curves.Single(curve => curve.Field == "TextColor.a").Keys);
        Assert.Equal(before, world.ChoicesIn(title, text)["0"]);
    }

    /// <summary>
    /// Presses the left button on the canvas at <paramref name="from"/>, moves to <paramref name="to"/>
    /// in eight steps - pressing Escape halfway, if asked - and lets go.
    /// </summary>
    private static void CanvasDrag(GuiRuntime gui, Panels panels, Vector2 from, Vector2 to, bool escape = false)
    {
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(from.X, from.Y));
        }

        Frame(gui, panels, GuiInputProbe.At(from.X, from.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (int step = 1; step <= 8; step++)
        {
            Vector2 at = Vector2.Lerp(from, to, step / 8f);
            KeyEvent[] keys = escape && step == 4 ? [new KeyEvent(Key.Escape, true)] : escape && step == 5 ? [new KeyEvent(Key.Escape, false)] : [];
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), keys);
        }

        Frame(gui, panels, GuiInputProbe.At(to.X, to.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
    }

    /// <summary>Double-clicks the canvas at a point, after a rest that no earlier click counts across.</summary>
    private static void DoubleClickAt(GuiRuntime gui, Panels panels, Vector2 at)
    {
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y));
        }

        for (int click = 0; click < 2; click++)
        {
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        }

        Settle(gui, panels);
    }

    /// <summary>How far the canvas, framed, is zoomed: the panel's pixels to one of the screen's 1920 by 1080.</summary>
    private static float CanvasZoom(Panels panels)
    {
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOnCanvas("canvas"));
        Vector2 size = max - min;
        return MathF.Min((size.X - 48f) / 1920f, (size.Y - 48f) / 1080f);
    }

    /// <summary>Where the screen is drawn on the canvas, framed: its top left corner and its bottom right.</summary>
    private static (Vector2 From, Vector2 To) CanvasFramed(Panels panels)
    {
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOnCanvas("canvas"));
        Vector2 middle = (min + max) / 2f;
        Vector2 half = new Vector2(1920f, 1080f) * CanvasZoom(panels) / 2f;
        return (middle - half, middle + half);
    }

    /// <summary>A world's overlay, with a canvas whose clicks find what a test says, or the elements it lays out.</summary>
    /// <summary>
    /// What the Inspector sets on an element where a rule of its sheets sets it is set over the rule,
    /// as an inline style is, in the one change the value is; a rule the element sets over is marked
    /// by a ring, whose menu reverts it to the rule; and a background's color put on where a rule
    /// colors it is set over the rule, and its x, making it clear, gives the rule back.
    /// </summary>
    [Fact]
    public void WhatTheInspectorSetsWhereARuleSetsItIsSetOverTheRule()
    {
        const string document = """
            {
              "abyssScene": 1,
              "ui": { "class": "Menu" },
              "assets": [],
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Percent": 100.0 } } } },
                { "id": 2, "name": "Play", "parent": 0, "components": { "Node": {}, "UiInline": { "0": "width" } } }
              ]
            }
            """;
        using var folder = new Folders("ui/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var overlay = new CanvasStandIn(new WorldOverlay(world));
        (EditorViewModel editor, Panels panels, Documents documents) = Staging(world, gui, folder, overlay, document);
        documents.Open(folder.Root, "ui/menu.ui");
        Shown(editor, gui, panels);
        ulong play = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "Play").Id;
        ComponentId node = Assert.NotNull(world.ComponentByName("Node"));
        ComponentId background = Assert.NotNull(world.ComponentByName("BackgroundColor"));
        ComponentId inline = Assert.NotNull(world.ComponentByName("UiInline"));
        string Inline() => world.ChoicesIn(play, inline)["0"];
        var width = new UiRule(node, "Node", "width", "width", "50px", "ui/theme.css", ".button", 3, Overridden: true);
        var height = new UiRule(node, "Node", "height", "height", "20px", "ui/theme.css", ".button", 3);
        var color = new UiRule(background, "BackgroundColor", "0", "background-color", "#ff0000", "ui/theme.css", ".button", 3);
        overlay.Rules = [width, height, color];
        editor.Hierarchy.PickInScene([play]);
        Shown(editor, gui, panels);
        Assert.DoesNotContain(editor.Inspector.Sections, section => section.Title is "UiInline" or "Ui Inline");
        ChoiceViewModel Choice(string path) => editor.Inspector.Components.Single(each => each.Name == "Node").Choices.Single(choice => choice.Path == path);
        LayerRow Layer(string code) => editor.Inspector.Sections.Single(section => section.Title == "Node").Rows!.OfType<LayerRow>().Single(layer => layer.Code == code);

        // Set over its rule already: a ring, whose menu gives the rule back.
        Assert.StartsWith("Set on this element over .button in ui/theme.css", Panels.RuleTip(width), StringComparison.Ordinal);
        (Vector2 ring, Vector2 ringEnd) = InspectorPlace(gui, panels, "rule:Node.width");
        ClickAt(gui, panels, (ring + ringEnd) / 2f);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("overridden:revert"))));
        Shown(editor, gui, panels);
        Assert.Equal("\"\"", Inline());
        Assert.Equal(1, editor.History.Count);

        // Set where a rule sets it: over the rule, in the one change.
        Assert.True(Choice("height").SetNumber(30));
        Shown(editor, gui, panels);
        Assert.Equal("\"height\"", Inline());
        Assert.Equal(2, editor.History.Count);
        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Assert.Equal("\"\"", Inline());
        Assert.Equal("\"Auto\"", world.ChoicesIn(play, node)["height"]);

        // Set twice before the world says so: set over the rule once, so the second taken back
        // leaves the first set over it.
        Assert.True(Choice("height").SetNumber(30));
        Assert.True(Choice("height").SetNumber(31));
        Shown(editor, gui, panels);
        Assert.Equal("\"height\"", Inline());
        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Assert.Equal("\"height\"", Inline());
        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Assert.Equal("\"\"", Inline());

        // A number under a struct's name, set where a rule sets it.
        overlay.Rules = [width, height, color, new UiRule(node, "Node", "overflow_clip_margin.margin", "overflow-clip-margin", "2px", "ui/theme.css", ".button", 3)];
        editor.Inspector.Components.Single(each => each.Name == "Node").Fields.Single(field => field.Name == "overflow_clip_margin").Shown.Single().Value = 4;
        Shown(editor, gui, panels);
        Assert.Equal("\"overflow-clip-margin\"", Inline());
        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        overlay.Rules = [width, height, color];

        // A background's color put on, over the rule; its x gives the rule back.
        Layer("BackgroundColor").Add();
        Shown(editor, gui, panels);
        Assert.Equal("\"background-color\"", Inline());
        overlay.Rules = [width, height, color with { Overridden = true }];
        Layer("BackgroundColor").Remove();
        Shown(editor, gui, panels);
        Assert.Equal("\"\"", Inline());
    }

    private sealed class CanvasStandIn(WorldOverlay inner) : ISceneOverlay
    {
        private readonly List<(ulong Id, Vector2 Min, Vector2 Max)> _boxes = [];

        /// <summary>What a click finds, the one on top first, while no element is laid out.</summary>
        public IReadOnlyList<ulong> Hits { get; set; } = [];

        /// <summary>How each element is laid out, its copy the element itself.</summary>
        public Dictionary<ulong, UiCanvasLaid> Laid { get; } = [];

        /// <summary>The rules setting whatever element is asked about.</summary>
        public IReadOnlyList<UiRule> Rules { get; set; } = [];

        /// <summary>Every element whose rules were asked for.</summary>
        public List<ulong> RulesAsked { get; } = [];

        /// <summary>Each element held in states, in order, and the states.</summary>
        public List<(ulong Element, UiStates States)> Holds { get; } = [];

        public IReadOnlyList<UiRule> CanvasRules(ulong element)
        {
            RulesAsked.Add(element);
            return Rules;
        }

        public void CanvasHold(ulong element, UiStates states) => Holds.Add((element, states));

        /// <summary>The rules applying on the canvas, as the engine would say them.</summary>
        public IReadOnlyList<UiMatch> Matches { get; set; } = [];

        /// <summary>What each element is named by, by its id.</summary>
        public Dictionary<ulong, UiNamed> Names { get; } = [];

        public IReadOnlyList<UiMatch> CanvasMatched() => Matches;

        public UiNamed? CanvasNamed(ulong element) => Names.GetValueOrDefault(element);

        /// <summary>Lays an element out over a box of the canvas, on top of what is laid out already.</summary>
        public void Lay(ulong element, Vector2 min, Vector2 max)
        {
            _boxes.Add((element, min, max));
            Laid[element] = new UiCanvasLaid(element, (max - min) * new Vector2(1920f, 1080f), default, new Vector2(1920f, 1080f), 1f);
        }

        /// <summary>Every point asked about, as a share of the canvas.</summary>
        public List<Vector2> Asked { get; } = [];

        /// <summary>Every element whose corners were asked for, to draw round it.</summary>
        public HashSet<ulong> Outlined { get; } = [];

        public IReadOnlyList<SceneMarker> Markers() => inner.Markers();

        public ReadOnlySpan<OutlineEdge> Outline(IReadOnlyList<ulong> picked, Lens lens) => inner.Outline(picked, lens);

        public IReadOnlyList<HandlePlacement> Placements(IReadOnlyList<ulong> picked) => inner.Placements(picked);

        public void Place(IReadOnlyList<Placed> moves) => inner.Place(moves);

        public FieldEdit? Field(ulong entity, string component, string field) => inner.Field(entity, component, field);

        public (ComponentId Component, string Value)? Choice(ulong entity, string component) => inner.Choice(entity, component);

        public ReadOnlySpan<GizmoSegment> GameGizmos(IReadOnlyList<ulong> picked) => inner.GameGizmos(picked);

        public SceneDraw Draw(SceneDraw wanted) => inner.Draw(wanted);

        public (ComponentId Component, string Value)? Choice(ulong entity, string component, string path) => inner.Choice(entity, component, path);

        public UiCanvasLaid? CanvasLaid(ulong element) => Laid.TryGetValue(element, out UiCanvasLaid laid) ? laid : null;

        public IReadOnlyList<ulong> CanvasPick(Vector2 at)
        {
            Asked.Add(at);
            return _boxes.Count == 0
                ? Hits
                : [.. Enumerable.Reverse(_boxes).Where(each => at.X >= each.Min.X && at.X <= each.Max.X && at.Y >= each.Min.Y && at.Y <= each.Max.Y).Select(each => each.Id)];
        }

        public Vector2[]? CanvasCorners(ulong element)
        {
            Outlined.Add(element);
            if (_boxes.Count == 0)
            {
                return [new(0.25f, 0.25f), new(0.75f, 0.25f), new(0.75f, 0.75f), new(0.25f, 0.75f)];
            }

            int at = _boxes.FindIndex(each => each.Id == element);
            return at < 0 ? null : [_boxes[at].Min, new(_boxes[at].Max.X, _boxes[at].Min.Y), _boxes[at].Max, new(_boxes[at].Min.X, _boxes[at].Max.Y)];
        }
    }
}
