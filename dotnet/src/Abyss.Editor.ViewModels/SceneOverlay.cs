using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What the Scene panel draws over the scene, asked of the world as each frame of the interface is
/// drawn: the lights and cameras it marks, and the outline of what is picked; and where what is
/// picked is, for its handles, and what they move it to.
/// </summary>
/// <remarks>
/// <para>
/// <b>Asked, not posted.</b> Everything else the panels learn of the world arrives a capture behind,
/// which a panel of rows cannot tell. An outline can: drawn from where the camera was a frame ago, it
/// would trail what it goes round by a frame while the camera flies. The editor draws its interface
/// inside the engine's frame, on the engine's thread, so it asks then, with the camera where the
/// frame draws the scene from.
/// </para>
/// <para>
/// An interface, so the panels hold no world: a test gives them one, or none, which draws nothing.
/// </para>
/// </remarks>
public interface ISceneOverlay
{
    /// <summary>Every light and camera the panel marks; see <see cref="World.SceneMarkers"/>.</summary>
    IReadOnlyList<SceneMarker> Markers();

    /// <summary>
    /// The outline of what <paramref name="picked"/> draws, and of what is under it, seen through
    /// <paramref name="lens"/>; see <see cref="World.Outline"/>. Good until it is asked again.
    /// </summary>
    ReadOnlySpan<OutlineEdge> Outline(IReadOnlyList<ulong> picked, Lens lens);

    /// <summary>What of <paramref name="picked"/> the handles can move, as they move it; see <see cref="World.Placements"/>.</summary>
    IReadOnlyList<HandlePlacement> Placements(IReadOnlyList<ulong> picked);

    /// <summary>
    /// How far along a ray from <paramref name="origin"/> what is drawn over the rest there is, in
    /// world units: a sprite, drawn over everything 3D, or else the nearest mesh; null where it
    /// passes through nothing. See <see cref="World.CastRay"/>.
    /// </summary>
    float? Nearest(Vector3 origin, Vector3 direction) => null;

    /// <summary>
    /// The entities seen in the rectangle from <paramref name="from"/> to <paramref name="to"/> of a
    /// view seen through <paramref name="lens"/>, each once; see <see cref="World.SeenIn"/>.
    /// </summary>
    IReadOnlyList<ulong> Seen(Lens lens, Vector2 from, Vector2 to) => [];

    /// <summary>Every joint of every skin the panel draws the bones of; see <see cref="World.SceneBones"/>.</summary>
    IReadOnlyList<SceneBone> Bones() => [];

    /// <summary>
    /// Gives each entity its transform at once, and works out where it and what is under it are, so
    /// what is drawn over the scene after is where the scene is drawn; see <see cref="World.SetTransforms"/>.
    /// </summary>
    void Place(IReadOnlyList<Placed> moves);

    /// <summary>
    /// A number an entity's component holds, as it is now, as a write of it names it: what a dot on a
    /// light's shape writes over. Null where the entity carries no such component, or it no such
    /// field of one 32-bit number.
    /// </summary>
    FieldEdit? Field(ulong entity, string component, string field);

    /// <summary>
    /// The whole of an enum component an entity carries, written as the engine writes one, and the
    /// component: what a dot on a camera's shape writes over. Null where it carries no such component.
    /// </summary>
    (ComponentId Component, string Value)? Choice(ulong entity, string component);

    /// <summary>
    /// What an entity's component holds at <paramref name="path"/> among its choices, written as the
    /// engine writes one, and the component: the size a sprite is given, which the Rect tool writes
    /// over. Null where it carries no such component, or it nothing there; the whole of it for an
    /// empty path, as <see cref="Choice(ulong, string)"/> gives.
    /// </summary>
    (ComponentId Component, string Value)? Choice(ulong entity, string component, string path) =>
        path.Length == 0 ? Choice(entity, component) : null;

