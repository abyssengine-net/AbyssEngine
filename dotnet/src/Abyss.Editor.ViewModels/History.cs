using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Something a person did to the world, and what it replaced.
/// </summary>
/// <remarks>
/// <para>
/// <b>Not a command object, because neither of the editor's writes needs to be one.</b> Both are
/// "set this thing to that value" - a number at a byte offset, or a whole surface description -
/// so the thing that undoes one is <i>the same write with the value it had before</i>. There is
/// nothing to invert and no logic to keep in step: a change is two writes, and going backwards
/// means posting the other one.
/// </para>
/// <para>
/// That is the whole reason this is affordable now rather than a project of its own. The shape of
/// every write the editor makes was decided long before undo was, and it happened to be the shape
/// that makes undo plain data.
/// </para>
/// </remarks>
public abstract record Change
{
    /// <summary>What a menu reads: <c>Transform.translation.x</c>, or a material's name.</summary>
    public abstract string Name { get; }

    /// <summary>
    /// This change and a later one to the same values as one: what this one replaced, and what the
    /// later one asked for. Null when they are not to the same values, or are not the kind that folds.
    /// </summary>
    /// <remarks>
    /// Only what sets a value folds, because only that has a "before" the later one can do without:
    /// a drag's second frame starts from what its first wrote, and the value before the drag is
    /// the first's. An add, a removal, a rename or a switch is a thing done once.
    /// </remarks>
    internal virtual Change? Fold(Change later) => null;

    /// <summary>Whether it ends where it began, which only a fold brings about: undoing it would do nothing.</summary>
    /// <remarks>A color picked and put back with Escape; see <see cref="History.Record"/>.</remarks>
    internal virtual bool Unchanged => false;

    /// <summary>
    /// Whether what it changed stays changed when the game stops: a material file, saved as it is
    /// changed, which Stop does not put back. Every other change made while the game played is
    /// forgotten by Stop; see <see cref="History.ReturnTo"/>.
    /// </summary>
    internal virtual bool Lasting => false;

    /// <summary>Whether two writes are to the same value, whatever they write there.</summary>
    private protected static bool SameValue(FieldEdit one, FieldEdit other) =>
        one.Entity == other.Entity && one.Component == other.Component && one.Offset == other.Offset && one.Kind == other.Kind;
}

/// <summary>A number in a component, changed.</summary>
/// <param name="Before">The write that puts it back.</param>
/// <param name="After">The write a person asked for.</param>
/// <param name="Name">What a menu reads.</param>
public sealed record FieldChange(FieldEdit Before, FieldEdit After, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <summary>The entity this happened to, so undoing it can show what moved.</summary>
    public ulong Entity => After.Entity;

    /// <inheritdoc/>
    internal override Change? Fold(Change later) =>
        later is FieldChange next && SameValue(After, next.After) ? this with { After = next.After } : null;

    /// <inheritdoc/>
    internal override bool Unchanged => Before == After;
}

/// <summary>Several numbers in one component, changed together as one thing.</summary>
/// <remarks>
/// What an editor's row makes when one value on screen is several in the component - a rotation
/// typed as angles is the four numbers of a quaternion. Posted as one piece of work, so no frame
/// sees some of them new and the rest old, and undone as one.
/// </remarks>
/// <param name="Before">The writes that put them back.</param>
/// <param name="After">The writes a person asked for.</param>
/// <param name="Name">What a menu reads.</param>
public sealed record FieldsChange(IReadOnlyList<FieldEdit> Before, IReadOnlyList<FieldEdit> After, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <summary>The entity this happened to, so undoing it can show what moved.</summary>
    public ulong Entity => After[0].Entity;

    /// <inheritdoc/>
    internal override Change? Fold(Change later) =>
        later is FieldsChange next && next.After.Count == After.Count && After.Zip(next.After).All(pair => SameValue(pair.First, pair.Second))
            ? this with { After = next.After }
            : null;

    /// <inheritdoc/>
    internal override bool Unchanged => Before.SequenceEqual(After);
}

/// <summary>
/// Entities moved, turned or scaled by a handle in the Scene panel: each one's transform before,
/// and after.
/// </summary>
/// <remarks>
/// A drag of a handle writes every frame, and folds as a number dragged does: one entry from the
/// press to the release. Each transform is written whole, so one entry puts all of it back.
/// </remarks>
/// <param name="Before">The transforms that put them back.</param>
/// <param name="After">The transforms the handle gave them.</param>
/// <param name="Name">What a menu reads: <c>move Cube</c>, <c>rotate 3 entities</c>.</param>
public sealed record TransformChange(IReadOnlyList<Placed> Before, IReadOnlyList<Placed> After, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override Change? Fold(Change later) =>
        later is TransformChange next && next.After.Select(each => each.Entity).SequenceEqual(After.Select(each => each.Entity))
            ? this with { After = next.After }
            : null;

    /// <inheritdoc/>
    internal override bool Unchanged => Before.SequenceEqual(After);
}

/// <summary>A component added to an entity, and what Bevy put there along with it.</summary>
/// <remarks>
/// Undone by taking off everything the add put on - the component and whatever it required that
/// the entity did not already carry - which is only known once the engine has done it, so the
/// engine thread fills <paramref name="Brought"/> in as it goes.
/// </remarks>
/// <param name="Entity">Which entity.</param>
/// <param name="Component">The name the Add Component list gave, which finds it again.</param>
/// <param name="Brought">What the add put on, filled in when it is made.</param>
/// <param name="Title">What a menu reads after "add", in words; the component's name where none is given.</param>
/// <param name="Choices">
/// What it starts as other than its default, each an enum's path and its value as Bevy writes it,
/// set as it is put on: an image a background starts stretched. Null for its default.
/// </param>
public sealed record AddComponentChange(
    ulong Entity,
    string Component,
    AddedComponents Brought,
    string? Title = null,
    IReadOnlyList<KeyValuePair<string, string>>? Choices = null) : Change
{
    /// <inheritdoc/>
    public override string Name => $"add {Title ?? Component}";
}

/// <summary>What an add put on an entity, recorded on the engine thread as it happens.</summary>
/// <remarks>
/// What was there before is kept as well as what the add put on, because Bevy puts on some of what
/// it works out a frame later: a point light's bounding <c>Sphere</c> is inserted by a system after
/// the light is (bevy_light 0.19.1, <c>src/point_light.rs:191-206</c>). An undo takes off what the
/// add put on and whatever Bevy has worked out since that was not there before.
/// </remarks>
public sealed class AddedComponents
{
    private ComponentId[] _ids = [];
    private HashSet<uint> _before = [];

    /// <summary>The components the add put on; empty until it has been made.</summary>
    public IReadOnlyList<ComponentId> Ids => Volatile.Read(ref _ids);

    /// <summary>Whether the entity carried a component before the add.</summary>
    public bool HadBefore(ComponentId component) => Volatile.Read(ref _before).Contains(component.Value);

    internal void Record(HashSet<uint> before, ComponentId[] ids)
    {
        Volatile.Write(ref _before, before);
        Volatile.Write(ref _ids, ids);
    }

    /// <summary>The same add, with every component it names moved as <paramref name="moved"/> says.</summary>
    internal AddedComponents Moved(Func<uint, uint> moved)
    {
        var copy = new AddedComponents();
        copy.Record(
            [.. Volatile.Read(ref _before).Select(moved)],
            [.. Ids.Select(id => new ComponentId(moved(id.Value)))]);
        return copy;
    }
}

/// <summary>
/// Components taken off an entity, kept whole by the engine under <paramref name="Token"/> so that
/// undoing puts them back as they were.
/// </summary>
/// <param name="Entity">Which entity.</param>
/// <param name="Components">What was taken off and kept: the section somebody removed.</param>
/// <param name="Along">
/// What Bevy works out for them that went too, not kept, since putting the section back brings
/// them back fresh.
/// </param>
/// <param name="Title">What a menu reads after "remove".</param>
/// <param name="Token">What the engine keeps the values under; see <see cref="World.TakeComponents"/>.</param>
public sealed record RemoveComponentChange(
    ulong Entity,
    IReadOnlyList<ComponentId> Components,
    IReadOnlyList<ComponentId> Along,
    string Title,
    ulong Token) : Change
{
    /// <inheritdoc/>
    public override string Name => $"remove {Title}";
}

