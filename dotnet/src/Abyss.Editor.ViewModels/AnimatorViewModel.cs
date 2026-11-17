using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>A clip a state can play: a model's, by its path and its own name, or a clip file's.</summary>
/// <param name="Path">What a state names it by: <c>models/fox.glb#Walk</c>, or <c>sprites/coin.anim</c>.</param>
/// <param name="Model">The identity of the file it is in, its model or its clip file, which finds it where it moves.</param>
/// <param name="Name">The clip's own name: <c>Walk</c>, or a clip file's, <c>coin</c>.</param>
public sealed record ClipChoice(string Path, AssetGuid Model, string Name)
{
    /// <summary>The path of the file it is in: <c>models/fox.glb</c>, or the clip file's own.</summary>
    public string ModelPath => Path.IndexOf('#', StringComparison.Ordinal) is var at and >= 0 ? Path[..at] : Path;

    /// <summary>
    /// The model it is for, by its path: the one its file names as its Skeleton, or its file's own —
    /// what a picker groups it under, so a model's clips exported on their own are offered beside its own.
    /// </summary>
    public string For { get; init; } = string.Empty;
}

/// <summary>One bone of a model, as a layer's mask ticks it: its name, how deep it is in the model's tree, and where everything under it ends.</summary>
/// <param name="Name">What the model calls it, and a mask names it by.</param>
/// <param name="Depth">How many bones are above it: 0 for one at the top.</param>
/// <param name="End">The place after the last bone under it in the list it is in, the bones under it coming straight after it.</param>
public readonly record struct MaskBone(string Name, int Depth, int End);

/// <summary>A model a mask's bones can be ticked on: its path and its identity.</summary>
/// <param name="Path"><c>models/fox.glb</c>.</param>
/// <param name="Id">Its identity.</param>
public readonly record struct ModelChoice(string Path, AssetGuid Id);

/// <summary>What a state plays.</summary>
public enum StateMotion
{
    /// <summary>One clip.</summary>
    Clip,

    /// <summary>A blend space along one field: its clips on a line.</summary>
    BlendSpace1D,

    /// <summary>A blend space along two fields: its clips on a plane.</summary>
    BlendSpace2D,
}

/// <summary>
/// The Animator panel: an animator controller's layers and their states in order, edited as a list,
/// and, while the game plays, what the animator it follows plays lit up.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it follows.</b> The controller an entity picked in the hierarchy names in its Animator's
/// Controller slot, and that entity, whose animator it shows live; or a controller file picked in
/// the Project panel. An entity or a file with no controller leaves it where it was, and a row or a
/// layer picked in it — which the Inspector shows, one selection with entities and files — leaves
/// it following what it did.
/// </para>
/// <para>
/// <b>An edit is the file written</b>: each changes a copy of what the file says and raises a
/// <see cref="ControllerFileChange"/>, the text before and after, which the editor writes, has the
/// world read again, and keeps for an undo, as a material file's change is.
/// </para>
/// <para>
/// Interface thread, but for the work it posts to the engine.
/// </para>
/// </remarks>
public sealed class AnimatorViewModel : ObservableObject
{
    /// <summary>What a new state is called, numbered where one is already.</summary>
    public const string NewStateName = "New State";

    /// <summary>What a new layer is called, numbered where one is already.</summary>
    public const string NewLayerName = "New Layer";

    private readonly IEngineGateway _engine;
    private readonly Func<string?> _assets;
    private readonly Func<AssetDatabase> _database;
    private readonly Func<IReadOnlyList<ClipChoice>> _clips;
    private readonly Func<IReadOnlyList<ModelChoice>> _models;
    private readonly Func<string, IReadOnlyList<MaskBone>> _bones;
    private readonly Func<bool> _playing;
    private readonly object _gate = new();
    private readonly Dictionary<string, ConditionMistake?> _checked = new(StringComparer.Ordinal);
    private readonly HashSet<string> _asking = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _wrote = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<ConditionField> _fields = [];
    private bool _fieldsAsked;
    private IReadOnlyList<LayerRun>? _heard;
    private IReadOnlyList<string> _heardActions = [];
    private int _listening;
    private int _asked;

    /// <summary>Starts it following nothing.</summary>
    /// <param name="engine">Where the world is asked what a condition can read, whether one is right, and what an animator plays.</param>
    /// <param name="assets">The asset folder a controller's path is under, or null with no game open.</param>
    /// <param name="database">The asset folder's identities, by which an Animator names its controller.</param>
    /// <param name="clips">The clips a state can play.</param>
    /// <param name="playing">Whether the game plays, so the animator followed is shown live.</param>
    /// <param name="models">The models a mask's bones can be ticked on; none where not given.</param>
    /// <param name="bones">A model's bones by its path, in its tree's order; none where not given.</param>
    public AnimatorViewModel(IEngineGateway engine, Func<string?> assets, Func<AssetDatabase> database, Func<IReadOnlyList<ClipChoice>> clips, Func<bool> playing, Func<IReadOnlyList<ModelChoice>>? models = null, Func<string, IReadOnlyList<MaskBone>>? bones = null)
    {
        _engine = engine;
        _assets = assets;
        _database = database;
        _clips = clips;
        _models = models ?? (() => []);
        _bones = bones ?? (_ => []);
        _playing = playing;
        StateInspection = new ControllerStateViewModel(this);
        LayerInspection = new ControllerLayerViewModel(this);
    }

