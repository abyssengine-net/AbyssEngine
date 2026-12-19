using System.Diagnostics;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Turns a world into a snapshot, and a person's edit back into a write.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Capture"/> and both <see cref="Apply(World, FieldEdit)"/> overloads touch a
/// <see cref="World"/>, so they run on the engine thread, inside the frame callback, by posting. The
/// interface touches only <see cref="Latest"/>, <see cref="Selected"/> and the paging properties,
/// read and written through <see cref="Volatile"/> so a capture published on one thread is seen on
/// the other.
/// </para>
/// <para>
/// Nothing here knows any particular component. It asks an entity what it carries, asks the engine
/// for each component's name and field offsets, and reads each field at its offset. The offsets come
/// from the Rust compiler, never from a hand-written mirror: <c>Transform</c> stores translation,
/// rotation and scale at 16, 0 and 28 because rustc put the SIMD quaternion first.
/// </para>
/// <para>
/// A capture allocates, about a list per component and an array per field, ten times a second. A
/// pool would have the interface read buffers the engine thread is refilling, which is the bug this
/// design avoids; the cost is a few kilobytes a capture.
/// </para>
/// </remarks>
public sealed class WorldInspector
{
    /// <summary>What each component is called and where its fields are, asked once per component.</summary>
    /// <remarks>
    /// A component's name and layout cannot change while the world lives, so asking every capture
    /// would be paying for an answer that cannot have moved. The values do, and those are read
    /// fresh every time.
    /// </remarks>
    private readonly Dictionary<uint, Described> _described = [];

    /// <summary>What the inspected entity's components brought with them; reused by every capture.</summary>
    private readonly HashSet<uint> _required = [];

    /// <summary>The version of the world's animation events the last capture said; see <see cref="Events"/>.</summary>
    private int _eventsSaid = -1;
    private int _settingsSaid = -1;
    private int _kindsSaid = -1;
    private int _bakersSaid = -1;
    private int _importersSaid = -1;
    private int _wantsSaid;

    /// <summary>The version of the world's components the last capture said; see <see cref="Fields"/>.</summary>
    private int _fieldsSaid = -1;

    /// <summary>Whether the next capture should read what can be added; see <see cref="WantCatalog"/>.</summary>
    private int _wantCatalog;

    /// <summary>What every entity in an archetype carries, by name, asked once per archetype.</summary>
    /// <remarks>
    /// Bevy never removes an archetype or changes what one holds, so an answer cannot go stale while the
    /// world lives; a world of four hundred cubes has a few dozen archetypes, asked once each. Every row
    /// of an archetype shares its list, so a search can remember its answer per list instead of per
    /// entity. Like <see cref="_described"/>, this assumes one inspector watches one world, which holds:
    /// the editor keeps one world for its whole life, and opening a scene despawns into it.
    /// </remarks>
    private readonly Dictionary<uint, string[]> _archetypes = [];

    private EntityRow[] _page = [];
    private byte[] _bytes = new byte[256];
    private long _sequence;

    private InspectionSnapshot _latest = InspectionSnapshot.Empty;
    private ulong _selected;
    private ulong[] _also = [];

    /// <summary>Which of <see cref="Also"/> the next capture reads first; see <see cref="OthersBudget"/>.</summary>
    private int _nextOther;
    private int _skip;
    private int _take = 4096;

    /// <summary>The most recent capture. Safe to read from any thread.</summary>
    public InspectionSnapshot Latest => Volatile.Read(ref _latest);

    /// <summary>The entity to inspect, or zero for none.</summary>
    /// <remarks>
    /// Set from the interface, read by the next capture. It is cleared by <see cref="Capture"/> if
    /// the entity has gone, which is ordinary rather than exceptional: something else in the frame
    /// despawned it.
    /// </remarks>
    public ulong Selected
    {
        get => Volatile.Read(ref _selected);
        set => Volatile.Write(ref _selected, value);
    }

    /// <summary>
    /// The other entities picked with <see cref="Selected"/>, each read as it is, or empty for none.
    /// </summary>
    /// <remarks>
    /// Set from the interface, read by the next capture, as <see cref="Selected"/> is. One that has
    /// gone is left out of the capture rather than clearing anything: the hierarchy lets go of it
    /// when it next hears it is gone.
    /// </remarks>
    public IReadOnlyList<ulong> Also
    {
        get => Volatile.Read(ref _also);
        set => Volatile.Write(ref _also, value is null ? [] : [.. value]);
    }

    /// <summary>
    /// The most time a capture spends reading the other selected entities before leaving the rest to the
    /// next one; at least one is read each time.
    /// </summary>
    /// <remarks>
    /// A capture runs inside a frame. Four hundred entities selected with Ctrl+A, each read whole ten
    /// times a second, would make every sixth frame late by milliseconds. So each capture reads on from
    /// where the last stopped until this is spent, all of them are read within a few captures, and the
    /// panel keeps the last reading of any one skipped. Two milliseconds covers a few dozen, which is
    /// any selection made by hand; the panel shows what they share once each has been read.
    /// </remarks>
    internal TimeSpan OthersBudget { get; set; } = TimeSpan.FromMilliseconds(2);

