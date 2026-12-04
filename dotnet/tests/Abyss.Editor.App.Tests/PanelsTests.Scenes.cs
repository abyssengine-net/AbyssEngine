using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// Scenes: each headed in the Hierarchy and saved from its menu, File > New Scene's templates, a
/// changed scene starred and asked about, one loading, and prefabs teal.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The hierarchy heads each scene with a band, its film-slate and its name, and the entities in
    /// no scene last with the infinity sign; a click on a band folds it. Its menu button, and a right-click
    /// on it, open what can be done with the scene: Save Scene is the File menu's, for the scene
    /// that is open and no other, and Show in Project picks its file there.
    /// </summary>
    [Fact]
    public void TheHierarchyHeadsEachSceneAndItsMenuSavesTheOpenOne()
    {
        using var folder = new Folders("scenes/orbit.scene");
        string file = Path.Combine(folder.Root, "scenes", "orbit.scene");

        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var orbit = new SceneId(100);
        var moons = new SceneId(200);
        var editor = new EditorViewModel(new Nowhere()) { OpenScene = orbit };
        editor.Project.Scan(folder.Root);
        EntitySnapshot[] entities =
        [
            new(2, 2, 0, "Main Camera", Scene: orbit),
            new(3, 3, 0, "Moon", Scene: moons),
            new(4, 4, 0, "Comet"),
        ];

        editor.Apply(new InspectionSnapshot(1, 0, entities.Length + 2, 0, entities, [], null)
        {
            Scenes = [new(orbit, "orbit", file), new(moons, "moons", string.Empty)],
        });

        var panels = new Panels(editor);
        Settle(gui, panels);

        Assert.NotNull(panels.PlaceOfHierarchyItem("heading:orbit"));
        Assert.NotNull(panels.PlaceOfHierarchyItem("heading:moons"));
        Assert.NotNull(panels.PlaceOfHierarchyItem($"heading:{HierarchyViewModel.OutsideScenes}"));
        Assert.Equal(2, Drawings(Icons.FilmSlate).Count);
        Assert.Single(Drawings(Icons.Infinity));
        Assert.True(Middle(panels, 2).Y > Band(panels, "orbit").Y, "the scene's entity under its heading");

        // A click on the band folds it, and another opens it.
        Click(gui, panels, Band(panels, "orbit"));
        Assert.False(editor.Hierarchy.Headings[0].IsExpanded);
        Assert.Equal(["Moon", "Comet"], editor.Hierarchy.Entities.Select(row => row.Label));
        Click(gui, panels, Band(panels, "orbit"));
        Assert.True(editor.Hierarchy.Headings[0].IsExpanded);

        // Its menu button opens the menu, and Save Scene asks the File menu's question.
        Assert.True(panels.IconButtons.TryGetValue("scene-menu-orbit", out (string Icon, Vector2 Min, Vector2 Max) menu));
        Assert.Equal(Icons.DotsThreeVertical, menu.Icon);
        Click(gui, panels, (menu.Min + menu.Max) / 2f);
        Assert.Equal(Panels.Request.SaveScene, ClickFor(gui, panels, Middle(panels.PlaceOfHierarchyItem("Save Scene"))));

        // A right-click on the band opens it too, and Show in Project opens the folder its file is in
        // and picks it.
        RightClick(gui, panels, Band(panels, "orbit"));
        Click(gui, panels, Middle(panels.PlaceOfHierarchyItem("Show in Project")));
        Assert.Equal("assets/scenes/orbit.scene", editor.Project.Picked?.Path);

        // Another scene's is grayed: what the editor saves is the scene that is open.
        RightClick(gui, panels, Band(panels, "moons"));
        Assert.Equal(Panels.Request.None, ClickFor(gui, panels, Middle(panels.PlaceOfHierarchyItem("Save Scene"))));
    }

    /// <summary>
    /// File > New Scene and Ctrl+N ask for the New Scene window, which lists Basic and Empty, Basic
    /// picked: a click picks a row and Create makes a scene from it, Down and Enter make one from the
    /// row below, a double-click on a row makes one from it, and Cancel and Escape make none.
    /// </summary>
    [Fact]
    public void FileNewSceneAsksWhichTemplate()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Nowhere());
        List<string> made = [];
        editor.Questions.MakeScene = template => made.Add(template.Name);
        var panels = new Panels(editor);
        Settle(gui, panels);

        Click(gui, panels, Middle(panels.PlaceOfMenuItem("File")));
        Assert.Equal(Panels.Request.NewScene, ClickFor(gui, panels, Middle(panels.PlaceOfMenuItem("File/New Scene..."))));
        Settle(gui, panels);

        KeyEvent[] chord = [new(GuiInputProbe.Shortcut, true), new(Key.N, true), new(Key.N, false), new(GuiInputProbe.Shortcut, false)];
        gui.BeginFrame(1f / 60f, Width, Height, default, default, chord);
        Assert.Equal(Panels.Request.NewScene, panels.Draw(false));
        gui.EndFrame();
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfNewScene("create"));

        // What the editor does with either: the window, Basic picked.
        Assert.True(editor.Questions.AskNewScene());
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfNewScene("template:Basic"));
        Assert.Same(SceneTemplate.Basic, editor.Questions.NewSceneChoice?.Picked);
        (Vector2 basic, Vector2 _) = Assert.NotNull(panels.PlaceOfNewScene("template:Basic"));
        (Vector2 twoD, Vector2 _) = Assert.NotNull(panels.PlaceOfNewScene("template:2D"));
        (Vector2 empty, Vector2 _) = Assert.NotNull(panels.PlaceOfNewScene("template:Empty"));
        Assert.True(twoD.Y > basic.Y && empty.Y > twoD.Y, "2D is listed below Basic, and Empty below it");

        Click(gui, panels, Middle(panels.PlaceOfNewScene("template:Empty")));
        Assert.Same(SceneTemplate.Empty, editor.Questions.NewSceneChoice?.Picked);
        Assert.Empty(made);
        Click(gui, panels, Middle(panels.PlaceOfNewScene("create")));
        Assert.Equal(["Empty"], made);
        Assert.Null(editor.Questions.NewSceneChoice);
        Assert.Null(panels.PlaceOfNewScene("create"));

        editor.Questions.AskNewScene();
        Settle(gui, panels);
        Press(gui, panels, Key.ArrowDown);
        Press(gui, panels, Key.Enter);
        Assert.Equal(["Empty", "2D"], made);

        editor.Questions.AskNewScene();
        Settle(gui, panels);
        Vector2 at = Middle(panels.PlaceOfNewScene("template:Basic"));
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
        Assert.Equal(["Empty", "2D", "Basic"], made);

        editor.Questions.AskNewScene();
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.PlaceOfNewScene("cancel")));
        Assert.Null(editor.Questions.NewSceneChoice);

        editor.Questions.AskNewScene();
        Settle(gui, panels);
        Press(gui, panels, Key.Escape);
        Assert.Null(editor.Questions.NewSceneChoice);
        Assert.Equal(3, made.Count);
    }

    /// <summary>
    /// The open scene's heading reads <c>orbit*</c> while it has changes not saved, and no other
    /// scene's does; what would lose them asks in the main window, and each of its three answers is
    /// a button and a key: Save and Enter, Don't Save and N, Cancel and Escape.
    /// </summary>
    [Fact]
    public void AChangedSceneIsStarredAndWhatWouldLoseItAsksFirst()
    {
        using var folder = new Folders("scenes/orbit.scene");
        string file = Path.Combine(folder.Root, "scenes", "orbit.scene");

        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var orbit = new SceneId(100);
        var moons = new SceneId(200);
        var editor = new EditorViewModel(new Nowhere()) { OpenScene = orbit };
        editor.Project.Scan(folder.Root);
        EntitySnapshot[] entities = [new(2, 2, 0, "Main Camera", Scene: orbit), new(3, 3, 0, "Moon", Scene: moons)];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Length + 2, 0, entities, [], null)
        {
            Scenes = [new(orbit, "orbit", file), new(moons, "moons", string.Empty)],
        });

        var panels = new Panels(editor);
        Settle(gui, panels);
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];

        int Starred(string scene)
        {
            (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfHierarchyItem($"heading:{scene}"));
            return AtlasGlyph.Of(face, '*')?.Places().Count(place =>
                place.TopLeft.X >= min.X && place.TopLeft.X < max.X && place.TopLeft.Y >= min.Y && place.TopLeft.Y < max.Y) ?? 0;
        }

        Assert.Equal((0, 0), (Starred("orbit"), Starred("moons")));

        editor.SceneUnsaved = true;
        Settle(gui, panels);
        Assert.Equal((1, 0), (Starred("orbit"), Starred("moons")));

        int went = 0;
        int saved = 0;
        editor.Questions.SaveThen = _ => saved++;

        void Ask()
        {
            Assert.True(editor.Questions.Leave("before quitting", () => went++));
            Settle(gui, panels);
            Assert.True(panels.SaveShown);
        }

        void ClickOn(string button) => Click(gui, panels, Middle(panels.PlaceOfSaveButton(button)));

        Ask();
        Assert.NotNull(panels.PlaceOfSaveButton("save"));
        Assert.NotNull(panels.PlaceOfSaveButton("dont-save"));
        ClickOn("cancel");
        Assert.Null(editor.Questions.SaveQuestion);
        Assert.False(panels.SaveShown);
        Assert.Equal((0, 0), (went, saved));

        Ask();
        Press(gui, panels, Key.Escape);
        Assert.Equal((0, 0), (went, saved));

        Ask();
        Press(gui, panels, Key.N);
        Assert.Equal((1, 0), (went, saved));

        Ask();
        Press(gui, panels, Key.Enter);
        Assert.Equal((1, 1), (went, saved));

        Ask();
        ClickOn("dont-save");
        Assert.Equal((2, 1), (went, saved));

        Ask();
        ClickOn("save");
        Assert.Equal((2, 2), (went, saved));
        Assert.Null(editor.Questions.SaveQuestion);
    }

    /// <summary>
    /// A scene the game is loading says so at the end of its heading, before its menu: how far along
    /// it is; held ready, a green tick; shown, nothing more. Another scene's heading says nothing.
    /// </summary>
    [Fact]
    public void ALoadingSceneSaysHowFarAlongItIsOnItsHeading()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var orbit = new SceneId(100);
        var moons = new SceneId(200);
        var editor = new EditorViewModel(new Nowhere()) { OpenScene = orbit };
        EntitySnapshot[] entities = [new(2, 2, 0, "Main Camera", Scene: orbit)];
        long sequence = 0;

        void Captured(SceneState state, float progress) =>
            editor.Apply(new InspectionSnapshot(++sequence, 0, entities.Length + 2, 0, entities, [], null)
            {
                Scenes = [new(orbit, "orbit", string.Empty), new(moons, "moons", "scenes/moons.scene", state, progress)],
            });

        var panels = new Panels(editor);
        Captured(SceneState.Loading, 0.45f);
        Settle(gui, panels);

        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfHierarchyItem("heading-busy:moons"));
        (Vector2 bandMin, Vector2 bandMax) = Assert.NotNull(panels.PlaceOfHierarchyItem("heading:moons"));
        Assert.True(panels.IconButtons.TryGetValue("scene-menu-moons", out (string Icon, Vector2 Min, Vector2 Max) menu));
        Assert.InRange(min.Y, bandMin.Y, bandMax.Y);
        Assert.True(max.X <= menu.Min.X, "before its menu");
        Assert.True(min.X > bandMin.X + 60f, "at the band's end, past its name");
        Assert.Null(panels.PlaceOfHierarchyItem("heading-busy:orbit"));
        Assert.Empty(Drawings(Icons.Check));

        Captured(SceneState.Ready, 1f);
        Settle(gui, panels);
        Assert.Equal([ImGui.GetColorU32(Panels.HeldColor)], Drawings(Icons.Check));

        Captured(SceneState.Active, 1f);
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfHierarchyItem("heading-busy:moons"));
        Assert.Empty(Drawings(Icons.Check));
    }

    /// <summary>The middle of a scene's heading, as the last frame drew it.</summary>
    private static Vector2 Band(Panels panels, string scene) =>
        Middle(panels.PlaceOfHierarchyItem($"heading:{scene}"));

    private static Vector2 Middle((Vector2 Min, Vector2 Max)? place)
    {
        (Vector2 min, Vector2 max) = Assert.NotNull(place);
        return (min + max) / 2f;
    }

    /// <summary>Clicks at a point, as <see cref="Click(GuiRuntime, Panels, float, float)"/> does, and says what the panels asked of the editor as it did.</summary>
    private static Panels.Request ClickFor(GuiRuntime gui, Panels panels, Vector2 at)
    {
        Panels.Request asked = Panels.Request.None;
        foreach (InputState input in new[]
        {
            GuiInputProbe.At(at.X, at.Y),
            GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None),
            GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None),
            GuiInputProbe.At(at.X, at.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left),
        })
        {
            gui.BeginFrame(1f / 60f, Width, Height, input);
            Panels.Request request = panels.Draw(false);
            gui.EndFrame();
            asked = request == Panels.Request.None ? asked : request;
        }

        return asked;
    }

    /// <summary>
    /// A prefab is drawn in teal: its file a teal cube in the Project panel, and an instance of it in
    /// the hierarchy, and what its prefab supplied in the instance, with a teal cube and name; not
    /// what the scene added inside it. A scene's file keeps its film-slate.
    /// </summary>
    [Fact]
    public void APrefabIsTealInTheProjectPanelAndTheHierarchy()
    {
        using var folder = new Folders("prefabs/pylon.prefab", "prefabs/arena.scene");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        editor.Project.OpenFolder(Assert.IsType<FolderViewModel>(editor.Project.FolderAt("assets/prefabs")));
        EntitySnapshot[] entities =
        [
            new(2, 2, 0, "Pylon", Carries: ["PrefabInstance"]),
            new(3, 3, 0, "Lamp", 2, Carries: ["PrefabPart"]),
            new(5, 5, 0, "Sign", 2),
            new(4, 4, 0, "Crate"),
        ];

        editor.Apply(new InspectionSnapshot(1, 0, entities.Length, 0, entities, [], null));
        editor.Scene.Handles.Space = PivotRotation.Global;

        var panels = new Panels(editor);
        Settle(gui, panels);

        uint teal = ImGui.GetColorU32(Panels.PrefabColor);

        // The rows' cubes in the panel's own size, and the tiles' in the icons' larger one.
        Assert.Equal(2, Drawings(Icons.Cube).Count(color => color == teal));
        Assert.Equal([teal], BigDrawings(editor, Icons.Cube));
        Assert.Equal([ImGui.GetColorU32(ImGuiCol.Text)], BigDrawings(editor, Icons.FilmSlate));
    }

    /// <summary>
    /// Every row of the hierarchy has a cube in front of its name, in the name's color - faint on
    /// a row that is switched off - and the empty search box a magnifying glass.
    /// </summary>
    [Fact]
    public void EveryRowOfTheHierarchyHasACube()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        EntitySnapshot[] entities =
        [
            new(2, 2, 0, "Lamp"),
            new(3, 3, 0, "Spare lamp", Carries: ["Disabled"]),
        ];

        editor.Apply(new InspectionSnapshot(1, 0, entities.Length, 0, entities, [], null));

        // The Scene panel's Local button is a cube too; turned Global, it is a globe. Its Shaded
        // button is one as well, in the text's color: the cubes counted are the rows' and that.
        editor.Scene.Handles.Space = PivotRotation.Global;

        var panels = new Panels(editor);
        Settle(gui, panels);

        List<uint> cubes = Drawings(Icons.Cube);
        uint text = ImGui.GetColorU32(ImGuiCol.Text);

        Assert.Equal(3, cubes.Count);
        Assert.Equal(2, cubes.Count(color => color == text));

        // And one in the Project panel's search box.
        Assert.Equal(2, Drawings(Icons.MagnifyingGlass).Count);
    }
}