    /// <summary>Raised with each change made, on its way to the history and the file.</summary>
    public event Action<Change>? Changed;

    /// <summary>
    /// Raised as a state or a layer is picked — with <see cref="StateInspection"/> or
    /// <see cref="LayerInspection"/> — or let go of, with null.
    /// </summary>
    public event Action<InspectedFileViewModel?>? PickedChanged;

    /// <summary>The picked state, as the Inspector shows it.</summary>
    public ControllerStateViewModel StateInspection { get; }

    /// <summary>The picked layer, as the Inspector shows it.</summary>
    public ControllerLayerViewModel LayerInspection { get; }

    /// <summary>The controller followed, by its path under the asset folder; null for none.</summary>
    public string? Path { get; private set; }

    /// <summary>The animator followed, whose controller this is, shown live as the game plays; 0 for none.</summary>
    public ulong Entity { get; private set; }

    /// <summary>The followed animator's name.</summary>
    public string EntityName { get; private set; } = string.Empty;

    /// <summary>What the controller says now; null while nothing is followed or it cannot be read.</summary>
    public ControllerDocument? Document { get; private set; }

    /// <summary>Why the controller cannot be shown or changed: it cannot be read, or is newer than this editor; null when it can.</summary>
    public string? Problem { get; private set; }

    /// <summary>The layer shown, by its place.</summary>
    public int Layer { get; private set; }

    /// <summary>The state picked, by its place in <see cref="Layer"/>; null for none.</summary>
    public int? Picked { get; private set; }

    /// <summary>Whether the layer itself is picked, for the Inspector to show.</summary>
    public bool LayerPicked { get; private set; }

    /// <summary>The layer shown, as it is now; null for none.</summary>
    public ControllerLayer? Shown => Document is { } document && Layer < document.Layers.Count ? document.Layers[Layer] : null;

    /// <summary>The clips a state can play.</summary>
    public IReadOnlyList<ClipChoice> Clips => _clips();

    /// <summary>The models a mask's bones can be ticked on.</summary>
    public IReadOnlyList<ModelChoice> Models => _models();

    /// <summary>A model's bones, by its path, in its tree's order: each followed by those under it.</summary>
    public IReadOnlyList<MaskBone> BonesOf(string model) => _bones(model);

    /// <summary>Every field a condition can read, as the world said when last asked.</summary>
    public IReadOnlyList<ConditionField> Fields
    {
        get
        {
            lock (_gate)
            {
                return _fields;
            }
        }
    }

    /// <summary>What the animator followed played on the last frame it was asked; null while the game is not playing or nothing is followed.</summary>
    public IReadOnlyList<LayerRun>? Live { get; private set; }

    /// <summary>The name of the clip code played over each layer of <see cref="Live"/>, in order: its name in its model; empty for none.</summary>
    public IReadOnlyList<string> LiveActions { get; private set; } = [];