/// <summary>An enum in a component set to another value: another variant, or the same one holding other numbers.</summary>
/// <remarks>
/// A value and not an offset, because an enum has no offsets anybody can trust; see
/// <see cref="ComponentChoice"/>. Undone as a number is: by writing the value it had before.
/// </remarks>
/// <param name="Entity">Which entity.</param>
/// <param name="Component">Which of its components.</param>
/// <param name="Path">Where the enum is in it, or empty for a component that is one.</param>
/// <param name="Before">Its value before, as JSON as Bevy's reflection writes it.</param>
/// <param name="After">The value a person set.</param>
/// <param name="Name">What a menu reads.</param>
public sealed record ChoiceChange(ulong Entity, ComponentId Component, string Path, string Before, string After, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    /// <remarks>A number in the variant dragged is a change of the whole enum at every frame.</remarks>
    internal override Change? Fold(Change later) =>
        later is ChoiceChange next && (next.Entity, next.Component, next.Path) == (Entity, Component, Path)
            ? this with { After = next.After }
            : null;

    /// <inheritdoc/>
    internal override bool Unchanged => JsonText.Same.Equals(Before, After);
}

/// <summary>
/// A component edited in the Scene view by its handles, as its plugin changed it: the whole of it
/// before, and after (<see cref="World.SceneEdited"/>).
/// </summary>
/// <remarks>
/// Whole, because what a handle changes is the plugin's to say: a box's side dragged is its size
/// and its offset, a polygon's point added is its count and every point after it. A drag writes at
/// every frame and folds into one entry from the press to the release, as a number dragged does.
/// </remarks>
/// <param name="Entity">Which entity.</param>
/// <param name="Component">Which of its components.</param>
/// <param name="Before">Its bytes before.</param>
/// <param name="After">Its bytes as the handle left it.</param>
/// <param name="Name">What a menu reads: <c>edit Box Collider 2D</c>.</param>
public sealed record SceneEditChange(ulong Entity, ComponentId Component, byte[] Before, byte[] After, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override Change? Fold(Change later) =>
        later is SceneEditChange next && (next.Entity, next.Component) == (Entity, Component)
            ? this with { After = next.After }
            : null;

    /// <inheritdoc/>
    internal override bool Unchanged => Before.AsSpan().SequenceEqual(After);
}

/// <summary>
/// What a plugin's command in the Tools menu did to the world (<see cref="Schedule.ToolsMenu"/>):
/// undone by putting the world back as the command found it, and done again by putting it back as
/// the command left it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Whatever it did</b>, as a command can do anything, so neither it nor whoever wrote it says
/// what: the world is kept as it runs (<see cref="World.Snapshot"/>), and it is a change only if
/// the world holds anything otherwise after (<see cref="WorldSnapshot.Changed"/>). A command that
/// only says something in the logs is no change, and leaves the scene as it was saved.
/// </para>
/// <para>
/// Forgotten by a reload of the game's scripts, with what came before it, since what it keeps of
/// their components is of the components as they were; see <see cref="History.Move"/>.
/// </para>
/// </remarks>
/// <param name="Name">What a menu reads: the command's name, <c>Bake Roads</c>.</param>
/// <param name="Kept">The world on the side of it the history is not on.</param>
public sealed record ToolChange(string Name, KeptWorld Kept) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;
}

/// <summary>
/// The world as a Tools command found it while it is done, or as it left it while it is undone:
/// one copy at a time, of the side the world is not on; see <see cref="ToolChange"/>.
/// </summary>
public sealed class KeptWorld
{
    private WorldSnapshot _other;

    /// <summary>Keeps the world as a command found it, once the command has changed it.</summary>
    public KeptWorld(WorldSnapshot found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _other = found;
    }

    /// <summary>
    /// Puts the world back as it is kept, and keeps the world as it was instead, all but
    /// <paramref name="except"/>, which are left as they are either way. Engine thread.
    /// </summary>
    /// <returns>What putting it back did: which entities came back as others.</returns>
    internal SnapshotRestore Swap(World world, ReadOnlySpan<ulong> except)
    {
        WorldSnapshot now = world.Snapshot(except);
        SnapshotRestore restored;
        try
        {
            restored = _other.Restore();
        }
        catch
        {
            now.Dispose();
            throw;
        }

        _other.Dispose();
        _other = now;
        return restored;
    }
}

/// <summary>An entity renamed, named for the first time, or left without a name.</summary>
/// <param name="Entity">Which entity.</param>
/// <param name="Before">What it was called, or null if nothing named it.</param>
/// <param name="After">What it is called now, or null to take its name away.</param>
public sealed record NameChange(ulong Entity, string? Before, string? After) : Change
{
    /// <inheritdoc/>
    public override string Name => "rename";
}

/// <summary>An entity switched on or off, and what is under it with it.</summary>
/// <param name="Entity">Which entity.</param>
/// <param name="Before">Whether it was switched on itself.</param>
/// <param name="After">Whether it is now.</param>
public sealed record ActiveChange(ulong Entity, bool Before, bool After) : Change
{
    /// <inheritdoc/>
    public override string Name => After ? "switch on" : "switch off";
}

/// <summary>Whether an entity is drawn, set from its eye: Bevy's <c>Visibility</c> on it.</summary>
/// <param name="Entity">Which entity.</param>
/// <param name="Before">What it was set to, or null where it had no <c>Visibility</c>, which undoing takes off again.</param>
/// <param name="After">What it is set to now.</param>
public sealed record VisibilityChange(ulong Entity, EntityVisibility? Before, EntityVisibility After) : Change
{
    /// <inheritdoc/>
    public override string Name => After switch
    {
        EntityVisibility.Hidden => "hide",
        EntityVisibility.Visible => "show under a hidden parent",
        _ => "show",
    };
}

/// <summary>
/// The layer an entity is on, set in its header - and where asked, the layer of everything under it,
/// which the header asks of whoever picks a layer for an entity with children.
/// </summary>
/// <param name="Entity">Which entity.</param>
/// <param name="Before">The layer it was on.</param>
/// <param name="After">The layer it is on now.</param>
/// <param name="Below">What under it was put on the layer too, every level down; empty for it alone.</param>
/// <param name="Were">The layers those were on, found as it is first done and given back as it is undone.</param>
public sealed record LayerChange(ulong Entity, int Before, int After, IReadOnlyList<ulong> Below, LayersWere Were) : Change
{
    /// <inheritdoc/>
    public override string Name => Below.Count > 0 ? "change layer of it and its children" : "change layer";
}

/// <summary>What was under an entity whose layer was set, on the layers they were on before: found once, as the change is first done.</summary>
public sealed class LayersWere
{
    /// <summary>Each by the id it had then, and its layer; null until the change is first done.</summary>
    internal Dictionary<ulong, int>? Layers { get; set; }
}

/// <summary>
/// An entity moved in the hierarchy - under another, or before a sibling - keeping where it is in
/// the world.
/// </summary>
/// <param name="Entity">Which entity.</param>
/// <param name="To">Where it was asked to go: its parent, zero for none, and the sibling it goes before, zero for last.</param>
/// <param name="From">What the move replaced, filled in when it is done; see <see cref="MovedFrom"/>.</param>
public sealed record MoveChange(ulong Entity, Placement To, MovedFrom From) : Change
{
    /// <inheritdoc/>
    /// <remarks>A paste of what was cut is named for the cut: <c>cut and paste Cube</c>.</remarks>
    public override string Name => Cut is null ? "move" : $"cut and paste {Cut}";

    /// <summary>
    /// Whether it keeps where it is in the world, rather than its transform as it is: a drag does;
    /// see <see cref="HierarchyViewModel.Paste"/> for a paste of what was cut.
    /// </summary>
    public bool KeepWorld { get; init; } = true;

    /// <summary>What the row read when it was cut, for a move that pastes what was cut; null for a drag.</summary>
    public string? Cut { get; init; }

    /// <summary>
    /// The scene it goes into where it goes to the top, as the entity it was pasted beside is in;
    /// null to stay in the scene it is in, as a drag does.
    /// </summary>
    public SceneId? Into { get; init; }
}

/// <summary>
/// What a move replaced, and what it made: learned from the world when it is done, since only the
/// engine knows where the entity was among siblings a panel may not be showing, and what keeping
/// it where it is in the world made of its transform.
/// </summary>
/// <remarks>
/// Filled in on the engine thread by the move, and read there by its undo and its redo, which come
/// after it in the same queue. An undo puts it back where it was with the transform it had, and a
/// redo puts it where it went with the one it was given, rather than working either out again, so
/// going back and forth moves it by nothing.
/// </remarks>
public sealed class MovedFrom
{
    /// <summary>Whether the move has been done, so what is here means anything.</summary>
    public bool Done { get; private set; }

