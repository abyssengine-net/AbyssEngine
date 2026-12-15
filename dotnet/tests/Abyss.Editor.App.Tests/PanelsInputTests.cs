using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Input in the editor: Project Settings' Input page, and the Game panel holding the keyboard while the game plays.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// Project Settings' Input page lists the game's maps, the picked map's actions with their
    /// bindings under each and a composite's parts under it: + adds a map, a map's On at Start is
    /// ticked, an action renamed as its name is let go of and Ctrl+Z puts it back - each written to
    /// <c>settings/input.json</c> - and a binding's path opens Listen, which a click on the path stops.
    /// </summary>
    [Fact]
    public void ProjectSettingsEditsTheGamesInputActions()
    {
        using var folder = new Folders("hero.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        var panels = new Panels(editor);
        Settle(gui, panels);

        OnEdit(gui, panels, "Edit/Project Settings...");
        Click(gui, panels, Middle(panels.SettingsPlaces["category:Input"]));
        Assert.Contains("input-map:Player", panels.SettingsPlaces.Keys);
        Assert.Contains("input-map:UI", panels.SettingsPlaces.Keys);
        Assert.Contains("input-action:Jump", panels.SettingsPlaces.Keys);
        Assert.Contains("input-binding:Jump:1", panels.SettingsPlaces.Keys);
        Assert.Contains("input-part:Move:0:up", panels.SettingsPlaces.Keys);
        Assert.DoesNotContain("input-action:Submit", panels.SettingsPlaces.Keys);

        Click(gui, panels, Middle(panels.SettingsPlaces["input-add-map"]));
        Assert.Equal(["Player", "UI", "New Map"], InputActions.Read(folder.Home).Maps.Select(map => map.Name));

        Click(gui, panels, Middle(panels.SettingsPlaces["input-map:UI"]));
        Assert.Contains("input-action:Submit", panels.SettingsPlaces.Keys);
        Assert.Contains("input-priority", panels.SettingsPlaces.Keys);
        Click(gui, panels, Middle(panels.SettingsPlaces["input-on-at-start"]));
        Assert.True(InputActions.Read(folder.Home).Map("UI")!.Enabled);

        // Renamed as the name is let go of, and put back by Ctrl+Z.
        Click(gui, panels, Middle(panels.SettingsPlaces["input-map:Player"]));
        Click(gui, panels, Middle(panels.SettingsPlaces["input-action:Jump"]));
        Assert.Contains("input-type", panels.SettingsPlaces.Keys);
        Click(gui, panels, Middle(panels.SettingsPlaces["input-name"]));
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
        Type(gui, panels, "Leap");
        Assert.NotNull(InputActions.Read(folder.Home).Find("Jump"));
        Press(gui, panels, Key.Enter);
        Assert.NotNull(InputActions.Read(folder.Home).Find("Leap"));
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.Z);
        Assert.NotNull(InputActions.Read(folder.Home).Find("Jump"));

        // A binding's path: Listen, stopped by a click on the path.
        Click(gui, panels, Middle(panels.SettingsPlaces["input-binding:Jump:0"]));
        Assert.Contains("input-deadzone", panels.SettingsPlaces.Keys);
        Click(gui, panels, Middle(panels.SettingsPlaces["input-path"]));
        Click(gui, panels, Middle(panels.SettingsPlaces["input-listen"]));
        Assert.True(editor.Input.Listening);
        Press(gui, panels, Key.E);
        Assert.Equal(SceneTool.Move, editor.Scene.Handles.Tool);
        Click(gui, panels, Middle(panels.SettingsPlaces["input-path"]));
        Assert.False(editor.Input.Listening);

        // A binding added from an action's menu listens, and Delete pressed for it is what it hears.
        RightClick(gui, panels, Middle(panels.SettingsPlaces["input-action:Jump"]));
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.SettingsPlaces["input-add-binding-item"]));
        Assert.True(editor.Input.Listening);
        Assert.Equal(3, InputActions.Read(folder.Home).Find("Jump")!.Bindings.Count);
        (_, Vector2 bottom) = panels.SettingsPlaces["input-actions"];
        Click(gui, panels, new Vector2(bottom.X - 20f, bottom.Y - 8f));
        Assert.True(editor.Input.Listening, "a click on the column's empty space goes on listening");
        Press(gui, panels, Key.Delete);
        Assert.Equal(3, InputActions.Read(folder.Home).Find("Jump")!.Bindings.Count);
        Click(gui, panels, Middle(panels.SettingsPlaces["input-path"]));

        // What the players bound while the game played here, forgotten from the button at the top.
        string bound = Path.Combine(Preferences.InProject(folder.Home), Preferences.InputBindingsName + ".json");
        Click(gui, panels, Middle(panels.SettingsPlaces["input-forget"]));
        Assert.False(File.Exists(bound));
        Directory.CreateDirectory(Path.GetDirectoryName(bound)!);
        File.WriteAllText(bound, "{}");
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.SettingsPlaces["input-forget"]));
        Assert.False(File.Exists(bound));
        Assert.Equal("The players' bindings are forgotten: each has the game's again.", editor.Input.Said);
    }

    /// <summary>
    /// A field naming an input action is a list of the game's actions by their paths under None: one
    /// the game has not is Missing, and picking another puts its identity in the field.
    /// </summary>
    [Fact]
    public void AFieldNamingAnActionIsPickedFromTheGamesActions()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        editor.Input.Open(folder.Home);
        var panels = new Panels(editor);
        Settle(gui, panels);

        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        ComponentSnapshot Control(ulong action) => new(
            new ComponentId(9),
            "LookControl",
            16,
            true,
            true,
            [new FieldSnapshot("smoothing", 0, FieldKind.F32, [0]), new FieldSnapshot("lookAction", 8, FieldKind.U64, [FieldValue.Whole(action)])],
            Hints: [new FieldHint("lookAction") { Action = true }]);
        editor.Apply(new InspectionSnapshot(2, 2, tree.Count, 0, tree, [Control(7)], null));
        Settle(gui, panels);

        FieldViewModel look = editor.Inspector.Components.Single(each => each.Name == "LookControl").Fields.Single(field => field.Name == "lookAction");
        Assert.Equal(7UL, look.Action);
        Assert.NotNull(panels.PlaceOfInspectorItem("action"));

        List<Change> changes = Changes(editor);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("action"))));
        Assert.NotNull(panels.PlaceOfInspectorItem("action:None"));
        Assert.NotNull(panels.PlaceOfInspectorItem("action:UI/Navigate"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("action:Player/Look"))));
        FieldChange change = Assert.IsType<FieldChange>(Assert.Single(changes));
        ulong id = editor.Input.Actions.Find("Player/Look")!.Id;
        Assert.Equal((8, id), (change.After.Offset, change.After.Value.ToUInt64()));
        Assert.Equal(id, look.Action);
    }

    /// <summary>
    /// Play gives the Game panel the keyboard: W, E and R are the game's then, Escape lets a cursor
    /// the game holds go and a click into the picture takes it again; with the Scene panel in front,
    /// the keys are the editor's once more.
    /// </summary>
    [Fact]
    public void TheGamePanelHasTheKeyboardWhileTheGamePlays()
    {
        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        Settle(gui, panels);
        SceneHandles handles = editor.Scene.Handles;
        Assert.False(panels.GameFocused);

        world.SetPaintTexture(Panels.GameTexture, 1, 1, [255, 255, 255, 255]);
        panels.GameCameras = 1;
        panels.GameShown = true;
        editor.Play.Report(PlayState.Playing);
        Settle(gui, panels);
        Assert.True(panels.GameFocused, "Play gives the Game panel the focus");
        (_, float x, float y, float wide, float tall) = Assert.NotNull(panels.GamePicture);
        (Vector2 from, Vector2 to, _) = Assert.NotNull(PaintedImage((nint)Panels.GameTexture));
        Assert.Equal((from.X, from.Y, to.X - from.X, to.Y - from.Y), (x, y, wide, tall));

        Press(gui, panels, Key.E);
        Assert.Equal(SceneTool.Move, handles.Tool);

        Press(gui, panels, Key.Escape);
        Assert.True(panels.CursorLetGo);
        editor.Play.Report(PlayState.Editing);
        Settle(gui, panels);
        editor.Play.Report(PlayState.Playing);
        Settle(gui, panels);
        Assert.False(panels.CursorLetGo, "Play again holds it where the game asks");
        Press(gui, panels, Key.Escape);
        Assert.True(panels.CursorLetGo);
        Click(gui, panels, new Vector2(x + (wide / 2f), y + (tall / 2f)));
        Assert.False(panels.CursorLetGo);
        Frame(gui, panels, GuiInputProbe.At(x + (wide / 2f), y + (tall / 2f)));
        Assert.True(panels.GameHovered);

        // Another panel clicked, the Game panel still in front: the keyboard is the editor's.
        (Vector2 corner, Vector2 size) = Assert.NotNull(panels.PlaceOf(Panels.Inspector));
        Click(gui, panels, corner + (size / 2f));
        Assert.False(panels.GameFocused);
        Assert.NotNull(panels.GamePicture);
        Press(gui, panels, Key.R);
        Assert.Equal(SceneTool.Scale, handles.Tool);
        Click(gui, panels, new Vector2(x + (wide / 2f), y + (tall / 2f)));
        Assert.True(panels.GameFocused, "a click into it gives it back");

        panels.Show(Panels.Viewport);
        Settle(gui, panels);
        Assert.False(panels.GameFocused);
        Assert.Null(panels.GamePicture);
        Press(gui, panels, Key.E);
        Assert.Equal(SceneTool.Rotate, handles.Tool);

        editor.Play.Report(PlayState.Editing);
    }
}
