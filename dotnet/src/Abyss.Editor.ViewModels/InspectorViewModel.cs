using System.Collections.ObjectModel;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What the selected thing is, and how a person changes it.
/// </summary>
/// <remarks>
/// <para>
/// No component is shown by special code. The engine says what an entity carries, what each
/// component is called and where its fields are, and this arranges that into rows, so a Bevy
/// plugin's or a game's component is inspected like a transform until a
/// <see cref="ComponentEditor"/> is registered for it. The only names this knows are the entity's
/// own: its <c>Name</c> and whether it is disabled, which the header shows, and its place in the tree
/// and in a scene, which the hierarchy shows.
/// </para>
/// <para>
/// <see cref="Sections"/> is the normal view: it leaves out what Bevy computes and the markers that
/// came with a shown component, and lists by name what the engine cannot describe
/// (<see cref="Unshown"/>). <see cref="Debug"/> shows every component, one per section.
/// </para>
/// <para>
/// Components are matched by id and updated in place, so a half-typed number and the groups a person
/// opened survive the ten captures a second. A file selected in the Project panel shows its import
/// settings here instead: one panel, one selection.
/// </para>
/// </remarks>
public sealed class InspectorViewModel : IComponentHost
{
    private readonly ObservableCollection<ComponentViewModel> _components = [];
    private readonly Dictionary<uint, ComponentViewModel> _byId = [];
    private ulong _entity;
    private MaterialViewModel? _material;
    private InspectedFileViewModel? _file;
    private bool _locked;

    /// <summary>The last number removed components were kept under; see <see cref="RemoveComponentChange.Token"/>.</summary>
    private static long _kept;

    /// <summary>What this entity's components group into, whatever else is picked; see <see cref="Regroup"/>.</summary>
    private IReadOnlyList<InspectorSection> _grouped = [];
    private IReadOnlyList<string> _unshownHere = [];
    private IReadOnlyList<InspectorSection> _sections = [];
    private IReadOnlyList<ComponentViewModel> _common = [];
    private IReadOnlyList<string> _partial = [];

    /// <summary>
    /// The inspector this one shows a part of, when it is one of the other entities picked; null for
    /// the one the panel draws. See <see cref="_peers"/>.
    /// </summary>
    private readonly InspectorViewModel? _front;

    /// <summary>
    /// One inspector for each other selected entity, in selection order; empty while one is selected.
    /// </summary>
    /// <remarks>
    /// Each entity is edited by its own rules. The panel draws this inspector, the active entity's, with
    /// what they all carry, and nothing draws the others; an edit here is made to the same value in each
    /// of them. A typed rotation angle becomes each one's quaternion with its own other two angles, and a
    /// number in an enum's variant is set in each one's own value. All of it is one
    /// <see cref="ManyChange"/>; see <see cref="Together"/>.
    /// </remarks>
    private readonly List<InspectorViewModel> _peers = [];

    /// <summary>While something is done to every entity picked, the changes it makes; see <see cref="Together"/>.</summary>
    private List<Change>? _gathered;
    private int _gathering;

    /// <summary>What the change gathered is called, where what began gathering named it.</summary>
    private string? _title;

    /// <summary>Whether a capture has filled it in since it was given its entity; see <see cref="Share"/>.</summary>
    private bool _filled;

    /// <summary>Whether the others picked are drawn with the same material as this one; see <see cref="Material"/>.</summary>
    private bool _sameMaterial = true;

    /// <summary>The entities the last capture listed, with their parents: what <see cref="Below"/> walks.</summary>
    private IReadOnlyList<EntitySnapshot> _listed = [];

    /// <summary>
    /// The entity's link to the renderer, as the engine names it: Bevy's <c>SyncToRenderWorld</c>,
    /// which is bevy_extract's <c>SyncToSubWorld</c> for the render app (bevy_render 0.20.1,
    /// <c>src/lib.rs:84</c>).
    /// </summary>
    internal const string RendererLink = "SyncToSubWorld<RenderApp>";

    /// <summary>
    /// The entity's own parts, which no section shows, the Add Component list never offers and a
    /// removal never takes: its name and whether it is switched off, which the header shows; which
    /// entity it is a child of and which scene it came from, which the hierarchy does; the marks a
    /// scene file keeps its own bookkeeping with, which prefab an instance came from and the name the
    /// file gave the entity, which are numbers nobody reads; and its link to the renderer. Debug shows
    /// them all.
    /// </summary>
    /// <remarks>
    /// The link, <see cref="RendererLink"/>, "should persist throughout the entity's entire
    /// lifecycle" (bevy_extract 0.20.1, <c>src/sync_world.rs:116</c>): it comes along with whatever
    /// is drawn, and stays when what brought it is taken off.
    /// </remarks>
    private static readonly HashSet<string> EntityParts =
        new(["Name", "Disabled", "DisabledByParent", "Visibility", "EntityLayer", "ChildOf", "InScene", "PrefabInstance", "PrefabPart", "SceneEntityId", "UiTemplate", RendererLink], StringComparer.Ordinal);

    /// <summary>What a person picked, or null while nobody has picked anything.</summary>
    /// <remarks>
    /// <b>Not the same question as <see cref="_entity"/>, and the difference is what a capture is
    /// allowed to do.</b> Null means nothing has been picked and the panel is following the
    /// captures, which is what a test and any headless caller want. Once something has been
    /// picked this holds it, and <see cref="Apply"/> refuses a capture that names anything else.
    /// </remarks>
    private ulong? _subject;

    /// <summary>Creates an inspector with nothing selected.</summary>
    public InspectorViewModel()
    {
        Components = new ReadOnlyObservableCollection<ComponentViewModel>(_components);
        EntityHeader = new EntityHeaderViewModel(this);
        AddComponent = new AddComponentViewModel(this);
        Editors = new ComponentEditors();

        // The editors the engine's own components come with. A game registers its own beside them.
        Editors.Register(new TransformEditor());
        Editors.Register(new CameraEditor());
        Editors.Register(new SkyEditor());
        Editors.Register(new SkyboxEditor());
        Editors.Register(new CloudsEditor());
        Editors.Register(new VolumetricFogEditor());
        Editors.Register(new FogVolumeEditor());
        Editors.Register(new LightEditor());
        Editors.Register(new SunEditor());
        Editors.Register(new MoonEditor());
        Editors.Register(new MeshEditor());
        Editors.Register(new SpriteEditor());
        Editors.Register(new UiStyleSheetsEditor());
        Editors.Register(new UiTransformEditor());
        Editors.Register(new SortingGroupEditor());
        Editors.Register(new MeshMaterialEditor());
        Editors.Register(new UiMaterialEditor());
        Editors.Register(new UiPanelEditor());
        Editors.Register(new UiDropdownEditor());
        Editors.Register(new TextEditor());
        Editors.Register(new NodeEditor());
        Editors.Register(new ParticleEmitterEditor());
        Editors.Register(new TrailEditor());
        Editors.Register(new LineEditor());
        Editors.Register(new SplineEditor());
        Editors.Register(new TilemapEditor());
        Editors.Register(new ForceFieldEditor());
        Editors.Register(new TerrainEditor());
        Editors.Changed += Reregister;
    }

    /// <summary>An inspector for one of the other entities picked, with the editors <paramref name="front"/> has.</summary>
    private InspectorViewModel(InspectorViewModel front)
    {
        _front = front;
        Components = new ReadOnlyObservableCollection<ComponentViewModel>(_components);
        EntityHeader = new EntityHeaderViewModel(this);
        AddComponent = new AddComponentViewModel(this);
        Editors = front.Editors;
    }

    /// <summary>The editors that take on components in place of the generic one.</summary>
    public ComponentEditors Editors { get; }

    /// <summary>
    /// Which components the game's C# declares, by name - its own and its packages' - which a header
    /// names by their own names, their namespace beside; null where there is no game. The editor gives
    /// it; see <see cref="HeaderOf"/>.
    /// </summary>
    /// <remarks>
    /// The panel's inspector's alone: the others picked with it are never drawn, and what they carry
    /// that it does not is named through its <see cref="HeaderOf"/>.
    /// </remarks>
    public Func<string, bool>? Declared { get; set; }