    /// <summary>Where it was: its parent, and the sibling it came before.</summary>
    public Placement Was { get; private set; }

    /// <summary>Its transform before the move, or null for an entity with none.</summary>
    public Transform? Before { get; private set; }

    /// <summary>Its transform after it, which kept it where it was in the world.</summary>
    public Transform? After { get; private set; }

    /// <summary>The scene it was in, which an undo putting it back at the top puts it back in.</summary>
    public SceneId WasIn { get; private set; }

    /// <summary>Records what the move replaced and made, and the scene it was in. Engine thread.</summary>
    public void Record(Placement was, Transform? before, Transform? after, SceneId wasIn = default)
    {
        Was = was;
        Before = before;
        After = after;
        WasIn = wasIn;
        Done = true;
    }
}

/// <summary>
/// An entity made in the hierarchy: undone by taking it out of the world, and done again by making
/// it again.
/// </summary>
/// <remarks>
/// Its menu text names what was made: "Undo create Cube".
/// </remarks>
/// <param name="What">What was made.</param>
/// <param name="Called">What it was called, unique among the entities beside it.</param>
/// <param name="To">Where: its parent, zero for none, and the sibling it goes before, zero for last.</param>
/// <param name="Made">The entity it made, learned when it is done; see <see cref="MadeEntity"/>.</param>
/// <param name="At">
/// Where it is made at the top, in place of <see cref="NewEntity.Position"/>: the middle of the Scene
/// panel's view as it was made, so a redo makes it there again; null for its own place.
/// </param>
public sealed record CreateChange(NewEntity What, string Called, Placement To, MadeEntity Made, Vector3? At = null) : Change
{
    /// <inheritdoc/>
    public override string Name => $"create {Called}";
}

/// <summary>
/// The entity a creation made, learned from the world when it is done, and the one it was made as
/// before.
/// </summary>
/// <remarks>
/// <para>
/// <b>Done again, it is another entity.</b> Bevy gives an entity a new generation even when it
/// keeps its slot for somebody to spawn into again: <c>despawn_no_free</c> "still increases the
/// generation to differentiate different spawns of the same row" (bevy_ecs 0.19.1,
/// <c>src/world/entity_access/world_mut.rs:1598</c>). So what was done to it after it was
/// made, and is done again after it, names an entity that is no longer there; the editor records
/// the one it was as the one it is now, and follows every entity a change names from what it was
/// to what it is.
/// </para>
/// <para>
/// Filled in on the engine thread by the creation, and read there by its undo, its redo and
/// everything done again after it, which come after it in the same queue.
/// </para>
/// </remarks>
public sealed class MadeEntity
{
    private ulong _entity;
    private ulong _last;

    /// <summary>The entity it is now, or zero while it is not in the world.</summary>
    public ulong Entity => Volatile.Read(ref _entity);

    /// <summary>Records the entity it was made as. Engine thread.</summary>
    /// <returns>The one it was made as before, or zero the first time.</returns>
    internal ulong Record(ulong entity)
    {
        ulong before = _last;
        _last = entity;
        Volatile.Write(ref _entity, entity);
        return before;
    }

    /// <summary>Records that it was taken out of the world. Engine thread.</summary>
    internal void Gone() => Volatile.Write(ref _entity, 0);
}

/// <summary>
/// An entity deleted in the hierarchy, with everything under it: undone by putting all of it back
/// where it was, as it was, and done again by taking it out again.
/// </summary>
/// <remarks>
/// <para>
/// <b>The engine keeps what went</b>, under <paramref name="Token"/>, every value whole, as Stop
/// keeps a world's; see <see cref="World.TakeEntities"/>. What comes back is another entity, as a
/// creation done again is, which the editor follows every change to it to.
/// </para>
/// <para>
/// Its menu text is its name, as a creation's is: "Undo delete Cube 212".
/// </para>
/// </remarks>
/// <param name="Entity">Which entity.</param>
/// <param name="Title">What a menu reads after "delete": what the row read.</param>
/// <param name="Token">What the engine keeps it under.</param>
/// <param name="Taken">Where it was, and what it is back as, learned as it goes and comes back.</param>
public sealed record DeleteChange(ulong Entity, string Title, ulong Token, DeletedEntity Taken) : Change
{
    /// <inheritdoc/>
    public override string Name => $"delete {Title}";
}

/// <summary>
/// Where a deleted entity was, learned from the world as it goes, and the entity it is back as.
/// </summary>
/// <remarks>
/// Filled in on the engine thread by the delete and its undo, and read there by what comes after
/// them in the same queue; <see cref="Back"/> is read by the interface too, to pick it once it is
/// back.
/// </remarks>
public sealed class DeletedEntity
{
    private ulong _back;
    private ComponentId[] _components = [];

    /// <summary>Whether it has been taken out once, so what is here means anything.</summary>
    public bool Done { get; private set; }

    /// <summary>Where it was: its parent, and the sibling it came before.</summary>
    public Placement Was { get; private set; }

    /// <summary>The entity it is back as, or zero while it is deleted.</summary>
    public ulong Back => Volatile.Read(ref _back);

    /// <summary>Every component what went carried, which the engine keeps the values of by id.</summary>
    public IReadOnlyList<ComponentId> Components => Volatile.Read(ref _components);

    /// <summary>Records where it was and what it carried as it went. Engine thread.</summary>
    internal void Record(Placement was, IReadOnlyList<ComponentId> components)
    {
        Was = was;
        Done = true;
        Volatile.Write(ref _components, [.. components]);
        Volatile.Write(ref _back, 0);
    }

    /// <summary>Records the entity it came back as. Engine thread.</summary>
    internal void Returned(ulong entity) => Volatile.Write(ref _back, entity);
}

/// <summary>
/// An instance of a prefab unpacked in the hierarchy: its entities made the scene's own, each
/// instance it held left one of its own unless <paramref name="Completely"/>; undone, it is the
/// instance it was. See <see cref="Abyss.Core.Scenes.PrefabUnpack"/>.
/// </summary>
/// <param name="Entity">The instance's root.</param>
/// <param name="Title">What the hierarchy calls it, for what the change is called.</param>
/// <param name="Completely">Whether the instances it held are unpacked too.</param>
/// <param name="Unpacked">What unpacking it took and gave, learned as it is done.</param>
public sealed record UnpackChange(ulong Entity, string Title, bool Completely, UnpackedInstance Unpacked) : Change
{
    /// <inheritdoc/>
    public override string Name => Completely ? $"unpack {Title} completely" : $"unpack {Title}";
}

/// <summary>
/// What an instance changed of its prefab in one field taken back, as the teal mark on the field's
/// row offers: the instance built again without the change; undone, built again with it. See
/// <see cref="Abyss.Core.Scenes.SceneFile.Revert(Abyss.Core.World, ulong, string, string, Abyss.Core.AssetDatabase, Abyss.Core.Scenes.IPrefabSource, Abyss.Core.Scenes.SceneWriting)"/>.
/// </summary>
/// <param name="Entity">The entity whose field it is.</param>
/// <param name="Component">The component's name.</param>
/// <param name="Field">The field's name, or what the names of several begin with.</param>
/// <param name="Title">What the row is called, for what the change is called.</param>
/// <param name="Reverted">What taking it back wrote, learned as it is done.</param>
public sealed record RevertChange(ulong Entity, string Component, string Field, string Title, RevertedInstance Reverted) : Change
{
    /// <inheritdoc/>
    public override string Name => $"revert {Title}";
}

/// <summary>
/// What an instance did of its prefab taken back from its Overrides list - a component it changed,
/// one it added, an entity it added - or all of it, as Revert All does: the instance built again
/// without it; undone, built again with it. See <see cref="Abyss.Core.Scenes.SceneFile.Revert(Abyss.Core.World, ulong, Abyss.Core.Scenes.PrefabOverride?, Abyss.Core.AssetDatabase, Abyss.Core.Scenes.IPrefabSource, Abyss.Core.Scenes.SceneWriting)"/>.
/// </summary>
/// <param name="Root">The instance's top entity.</param>
/// <param name="Item">What is taken back, or null for all of it.</param>
/// <param name="Title">What it is, for what the change is called: <c>Lid's Transform</c>.</param>
/// <param name="Reverted">What taking it back wrote, learned as it is done.</param>
public sealed record RevertOverrideChange(ulong Root, Abyss.Core.Scenes.PrefabOverride? Item, string Title, RevertedInstance Reverted) : Change
{
    /// <inheritdoc/>
    public override string Name => $"revert {Title}";
}