    /// <summary>
    /// The material file picked in the Project panel, by its path under the asset root, whose
    /// material each capture reads as <see cref="InspectionSnapshot.File"/>; null for none.
    /// </summary>
    /// <remarks>
    /// Set from the interface, read by the next capture, as <see cref="Selected"/> is. Reading it
    /// loads it, as asking for it anywhere else would: one file, one material, so what the panel
    /// edits is what everything drawn with it is drawn with.
    /// </remarks>
    public string? MaterialFile
    {
        get => Volatile.Read(ref _materialFile);
        set => Volatile.Write(ref _materialFile, value);
    }

    private string? _materialFile;

    /// <summary>
    /// Asks the next capture to read every component that could be added, for the Add Component
    /// list. Any thread; the capture that reads it clears it.
    /// </summary>
    public void WantCatalog() => Volatile.Write(ref _wantCatalog, 1);

    /// <summary>How many entities to pass over before the page the list shows.</summary>
    public int Skip
    {
        get => Volatile.Read(ref _skip);
        set => Volatile.Write(ref _skip, Math.Max(0, value));
    }

    /// <summary>How many entities the page holds.</summary>
    /// <remarks>
    /// A page rather than everything, because the engine walks and sorts every entity in the world
    /// to produce a stable one. The total always reports the truth, so a page that is too small is
    /// visible rather than misleading.
    /// </remarks>
    public int Take
    {
        get => Volatile.Read(ref _take);
        set => Volatile.Write(ref _take, Math.Max(0, value));
    }

    /// <summary>
    /// Whether the entities of the UI documents the game shows are listed: as the hierarchy asks for
    /// the game's interface while it plays. Set from any thread; read as the world is read.
    /// </summary>
    public bool ShowInterface
    {
        get => Volatile.Read(ref _showInterface);
        set => Volatile.Write(ref _showInterface, value);
    }

    private bool _showInterface;

    /// <summary>
    /// What the picked entity holds otherwise than its prefab says, asked of the world as the editor
    /// reads it, its project and its prefabs; nothing is asked while none is set. See
    /// <see cref="Abyss.Core.Scenes.SceneFile.Differences"/>.
    /// </summary>
    public Func<World, ulong, Abyss.Core.Scenes.PrefabDifferences?>? Differences { get; set; }

    /// <summary>What <see cref="Differences"/> last said, of which entity, at which of its values: asked again only once they are others.</summary>
    private (ulong Entity, int Values, IReadOnlySet<string>? Changed, IReadOnlySet<string>? Added, IReadOnlyList<string>? Removed) _changed;