    /// <summary>
    /// What a component's section is headed: its name in words - a <c>DirectionalLight</c> is
    /// <i>Directional Light</i>, and a game's <c>Abyss.Orbit.PlayerMove</c> <i>Player Move</i>.
    /// </summary>
    /// <remarks>
    /// A component's type name is put in words by <see cref="Words.Of"/>, as a field's name is: one
    /// the game's C# declares by its own name, without its namespace, which the section shows
    /// beside. A component is data, the game's or the engine's, and is headed as nothing else.
    /// </remarks>
    /// <param name="component">The component's name, as the engine and its code call it.</param>
    public string HeaderOf(string component)
    {
        ArgumentNullException.ThrowIfNull(component);

        // A game's is in full, Abyss.Orbit.Wobble: headed by its own name, its namespace beside it.
        return Declared is { } declared && declared(component) ? Words.Of(OwnName(component)) : Words.Of(component);
    }

    /// <summary>A component's own name, its last word: <c>Wobble</c> of <c>Abyss.Orbit.Wobble</c>.</summary>
    public static string OwnName(string component) => component[(component.LastIndexOf('.') + 1)..];

    /// <summary>The namespace a component's full name puts it in, <c>Abyss.Orbit</c>; null for a name with none.</summary>
    public static string? NamespaceOf(string component) =>
        component.LastIndexOf('.') is int dot and > 0 ? component[..dot] : null;

    /// <summary>The selected entity's name and whether it is switched on.</summary>
    public EntityHeaderViewModel EntityHeader { get; }

    /// <summary>What can be put on the selected entity, found by typing.</summary>
    public AddComponentViewModel AddComponent { get; }

    /// <summary>
    /// Whether the panel shows everything the entity carries, as it comes, rather than what a
    /// person edits: the Debug view.
    /// </summary>
    public bool Debug { get; set; }

    /// <summary>
    /// What the normal view shows, in order: a section for each registered editor that takes on
    /// something the entity carries, and one for each other component a person edits.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Rebuilt when the entity gains or loses a component, not on every capture. Its components are the
    /// objects <see cref="Components"/> holds, updated in place, so a half-typed number survives a
    /// capture.
    /// </para>
    /// <para>
    /// With several selected, only the sections they all have, since only those can be edited together;
    /// <see cref="Partial"/> names the rest. Empty until each has been captured, so a section never
    /// shows for a frame and then goes.
    /// </para>
    /// </remarks>
    public IReadOnlyList<InspectorSection> Sections
    {
        get => _sections;
        private set => _sections = value;
    }

    /// <summary>
    /// The components the normal view cannot show yet - an enum, an asset handle - by name, for
    /// the line at the bottom that says so. <see cref="Debug"/> lists them with the rest. With
    /// several picked, those they all carry.
    /// </summary>
    public IReadOnlyList<string> Unshown { get; private set; } = [];

    /// <summary>
    /// What the Debug view lists: every component the entity carries, or with several picked, every
    /// one they all carry, in this entity's order.
    /// </summary>
    public IReadOnlyList<ComponentViewModel> Common
    {
        get => _common;
        private set => _common = value;
    }

    /// <summary>
    /// With several picked, what only some of them carry, by the name its section would have: not
    /// shown, since it is not theirs to edit together, and said at the bottom of the panel. Empty
    /// while one is picked.
    /// </summary>
    public IReadOnlyList<string> Partial
    {
        get => _partial;
        private set => _partial = value;
    }

    /// <summary>Raised when a person changes something, on its way to the engine thread.</summary>
    /// <remarks>
    /// <para>
    /// <b>One event carrying both directions, rather than one per kind of write.</b> A
    /// <see cref="FieldChange"/> writes bytes into one entity's component and a
    /// <see cref="SurfaceChange"/> rebuilds an asset every entity drawn with it shares - genuinely
    /// different calls at the far end - but everything between here and there wants to treat them
    /// alike: post one of the two writes it carries, and remember it.
    /// </para>
    /// <para>
    /// Each change carries what the value <i>was</i> as well as what it is now, which is what
    /// makes undo plain data rather than a command object. See <see cref="Change"/>.
    /// </para>
    /// </remarks>
    public event Action<Change>? Changed;

    /// <summary>The components of the inspected entity.</summary>
    public ReadOnlyObservableCollection<ComponentViewModel> Components { get; }

    /// <summary>The surface it is drawn with, or null if it is not drawn.</summary>
    /// <remarks>
    /// <para>
    /// <b>Shown under the entity and belonging to none of them.</b> A material is an asset: it is
    /// here because this is where somebody looks for it, and changing it changes every entity
    /// drawn with it rather than this one. The panel says so rather than leaving it to be found
    /// out.
    /// </para>
    /// <para>
    /// With several picked, only while they are all drawn with it: one edit of it is then an edit
    /// of all of theirs. Drawn with different ones, none is shown.
    /// </para>
    /// </remarks>
    public MaterialViewModel? Material
    {
        get => _sameMaterial ? _material : null;
        private set => _material = value;
    }

    /// <summary>Whether the selected entity is drawn with something.</summary>
    public bool HasMaterial => Material is not null;

    /// <summary>
    /// What is shown of the selected file, or null when a file is not what is selected.
    /// </summary>
    /// <remarks>
    /// <b>An asset and an entity are one selection, not two.</b> Setting this empties the entity
    /// side and picking an entity empties this, because a panel showing whichever was touched
    /// last is a panel that is never showing what you expected. <see cref="EditorViewModel"/> is
    /// what keeps the two lists agreeing with it.
    /// </remarks>
    public InspectedFileViewModel? File
    {
        get => _file;
        private set
        {
            InspectedFileViewModel? left = _file;
            if (Assignment.Changed(ref _file, value))
            {
                if (left is not null)
                {
                    Left?.Invoke(left);
                }
            }
        }
    }

    /// <summary>
    /// Raised as the panel stops showing a file, whatever it shows instead - another file, an entity,
    /// nothing - with the file it showed: what asks about import settings left not applied.
    /// </summary>
    public event Action<InspectedFileViewModel>? Left;

    /// <summary>How the selected file says it should be read, or null when that is not what is shown.</summary>
    public ImportViewModel? Import => _file as ImportViewModel;

    /// <summary>The selected script, or null when that is not what is shown.</summary>
    public ScriptViewModel? Script => _file as ScriptViewModel;

    /// <summary>The selected material file, or null when that is not what is shown.</summary>
    public MaterialFileViewModel? MaterialFile => _file as MaterialFileViewModel;

    /// <summary>Whether what is selected is a file rather than an entity.</summary>
    public bool HasFile => _file is not null;

    /// <summary>The entity being inspected, or zero.</summary>
    public ulong Entity
    {
        get => _entity;
        private set => _entity = value;
    }

    /// <summary>How many entities are picked, when more than one is, or zero.</summary>
    /// <remarks>
    /// <see cref="Entity"/> is the one picked last, which the panel draws; each of the others has an
    /// inspector of its own that nothing draws, and every edit is made to all of them. See
    /// <see cref="_peers"/>.
    /// </remarks>
    public int Several => _peers.Count == 0 ? 0 : _peers.Count + 1;

    /// <summary>Whether anything is selected.</summary>
    public bool HasSelection => _entity != 0 || _file is not null;

    /// <summary>
    /// Whether the panel goes on showing what it shows while other things are picked, the padlock at the top right of
    /// the panel: so a field can take what is dragged from elsewhere. What is picked meanwhile is shown as it comes off;
    /// see <see cref="EditorViewModel"/>, which holds the picks back.
    /// </summary>
    public bool IsLocked
    {
        get => _locked;
        set
        {
            if (Assignment.Changed(ref _locked, value) && !value)
            {
                Unlocked?.Invoke();
            }
        }
    }

    /// <summary>Raised when the inspector is unlocked, for it to show what was picked meanwhile.</summary>
    public event Action? Unlocked;

    /// <summary>What the panel's header reads.</summary>
    public string Header => (_entity, _file, _peers.Count) switch
    {
        (0, { } file, _) => file.Kind,
        (0, _, _) => "nothing selected",
        (_, _, > 0) => $"{Several} entities, {Counted(_common.Count)} they all carry",
        _ => Counted(_components.Count),
    };

    private static string Counted(int components) => $"{components} component{(components == 1 ? string.Empty : "s")}";