/// <summary>
/// What an instance did of its prefab applied to it, or to the one it is a variant of: the prefab's
/// file written with it, and every instance of it brought up to date; undone, the file as it was, and
/// the instance built again with what it did. See <see cref="Abyss.Core.Scenes.SceneFile.ApplyTo"/>.
/// </summary>
/// <param name="Root">The instance's top entity.</param>
/// <param name="Item">What is applied, or null for all of it.</param>
/// <param name="Into">The prefab it is applied to.</param>
/// <param name="Title">What it is and where it goes, for what the change is called: <c>Position to Chest</c>.</param>
/// <param name="Applied">What applying it wrote, learned as it is done.</param>
public sealed record ApplyChange(ulong Root, Abyss.Core.Scenes.PrefabOverride? Item, AssetGuid Into, string Title, AppliedPrefab Applied) : Change
{
    /// <inheritdoc/>
    public override string Name => $"apply {Title}";
}

/// <summary>What applying a change of an instance wrote: what writes the prefab's file again, either way.</summary>
/// <remarks>Filled in on the engine thread by the apply, and read there by its undo and redo.</remarks>
public sealed class AppliedPrefab
{
    /// <summary>The file as it was and is, and the instance as it was, or null while it has not been applied.</summary>
    public Abyss.Core.Scenes.PrefabApplied? Done { get; internal set; }
}

/// <summary>What taking back a change of an instance wrote: what builds it again, either way.</summary>
/// <remarks>Filled in on the engine thread by the revert, and read there by its undo and redo.</remarks>
public sealed class RevertedInstance
{
    /// <summary>The instance as it was and as it is, or null while it has not been taken back.</summary>
    public Abyss.Core.Scenes.PrefabReverted? Done { get; internal set; }
}

/// <summary>What unpacking an instance took and gave: what packs it again.</summary>
/// <remarks>Filled in on the engine thread by the unpack, and read there by its undo.</remarks>
public sealed class UnpackedInstance
{
    /// <summary>What it took and gave, or null while it has not been unpacked.</summary>
    public Abyss.Core.Scenes.Unpacked? Done { get; internal set; }
}

/// <summary>
/// An entity duplicated in the hierarchy, with everything under it: undone by taking the copy out
/// of the world, as a delete takes an entity, and done again by putting it back where it was, as a
/// delete's undo does.
/// </summary>
/// <remarks>
/// <para>
/// <b>The copy is made once.</b> The engine keeps the entity and what is under it where they are,
/// and puts what it kept back as new entities beside them (<see cref="World.KeepEntities"/>); after
/// that the copy is what is taken and put back, under <paramref name="Token"/>, every value whole,
/// so a redo brings back the copy as it was, not a copy of the original as it is then.
/// </para>
/// <para>
/// Its menu text is its name, as a delete's is: "Undo duplicate Cube".
/// </para>
/// </remarks>
/// <param name="Entity">The entity copied.</param>
/// <param name="Title">What a menu reads after "duplicate": what the row read.</param>
/// <param name="Called">
/// What the copy is called, unique among the entities beside it; null for a copy of an entity with no
/// name, which has none either.
/// </param>
/// <param name="Token">What the engine keeps the copy under, while it is undone.</param>
/// <param name="Copy">The copy, and where it was, learned as it is made, taken and put back.</param>
public sealed record DuplicateChange(ulong Entity, string Title, string? Called, ulong Token, CopiedEntity Copy) : Change
{
    /// <inheritdoc/>
    public override string Name => $"duplicate {Title}";

    /// <summary>
    /// The copy this one goes before, of an entity duplicated with it under the same parent; null for
    /// right after what it copies.
    /// </summary>
    /// <remarks>
    /// Several entities duplicated together under one parent have their copies after the last of
    /// them, in their order, each copy after the one before it: the last one's copy goes right after
    /// it, and each before it goes before the copy of the one after it; see
    /// <see cref="HierarchyViewModel.Duplicate"/>.
    /// </remarks>
    public CopiedEntity? Before { get; init; }
}

/// <summary>
/// The copy a duplicate made, learned from the world as it is made, and what taking it out again
/// learned: where it was and what it carried.
/// </summary>
/// <remarks>
/// Filled in on the engine thread, and read there by what comes after it in the same queue;
/// <see cref="Entity"/> is read by the interface too, to pick the copy once it is there.
/// </remarks>
public sealed class CopiedEntity
{
    private ulong _entity;

    /// <summary>Whether the copy has been made, so that doing it again puts it back rather than copying.</summary>
    public bool Done { get; private set; }

    /// <summary>The copy as it is now, or zero while it is not in the world.</summary>
    public ulong Entity => Volatile.Read(ref _entity);

    /// <summary>Where the copy was and what it carried, when an undo took it out.</summary>
    public DeletedEntity Taken { get; } = new();

    /// <summary>Records the entity the copy is, made or put back. Engine thread.</summary>
    internal void Made(ulong entity)
    {
        Done = true;
        Volatile.Write(ref _entity, entity);
    }

    /// <summary>Records that the copy was taken out of the world. Engine thread.</summary>
    internal void Gone() => Volatile.Write(ref _entity, 0);
}

/// <summary>
/// What was copied, pasted in the hierarchy by Paste or Paste as Child: a copy of it and everything
/// under it as they were when they were copied, last under where it goes. Undone by taking the copy
/// out of the world, and done again by putting it back where it was, as a duplicate is.
/// </summary>
/// <remarks>Its menu text names what was copied, as a duplicate's does: "Undo paste Cube".</remarks>
/// <param name="Title">What a menu reads after "paste": what the row copied read.</param>
/// <param name="Called">
/// What the copy is called: its name, or that numbered where the entities beside it already have
/// it; null for a copy of an entity with no name.
/// </param>
/// <param name="Parent">What it goes under, last among what is there; zero for the top.</param>
/// <param name="KeepWorld">
/// Whether the copy is where what was copied was in the world when it was copied, rather than
/// holding the transform it held.
/// </param>
/// <param name="From">What was copied, and what the engine keeps it under.</param>
/// <param name="Token">What the engine keeps the copy under, while it is undone.</param>
/// <param name="Copy">The copy, and where it was, learned as it is made, taken and put back.</param>
public sealed record PasteChange(
    string Title,
    string? Called,
    ulong Parent,
    bool KeepWorld,
    Clipboard From,
    ulong Token,
    CopiedEntity Copy) : Change
{
    /// <inheritdoc/>
    public override string Name => $"paste {Title}";

    /// <summary>
    /// The scene a copy pasted at the top goes into: the scene of the entity it was pasted beside, or
    /// null for the scene the editor makes what it makes in. A copy pasted under an entity is in that
    /// one's scene.
    /// </summary>
    public SceneId? Into { get; init; }
}

/// <summary>
/// Several changes made at once, as one: what a person did to every entity picked in the hierarchy -
/// dragged, cut and pasted, pasted, duplicated or deleted together - done in order, and undone the
/// other way round, the last first.
/// </summary>
/// <remarks>
/// <para>
/// <b>One entry</b>, holding every entity picked, so one undo takes back what was done to all of
/// them together.
/// </para>
/// <para>
/// <b>Undone last first</b>, so that where each was is where it was when it went: an entity deleted
/// after its neighbor was deleted records the place beside what is left, and is put back there before
/// its neighbor is put back beside it.
/// </para>
/// </remarks>
/// <param name="Changes">Each change, in the order it is done.</param>
/// <param name="Title">What a menu reads: <c>delete 3 entities</c>.</param>
public sealed record ManyChange(IReadOnlyList<Change> Changes, string Title) : Change
{
    /// <inheritdoc/>
    public override string Name => Title;

    /// <summary>The changes as one, or the one alone when there is only one.</summary>
    /// <param name="changes">Each change, in the order it is done.</param>
    /// <param name="done">What was done to them, for the menu: <c>delete</c>.</param>
    internal static Change Of(IReadOnlyList<Change> changes, string done) =>
        changes.Count == 1 ? changes[0] : new ManyChange(changes, $"{done} {changes.Count} entities");