    /// <summary>Reads the world into a snapshot. Engine thread only.</summary>
    /// <param name="world">The world, reachable because this is running inside its frame.</param>
    /// <returns>The snapshot, which is also published as <see cref="Latest"/>.</returns>
    public InspectionSnapshot Capture(World world)
    {
        ArgumentNullException.ThrowIfNull(world);

        int take = Take;
        if (_page.Length < take)
        {
            _page = new EntityRow[take];
        }

        int skip = Skip;
        int written = world.Entities(skip, _page.AsSpan(0, take), out int total);

        var entities = new List<EntitySnapshot>(written);
        for (int i = 0; i < written; i++)
        {
            EntityRow row = _page[i];

            // A scene is an entity, and a heading rather than a row: it comes in Scenes, whichever
            // page it would have been on.
            if ((row.Flags & EntityKind.Scene) != 0)
            {
                continue;
            }

            // In a scene loading or unloading, which nothing can see: listed once it is shown, and no
            // more once it starts to go. Its heading says how far along it is.
            if ((row.Flags & EntityKind.Loading) != 0)
            {
                continue;
            }

            // Part of a UI document shown, which is the document's and not the scene's: listed only
            // while the hierarchy asks for the game's interface as it plays.
            if ((row.Flags & EntityKind.Ui) != 0 && !ShowInterface)
            {
                continue;
            }

            entities.Add(new EntitySnapshot(
                row.Id,
                row.Index,
                row.Generation,
                world.EntityName(row.Id),
                row.Parent,
                row.Flags,
                Carried(world, row.Archetype),
                row.Order,
                row.Scene));
        }

        SceneId[] made = world.Scenes();
        var scenes = new List<SceneSnapshot>(made.Length);
        foreach (SceneId scene in made)
        {
            scenes.Add(new SceneSnapshot(
                scene,
                world.SceneName(scene),
                world.ScenePath(scene),
                world.SceneLoader.StateOf(scene),
                world.SceneLoader.ProgressOf(scene)));
        }

        ulong selected = Selected;
        IReadOnlyList<ComponentSnapshot> components = [];
        MaterialSnapshot? material = null;
        string? name = null;
        AnimatorSnapshot? animator = null;
        AnimatorAbove? above = null;
        MeshSnapshot? mesh = null;
        System.Numerics.Vector2? spriteSize = null;
        (ulong Entity, string? Name) hider = (0, null);
        IReadOnlyList<SubEmitterSnapshot>? subEmitters = null;
        IReadOnlyList<string>? options = null;
        IReadOnlyList<string>? shapes = null;
        IReadOnlyList<(float Low, float High)>? ranges = null;

        if (selected != 0)
        {
            try
            {
                components = Read(world, selected);
                material = Surface(world, selected);
                mesh = Carried(world, selected);
                spriteSize = world.SpriteSize(selected);
                name = world.EntityName(selected);
                animator = Animated(world, selected, components);
                above = animator is null ? Above(world, selected) : null;
                hider = Hider(world, selected);
                subEmitters = SubEmittersOf(world, selected, components);
                options = OptionsOf(world, selected, components);
                bool shaped = components.Any(component => component.Name == BlendShapes.List);
                shapes = shaped ? world.BlendShapeNames(selected) : null;
                ranges = shaped ? world.BlendShapeRanges(selected) : null;
            }
            catch (AbyssException)
            {
                // The entity is gone. Clearing the selection here rather than throwing is what
                // makes despawning something while it is inspected a non-event.
                selected = 0;
                Selected = 0;
                components = [];
            }
        }

        long sequence = ++_sequence;
        List<InspectionSnapshot>? others = null;
        IReadOnlyList<ulong> also = selected == 0 ? [] : Also;
        long started = Stopwatch.GetTimestamp();
        _nextOther = also.Count == 0 ? 0 : _nextOther % also.Count;

        for (int read = 0; read < also.Count; read++)
        {
            int at = (_nextOther + read) % also.Count;
            if (read > 0 && Stopwatch.GetElapsedTime(started) > OthersBudget)
            {
                _nextOther = at;
                break;
            }

            ulong other = also[at];
            if (other == 0 || other == selected)
            {
                continue;
            }

            try
            {
                others ??= [];
                others.Add(new InspectionSnapshot(
                    sequence, other, total, skip, entities, Read(world, other), Surface(world, other), world.EntityName(other))
                {
                    Mesh = Carried(world, other),
                    SpriteSize = world.SpriteSize(other),
                });
            }
            catch (AbyssException)
            {
                // Gone, as the selected one can be; the hierarchy lets go of it when it hears.
            }
        }

        (IReadOnlySet<string>? changed, IReadOnlySet<string>? added, IReadOnlyList<string>? removed) = selected != 0 && Differences is { } differences
            ? ChangedOf(world, selected, components, differences)
            : (null, null, null);
        IReadOnlyList<string>? fields = Fields(world);
        var snapshot = new InspectionSnapshot(
            sequence,
            selected,
            total,
            skip,
            entities,
            components,
            material,
            name,
            Interlocked.Exchange(ref _wantCatalog, 0) == 1 ? world.AddableComponents() : null,
            others,
            MaterialFile is { } file ? Filed(world, file) : null,
            scenes,
            animator,
            Events(world),
            fields,
            mesh,
            spriteSize,
            hider.Entity,
            hider.Name,
            above,
            Settings(world),
            Kinds(world),
            Bakers(world),
            Wants(world),
            subEmitters,
            changed,
            added,
            removed,
            options,
            shapes,
            ranges,
            fields is null ? null : world.CurveTurns())
        {
            SettingsProblems = Problems(world),
            Importers = Importers(world),
        };

        Volatile.Write(ref _latest, snapshot);
        return snapshot;
    }

    /// <summary>
    /// What <paramref name="entity"/> holds otherwise than its prefab says, by <see cref="InspectionSnapshot.Changed"/>'s
    /// keys, the components it carries that its prefab does not give it, and those it gives that it
    /// took off: read again only where it is another entity, or its values are others, since reading it
    /// reads the prefab and describes the entity, ten times a second otherwise.
    /// </summary>
    private (IReadOnlySet<string>? Changed, IReadOnlySet<string>? Added, IReadOnlyList<string>? Removed) ChangedOf(World world, ulong entity, IReadOnlyList<ComponentSnapshot> components, Func<World, ulong, Abyss.Core.Scenes.PrefabDifferences?> differences)
    {
        int values = Stamp(components);
        if (_changed.Entity == entity && _changed.Values == values)
        {
            return (_changed.Changed, _changed.Added, _changed.Removed);
        }

        IReadOnlySet<string>? changed;
        IReadOnlySet<string>? added;
        IReadOnlyList<string>? removed;
        try
        {
            Abyss.Core.Scenes.PrefabDifferences? found = differences(world, entity);
            changed = found?.Changed.SelectMany(component => component.Fields.Select(field => $"{component.Name}/{field.Name}")).ToHashSet(StringComparer.Ordinal);
            added = found?.Added.ToHashSet(StringComparer.Ordinal);
            removed = found?.Removed;
        }
        catch (Exception error) when (error is AbyssException or IOException or UnauthorizedAccessException or Abyss.Core.Scenes.SceneFormatException)
        {
            // A prefab that cannot be read is no change of one to mark.
            (changed, added, removed) = (null, null, null);
        }

        _changed = (entity, values, changed, added, removed);
        return (changed, added, removed);
    }

    /// <summary>A number for what an entity's components hold, the same for the same values.</summary>
    private static int Stamp(IReadOnlyList<ComponentSnapshot> components)
    {
        var hash = new HashCode();
        foreach (ComponentSnapshot component in components)
        {
            hash.Add(component.Id.Value);
            foreach (FieldSnapshot field in component.Fields)
            {
                foreach (FieldValue value in field.Values)
                {
                    hash.Add(value);
                }
            }

            foreach (ChoiceSnapshot choice in component.Choices ?? [])
            {
                hash.Add(choice.Value);
            }
        }

        return hash.ToHashCode();
    }

