using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A model's clips, as the editor shows them: the Animation section of its import — Import Animation,
/// its rig and a row for each clip, its Loop ticked — a clip's timeline and the model's preview, and
/// what an animator plays, under its Speed.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>The door the sample's tools make, which the repository holds.</summary>
    private static string SampleDoor()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return Path.Combine(folder.FullName, "dotnet", "samples", "Abyss.Orbit", "assets", "models", "door.gltf");
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }

    /// <summary>
    /// Turns the wheel over a model's settings until the item <paramref name="key"/> is in sight, as
    /// a person scrolls to it: the settings scroll over the picture, which stays put.
    /// </summary>
    private static (Vector2 Min, Vector2 Max) Reveal(GuiRuntime gui, Panels panels, string key)
    {
        for (int turn = 0; turn < 40; turn++)
        {
            (Vector2 Min, Vector2 Max) item = Assert.NotNull(panels.PlaceOfMaterialItem(key));
            (Vector2 Min, Vector2 Max) settings = Assert.NotNull(panels.PlaceOfMaterialItem("settings"));
            float lines = item.Min.Y < settings.Min.Y ? 1f : item.Max.Y > settings.Max.Y ? -1f : 0f;
            if (lines == 0f)
            {
                return item;
            }

            InputState over = GuiInputProbe.At(settings.Min.X + 8f, (settings.Min.Y + settings.Max.Y) / 2f);
            gui.BeginFrame(1f / 60f, Width, Height, GuiInputProbe.Scrolled(over, lines));
            panels.Draw(false);
            gui.EndFrame();
            Settle(gui, panels);
        }

        throw new InvalidOperationException($"{key} never came above the preview");
    }

    /// <summary>Clicks a tab of a model's import settings, Model, Animation or Materials, as a person picks it.</summary>
    private static void ShowModelTab(GuiRuntime gui, Panels panels, string tab)
    {
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem($"model-tab:{tab}"))));
        Settle(gui, panels);
        Settle(gui, panels);
    }

    /// <summary>
    /// The door picked once it has landed: its Animation section — Import Animation ticked, no skin,
    /// a row for Open and one for Close — and Close's Loop ticked from its row, to be applied; Import
    /// Animation unticked from its switch.
    /// </summary>
    [Fact]
    public void AModelsClipsAreListedAndTheirLoopTicked()
    {
        using var folder = new Folders("models/");
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "door.gltf"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/models")!);
        editor.Models.Finish();
        editor.Show();
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/models/door.gltf");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Settle(gui, panels);
        ShowModelTab(gui, panels, "Animation");
        Assert.NotNull(panels.PlaceOfMaterialItem("import-animation"));
        Assert.NotNull(panels.PlaceOfMaterialItem("rig"));
        Assert.NotNull(panels.PlaceOfMaterialItem("clip:Open"));
        Assert.NotNull(panels.PlaceOfMaterialItem("clip:Close"));

        Click(gui, panels, Center(Reveal(gui, panels, "loop:Close")));
        Assert.True(import.Loops("Close"));
        Assert.False(import.Loops("Open"));
        Assert.True(import.Changed);

        Click(gui, panels, Center(Reveal(gui, panels, "import-animation")));
        Assert.False(import.ImportAnimation);
    }

    /// <summary>
    /// The door picked: its preview at the inspector's foot, showing it; Open's row clicked opens its
    /// timeline under the clips; a click three quarters along the ruler puts the playhead there, and
    /// the preview holds the door there; Play moves it on; Open's row clicked again closes the
    /// timeline; and nothing picked lets go of the preview.
    /// </summary>
    [Fact]
    public void AClipsRowOpensItsTimelineAndThePreviewHoldsItsPlayhead()
    {
        using var folder = new Folders("models/");
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "door.gltf"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/models")!);
        editor.Models.Finish();
        editor.Show();
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/models/door.gltf");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Settle(gui, panels);
        ShowModelTab(gui, panels, "Animation");
        Assert.NotNull(panels.PlaceOfMaterialItem("preview-pane"));
        Assert.NotNull(panels.PreviewView);
        Assert.Equal("models/door.gltf", editor.Preview.Shown);
        Assert.Null(panels.PlaceOfMaterialItem("timeline-ruler"));

        Click(gui, panels, Center(Reveal(gui, panels, "clip:Open")));
        Assert.Equal("Open", import.Timeline.Clip?.Name);
        Assert.False(import.Timeline.Playing);

        (Vector2 Min, Vector2 Max) ruler = Reveal(gui, panels, "timeline-ruler");
        Click(gui, panels, new Vector2(ruler.Min.X + ((ruler.Max.X - ruler.Min.X) * 0.75f), (ruler.Min.Y + ruler.Max.Y) / 2f));
        Assert.Equal(0.6f, import.Timeline.Time, 0.02f);
        PlayingClip held = Assert.Single(world.AnimatorOf(editor.Preview.Instance).Clips);
        Assert.Equal(("models/door.gltf#Open", import.Timeline.Time), (world.PathOf(held.Clip), held.Time));

        Click(gui, panels, Center(Reveal(gui, panels, "timeline-play")));
        Assert.True(import.Timeline.Playing);
        float played = import.Timeline.Time;
        Settle(gui, panels);
        Assert.NotEqual(played, import.Timeline.Time);

        Click(gui, panels, Center(Reveal(gui, panels, "clip:Open")));
        Assert.Null(import.Timeline.Clip);
        Assert.Null(panels.PlaceOfMaterialItem("timeline-ruler"));

        editor.Project.Picked = null;
        Settle(gui, panels);
        Assert.Null(panels.PreviewView);
        Assert.Null(editor.Preview.Shown);
    }

    /// <summary>A creak, as a game declares one, registered by hand with the table the generator would measure.</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Creak
    {
        public float Loudness;
        public int Times;
    }

    /// <summary>
    /// The door picked, its world knowing a Creak: Open's row clicked; Event clicked lists Creak, and
    /// Creak clicked puts one on Open at the playhead, a mark on the lane, picked, its fields under it;
    /// a click on the mark keeps it picked, and a drag to the right moves it later; and the bin takes
    /// it off.
    /// </summary>
    [Fact]
    public void AnEventIsPutOnAClipFromItsTimelineAndTakenOff()
    {
        using var folder = new Folders("models/");
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "door.gltf"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        world.RegisterAnimationEvent<Creak>(
            [new ComponentFieldSpec("Loudness", 0, FieldKind.F32, 1), new ComponentFieldSpec("Times", 4, FieldKind.I32, 1)],
            [],
            "Creak");
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/models")!);
        editor.Models.Finish();
        editor.RequestCapture();
        editor.Show();
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/models/door.gltf");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Settle(gui, panels);
        ShowModelTab(gui, panels, "Animation");
        Click(gui, panels, Center(Reveal(gui, panels, "clip:Open")));
        Assert.Null(panels.PlaceOfMaterialItem("event:0"));

        Click(gui, panels, Center(Reveal(gui, panels, "add-event")));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("event-type:Creak"))));
        Assert.Equal([new ClipEvent(0f, "Creak", "{}")], import.Lanes.EventsOf("Open"));
        Assert.Equal(0, import.Timeline.PickedEvent);
        Assert.NotNull(panels.PlaceOfMaterialItem("event:0"));
        Assert.NotNull(panels.PlaceOfMaterialItem("event-head"));
        Assert.NotNull(panels.PlaceOfMaterialItem("event-field:Loudness"));
        Assert.NotNull(panels.PlaceOfMaterialItem("event-field:Times"));

        import.Timeline.PickEvent(null);
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfMaterialItem("event-head"));
        Click(gui, panels, Center(Reveal(gui, panels, "event:0")));
        Assert.Equal(0, import.Timeline.PickedEvent);

        Vector2 mark = Center(Reveal(gui, panels, "event:0"));
        DragTo(gui, panels, mark, mark + new Vector2(40f, 0f));
        Assert.True(import.Lanes.EventsOf("Open")[0].Time > 0.05f, $"{import.Lanes.EventsOf("Open")[0]}");
        Assert.Equal(0, import.Timeline.PickedEvent);

        Reveal(gui, panels, "event-delete");
        Centered(panels, "event-remove");
        Click(gui, panels, Center(Reveal(gui, panels, "event-delete")));
        Assert.Empty(import.Lanes.EventsOf("Open"));
        Assert.Null(panels.PlaceOfMaterialItem("event:0"));
    }

    /// <summary>
    /// The door picked: Open's row clicked; Sync clicked, LeftDown typed and Enter puts a marker of
    /// it at the playhead, a pennant on its lane, picked, its time and name under it; Sync again at
    /// half a second offers LeftDown, and RightDown typed puts a second; at a quarter second, the
    /// LeftDown offered clicked puts a third; the first clicked is picked and named RightDown from
    /// its list; the last dragged right moves later and the bin takes it off; and the second's name
    /// typed on is its name.
    /// </summary>
    [Fact]
    public void ASyncMarkerIsPutOnAClipFromItsTimelineNamedAndTakenOff()
    {
        using var folder = new Folders("models/");
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "door.gltf"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/models")!);
        editor.Models.Finish();
        editor.RequestCapture();
        editor.Show();
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/models/door.gltf");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Settle(gui, panels);
        ShowModelTab(gui, panels, "Animation");
        Click(gui, panels, Center(Reveal(gui, panels, "clip:Open")));
        Assert.Null(panels.PlaceOfMaterialItem("marker:0"));

        Click(gui, panels, Center(Reveal(gui, panels, "add-marker")));
        Assert.NotNull(panels.PlaceOfMaterialItem("marker-new"));
        Type(gui, panels, "LeftDown");
        Press(gui, panels, Key.Enter);
        Assert.Equal([new ClipMarker(0f, "LeftDown")], import.Lanes.MarkersOf("Open"));
        Assert.Equal(0, import.Timeline.PickedMarker);
        Assert.NotNull(panels.PlaceOfMaterialItem("marker:0"));
        Assert.NotNull(panels.PlaceOfMaterialItem("marker-head"));
        Assert.NotNull(panels.PlaceOfMaterialItem("marker-rename"));

        import.Timeline.Seek(0.5f);
        Click(gui, panels, Center(Reveal(gui, panels, "add-marker")));
        Assert.NotNull(panels.PlaceOfMaterialItem("marker-name:LeftDown"));
        Type(gui, panels, "RightDown");
        Press(gui, panels, Key.Enter);
        Assert.Equal([new ClipMarker(0f, "LeftDown"), new ClipMarker(0.5f, "RightDown")], import.Lanes.MarkersOf("Open"));
        Assert.Equal(1, import.Timeline.PickedMarker);

        import.Timeline.Seek(0.25f);
        Click(gui, panels, Center(Reveal(gui, panels, "add-marker")));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("marker-name:LeftDown"))));
        Assert.Equal([new ClipMarker(0f, "LeftDown"), new ClipMarker(0.25f, "LeftDown"), new ClipMarker(0.5f, "RightDown")], import.Lanes.MarkersOf("Open"));
        Assert.Equal(1, import.Timeline.PickedMarker);

        Click(gui, panels, Center(Reveal(gui, panels, "marker:0")));
        Assert.Equal(0, import.Timeline.PickedMarker);
        Click(gui, panels, Center(Reveal(gui, panels, "marker-names")));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("marker-rename:RightDown"))));
        Assert.Equal(["RightDown", "LeftDown", "RightDown"], import.Lanes.MarkersOf("Open").Select(marker => marker.Name));

        Vector2 last = Center(Reveal(gui, panels, "marker:2"));
        DragTo(gui, panels, last, last + new Vector2(30f, 0f));
        Assert.Equal(2, import.Timeline.PickedMarker);
        Assert.True(import.Lanes.MarkersOf("Open")[2].Time > 0.55f, $"{import.Lanes.MarkersOf("Open")[2]}");
        Reveal(gui, panels, "marker-delete");
        Centered(panels, "marker-remove");
        Click(gui, panels, Center(Reveal(gui, panels, "marker-delete")));
        Assert.Equal([new ClipMarker(0f, "RightDown"), new ClipMarker(0.25f, "LeftDown")], import.Lanes.MarkersOf("Open"));
        Assert.Null(panels.PlaceOfMaterialItem("marker-head"));

        Click(gui, panels, Center(Reveal(gui, panels, "marker:1")));
        Click(gui, panels, Center(Reveal(gui, panels, "marker-rename")));
        Press(gui, panels, Key.End);
        Type(gui, panels, "Late");
        Press(gui, panels, Key.Enter);
        Assert.Equal([new ClipMarker(0f, "RightDown"), new ClipMarker(0.25f, "LeftDownLate")], import.Lanes.MarkersOf("Open"));
    }

    /// <summary>A hinge, as a game declares one, registered by hand with the table the generator would measure.</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Hinged
    {
        public float Open;
        public int Turns;
    }

    /// <summary>
    /// The door picked, its world knowing a Hinged: Open's row clicked; Curve clicked lists its
    /// fields, and Hinged.Open clicked puts a curve of it on Open, a lane with a key at the playhead,
    /// picked, Smooth and Key under it; Key at 0.5 s puts a second; a click on the first key picks
    /// it; the second dragged right and up moves later and higher, picked; the first picked again
    /// and its bin taking it off; the curve's bin takes the curve off.
    /// </summary>
    [Fact]
    public void ACurveIsPutOnAClipFromItsTimelineKeyedAndTakenOff()
    {
        using var folder = new Folders("models/");
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "door.gltf"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        world.RegisterComponent<Hinged>(
            [new ComponentFieldSpec("Open", 0, FieldKind.F32, 1), new ComponentFieldSpec("Turns", 4, FieldKind.I32, 1)],
            "Hinged");
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/models")!);
        editor.Models.Finish();
        editor.RequestCapture();
        editor.Show();
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/models/door.gltf");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Settle(gui, panels);
        ShowModelTab(gui, panels, "Animation");
        Click(gui, panels, Center(Reveal(gui, panels, "clip:Open")));
        Assert.Null(panels.PlaceOfMaterialItem("curve:0"));

        Click(gui, panels, Center(Reveal(gui, panels, "add-curve")));
        Assert.NotNull(panels.PlaceOfMaterialItem("curve-field:Hinged.Turns"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("curve-field:Hinged.Open"))));
        Assert.Equal([new ClipCurve("Hinged.Open", false, [new CurveKey(0f, 0f)])], import.Lanes.CurvesOf("Open"));
        Assert.Equal((0, 0), (import.Timeline.PickedCurve, import.Timeline.PickedKey));
        Assert.NotNull(panels.PlaceOfMaterialItem("curve:0"));
        Assert.NotNull(panels.PlaceOfMaterialItem("key:0:0"));
        Assert.NotNull(panels.PlaceOfMaterialItem("curve-head"));
        Assert.NotNull(panels.PlaceOfMaterialItem("key-value"));
        Reveal(gui, panels, "timeline-start");
        Centered(panels, "timeline-start");
        Reveal(gui, panels, "curve-delete");
        Centered(panels, "curve-remove");
        Reveal(gui, panels, "key-delete");
        Centered(panels, "key-remove");

        Click(gui, panels, Center(Reveal(gui, panels, "curve-smooth")));
        Assert.True(import.Lanes.CurvesOf("Open")[0].Smooth);

        import.Timeline.Seek(0.5f);
        Click(gui, panels, Center(Reveal(gui, panels, "curve-add-key")));
        Assert.Equal([0f, 0.5f], import.Lanes.CurvesOf("Open")[0].Keys.Select(key => key.Time));
        Assert.Equal(1, import.Timeline.PickedKey);
        Assert.NotNull(panels.PlaceOfMaterialItem("key:0:1"));

        Click(gui, panels, Center(Reveal(gui, panels, "key:0:0")));
        Assert.Equal((0, 0), (import.Timeline.PickedCurve, import.Timeline.PickedKey));
        Assert.Equal([0f, 0.5f], import.Lanes.CurvesOf("Open")[0].Keys.Select(key => key.Time));

        Vector2 second = Center(Reveal(gui, panels, "key:0:1"));
        DragTo(gui, panels, second, second + new Vector2(30f, -8f));
        Assert.Equal(1, import.Timeline.PickedKey);
        CurveKey dragged = import.Lanes.CurvesOf("Open")[0].Keys[1];
        Assert.True(dragged.Time > 0.55f && dragged.Value > 0.05f, $"{dragged}");

        Click(gui, panels, Center(Reveal(gui, panels, "key:0:0")));
        Click(gui, panels, Center(Reveal(gui, panels, "key-delete")));
        Assert.Equal([dragged], import.Lanes.CurvesOf("Open")[0].Keys);
        Assert.Null(panels.PlaceOfMaterialItem("key-value"));

        Click(gui, panels, Center(Reveal(gui, panels, "curve-delete")));
        Assert.Empty(import.Lanes.CurvesOf("Open"));
        Assert.Null(panels.PlaceOfMaterialItem("curve:0"));
    }

    /// <summary>
    /// The Mesh slot's list has the built-in meshes, then each mesh of each model imported, named
    /// <c>model › mesh</c>; a model's first is what dropping it gives.
    /// </summary>
    [Fact]
    public void TheMeshSlotListsEachModelsMeshes()
    {
        using var folder = new Folders("models/");
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "door.gltf"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        editor.Models.Finish();
        editor.Show();

        IReadOnlyList<MeshChoice> choices = editor.MeshChoices();
        Assert.Equal(["Cube", "Sphere", "Capsule", "Cylinder", "Plane", "Quad"], choices.Take(6).Select(choice => choice.Key));
        Assert.Equal(
            [new MeshChoice("models/door.gltf#Mesh0/Primitive0", "door › Frame"), new MeshChoice("models/door.gltf#Mesh1/Primitive0", "door › Panel")],
            choices.Skip(6));
        Assert.Equal("door › Panel", editor.MeshShown("models/door.gltf#Mesh1/Primitive0"));
        Assert.Equal("models/door.gltf#Mesh0/Primitive0", editor.FirstMeshOf("models/door.gltf"));
        Assert.Equal("None", editor.MeshShown(string.Empty));
    }

    /// <summary>
    /// An instance of the door picked while its animator plays Open: under its Speed, a row for Open;
    /// and one playing nothing says so.
    /// </summary>
    [Fact]
    public void WhatAnAnimatorPlaysIsShownUnderItsSpeed()
    {
        using var folder = new Folders("models/");
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "door.gltf"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Models.Finish();
        editor.Show();

        ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(editor.Models.ArtifactOf("models/door.gltf")!));
        SceneLoad load = SceneFile.Apply(world, ModelPrefab.Build(described, "models/door.gltf", editor.Project.Database.IdOf("models/door.gltf"), false, _ => AssetGuid.None, []));
        ulong door = load.Entities[0];

        editor.Select(door);
        editor.Show();
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfMaterialItem("animator"));
        Assert.Null(panels.PlaceOfMaterialItem("playing:Open"));

        ClipId open = world.LoadClip("models/door.gltf#Open");
        for (int frame = 0; frame < 500 && world.StateOf(open) != AssetState.Loaded; frame++)
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }

        world.Play(door, open, loop: true);
        world.RunBevyFrame();
        editor.RequestCapture();
        editor.Show();
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfMaterialItem("playing:Open"));
    }

    /// <summary>
    /// A clip's row is named again in place — a double-click, the name typed over, Enter — where the
    /// name is one it can have: another clip's stays in the box, which Escape leaves as it was. The
    /// add button cuts another clip from a take picked from the file's, picked at once with its take
    /// and frames under the clips, and the row's menu takes it away.
    /// </summary>
    [Fact]
    public void AClipIsRenamedInItsRowAndCutFromATake()
    {
        using var folder = new Folders("models/");
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "door.gltf"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/models")!);
        editor.Models.Finish();
        editor.Show();
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/models/door.gltf");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Settle(gui, panels);
        ShowModelTab(gui, panels, "Animation");

        DoubleClickAt(gui, panels, Center(Reveal(gui, panels, "clip:Open")));
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfMaterialItem("clip-name:Open"));
        Type(gui, panels, "Swing");
        Press(gui, panels, Key.Enter);
        Assert.Equal(["Swing", "Close"], import.ClipRows.Select(row => row.Name));
        Assert.Null(panels.PlaceOfMaterialItem("clip-name:Open"));
        Assert.True(import.Changed);

        DoubleClickAt(gui, panels, Center(Reveal(gui, panels, "clip:Swing")));
        Settle(gui, panels);
        Type(gui, panels, "Close");
        Press(gui, panels, Key.Enter);
        Assert.NotNull(panels.PlaceOfMaterialItem("clip-name:Swing"));
        Press(gui, panels, Key.Escape);
        Assert.Null(panels.PlaceOfMaterialItem("clip-name:Swing"));
        Assert.Equal(["Swing", "Close"], import.ClipRows.Select(row => row.Name));

        Click(gui, panels, Center(Reveal(gui, panels, "add-clip")));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("add-clip:Close"))));
        Settle(gui, panels);
        Assert.Equal(["Swing", "Close", "Close 2"], import.ClipRows.Select(row => row.Name));
        Assert.Equal("Close 2", import.PickedRow?.Name);
        Assert.NotNull(panels.PlaceOfMaterialItem("clip-take"));
        Assert.NotNull(panels.PlaceOfMaterialItem("clip-first"));
        Assert.NotNull(panels.PlaceOfMaterialItem("clip-last"));

        RightClick(gui, panels, Center(Reveal(gui, panels, "clip:Close 2")));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("clip-menu:remove"))));
        Settle(gui, panels);
        Assert.Equal(["Swing", "Close"], import.ClipRows.Select(row => row.Name));
    }

    /// <summary>
    /// The door picked, its Animation tab: a Root Motion Bone slot; its hinge named as the bone and
    /// Open picked, Open's Root Motion boxes under the clips; Turns clicked ticks it for Open, to be
    /// applied, and Moves and Height stay off.
    /// </summary>
    [Fact]
    public void AClipsRootMotionIsTickedUnderTheClips()
    {
        using var folder = new Folders("models/");
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "door.gltf"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/models")!);
        editor.Models.Finish();
        editor.Show();
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/models/door.gltf");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Settle(gui, panels);
        ShowModelTab(gui, panels, "Animation");
        Assert.NotNull(panels.PlaceOfMaterialItem("root-bone"));
        Assert.Null(panels.PlaceOfMaterialItem("root:turns"));

        // The bone picked from the model's tree: the hinge open over its panel, folded, then found.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("root-bone:pick"))));
        Assert.NotNull(panels.PlaceOfMaterialItem("root-bone:Hinge/Panel"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("root-bone:fold:Hinge"))));
        Assert.Null(panels.PlaceOfMaterialItem("root-bone:Hinge/Panel"));
        Assert.NotNull(panels.PlaceOfMaterialItem("root-bone:Frame"));
        Type(gui, panels, "hin");
        Assert.Null(panels.PlaceOfMaterialItem("root-bone:Frame"));
        Press(gui, panels, Key.Enter);
        Assert.Equal(["Hinge"], import.RootBone);
        Assert.Null(panels.PlaceOfMaterialItem("root-bone:search"));

        Click(gui, panels, Center(Reveal(gui, panels, "clip:Open")));
        Settle(gui, panels);
        Click(gui, panels, Center(Reveal(gui, panels, "root:turns")));
        Settle(gui, panels);
        Assert.Equal(new RootMotionParts(Moves: false, Turns: true, Height: false), import.RootMotionOf("Open"));
        Assert.True(import.Changed);
    }
}