    /// <inheritdoc/>
    /// <remarks>
    /// <para>
    /// A number dragged on several entities at once is a change of all of them at every frame, and
    /// folds as one of them alone does: each of the later's changes into the one it goes further
    /// with, keeping what that one replaced.
    /// </para>
    /// <para>
    /// <b>One the first had none for joins it</b>, what it replaced being what that entity held
    /// before the drag: a drag that starts from where one of them already was leaves it alone at
    /// the first frame and moves it from the second. Nothing folds unless one of them goes further
    /// with one of the first's: a later change of something else is a change of its own.
    /// </para>
    /// </remarks>
    internal override Change? Fold(Change later)
    {
        IReadOnlyList<Change> next = later is ManyChange many ? many.Changes : [later];
        var folded = new List<Change>(Changes);
        bool further = false;

        foreach (Change each in next)
        {
            int at = folded.FindIndex(change => change.Fold(each) is not null);
            if (at >= 0)
            {
                folded[at] = folded[at].Fold(each)!;
                further = true;
            }
            else
            {
                folded.Add(each);
            }
        }

        return further ? this with { Changes = folded } : null;
    }

    /// <inheritdoc/>
    internal override bool Unchanged => Changes.All(change => change.Unchanged);
}

/// <summary>A surface, changed.</summary>
/// <param name="Before">The description it had.</param>
/// <param name="After">The description a person asked for.</param>
/// <param name="Name">What a menu reads.</param>
/// <param name="File">
/// The material file it was read out of, by its path under the asset root, or empty for any other:
/// found again by its path when it is undone or done again, since a file switched between Bevy's
/// own surface and a shader since is another material; and kept by Stop, see <see cref="Change.Lasting"/>.
/// </param>
public sealed record SurfaceChange(MaterialEdit Before, MaterialEdit After, string Name, string File = "") : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override Change? Fold(Change later) =>
        later is SurfaceChange next && next.After.Material == After.Material ? this with { After = next.After } : null;

    /// <inheritdoc/>
    internal override bool Unchanged => Before.Material == After.Material && Before.Spec.Matches(After.Spec);

    /// <inheritdoc/>
    internal override bool Lasting => File.Length > 0;
}

/// <summary>A value of a material running a shader, changed.</summary>
/// <param name="Before">The write that puts it back.</param>
/// <param name="After">The write a person asked for.</param>
/// <param name="Name">What a menu reads.</param>
/// <param name="File">The material file it was read out of, or empty; as <see cref="SurfaceChange.File"/>.</param>
public sealed record ShaderValueChange(ShaderValueEdit Before, ShaderValueEdit After, string Name, string File = "") : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override Change? Fold(Change later) =>
        later is ShaderValueChange next && next.After.Material == After.Material && next.After.Name == After.Name
            ? this with { After = next.After }
            : null;

    /// <inheritdoc/>
    internal override bool Unchanged => Before.Material == After.Material && Before.Words.SequenceEqual(After.Words);

    /// <inheritdoc/>
    internal override bool Lasting => File.Length > 0;
}

/// <summary>How a material running a shader is drawn, changed: over what is behind it, or from which sides.</summary>
/// <param name="Before">What puts it back.</param>
/// <param name="After">What a person picked.</param>
/// <param name="Name">What a menu reads.</param>
/// <param name="File">The material file it was read out of, or empty; as <see cref="SurfaceChange.File"/>.</param>
public sealed record ShaderDrawChange(ShaderDrawEdit Before, ShaderDrawEdit After, string Name, string File = "") : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override bool Unchanged => Before == After;

    /// <inheritdoc/>
    internal override bool Lasting => File.Length > 0;
}

/// <summary>
/// A material file written as a whole: its shader picked, or an image given to one of its slots.
/// </summary>
/// <remarks>
/// <b>What the file said, and what it says now</b>, rather than a write to the material: picking a
/// shader can make it another kind of material, which only reading the file again can do, and
/// what the file says that the new shader does not take is kept in it.
/// </remarks>
/// <param name="Path">The file, by its path under the asset root.</param>
/// <param name="Before">What it said.</param>
/// <param name="After">What it says now.</param>
/// <param name="Name">What a menu reads.</param>
public sealed record MaterialFileChange(string Path, string Before, string After, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override bool Lasting => true;
}

/// <summary>One entity's mesh before it was given another, for <see cref="MeshChange"/>.</summary>
/// <param name="Entity">The entity.</param>
/// <param name="Mesh">
/// What it carried; <c>default</c> for a mesh the engine did not make, or none. Given back by its
/// id: a mesh is kept as long as whatever loaded it holds it, which a scene does while it is open.
/// </param>
public readonly record struct Meshed(ulong Entity, MeshId Mesh);

/// <summary>What each entity given a mesh carried before, which only the engine thread can say.</summary>
/// <remarks>
/// Filled in on the engine thread each time the change is done, and read there by its undo, which
/// comes after it in the same queue.
/// </remarks>
public sealed class MeshedFrom
{
    /// <summary>What each carried; empty until the change is done.</summary>
    public IReadOnlyList<Meshed> Before { get; private set; } = [];

    /// <summary>Records what the change replaced. Engine thread.</summary>
    public void Record(IReadOnlyList<Meshed> before) => Before = before;
}

/// <summary>Entities given a mesh: picked in the inspector's Mesh slot, or a model dropped on it.</summary>
/// <remarks>Only an entity that carries a <c>Mesh3d</c> is given one; what it is drawn with stays.</remarks>
/// <param name="Entities">Who is given it.</param>
/// <param name="Key">The mesh, as a scene names it: a built-in mesh's name, or a model's mesh's path and label.</param>
/// <param name="From">What each carried, once it has been done.</param>
/// <param name="Name">What a menu reads.</param>
public sealed record MeshChange(IReadOnlyList<ulong> Entities, string Key, MeshedFrom From, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;
}

/// <summary>One entity's material before it was given another, for <see cref="AssignChange"/>.</summary>
/// <param name="Entity">The entity.</param>
/// <param name="Material">What it was drawn with.</param>
/// <param name="File">
/// The material file that was, by its path under the asset root, or empty for any other: read
/// again by its path, since a file whose shader changes since is another material.
/// </param>
public readonly record struct Drawn(ulong Entity, MaterialId Material, string File);

/// <summary>
/// What each entity given a material was drawn with before, which only the engine thread can say.
/// </summary>
/// <remarks>
/// Filled in on the engine thread the first time the change is done, and read there by its undo,
/// which comes after it in the same queue, as <see cref="MovedFrom"/> is.
/// </remarks>
public sealed class AssignedFrom
{
    /// <summary>What each was drawn with; empty until the change is done, and for one not drawn.</summary>
    public IReadOnlyList<Drawn> Before { get; private set; } = [];

    /// <summary>Records what the change replaced. Engine thread.</summary>
    public void Record(IReadOnlyList<Drawn> before) => Before = before;
}

/// <summary>Entities given a material file's material: dropped on them, or picked for them.</summary>
/// <remarks>
/// Only an entity drawn with something is given one: a material is what a mesh is drawn with, and
/// an entity with no mesh has nothing to draw.
/// </remarks>
/// <param name="Entities">Who is given it.</param>
/// <param name="File">The material file, by its path under the asset root.</param>
/// <param name="From">What each was drawn with, once it has been done.</param>
/// <param name="Name">What a menu reads.</param>
public sealed record AssignChange(IReadOnlyList<ulong> Entities, string File, AssignedFrom From, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;
}

/// <summary>
/// What a person has done, and how to take it back.
/// </summary>
/// <remarks>
/// <para>
/// <b>It holds plain data and applies nothing.</b> Which write to post, on which thread, is the
/// editor's business; this decides only what the two stacks contain and raises a change when one
/// of them should be replayed, so it is tested with no engine behind it.
/// </para>
/// <para>
/// <b>A drag is one entry.</b> A number dragged is written at every frame it moves, so that the
/// world moves with it, and each write is a change; recorded one by one, taking a drag back would
/// be Ctrl+Z pressed once for every frame it lasted. So a change made while the control that made
/// the last one is still held, to the same values, folds into it: the entry keeps what the first
/// replaced and takes what the latest asked for. So a drag, from the press to the release, is one
/// undo, however long it is held still, and two drags in quick succession are two. Which control
/// is held is the panel's to say, through <see cref="Hold"/>.
/// </para>
/// <para>
/// The controls that are <i>not</i> in here are the ones that move a view rather than the world -
/// the camera distance - and Play, Pause and Step, for the same reason no editor undoes scrolling.
/// </para>
/// </remarks>
public sealed class History : ObservableObject
{
    /// <summary>How many changes are remembered before the oldest is forgotten.</summary>
    /// <remarks>
    /// A bound rather than a budget: an editor left open for a day would otherwise hold every
    /// number anybody typed. Two hundred is far past what anybody reaches for and small enough
    /// that the list costs nothing.
    /// </remarks>
    public const int Depth = 200;