    /// <summary>What above an entity hides it, and what it is called, as the hierarchy calls it; none where nothing does.</summary>
    private static (ulong Entity, string? Name) Hider(World world, ulong entity)
    {
        if (world.HiddenBy(entity) is not ulong above)
        {
            return (0, null);
        }

        return (above, Called(world, above));
    }

    /// <summary>What an entity is called, as the hierarchy calls it: its name, or its number.</summary>
    private static string Called(World world, ulong entity)
    {
        uint index = unchecked((uint)entity);
        uint generation = (uint)(entity >> 32);
        return world.EntityName(entity) ?? (generation == 0 ? $"#{index}" : $"#{index} v{generation}");
    }

    /// <summary>
    /// The sub-emitters of the Particle Emitter on <paramref name="entity"/>, which carries
    /// <paramref name="components"/>: each by what it is called and what fires it, in the order they
    /// are under it; null where it carries none.
    /// </summary>
    private static List<SubEmitterSnapshot>? SubEmittersOf(World world, ulong entity, IReadOnlyList<ComponentSnapshot> components)
    {
        if (!components.Any(component => component.Name == ParticleEmitterEditor.Component))
        {
            return null;
        }

        return [.. world.Particles.SubEmitters(entity).Select(sub => new SubEmitterSnapshot(sub.Entity, Called(world, sub.Entity), sub.Trigger))];
    }

    /// <summary>The words of each option of the dropdown <paramref name="entity"/> is, which carries <paramref name="components"/>; null where it is none.</summary>
    private static string[]? OptionsOf(World world, ulong entity, IReadOnlyList<ComponentSnapshot> components) =>
        components.Any(component => component.Name == UiDropdownEditor.Component) ? world.UiDropdownOptions(entity) : null;

    /// <summary>The fields a clip's curve can write, when they have changed since the last capture said them; null otherwise.</summary>
    private IReadOnlyList<string>? Fields(World world)
    {
        int version = world.ComponentsVersion;
        if (version == _fieldsSaid)
        {
            return null;
        }

        _fieldsSaid = version;
        return world.CurveFields();
    }

    /// <summary>The game's animation events, described, when they have changed since the last capture said them; null otherwise.</summary>
    private IReadOnlyList<AnimationEventType>? Events(World world)
    {
        int version = world.AnimationEventsVersion;
        if (version == _eventsSaid)
        {
            return null;
        }

        _eventsSaid = version;
        return world.AnimationEventTypes();
    }

    /// <summary>What is wrong with each settings class's file, when it has changed since the last capture said it; null otherwise.</summary>
    private IReadOnlyDictionary<string, IReadOnlyList<SettingsProblem>>? Problems(World world)
    {
        int version = world.SettingsProblemsVersion;
        if (version == _problemsSaid)
        {
            return null;
        }

        _problemsSaid = version;
        return world.SettingsTypes()
            .Where(type => type.Shape is not null)
            .ToDictionary(type => type.File, type => world.SettingsProblems(type.File), StringComparer.Ordinal);
    }

    private int _problemsSaid = -1;

    /// <summary>The project's settings code declares, described, when they have changed since the last capture said them; null otherwise.</summary>
    private IReadOnlyList<SettingsType>? Settings(World world)
    {
        int version = world.SettingsVersion;
        if (version == _settingsSaid)
        {
            return null;
        }

        _settingsSaid = version;
        return world.SettingsTypes();
    }

    /// <summary>The kinds of data asset code declares, described, when they have changed since the last capture said them; null otherwise.</summary>
    private IReadOnlyList<DataAssetType>? Kinds(World world)
    {
        int version = world.DataAssetsVersion;
        if (version == _kindsSaid)
        {
            return null;
        }

        _kindsSaid = version;
        return world.DataAssetTypes();
    }

    /// <summary>The importers of files the plugins registered, when they have changed since the last capture said them; null otherwise.</summary>
    private IReadOnlyList<ImporterInfo>? Importers(World world)
    {
        int version = world.ImportersVersion;
        if (version == _importersSaid)
        {
            return null;
        }

        _importersSaid = version;
        return world.Importers();
    }

    /// <summary>The bakers the plugins registered, when they have changed since the last capture said them; null otherwise.</summary>
    private IReadOnlyList<BakerInfo>? Bakers(World world)
    {
        int version = world.BakersVersion;
        if (version == _bakersSaid)
        {
            return null;
        }

        _bakersSaid = version;
        return world.Bakers();
    }

    /// <summary>The models plugins asked to be baked since the last capture said them; null for none.</summary>
    private IReadOnlyList<BakeWanted>? Wants(World world)
    {
        int count = world.BakesWantedCount;
        if (count == _wantsSaid)
        {
            return null;
        }

        IReadOnlyList<BakeWanted> wanted = world.BakesWanted(_wantsSaid);
        _wantsSaid += wanted.Count;
        return wanted;
    }