    /// <summary>How many editable values the panel is showing.</summary>
    /// <remarks>
    /// The inspector's version of a drawn-thing count, and useful for the same reason: a panel
    /// showing a component with no fields and a panel that failed to read one look alike from
    /// across the room.
    /// </remarks>
    public int ValueCount
    {
        get
        {
            int total = 0;
            foreach (ComponentViewModel component in _components)
            {
                // Named for what it is rather than `field`, which C# 14 took for a keyword inside
                // a property accessor.
                foreach (FieldViewModel entry in component.Fields)
                {
                    total += entry.Count;
                }
            }

            return total;
        }
    }

    /// <summary>Shows a file's import settings instead of an entity, or goes back to entities.</summary>
    /// <remarks>
    /// The entity side goes at once, not at the next capture; otherwise the importer would appear on top
    /// of the last entity's components for a frame or two. A capture in flight that still names an
    /// entity was taken before the file was selected, and <see cref="Apply"/> refuses it through
    /// <see cref="_subject"/>.
    /// </remarks>
    /// <param name="file">What to show of the file, or null to show the selected entity.</param>
    public void Inspect(InspectedFileViewModel? file)
    {
        if (ReferenceEquals(_file, file))
        {
            return;
        }

        File = file;

        if (file is not null)
        {
            _subject = 0;
            Accompany([]);

            if (_entity != 0)
            {
                Entity = 0;
                Forget();
            }
        }
    }

    /// <summary>
    /// Shows an entity from the moment it is selected, not from the next capture.
    /// </summary>
    /// <remarks>
    /// What is shown is decided here and a capture only fills it in; otherwise a click would leave the
    /// previous entity's components on screen until a capture lands. The engine is told which entity to
    /// capture at the same time, so a capture that names another entity was taken before the click and
    /// is ignored.
    /// </remarks>
    /// <param name="entity">The packed entity id, or zero for nothing.</param>
    /// <returns>
    /// Whether this changed what the panel shows. False when the entity was already shown, so there is
    /// nothing new to ask the engine for.
    /// </returns>
    public bool Inspect(ulong entity) => Inspect(entity, []);

    /// <summary>
    /// Shows several entities picked together, from the moment they are: <paramref name="entity"/>,
    /// the one picked last, with <paramref name="others"/>; see <see cref="Several"/>.
    /// </summary>
    /// <param name="entity">The one picked last, which the panel draws, or zero for nothing.</param>
    /// <param name="others">The rest of them, in the order they were picked; empty for one alone.</param>
    /// <returns>Whether this changed what the panel is showing; see <see cref="Inspect(ulong)"/>.</returns>
    public bool Inspect(ulong entity, IReadOnlyList<ulong> others)
    {
        ArgumentNullException.ThrowIfNull(others);
        _subject = entity;

        // One selection, of whichever kind: picking an entity is putting a file down.
        bool dropped = entity != 0 && _file is not null;
        if (dropped)
        {
            File = null;
        }

        bool moved = _entity != entity;
        if (moved)
        {
            Entity = entity;
            Forget();
        }

        bool joined = Accompany(entity == 0 ? [] : [.. others.Where(other => other != 0 && other != entity).Distinct()]);

        if (!dropped && !moved && !joined)
        {
            return false;
        }

        if (joined)
        {
            // What is shown is what they all carry, from now.
            Share();
            Compare();
        }

        return true;
    }

    /// <summary>Gives each other entity picked an inspector, keeping those it already had.</summary>
    /// <returns>Whether the others picked are not those they were.</returns>
    private bool Accompany(IReadOnlyList<ulong> others)
    {
        if (others.SequenceEqual(_peers.Select(peer => peer._entity)))
        {
            return false;
        }

        Dictionary<ulong, InspectorViewModel> kept = _peers.ToDictionary(peer => peer._entity);
        _peers.Clear();

        foreach (ulong other in others)
        {
            if (!kept.TryGetValue(other, out InspectorViewModel? peer))
            {
                peer = new InspectorViewModel(this);
                peer.Inspect(other);
            }

            _peers.Add(peer);
        }

        return true;
    }

    /// <summary>Brings the panel up to date with a capture. Interface thread.</summary>
    public void Apply(InspectionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        // The material file picked in the Project panel, read by the capture as it is now; one
        // read for another file was asked for before this one was picked.
        if (_file is MaterialFileViewModel picked && snapshot.File is { } filed && filed.Path == picked.AssetPath)
        {
            picked.Push(this, filed);
        }

        // A capture of something nobody is looking at any more. See the note on `_subject`: while
        // something has been picked, a capture naming anything else was taken before the pick, and
        // showing it would be the panel going backwards for a frame.
        if (_subject is { } chosen && snapshot.Selected != chosen)
        {
            return;
        }

        bool reshaped = Take(snapshot);

        // The others picked, each from its own part of the capture. One the capture has no part
        // for keeps what it had: the capture was asked for before it was picked.
        foreach (InspectorViewModel peer in _peers)
        {
            foreach (InspectionSnapshot other in snapshot.Also ?? [])
            {
                if (other.Selected == peer._entity)
                {
                    reshaped |= peer.Take(other);
                    break;
                }
            }
        }

        if (reshaped && _peers.Count > 0)
        {
            Share();
        }

        if (snapshot.Addable is { } addable)
        {
            AddComponent.Offer(addable);
        }
        else if (reshaped)
        {
            AddComponent.Refilter();
        }

        Compare();
    }

    /// <summary>Brings this inspector's own entity up to date with its capture.</summary>
    /// <returns>Whether it gained or lost a component.</returns>
    private bool Take(InspectionSnapshot snapshot)
    {
        // Switching entity is the one time everything goes: a different entity carries different
        // components, and holding on to the old ones to reuse a row would mean showing one
        // entity's values under another one's name for a frame.
        if (snapshot.Selected != _entity)
        {
            Entity = snapshot.Selected;
            Forget();
        }

        // Before the rows read them.
        MeshKey = snapshot.Mesh?.Key;
        MaterialKey = snapshot.Material?.Name;
        SpriteSize = snapshot.SpriteSize;
        DropdownOptions = snapshot.DropdownOptions ?? [];
        BlendShapeNames = snapshot.BlendShapeNames ?? [];
        BlendShapeRanges = snapshot.BlendShapeRanges ?? [];

        bool reshaped = !_filled;
        _filled = true;

        foreach (ComponentSnapshot component in snapshot.Components)
        {
            if (_byId.TryGetValue(component.Id.Value, out ComponentViewModel? existing))
            {
                existing.Push(component);
                continue;
            }

            var created = new ComponentViewModel(this, component);
            _byId[component.Id.Value] = created;
            _components.Add(created);
            reshaped = true;
        }

        // A component can be removed from a live entity, which is a change of shape rather than of
        // value, so the rows for it go.
        if (_components.Count > snapshot.Components.Count)
        {
            Prune(snapshot);
            reshaped = true;
        }

        if (reshaped)
        {
            // In the engine's order, which a component coming back - an undo of a removal - would
            // otherwise leave it out of, at the end.
            for (int at = 0; at < snapshot.Components.Count; at++)
            {
                int now = IndexOf(snapshot.Components[at].Id);
                if (now != at)
                {
                    _components.Move(now, at);
                }
            }

            Regroup();
        }

        // An editor's rows read what the capture just put into the fields under them.
        foreach (InspectorSection section in _grouped)
        {
            if (section.Rows is { } rows)
            {
                foreach (InspectorRow row in rows)
                {
                    row.Refresh();
                }
            }
        }

        _listed = snapshot.Entities;
        if (_entity != 0)
        {
            bool disabled = Carries(snapshot, "Disabled");
            EntityHeader.Push(
                snapshot.SelectedName,
                !disabled,
                !disabled && !Carries(snapshot, "DisabledByParent"),
                _front is null ? Placeholder(snapshot) : string.Empty,
                VisibilityIn(snapshot),
                snapshot.HiddenByName,
                LayerIn(snapshot),
                snapshot.Entities.Any(entity => entity.Parent == _entity));
        }

        Surface(snapshot.Material);
        PrefabChanges = snapshot.Changed ?? Unchanged;
        PrefabAdded = snapshot.Added ?? Unchanged;
        _removed = Taken(snapshot.Removed);
        Animator = snapshot.Animator;
        SubEmitters = snapshot.SubEmitters ?? [];
        return reshaped;
    }