    private readonly List<Change> _done = [];
    private readonly List<Change> _undone = [];

    /// <summary>The last entry, for as long as the control that made it is held; see <see cref="Hold"/>.</summary>
    private Change? _open;

    /// <summary>The control that made <see cref="_open"/>, or zero until the end of the frame it was made in.</summary>
    private uint _openBy;

    /// <summary>
    /// How many changes the world is past where it was last saved: one more for each done or done
    /// again, one fewer for each undone, so below zero after undoing past it. See <see cref="Unsaved"/>.
    /// </summary>
    private int _sinceSaved;

    /// <summary>Whether where it was saved cannot be come back to by undoing or doing again; see <see cref="Unsaved"/>.</summary>
    private bool _lost;

    /// <summary>Creates an empty history.</summary>
    public History()
    {
        Undo = new RelayCommand(StepBack, () => CanUndo);
        Redo = new RelayCommand(StepForward, () => CanRedo);
    }

    /// <summary>Asks for a change to be applied, forwards or backwards.</summary>
    /// <remarks>
    /// The second argument is the direction: <see langword="true"/> to do it again,
    /// <see langword="false"/> to put it back.
    /// </remarks>
    public event Action<Change, bool>? Replay;

    /// <summary>Takes back the last change.</summary>
    public RelayCommand Undo { get; }

    /// <summary>Does the last undone change again.</summary>
    public RelayCommand Redo { get; }

    /// <summary>Whether there is anything to take back.</summary>
    public bool CanUndo => _done.Count > 0;

    /// <summary>Whether there is anything to do again.</summary>
    public bool CanRedo => _undone.Count > 0;

    /// <summary>What the undo menu item reads.</summary>
    /// <remarks>
    /// Named rather than bare, because "Undo" alone asks a person to remember what they did and
    /// "Undo metallic" does not. It is the one place the editor says what a change <i>was</i>.
    /// </remarks>
    public string UndoName => CanUndo ? $"Undo {_done[^1].Name}" : "Undo";

    /// <summary>What the redo menu item reads.</summary>
    public string RedoName => CanRedo ? $"Redo {_undone[^1].Name}" : "Redo";

    /// <summary>How many changes are remembered.</summary>
    public int Count => _done.Count;

    /// <summary>Whether the world has changed since it was last saved, or opened.</summary>
    /// <remarks>
    /// <para>
    /// <b>Where the history is, not whether anything was done.</b> Undoing back to where the scene
    /// was saved leaves nothing to save, and doing it again something: each change done counts one
    /// away from the save, and each undone one back. Doing something new after undoing past the save
    /// throws away the way back to it, as it throws away what could be done again, so nothing but
    /// another save makes it saved after that - nor after the oldest change on the way back to it is
    /// forgotten, past <see cref="Depth"/>.
    /// </para>
    /// <para>
    /// <b>A change that stays changed is not counted</b> - a material file's, saved to its file as
    /// it is made (<see cref="Change.Lasting"/>): saving the scene would not save it, and it is
    /// saved already.
    /// </para>
    /// <para>
    /// What changes the world without being a change in here says so through <see cref="MarkUnsaved"/>.
    /// </para>
    /// </remarks>
    public bool Unsaved => _lost || _sinceSaved != 0;

    /// <summary>
    /// A count that rises as the world changes through here - a change made, folded into the last,
    /// undone, done again, gone back to, marked - so two readings that are the same say nothing has
    /// changed between them; what a scene's backup goes by.
    /// </summary>
    public int Edits { get; private set; }

    /// <summary>Remembers a change a person just made.</summary>
    /// <remarks>
    /// <para>
    /// <b>Recording clears the redo stack</b>, which is the ordinary rule and is worth stating
    /// because the alternative is a branching history nobody asked for: once somebody has undone
    /// three things and then done something else, the three are not a future any more.
    /// </para>
    /// <para>
    /// <b>Or folds it into the last one</b>, when the control that made that one is still held and
    /// this is to the same values; see <see cref="Hold"/>.
    /// </para>
    /// <para>
    /// <b>A fold back to where the entry began forgets it</b>, as there is nothing left to take
    /// back: a color picked and then put back with Escape leaves no entry.
    /// </para>
    /// </remarks>
    /// <param name="change">What they did.</param>
    public void Record(Change change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (_open is { } open && _openBy != 0 && _done.Count > 0 && ReferenceEquals(open, _done[^1]) && open.Fold(change) is { } folded)
        {
            if (folded.Unchanged)
            {
                // Back where it began: there is nothing to take back, so there is no entry.
                Step(open, -1);
                _done.RemoveAt(_done.Count - 1);
                _open = null;
                _openBy = 0;
                Announce();
                return;
            }

            // Nothing a menu reads changes: the entry is the same one, going further.
            _done[^1] = folded;
            _open = folded;
            Edits++;
            return;
        }

        // Where it was saved, if that is ahead, goes with everything that could be done again.
        if (_sinceSaved < 0)
        {
            _lost = true;
        }

        _undone.Clear();
        _done.Add(change);
        Step(change, 1);

        if (_done.Count > Depth)
        {
            _done.RemoveAt(0);
        }

        _open = change;
        _openBy = 0;
        Announce();
    }

    /// <summary>Says which control is held at the end of a frame: zero for none. Interface thread.</summary>
    /// <remarks>
    /// <para>
    /// Called by the panel once a frame, after everything in it has been drawn, with whatever
    /// number its toolkit gives the control a person is holding - pressing a number box, or typing
    /// into one - so long as a control keeps its number from one frame to the next and no two have
    /// the same. That is the one thing about a drag this layer cannot find out for itself.
    /// </para>
    /// <para>
    /// <b>An entry belongs to the control held when the frame it was made in ends</b>, not the one
    /// held when it was made, because a control can change a value in the frame it is taken, before
    /// the frame has said so: a slider jumps to where it was pressed. It stays open for the next
    /// change to fold into for as long as every frame after ends with that control still held.
    /// Letting go closes it, and so does taking another control, so two drags of the same box are
    /// two entries: the frame between them ended with nothing held. An undo closes it too, and so
    /// does Stop, through <see cref="ReturnTo"/>.
    /// </para>
    /// </remarks>
    /// <param name="control">The control held, or zero.</param>
    public void Hold(uint control)
    {
        if (_open is null)
        {
            return;
        }

        if (control == 0 || (_openBy != 0 && control != _openBy))
        {
            _open = null;
            _openBy = 0;
            return;
        }

        _openBy = control;
    }

    /// <summary>Forgets everything, which is what opening a different scene means.</summary>
    /// <remarks>
    /// An entry names an entity and a component id, and those mean something only in the world
    /// that issued them. Keeping a history across a scene being replaced would be keeping writes
    /// aimed at entities that no longer exist - refused if you are lucky, and aimed at whatever
    /// reused the slot if you are not.
    /// </remarks>
    public void Clear()
    {
        bool unsaved = Unsaved;
        _sinceSaved = 0;
        _lost = false;

        if (_done.Count == 0 && _undone.Count == 0)
        {
            if (unsaved)
            {
                Notify(nameof(Unsaved));
            }

            return;
        }

        _done.Clear();
        _undone.Clear();
        Announce();
    }

    /// <summary>Says the world is as it was saved, now: what a save does.</summary>
    /// <remarks>
    /// Closes the entry a held control is still adding to, so a drag going on through a save is two
    /// changes, the one saved and the one not.
    /// </remarks>
    public void Saved()
    {
        _open = null;
        _openBy = 0;

        if (!Unsaved)
        {
            return;
        }

        _sinceSaved = 0;
        _lost = false;
        Notify(nameof(Unsaved));
    }

    /// <summary>
    /// Says the world has changed in a way no change in here records - a prefab built into it - so
    /// it is unsaved until the next save, whatever is undone.
    /// </summary>
    public void MarkUnsaved()
    {
        Edits++;
        if (_lost)
        {
            return;
        }

        _lost = true;
        Notify(nameof(Unsaved));
    }

    /// <summary>What the history holds now, to come back to with <see cref="ReturnTo"/>.</summary>
    /// <remarks>
    /// Closes the entry a held control is still adding to, so nothing done after the mark folds
    /// into an entry from before it.
    /// </remarks>
    public Bookmark Mark()
    {
        _open = null;
        _openBy = 0;
        return new([.. _done], [.. _undone], _sinceSaved, _lost);
    }