    /// <summary>What an entity's animator plays, each clip by its name; null for an entity with none.</summary>
    private static AnimatorSnapshot? Animated(World world, ulong entity, IReadOnlyList<ComponentSnapshot> components)
    {
        if (!components.Any(component => component.Name == Abyss.Core.Scenes.ModelPrefab.Animator))
        {
            return null;
        }

        AnimatorState state = world.AnimatorOf(entity);
        return new AnimatorSnapshot(
            [.. state.Clips.Select(clip =>
            {
                string path = world.PathOf(clip.Clip);
                return new AnimatorClip(AnimationClipFiles.NameOf(path) ?? clip.Clip.ToString(), path, clip);
            })],
            ControllerOf(world, entity));
    }

    /// <summary>The nearest entity above <paramref name="entity"/> carrying an Animator, and the controller it names; null where none is.</summary>
    private static AnimatorAbove? Above(World world, ulong entity)
    {
        if (world.ComponentByName(Abyss.Core.Scenes.ModelPrefab.Animator) is not { } animator)
        {
            return null;
        }

        ulong? at = world.ParentOf(entity);
        for (int depth = 0; depth < 256 && at is { } parent && parent != 0; depth++)
        {
            if (world.ComponentsOf(parent).Contains(animator))
            {
                return new AnimatorAbove(parent, world.EntityName(parent) ?? string.Empty, ControllerOf(world, parent));
            }

            at = world.ParentOf(parent);
        }

        return null;
    }