    /// <summary>
    /// Says that <paramref name="picked"/> is what the editor has picked, for a game's systems to read
    /// from the next frame on, and gives the lines the game's gizmos drew, for the panel to draw under
    /// its own marks: what its Rust last drew with Bevy's <c>Gizmos</c>, then what its C# systems last
    /// drew with theirs; see <see cref="World.Select"/>, <see cref="World.GameGizmos"/> and
    /// <see cref="Abyss.Core.Gizmos"/>. Good until it is asked again.
    /// </summary>
    ReadOnlySpan<GizmoSegment> GameGizmos(IReadOnlyList<ulong> picked);

    /// <summary>
    /// Has the Scene panel's camera draw the scene as <paramref name="wanted"/> says, and says how it
    /// is drawn: shaded where the GPU draws no lines; see <see cref="World.SetSceneDraw"/>.
    /// </summary>
    SceneDraw Draw(SceneDraw wanted);

    /// <summary>Every component a plugin edits in the Scene view, and what its button reads; see <see cref="World.EditableInScene"/>.</summary>
    IReadOnlyList<SceneEditable> EditableInScene() => [];

    /// <summary>
    /// An entity's component edited in the Scene view, as it is now: null where none edits it there,
    /// or the entity carries none. See <see cref="World.SceneEditBytes"/>.
    /// </summary>
    byte[]? SceneEditBytes(ulong entity, ComponentId component) => null;

    /// <summary>
    /// The handles of an entity's component as <paramref name="bytes"/> hold it, as its plugin says:
    /// null where none says. See <see cref="World.SceneHandles"/>.
    /// </summary>
    SceneEditHandles? SceneHandles(ulong entity, ComponentId component, byte[] bytes) => null;

    /// <summary>
    /// An entity's component as <paramref name="from"/> holds it, changed by <paramref name="edit"/>
    /// as its plugin says, nothing written: null where none says. See <see cref="World.SceneEdited"/>.
    /// </summary>
    byte[]? SceneEdited(ulong entity, ComponentId component, byte[] from, SceneEdit edit) => null;

    /// <summary>
    /// Has the Scene panel draw its grid, or not, upright for its 2D view; see
    /// <see cref="World.SetSceneGrid"/>. Nothing for a world that draws none.
    /// </summary>
    void Grid(bool shown, bool upright)
    {
    }

    /// <summary>
    /// Has the Scene panel draw what it shows lit by the 2D lights, or as the art is; see
    /// <see cref="World.SetSceneLights2D"/>. Nothing for a world that draws none.
    /// </summary>
    void Lights2D(bool shown)
    {
    }

    /// <summary>
    /// Has the Scene panel draw the sky the game's camera draws, or its clear color; see
    /// <see cref="World.SetSceneSky"/>. Nothing for a world that draws none.
    /// </summary>
    void Sky(bool shown)
    {
    }

    /// <summary>
    /// The elements of the UI document open on its own drawn under <paramref name="at"/> on its
    /// canvas, as a share of the picture's width and height, the one on top first; see
    /// <see cref="World.PickInUiCanvas"/>.
    /// </summary>
    IReadOnlyList<ulong> CanvasPick(Vector2 at) => [];

    /// <summary>
    /// Where an element of the UI document open on its own is drawn on its canvas, its corners as
    /// shares of the picture's width and height; null where it is not drawn. See
    /// <see cref="World.UiCanvasCorners"/>.
    /// </summary>
    Vector2[]? CanvasCorners(ulong element) => null;

    /// <summary>
    /// How an element of the UI document open on its own is laid out on its canvas, in the
    /// document's pixels; null where it is not drawn. See <see cref="World.UiCanvasLaidOut"/>.
    /// </summary>
    UiCanvasLaid? CanvasLaid(ulong element) => null;

    /// <summary>
    /// Each field of an element of the UI document open on its own a stylesheet's rule sets as it is
    /// drawn on its canvas, with the rule; none where it is not drawn. See <see cref="World.UiCanvasRules"/>.
    /// </summary>
    IReadOnlyList<UiRule> CanvasRules(ulong element) => [];