    /// <summary>Follows the controller at <paramref name="path"/>, picked in the Project panel; the animator followed is kept only where it names the same.</summary>
    public void FollowFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!string.Equals(path, Path, StringComparison.OrdinalIgnoreCase))
        {
            Entity = 0;
            EntityName = string.Empty;
            Live = null;
        }

        Open(path);
    }

    /// <summary>
    /// Follows the animator <paramref name="entity"/>, picked in the hierarchy, and the controller its
    /// Controller slot names; one naming none leaves it as it was.
    /// </summary>
    public void FollowEntity(ulong entity, string name, AssetGuid controller)
    {
        if (!controller.Known || _database().PathOf(controller) is not { } path)
        {
            return;
        }

        if (entity != Entity)
        {
            Live = null;
        }

        Entity = entity;
        EntityName = name;
        Open(path);
    }

    private void Open(string path)
    {
        bool another = !string.Equals(path, Path, StringComparison.OrdinalIgnoreCase);
        Path = path;
        Read();
        if (another)
        {
            Layer = 0;
            Unpick();
        }

        RefreshFields();
        Notify(nameof(Path));
    }

    /// <summary>Reads the followed controller's file again.</summary>
    private void Read()
    {
        Document = null;
        Problem = null;
        if (Path is null || _assets() is not { } folder)
        {
            Problem = Path is null ? null : "No game is open.";
            return;
        }

        try
        {
            Document = ControllerDocument.Parse(File.ReadAllText(System.IO.Path.Combine(folder, Path)));
            if (Document.Layers.Count == 0)
            {
                Document.Layers.Add(new ControllerLayer { Name = "Base" });
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or FormatException)
        {
            Problem = $"{Path} cannot be read: {unread.Message}";
        }

        Layer = Document is null ? 0 : Math.Min(Layer, Document.Layers.Count - 1);
        if (Picked is { } picked && (Shown is null || picked >= Shown.States.Count))
        {
            Unpick();
        }
    }

    /// <summary>Picks a state of the layer shown, for the Inspector.</summary>
    public void PickState(int index)
    {
        if (Shown is not { } layer || index < 0 || index >= layer.States.Count)
        {
            return;
        }

        Picked = index;
        LayerPicked = false;
        PickedChanged?.Invoke(StateInspection);
        RefreshFields();
    }

    /// <summary>Shows a layer, and picks it, for the Inspector.</summary>
    public void PickLayer(int layer)
    {
        if (Document is not { } document || layer < 0 || layer >= document.Layers.Count)
        {
            return;
        }

        Layer = layer;
        Picked = null;
        LayerPicked = true;
        PickedChanged?.Invoke(LayerInspection);
    }

    /// <summary>Lets go of the picked state or layer.</summary>
    public void Unpick()
    {
        bool was = Picked is not null || LayerPicked;
        Picked = null;
        LayerPicked = false;
        if (was)
        {
            PickedChanged?.Invoke(null);
        }
    }

    /// <summary>Why the controller cannot be changed now, or null when it can.</summary>
    public string? WhyNot => Path is null ? "Nothing is followed." : Problem;

    /// <summary>
    /// Whether a state can be reached: false for one under a state that always holds — no condition,
    /// or one with no mistake that says <c>true</c> — which the list never gets past.
    /// </summary>
    public bool Reached(int index)
    {
        if (Shown is not { } layer)
        {
            return false;
        }

        for (int above = 0; above < index && above < layer.States.Count; above++)
        {
            if (layer.States[above].When.Trim() is "" or "true")
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Adds a state at the end of the layer shown, called <see cref="NewStateName"/>, and picks it.</summary>
    public bool AddState()
    {
        if (Shown is not { } shown)
        {
            return false;
        }

        string name = Unused(shown, NewStateName);
        int at = shown.States.Count;
        if (!Edit($"add {name}", layer => layer.States.Add(new ControllerState { Name = name })))
        {
            return false;
        }

        PickState(at);
        return true;
    }

    /// <summary>Takes a state away, and every fade naming it.</summary>
    public bool RemoveState(int index)
    {
        if (Shown is not { } shown || index < 0 || index >= shown.States.Count)
        {
            return false;
        }

        string name = shown.States[index].Name;
        bool done = Edit($"delete {name}", layer =>
        {
            layer.States.RemoveAt(index);
            layer.Fades.RemoveAll(rule => rule.To == name || rule.From == name);
        });
        if (done && Picked is { } picked)
        {
            if (picked == index)
            {
                Unpick();
            }
            else if (picked > index)
            {
                Picked = picked - 1;
            }
        }

        return done;
    }

    /// <summary>Copies a state to just under it, named as a duplicate is, and picks the copy.</summary>
    public bool DuplicateState(int index)
    {
        if (Shown is not { } shown || index < 0 || index >= shown.States.Count)
        {
            return false;
        }

        ControllerState copy = shown.States[index].Copy();
        copy.Name = Numbered(shown, copy.Name);
        if (!Edit($"duplicate {shown.States[index].Name}", layer => layer.States.Insert(index + 1, copy)))
        {
            return false;
        }

        PickState(index + 1);
        return true;
    }

    /// <summary>Moves a state from one place in the list to another, the picked one followed.</summary>
    public bool MoveState(int from, int to)
    {
        if (Shown is not { } shown || from < 0 || from >= shown.States.Count)
        {
            return false;
        }

        to = Math.Clamp(to, 0, shown.States.Count - 1);
        if (to == from)
        {
            return false;
        }

        string name = shown.States[from].Name;
        bool done = Edit($"move {name}", layer =>
        {
            ControllerState moved = layer.States[from];
            layer.States.RemoveAt(from);
            layer.States.Insert(to, moved);
        });
        if (done && Picked is { } picked)
        {
            Picked = picked == from ? to
                : from < picked && to >= picked ? picked - 1
                : from > picked && to <= picked ? picked + 1
                : picked;
        }

        return done;
    }

    /// <summary>Why a state cannot be called <paramref name="name"/> — nothing, or another's name — or null where it can.</summary>
    public string? WhyNotName(int index, string name)
    {
        string trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return "A state needs a name.";
        }

        return Shown is { } layer && layer.States.Where((_, at) => at != index).Any(state => state.Name == trimmed)
            ? $"Another state is called {trimmed}."
            : null;
    }

    /// <summary>Renames a state, and every fade naming it; refused where <see cref="WhyNotName"/> says.</summary>
    public bool RenameState(int index, string name)
    {
        if (Shown is not { } shown || index < 0 || index >= shown.States.Count || WhyNotName(index, name) is not null)
        {
            return false;
        }

        string was = shown.States[index].Name;
        string now = name.Trim();
        return Edit($"rename {was}", layer =>
        {
            layer.States[index].Name = now;
            foreach (FadeRule rule in layer.Fades)
            {
                rule.To = rule.To == was ? now : rule.To;
                rule.From = rule.From == was ? now : rule.From;
            }
        });
    }

    /// <summary>Sets when a state may play; empty for always.</summary>
    public bool SetWhen(int index, string text) =>
        EditState(index, "condition", state => state.When = text.Trim());

    /// <summary>Sets the clip a state plays, or none.</summary>
    public bool SetClip(int index, ClipChoice? clip) =>
        EditState(index, "clip", state =>
        {
            state.Clip = clip?.Path ?? string.Empty;
            state.Model = clip?.Model ?? AssetGuid.None;
        });

    /// <summary>What a state plays: a clip, or a blend space on a line or a plane.</summary>
    public static StateMotion MotionOf(ControllerState state) =>
        state.Blend is null ? StateMotion.Clip : state.Blend.OnPlane ? StateMotion.BlendSpace2D : StateMotion.BlendSpace1D;

    /// <summary>
    /// Has a state play a clip or a blend space. Its clip becomes a new blend space's first point, at
    /// 0; a line's points go onto a plane at 0 along its second field, and a plane's onto a line along
    /// its first, the file keeping no second place for a line; and a blend space's first clip becomes
    /// the state's own.
    /// </summary>
    public bool SetMotion(int index, StateMotion motion) =>
        EditState(index, "plays", state =>
        {
            if (motion == StateMotion.Clip)
            {
                if (state.Blend is { } blend)
                {
                    BlendPoint? first = blend.Points.FirstOrDefault(point => point.Clip.Length > 0);
                    state.Clip = first?.Clip ?? string.Empty;
                    state.Model = first?.Model ?? AssetGuid.None;
                    state.Blend = null;
                }

                return;
            }

            BlendSpace space = state.Blend ?? new BlendSpace();
            if (state.Blend is null && state.Clip.Length > 0)
            {
                space.Points.Add(new BlendPoint { Clip = state.Clip, Model = state.Model });
            }

            if (motion == StateMotion.BlendSpace2D && space.Along.Count == 1)
            {
                space.Along.Add(string.Empty);
            }
            else if (motion == StateMotion.BlendSpace1D && space.Along.Count == 2)
            {
                space.Along.RemoveAt(1);
            }

            state.Clip = string.Empty;
            state.Model = AssetGuid.None;
            state.Blend = space;
        });

    /// <summary>Sets the field a state's blend space is placed along: the first, <paramref name="axis"/> 0, or the second on a plane.</summary>
    public bool SetAlong(int index, int axis, string field) =>
        Shown is { } shown && index >= 0 && index < shown.States.Count
        && shown.States[index].Blend is { } blend && axis >= 0 && axis < blend.Along.Count
        && EditState(index, "along", state => state.Blend!.Along[axis] = field.Trim());

    /// <summary>
    /// Adds a point with no clip to a state's blend space: on a line, one further on than the last,
    /// or at 0 for the first; on a plane, at the middle, then at each side, then each corner, of
    /// the square round it, wherever no point is yet. Refused past <see cref="BlendSpace.MostPoints"/>.
    /// </summary>
    public bool AddPoint(int index)
    {
        if (Shown is not { } shown || index < 0 || index >= shown.States.Count || shown.States[index].Blend is not { } blend || blend.Points.Count >= BlendSpace.MostPoints)
        {
            return false;
        }

        (float X, float Y) place = (blend.Points.Count == 0 ? 0f : blend.Points.Max(point => point.X) + 1f, 0f);
        if (blend.OnPlane)
        {
            (float X, float Y)[] round = [(0f, 0f), (0f, 1f), (1f, 0f), (0f, -1f), (-1f, 0f), (1f, 1f), (-1f, 1f), (1f, -1f), (-1f, -1f)];
            if (round.Where(each => !blend.Points.Any(point => point.X == each.X && point.Y == each.Y)).Select(each => ((float X, float Y)?)each).FirstOrDefault() is { } free)
            {
                place = free;
            }
        }

        return EditState(index, "add point", state => state.Blend!.Points.Add(new BlendPoint { X = place.X, Y = place.Y }));
    }

    /// <summary>Takes a point away from a state's blend space.</summary>
    public bool RemovePoint(int index, int point) =>
        PointOf(index, point) is not null && EditState(index, "remove point", state => state.Blend!.Points.RemoveAt(point));

    /// <summary>Sets the clip a point of a state's blend space plays, or none.</summary>
    public bool SetPointClip(int index, int point, ClipChoice? clip) =>
        PointOf(index, point) is not null && EditState(index, "point clip", state =>
        {
            BlendPoint each = state.Blend!.Points[point];
            each.Clip = clip?.Path ?? string.Empty;
            each.Model = clip?.Model ?? AssetGuid.None;
        });

    /// <summary>Puts a point of a state's blend space somewhere else, each place held within a million of 0; on a line, the file keeps no <paramref name="y"/>.</summary>
    public bool MovePoint(int index, int point, float x, float y) =>
        float.IsFinite(x) && float.IsFinite(y) && PointOf(index, point) is not null
        && EditState(index, "move point", state =>
        {
            BlendPoint each = state.Blend!.Points[point];
            each.X = Math.Clamp(x, -1e6f, 1e6f);
            each.Y = Math.Clamp(y, -1e6f, 1e6f);
        });

    private BlendPoint? PointOf(int index, int point) =>
        Shown is { } shown && index >= 0 && index < shown.States.Count && shown.States[index].Blend is { } blend && point >= 0 && point < blend.Points.Count
            ? blend.Points[point]
            : null;

    /// <summary>
    /// Why a blend space cannot be placed along <paramref name="field"/>: none named, none of that name,
    /// or one true or false rather than a number; null where it can, or while the world has not said
    /// which fields there are.
    /// </summary>
    public string? WhyNotAlong(string field)
    {
        string name = field.Trim();
        if (name.Length == 0)
        {
            return "Placed along no field yet: name a number a game's code writes, as Movement.Speed.";
        }

        IReadOnlyList<ConditionField> fields = Fields;
        if (fields.Count == 0)
        {
            return null;
        }

        return fields.FirstOrDefault(each => each.Name == name) switch
        {
            { Name: null } => $"No component has a field called {name}.",
            { IsFlag: true } => $"{name} is true or false, and a blend space is placed along a number.",
            _ => null,
        };
    }

    /// <summary>Sets how fast a state plays its clip.</summary>
    public bool SetSpeed(int index, float speed) =>
        float.IsFinite(speed) && EditState(index, "speed", state => state.Speed = Math.Clamp(speed, -100f, 100f));

    /// <summary>Sets when a state may be left, and how long it plays at least where that is after a time.</summary>
    public bool SetLeaves(int index, Leaving leaves, float after) =>
        float.IsFinite(after) && EditState(index, "leaving", state =>
        {
            state.Leaves = leaves;
            state.After = leaves == Leaving.After ? Math.Clamp(after, 0f, 60f) : 0f;
        });

    private bool EditState(int index, string what, Action<ControllerState> change)
    {
        if (Shown is not { } shown || index < 0 || index >= shown.States.Count)
        {
            return false;
        }

        return Edit($"{shown.States[index].Name} {what}", layer => change(layer.States[index]));
    }

    /// <summary>Adds a layer above the others, called <see cref="NewLayerName"/>: of weight 1, overriding every bone, with no states. Shows it and picks it.</summary>
    public bool AddLayer()
    {
        if (Document is not { } document)
        {
            return false;
        }

        string name = document.Layers.Any(layer => layer.Name == NewLayerName)
            ? Enumerable.Range(1, int.MaxValue).Select(number => string.Create(CultureInfo.InvariantCulture, $"{NewLayerName} {number}")).First(each => document.Layers.All(layer => layer.Name != each))
            : NewLayerName;
        int at = document.Layers.Count;
        if (!EditDocument($"add {name}", edited => edited.Layers.Add(new ControllerLayer { Name = name })))
        {
            return false;
        }

        PickLayer(at);
        return true;
    }

    /// <summary>Takes a layer above the first away: the first, which every other is laid over, stays. The one shown, and picked, is let go of where it is the one taken away.</summary>
    public bool RemoveLayer(int layer)
    {
        if (Document is not { } document || layer < 1 || layer >= document.Layers.Count)
        {
            return false;
        }

        bool shown = Layer == layer;
        if (!EditDocument($"delete {document.Layers[layer].Name}", edited => edited.Layers.RemoveAt(layer)))
        {
            return false;
        }

        if (Layer >= layer)
        {
            Layer = Math.Max(0, Layer - 1);
        }

        // What was shown and picked goes with it; another layer shown stays so.
        if (shown)
        {
            Unpick();
        }

        return true;
    }

    /// <summary>Moves a layer above the first to another place above it, the one shown followed.</summary>
    public bool MoveLayer(int from, int to)
    {
        if (Document is not { } document || from < 1 || from >= document.Layers.Count)
        {
            return false;
        }

        to = Math.Clamp(to, 1, document.Layers.Count - 1);
        if (to == from)
        {
            return false;
        }

        bool done = EditDocument($"move {document.Layers[from].Name}", edited =>
        {
            ControllerLayer moved = edited.Layers[from];
            edited.Layers.RemoveAt(from);
            edited.Layers.Insert(to, moved);
        });
        if (done)
        {
            Layer = Layer == from ? to
                : from < Layer && to >= Layer ? Layer - 1
                : from > Layer && to <= Layer ? Layer + 1
                : Layer;
        }

        return done;
    }

    /// <summary>Sets how much of the layer shown, one above the first, is laid over those under it, from 0 to 1.</summary>
    public bool SetLayerWeight(float weight) =>
        Layer > 0 && float.IsFinite(weight) && Edit("layer weight", layer => layer.Weight = Math.Clamp(weight, 0f, 1f));

    /// <summary>Sets how the layer shown, one above the first, is laid over those under it.</summary>
    public bool SetBlending(LayerBlending blending) =>
        Layer > 0 && Edit("layer blending", layer => layer.Blending = blending);

    /// <summary>
    /// Has the mask of the layer shown, one above the first, ticked on the model at <paramref name="path"/>,
    /// every one of its bones ticked; or, for null, no mask: every bone moved.
    /// </summary>
    public bool SetMaskModel(string? path, AssetGuid id) =>
        Layer > 0 && Edit("mask", layer =>
        {
            if (path is null)
            {
                layer.Mask = null;
                return;
            }

            var mask = new BoneMask { From = path, Model = id };
            mask.Bones.AddRange(BonesOf(path).Select(bone => bone.Name));
            layer.Mask = mask;
        });

    /// <summary>
    /// Ticks the bone at <paramref name="index"/> of the mask's model and every bone under it, or,
    /// where it is ticked, unticks them all.
    /// </summary>
    public bool ToggleBone(int index)
    {
        if (Layer < 1 || Shown?.Mask is not { } mask)
        {
            return false;
        }

        IReadOnlyList<MaskBone> bones = BonesOf(mask.From);
        if (index < 0 || index >= bones.Count)
        {
            return false;
        }

        bool tick = !mask.Bones.Contains(bones[index].Name);
        string[] under = [.. bones.Skip(index).Take(bones[index].End - index).Select(bone => bone.Name)];
        return Edit(tick ? $"tick {bones[index].Name}" : $"untick {bones[index].Name}", layer =>
        {
            layer.Mask!.Bones.RemoveAll(bone => under.Contains(bone));
            if (tick)
            {
                layer.Mask.Bones.AddRange(under);
                layer.Mask.Bones.Sort(Comparer<string>.Create((a, b) => IndexOf(bones, a).CompareTo(IndexOf(bones, b))));
            }
        });
    }

    /// <summary>Where a bone of a model's is in its tree's order; past the end for one it has not.</summary>
    private static int IndexOf(IReadOnlyList<MaskBone> bones, string name)
    {
        for (int at = 0; at < bones.Count; at++)
        {
            if (bones[at].Name == name)
            {
                return at;
            }
        }

        return int.MaxValue;
    }

    /// <summary>Renames the layer shown; refused for nothing.</summary>
    public bool RenameLayer(string name) =>
        name.Trim().Length > 0 && Edit("rename layer", layer => layer.Name = name.Trim());

    /// <summary>Sets how long a change of state fades on the layer shown, in seconds, and along what.</summary>
    public bool SetFade(float seconds, FadeCurve curve) =>
        float.IsFinite(seconds) && Edit("layer fade", layer =>
        {
            layer.Fade = Math.Clamp(seconds, 0f, 60f);
            layer.Curve = curve;
        });

    /// <summary>Adds a fade to the layer shown, from any state into its first, at the layer's own time.</summary>
    public bool AddFade() =>
        Shown is { States.Count: > 0 } shown
        && Edit("add fade", layer => layer.Fades.Add(new FadeRule { To = shown.States[0].Name, Seconds = layer.Fade, Curve = layer.Curve }));

    /// <summary>Takes a fade of the layer shown away.</summary>
    public bool RemoveFade(int index) =>
        Shown is { } shown && index >= 0 && index < shown.Fades.Count && Edit("remove fade", layer => layer.Fades.RemoveAt(index));

    /// <summary>Sets one of the layer shown's fades: from a state, or any for null, to another, how long and along what.</summary>
    public bool SetFadeRule(int index, string? from, string to, float seconds, FadeCurve curve) =>
        Shown is { } shown && index >= 0 && index < shown.Fades.Count && float.IsFinite(seconds)
        && Edit("fade", layer =>
        {
            FadeRule rule = layer.Fades[index];
            rule.From = string.IsNullOrEmpty(from) ? null : from;
            rule.To = to;
            rule.Seconds = Math.Clamp(seconds, 0f, 60f);
            rule.Curve = curve;
        });

    /// <summary>Changes a copy of the layer shown, and the file, raising the change.</summary>
    private bool Edit(string what, Action<ControllerLayer> change) =>
        Document is { } document && Layer < document.Layers.Count && EditDocument(what, copy => change(copy.Layers[Layer]));

    /// <summary>Changes a copy of what the file says, and the file, raising the change.</summary>
    private bool EditDocument(string what, Action<ControllerDocument> change)
    {
        if (WhyNot is not null || Document is not { } document || Path is not { } path)
        {
            return false;
        }

        string before = document.Text();
        ControllerDocument copy = document.Copy();
        change(copy);
        string after = copy.Text();
        if (after == before)
        {
            return false;
        }

        Document = copy;
        Changed?.Invoke(new ControllerFileChange(path, before, after, what));
        return true;
    }

    /// <summary>
    /// Writes a controller file's text, as a change done or undone says it, and shows it where it is
    /// the one followed. What the editor wrote is remembered, so the file watched being written does
    /// not read it again.
    /// </summary>
    /// <returns>Whether it could be written.</returns>
    public bool Write(string path, string text)
    {
        if (_assets() is not { } folder)
        {
            return false;
        }

        try
        {
            File.WriteAllText(System.IO.Path.Combine(folder, path), text);
        }
        catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
        {
            Problem = $"{path} cannot be written: {unwritten.Message}";
            return false;
        }

        _wrote[path] = text;
        if (string.Equals(path, Path, StringComparison.OrdinalIgnoreCase))
        {
            Read();
        }

        return true;
    }

    /// <summary>
    /// A controller file written by something else, read again where it is the one followed;
    /// false for one the editor wrote, as it is.
    /// </summary>
    public bool Saved(string path)
    {
        if (_assets() is not { } folder)
        {
            return false;
        }

        try
        {
            if (_wrote.TryGetValue(path, out string? wrote) && File.ReadAllText(System.IO.Path.Combine(folder, path)) == wrote)
            {
                return false;
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        _wrote.Remove(path);
        if (string.Equals(path, Path, StringComparison.OrdinalIgnoreCase))
        {
            Read();
        }

        return true;
    }

    /// <summary>
    /// The mistake in a condition as the world finds it, or null for none; <paramref name="known"/>
    /// false while the world has not said, it having been asked.
    /// </summary>
    public ConditionMistake? MistakeOf(string text, out bool known)
    {
        lock (_gate)
        {
            if (_checked.TryGetValue(text, out ConditionMistake? mistake))
            {
                known = true;
                return mistake;
            }

            known = false;
            if (!_asking.Add(text))
            {
                return null;
            }
        }

        _engine.Post(world =>
        {
            ConditionMistake? found = world.CheckCondition(text);
            lock (_gate)
            {
                _asking.Remove(text);
                _checked[text] = found;
            }
        });

        // Said already, where the engine thread is this one.
        lock (_gate)
        {
            known = _checked.TryGetValue(text, out ConditionMistake? said);
            return said;
        }
    }

    /// <summary>Asks the world again which fields a condition can read, and forgets what it said of each condition: a game's scripts may be new.</summary>
    public void RefreshFields()
    {
        lock (_gate)
        {
            if (_fieldsAsked)
            {
                return;
            }

            _fieldsAsked = true;
        }

        _engine.Post(world =>
        {
            IReadOnlyList<ConditionField> fields = world.ConditionFields();
            lock (_gate)
            {
                _fieldsAsked = false;
                if (!fields.SequenceEqual(_fields))
                {
                    _checked.Clear();
                }

                _fields = fields;
            }
        });
    }

    /// <summary>
    /// The fields a condition could go on with at <paramref name="caret"/>: a component's name being
    /// typed, then its fields after its dot; each with what it is. None where a name is not typed.
    /// Only numbers where <paramref name="numbers"/>, for a blend space's field.
    /// </summary>
    public IReadOnlyList<(string Text, string Says)> Suggestions(string text, int caret, bool numbers = false)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        int start = caret;
        while (start > 0 && (char.IsAsciiLetterOrDigit(text[start - 1]) || text[start - 1] is '_' or '.'))
        {
            start--;
        }

        string typed = text[start..caret];
        if (typed.Length == 0 || char.IsAsciiDigit(typed[0]))
        {
            return [];
        }

        // A game's component is named in full, Abyss.Orbit.Wobble, and found by the last word of
        // its name too, which is what somebody types: what it goes on with is the full name. Its
        // name's own dots are still the component's being typed, until the whole of it has been.
        IEnumerable<ConditionField> fields = Fields.Where(field => !numbers || !field.IsFlag);
        static string Last(string component) => component[(component.LastIndexOf('.') + 1)..];
        bool named = fields.Any(field =>
            typed.StartsWith(field.ComponentName + ".", StringComparison.OrdinalIgnoreCase)
            || typed.StartsWith(Last(field.ComponentName) + ".", StringComparison.OrdinalIgnoreCase));
        if (!named)
        {
            return [.. fields
                .Select(field => field.ComponentName)
                .Distinct(StringComparer.Ordinal)
                .Where(component => (component.StartsWith(typed, StringComparison.OrdinalIgnoreCase) || Last(component).StartsWith(typed, StringComparison.OrdinalIgnoreCase)) && component != typed)
                .Select(component => (component + ".", "component"))
                .Take(8)];
        }

        return [.. fields
            .Where(field => (field.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase)
                    || (Last(field.ComponentName) + field.Name[field.ComponentName.Length..]).StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                && field.Name != typed)
            .Select(field => (field.Name, field.IsFlag ? "true or false" : "number"))
            .Take(8)];
    }

    /// <summary>
    /// Asks the world what the animator followed plays, while the game plays: what the next
    /// <see cref="Advance"/> shows. Each frame the panel is drawn.
    /// </summary>
    public void Listen()
    {
        if (Entity == 0 || !_playing())
        {
            return;
        }

        lock (_gate)
        {
            if (_listening != 0)
            {
                return;
            }

            _listening = 1;
        }

        ulong entity = Entity;
        int asked = ++_asked;
        _engine.Post(world =>
        {
            IReadOnlyList<LayerRun>? heard;
            IReadOnlyList<string> actions = [];
            try
            {
                heard = world.LayersOf(entity);
                actions = [.. heard.Select(run => ClipName(world, run.Action))];
            }
            catch (Native.AbyssException)
            {
                heard = null;
            }

            lock (_gate)
            {
                _listening = 0;
                if (asked == _asked)
                {
                    _heard = heard;
                    _heardActions = actions;
                }
            }
        });
    }

    /// <summary>Shows what the world last said the animator followed plays, or nothing once the game is not playing. Each frame the panel is drawn.</summary>
    public void Advance()
    {
        if (!_playing() || Entity == 0)
        {
            Live = null;
            LiveActions = [];
            lock (_gate)
            {
                _heard = null;
                _heardActions = [];
            }

            return;
        }

        lock (_gate)
        {
            Live = _heard;
            LiveActions = _heardActions;
        }
    }

    /// <summary>A clip's name in its model, <c>Walk</c> of <c>models/fox.glb#Walk</c>, or a clip file's, <c>coin</c> of <c>sprites/coin.anim</c>; empty for none, or one gone.</summary>
    private static string ClipName(World world, ClipId clip)
    {
        if (clip.IsNone)
        {
            return string.Empty;
        }

        try
        {
            string path = world.PathOf(clip);
            return path.Contains('#', StringComparison.Ordinal) ? path[(path.LastIndexOf('#') + 1)..] : System.IO.Path.GetFileNameWithoutExtension(path);
        }
        catch (Native.AbyssException)
        {
            return string.Empty;
        }
    }

    /// <summary>A name no state of <paramref name="layer"/> has: <paramref name="wanted"/>, or numbered on from it.</summary>
    private static string Unused(ControllerLayer layer, string wanted)
    {
        if (layer.States.All(state => state.Name != wanted))
        {
            return wanted;
        }

        for (int number = 1; ; number++)
        {
            string numbered = string.Create(CultureInfo.InvariantCulture, $"{wanted} {number}");
            if (layer.States.All(state => state.Name != numbered))
            {
                return numbered;
            }
        }
    }

    /// <summary>A copy's name, as a duplicate in the hierarchy is named: <c>Walk (1)</c>, and so on.</summary>
    private static string Numbered(ControllerLayer layer, string name)
    {
        string stem = name;
        if (name.EndsWith(')') && name.LastIndexOf(" (", StringComparison.Ordinal) is var open and > 0
            && int.TryParse(name.AsSpan(open + 2, name.Length - open - 3), NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            stem = name[..open];
        }

        for (int number = 1; ; number++)
        {
            string numbered = string.Create(CultureInfo.InvariantCulture, $"{stem} ({number})");
            if (layer.States.All(state => state.Name != numbered))
            {
                return numbered;
            }
        }
    }
}

/// <summary>The state picked in the Animator panel, as the Inspector shows it.</summary>
/// <remarks>One for the panel, following what is picked, as a bus effect's is (<see cref="BusEffectViewModel"/>).</remarks>
public sealed class ControllerStateViewModel : InspectedFileViewModel
{
    private readonly AnimatorViewModel _animator;

    internal ControllerStateViewModel(AnimatorViewModel animator) => _animator = animator;

    /// <inheritdoc/>
    public override string Path => _animator.Path ?? string.Empty;

    /// <inheritdoc/>
    public override string Kind => "Animator State";

    /// <summary>The animator panel it is a state of.</summary>
    public AnimatorViewModel Animator => _animator;

    /// <summary>Where it is in its layer, the first 0; -1 while nothing is picked.</summary>
    public int Index => _animator.Picked ?? -1;

    /// <summary>The state, as it is now; null while nothing is picked.</summary>
    public ControllerState? State => _animator.Shown is { } layer && Index >= 0 && Index < layer.States.Count ? layer.States[Index] : null;
}

/// <summary>The layer picked in the Animator panel, as the Inspector shows it.</summary>
public sealed class ControllerLayerViewModel : InspectedFileViewModel
{
    private readonly AnimatorViewModel _animator;

    internal ControllerLayerViewModel(AnimatorViewModel animator) => _animator = animator;

    /// <inheritdoc/>
    public override string Path => _animator.Path ?? string.Empty;

    /// <inheritdoc/>
    public override string Kind => "Animator Layer";

    /// <summary>The animator panel it is a layer of.</summary>
    public AnimatorViewModel Animator => _animator;

    /// <summary>The layer, as it is now; null while none is shown.</summary>
    public ControllerLayer? Layer => _animator.Shown;
}

/// <summary>A controller file picked in the Project panel, as the Inspector shows it: what it holds, and the panel it is edited in.</summary>
public sealed class ControllerFileViewModel : InspectedFileViewModel
{
    private readonly ControllerDocument? _document;

    /// <summary>The file at <paramref name="path"/> under the asset folder, read from <paramref name="file"/>.</summary>
    public ControllerFileViewModel(string path, string file)
    {
        Path = path;
        try
        {
            _document = ControllerDocument.Parse(File.ReadAllText(file));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or FormatException)
        {
            Problem = unread.Message;
        }
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <inheritdoc/>
    public override string Kind => "Animator Controller";

    /// <summary>Why it cannot be read, or null where it can.</summary>
    public string? Problem { get; }

    /// <summary>What it holds, as the Inspector says it: <c>1 layer, 3 states</c>.</summary>
    public string Summary => _document is not { } document ? string.Empty
        : string.Create(
            CultureInfo.InvariantCulture,
            $"{document.Layers.Count} {(document.Layers.Count == 1 ? "layer" : "layers")}, {document.Layers.Sum(layer => layer.States.Count)} {(document.Layers.Sum(layer => layer.States.Count) == 1 ? "state" : "states")}");
}