    /// <summary>The controller an entity's Animator names in its Controller slot, or <see cref="AssetGuid.None"/>.</summary>
    private static AssetGuid ControllerOf(World world, ulong entity)
    {
        if (world.ComponentByName(Abyss.Core.Scenes.ModelPrefab.Animator) is not { } animator
            || world.LayoutOf(animator) is not { } layout
            || !layout.Has("controller"))
        {
            return AssetGuid.None;
        }

        ComponentField slot = layout["controller"];
        Span<byte> bytes = stackalloc byte[layout.Size];
        if (world.ReadComponent(entity, animator, bytes) < slot.Offset + 16)
        {
            return AssetGuid.None;
        }

        return AssetGuid.FromHalves(
            System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes[slot.Offset..]),
            System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes[(slot.Offset + 8)..]));
    }

    /// <summary>Writes one edited value back into the world. Engine thread only.</summary>
    /// <remarks>
    /// <b>A refusal is an outcome, not a failure.</b> The engine accepts a write only into a
    /// component it can vouch for - one registered as plain data, or a byte range lying entirely
    /// inside a described field - and refuses everything else, padding included. When it refuses,
    /// the edit is dropped and the next capture reads the old value back, so the panel corrects
    /// itself without anything having to be undone.
    /// </remarks>
    /// <param name="world">The world, reachable because this is running inside its frame.</param>
    /// <param name="edit">What a person changed.</param>
    /// <returns><see langword="true"/> if the world took it.</returns>
    public bool Apply(World world, FieldEdit edit)
    {
        ArgumentNullException.ThrowIfNull(world);

        // An entity is read, never written; its row offers no edit, and none is taken.
        if (!edit.Kind.Writable())
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[8];
        int size = edit.Kind.SizeOf();
        edit.Kind.Encode(edit.Value, bytes[..size]);

        try
        {
            // A shared text written as a string is made a text, and its handle written.
            if (edit is { Kind: FieldKind.Text, Text: string text })
            {
                FieldKind.Text.Encode(FieldValue.Whole(world.Text(text).Handle), bytes[..size]);
            }

            // A list's count sizes it, its items' fields are written into its items.
            if (world.IsList(edit.Component))
            {
                if (edit.Offset == ComponentSnapshot.ListCountOffset)
                {
                    world.ResizeList(edit.Entity, edit.Component, (int)edit.Value.ToInt64(0, Abyss.Core.Scenes.SceneFile.MaximumListItems));
                }
                else
                {
                    world.WriteList(edit.Entity, edit.Component, edit.Offset, bytes[..size]);
                }

                return true;
            }

            world.WriteComponent(edit.Entity, edit.Component, edit.Offset, bytes[..size]);
            return true;
        }
        catch (AbyssException)
        {
            return false;
        }
    }

    /// <summary>Writes a changed surface back into the world. Engine thread only.</summary>
    /// <remarks>
    /// One call reaches every entity drawn with the material, since they share the engine's handle. A
    /// refusal is an outcome, as for a field: the engine will not build a surface from a texture id that
    /// names nothing or an unknown transparency mode, and the next capture reads the old description
    /// back, so the panel corrects itself.
    /// </remarks>
    /// <param name="world">The world; this runs inside its frame.</param>
    /// <param name="edit">What a person changed.</param>
    /// <returns><see langword="true"/> if the world took it.</returns>
    public bool Apply(World world, MaterialEdit edit)
    {
        ArgumentNullException.ThrowIfNull(world);

        try
        {
            world.UpdateMaterial(edit.Material, edit.Spec);
            return true;
        }
        catch (AbyssException)
        {
            return false;
        }
    }

    /// <summary>What the entity is drawn with, or null if it is not drawn.</summary>
    /// <remarks>
    /// <para>
    /// Five or so crossings per capture, against the one per component the rest of this does. That
    /// is the same bargain the whole inspection boundary makes and the reason it is allowed to:
    /// this is the one place in the engine shaped for a person rather than for a frame, looking at
    /// one entity ten times a second.
    /// </para>
    /// <para>
    /// A material whose file has not arrived cannot be described and says so, rather than being
    /// described as the white placeholder entities are currently drawn with.
    /// </para>
    /// </remarks>
    private static MaterialSnapshot? Surface(World world, ulong entity) =>
        world.MaterialOf(entity) is MaterialId material ? Surface(world, material) : null;

    /// <summary>The mesh an entity carries, as a scene names it; null for one with no <c>Mesh3d</c>.</summary>
    private static MeshSnapshot? Carried(World world, ulong entity)
    {
        if (world.MeshCarried(entity) is not MeshId mesh)
        {
            return null;
        }

        if (mesh.Value == 0)
        {
            return new MeshSnapshot(mesh, string.Empty);
        }

        string path = world.PathOf(mesh);
        return new MeshSnapshot(mesh, world.NameOfMesh(mesh) ?? (path.Length > 0 ? path : mesh.ToString()));
    }

    /// <summary>
    /// The material of a material file, loaded if it was not; one that cannot be read is a
    /// snapshot saying why.
    /// </summary>
    private static MaterialSnapshot Filed(World world, string path)
    {
        try
        {
            return Surface(world, world.LoadMaterial(path));
        }
        catch (AbyssException refused)
        {
            return new MaterialSnapshot(default, path, AssetState.Failed, false, default, [], Problem: refused.Message);
        }
    }

    /// <summary>What a material is now, of whichever kind.</summary>
    private static MaterialSnapshot Surface(World world, MaterialId material)
    {
        // A material running a game's shader has values its shader names and no spec to show.
        if (world.ShaderOf(material) is ShaderId shader)
        {
            return Shaded(world, material, shader);
        }

        AssetState state = world.StateOf(material);
        MaterialSpec spec = default;
        bool described = false;

        try
        {
            spec = world.SpecOf(material);
            described = true;
        }
        catch (AbyssException)
        {
            // The file has not landed. Not an error and not a state worth throwing over: the
            // material exists, entities are drawn with it, and there is nothing in it to show yet.
        }

        return new MaterialSnapshot(
            material,
            world.PathOf(material),
            state,
            described,
            spec,
            described ? Slots(world, spec) : []);
    }

    /// <summary>The five texture slots, as paths rather than ids.</summary>
    private static TextureSnapshot[] Slots(World world, MaterialSpec spec)
    {
        // Named here rather than in the engine because the engine has no name for them: they are
        // five fields of a `#[repr(C)]` struct, in this order, and a panel needs to label them.
        (string Name, ulong Image)[] slots =
        [
            ("base_color_texture", spec.BaseColorTexture),
            ("emissive_texture", spec.EmissiveTexture),
            ("metallic_roughness_texture", spec.MetallicRoughnessTexture),
            ("normal_map_texture", spec.NormalMapTexture),
            ("occlusion_texture", spec.OcclusionTexture),
        ];

        var described = new TextureSnapshot[slots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            string path = slots[i].Image == Assets.None
                ? string.Empty
                : world.PathOf(new ImageId(slots[i].Image));

            described[i] = new TextureSnapshot(slots[i].Name, slots[i].Image, path);
        }

        return described;
    }

    /// <summary>
    /// What a material running a game's shader holds: each value its shader takes, and each of its
    /// textures by the name the shader gives it, with the image's path.
    /// </summary>
    /// <remarks>
    /// The images are read out of the material as a file would say it, which names them by path:
    /// an image made from pixels has none, and its slot reads as empty.
    /// </remarks>
    private static MaterialSnapshot Shaded(World world, MaterialId material, ShaderId shader)
    {
        ShaderLayout layout = world.LayoutOf(shader);

        var values = new List<ShaderValueSnapshot>(layout.Values.Count);
        foreach (ShaderValue value in layout.Values)
        {
            uint[] words = world.WordsOf(material, value.Name);
            double[] numbers = [.. words.Select(word => value.Kind switch
            {
                FieldKind.I32 => unchecked((int)word),
                FieldKind.U32 => (double)word,
                _ => BitConverter.UInt32BitsToSingle(word),
            })];

            values.Add(new ShaderValueSnapshot(value, numbers));
        }

        Dictionary<string, string> images = Images(world.MaterialFileText(material));
        var textures = new List<TextureSnapshot>();
        foreach (string? name in layout.Textures)
        {
            if (name is null)
            {
                continue;
            }

            textures.Add(images.TryGetValue(name, out string? path)
                ? new TextureSnapshot(name, world.LoadImage(path).Value, path)
                : new TextureSnapshot(name, Assets.None, string.Empty));
        }

        string where = world.PathOf(material);
        return new MaterialSnapshot(
            material,
            where,
            where.Length > 0 ? AssetState.Loaded : AssetState.NotLoaded,
            false,
            default,
            textures,
            world.PathOf(shader),
            values,
            ShaderTransparency: world.AlphaModeOf(material),
            ShaderDoubleSided: world.IsDoubleSided(material));
    }

    /// <summary>The images a material file's text names, by slot.</summary>
    private static Dictionary<string, string> Images(string text)
    {
        var images = new Dictionary<string, string>(StringComparer.Ordinal);

        using var document = System.Text.Json.JsonDocument.Parse(text);
        if (document.RootElement.TryGetProperty("textures", out System.Text.Json.JsonElement textures)
            && textures.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            foreach (System.Text.Json.JsonProperty slot in textures.EnumerateObject())
            {
                if (slot.Value.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    images[slot.Name] = slot.Value.GetString()!;
                }
            }
        }

        return images;
    }

    /// <summary>Writes one value of a material running a shader. Engine thread only.</summary>
    /// <remarks>A refusal is an outcome rather than a failure, as it is for a surface.</remarks>
    /// <param name="world">The world, reachable because this is running inside its frame.</param>
    /// <param name="edit">What a person changed.</param>
    /// <returns><see langword="true"/> if the world took it.</returns>
    public bool Apply(World world, ShaderValueEdit edit)
    {
        ArgumentNullException.ThrowIfNull(world);

        try
        {
            world.SetWords(edit.Material, edit.Name, [.. edit.Words]);
            return true;
        }
        catch (AbyssException)
        {
            return false;
        }
    }

    /// <summary>Says how a material running a shader is drawn: over what is behind it, and from which sides. Engine thread only.</summary>
    /// <param name="world">The world, reachable because this is running inside its frame.</param>
    /// <param name="edit">What a person picked.</param>
    /// <returns><see langword="true"/> if the world took it.</returns>
    public bool Apply(World world, ShaderDrawEdit edit)
    {
        ArgumentNullException.ThrowIfNull(world);

        try
        {
            world.SetAlphaMode(edit.Material, edit.Transparency);
            world.SetDoubleSided(edit.Material, edit.DoubleSided);
            return true;
        }
        catch (AbyssException)
        {
            return false;
        }
    }

    private List<ComponentSnapshot> Read(World world, ulong entity)
    {
        ComponentId[] ids = world.ComponentsOf(entity);
        var components = new List<ComponentSnapshot>(ids.Length);

        // What the entity's own components brought with them, so the panel can tell a marker that
        // came along with something from one somebody put there - and which of them would be left
        // without one that was taken off.
        _required.Clear();
        foreach (ComponentId id in ids)
        {
            _required.UnionWith(Describe(world, id).Requires);
        }

        foreach (ComponentId id in ids)
        {
            Described described = Describe(world, id);
            bool required = _required.Contains(id.Value);
            List<string>? requiredBy = null;

            if (required)
            {
                requiredBy = [];
                foreach (ComponentId other in ids)
                {
                    if (other.Value != id.Value && Describe(world, other).Requires.Contains(id.Value))
                    {
                        requiredBy.Add(Describe(world, other).Name);
                    }
                }
            }

            IReadOnlyList<ChoiceSnapshot> choices = Chosen(world, entity, id, described);

            if (world.ListLayoutOf(id) is { } list)
            {
                components.Add(Listed(world, entity, id, described, list, required, requiredBy ?? []));
                continue;
            }

            if (described.Layout is not { } layout)
            {
                components.Add(new ComponentSnapshot(
                    id, described.Name, described.Size, false, true, [], described.Computed, required, requiredBy ?? [], null, choices, described.ComputedFields) { HasDefault = described.HasDefault });
                continue;
            }

            if (_bytes.Length < described.Size)
            {
                _bytes = new byte[described.Size];
            }

            int read;
            try
            {
                read = world.ReadComponent(entity, id, _bytes);
            }
            catch (AbyssException)
            {
                components.Add(new ComponentSnapshot(
                    id, described.Name, described.Size, true, false, [], described.Computed, required, requiredBy ?? [], null, choices, described.ComputedFields) { HasDefault = described.HasDefault });
                continue;
            }

            var fields = new List<FieldSnapshot>(layout.Fields.Count);
            foreach (ComponentField field in layout.Fields)
            {
                if (field.Offset + field.Size > read)
                {
                    // The engine described more of the component than it handed over, which it
                    // should never do. Skipping beats reading past the buffer.
                    continue;
                }

                int stride = field.Kind.SizeOf();
                var values = new FieldValue[field.Count];
                for (int element = 0; element < field.Count; element++)
                {
                    values[element] = field.Kind.Decode(
                        _bytes.AsSpan(field.Offset + (element * stride), stride));
                }

                fields.Add(new FieldSnapshot(field.Name, field.Offset, field.Kind, values) { Text = SaidBy(world, field.Kind, values) });
            }

            // Asked every time rather than kept with the rest: the same component goes missing when a
            // rebuilt game no longer declares it.
            components.Add(new ComponentSnapshot(
                id, described.Name, described.Size, true, true, fields, described.Computed, required, requiredBy ?? [], world.HintsInEditor(id, described.Hints), choices, described.ComputedFields, world.IsMissing(id), world.NoteInEditor(entity, id)) { HasDefault = described.HasDefault });
        }

        return components;
    }

    /// <summary>
    /// An entity's list as the Inspector shows it: one list, <see cref="ComponentSnapshot.ListItems"/>, its count
    /// and each field of each item it holds, at offsets into its items; and its item's hints for
    /// each item's.
    /// </summary>
    private static ComponentSnapshot Listed(World world, ulong entity, ComponentId id, Described described, ListLayout list, bool required, List<string> requiredBy)
    {
        byte[] items;
        try
        {
            items = world.ReadList(entity, id);
        }
        catch (AbyssException)
        {
            return new ComponentSnapshot(id, described.Name, described.Size, true, false, [], described.Computed, required, requiredBy, null, [], described.ComputedFields) { List = true, HasDefault = described.HasDefault };
        }

        int count = list.ItemSize == 0 ? 0 : items.Length / list.ItemSize;
        var fields = new List<FieldSnapshot>(1 + (count * list.Fields.Count))
        {
            new($"{ComponentSnapshot.ListItems}.Count", ComponentSnapshot.ListCountOffset, FieldKind.I32, [FieldValue.Whole((long)count)]),
        };

        IReadOnlyList<FieldHint> said = described.Hints;
        var hints = new List<FieldHint>(1 + (count * said.Count)) { new(ComponentSnapshot.ListItems) { List = (int)Abyss.Core.Scenes.SceneFile.MaximumListItems } };
        for (int index = 0; index < count; index++)
        {
            string item = FieldHint.ItemOf(ComponentSnapshot.ListItems, index);
            foreach (ComponentField field in list.Fields)
            {
                int at = (index * list.ItemSize) + field.Offset;
                int stride = field.Kind.SizeOf();
                var values = new FieldValue[field.Count];
                for (int element = 0; element < field.Count; element++)
                {
                    values[element] = field.Kind.Decode(items.AsSpan(at + (element * stride), stride));
                }

                fields.Add(new FieldSnapshot($"{item}.{field.Name}", at, field.Kind, values) { Text = SaidBy(world, field.Kind, values) });
            }

            hints.AddRange(said.Select(hint => hint with { Field = $"{item}.{hint.Field}" }));
        }

        return new ComponentSnapshot(
            id, described.Name, described.Size, true, true, fields, described.Computed, required, requiredBy, hints, [], described.ComputedFields, world.IsMissing(id), world.NoteInEditor(entity, id)) { List = true, HasDefault = described.HasDefault };
    }

    /// <summary>The string a shared text's handle names; null for any other field.</summary>
    private static string? SaidBy(World world, FieldKind kind, FieldValue[] values) =>
        kind == FieldKind.Text && values.Length == 1 ? world.TryTextOf(new SharedText(values[0].ToUInt64())) : null;

    /// <summary>The value of every enum an entity's component holds, beside where each is.</summary>
    /// <remarks>
    /// One more crossing for a component that holds an enum and none for one that does not: what
    /// a component holds is asked once, with the rest of what the engine says about it.
    /// </remarks>
    private static IReadOnlyList<ChoiceSnapshot> Chosen(World world, ulong entity, ComponentId id, Described described)
    {
        if (described.Choices.Count == 0)
        {
            return [];
        }

        IReadOnlyDictionary<string, string> values;
        try
        {
            values = world.ChoicesIn(entity, id);
        }
        catch (AbyssException)
        {
            values = new Dictionary<string, string>();
        }

        var choices = new ChoiceSnapshot[described.Choices.Count];
        for (int at = 0; at < choices.Length; at++)
        {
            ComponentChoice choice = described.Choices[at];
            choices[at] = new ChoiceSnapshot(choice, values.TryGetValue(choice.Path, out string? value) ? value : null);
        }

        return choices;
    }

    /// <summary>What every entity in an archetype carries, asked the first time and kept.</summary>
    private string[] Carried(World world, uint archetype)
    {
        if (_archetypes.TryGetValue(archetype, out string[]? known))
        {
            return known;
        }

        ComponentId[] ids;
        try
        {
            ids = world.ArchetypeComponents(archetype);
        }
        catch (AbyssException)
        {
            // The number came out of this world a moment ago, so this cannot happen short of the
            // engine contradicting itself - in which case a row that carries nothing is a better
            // outcome than a capture that fails, and it is not kept, so the next capture asks again.
            return [];
        }

        var names = new string[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            names[i] = Describe(world, ids[i]).Name;
        }

        _archetypes[archetype] = names;
        return names;
    }

    private Described Describe(World world, ComponentId component)
    {
        if (_described.TryGetValue(component.Value, out Described found))
        {
            return found;
        }

        string name = world.NameOf(component);
        ComponentTraits traits = world.TraitsOf(component);
        found = new Described(
            name.Length == 0 ? $"component {component.Value}" : name,
            world.SizeOf(component) ?? 0,
            world.LayoutOf(component),
            (traits & ComponentTraits.Computed) != 0,
            [.. world.Requires(component).Select(required => required.Value)],
            world.HintsOf(component),
            world.ChoicesOf(component),
            world.ComputedFieldsOf(component),
            (traits & ComponentTraits.CanBeAdded) != 0);

        _described[component.Value] = found;
        return found;
    }

    /// <summary>What the engine says about a component, asked once and kept.</summary>
    /// <remarks>
    /// The hints are mostly not the engine's to say: a C# component's are kept on the C# side, with
    /// the component they were registered with, and only a Rust one's old names come from the
    /// engine. None of them can change while the world lives either.
    /// </remarks>
    private readonly record struct Described(
        string Name,
        int Size,
        ComponentLayout? Layout,
        bool Computed,
        uint[] Requires,
        IReadOnlyList<FieldHint> Hints,
        IReadOnlyList<ComponentChoice> Choices,
        IReadOnlyList<string> ComputedFields,
        bool HasDefault);
}