    /// <summary>
    /// What of the entity shows the Animation window's clip at the playhead rather than its own value,
    /// each as <c>Component/path</c> - <c>Node/width</c>, <c>UiTransform/scale</c> - which the panel
    /// tints; set with each capture by what applies it.
    /// </summary>
    public IReadOnlySet<string> Animated { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// The angles the Animation window's clip turns the entity to at the playhead, by the component and
    /// the field turned - a transform's <c>rotation</c>, a game's <c>Aim</c> - as its curves key them,
    /// 300 as 300 where the turn read back is -60, which its rotation row shows while the turn is theirs;
    /// set with each capture as <see cref="Animated"/> is.
    /// </summary>
    public IReadOnlyDictionary<(ComponentId Component, string Field), double[]> ClipAngles { get; set; } = new Dictionary<(ComponentId Component, string Field), double[]>();

    /// <summary>
    /// What the entity holds otherwise than its prefab says, as the last capture read it, by
    /// <see cref="InspectionSnapshot.Changed"/>'s keys - <c>Transform/translation.y</c>; empty for an
    /// entity no prefab supplied.
    /// </summary>
    public IReadOnlySet<string> PrefabChanges { get; private set; } = Unchanged;

    /// <summary>
    /// The components the entity carries that its prefab does not give it, by name, as the last
    /// capture read them: what its instance added; empty for an entity no prefab supplied.
    /// </summary>
    public IReadOnlySet<string> PrefabAdded { get; private set; } = Unchanged;

    /// <summary>Nothing changed of a prefab.</summary>
    private static readonly IReadOnlySet<string> Unchanged = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// The sections of what the entity's instance took off of what its prefab gives it, each headed as
    /// the component's own section is, in the order of their headings: what the Inspector draws struck
    /// through, after the entity's own. None while several are picked.
    /// </summary>
    public IReadOnlyList<RemovedSection> PrefabRemoved => _peers.Count > 0 ? [] : _removed;

    private IReadOnlyList<RemovedSection> _removed = [];

    /// <summary>What a section of a component taken off is headed, as its own section is: its editor's title, or its name in words.</summary>
    public string HeaderOfRemoved(string component)
    {
        ArgumentNullException.ThrowIfNull(component);
        return Editors.For(component)?.TitleOf(component) ?? HeaderOf(component);
    }

    /// <summary>What was taken off, a section to each heading, those of one editor's together, in the order of their headings.</summary>
    private IReadOnlyList<RemovedSection> Taken(IReadOnlyList<string>? taken) =>
        taken is null or { Count: 0 }
            ? []
            : [.. taken.GroupBy(HeaderOfRemoved)
                .Select(group => new RemovedSection(group.Key, [.. group]))
                .OrderBy(section => section.Header, StringComparer.Ordinal)];

    /// <summary>
    /// Whether <paramref name="component"/> is one the entity's instance added, which its prefab does
    /// not give it: what a teal + marks the header of. Never while several are picked.
    /// </summary>
    public bool AddsToPrefab(string component)
    {
        ArgumentNullException.ThrowIfNull(component);
        return _peers.Count == 0 && PrefabAdded.Contains(component);
    }

    /// <summary>
    /// Whether the row of <paramref name="component"/> at <paramref name="path"/> shows something the
    /// entity changed of its prefab: the field of that name, or one under it, as <c>translation</c>
    /// holds <c>translation.y</c>. Never while several are picked, whose rows show the one picked last.
    /// </summary>
    public bool ChangesPrefab(string component, string path)
    {
        ArgumentNullException.ThrowIfNull(component);
        ArgumentNullException.ThrowIfNull(path);
        if (PrefabChanges.Count == 0 || _peers.Count > 0)
        {
            return false;
        }

        string exactly = $"{component}/{path}";
        foreach (string changed in PrefabChanges)
        {
            if (changed == exactly || (changed.StartsWith(exactly, StringComparison.Ordinal) && changed.Length > exactly.Length && changed[exactly.Length] == '.'))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What the component the entity carries by <paramref name="component"/> is called, as the engine names it; null for one it does not carry.</summary>
    public string? NameOfComponent(ComponentId component) =>
        _byId.TryGetValue(component.Value, out ComponentViewModel? held) ? held.Name : null;

    /// <summary>The same, of the component the entity carries by <paramref name="component"/>; false for one it does not.</summary>
    public bool ChangesPrefab(ComponentId component, string path) =>
        _byId.TryGetValue(component.Value, out ComponentViewModel? held) && ChangesPrefab(held.Name, path);

    /// <summary>What the entity's animator plays, as the last capture read it; null for an entity with none.</summary>
    public AnimatorSnapshot? Animator { get; private set; }

    /// <summary>The sub-emitters of the entity's Particle Emitter, in the order they are under it, as the last capture read them; none for an entity with no emitter.</summary>
    public IReadOnlyList<SubEmitterSnapshot> SubEmitters { get; private set; } = [];

    /// <summary>The mesh the entity carries, as a scene names it, as the last capture read it; null for none.</summary>
    internal string? MeshKey { get; private set; }

    /// <summary>The material it is drawn with, by its path or its id, as the last capture read it; null for none.</summary>
    internal string? MaterialKey { get; private set; }

    /// <summary>The size its sprite takes from its image, as the last capture read it; null for an entity with no sprite.</summary>
    internal System.Numerics.Vector2? SpriteSize { get; private set; }

    /// <summary>The words of each of a dropdown's options, as the last capture read them; none for an entity that is no dropdown.</summary>
    internal IReadOnlyList<string> DropdownOptions { get; private set; } = [];

    /// <summary>The names of the picked node's blend shapes, as the last capture read them; none for an entity carrying none.</summary>
    internal IReadOnlyList<string> BlendShapeNames { get; private set; } = [];

    IReadOnlyList<string> IComponentHost.ItemNames(string component) => component == BlendShapes.List ? BlendShapeNames : [];

    /// <summary>The weights the picked node's blend shapes reach from and to, as the last capture read them; none for an entity carrying none.</summary>
    internal IReadOnlyList<(float Low, float High)> BlendShapeRanges { get; private set; } = [];

    FieldRange? IComponentHost.ItemRange(string component, int index) =>
        component == BlendShapes.List && index < BlendShapeRanges.Count && BlendShapeRanges[index] is var (low, high) && low < high
            ? new FieldRange(low, high)
            : null;

    /// <summary>Hands a change the header made to whoever posts it to the engine.</summary>
    /// <remarks>
    /// One of the others picked hands its change to the inspector the panel draws; that one gathers
    /// what is done to all of them, while it is, into one; see <see cref="Together"/>.
    /// </remarks>
    internal void Raise(Change change)
    {
        if (_front is { } front)
        {
            front.Raise(change);
        }
        else if (_gathered is { } gathered)
        {
            gathered.Add(change);
        }
        else
        {
            Changed?.Invoke(change);
        }
    }

    /// <summary>
    /// Gathers what is done to the selected entities, until disposed, into one change: a
    /// <see cref="ManyChange"/> while several are selected, the single change while one is.
    /// </summary>
    /// <remarks>
    /// A <see cref="ManyChange"/> even when only one of several changed: a number dragged from one
    /// entity's current value leaves that one alone in the first frame and moves it from the second, and
    /// the drag stays one entry only while each frame's change folds into the first. It is named by
    /// <paramref name="title"/> when given (a row pasted whole, whose numbers are several changes), and
    /// otherwise by the first change.
    /// </remarks>
    internal IDisposable Together(string? title = null)
    {
        if (_front is { } front)
        {
            return front.Together(title);
        }

        _gathering++;
        _gathered ??= [];
        _title ??= title;
        return new Gathering(this);
    }

    private void Gathered()
    {
        if (--_gathering > 0 || _gathered is not { } gathered)
        {
            return;
        }

        string? title = _title;
        _gathered = null;
        _title = null;

        if (gathered.Count == 0)
        {
            return;
        }

        // What was set is held on each of them: the dash goes now, not at the next capture.
        Compare();

        int picked = Math.Max(Several, 1);
        Changed?.Invoke(_peers.Count == 0 && gathered.Count == 1
            ? gathered[0]
            : new ManyChange(gathered, title is null ? Titled(gathered, picked) : _peers.Count == 0 ? title : $"{title} on {Entities(picked)}"));
    }

    /// <summary>What a menu reads for a change done to several: what was done, and to how many.</summary>
    /// <remarks>
    /// A value is named for every entity picked, since a drag goes on to reach those it started
    /// level with (see <see cref="Together"/>); what is done once, for those it was done to.
    /// </remarks>
    private static string Titled(IReadOnlyList<Change> changes, int picked)
    {
        int done = changes.Select(change => change switch
        {
            AddComponentChange added => added.Entity,
            RemoveComponentChange removed => removed.Entity,
            ResetComponentChange reset => reset.Entity,
            NameChange named => named.Entity,
            ActiveChange switched => switched.Entity,
            _ => 0UL,
        }).Distinct().Count();

        return changes[0] switch
        {
            AddComponentChange added => $"add {added.Title ?? added.Component} to {Entities(done)}",
            RemoveComponentChange removed => $"remove {removed.Title} from {Entities(done)}",
            ResetComponentChange reset => $"reset {reset.Title} on {Entities(done)}",
            NameChange => $"rename {Entities(done)}",
            ActiveChange switched => $"{switched.Name} {Entities(done)}",
            Change first => $"{first.Name} on {Entities(picked)}",
        };
    }

    private static string Entities(int count) => count == 1 ? "1 entity" : $"{count} entities";

    private sealed class Gathering(InspectorViewModel inspector) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (!_done)
            {
                _done = true;
                inspector.Gathered();
            }
        }
    }

    /// <summary>
    /// Does <paramref name="act"/> to <paramref name="component"/> and to the same component on each
    /// other entity picked, as one change; see <see cref="_peers"/>.
    /// </summary>
    internal void Across(ComponentViewModel component, Action<ComponentViewModel> act)
    {
        using IDisposable together = Together();
        act(component);

        foreach (InspectorViewModel peer in _peers)
        {
            if (peer._byId.TryGetValue(component.Id.Value, out ComponentViewModel? same))
            {
                act(same);
            }
        }
    }

    /// <summary>Does <paramref name="act"/> to a row of an editor's and to the same row on each other entity picked.</summary>
    /// <remarks>The same row is the one at the same place in the section of the same name.</remarks>
    internal void Across<TRow>(TRow row, Action<TRow> act)
        where TRow : InspectorRow
    {
        using IDisposable together = Together();
        act(row);

        if (_peers.Count == 0 || Locate(row) is not ({ } title, int[] at))
        {
            return;
        }

        foreach (InspectorViewModel peer in _peers)
        {
            if (peer.RowAt(title, at) is TRow same)
            {
                act(same);
            }
        }
    }

    /// <summary>Does <paramref name="act"/> to the entity's header and to each other entity's picked.</summary>
    internal void Across(Action<EntityHeaderViewModel> act)
    {
        using IDisposable together = Together();
        act(EntityHeader);

        foreach (InspectorViewModel peer in _peers)
        {
            act(peer.EntityHeader);
        }
    }

    /// <summary>Which section a row is in, by its title, and where in it: its place among the section's rows, then among the rows of the row it is in, if it is in one.</summary>
    private (string Title, int[] At)? Locate(InspectorRow row)
    {
        foreach (InspectorSection section in _grouped)
        {
            if (Find(section.Rows ?? [], []) is { } at)
            {
                return (section.Title, at);
            }
        }

        return null;

        int[]? Find(IReadOnlyList<InspectorRow> rows, int[] above)
        {
            for (int at = 0; at < rows.Count; at++)
            {
                if (ReferenceEquals(rows[at], row))
                {
                    return [.. above, at];
                }

                if (Find(rows[at].Within, [.. above, at]) is { } deeper)
                {
                    return deeper;
                }
            }

            return null;
        }
    }

    private InspectorRow? RowAt(string title, int at) => RowAt(title, [at]);

    private InspectorRow? RowAt(string title, int[] at)
    {
        IReadOnlyList<InspectorRow>? rows = _grouped.FirstOrDefault(section => section.Title == title)?.Rows;
        InspectorRow? found = null;
        foreach (int index in at)
        {
            if (rows is null || index >= rows.Count)
            {
                return null;
            }

            found = rows[index];
            rows = found.Within;
        }

        return found;
    }

    /// <summary>Whether a component is the entity's own - its name, whether it is switched off, its place in the tree and in a scene.</summary>
    public static bool IsEntityPart(string component) => EntityParts.Contains(component);

    /// <summary>The names of what the entity carries, or with several picked, what they all carry.</summary>
    internal HashSet<string> Carried()
    {
        HashSet<string> carried = [.. _components.Select(component => component.Name)];

        foreach (InspectorViewModel peer in _peers)
        {
            carried.IntersectWith(peer._components.Select(component => component.Name));
        }

        return carried;
    }

    /// <summary>
    /// Puts a component on the entity, or with several picked, on each of them that does not carry
    /// it, as one change.
    /// </summary>
    /// <param name="component">The name the Add Component list gave, which finds it again.</param>
    internal void Add(string component)
    {
        using IDisposable together = Together();

        foreach (InspectorViewModel each in (IEnumerable<InspectorViewModel>)[this, .. _peers])
        {
            if (each._entity != 0 && !each._components.Any(carried => carried.Name == component))
            {
                each.Raise(new AddComponentChange(each._entity, component, new AddedComponents()));
            }
        }
    }

    /// <summary>
    /// The component of a section whose script Edit Script opens: the first the game's C# or a
    /// package's declares (<see cref="Declared"/>); null for a section of the engine's alone, whose
    /// code no project holds.
    /// </summary>
    public string? ScriptedOf(InspectorSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        return Declared is { } declared ? section.Components.Select(component => component.Name).FirstOrDefault(declared) : null;
    }

    /// <summary>
    /// What removing a section would do: refuse, naming what depends on it, or remove it with what came
    /// with it that nothing left needs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Refused when another component on the entity requires it, since Bevy would leave that one
    /// missing what it needs. What Bevy computes does not count: it is computed from what is there, and
    /// goes too.
    /// </para>
    /// <para>
    /// What goes with it is what Bevy computes for it that nothing staying requires. What a person can
    /// see stays (removing a light keeps its transform), and so do the entity's own parts. Bevy's
    /// <c>remove_with_requires</c> would remove everything required, whatever else still needs it
    /// (bevy_ecs 0.20.1, <c>src/world/entity_access/world_mut.rs:1372-1378</c>), so this works it out
    /// itself.
    /// </para>
    /// <para>
    /// Markers that came with it stay. <see cref="RendererLink"/> "should persist throughout the
    /// entity's entire lifecycle" (bevy_extract 0.20.1, <c>src/sync_world.rs:116</c>), and adding it back
    /// to an entity that still has its <c>RenderEntity</c>, as an undo would, panics (<c>:233</c>).
    /// </para>
    /// <para>
    /// With several selected, it is refused when any of them would refuse, since it is removed from all
    /// of them or none.
    /// </para>
    /// </remarks>
    public Removal RemovalOf(InspectorSection section)
    {
        ArgumentNullException.ThrowIfNull(section);

        Removal removal = RemovalHere(section);
        if (!removal.Allowed)
        {
            return removal;
        }

        foreach (InspectorViewModel peer in _peers)
        {
            if (peer.Like(section) is { } same && peer.RemovalHere(same) is { Allowed: false } refused)
            {
                return refused with { Reason = $"{refused.Reason.TrimEnd('.')} on some of them." };
            }
        }

        return removal;
    }

    private Removal RemovalHere(InspectorSection section) => RemovalHere(section.Components);

    private Removal RemovalHere(IReadOnlyList<ComponentViewModel> components)
    {
        (string? refused, List<ComponentViewModel> along) = Removing(
            components,
            _components,
            static component => component.Name,
            static component => component.Computed,
            static component => component.RequiredBy);
        return refused is null ? new Removal(true, string.Empty, components, along) : new Removal(false, refused, [], []);
    }

    /// <summary>
    /// The change that takes the component <paramref name="component"/> off <paramref name="entity"/> as Remove
    /// Component does, with what Bevy worked out for it alone, for one who names the entity by id - an AI agent
    /// - rather than inspecting it: what it carries read from the world, not from what the panel shows. Engine
    /// thread; nothing is asked of the world until the change is done.
    /// </summary>
    /// <param name="world">The world the entity is in, inside its frame.</param>
    /// <param name="entity">The entity.</param>
    /// <param name="component">The component, by the engine's name.</param>
    /// <exception cref="InvalidOperationException">It does not carry the component, or something else on it depends on it, saying so.</exception>
    public RemoveComponentChange Removing(World world, ulong entity, string component)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentException.ThrowIfNullOrEmpty(component);

        ComponentId[] ids = world.ComponentsOf(entity);
        Dictionary<ComponentId, ComponentId[]> requires = ids.ToDictionary(id => id, world.Requires);
        List<CarriedComponent> carried = [.. ids.Select(id => new CarriedComponent(
            id,
            world.NameOf(id),
            (world.TraitsOf(id) & ComponentTraits.Computed) != 0,
            [.. ids.Where(other => requires[other].Contains(id)).Select(world.NameOf)]))];
        if (carried.Find(each => each.Name == component) is not { } taken || IsEntityPart(component))
        {
            throw new InvalidOperationException($"it has no {component} to remove");
        }

        (string? refused, List<CarriedComponent> along) = Removing(
            [taken],
            carried,
            static each => each.Name,
            static each => each.Computed,
            static each => each.RequiredBy);
        if (refused is not null)
        {
            throw new InvalidOperationException($"{component} cannot be removed: {refused.TrimEnd('.')}");
        }

        return new RemoveComponentChange(
            entity,
            [taken.Id],
            [.. along.Select(each => each.Id)],
            HeaderOf(component),
            (ulong)Interlocked.Increment(ref _kept));
    }