    /// <summary>
    /// Puts the history back as it was at a <see cref="Mark"/>, forgetting what came since but what
    /// stays changed: see <see cref="Change.Lasting"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// What Stop does. Everything changed while the game played is put back, so a change recorded
    /// then is one whose "before" is gone - undoing it would write over the scene with a value from
    /// the middle of a game. And what was there when Play was pressed is still good, because the
    /// entities it names are the same entities, holding what they held then.
    /// </para>
    /// <para>
    /// <b>Except a material file's changes</b>, which Stop does not put back: each was saved to the
    /// file as it was made, and a material asset changed while the game plays stays changed. Those
    /// are kept after what was there, in the order they were made, so undoing goes back through
    /// them first; forgotten, an undo after Stop would take back a change from before Play, and with
    /// it, a surface being written whole, every change of the file made while the game played.
    /// What could be done again at the mark cannot be once one is kept, as after anything done.
    /// </para>
    /// </remarks>
    public void ReturnTo(Bookmark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        _open = null;

        var marked = new HashSet<Change>(mark.Done, ReferenceEqualityComparer.Instance);
        Change[] kept = [.. _done.Where(change => change.Lasting && !marked.Contains(change))];

        _done.Clear();
        _done.AddRange(mark.Done);
        _done.AddRange(kept);
        if (_done.Count > Depth)
        {
            _done.RemoveRange(0, _done.Count - Depth);
        }

        _undone.Clear();
        if (kept.Length == 0)
        {
            _undone.AddRange(mark.Undone);
        }

        // Nothing is saved while the game plays, so it is as far from the save as it was at the
        // mark: what was done since is put back, and what stays changed was never counted.
        _sinceSaved = mark.SinceSaved;
        _lost = mark.Lost;

        Announce();
    }

    /// <summary>
    /// Moves every entry that names a component registered again onto the component as it is now,
    /// and forgets what cannot be moved.
    /// </summary>
    /// <remarks>
    /// <para>
    /// What loading a game's rebuilt scripts does to the history. A game's component is registered
    /// again under the same name, and an entry holds the old one's id and its fields' offsets, so
    /// each is moved as the values were: a number to wherever its field is now, an add to the
    /// component it added, under the name it has now if it was renamed. A number whose field is gone
    /// cannot be undone, and nor can a component taken off, whose kept value is of the old one, or
    /// an entity deleted that carried one, or a copy an undo took out that did, duplicated or pasted,
    /// for the same reason.
    /// </para>
    /// <para>
    /// <b>What cannot be moved is forgotten with everything further from now than it</b> - older,
    /// for what can be undone, and further ahead, for what can be redone - so what is left still
    /// steps back and forward in the order it happened. Undoing past a hole would be putting back
    /// a world nobody ever had.
    /// </para>
    /// </remarks>
    /// <param name="moves">Each component registered again, and where its values went.</param>
    /// <param name="gone">Each component the rebuilt scripts no longer declare.</param>
    /// <returns>How many entries were forgotten.</returns>
    public int Move(IReadOnlyList<ComponentMove> moves, IReadOnlyCollection<ComponentId> gone)
    {
        ArgumentNullException.ThrowIfNull(moves);
        ArgumentNullException.ThrowIfNull(gone);

        if (moves.Count == 0 && gone.Count == 0)
        {
            return 0;
        }

        var moved = new Moving(moves.ToDictionary(move => move.From), [.. gone]);
        int ahead = moved.Carry(_undone);
        int forgotten = moved.Carry(_done) + ahead;

        // Where it was saved, if that is ahead, is gone if what led to it is.
        if (ahead > 0 && _sinceSaved < 0 && _undone.Count(change => !change.Lasting) < -_sinceSaved)
        {
            _lost = true;
        }

        Announce();
        return forgotten;
    }

    /// <summary>What a history held at one moment; see <see cref="Mark"/>.</summary>
    public sealed class Bookmark
    {
        internal Bookmark(Change[] done, Change[] undone, int sinceSaved, bool lost)
        {
            Done = done;
            Undone = undone;
            SinceSaved = sinceSaved;
            Lost = lost;
        }

        internal Change[] Done { get; }

        internal Change[] Undone { get; }

        internal int SinceSaved { get; }

        internal bool Lost { get; }

        /// <summary>Whether the world had changed since it was saved, at the mark: what it is again once the history goes back to it.</summary>
        public bool Unsaved => Lost || SinceSaved != 0;
    }

    private void StepBack()
    {
        if (_done.Count == 0)
        {
            return;
        }

        _open = null;

        Change change = _done[^1];
        _done.RemoveAt(_done.Count - 1);
        _undone.Add(change);
        Step(change, -1);

        Announce();
        Replay?.Invoke(change, false);
    }

    private void StepForward()
    {
        if (_undone.Count == 0)
        {
            return;
        }

        Change change = _undone[^1];
        _undone.RemoveAt(_undone.Count - 1);
        _done.Add(change);
        Step(change, 1);

        Announce();
        Replay?.Invoke(change, true);
    }

    /// <summary>Counts a change done, or undone, away from where it was saved or back, unless it stays changed.</summary>
    private void Step(Change change, int by)
    {
        if (!change.Lasting)
        {
            _sinceSaved += by;
        }
    }

    private void Announce()
    {
        Edits++;
        Notify(nameof(CanUndo));
        Notify(nameof(CanRedo));
        Notify(nameof(UndoName));
        Notify(nameof(RedoName));
        Notify(nameof(Count));
        Notify(nameof(Unsaved));
    }

    /// <summary>Moves entries onto components registered again; see <see cref="Move"/>.</summary>
    private sealed class Moving(Dictionary<ComponentId, ComponentMove> moves, HashSet<ComponentId> gone)
    {
        /// <summary>Moves what it can of one stack, and forgets the rest with everything further from now.</summary>
        /// <remarks>Both stacks end nearest now, so the first entry is the furthest from it either way.</remarks>
        public int Carry(List<Change> changes)
        {
            int forget = 0;

            for (int at = 0; at < changes.Count; at++)
            {
                if (Moved(changes[at]) is { } moved)
                {
                    changes[at] = moved;
                }
                else
                {
                    forget = at + 1;
                }
            }

            changes.RemoveRange(0, forget);
            return forget;
        }

        private Change? Moved(Change change) => change switch
        {
            FieldChange field => Moved(field.Before) is { } before && Moved(field.After) is { } after
                ? field with { Before = before, After = after }
                : null,
            FieldsChange fields => Moved(fields.Before) is { } before && Moved(fields.After) is { } after
                ? fields with { Before = before, After = after }
                : null,
            AddComponentChange add => add.Brought.Ids.Any(gone.Contains)
                ? null
                : add with { Component = Renamed(add.Component), Brought = add.Brought.Moved(Moved) },
            RemoveComponentChange remove => remove.Components.Concat(remove.Along).Any(Touched) ? null : remove,
            ChoiceChange choice => Touched(choice.Component) ? null : choice,

            // Bytes of a layout that may be no more.
            SceneEditChange edited => Touched(edited.Component) ? null : edited,

            // A whole world of components as they were, the scripts' among them.
            ToolChange => null,

            // What a delete kept is kept as it was, of the components as they were, as a removal's is;
            // and so is a copy an undo took out, duplicated or pasted.
            DeleteChange delete => delete.Taken.Components.Any(Touched) ? null : delete,
            DuplicateChange duplicate => duplicate.Copy.Taken.Components.Any(Touched) ? null : duplicate,
            PasteChange paste => paste.Copy.Taken.Components.Any(Touched) ? null : paste,

            // All of it or none: undoing part of what was done at once would put back a world nobody had.
            ManyChange many => Moved(many.Changes) is { } each ? many with { Changes = each } : null,
            _ => change,
        };

        private Change[]? Moved(IReadOnlyList<Change> changes)
        {
            var moved = new Change[changes.Count];

            for (int at = 0; at < changes.Count; at++)
            {
                if (Moved(changes[at]) is not { } change)
                {
                    return null;
                }

                moved[at] = change;
            }

            return moved;
        }

        private bool Touched(ComponentId component) => moves.ContainsKey(component) || gone.Contains(component);

        private uint Moved(uint component) =>
            moves.TryGetValue(new ComponentId(component), out ComponentMove? move) ? move.To.Value : component;

