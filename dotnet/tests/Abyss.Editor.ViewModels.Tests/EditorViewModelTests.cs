using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The panels and the engine thread, and the two one-way trips between them.
/// </summary>
public sealed class EditorViewModelTests
{
    /// <summary>An engine that records what it was asked to do and never runs any of it.</summary>
    /// <remarks>
    /// Work posted here takes a <see cref="World"/> it is not given, which is exactly the point:
    /// what these tests check is what gets posted and when, not what it does when it arrives. What
    /// it does when it arrives is checked against a real world, in <see cref="WorldInspectorTests"/> -
    /// and here, where an add is handed one to see which of its failures are kept quiet.
    /// </remarks>
    private sealed class RecordingEngine : IEngineGateway
    {
        public List<Action<World>> Posted { get; } = [];

        public void Post(Action<World> work) => Posted.Add(work);
    }

    /// <summary>An entity of a real world's, with a transform, and the world.</summary>
    private static (World World, ulong Entity) WithOneEntity()
    {
        World world = World.Create();
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return (world, entity);
    }

    /// <summary>An add done again, from the history, and the work that posted for it.</summary>
    private static Action<World> Redone(AddComponentChange add)
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);

        editor.History.Record(add);
        editor.History.Undo.Execute(null);
        engine.Posted.Clear();
        editor.History.Redo.Execute(null);

        return engine.Posted[0];
    }

    /// <summary>
    /// Mute Audio is told to the world as it changes, and only then: the world's sounds muted, and
    /// heard again.
    /// </summary>
    [Fact]
    public void MuteAudioIsToldToTheWorldAsItChanges()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        engine.Posted.Clear();

        editor.MuteAudio = true;
        editor.MuteAudio = true;
        Assert.True(editor.MuteAudio);
        Assert.Single(engine.Posted)(world);
        Assert.True(world.Audio.IsMuted);

        editor.MuteAudio = false;
        Assert.Equal(2, engine.Posted.Count);
        engine.Posted[1](world);
        Assert.False(world.Audio.IsMuted);
        editor.MuteAudio = false;
        Assert.Equal(2, engine.Posted.Count);
    }

    /// <summary>
    /// An add whose entity has gone since it was asked for is quiet: the capture after it no longer
    /// lists the entity, and there is nothing to say.
    /// </summary>
    [Fact]
    public void AnAddToAnEntityThatHasGoneIsQuiet()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            CommandBuffer commands = world.CreateCommandBuffer();
            commands.Despawn(entity);
            world.Apply(commands);

            Redone(new AddComponentChange(entity, "Visibility", new AddedComponents()))(world);
        }
    }

    /// <summary>
    /// An add that fails for any other reason is not quiet: it reaches the engine thread's queue,
    /// which says so. A panic under the add was kept as quiet as a despawn once.
    /// </summary>
    [Fact]
    public void AnAddThatFailsForAnotherReasonIsNotQuiet()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            // Bevy's ChildOf names a parent, so there is no value of it to start from.
            Action<World> add = Redone(new AddComponentChange(entity, "ChildOf", new AddedComponents()));

            AbyssException refused = Assert.Throws<AbyssException>(() => add(world));
            Assert.Equal(AbyssStatus.ComponentHasNoDefault, refused.Status);
        }
    }

    /// <summary>A refresh shows what has arrived and asks for the next one.</summary>
    [Fact]
    public void RefreshingAsksForACapture()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);

        editor.Refresh();

        Assert.Single(engine.Posted);
    }

    /// <summary>
    /// Captures do not pile up behind a frame that is taking a while.
    /// </summary>
    /// <remarks>
    /// The timer ticks whatever the engine is doing. Without the guard, a two-second hitch would
    /// queue twenty captures and then run all of them at once, to show the last - so the stall
    /// would be paid for twice, once while it happened and once on the way out.
    /// </remarks>
    [Fact]
    public void OnlyOneCaptureIsInFlightAtATime()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);

        editor.Refresh();
        editor.Refresh();
        editor.Refresh();

        Assert.Single(engine.Posted);
    }

    /// <summary>A capture that has been shown is not shown again.</summary>
    [Fact]
    public void ACaptureIsAppliedOnce()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);

        InspectionSnapshot snapshot = Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2)]);
        editor.Apply(snapshot);
        editor.Apply(snapshot);

        Assert.Equal(1, editor.Shown);
        Assert.Equal(2, editor.Hierarchy.Entities.Count);
    }

    /// <summary>A capture reaches both panels.</summary>
    [Fact]
    public void ACaptureReachesBothPanels()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);

        editor.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Snapshots.Entity(1).Id,
            components: [Snapshots.Described(7, "Transform", 48, Snapshots.Field("translation.x", 16, 4))]));

        Assert.Single(editor.Hierarchy.Entities);
        Assert.Single(editor.Inspector.Components);
        Assert.Equal(1, editor.Inspector.ValueCount);
    }

    /// <summary>An edit made in a panel is posted to the engine thread rather than applied here.</summary>
    /// <remarks>
    /// The world is not thread-safe and never leaves the thread that owns the frame loop. An
    /// inspector that wrote to it directly would work for a long time and then corrupt a component
    /// while a system was reading it.
    /// </remarks>
    [Fact]
    public void AnEditIsPostedRatherThanApplied()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);

        editor.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Snapshots.Entity(1).Id,
            components: [Snapshots.Described(7, "Transform", 48, Snapshots.Field("translation.x", 16, 4))]));

        editor.Inspector.Components[0].Fields[0].Values[0].Value = 9;

        Assert.Single(engine.Posted);
    }

    /// <summary>Clicking a row is what decides which entity the next capture reads.</summary>
    [Fact]
    public void SelectingARowChangesWhatIsCaptured()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);

        editor.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2)]));
        editor.Hierarchy.Selected = editor.Hierarchy.Entities[1];

        Assert.Equal(Snapshots.Entity(2).Id, editor.Hierarchy.SelectedId);

        // The next capture carries the components of what was clicked, and the inspector follows.
        editor.Apply(Snapshots.Of(
            2,
            [Snapshots.Entity(1), Snapshots.Entity(2)],
            selected: Snapshots.Entity(2).Id,
            components: [Snapshots.Undescribed(9, "Mesh3d", 8)]));

        Assert.Equal(Snapshots.Entity(2).Id, editor.Inspector.Entity);
    }

    /// <summary>Selecting from outside the list goes through the list rather than around it.</summary>
    /// <remarks>
    /// <b>The failure this replaces was a quiet one.</b> Setting the inspector's selection
    /// directly left the hierarchy highlighting one row while the panel beside it described
    /// another - and if the entity was inside a closed subtree, the list showed no selection at
    /// all. Going through the hierarchy opens what it has to, scrolls to the row, and raises the
    /// same selection a click raises, which is what reaches the inspector.
    /// </remarks>
    [Fact]
    public void SelectingFromOutsideTheListGoesThroughIt()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);

        editor.Apply(Snapshots.Of(
            1,
            [Snapshots.Named(1, "Cube Grid"), Snapshots.Child(2, 1, "Cube")]));

        EntityViewModel root = editor.Hierarchy.Entities[0];
        root.IsExpanded = false;
        Assert.Single(editor.Hierarchy.Entities);

        editor.Select(2);

        Assert.True(root.IsExpanded);
        Assert.Equal(2ul, editor.Hierarchy.SelectedId);
        Assert.Equal("Cube", editor.Hierarchy.Selected?.Label);
    }

    /// <summary>An entity the list has never heard of still reaches the inspector.</summary>
    /// <remarks>
    /// Despawned, or past the end of the page the list is showing. A panel and a list that
    /// disagree beats saying nothing at all.
    /// </remarks>
    [Fact]
    public void SelectingSomethingOffThePageStillReachesTheInspector()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);

        editor.Apply(Snapshots.Of(1, [Snapshots.Entity(1)]));
        editor.Select(4242);

        Assert.Equal(0ul, editor.Hierarchy.SelectedId);

        editor.Apply(Snapshots.Of(
            2,
            [Snapshots.Entity(1)],
            selected: 4242,
            components: [Snapshots.Undescribed(9, "Mesh3d", 8)]));

        Assert.Equal(4242ul, editor.Inspector.Entity);
    }

    /// <summary>A change of a kind the editor does not post is refused aloud, so a new kind left out of its posting is found by any test that makes one.</summary>
    [Fact]
    public void AChangeOfAKindNotPostedIsRefused()
    {
        var editor = new EditorViewModel(new RecordingEngine());
        System.Diagnostics.UnreachableException refused = Assert.Throws<System.Diagnostics.UnreachableException>(() => editor.Do(new UnknownChange()));
        Assert.Contains(nameof(UnknownChange), refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A change no case of the editor knows.</summary>
    private sealed record UnknownChange : Change
    {
        public override string Name => "unknown";
    }
}