    /// <summary>A component an entity carries, as <see cref="Removing(World, ulong, string)"/> reads it from the world.</summary>
    private sealed record CarriedComponent(ComponentId Id, string Name, bool Computed, IReadOnlyList<string> RequiredBy);

    /// <summary>
    /// What taking <paramref name="taking"/> off an entity carrying <paramref name="carried"/> takes with it: refused,
    /// saying why, where something else on it that is not worked out depends on one of them; else what came along,
    /// to a fixed point - something worked out that only what is going requires goes too.
    /// </summary>
    private static (string? Refused, List<T> Along) Removing<T>(
        IReadOnlyList<T> taking,
        IReadOnlyList<T> carried,
        Func<T, string> name,
        Func<T, bool> computed,
        Func<T, IReadOnlyList<string>> requiredBy)
    {
        var going = new HashSet<string>(taking.Select(name), StringComparer.Ordinal);
        var dependents = new SortedSet<string>(StringComparer.Ordinal);

        foreach (T component in taking)
        {
            foreach (string requirer in requiredBy(component))
            {
                if (!going.Contains(requirer) && carried.FirstOrDefault(each => name(each) == requirer) is { } found && !computed(found))
                {
                    dependents.Add(requirer);
                }
            }
        }

        if (dependents.Count > 0)
        {
            string names = dependents.Count == 1
                ? dependents.First()
                : $"{string.Join(", ", dependents.Take(dependents.Count - 1))} and {dependents.Last()}";
            string verb = dependents.Count == 1 ? "depends" : "depend";
            return ($"{names} {verb} on it.", []);
        }

        var along = new List<T>();
        bool grew = true;

        while (grew)
        {
            grew = false;

            foreach (T component in carried)
            {
                IReadOnlyList<string> requirers = requiredBy(component);
                if (!computed(component) || going.Contains(name(component)) || IsEntityPart(name(component)) ||
                    requirers.Count == 0 || !requirers.All(going.Contains))
                {
                    continue;
                }

                going.Add(name(component));
                along.Add(component);
                grew = true;
            }
        }

        return (null, along);
    }