        /// <summary>
        /// What an add's component is called now: an add is done again by name, and a component
        /// renamed is found by its new one only.
        /// </summary>
        private string Renamed(string component) =>
            moves.Values.FirstOrDefault(move => string.Equals(move.FromName, component, StringComparison.Ordinal))?.ToName
            ?? component;

        private FieldEdit[]? Moved(IReadOnlyList<FieldEdit> edits)
        {
            var moved = new FieldEdit[edits.Count];

            for (int at = 0; at < edits.Count; at++)
            {
                if (Moved(edits[at]) is not { } edit)
                {
                    return null;
                }

                moved[at] = edit;
            }

            return moved;
        }

        private FieldEdit? Moved(FieldEdit edit)
        {
            if (gone.Contains(edit.Component))
            {
                return null;
            }

            if (!moves.TryGetValue(edit.Component, out ComponentMove? move))
            {
                return edit;
            }

            return move.Find(edit.Offset) is { } found
                ? edit with { Component = move.To, Offset = found.Offset, Kind = found.Kind }
                : null;
        }
    }
}

/// <summary>
/// The game's input actions, <c>settings/input.json</c>, as they were before and after one edit made
/// on Project Settings' Input page: undone and done by writing the file whole and telling the world,
/// as a controller's change is (<see cref="ControllerFileChange"/>). A playing game keeps what each
/// player has, and the change outlasts Stop.
/// </summary>
/// <param name="Before">The file's text before.</param>
/// <param name="After">Its text after.</param>
/// <param name="Name">What was done, for the Edit menu: <c>Rename Input Action</c>.</param>
/// <param name="Sets">Whether it sets a value - a dead zone, a priority - so that a drag of it is one change, folded as it goes.</param>
public sealed record InputFileChange(string Before, string After, string Name, bool Sets = false) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override bool Lasting => true;

    /// <inheritdoc/>
    internal override bool Unchanged => Before == After;

    /// <inheritdoc/>
    internal override Change? Fold(Change later) =>
        Sets && later is InputFileChange next && next.Sets && next.Name == Name ? this with { After = next.After } : null;
}

/// <summary>
/// A project's settings declared in code, their file, as it was before and after one edit made on
/// their page of Project Settings: undone and done by writing the file whole - or taking it away
/// where the project had none - and telling the world, as the input actions' change is
/// (<see cref="InputFileChange"/>). A drag is one change, folded as it goes, and the change outlasts
/// Stop.
/// </summary>
/// <param name="File">The settings' file under <c>settings</c>, without <c>.json</c>.</param>
/// <param name="Before">The file's text before; null where the project had none.</param>
/// <param name="After">Its text after.</param>
/// <param name="Name">What was done, for the Edit menu: the field, <c>Physics 2D.Gravity</c>.</param>
public sealed record SettingsFileChange(string File, string? Before, string After, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override bool Lasting => true;

    /// <inheritdoc/>
    internal override bool Unchanged => Before == After;

    /// <inheritdoc/>
    internal override Change? Fold(Change later) =>
        later is SettingsFileChange next && next.File == File && next.Name == Name ? this with { After = next.After } : null;
}

/// <summary>
/// An element's text made a string of the game's, filled from a string table's entry in the language
/// shown, or its own words again: done and undone by the element being localized as the other side
/// says, or no longer. What the Inspector's Localize does, with the entry it makes where there was none.
/// </summary>
/// <param name="Entity">The element.</param>
/// <param name="Before">The string it said before; null for its own words.</param>
/// <param name="After">The string it says after; null for its own words.</param>
public sealed record LocalizeChange(ulong Entity, StringKey? Before, StringKey? After) : Change
{
    /// <inheritdoc/>
    public override string Name => After is { } key ? $"localize as {key.Name}" : "stop localizing";
}

/// <summary>
/// A project's localization, its settings' file or one of its string tables, as it was before and
/// after one edit: undone and done by writing the file whole - or taking the settings' away where the
/// project had none - reading it again, and telling the world. The change outlasts Stop.
/// </summary>
/// <param name="Table">The string table's path under the assets; null for the settings.</param>
/// <param name="Before">The file's text before; null where the project had no settings.</param>
/// <param name="After">Its text after.</param>
/// <param name="Name">What was done, for the Edit menu: <c>Rename Entry (Menu)</c>.</param>
public sealed record LocalizationChange(string? Table, string? Before, string? After, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override bool Lasting => true;

    /// <inheritdoc/>
    internal override bool Unchanged => Before == After;
}

/// <summary>
/// A localized asset's file, <c>name.localized</c>, as it was before and after one edit made in its
/// inspector: undone and done by writing it whole, the worlds told the file each language shows.
/// </summary>
/// <param name="Path">The file, under the asset root.</param>
/// <param name="Before">Its text before.</param>
/// <param name="After">Its text after.</param>
/// <param name="Name">What was done, for the Edit menu: <c>flag.localized Russian</c>.</param>
public sealed record LocalizedFileChange(string Path, string Before, string After, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override bool Lasting => true;

    /// <inheritdoc/>
    internal override bool Unchanged => Before == After;
}

/// <summary>
/// A data asset's file, <c>name.asset</c>, as it was before and after one edit made in its inspector:
/// undone and done by writing it whole and having the world read it again, as an animation clip
/// file's change is (<see cref="AnimationClipFileChange"/>). A drag is one change, folded as it goes.
/// </summary>
/// <param name="Path">The file, under the asset root.</param>
/// <param name="Before">Its text before.</param>
/// <param name="After">Its text after.</param>
/// <param name="Name">What was done, for the Edit menu: the field, <c>Physics Material 2D.Friction</c>.</param>
public sealed record DataAssetFileChange(string Path, string Before, string After, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override bool Lasting => true;

    /// <inheritdoc/>
    internal override bool Unchanged => Before == After;

    /// <inheritdoc/>
    internal override Change? Fold(Change later) =>
        later is DataAssetFileChange next && next.Path == Path && next.Name == Name ? this with { After = next.After } : null;
}

/// <summary>
/// An animator controller's file as it was before and after one edit made in the Animator panel:
/// undone and done by writing it whole and having the world read it again, as a material file's
/// change is (<see cref="MaterialFileChange"/>).
/// </summary>
/// <param name="Path">The controller's path under the asset folder.</param>
/// <param name="Before">Its text before.</param>
/// <param name="After">Its text after.</param>
/// <param name="Name">What was done, for the Edit menu: <c>Walk condition</c>.</param>
public sealed record ControllerFileChange(string Path, string Before, string After, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override bool Lasting => true;
}

/// <summary>
/// A clip file as it was before and after one edit made in the Animation window or a clip's
/// inspector: undone and done by writing it whole and having the world read it again, as a
/// controller's change is (<see cref="ControllerFileChange"/>).
/// </summary>
/// <param name="Path">The clip's path under the asset folder.</param>
/// <param name="Before">Its text before.</param>
/// <param name="After">Its text after.</param>
/// <param name="Name">What was done, for the Edit menu: <c>coin frames moved</c>.</param>
public sealed record AnimationClipFileChange(string Path, string Before, string After, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override bool Lasting => true;

    /// <inheritdoc/>
    /// <remarks>A key recorded as a value on the canvas is dragged is one edit of the clip, the file as it was before the drag and as it is now.</remarks>
    internal override Change? Fold(Change later) =>
        later is AnimationClipFileChange next && next.Path == Path && next.Name == Name ? this with { After = next.After } : null;

    /// <inheritdoc/>
    internal override bool Unchanged => Before == After;
}

/// <summary>
/// Files written whole by one edit - a UI document's, from its inspector, and the script whose class
/// a rename renamed with it; a stylesheet's, from the Style Sheets panel or a rule's inspector - each
/// as it was before and after: undone and done by writing each again.
/// </summary>
/// <param name="Files">Each file written, on the ordinary filesystem, and its text before and after.</param>
/// <param name="Name">What was done, for the Edit menu: <c>a style sheet added to menu.ui</c>.</param>
public sealed record FilesChange(IReadOnlyList<FileText> Files, string Name) : Change
{
    /// <inheritdoc/>
    public override string Name { get; } = Name;

    /// <inheritdoc/>
    internal override bool Lasting => true;
}

/// <summary>A file written whole, on the ordinary filesystem, and its text before and after.</summary>
/// <param name="File">The file.</param>
/// <param name="Before">Its text before.</param>
/// <param name="After">Its text after.</param>
public readonly record struct FileText(string File, string Before, string After);