    /// <summary>
    /// Every rule of the sheets of the UI document open on its own applying to an element drawn on its
    /// canvas, with the elements it applies to; none while none is drawn. See <see cref="World.UiCanvasMatched"/>.
    /// </summary>
    IReadOnlyList<UiMatch> CanvasMatched() => [];

    /// <summary>
    /// What a selector can name an element of the UI document open on its own by, as it is drawn on its
    /// canvas; null where it is not drawn. See <see cref="World.UiCanvasNamed"/>.
    /// </summary>
    UiNamed? CanvasNamed(ulong element) => null;

    /// <summary>
    /// Holds an element of the UI document open on its own in states on its canvas, or lets it go
    /// with none; see <see cref="World.HoldInUiCanvas"/>. Nothing for a world that draws none.
    /// </summary>
    void CanvasHold(ulong element, UiStates states)
    {
    }
}

/// <summary>What a world says to draw over the Scene panel. Engine thread.</summary>
/// <param name="world">The world, on whose thread the interface is drawn.</param>
public sealed class WorldOverlay(World world) : ISceneOverlay
{
    private OutlineEdge[]? _edges;
    private GizmoSegment[]? _segments;
    private GizmoSegment[] _both = [];
    private readonly List<GizmoSegment> _drawn = [];
    private ulong[] _picked = [];
    private ulong[] _kept = [];

    /// <summary>
    /// Adds the lines the game's C# systems drew with their gizmos to the list it is given, and says
    /// how many: the schedules the editor runs them in, asked for <see cref="GameGizmos"/>. None
    /// before a game is open.
    /// </summary>
    public Func<List<GizmoSegment>, int>? Drawn { get; set; }

    /// <inheritdoc/>
    public IReadOnlyList<SceneMarker> Markers() => world.SceneMarkers();

    /// <inheritdoc/>
    public IReadOnlyList<SceneBone> Bones() => world.SceneBones();

    /// <inheritdoc/>
    public IReadOnlyList<ulong> CanvasPick(Vector2 at) => world.PickInUiCanvas(at);

    /// <inheritdoc/>
    public Vector2[]? CanvasCorners(ulong element) => world.UiCanvasCorners(element);

    /// <inheritdoc/>
    public UiCanvasLaid? CanvasLaid(ulong element) => world.UiCanvasLaidOut(element);

    /// <inheritdoc/>
    public IReadOnlyList<UiRule> CanvasRules(ulong element) => world.UiCanvasRules(element);

    /// <inheritdoc/>
    public IReadOnlyList<UiMatch> CanvasMatched() => world.UiCanvasMatched();

    /// <inheritdoc/>
    public UiNamed? CanvasNamed(ulong element) => world.UiCanvasNamed(element);

    /// <inheritdoc/>
    public void CanvasHold(ulong element, UiStates states) => world.HoldInUiCanvas(element, states);

    /// <inheritdoc/>
    public SceneDraw Draw(SceneDraw wanted) => world.SetSceneDraw(wanted);

    /// <inheritdoc/>
    public IReadOnlyList<SceneEditable> EditableInScene() => world.EditableInScene;

    /// <inheritdoc/>
    public byte[]? SceneEditBytes(ulong entity, ComponentId component) => world.SceneEditBytes(entity, component);

    /// <inheritdoc/>
    public SceneEditHandles? SceneHandles(ulong entity, ComponentId component, byte[] bytes)
    {
        var handles = new SceneEditHandles();
        return world.SceneHandles(entity, component, bytes, handles) ? handles : null;
    }

    /// <inheritdoc/>
    public byte[]? SceneEdited(ulong entity, ComponentId component, byte[] from, SceneEdit edit) =>
        world.SceneEdited(entity, component, from, edit);

    /// <inheritdoc/>
    public void Grid(bool shown, bool upright) => world.SetSceneGrid(shown, upright);

    /// <inheritdoc/>
    public void Lights2D(bool shown) => world.SetSceneLights2D(shown);

    /// <inheritdoc/>
    public void Sky(bool shown) => world.SetSceneSky(shown);