    /// <summary>
    /// Takes a component that is one of an editor's layers off every entity picked that carries it,
    /// with what Bevy worked out for it alone - an image's measured size - as Remove Component takes
    /// a section off, as one change; an entity on which something else depends on it keeps it.
    /// </summary>
    /// <param name="component">The component, by the engine's name.</param>
    internal void TakeOff(string component)
    {
        using IDisposable together = Together();

        foreach (InspectorViewModel each in (IEnumerable<InspectorViewModel>)[this, .. _peers])
        {
            if (each._entity == 0 || each.Named(component) is not { } carried || each.RemovalHere([carried]) is not { Allowed: true } removal)
            {
                continue;
            }

            each.Raise(new RemoveComponentChange(
                each._entity,
                [.. removal.Components.Select(taken => taken.Id)],
                [.. removal.Along.Select(taken => taken.Id)],
                HeaderOf(component),
                (ulong)Interlocked.Increment(ref _kept)));
        }
    }

    /// <summary>The entities shown that carry what <paramref name="section"/> shows: this one, and each other one picked with it that does too.</summary>
    public IReadOnlyList<ulong> EntitiesWith(InspectorSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (_entity == 0)
        {
            return [];
        }

        return [_entity, .. _peers.Where(peer => peer.Like(section) is not null && peer._entity != 0).Select(peer => peer._entity)];
    }

    /// <summary>
    /// Takes a section off the entity, if <see cref="RemovalOf"/> allows it, as Remove Component
    /// does, and with several picked, off each of them, as one change.
    /// </summary>
    /// <returns>Whether it asked the engine to.</returns>
    public bool Remove(InspectorSection section)
    {
        if (!RemovalOf(section).Allowed || _entity == 0)
        {
            return false;
        }

        using IDisposable together = Together();
        TakeOff(section);

        foreach (InspectorViewModel peer in _peers)
        {
            if (peer.Like(section) is { } same)
            {
                peer.TakeOff(same);
            }
        }

        return true;
    }

    private void TakeOff(InspectorSection section)
    {
        Removal removal = RemovalHere(section);

        if (!removal.Allowed || _entity == 0)
        {
            return;
        }

        Raise(new RemoveComponentChange(
            _entity,
            [.. removal.Components.Select(component => component.Id)],
            [.. removal.Along.Select(component => component.Id)],
            section.Title,
            (ulong)Interlocked.Increment(ref _kept)));
    }

    /// <summary>
    /// Whether Reset can set a section back to how a new one starts: each of its components says what a
    /// new one holds and is declared by code, on this entity and on each other one picked that shows it.
    /// </summary>
    /// <remarks>
    /// One whose code is gone is kept as it was until code declares it again, and setting it back would
    /// change what is kept for a component nothing reads; see <see cref="ComponentViewModel.Missing"/>.
    /// </remarks>
    public bool CanReset(InspectorSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        return _entity != 0
            && Resettable(section.Components)
            && _peers.All(peer => peer.Like(section) is not { } same || Resettable(same.Components));
    }

    private static bool Resettable(IReadOnlyList<ComponentViewModel> components) =>
        components.Count > 0 && components.All(component => component.HasDefault && !component.Computed && !component.Missing);

    /// <summary>
    /// Sets a section's components back to what Add Component starts them as, if <see cref="CanReset"/>
    /// allows it, as Reset does, and with several picked, on each of them that shows it, as one change.
    /// </summary>
    /// <returns>Whether it asked the engine to.</returns>
    public bool Reset(InspectorSection section)
    {
        if (!CanReset(section))
        {
            return false;
        }

        using IDisposable together = Together();
        ResetHere(section);

        foreach (InspectorViewModel peer in _peers)
        {
            if (peer.Like(section) is { } same)
            {
                peer.ResetHere(same);
            }
        }

        return true;
    }

    private void ResetHere(InspectorSection section)
    {
        if (_entity == 0)
        {
            return;
        }

        Raise(new ResetComponentChange(
            _entity,
            [.. section.Components.Select(component => component.Id)],
            section.Title,
            (ulong)Interlocked.Increment(ref _kept)));

        // A number written a moment ago is not to be held on screen over what the reset gives it.
        foreach (ComponentViewModel component in section.Components)
        {
            component.Release();
        }
    }

    private ComponentViewModel? Named(string name) =>
        _components.FirstOrDefault(component => component.Name == name);

    /// <summary>The field of <paramref name="component"/> at <paramref name="offset"/>, by its path as the rows name it; null for none.</summary>
    internal string? PathAt(ComponentId component, int offset) =>
        _byId.GetValueOrDefault(component.Value)?.Fields.FirstOrDefault(field => field.Values.Any(value => value.Offset == offset))?.Name;

    /// <summary>Whether the entity carries the component the engine names <paramref name="name"/>.</summary>
    internal bool Holds(string name) => Named(name) is not null;

