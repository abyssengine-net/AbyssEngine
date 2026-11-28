using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// One selection, of whichever kind, and one inspector describing it.
/// </summary>
/// <remarks>
/// <b>Written down as tests</b> rather than left to the panels because the failure it prevents is
/// not a crash. Two selections that can both be set produce an editor where the inspector
/// describes whichever was touched last, the hierarchy highlights a row nobody is looking at, and
/// nothing anywhere is wrong enough to notice until somebody edits the thing they were not
/// pointing at.
/// </remarks>
public sealed class SelectionTests : IDisposable
{
    private sealed class RecordingEngine : IEngineGateway
    {
        public List<Action<World>> Posted { get; } = [];

        public void Post(Action<World> work) => Posted.Add(work);
    }

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), $"abyss-selection-{Guid.NewGuid():N}", "assets");

    public SelectionTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "textures"));
        Directory.CreateDirectory(Path.Combine(_root, "models"));
        File.WriteAllBytes(Path.Combine(_root, "textures", "checker.png"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(_root, "models", "pyramid.gltf"), "not really a model");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_root)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>An editor with a project folder and one entity already selected.</summary>
    private EditorViewModel Editor()
    {
        var editor = new EditorViewModel(new RecordingEngine());
        editor.Project.Scan(_root, AssetDatabase.Open(_root));
        return editor;
    }

    /// <summary>A capture naming one entity, with a component on it.</summary>
    private static InspectionSnapshot Capture(long sequence, ulong selected) =>
        Snapshots.Of(
            sequence,
            [Snapshots.Named(1, "Cube")],
            selected,
            selected == 0
                ? []
                : [Snapshots.Described(7, "Transform", 12, Snapshots.Field("x", 0, 1))]);

    /// <summary>A capture of two named entities, one of which carries a component.</summary>
    private static InspectionSnapshot Pair(long sequence, ulong selected) =>
        Snapshots.Of(
            sequence,
            [Snapshots.Named(1, "Cube"), Snapshots.Named(2, "Light")],
            selected,
            selected == 0
                ? []
                : [Snapshots.Described(7, "Transform", 12, Snapshots.Field("x", 0, 1))]);

    private static AssetEntryViewModel Pick(EditorViewModel editor, string path) =>
        editor.Project.Entries.First(entry => entry.AssetPath == path);

    /// <summary>Picking a file shows its importer in the inspector, not in the browser.</summary>
    [Fact]
    public void AFileIsInspectedInTheInspector()
    {
        EditorViewModel editor = Editor();

        editor.Project.Selected = Pick(editor, "textures/checker.png");

        Assert.NotNull(editor.Inspector.Import);
        Assert.True(editor.Inspector.HasFile);
        Assert.Equal("textures/checker.png", editor.Inspector.Import.Path);
        Assert.Equal("texture importer", editor.Inspector.Header);
    }

    /// <summary>
    /// A script picked is what the inspector shows, in place of an importer or an entity, and
    /// picking an entity puts it down, as any file is.
    /// </summary>
    [Fact]
    public void AScriptIsInspectedInTheInspector()
    {
        string scripts = Path.Combine(Path.GetDirectoryName(_root)!, "scripts");
        Directory.CreateDirectory(scripts);
        File.WriteAllText(Path.Combine(scripts, "Spin.cs"), "struct Spin { }");
        var editor = new EditorViewModel(new RecordingEngine());
        editor.Project.Scan(_root, AssetDatabase.Open(_root), ["scripts"]);
        editor.Apply(Capture(1, 0));

        editor.Project.Selected = Pick(editor, "textures/checker.png");
        editor.Project.Selected = editor.Project.Entries.First(entry => entry.Path == "scripts/Spin.cs");

        Assert.Null(editor.Inspector.Import);
        Assert.Same(editor.Project.Script, editor.Inspector.Script);
        Assert.Same(editor.Inspector.Script, editor.Inspector.File);
        Assert.True(editor.Inspector.HasFile);
        Assert.Equal("script", editor.Inspector.Header);
        Assert.Equal(["struct Spin { }"], editor.Inspector.Script!.Lines);

        editor.Hierarchy.Selected = editor.Hierarchy.Entities[0];

        Assert.Null(editor.Inspector.Script);
        Assert.False(editor.Inspector.HasFile);
        Assert.Null(editor.Project.Selected);
    }

    /// <summary>Picking a file puts down the entity that was selected, in the same breath.</summary>
    /// <remarks>
    /// <b>Both halves, and both at the click.</b> The hierarchy has to stop highlighting a row and
    /// the inspector has to stop describing that entity, not wait for a capture a tenth of a second
    /// away - which would show the importer on top of the last entity's components and the
    /// components leaving a frame or two later: one click changing the panel's shape twice.
    /// </remarks>
    [Fact]
    public void PickingAFilePutsTheEntityDown()
    {
        EditorViewModel editor = Editor();

        editor.Apply(Capture(1, 0));
        editor.Hierarchy.Selected = editor.Hierarchy.Entities[0];
        editor.Apply(Capture(2, editor.Hierarchy.SelectedId));

        Assert.NotEmpty(editor.Inspector.Components);

        editor.Project.Selected = Pick(editor, "textures/checker.png");

        Assert.Equal(0ul, editor.Hierarchy.SelectedId);
        Assert.Null(editor.Hierarchy.Selected);

        // No capture in between: the components are gone already, and the header agrees.
        Assert.Empty(editor.Inspector.Components);
        Assert.Equal(0ul, editor.Inspector.Entity);
        Assert.NotNull(editor.Inspector.Import);
        Assert.Equal("texture importer", editor.Inspector.Header);
    }

    /// <summary>A capture taken before the file was picked does not put the entity back.</summary>
    /// <remarks>
    /// <b>The race.</b> Captures are taken on the engine thread and shown a frame or two later, so
    /// one naming the old entity can arrive after the click - and taking it would put the
    /// components back underneath the importer.
    /// <para>
    /// It is safe to refuse because the engine is told which entity to capture at the moment of
    /// the click, so a capture that still names one was taken before it.
    /// </para>
    /// </remarks>
    [Fact]
    public void ACaptureTakenBeforeTheFileWasPickedIsIgnored()
    {
        EditorViewModel editor = Editor();

        editor.Apply(Capture(1, 0));
        editor.Hierarchy.Selected = editor.Hierarchy.Entities[0];
        ulong cube = editor.Hierarchy.SelectedId;
        editor.Apply(Capture(2, cube));

        editor.Project.Selected = Pick(editor, "textures/checker.png");

        // Older than the click, and still in flight when it landed.
        editor.Apply(Capture(3, cube));

        Assert.Empty(editor.Inspector.Components);
        Assert.Equal(0ul, editor.Inspector.Entity);
        Assert.NotNull(editor.Inspector.Import);
    }

    /// <summary>Picking an entity shows it at the click, before anything has been captured.</summary>
    /// <remarks>
    /// The same rule the other way round: what is being looked at is decided by the click, and a
    /// capture only fills it in. The panel that waited showed the <i>previous</i> entity's
    /// components until one arrived and then swapped them.
    /// </remarks>
    [Fact]
    public void PickingAnEntityShowsItBeforeTheCaptureArrives()
    {
        EditorViewModel editor = Editor();
        editor.Apply(Capture(1, 0));

        EntityViewModel row = editor.Hierarchy.Entities[0];
        editor.Hierarchy.Selected = row;

        Assert.True(editor.Inspector.HasSelection);
        Assert.Equal(row.Id, editor.Inspector.Entity);
        Assert.Empty(editor.Inspector.Components);

        editor.Apply(Capture(2, row.Id));

        Assert.NotEmpty(editor.Inspector.Components);
    }

    /// <summary>A capture of the entity that was selected a moment ago is ignored.</summary>
    /// <remarks>
    /// Entity to entity is the same race as entity to file and was the same defect: the previous
    /// entity's components stayed on screen until a capture arrived, and a capture that was
    /// already in flight put them back once more.
    /// </remarks>
    [Fact]
    public void ACaptureOfThePreviousEntityIsIgnored()
    {
        EditorViewModel editor = Editor();
        editor.Apply(Pair(1, 0));

        EntityViewModel cube = editor.Hierarchy.Entities.First(row => row.Label == "Cube");
        EntityViewModel light = editor.Hierarchy.Entities.First(row => row.Label == "Light");

        editor.Hierarchy.Selected = cube;
        editor.Apply(Pair(2, cube.Id));
        Assert.NotEmpty(editor.Inspector.Components);

        editor.Hierarchy.Selected = light;
        Assert.Empty(editor.Inspector.Components);
        Assert.Equal(light.Id, editor.Inspector.Entity);

        // In flight when the second row was clicked.
        editor.Apply(Pair(3, cube.Id));

        Assert.Empty(editor.Inspector.Components);
        Assert.Equal(light.Id, editor.Inspector.Entity);

        editor.Apply(Pair(4, light.Id));
        Assert.NotEmpty(editor.Inspector.Components);
    }

    /// <summary>Picking something asks the engine for a capture of it straight away.</summary>
    /// <remarks>
    /// Otherwise the panel is correct and empty until the next tick of the refresh, which is a
    /// tenth of a second of an entity with no components under its name.
    /// </remarks>
    [Fact]
    public void PickingAnEntityAsksForACapture()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);
        editor.Apply(Capture(1, 0));
        engine.Posted.Clear();

        editor.Hierarchy.Selected = editor.Hierarchy.Entities[0];

        Assert.Single(engine.Posted);
    }

    /// <summary>Picking an entity puts down the file that was selected.</summary>
    [Fact]
    public void PickingAnEntityPutsTheFileDown()
    {
        EditorViewModel editor = Editor();
        editor.Apply(Capture(1, 0));

        editor.Project.Selected = Pick(editor, "textures/checker.png");
        Assert.NotNull(editor.Inspector.Import);

        editor.Hierarchy.Selected = editor.Hierarchy.Entities[0];

        Assert.Null(editor.Inspector.Import);
        Assert.False(editor.Inspector.HasFile);
        Assert.Null(editor.Project.Selected);
    }

    /// <summary>Clearing the file selection leaves the inspector with nothing, not with a stale panel.</summary>
    [Fact]
    public void ClearingTheFileSelectionClearsTheInspector()
    {
        EditorViewModel editor = Editor();

        editor.Project.Selected = Pick(editor, "textures/checker.png");
        editor.Project.Selected = null;

        Assert.Null(editor.Inspector.Import);
        Assert.Equal("nothing selected", editor.Inspector.Header);
    }

    /// <summary>Picking a second file replaces the first rather than stacking on it.</summary>
    [Fact]
    public void PickingASecondFileReplacesTheFirst()
    {
        EditorViewModel editor = Editor();

        editor.Project.Selected = Pick(editor, "textures/checker.png");
        editor.Project.Selected = Pick(editor, "models/pyramid.gltf");

        Assert.Equal("models/pyramid.gltf", editor.Inspector.Import!.Path);
        Assert.Equal("model importer", editor.Inspector.Header);
        Assert.True(editor.Inspector.Import.IsModel);
    }

    /// <summary>
    /// A selected row that a search has hidden is still put down when a file is picked.
    /// </summary>
    /// <remarks>
    /// <b>The case a plain <c>Selected = null</c> would have missed.</b> While a search hides the
    /// selected row, the list's <c>Selected</c> is already null and <c>SelectedId</c> still names
    /// the entity - that is what makes a search keep the selection - so clearing the visible row
    /// would have left the inspector describing an entity nobody had selected any more.
    /// </remarks>
    [Fact]
    public void AHiddenSelectionIsStillPutDown()
    {
        EditorViewModel editor = Editor();

        editor.Apply(Snapshots.Of(
            1,
            [Snapshots.Named(1, "Cube"), Snapshots.Named(2, "Light")]));

        editor.Hierarchy.Selected = editor.Hierarchy.Entities.First(row => row.Label == "Cube");
        ulong cube = editor.Hierarchy.SelectedId;
        Assert.NotEqual(0ul, cube);

        // The search hides the selected row without ending the selection.
        editor.Hierarchy.Search = "Light";
        Assert.Null(editor.Hierarchy.Selected);
        Assert.Equal(cube, editor.Hierarchy.SelectedId);

        editor.Project.Selected = Pick(editor, "textures/checker.png");

        Assert.Equal(0ul, editor.Hierarchy.SelectedId);
    }

    /// <summary>Undoing an entity's edit selects that entity, which puts any file down.</summary>
    /// <remarks>
    /// Undo reveals the entity it changed, because a change to something off screen is
    /// indistinguishable from nothing happening. That reveal goes through the same selection, so
    /// an importer open at the time has to give way to it.
    /// </remarks>
    [Fact]
    public void RevealingAnEntityPutsAFileDown()
    {
        EditorViewModel editor = Editor();
        editor.Apply(Capture(1, 0));

        editor.Project.Selected = Pick(editor, "textures/checker.png");
        Assert.NotNull(editor.Inspector.Import);

        editor.Select(editor.Hierarchy.Entities[0].Id);

        Assert.Null(editor.Inspector.Import);
        Assert.Null(editor.Project.Selected);
    }

    /// <summary>Neither list can put the other into a loop.</summary>
    /// <remarks>
    /// Each clears the other, so the arrangement is only safe because the clearing call is a
    /// no-op when there is nothing to clear and carries the empty value when there is. Counted
    /// rather than argued.
    /// </remarks>
    [Fact]
    public void ClearingEachOtherTerminates()
    {
        EditorViewModel editor = Editor();
        editor.Apply(Capture(1, 0));

        int announced = 0;
        editor.Hierarchy.SelectionChanged += _ => announced++;

        editor.Project.Selected = Pick(editor, "textures/checker.png");
        editor.Hierarchy.Selected = editor.Hierarchy.Entities[0];
        editor.Project.Selected = Pick(editor, "models/pyramid.gltf");

        // One per change of the hierarchy's own selection: nothing, the row, nothing again.
        Assert.Equal(2, announced);
    }
}