    /// <inheritdoc/>
    public ReadOnlySpan<OutlineEdge> Outline(IReadOnlyList<ulong> picked, Lens lens)
    {
        int count = world.Outline(Copied(picked), lens, ref _edges);
        return _edges.AsSpan(0, count);
    }

    /// <inheritdoc/>
    public ReadOnlySpan<GizmoSegment> GameGizmos(IReadOnlyList<ulong> picked)
    {
        // Said to the world once, which tells the game's Rust and its C# alike.
        ulong[] said = Copied(picked);
        if (_kept.Length < said.Length)
        {
            _kept = new ulong[said.Length];
        }

        world.Select(said, _kept);
        int count = world.GameGizmos(ref _segments);
        if (Drawn is not { } drawn)
        {
            return _segments.AsSpan(0, count);
        }

        _drawn.Clear();
        drawn(_drawn);

        int total = count + _drawn.Count;
        if (_both.Length < total)
        {
            _both = new GizmoSegment[total];
        }

        _segments.AsSpan(0, count).CopyTo(_both);
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_drawn).CopyTo(_both.AsSpan(count));
        return _both.AsSpan(0, total);
    }

    /// <summary>What is picked, in a buffer kept from one frame to the next.</summary>
    private ulong[] Copied(IReadOnlyList<ulong> picked)
    {
        ArgumentNullException.ThrowIfNull(picked);

        if (_picked.Length != picked.Count)
        {
            _picked = new ulong[picked.Count];
        }

        for (int i = 0; i < picked.Count; i++)
        {
            _picked[i] = picked[i];
        }

        return _picked;
    }

    /// <inheritdoc/>
    public IReadOnlyList<HandlePlacement> Placements(IReadOnlyList<ulong> picked)
    {
        ArgumentNullException.ThrowIfNull(picked);
        return world.Placements([.. picked]);
    }

    /// <inheritdoc/>
    public float? Nearest(Vector3 origin, Vector3 direction) =>
        world.CastRay(origin, direction) is [var nearest, ..] ? nearest.Distance : null;

    /// <inheritdoc/>
    public IReadOnlyList<ulong> Seen(Lens lens, Vector2 from, Vector2 to) => world.SeenIn(lens, from, to);

    /// <inheritdoc/>
    public void Place(IReadOnlyList<Placed> moves)
    {
        ArgumentNullException.ThrowIfNull(moves);
        world.SetTransforms([.. moves]);
    }

    /// <inheritdoc/>
    public FieldEdit? Field(ulong entity, string component, string field)
    {
        if (world.ComponentByName(component) is not { } id || world.LayoutOf(id) is not { } layout)
        {
            return null;
        }

        ComponentField[] found = [.. layout.Fields.Where(each => each.Name == field && each.Kind == FieldKind.F32 && each.Count == 1)];
        if (found.Length != 1 || !Array.Exists(world.ComponentsOf(entity), carried => carried == id))
        {
            return null;
        }

        var bytes = new byte[layout.Size];
        world.ReadComponent(entity, id, bytes);
        return new FieldEdit(entity, id, found[0].Offset, FieldKind.F32, BitConverter.ToSingle(bytes, found[0].Offset));
    }

    /// <inheritdoc/>
    public (ComponentId Component, string Value)? Choice(ulong entity, string component)
    {
        if (world.ComponentByName(component) is not { } id || !Array.Exists(world.ComponentsOf(entity), carried => carried == id))
        {
            return null;
        }

        return world.ChoicesIn(entity, id).TryGetValue(string.Empty, out string? value) ? (id, value) : null;
    }

    /// <inheritdoc/>
    public (ComponentId Component, string Value)? Choice(ulong entity, string component, string path)
    {
        if (world.ComponentByName(component) is not { } id || !Array.Exists(world.ComponentsOf(entity), carried => carried == id))
        {
            return null;
        }

        return world.ChoicesIn(entity, id).TryGetValue(path, out string? value) ? (id, value) : null;
    }
}