    /// <summary>
    /// Puts a marker on every entity picked that does not carry it, or takes it off every one that
    /// does, as one change: what a <see cref="MarkerSwitchRow"/> does.
    /// </summary>
    /// <param name="marker">The marker, by the engine's name.</param>
    /// <param name="carry">Whether they are to carry it.</param>
    /// <param name="starting">What it starts as other than its default, put on; see <see cref="AddComponentChange.Choices"/>.</param>
    internal void Mark(string marker, bool carry, IReadOnlyList<KeyValuePair<string, string>>? starting = null)
    {
        using IDisposable together = Together();

        foreach (InspectorViewModel each in (IEnumerable<InspectorViewModel>)[this, .. _peers])
        {
            ComponentViewModel? carried = each.Named(marker);
            if (each._entity == 0 || (carried is not null) == carry)
            {
                continue;
            }

            each.Raise(carry
                ? new AddComponentChange(each._entity, marker, new AddedComponents(), HeaderOf(marker), starting)
                : new RemoveComponentChange(each._entity, [carried!.Id], [], HeaderOf(marker), (ulong)Interlocked.Increment(ref _kept)));
        }
    }

    /// <summary>Several numbers in one component, changed together - an editor's row writing a whole value.</summary>
    internal void Edited(ComponentViewModel component, IReadOnlyList<ValueEdit> edits, string what)
    {
        if (_entity == 0 || component.Computed || edits.Count == 0)
        {
            return;
        }

        Raise(new FieldsChange(
            [.. edits.Select(edit => new FieldEdit(_entity, component.Id, edit.Offset, edit.Kind, edit.Previous))],
            [.. edits.Select(edit => new FieldEdit(_entity, component.Id, edit.Offset, edit.Kind, edit.Value))],
            what));
    }

    IDisposable IComponentHost.Together(string? title) => Together(title);

    void IComponentHost.Across(ComponentViewModel component, Action<ComponentViewModel> act) => Across(component, act);

    void IComponentHost.Edited(ComponentId component, ValueEdit edit) => Edited(component, edit);

    void IComponentHost.Chose(ComponentId component, string path, string before, string after, string what) => Chose(component, path, before, after, what);

    internal void Edited(ComponentId component, ValueEdit edit)
    {
        if (_entity == 0)
        {
            return;
        }

        Raise(new FieldChange(
            new FieldEdit(_entity, component, edit.Offset, edit.Kind, edit.Previous) { Text = edit.PreviousText },
            new FieldEdit(_entity, component, edit.Offset, edit.Kind, edit.Value) { Text = edit.Text },
            edit.What));
    }

    /// <summary>An enum in a component, set to another value: a variant chosen, or a number in it changed.</summary>
    internal void Chose(ComponentId component, string path, string before, string after, string what)
    {
        if (_entity == 0)
        {
            return;
        }

        Raise(new ChoiceChange(_entity, component, path, before, after, what));
    }

    /// <summary>A surface changed, read out of <paramref name="file"/> or, empty, out of none; see <see cref="SurfaceChange.File"/>.</summary>
    internal void Edited(MaterialId material, MaterialSpec before, MaterialSpec after, string what, string file) =>
        Raise(new SurfaceChange(
            new MaterialEdit(material, before),
            new MaterialEdit(material, after),
            what,
            file));

    internal void Edited(ShaderValueEdit before, ShaderValueEdit after, string what, string file) =>
        Raise(new ShaderValueChange(before, after, what, file));

    internal void Edited(ShaderDrawEdit before, ShaderDrawEdit after, string what, string file) =>
        Raise(new ShaderDrawChange(before, after, what, file));

    /// <summary>Stops holding everything the panel asked for.</summary>
    /// <remarks>
    /// <b>What an undo means to a panel.</b> Both holds exist so that a value a person wrote stays
    /// on screen until the world reports it back; undoing means the world is about to report
    /// something different on purpose, so a hold left in place would refuse that correction until
    /// its patience ran out. Blunt on purpose - an undo is rare and a wrong number on screen is
    /// not.
    /// </remarks>
    public void Release()
    {
        foreach (ComponentViewModel component in _components)
        {
            component.Release();
        }

        _material?.Release();
        (_file as MaterialFileViewModel)?.Release();
        EntityHeader.Release();

        foreach (InspectorSection section in _grouped)
        {
            if (section.Rows is { } rows)
            {
                foreach (InspectorRow row in rows)
                {
                    row.Release();
                }
            }
        }

        foreach (InspectorViewModel peer in _peers)
        {
            peer.Release();
        }
    }

    /// <summary>Drops everything the entity side of the panel is holding.</summary>
    /// <remarks>
    /// Three things rather than one, because a component row, the lookup that finds it and the
    /// surface underneath are all the same answer to "what is this entity": leaving any of them
    /// would show part of one entity under another one's name.
    /// </remarks>
    private void Forget()
    {
        _components.Clear();
        _byId.Clear();
        _filled = false;
        Material = null;
        EntityHeader.Forget();
        Regroup();
    }

    /// <summary>
    /// Works out what the panel shows from what this entity's components group into and, with
    /// several picked, what theirs do: every section they all have, alike, and the names of the
    /// rest.
    /// </summary>
    /// <remarks>
    /// Alike means the same components, which is what an edit reaches on each, and rows of the same
    /// kinds, which is what it reaches them through; an editor whose rows could not be built on one
    /// of them - a camera with no projection Bevy knows - makes its section differ there.
    /// </remarks>
    private void Share()
    {
        if (_peers.Count == 0)
        {
            Sections = _grouped;
            Unshown = _unshownHere;
            Common = [.. _components];
            Partial = [];
            return;
        }

        // Until each has been captured there is nothing to say they have in common.
        if (!_filled || _peers.Any(peer => !peer._filled))
        {
            Sections = [];
            Unshown = [];
            Common = [];
            Partial = [];
            return;
        }

        var partial = new List<string>();
        void Only(string name)
        {
            if (!partial.Contains(name))
            {
                partial.Add(name);
            }
        }

        var shown = new List<InspectorSection>();
        foreach (InspectorSection section in _grouped)
        {
            if (_peers.All(peer => peer.Like(section) is not null))
            {
                shown.Add(section);
            }
            else
            {
                Only(section.Title);
            }
        }

        foreach (InspectorViewModel peer in _peers)
        {
            foreach (InspectorSection section in peer._grouped)
            {
                if (Like(section) is null)
                {
                    Only(section.Title);
                }
            }
        }

        HashSet<string> carried = Carried();
        foreach (string name in _unshownHere.Concat(_peers.SelectMany(peer => peer._unshownHere)))
        {
            if (!carried.Contains(name))
            {
                Only(name);
            }
        }

        Sections = shown;
        Unshown = [.. _unshownHere.Where(carried.Contains)];
        Common = [.. _components.Where(component => _peers.All(peer => peer._byId.ContainsKey(component.Id.Value)))];
        Partial = partial;
    }

    /// <summary>
    /// This entity's section like <paramref name="section"/> of another's, or null; see
    /// <see cref="Share"/>. Alike where they hold the same components, less those the editor's
    /// switches stand for (<see cref="ComponentEditor.Optional"/>).
    /// </summary>
    private InspectorSection? Like(InspectorSection section)
    {
        static IEnumerable<uint> Held(InspectorSection of) =>
            of.Components.Where(component => of.Editor?.Optional(component.Name) != true).Select(component => component.Id.Value).Order();

        foreach (InspectorSection mine in _grouped)
        {
            if (mine.Title != section.Title
                || !Held(mine).SequenceEqual(Held(section))
                || (mine.Rows?.Count ?? -1) != (section.Rows?.Count ?? -1))
            {
                continue;
            }

            if (mine.Rows is null || mine.Rows.Zip(section.Rows!).All(pair => pair.First.GetType() == pair.Second.GetType()))
            {
                return mine;
            }
        }

        return null;
    }

    /// <summary>
    /// Says of every value the panel shows whether the others picked hold another, which the panel
    /// shows as a dash.
    /// </summary>
    /// <remarks>
    /// At every capture, since a value can come to differ with nothing reshaped, and with one picked
    /// too, which is what takes every dash away when the others are let go of.
    /// </remarks>
    private void Compare()
    {
        foreach (ComponentViewModel component in _components)
        {
            component.Compare([.. _peers.Select(peer => peer._byId.GetValueOrDefault(component.Id.Value)).OfType<ComponentViewModel>()]);
        }

        foreach (InspectorSection section in _grouped)
        {
            for (int at = 0; at < (section.Rows?.Count ?? 0); at++)
            {
                section.Rows![at].Compare([.. _peers.Select(peer => peer.RowAt(section.Title, at)).OfType<InspectorRow>()]);
            }
        }

        EntityHeader.Compare([.. _peers.Select(peer => peer.EntityHeader)]);

        bool same = _peers.All(peer => peer._material?.Id == _material?.Id);
        if (same != _sameMaterial)
        {
            _sameMaterial = same;
        }
    }

    /// <summary>The sections the normal view shows before the rest, in this order, where the entity has them; see <see cref="Regroup"/>.</summary>
    private static readonly string[] FirstSections = ["Transform", "Text", "Style Sheets", "UiClasses", "UiPreviewClasses"];

    /// <summary>Works out <see cref="Sections"/> and <see cref="Unshown"/> from what the entity carries.</summary>
    /// <remarks>
    /// <para>The first rule that applies wins:</para>
    /// <list type="number">
    /// <item>The entity's own parts belong to the header and the hierarchy.</item>
    /// <item>What Bevy computes is not editable, and is hidden in the normal view.</item>
    /// <item>A component an editor takes on goes to that editor's section.</item>
    /// <item>
    /// A marker (no bytes) that another component required came with it, and is hidden; one added on
    /// purpose shows as an empty section, since being there is all a marker says.
    /// </item>
    /// <item>What the engine cannot describe is listed by name at the bottom.</item>
    /// <item>Everything else gets a section of its own in the generic editor.</item>
    /// </list>
    /// <para>
    /// The transform comes first, whatever the engine's order, since nearly everything has one. On a UI
    /// element, what it shows (its text, stylesheets and classes) comes before its layout and fill
    /// section, which has dozens of rows.
    /// </para>
    /// </remarks>
    private void Regroup()
    {
        var sections = new List<(string Title, List<ComponentViewModel> Members, ComponentEditor? Editor)>();
        var claimed = new Dictionary<ComponentEditor, List<ComponentViewModel>>();
        var unshown = new List<string>();
        bool sprite = _components.Any(component => component.Name == SpriteEditor.Component);

        foreach (ComponentViewModel component in _components)
        {
            // What Bevy draws a sprite with is not shown on it: the sprite says what it is drawn with in its own section.
            if (EntityParts.Contains(component.Name) || component.Computed || (sprite && SceneDocument.SpriteDrawing.Contains(component.Name)))
            {
                continue;
            }

            if (Editors.For(component.Name) is { } editor)
            {
                if (!claimed.TryGetValue(editor, out List<ComponentViewModel>? members))
                {
                    members = [];
                    claimed[editor] = members;
                    sections.Add((editor.Title, members, editor));
                }

                members.Add(component);
                continue;
            }

            if (component.Size == 0 && component.Required)
            {
                continue;
            }

            if (!component.Described && !component.HasChoices && component.Size > 0)
            {
                unshown.Add(component.Name);
                continue;
            }

            sections.Add((component.Name, [component], null));
        }

        // Within an editor's section, what it is for first and the rest in the order it names them;
        // headed by the first, for an editor of several kinds of thing.
        foreach ((ComponentEditor editor, List<ComponentViewModel> members) in claimed)
        {
            members.Sort((a, b) => IndexIn(editor, a.Name).CompareTo(IndexIn(editor, b.Name)));
        }

        for (int at = 0; at < sections.Count; at++)
        {
            if (sections[at] is (_, List<ComponentViewModel> members, ComponentEditor editor))
            {
                sections[at] = (editor.TitleOf(members[0].Name), members, editor);
            }
        }

        int placed = 0;
        foreach (string title in FirstSections)
        {
            int at = sections.FindIndex(placed, section => section.Title == title);
            if (at >= placed)
            {
                (string, List<ComponentViewModel>, ComponentEditor?) first = sections[at];
                sections.RemoveAt(at);
                sections.Insert(placed++, first);
            }
        }

        _grouped = [.. sections.Select(section => new InspectorSection(
            section.Title,
            section.Members,
            section.Editor,
            Owned(section.Editor?.Build(new InspectorRows(this, section.Members))))
        {
            Header = section.Editor is null ? HeaderOf(section.Title) : section.Title,
            Namespace = section.Editor is null && Declared is { } declared && declared(section.Title) ? NamespaceOf(section.Title) : null,
        })];
        _unshownHere = unshown;
        Share();
    }

    /// <summary>Tells each of an editor's rows which inspector it is in, for what it does to every entity picked - the rows inside a row too.</summary>
    private IReadOnlyList<InspectorRow>? Owned(IReadOnlyList<InspectorRow>? rows)
    {
        foreach (InspectorRow row in rows ?? [])
        {
            row.Inspector = this;
            Owned(row.Within);
        }

        return rows;
    }

    /// <summary>An editor registered: every section worked out again, the others' picked too.</summary>
    private void Reregister()
    {
        foreach (InspectorViewModel peer in _peers)
        {
            peer.Regroup();
        }

        Regroup();
        Compare();
    }

    private int IndexOf(ComponentId component)
    {
        for (int at = 0; at < _components.Count; at++)
        {
            if (_components[at].Id == component)
            {
                return at;
            }
        }

        return -1;
    }

    private static int IndexIn(ComponentEditor editor, string component)
    {
        for (int at = 0; at < editor.Components.Count; at++)
        {
            if (editor.Components[at] == component)
            {
                return at;
            }
        }

        return int.MaxValue;
    }

    private static bool Carries(InspectionSnapshot snapshot, string component)
    {
        foreach (ComponentSnapshot carried in snapshot.Components)
        {
            if (carried.Name == component)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The layer the entity is on, as its <c>EntityLayer</c> says: Default for one with none.</summary>
    private static int LayerIn(InspectionSnapshot snapshot) =>
        snapshot.Components.FirstOrDefault(component => component.Name == "EntityLayer")?.Fields
            .FirstOrDefault(field => field.Name == "layer") is { Values: [var layer, ..] }
            ? (int)layer.ToInt64()
            : LayerSettings.Default;

    /// <summary>
    /// Everything under <paramref name="entity"/>, every level down, as the last capture listed the
    /// world: what Change Children puts on its layer too.
    /// </summary>
    internal List<ulong> Below(ulong entity)
    {
        var under = new List<ulong>();
        var looking = new Queue<ulong>([entity]);
        while (looking.Count > 0)
        {
            ulong parent = looking.Dequeue();
            foreach (EntitySnapshot child in _listed.Where(listed => listed.Parent == parent))
            {
                under.Add(child.Id);
                looking.Enqueue(child.Id);
            }
        }

        return under;
    }

    /// <summary>The selected entity's <c>Visibility</c>, as a capture read it: its variant, or null for none.</summary>
    private static EntityVisibility? VisibilityIn(InspectionSnapshot snapshot)
    {
        if (snapshot.Components.FirstOrDefault(component => component.Name == "Visibility") is not { } carried)
        {
            return null;
        }

        string? value = carried.Choices?.FirstOrDefault(choice => choice.Choice.Path.Length == 0)?.Value;
        return value is not null && ComponentChoice.VariantOf(value) is { } variant && Enum.TryParse(variant, out EntityVisibility state)
            ? state
            : EntityVisibility.Inherited;
    }

    /// <summary>What the hierarchy lists the selected entity as when it has no name, if it is on the page.</summary>
    private static string Placeholder(InspectionSnapshot snapshot)
    {
        foreach (EntitySnapshot entity in snapshot.Entities)
        {
            if (entity.Id == snapshot.Selected)
            {
                return EntityViewModel.Numbered(entity);
            }
        }

        return string.Empty;
    }

    /// <summary>Brings the material section up to date, or builds it, or takes it away.</summary>
    /// <remarks>
    /// Matched by id and updated in place for the same reason a component is: a section rebuilt
    /// ten times a second could not be typed into. It is rebuilt when the <i>id</i> changes, which
    /// is a different surface and therefore different numbers, and removed when the entity stops
    /// being drawn - which a person can cause from the inspector itself.
    /// </remarks>
    private void Surface(MaterialSnapshot? material)
    {
        if (material is null)
        {
            if (_material is not null)
            {
                Material = null;
            }

            return;
        }

        if (_material is { } existing && existing.Id == material.Id)
        {
            existing.Push(material);
            return;
        }

        Material = new MaterialViewModel(this, material);
    }

    private void Prune(InspectionSnapshot snapshot)
    {
        var present = new HashSet<uint>(snapshot.Components.Count);
        foreach (ComponentSnapshot component in snapshot.Components)
        {
            present.Add(component.Id.Value);
        }

        for (int i = _components.Count - 1; i >= 0; i--)
        {
            if (present.Contains(_components[i].Id.Value))
            {
                continue;
            }

            _byId.Remove(_components[i].Id.Value);
            _components.RemoveAt(i);
        }
    }
}
