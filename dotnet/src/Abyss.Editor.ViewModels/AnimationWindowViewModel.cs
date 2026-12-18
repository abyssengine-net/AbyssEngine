using System.Globalization;
using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>A clip the Animation window lists: a clip file, which it edits, or a model's, which it shows grayed.</summary>
/// <param name="Path">What a state names it by: <c>sprites/coin.anim</c>, or <c>models/fox.glb#Walk</c>; where the file is now.</param>
/// <param name="Name">What the list calls it: a clip file's name, or a model's clip's.</param>
/// <param name="Id">The identity of the file it is in.</param>
public sealed record AnimationWindowClip(string Path, string Name, AssetGuid Id)
{
    /// <summary>Whether it is a clip file, which the window edits; a model's is edited in its import settings.</summary>
    public bool Editable => AnimationClipFiles.Is(Path);

    /// <summary>The file it is in: the clip file, or the model.</summary>
    public string File => Path.IndexOf('#', StringComparison.Ordinal) is var at and >= 0 ? Path[..at] : Path;
}

/// <summary>
/// One value the Animation window's Add Property lists: what it is of, what it is called, the
/// component it is of, and what adding it puts on the clip - a property's curves, a game's own field,
/// or a blend shape's weight, one of the three.
/// </summary>
/// <param name="Of">The element or object it is of.</param>
/// <param name="Name">What the list calls it: <c>Position</c>, a field's name, a shape's.</param>
/// <param name="Component">The component it is of, by the engine's name.</param>
/// <param name="Property">The property, for one of a UI element's or a scene object's values.</param>
/// <param name="Field">The field, <c>Component.Field</c>, for a game's own.</param>
/// <param name="Shape">The blend shape, for one's weight.</param>
public sealed record PropertyChoice(UiAnimated Of, string Name, string Component, UiProperty? Property, string? Field, CurveShape? Shape)
{
    /// <summary>What tells it from the others: its object's path, its component and its name.</summary>
    public string Key => $"{Of.Path}|{Component}|{Name}";
}

/// <summary>What the Animation window's Create asks of the editor: the entity it follows given an Animator running a controller.</summary>
/// <param name="Entity">The entity.</param>
/// <param name="Controller">The controller's path under the asset root.</param>
/// <param name="Id">The controller's identity.</param>
/// <param name="Unscaled">Whether the Animator plays on real time: one on a UI document's element, so a menu animates while the game is paused.</param>
public sealed record AnimateRequest(ulong Entity, string Controller, AssetGuid Id, bool Unscaled = false);

/// <summary>
/// The Animation window: the clips of the selected entity's Animator, or a clip file opened on its
/// own, and the chosen clip's timeline (frames, events, sync markers and curves), edited, played and
/// shown on the entity at the playhead.
/// </summary>
/// <remarks>
/// <para>
/// It follows the entity selected in the hierarchy: the clips of its Animator's controller, its
/// states and their blend spaces, each clip file editable and a model's clip grayed, since the
/// model's import settings edit it. A clip file double-clicked in the Project panel is followed on
/// its own, without an entity.
/// </para>
/// <para>
/// An edit writes the file: it changes a copy of the clip and raises an
/// <see cref="AnimationClipFileChange"/> with the text before and after, which the editor writes,
/// reloads into the world and keeps for undo, as the Animator panel does.
/// </para>
/// <para>
/// Frames sit on a ruler of the clip's samples; a frame is a key, shown until the next. Frames
/// dropped on the Sprite lane go one sample apart from the drop, in natural name order, each
/// replacing a frame at its time; dragged frames land on whole samples, replacing what is there.
/// </para>
/// <para>
/// While the window is shown and follows an entity, the sprite shows the frame at the playhead
/// through a stand-in the engine owns (<see cref="World.PreviewSpriteFrame"/>), never saved and
/// removed when the window lets go.
/// </para>
/// <para>
/// A UI element is animated like anything else, its Animator moving what is under it: Add Property
/// lists the element values a clip can animate (<see cref="UiAnimation"/>), and the canvas shows the
/// clip at the playhead (<see cref="World.PoseUiCanvas"/>) without touching the document. While the
/// clip is shown, an edit of an animated value in the Inspector, on the canvas or by a handle is
/// keyed at the playhead instead of being drawn over (<see cref="Key"/>,
/// <see cref="KeyTransform"/>); Record keys every value changed.
/// </para>
/// <para>Interface thread, except for the work it posts to the engine.</para>
/// </remarks>
public sealed class AnimationWindowViewModel
{
    /// <summary>The most images a clip's frames show pictures of; the rest are diamonds.</summary>
    public const int MostPictures = 8;

    /// <summary>The largest a frame's image is read at, for its picture, in pixels each way.</summary>
    private const uint PictureSize = 2048;

    private readonly IEngineGateway _engine;
    private readonly Func<AssetDatabase> _database;
    private readonly Func<string?> _newFiles;
    private readonly Action _rescan;
    private readonly Func<ulong, IReadOnlyList<UiAnimated>> _animated;
    private readonly Dictionary<string, ClipId> _clipIds = new(StringComparer.OrdinalIgnoreCase);
    private (ulong Entity, string Clip)? _posed;
    private ulong _shapesPosed;
    private ulong _scenePosed;
    private (ulong Animator, Dictionary<ulong, IReadOnlyList<string>> Names) _shapeNames = (0, []);
    private (ulong Animator, Dictionary<ulong, (long Asked, IReadOnlyList<UiProperty> Values)> Values) _materialValues = (0, []);
    private string? _poseRefused;
    private readonly Dictionary<string, (DateTime Written, SourcePicture? Picture)> _pictures = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<SheetMark> _marks = [];
    private readonly HashSet<string> _rows = new(StringComparer.Ordinal);
    private readonly HashSet<string> _flipped = new(StringComparer.Ordinal);
    private (AnimationClipDocument? Of, Dictionary<string, (SheetRow Row, IReadOnlyList<SheetDiamond> Diamonds)> Rows) _diamonds = (null, new(StringComparer.Ordinal));
    private SheetClipboard? _clipboard;
    private bool _syncing;
    private bool _pending;
    private (string Path, DateTime Written, IReadOnlyList<AnimationWindowClip> Clips)? _read;
    private (ulong Entity, string Image, ulong? Slice)? _previewed;
    private bool _lone;

    /// <summary>Starts it following nothing.</summary>
    /// <param name="engine">Where the sprite's preview is drawn.</param>
    /// <param name="database">The asset folder's identities, which find a clip, its controller and its images.</param>
    /// <param name="eventTypes">The game's animation events.</param>
    /// <param name="curveFields">The fields a curve can write.</param>
    /// <param name="newFiles">The folder under the assets Create makes a clip in: the Project panel's open one, or the open scene's; null for the assets' own.</param>
    /// <param name="rescan">Has the Project panel read what was made, and the world told its identity.</param>
    /// <param name="animated">What a UI element's Animator moves, the element itself first; none where it is not one.</param>
    public AnimationWindowViewModel(IEngineGateway engine, Func<AssetDatabase> database, Func<IReadOnlyList<AnimationEventType>> eventTypes, Func<IReadOnlyList<string>> curveFields, Func<string?> newFiles, Action rescan, Func<ulong, IReadOnlyList<UiAnimated>>? animated = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(eventTypes);
        ArgumentNullException.ThrowIfNull(curveFields);
        ArgumentNullException.ThrowIfNull(newFiles);
        ArgumentNullException.ThrowIfNull(rescan);
        _engine = engine;
        _database = database;
        PictureFileOf = image => _database().OnDisk(image);
        SheetOf = image => _database().SpritesOf(image);
        _newFiles = newFiles;
        _rescan = rescan;
        _animated = animated ?? (_ => []);
        Lanes = new ClipLanes(Timeline, Settings, EditSettings, eventTypes, curveFields, ShapesUnder);

        // An event, a marker or a key picked by what edits it under the rows - put on, or moved -
        // picked along the rows alone, once the clip it changed is read: see Picks.
        Timeline.Picked += () =>
        {
            if (!_syncing)
            {
                _pending = true;
            }
        };
    }

    /// <summary>An edit made: the file before and after, for the editor to write and keep for an undo.</summary>
    public event Action<Change>? Changed;

    /// <summary>Create wants the entity it follows given an Animator running a controller it made.</summary>
    public event Action<AnimateRequest>? AnimatorWanted;

    /// <summary>The entity it follows, or 0 for none.</summary>
    public ulong Entity { get; private set; }

    /// <summary>What the entity it follows is called.</summary>
    public string EntityName { get; private set; } = string.Empty;

    /// <summary>Whether the entity it follows carries an Animator.</summary>
    public bool HasAnimator { get; private set; }

    /// <summary>Whether the entity it follows carries a sprite, whose frames the Sprite row keys.</summary>
    public bool HasSprite { get; private set; }

    /// <summary>Whether the entity it follows is an element of the UI document open on its own: shown on the canvas, its values listed by Add Property.</summary>
    public bool IsElement { get; private set; }

    /// <summary>
    /// Whether every value the Inspector, the canvas or a handle changes of what its Animator moves is
    /// keyed at the playhead, a curve made for one the clip has none of; off, only those it animates
    /// are (<see cref="Key"/>, <see cref="KeyTransform"/>).
    /// </summary>
    public bool Recording { get; private set; }

    /// <summary>Why Record cannot be on, or null where it can.</summary>
    public string? WhyNotRecord => Entity == 0 || !HasAnimator ? "Record keys what an Animator moves: pick an entity with an Animator on it or above it"
        : Clip is not { Editable: true } ? "Pick a clip file to key"
        : null;

    /// <summary>
    /// What its Animator moves, the one with it first, each by the names down to it from the Animator:
    /// what Add Property lists - a UI document's elements, or a scene's objects.
    /// </summary>
    public IReadOnlyList<UiAnimated> Animated => HasAnimator && Entity != 0 ? _animated(Entity) : [];

    /// <summary>
    /// The values of <paramref name="animated"/>, one of <see cref="Animated"/>, a clip can animate,
    /// as Add Property lists them: a UI element's (<see cref="UiAnimation"/>), or a scene object's
    /// (<see cref="SceneAnimation"/>).
    /// </summary>
    public IReadOnlyList<UiProperty> PropertiesOf(UiAnimated animated)
    {
        ArgumentNullException.ThrowIfNull(animated);
        return IsElement ? UiAnimation.Of(animated.Carries) : SceneAnimation.Of(animated.Carries);
    }

    /// <summary>
    /// Every value Add Property lists, each element or object in the order <see cref="Animated"/> has
    /// them: its values (<see cref="PropertiesOf"/>); for a scene's, the game's own fields of the
    /// components each object carries, the blend shapes of each mesh, and the values of the material
    /// each is drawn with (<see cref="MaterialAnimation"/>), listed from the frame after the world is
    /// first asked.
    /// </summary>
    public IReadOnlyList<PropertyChoice> PropertyChoices()
    {
        IReadOnlyList<string> fields = IsElement ? [] : Lanes.CurveFields();
        IReadOnlyList<CurveShape> shapes = IsElement ? [] : Lanes.CurveShapes();
        var choices = new List<PropertyChoice>();
        foreach (UiAnimated animated in Animated)
        {
            choices.AddRange(PropertiesOf(animated).Select(property => new PropertyChoice(animated, property.Name, property.Component, property, null, null)));

            // A game's own field, of a component the object carries, named after it; a vector's axes as
            // one, as a place's are (SceneAnimation.Vectors).
            IEnumerable<IGrouping<string, string>> owned = fields
                .Select(field => (Field: field, Component: animated.Carries.Where(component => field.StartsWith(component + ".", StringComparison.Ordinal)).MaxBy(component => component.Length)))
                .Where(each => each.Component is not null)
                .GroupBy(each => each.Component!, each => each.Field, StringComparer.Ordinal);
            foreach (IGrouping<string, string> component in owned)
            {
                foreach ((string name, IReadOnlyList<string> parts) in SceneAnimation.Vectors([.. component]))
                {
                    string named = name[(component.Key.Length + 1)..];
                    choices.Add(parts.Count == 1
                        ? new PropertyChoice(animated, named, component.Key, null, parts[0], null)
                        : new PropertyChoice(animated, named, component.Key, new UiProperty(named, component.Key, parts), null, null));
                }
            }

            choices.AddRange(shapes
                .Where(shape => shape.Path == animated.Path)
                .Select(shape => new PropertyChoice(animated, shape.Label, BlendShapes.List, null, null, shape)));
            if (!IsElement)
            {
                choices.AddRange(MaterialValuesOf(animated)
                    .Select(property => new PropertyChoice(animated, property.Name, MaterialAnimation.Component, property, null, null)));
            }
        }

        return choices;
    }

    /// <summary>How long the values of an object's material are listed as the world last said, in milliseconds: a material given or its shader saved since is listed after.</summary>
    private const long MaterialAsked = 1000;

    /// <summary>
    /// The values of the material <paramref name="animated"/>, under the Animator followed, is drawn
    /// with, as Add Property lists them: as the world said when last asked, and asked again once that
    /// is <see cref="MaterialAsked"/> ago. None until the world first says.
    /// </summary>
    private IReadOnlyList<UiProperty> MaterialValuesOf(UiAnimated animated)
    {
        if (_materialValues.Animator != Entity)
        {
            _materialValues = (Entity, []);
        }

        Dictionary<ulong, (long Asked, IReadOnlyList<UiProperty> Values)> known = _materialValues.Values;
        long now = Environment.TickCount64;
        bool held = known.TryGetValue(animated.Entity, out (long Asked, IReadOnlyList<UiProperty> Values) said);
        if (!held || now - said.Asked >= MaterialAsked)
        {
            known[animated.Entity] = (now, held ? said.Values : []);
            ulong entity = animated.Entity;
            _engine.Post(world =>
            {
                try
                {
                    known[entity] = (now, MaterialValuesOn(world, entity));
                }
                catch (Native.AbyssException)
                {
                    // Gone since, or its material not read yet, which the next look sees.
                }
            });
        }

        return known[animated.Entity].Values;
    }

    /// <summary>The values a clip keys of the material <paramref name="entity"/> is drawn with: a game's shader's, or Bevy's own surface's; none for no material.</summary>
    private static IReadOnlyList<UiProperty> MaterialValuesOn(World world, ulong entity) =>
        world.MaterialOf(entity) is not { } material ? []
        : world.ShaderOf(material) is { } shader ? MaterialAnimation.Shaded(world.LayoutOf(shader).Values)
        : MaterialAnimation.Standard(world.SpecOf(material).Transparency);

    /// <summary>Puts <paramref name="choice"/>, one of <see cref="PropertyChoices"/>, on the picked clip, keyed at the playhead.</summary>
    public void Add(PropertyChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        if (choice.Property is { } property)
        {
            AddProperty(choice.Of, property);
        }
        else if (choice.Field is { } field)
        {
            // Keyed as the object holds it, on the object it is of, as a property's values are.
            AddProperty(choice.Of, new UiProperty(choice.Name, choice.Component, [field]));
        }
        else if (choice.Shape is { } shape)
        {
            Lanes.AddShapeCurve(shape);
        }
    }

    /// <summary>The identity of the controller its Animator names, or <see cref="AssetGuid.None"/>.</summary>
    public AssetGuid Controller { get; private set; }

    /// <summary>Where that controller is now, or null.</summary>
    public string? ControllerPath => Controller.Known ? _database().PathOf(Controller) : null;

    /// <summary>The clips it lists, in the order the controller's states name them.</summary>
    public IReadOnlyList<AnimationWindowClip> Clips { get; private set; } = [];

    /// <summary>The clip picked, or null.</summary>
    public AnimationWindowClip? Clip { get; private set; }

    /// <summary>What the picked clip file says, or null for none, a model's clip, or one that cannot be read.</summary>
    public AnimationClipDocument? Document { get; private set; }

    /// <summary>Why the picked clip cannot be shown, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>The picked clip's playhead, and what of its lanes is picked.</summary>
    public ClipTimeline Timeline { get; } = new();

    /// <summary>The picked clip's events, sync markers and curves, as its lanes edit them.</summary>
    public ClipLanes Lanes { get; }

    /// <summary>The game's turns, <c>Component.Field</c>, each keyed by its angles or orientations as a transform's rotation is (<see cref="ClipTurn"/>).</summary>
    public Func<IReadOnlyList<string>> CurveTurns { get; init; } = static () => [];

    /// <summary>The earliest time the lanes show, in seconds.</summary>
    public float ViewStart { get; private set; }

    /// <summary>How many seconds the lanes show across.</summary>
    public float ViewLength { get; private set; } = 1f;

    /// <summary>The picked clip's frames, in the order of their times; none for no clip file.</summary>
    public IReadOnlyList<ClipFrame> Frames => Document?.Frames ?? [];

    /// <summary>How many samples a second the picked clip has; 12 for none.</summary>
    public float Samples => Document?.Samples ?? AnimationClipFiles.Samples;

    /// <summary>Whether the picked clip loops.</summary>
    public bool Loop => Document?.Loop ?? false;

    /// <summary>Whether what it follows is drawn at the playhead now: the sprite, or a UI element's Animator on the canvas.</summary>
    public bool Previewing => _previewed is not null || _posed is not null;

    /// <summary>The frame number the playhead is on, from 0.</summary>
    public int FrameNumber => (int)MathF.Floor((Timeline.Time * Samples) + 1e-3f);

    /// <summary>
    /// What it says where there is nothing to edit: why, and whether <see cref="Create"/> helps.
    /// Null where a clip is shown.
    /// </summary>
    public string? Empty => Clip is not null ? null
        : Entity == 0 ? "Pick an entity in the hierarchy to animate it, or double-click an animation clip in the Project panel."
        : $"To begin animating {EntityName}, create an Animation Clip.";

    /// <summary>Why <see cref="Create"/> cannot make a clip, or null where it can.</summary>
    public string? WhyNotCreate => Entity == 0 ? "Pick an entity in the hierarchy first"
        : _database().Root.Length == 0 ? "No project is open, and a clip is made in its assets"
        : null;

    /// <summary>
    /// Follows the entity picked: the clips its Animator's controller names. Called as the hierarchy's
    /// pick is captured; the same entity again keeps the clip picked and the playhead where it is. A
    /// clip file opened on its own is kept while nothing is picked.
    /// </summary>
    /// <param name="entity">The entity, or 0 for none.</param>
    /// <param name="name">What it is called.</param>
    /// <param name="animator">Whether it carries an Animator.</param>
    /// <param name="controller">The controller its Animator names, or <see cref="AssetGuid.None"/>.</param>
    /// <param name="element">Whether it is an element of the UI document open on its own.</param>
    /// <param name="sprite">Whether it carries a sprite.</param>
    public void Follow(ulong entity, string name, bool animator, AssetGuid controller, bool element = false, bool sprite = false)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (entity == 0 && _lone)
        {
            return;
        }

        if (entity != Entity)
        {
            EndPreview();
            ClearPicks();
            SetRecording(false);
        }

        _lone = false;
        (Entity, EntityName, HasAnimator, Controller, IsElement, HasSprite) = (entity, name, animator, controller, element, sprite);
        Reached();
        IReadOnlyList<AnimationWindowClip> clips = entity == 0 ? [] : ClipsOf(ControllerPath);
        if (!clips.SequenceEqual(Clips))
        {
            Clips = clips;
        }

        if (Clip is { } now && Clips.FirstOrDefault(clip => clip.Path == now.Path) is { } kept)
        {
            if (kept != now)
            {
                Pick(kept);
            }

            return;
        }

        Pick(Clips.FirstOrDefault(clip => clip.Editable) ?? Clips.FirstOrDefault());
    }

    /// <summary>Follows a clip file on its own, as one double-clicked in the Project panel is: no entity, no preview.</summary>
    /// <param name="path">The clip file, by its path under the asset root.</param>
    public void FollowFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        EndPreview();
        ClearPicks();
        (Entity, EntityName, HasAnimator, Controller, IsElement, HasSprite) = (0, string.Empty, false, AssetGuid.None, false, false);
        SetRecording(false);
        _lone = true;
        Clips = [new AnimationWindowClip(path, System.IO.Path.GetFileNameWithoutExtension(path), _database().IdOf(path))];
        Pick(Clips[0]);
    }

    /// <summary>Picks a clip of the list: at its start, its frames fitted across the lanes. Null picks none.</summary>
    public void Pick(AnimationWindowClip? clip)
    {
        bool another = clip?.Path != Clip?.Path;
        Clip = clip;
        if (Clip is not { Editable: true })
        {
            SetRecording(false);
        }

        ClearPicks();
        Read();
        if (another)
        {
            Timeline.Pick(null);
            Timeline.Pick(TimelineClip());
            Fit();
        }
    }

    /// <summary>
    /// Writes a clip file's text, as a change done or undone says it, and shows it where it is the one
    /// picked.
    /// </summary>
    /// <returns>Whether it could be written.</returns>
    public bool Write(string path, string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(text);
        if (_database().Root.Length == 0)
        {
            return false;
        }

        try
        {
            File.WriteAllText(_database().OnDisk(path), text);
        }
        catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
        {
            Problem = $"{path} cannot be written: {unwritten.Message}";
            return false;
        }

        if (string.Equals(path, Clip?.Path, StringComparison.OrdinalIgnoreCase))
        {
            Reread();
        }

        return true;
    }

    /// <summary>
    /// A clip file or controller written, by the editor or by something else: the clip picked read
    /// again, keeping the playhead and the frames picked where they still are, or the clips listed
    /// again, whatever the file's time says. A file the editor wrote is read as it is, as nothing is
    /// lost by that.
    /// </summary>
    /// <returns>Whether it is the clip picked or the controller followed.</returns>
    public bool Saved(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        bool followed = false;
        if (string.Equals(path, Clip?.Path, StringComparison.OrdinalIgnoreCase))
        {
            Reread();
            followed = true;
        }

        if (string.Equals(path, ControllerPath, StringComparison.OrdinalIgnoreCase))
        {
            _read = null;
            Follow(Entity, EntityName, HasAnimator, Controller);
            followed = true;
        }

        return followed;
    }

    /// <summary>Sets how many samples a second the picked clip has; its frames keep their times.</summary>
    public bool SetSamples(float samples) =>
        float.IsFinite(samples) && samples is > 0f and <= AnimationClipFiles.MostSamples
        && Edit("samples", document => document.Samples = MathF.Round(samples * 100f) / 100f);

    /// <summary>Makes the picked clip loop, or play once.</summary>
    public bool SetLoop(bool loop) => Edit("loop", document => document.Loop = loop);

    /// <summary>
    /// Whether the dopesheet has a Sprite row: the clip has frames, the entity it follows carries a
    /// sprite, or a clip file opened on its own has nothing else on it yet.
    /// </summary>
    public bool ShowsSprite => Frames.Count > 0 || (Entity == 0 ? Document is { Curves.Count: 0 } : HasSprite);

    /// <summary>The dopesheet's rows for the picked clip, folded as they were left; none for no clip file.</summary>
    public IReadOnlyList<SheetRow> Rows => Document is { } document
        ? AnimationSheet.Rows(document, EntityName.Length > 0 ? EntityName : "Animator", ShowsSprite, _flipped, IsElement ? [] : CurveTurns())
        : [];

    /// <summary>
    /// The paths of what the Animator followed moves, the Animator's own empty: a row of an element or
    /// object not among them writes on nothing. Null where it is not known: no Animator is followed.
    /// </summary>
    public IReadOnlySet<string>? PathsMoved => Animated is { Count: > 0 } animated
        ? animated.Select(element => element.Path).ToHashSet(StringComparer.Ordinal)
        : null;

    /// <summary>Folds the rows under one away, or opens them.</summary>
    public void Fold(SheetRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Foldable && !_flipped.Remove(row.Key))
        {
            _flipped.Add(row.Key);
        }
    }

    /// <summary>What a row's diamonds are; see <see cref="AnimationSheet.MarksOf"/>.</summary>
    public IReadOnlyList<SheetMark> MarksOf(SheetRow row) => Document is { } document ? AnimationSheet.MarksOf(document, row) : [];

    /// <summary>The times a row has a diamond at, in order.</summary>
    public IReadOnlyList<float> TimesOf(SheetRow row) => [.. DiamondsOf(row).Select(diamond => diamond.Time)];

    /// <summary>A row's diamonds, as <see cref="AnimationSheet.DiamondsOf"/> gathers them, kept until the clip changes.</summary>
    /// <remarks>The dopesheet draws every row's every frame: a motion capture's copy has tens of thousands of keys.</remarks>
    public IReadOnlyList<SheetDiamond> DiamondsOf(SheetRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (Document is not { } document)
        {
            return [];
        }

        // An edit or a read makes a new document; the one read is never changed where it is.
        if (!ReferenceEquals(_diamonds.Of, document))
        {
            _diamonds.Rows.Clear();
            _diamonds.Of = document;
        }

        if (_diamonds.Rows.TryGetValue(row.Key, out (SheetRow Row, IReadOnlyList<SheetDiamond> Diamonds) kept) && kept.Row.Equals(row))
        {
            return kept.Diamonds;
        }

        IReadOnlyList<SheetDiamond> diamonds = AnimationSheet.DiamondsOf(document, row);
        _diamonds.Rows[row.Key] = (row, diamonds);
        return diamonds;
    }

    /// <summary>What of a row is on the sample <paramref name="time"/> is nearest: what its diamond there is.</summary>
    public IReadOnlyList<SheetMark> At(SheetRow row, float time) => Document is { } document ? AnimationSheet.At(document, row, time) : [];

    /// <summary>Everything picked along the rows: keys, frames, events and markers.</summary>
    public IReadOnlyCollection<SheetMark> Marks => Picks;

    /// <summary>Whether one thing on the clip is picked.</summary>
    public bool IsPicked(SheetMark mark) => Picks.Contains(mark);

    /// <summary>Whether a row's diamond at <paramref name="time"/> is picked: everything of the row on its sample.</summary>
    public bool IsPicked(SheetRow row, float time)
    {
        HashSet<SheetMark> picks = Picks;
        return At(row, time) is { Count: > 0 } there && there.All(picks.Contains);
    }

    /// <summary>Whether a row's name is picked, which K keys.</summary>
    public bool IsPicked(SheetRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _ = Picks;
        return _rows.Contains(row.Key);
    }

    /// <summary>Whether a frame is picked, by its place in <see cref="Frames"/>.</summary>
    public bool IsPicked(int index) => index >= 0 && index < Frames.Count && Picks.Contains(FrameMark(Frames[index]));

    /// <summary>How many frames are picked.</summary>
    public int PickedCount => Picks.Count(mark => mark.Kind == MarkKind.Frame);

    /// <summary>
    /// Picks <paramref name="marks"/>: in place of what is picked, row names and all - but those
    /// where <paramref name="keepRows"/>, as the Curves view picks, whose curves are those of the
    /// rows picked; added to it where <paramref name="add"/>; or, where <paramref name="toggle"/>,
    /// taken out of it where each is picked already, and added otherwise.
    /// </summary>
    public void PickMarks(IEnumerable<SheetMark> marks, bool add = false, bool toggle = false, bool keepRows = false)
    {
        ArgumentNullException.ThrowIfNull(marks);
        List<SheetMark> these = [.. marks];
        HashSet<SheetMark> picks = Picks;
        if (!add && !toggle)
        {
            picks.Clear();
            if (!keepRows)
            {
                _rows.Clear();
            }
        }

        if (toggle && these.Count > 0 && these.All(picks.Contains))
        {
            picks.ExceptWith(these);
        }
        else
        {
            picks.UnionWith(these);
        }

        Picked();
    }

    /// <summary>
    /// Picks a row's name and everything on it, in place of what is picked; or, where
    /// <paramref name="toggle"/>, adds them, or takes them out where the row is picked already.
    /// </summary>
    public void PickRow(SheetRow row, bool toggle = false)
    {
        ArgumentNullException.ThrowIfNull(row);
        HashSet<SheetMark> picks = Picks;
        if (!toggle)
        {
            picks.Clear();
            _rows.Clear();
        }

        IReadOnlyList<SheetMark> marks = MarksOf(row);
        if (toggle && _rows.Remove(row.Key))
        {
            picks.ExceptWith(marks);
        }
        else
        {
            _rows.Add(row.Key);
            picks.UnionWith(marks);
        }

        Picked();
    }

    /// <summary>
    /// Picks what of <paramref name="rows"/> is from one time to another, either way round, in place of
    /// what is picked or added to it where <paramref name="add"/>: what a rectangle dragged over the
    /// rows picks, and a Shift click from the last.
    /// </summary>
    public void PickBetween(IEnumerable<SheetRow> rows, float from, float to, bool add = false)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Document is not { } document)
        {
            return;
        }

        HashSet<SheetMark> picks = Picks;
        if (!add)
        {
            picks.Clear();
            _rows.Clear();
        }

        foreach (SheetRow row in rows)
        {
            picks.UnionWith(AnimationSheet.Between(document, row, from, to));
        }

        Picked();
    }

    /// <summary>Picks nothing along the rows.</summary>
    public void PickNone() => PickMarks([]);

    /// <summary>
    /// Picks a frame, by its place in <see cref="Frames"/>, and nothing else: alone, or added to what
    /// is picked or taken out of it where <paramref name="toggle"/>. Null picks none.
    /// </summary>
    public void PickFrame(int? index, bool toggle = false) =>
        PickMarks(index is int at && at >= 0 && at < Frames.Count ? [FrameMark(Frames[at])] : [], toggle: toggle);

    /// <summary>How far what is picked goes for a drag of <paramref name="samples"/>: none of it before the start.</summary>
    public int MoveBy(int samples) => AnimationSheet.Movable(Picks, samples, Samples);

    /// <summary>
    /// Where a frame lands moved along by <paramref name="samples"/>: on the sample it is nearest, so
    /// many on. What a drag shows is where <see cref="MovePicked"/> puts it.
    /// </summary>
    /// <param name="index">The frame, by its place in <see cref="Frames"/>.</param>
    /// <param name="samples">How many samples later; fewer for earlier.</param>
    public float MovedTime(int index, int samples) => AnimationSheet.Moved(Frames[index].Time, samples, Samples);

    /// <summary>What moving what is picked along by <paramref name="samples"/> would replace, which a drag shows faded.</summary>
    /// <param name="samples">How many samples later; fewer for earlier.</param>
    /// <param name="copy">Whether what is picked is copied there, staying where it is.</param>
    public IReadOnlySet<SheetMark> Replaced(int samples, bool copy = false) =>
        Document is { } document ? AnimationSheet.Replaced(document, Picks, samples, copy) : new HashSet<SheetMark>();

    /// <summary>
    /// Moves what is picked along by whole samples, none of it before the start, each thing landing on
    /// the sample it is nearest, so many on, and replacing a key of its curve or a frame there, a
    /// key's value moved by <paramref name="value"/> too; or, where <paramref name="copy"/>, puts a
    /// copy of it there. What landed is picked.
    /// </summary>
    /// <param name="samples">How many samples later; fewer for earlier.</param>
    /// <param name="copy">Whether what is picked is copied there, staying where it is.</param>
    /// <param name="value">How much higher a key's value goes; less for lower.</param>
    public bool MovePicked(int samples, bool copy = false, float value = 0f)
    {
        HashSet<SheetMark> picks = Picks;
        samples = MoveBy(samples);
        if (picks.Count == 0 || !float.IsFinite(value) || (samples == 0 && value == 0f && !copy))
        {
            return false;
        }

        List<SheetMark> marks = [.. picks];
        List<SheetMark> landed = [];
        return Edit(copy ? "keys copied" : "keys moved", document => landed.AddRange(AnimationSheet.Move(document, marks, samples, copy, value)), landed);
    }

    /// <summary>The picked clip as moving what is picked by <paramref name="samples"/> and a key's value by <paramref name="value"/> would leave it: what a drag in the Curves view draws.</summary>
    public AnimationClipDocument? Previewed(int samples, float value)
    {
        if (Document is not { } document)
        {
            return null;
        }

        AnimationClipDocument copy = document.Copy();
        AnimationSheet.Move(copy, [.. Picks], samples, false, value);
        return copy;
    }

    /// <summary>Whether it shows the Curves view: the curves shown drawn together on a value axis, in place of the dopesheet's lanes.</summary>
    public bool ShowsCurves { get; private set; }

    /// <summary>Shows the Curves view, or the dopesheet; the Curves view fitting what it draws.</summary>
    public void ShowCurves(bool curves)
    {
        if (curves != ShowsCurves)
        {
            ShowsCurves = curves;
            ValueView = null;
        }
    }

    /// <summary>The curves the Curves view draws, by their places among the clip's: those of the rows picked by name, or every one where none is.</summary>
    public IReadOnlyList<int> CurvesShown
    {
        get
        {
            if (Document is not { } document)
            {
                return [];
            }

            _ = Picks;
            List<int> picked = [.. Rows.Where(row => _rows.Contains(row.Key)).SelectMany(row => row.Curves).Distinct().Where(curve => curve < document.Curves.Count)];
            return picked.Count > 0 ? picked : [.. Enumerable.Range(0, document.Curves.Count)];
        }
    }

    /// <summary>The values the Curves view shows from its bottom to its top, as they were zoomed or panned; null where it fits what it draws.</summary>
    public (float Low, float High)? ValueView { get; private set; }

    /// <summary>
    /// The values the Curves view shows from its bottom to its top: <see cref="ValueView"/>, or the
    /// lowest and highest the curves it draws reach across what the lanes show, at least a value's
    /// width apart, and a tenth more each way.
    /// </summary>
    public (float Low, float High) Values
    {
        get
        {
            if (ValueView is { } view)
            {
                return view;
            }

            float low = float.MaxValue;
            float high = float.MinValue;
            foreach (ClipCurve curve in CurvesShown.Select(at => Document!.Curves[at]))
            {
                for (int step = 0; step <= 64; step++)
                {
                    float value = curve.Sample(ViewStart + (step / 64f * ViewLength));
                    (low, high) = (MathF.Min(low, value), MathF.Max(high, value));
                }

                foreach (CurveKey key in curve.Keys)
                {
                    (low, high) = (MathF.Min(low, key.Value), MathF.Max(high, key.Value));
                }
            }

            if (low > high)
            {
                (low, high) = (0f, 1f);
            }

            if (high - low < 1e-4f)
            {
                (low, high) = (low - 0.5f, high + 0.5f);
            }

            float margin = (high - low) * 0.1f;
            return (low - margin, high + margin);
        }
    }

    /// <summary>Zooms the values the Curves view shows about one, by a factor: more than 1 shows less.</summary>
    public void ZoomValues(float about, float factor)
    {
        if (!(factor > 0f) || !float.IsFinite(about))
        {
            return;
        }

        (float low, float high) = Values;
        float length = Math.Clamp((high - low) / factor, 1e-4f, 1e7f);
        float start = about - ((about - low) * (length / (high - low)));
        ValueView = (start, start + length);
    }

    /// <summary>Moves the values the Curves view shows up by some amount; less for down.</summary>
    public void PanValues(float by)
    {
        if (float.IsFinite(by))
        {
            (float low, float high) = Values;
            ValueView = (low + by, high + by);
        }
    }

    /// <summary>Has the Curves view fit what it draws again.</summary>
    public void FitValues() => ValueView = null;

    /// <summary>How the keys picked go on, as their curves have them, where they all go on alike; null where they differ, or no key is picked.</summary>
    public KeyEase? PickedEase => Document is { } document ? AnimationSheet.EaseOf(document, Picks) : null;

    /// <summary>How a key goes on, as its curve has it: Smooth, Linear or Constant.</summary>
    public KeyEase EaseOf(SheetMark mark) => Document is { } document ? AnimationSheet.EaseOf(document, [mark]) ?? KeyEase.Curve : KeyEase.Curve;

    /// <summary>Has the keys and orientations picked go on as <paramref name="ease"/> says, each a step of Ctrl+Z.</summary>
    public bool SetEase(KeyEase ease)
    {
        List<SheetMark> keys = [.. Picks.Where(mark => mark.Kind is MarkKind.Key or MarkKind.Orientation)];
        List<SheetMark> kept = [.. Picks];
        return keys.Count > 0 && Edit($"keys {KeyEases.NameOf(ease) ?? "as their curves"}", document => AnimationSheet.SetEase(document, keys, ease), kept);
    }

    /// <summary>How the keys picked have their slopes set, where they all have them alike; null where they differ, or no key is picked.</summary>
    public KeyTangent? PickedTangent => Document is { } document ? AnimationSheet.TangentOf(document, Picks) : null;

    /// <summary>Has the keys picked set their slopes as <paramref name="tangent"/> says (<see cref="AnimationSheet.SetTangent"/>), a step of Ctrl+Z.</summary>
    public bool SetTangent(KeyTangent tangent)
    {
        List<SheetMark> keys = [.. Picks.Where(mark => mark.Kind == MarkKind.Key)];
        List<SheetMark> kept = [.. Picks];
        return keys.Count > 0 && Edit($"slopes {tangent.ToString().ToLowerInvariant()}", document => AnimationSheet.SetTangent(document, keys, tangent), kept);
    }

    /// <summary>Sets the slope a key comes in or goes out at (<see cref="AnimationSheet.SetSlope"/>), a step of Ctrl+Z: a handle let go of in the Curves view.</summary>
    public bool SetSlope(SheetMark mark, bool coming, float slope)
    {
        List<SheetMark> kept = [.. Picks];
        return float.IsFinite(slope) && Edit("slope set", document => AnimationSheet.SetSlope(document, mark, coming, slope), kept);
    }

    /// <summary>The picked clip as setting a key's slope would leave it: what a handle dragged in the Curves view draws.</summary>
    public AnimationClipDocument? PreviewedSlope(SheetMark mark, bool coming, float slope)
    {
        if (Document is not { } document)
        {
            return null;
        }

        AnimationClipDocument copy = document.Copy();
        AnimationSheet.SetSlope(copy, mark, coming, slope);
        return copy;
    }

    /// <summary>Keys one curve at <paramref name="time"/>, at its value there: a double-click on it in the Curves view.</summary>
    public bool KeyCurve(int curve, float time) => KeyCurves([curve], time);

    /// <summary>Takes what is picked off the clip: keys, frames, events and markers; a curve left with no key goes too.</summary>
    public bool RemovePicked()
    {
        List<SheetMark> gone = [.. Picks];
        return gone.Count > 0 && Edit(gone.Count == 1 ? $"{Said(gone[0].Kind)} removed" : "keys removed", document => AnimationSheet.Remove(document, gone), []);
    }

    /// <summary>Whether Paste has something to put on the clip.</summary>
    public bool CanPaste => _clipboard is { Items.Count: > 0 } && Document is not null;

    /// <summary>Copies what is picked, for Paste to put on at the playhead; see <see cref="AnimationSheet.Copy"/>.</summary>
    /// <returns>Whether something was copied.</returns>
    public bool CopyPicked()
    {
        if (Document is not { } document || Picks.Count == 0)
        {
            return false;
        }

        _clipboard = AnimationSheet.Copy(document, Picks);
        return _clipboard.Items.Count > 0;
    }

    /// <summary>Puts what was copied on the picked clip from the playhead on, onto the same rows, and picks it; see <see cref="AnimationSheet.Paste"/>.</summary>
    public bool Paste()
    {
        if (_clipboard is not { Items.Count: > 0 } clipboard)
        {
            return false;
        }

        float at = Snapped(Timeline.Time);
        List<SheetMark> pasted = [];
        return Edit("pasted", document => pasted.AddRange(AnimationSheet.Paste(document, clipboard, at)), pasted);
    }

    /// <summary>Keys at the playhead the curves and orientations of the rows picked by name, or, with none picked, every one: K.</summary>
    public bool KeyPicked()
    {
        _ = Picks;
        List<SheetRow> picked = [.. Rows.Where(row => _rows.Contains(row.Key))];
        IEnumerable<int> curves = _rows.Count > 0 ? picked.SelectMany(row => row.Curves) : Enumerable.Range(0, Document?.Curves.Count ?? 0);
        IEnumerable<int> tracks = _rows.Count > 0 ? picked.SelectMany(row => row.Orientations) : Enumerable.Range(0, Document?.Orientations.Count ?? 0);
        return KeyCurves([.. curves], Timeline.Time, [.. tracks]);
    }

    /// <summary>Keys a row's curves and orientations at <paramref name="time"/>, at what they have there: a double-click on its lane.</summary>
    public bool KeyRow(SheetRow row, float time)
    {
        ArgumentNullException.ThrowIfNull(row);
        return KeyCurves(row.Curves, time, row.Orientations);
    }

    /// <summary>A curve's value at the playhead, which its row shows; 0 for none.</summary>
    public float ValueOf(int curve) => Document is { } document && curve >= 0 && curve < document.Curves.Count
        ? document.Curves[curve].Sample(Timeline.Time)
        : 0f;

    /// <summary>
    /// Keys curves at the playhead, on the sample it is nearest, at the values given, replacing a key
    /// there: what a row's value typed or dragged, or its color picked, does.
    /// </summary>
    /// <param name="values">Each curve, by its place among the clip's, and its value.</param>
    public bool SetValues(IReadOnlyList<(int Curve, float Value)> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (Document is not { } shown || values.Count == 0 || values.Any(each => each.Curve < 0 || each.Curve >= shown.Curves.Count || !float.IsFinite(each.Value)))
        {
            return false;
        }

        float time = Snapped(Timeline.Time);
        return Edit($"{shown.Curves[values[0].Curve].Field} keyed", document =>
        {
            foreach ((int curve, float value) in values)
            {
                document.Curves[curve] = AnimationSheet.WithKey(document.Curves[curve], time, value, document.Samples);
            }
        });
    }

    /// <summary>Takes a row's curves and orientations off the clip, every key on them: Remove Property.</summary>
    public bool RemoveRow(SheetRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        List<int> curves = [.. row.Curves.Distinct().OrderDescending()];
        List<int> tracks = [.. row.Orientations.Distinct().OrderDescending()];
        return row.Kind is SheetRowKind.Element or SheetRowKind.Property or SheetRowKind.Part && row.Keyable
            && Edit($"{row.Label} removed", document =>
            {
                foreach (int curve in curves.Where(curve => curve < document.Curves.Count))
                {
                    document.Curves.RemoveAt(curve);
                }

                foreach (int track in tracks.Where(track => track < document.Orientations.Count))
                {
                    document.Orientations.RemoveAt(track);
                }
            }, []);
    }

    /// <summary>
    /// An angle a row of a track of orientations shows (<see cref="SheetRow.IsAngle"/>): about its
    /// axis, in degrees, of the rotation at the playhead, as the Inspector reads one; 0 for any other row.
    /// </summary>
    public float AngleOf(SheetRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!row.IsAngle || Document is not { } document || row.Orientations[0] >= document.Orientations.Count)
        {
            return 0f;
        }

        Quaternion turn = document.Orientations[row.Orientations[0]].Sample(Timeline.Time);
        (double x, double y, double z) = EulerAngles.FromQuaternion(turn.X, turn.Y, turn.Z, turn.W);
        return (float)(row.Axis switch { 0 => x, 1 => y, _ => z });
    }

    /// <summary>
    /// Keys a row's track of orientations at the playhead, on the sample it is nearest, at the rotation
    /// there with its angle about the row's axis made <paramref name="degrees"/>: what the row's value
    /// typed or dragged does. The key replaced there goes on as it did.
    /// </summary>
    public bool SetAngle(SheetRow row, float degrees)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!row.IsAngle || !float.IsFinite(degrees) || Document is not { } shown || row.Orientations[0] >= shown.Orientations.Count)
        {
            return false;
        }

        int track = row.Orientations[0];
        float time = Snapped(Timeline.Time);
        Quaternion now = shown.Orientations[track].Sample(Timeline.Time);
        (double x, double y, double z) = EulerAngles.FromQuaternion(now.X, now.Y, now.Z, now.W);
        double[] angles = [x, y, z];
        angles[row.Axis] = degrees;
        (double qx, double qy, double qz, double qw) = EulerAngles.ToQuaternion(angles);
        var turn = Quaternion.Normalize(new Quaternion((float)qx, (float)qy, (float)qz, (float)qw));
        return Edit($"{row.Property?.Name ?? "Rotation"} keyed", document =>
            document.Orientations[track] = AnimationSheet.WithTurn(document.Orientations[track], time, turn, document.Samples));
    }

    /// <summary>
    /// How the clip keys the turn a row is of, where it is a 3D object's Rotation; null for any other
    /// row, and for a sprite's or a UI element's, which turn about Z alone.
    /// </summary>
    public RotationKeying? RotationOf(SheetRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Turn is not { } turn || row.Kind is not (SheetRowKind.Property or SheetRowKind.Part) || Document is not { } document || IsElement)
        {
            return null;
        }

        // A sprite's own rotation turns about Z alone; a game's turn on it is a turn in 3D as any.
        bool flat = turn == ClipTurn.Rotation && Animated.FirstOrDefault(each => each.Path == row.Path) is { } owner && owner.Carries.Contains("Sprite", StringComparer.Ordinal);
        return flat ? null : RotationKeys.Of(document, row.Path, turn);
    }

    /// <summary>
    /// Keys the turn a Rotation row is of as <paramref name="keying"/> says, its keys made over
    /// (<see cref="RotationKeys"/>), a step of Ctrl+Z. To orientations, an angle no curve keys is the
    /// object's own, read off the world, so that is done with the work posted to it.
    /// </summary>
    public void KeyRotationAs(SheetRow row, RotationKeying keying)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (RotationOf(row) is not { } now || now == keying || Document is not { } document || row.Turn is not { } turn)
        {
            return;
        }

        string path = row.Path;
        string what = turn.Name.ToLowerInvariant();
        if (keying == RotationKeying.EulerAngles)
        {
            Edit($"{what} as Euler angles", copy => RotationKeys.ToAngles(copy, path, turn), []);
            return;
        }

        IReadOnlyList<bool> keyed = RotationKeys.AnglesKeyed(document, path, turn);
        UiAnimated? owner = Animated.FirstOrDefault(each => each.Path == path);
        if (keyed.All(axis => axis) || owner is null)
        {
            Edit($"{what} as quaternion", copy => RotationKeys.ToOrientations(copy, path, Vector3.Zero, turn), []);
            return;
        }

        IReadOnlyList<string> fields = turn.Angles;
        _engine.Post(world =>
        {
            Vector3 under = Vector3.Zero;
            for (int axis = 0; axis < 3; axis++)
            {
                if (keyed[axis])
                {
                    continue;
                }

                try
                {
                    if (world.CurveValue(owner.Entity, fields[axis]) is { } shown)
                    {
                        under[axis] = shown.Value;
                    }
                }
                catch (Native.AbyssException refused)
                {
                    Log.Write(LogSeverity.Warning, "animation", $"{owner.Name}'s {fields[axis]} cannot be read: {refused.Message}");
                }
            }

            Edit($"{what} as quaternion", copy => RotationKeys.ToOrientations(copy, path, under, turn), []);
        });
    }

    /// <summary>Whether the Scene view draws the scene's objects the Animator moves as the picked clip has them at the playhead.</summary>
    public bool PosesScene => _scenePosed != 0;

    /// <summary>
    /// Whether the window shows the picked clip on what its Animator moves: a UI element's on the
    /// canvas, a scene's objects in the Scene view. While it does, an edit of a value the clip
    /// animates is keyed (<see cref="Key"/>, <see cref="KeyTransform"/>): the clip would draw over it.
    /// </summary>
    public bool ShowsClip => IsElement ? Previewing : PosesScene;

    /// <summary>
    /// Whether the picked clip animates <paramref name="field"/> of <paramref name="entity"/>, one of
    /// <see cref="Animated"/>: a curve of it with keys, or, for an angle of a scene object's turn, its
    /// orientations.
    /// </summary>
    public bool Animates(ulong entity, string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return Document is { } document && PathOf(entity) is { } path && Animates(document, path, field);
    }

    /// <summary>
    /// The transform the Scene view draws an object at while the window poses the scene: its own,
    /// <paramref name="own"/>, with what the picked clip writes of it at the playhead in its place -
    /// each axis of its place and size a curve keys, its turn by its orientations or by the angles
    /// keyed, an angle no curve keys its own - as the engine samples the clip. Null where the clip
    /// writes nothing of its transform, or the window poses nothing.
    /// </summary>
    public Placed? Posed(Placed own)
    {
        if (!PosesScene || Document is not { } document || PathOf(own.Entity) is not { } path || !WritesTransform(document, path))
        {
            return null;
        }

        float time = Timeline.Time;
        float? At(string field) => document.Curves.Find(curve => curve.Path == path && curve.Field == field) is { Keys.Count: > 0 } curve ? curve.Sample(time) : null;
        Vector3 Three(string name, Vector3 was) => new(At($"Transform.{name}.x") ?? was.X, At($"Transform.{name}.y") ?? was.Y, At($"Transform.{name}.z") ?? was.Z);
        return own with
        {
            Translation = Three("translation", own.Translation),
            Rotation = TurnAt(document, path, ClipTurn.Rotation, time, own.Rotation),
            Scale = Three("scale", own.Scale),
        };
    }

    /// <summary>
    /// The angles the picked clip turns a scene object to at the playhead, in degrees as its curves key
    /// them - 300 as 300, where its turn read back is -60 - an angle no curve keys taken from
    /// <paramref name="own"/>; null where the clip keys nothing of its turn, or the window poses nothing.
    /// </summary>
    public Vector3? AnglesShown(ulong entity, Quaternion own) =>
        PosesScene ? TurnShown(entity, ClipTurn.Rotation, own)?.Angles : null;

    /// <summary>
    /// A turn the picked clip keys of a scene object at the playhead, a transform's or a game's
    /// (<see cref="ClipTurn"/>), as the window shows it: the rotation, and its angles in degrees as its
    /// curves key them - 300 as 300, where the rotation read back is -60 - or as the rotation reads back
    /// where orientations key it; an angle no curve keys taken from <paramref name="own"/>. Null where the
    /// clip keys nothing of it, or the window shows no clip on a scene.
    /// </summary>
    public (Quaternion Turn, Vector3 Angles)? TurnShown(ulong entity, ClipTurn turn, Quaternion own)
    {
        ArgumentNullException.ThrowIfNull(turn);
        if (!ShowsClip || IsElement || Document is not { } document || PathOf(entity) is not { } path)
        {
            return null;
        }

        float time = Timeline.Time;
        if (document.Orientations.Find(track => track.Path == path && turn.Keys(track)) is { Keys.Count: > 0 } track)
        {
            Quaternion at = track.Sample(time);
            return (at, Canonical(at));
        }

        return AnglesAt(document, path, turn, time, own) is { } angles ? (ToTurn(angles), angles) : null;
    }

    /// <summary>
    /// Keys at the playhead what an edit did to a game's turn, a component's Quaternion field, of
    /// <paramref name="entity"/>, one of <see cref="Animated"/>, while the window shows the clip: from
    /// <paramref name="before"/>, as the Inspector showed it, to <paramref name="after"/>, as a
    /// transform's rotation is keyed (<see cref="KeyTransform"/>), at <paramref name="angles"/> where
    /// typed.
    /// </summary>
    /// <returns>
    /// The turn the entity is left with: its own, <paramref name="own"/>, with each angle the edit changed
    /// and nothing keyed; and whether anything was keyed.
    /// </returns>
    public (Quaternion Scene, bool Keyed) KeyTurn(ulong entity, ClipTurn turn, Quaternion own, Quaternion before, Quaternion after, Vector3? angles = null)
    {
        ArgumentNullException.ThrowIfNull(turn);
        if (!(Recording || ShowsClip) || Clip is not { Editable: true } || Document is not { } document
            || Animated.FirstOrDefault(each => each.Entity == entity) is not { } owner)
        {
            return (after, false);
        }

        string path = owner.Path;
        (List<(string Field, float Before, float After)> keys, int track, Quaternion scene) = TurnKeys(document, path, turn, own, before, after, angles);
        if (keys.Count == 0 && track < 0)
        {
            return (scene, false);
        }

        float time = Snapped(Timeline.Time);
        Edit($"{owner.Name} {turn.Name} keyed", copy =>
        {
            foreach ((string field, float from, float to) in keys)
            {
                KeyField(copy, path, field, from, to, time, LengthUnit.Px);
            }

            if (track >= 0)
            {
                copy.Orientations[track] = AnimationSheet.WithTurn(copy.Orientations[track], time, Quaternion.Normalize(after), copy.Samples);
            }
        });
        return (scene, true);
    }

    /// <summary>
    /// What an edit of <paramref name="turn"/> of what <paramref name="path"/> names keys, from
    /// <paramref name="before"/>, as the window showed it, to <paramref name="after"/>: its track of
    /// orientations, whole, where the clip keys it so; else each angle the edit changed whose curve the
    /// clip has - or, with Record on, any - at <paramref name="angles"/> where typed, else at the angles of
    /// <paramref name="after"/> nearest the clip's there (<see cref="RotationKeys.Nearest"/>). And the turn
    /// the entity is left with: its own, <paramref name="own"/>, with each angle the edit changed and
    /// nothing keys; <paramref name="after"/> where the clip keys none of it.
    /// </summary>
    /// <returns>The angles' keys, each a field and its value before and after; the track to key, -1 for none; and the entity's own turn after.</returns>
    private (List<(string Field, float Before, float After)> Keys, int Track, Quaternion Scene) TurnKeys(AnimationClipDocument document, string path, ClipTurn turn, Quaternion own, Quaternion before, Quaternion after, Vector3? angles)
    {
        List<(string Field, float Before, float After)> keys = [];
        if (angles is null && EulerAngles.Same(Four(before), Four(after)))
        {
            return (keys, -1, own);
        }

        int track = document.Orientations.FindIndex(each => each.Path == path && turn.Keys(each));
        if (track >= 0)
        {
            return (keys, track, own);
        }

        Vector3 was = AnglesAt(document, path, turn, Timeline.Time, before) ?? Canonical(before);
        Vector3 next = angles ?? Nearest(after, was);
        bool[] angled = new bool[3];
        for (int axis = 0; axis < 3; axis++)
        {
            string field = turn.Angles[axis];
            if (MathF.Abs(next[axis] - was[axis]) > 1e-4f && (Recording || Animates(document, path, field)))
            {
                angled[axis] = true;
                keys.Add((field, was[axis], next[axis]));
            }
        }

        if (keys.Count == 0 && !WritesTurn(document, path, turn))
        {
            return (keys, -1, after);
        }

        // An angle the clip keys stays the entity's own; one it does not, the edit's.
        Vector3 under = Canonical(own);
        bool changed = false;
        for (int axis = 0; axis < 3; axis++)
        {
            if (!angled[axis] && MathF.Abs(next[axis] - was[axis]) > 1e-4f)
            {
                under[axis] = next[axis];
                changed = true;
            }
        }

        return (keys, -1, changed ? ToTurn(under) : own);
    }

    /// <summary>The rotation three angles make, in degrees about X, Y and Z, as the Inspector reads them.</summary>
    private static Quaternion ToTurn(Vector3 angles)
    {
        (double x, double y, double z, double w) = EulerAngles.ToQuaternion([angles.X, angles.Y, angles.Z]);
        return Quaternion.Normalize(new Quaternion((float)x, (float)y, (float)z, (float)w));
    }

    /// <summary>
    /// Keys at the playhead what an edit did to a scene object's transform while the window poses the
    /// scene, from <paramref name="before"/> (as the window drew it) to <paramref name="after"/>.
    /// </summary>
    /// <remarks>
    /// It keys each position and scale axis and each rotation angle the edit changed that the clip has
    /// a curve for, or with Record on any it changed, making a curve from the old value at the clip's
    /// start; and the orientation keys where the clip rotates it that way. An existing key takes the
    /// value and keeps its shape. Angles are keyed as <paramref name="angles"/> when given (as the
    /// Inspector typed them), otherwise as those of <paramref name="after"/> nearest the clip's
    /// (<see cref="RotationKeys.Nearest"/>).
    /// </remarks>
    /// <param name="own">The object's transform in the scene, under the clip.</param>
    /// <param name="before">Its transform as the window drew it.</param>
    /// <param name="after">Its transform after the edit.</param>
    /// <param name="angles">The angles typed, in degrees; null for an edit of the rotation itself.</param>
    /// <returns>
    /// The scene's transform with the part of the edit that was not keyed (<paramref name="own"/> when
    /// all of it was), and whether anything was keyed.
    /// </returns>
    public (Placed Scene, bool Keyed) KeyTransform(Placed own, Placed before, Placed after, Vector3? angles = null)
    {
        if (!PosesScene || Clip is not { Editable: true } || Document is not { } document
            || Animated.FirstOrDefault(each => each.Entity == after.Entity) is not { } owner)
        {
            return (after, false);
        }

        string path = owner.Path;
        bool Wanted(string field) => Recording || Animates(document, path, field);
        List<(string Field, float Before, float After)> keys = [];
        bool[] moved = new bool[3];
        bool[] sized = new bool[3];
        for (int axis = 0; axis < 3; axis++)
        {
            string at = $"Transform.translation.{Axes[axis]}";
            if (Differ(before.Translation[axis], after.Translation[axis]) && Wanted(at))
            {
                moved[axis] = true;
                keys.Add((at, before.Translation[axis], after.Translation[axis]));
            }

            string size = $"Transform.scale.{Axes[axis]}";
            if (Differ(before.Scale[axis], after.Scale[axis]) && Wanted(size))
            {
                sized[axis] = true;
                keys.Add((size, before.Scale[axis], after.Scale[axis]));
            }
        }

        // A turn by its orientations, whole; else by its angles, an angle at a time.
        (List<(string Field, float Before, float After)> turned, int track, Quaternion turn) = TurnKeys(document, path, ClipTurn.Rotation, own.Rotation, before.Rotation, after.Rotation, angles);
        bool oriented = track >= 0;
        keys.AddRange(turned);

        if (keys.Count > 0 || oriented)
        {
            float time = Snapped(Timeline.Time);
            string what = string.Join(", ", new[]
            {
                moved.Any(axis => axis) ? "position" : null,
                oriented || turned.Count > 0 ? "rotation" : null,
                sized.Any(axis => axis) ? "scale" : null,
            }.OfType<string>());
            _keyedAs = path.Length == 0 ? $"{what} keyed" : $"{owner.Name} {what} keyed";
            Edit(_keyedAs, copy =>
            {
                foreach ((string field, float from, float to) in keys)
                {
                    KeyField(copy, path, field, from, to, time, LengthUnit.Px);
                }

                if (oriented)
                {
                    copy.Orientations[track] = AnimationSheet.WithTurn(copy.Orientations[track], time, Quaternion.Normalize(after.Rotation), copy.Samples);
                }
            });
        }

        // The scene's: each axis the edit changed and nothing keyed; the rest as the scene has them.
        Vector3 Kept(Vector3 under, Vector3 from, Vector3 to, bool[] keyed)
        {
            Vector3 made = under;
            for (int axis = 0; axis < 3; axis++)
            {
                if (!keyed[axis] && Differ(from[axis], to[axis]))
                {
                    made[axis] = to[axis];
                }
            }

            return made;
        }

        Placed scene = own with
        {
            Translation = Kept(own.Translation, before.Translation, after.Translation, moved),
            Rotation = turn,
            Scale = Kept(own.Scale, before.Scale, after.Scale, sized),
        };
        return (scene, keys.Count > 0 || oriented);
    }

    /// <summary>
    /// Keys at the playhead each of <paramref name="keys"/>, values an edit changed of
    /// <paramref name="entity"/>, one of <see cref="Animated"/>, whose field the picked clip animates
    /// while the window shows it - or, with Record on, any, a curve made for one with none from its
    /// value before at the clip's start - as one change: the clip would draw over the edit otherwise. A
    /// key already there is given the value, and goes on as it did.
    /// </summary>
    /// <returns>The fields keyed: the edit is the element's or the object's own for the rest.</returns>
    public IReadOnlySet<string> Key(ulong entity, IReadOnlyList<RecordedKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0 || !(Recording || ShowsClip) || Clip is not { Editable: true } || Document is not { } document
            || Animated.FirstOrDefault(each => each.Entity == entity) is not { } owner)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        List<RecordedKey> keyed = [.. keys.Where(key => Recording || Animates(document, owner.Path, key.Field))];
        if (keyed.Count > 0)
        {
            float time = Snapped(Timeline.Time);
            Edit($"{owner.Name} keyed", copy =>
            {
                foreach (RecordedKey key in keyed)
                {
                    KeyField(copy, owner.Path, key.Field, key.Before, key.After, time, key.Unit);
                }
            });
        }

        return keyed.Select(key => key.Field).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Puts the picked clip's curves and orientations back as <paramref name="from"/> had them: a
    /// handle's drag let go of with Escape, under the name its keys were given, so the step it made
    /// folds back to nothing.
    /// </summary>
    public void PutBack(AnimationClipDocument from)
    {
        ArgumentNullException.ThrowIfNull(from);
        Edit(_keyedAs ?? "keys put back", document =>
        {
            document.Curves.Clear();
            document.Curves.AddRange(from.Curves);
            document.Orientations.Clear();
            document.Orientations.AddRange(from.Orientations);
        });
    }

    /// <summary>The axes of a place, a turn or a size, as a transform's curves name them.</summary>
    private static readonly string[] Axes = ["x", "y", "z"];

    /// <summary>What the last of <see cref="KeyTransform"/>'s edits was called.</summary>
    private string? _keyedAs;

    /// <summary>The path of one of what the Animator moves, by its entity; null for any other.</summary>
    private string? PathOf(ulong entity) => Animated.FirstOrDefault(each => each.Entity == entity)?.Path;

    /// <summary>Whether a clip animates a field of what <paramref name="path"/> names; see <see cref="Animates(ulong, string)"/>.</summary>
    private static bool Animates(AnimationClipDocument document, string path, string field) =>
        document.Curves.Exists(curve => curve.Path == path && curve.Field == field && curve.Keys.Count > 0)
        || document.Orientations.Exists(track => track.Path == path && track.Keys.Count > 0
            && (track.Field is { } turn ? field.StartsWith(turn + ".", StringComparison.Ordinal) : SceneAnimation.Rotation.Fields.Contains(field)));

    /// <summary>Whether a clip writes anything of the transform of what <paramref name="path"/> names.</summary>
    private static bool WritesTransform(AnimationClipDocument document, string path) =>
        document.Curves.Exists(curve => curve.Path == path && curve.Keys.Count > 0 && curve.Field.StartsWith("Transform.", StringComparison.Ordinal))
        || document.Orientations.Exists(track => track.Path == path && track.Field is null && track.Keys.Count > 0);

    /// <summary>Whether a clip writes <paramref name="turn"/> of what <paramref name="path"/> names: an angle's curve, or orientations.</summary>
    private static bool WritesTurn(AnimationClipDocument document, string path, ClipTurn turn) =>
        turn.Angles.Any(field => Animates(document, path, field));

    /// <summary>The turn a clip gives what <paramref name="path"/> names at a time: its orientations', or the angles its curves key, an angle no curve keys taken from <paramref name="own"/>.</summary>
    private static Quaternion TurnAt(AnimationClipDocument document, string path, ClipTurn turn, float time, Quaternion own)
    {
        if (document.Orientations.Find(track => track.Path == path && turn.Keys(track)) is { Keys.Count: > 0 } track)
        {
            return track.Sample(time);
        }

        return AnglesAt(document, path, turn, time, own) is { } angles ? ToTurn(angles) : own;
    }

    /// <summary>The angles a clip's curves key of <paramref name="turn"/> of what <paramref name="path"/> names at a time, an axis none keys taken from <paramref name="own"/>; null where none keys any.</summary>
    private static Vector3? AnglesAt(AnimationClipDocument document, string path, ClipTurn turn, float time, Quaternion own)
    {
        IReadOnlyList<string> fields = turn.Angles;
        ClipCurve?[] curves = [.. fields.Select(field => document.Curves.Find(curve => curve.Path == path && curve.Field == field && curve.Keys.Count > 0))];
        if (curves.All(curve => curve is null))
        {
            return null;
        }

        Vector3 its = Canonical(own);
        return new Vector3(curves[0]?.Sample(time) ?? its.X, curves[1]?.Sample(time) ?? its.Y, curves[2]?.Sample(time) ?? its.Z);
    }

    /// <summary>A turn's angles as the Inspector first shows them, in degrees.</summary>
    private static Vector3 Canonical(Quaternion turn)
    {
        (double x, double y, double z) = EulerAngles.FromQuaternion(turn.X, turn.Y, turn.Z, turn.W);
        return new Vector3((float)x, (float)y, (float)z);
    }

    /// <summary>The angles of a turn nearest <paramref name="last"/>, by its twin set and whole turns (<see cref="RotationKeys.Nearest"/>).</summary>
    private static Vector3 Nearest(Quaternion turn, Vector3 last)
    {
        (double x, double y, double z) = RotationKeys.Nearest(EulerAngles.FromQuaternion(turn.X, turn.Y, turn.Z, turn.W), (last.X, last.Y, last.Z));
        return new Vector3((float)x, (float)y, (float)z);
    }

    /// <summary>A turn's four numbers, as <see cref="EulerAngles"/> takes them.</summary>
    private static (double X, double Y, double Z, double W) Four(Quaternion turn) => (turn.X, turn.Y, turn.Z, turn.W);

    /// <summary>Whether an edit changed a number: by more than a 32-bit number's rounding of it.</summary>
    private static bool Differ(float before, float after) => MathF.Abs(after - before) > 1e-6f * MathF.Max(1f, MathF.Abs(before));

    /// <summary>
    /// Keys one field at a time: its curve given a key there, a key already there given the value and
    /// going on as it did; where it has none, a curve made, from <paramref name="before"/> at the clip's
    /// start where the time is past it.
    /// </summary>
    private static void KeyField(AnimationClipDocument document, string path, string field, float before, float after, float time, LengthUnit unit)
    {
        int at = document.Curves.FindIndex(curve => curve.Path == path && curve.Field == field);
        if (at >= 0)
        {
            document.Curves[at] = AnimationSheet.WithKey(document.Curves[at], time, after, document.Samples);
            return;
        }

        List<CurveKey> made = time > 1e-4f ? [new CurveKey(0f, before), new CurveKey(time, after)] : [new CurveKey(0f, after)];
        document.Curves.Add(new ClipCurve(field, false, made) { Path = path, Unit = unit });
    }

    /// <summary>Moves the playhead to the next time anything is keyed, or the one before for fewer: Alt with . or ,.</summary>
    public void StepKey(int by)
    {
        if (Document is not { } document || by == 0)
        {
            return;
        }

        float rate = document.Samples;
        int now = AnimationSheet.Sample(Timeline.Time, rate);
        IEnumerable<int> keyed = AnimationSheet.Everything(document).Select(mark => AnimationSheet.Sample(mark.Time, rate)).Distinct();
        int? to = by > 0
            ? keyed.Where(sample => sample > now).Select(sample => (int?)sample).Min()
            : keyed.Where(sample => sample < now).Select(sample => (int?)sample).Max();
        if (to is int sample)
        {
            SeekFrame(sample / rate);
        }
    }

    /// <summary>Shows what is picked across the lanes, and a little more; the whole clip where nothing is: F.</summary>
    public void FitPicked()
    {
        HashSet<SheetMark> picks = Picks;
        if (picks.Count == 0)
        {
            Fit();
            return;
        }

        float low = picks.Min(mark => mark.Time);
        float length = MathF.Max(picks.Max(mark => mark.Time) - low, 4f / Samples);
        ViewStart = MathF.Max(0f, low - (length * 0.1f));
        ViewLength = length * 1.2f;
        FitValues();
        Reached();
    }

    /// <summary>
    /// Puts images or slices dropped on the Sprite lane into the picked clip: in the natural order of
    /// their names, a sample apart from the sample <paramref name="time"/> is on, each replacing a frame
    /// at its time; picked as they land.
    /// </summary>
    /// <param name="dropped">What was dropped.</param>
    /// <param name="time">Where it was let go of, in seconds from the clip's start.</param>
    public bool DropFrames(IReadOnlyList<DraggedFrame> dropped, float time)
    {
        ArgumentNullException.ThrowIfNull(dropped);
        if (dropped.Count == 0 || Document is not { } document || !float.IsFinite(time))
        {
            return false;
        }

        float rate = document.Samples;
        int start = Math.Max(0, SampleOf(time, rate));
        AssetDatabase database = _database();
        List<ClipFrame> added = [.. SpriteAnimation.Ordered(dropped).Select((frame, at) =>
            new ClipFrame((start + at) / rate, frame.Image, database.IdOf(frame.Image), frame.Slice?.Id))];
        return Edit(added.Count == 1 ? "frame dropped" : "frames dropped", copy =>
        {
            HashSet<int> landing = [.. added.Select(frame => SampleOf(frame.Time, rate))];
            List<ClipFrame> kept = [.. copy.Frames.Where(frame => !landing.Contains(SampleOf(frame.Time, rate)))];
            copy.Frames.Clear();
            copy.Frames.AddRange(kept.Concat(added));
        }, [.. added.Select(FrameMark)]);
    }

    /// <summary>The frame shown at <paramref name="time"/>: the last it has reached, or the first before it; null for none.</summary>
    public ClipFrame? FrameAt(float time)
    {
        IReadOnlyList<ClipFrame> frames = Frames;
        ClipFrame? shown = null;
        foreach (ClipFrame frame in frames)
        {
            if (frame.Time > time + 1e-5f)
            {
                break;
            }

            shown = frame;
        }

        return shown ?? (frames.Count > 0 ? frames[0] : null);
    }

    /// <summary>Where a frame's image is now: by its identity, or as written.</summary>
    public string ImageOf(ClipFrame frame) => _database().Resolve(frame.Guid, frame.Image) ?? frame.Image;

    /// <summary>
    /// The picture of an image a frame shows, read from its source no larger than 2048 pixels each
    /// way and kept until the file changes; null for one that cannot be read.
    /// </summary>
    public SourcePicture? PictureOf(string image)
    {
        ArgumentException.ThrowIfNullOrEmpty(image);
        string full = PictureFileOf(image);
        DateTime written;
        try
        {
            written = File.GetLastWriteTimeUtc(full);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }

        if (_pictures.TryGetValue(image, out (DateTime Written, SourcePicture? Picture) kept) && kept.Written == written)
        {
            return kept.Picture;
        }

        SourcePicture? picture;
        try
        {
            picture = TextureImporter.Source(full, PictureSize);
        }
        catch (Native.AbyssException)
        {
            picture = null;
        }

        _pictures[image] = (written, picture);
        return picture;
    }

    /// <summary>
    /// What of its image a frame shows, as fractions of the image from its top left: its slice's
    /// rectangle, or the whole image; null where its image cannot be read.
    /// </summary>
    public (float U0, float V0, float U1, float V1)? PartOf(ClipFrame frame)
    {
        string image = ImageOf(frame);
        if (PictureOf(image) is not { SourceWidth: > 0, SourceHeight: > 0 } picture)
        {
            return null;
        }

        if (frame.Slice is not ulong id || SheetOf(image).Slice(id) is not { } slice)
        {
            return (0f, 0f, 1f, 1f);
        }

        float width = picture.SourceWidth;
        float height = picture.SourceHeight;
        return (slice.X / width, slice.Y / height, (slice.X + slice.Width) / width, (slice.Y + slice.Height) / height);
    }

    /// <summary>The file an image's pixels are read from, its whole path, by its path under the assets: the project's, an imported image's PNG; the file itself until it is said.</summary>
    public Func<string, string> PictureFileOf { get; set; }

    /// <summary>What an image is cut into, by its path under the assets: the project's, an imported image's slices; its sidecar's until it is said.</summary>
    public Func<string, SpriteSheet> SheetOf { get; set; }

    /// <summary>The images the picked clip's frames show, where they are now, in the order they first show; at most <see cref="MostPictures"/>.</summary>
    public IReadOnlyList<string> Images => [.. Frames.Select(ImageOf).Distinct(StringComparer.OrdinalIgnoreCase).Take(MostPictures)];

    /// <summary>A time as the ruler says it: seconds and frames at the clip's samples, <c>1:06</c>.</summary>
    public string Stamp(float time)
    {
        int rate = Math.Max(1, (int)MathF.Round(Samples));
        int frame = (int)MathF.Round(time * Samples);
        return string.Create(CultureInfo.InvariantCulture, $"{frame / rate}:{frame % rate:00}");
    }

    /// <summary>
    /// Whether the playhead may go past the clip's end, as far as the ruler shows, where a key makes
    /// the clip longer: an Animator is followed, of a UI element's or a scene's object. A clip file
    /// opened on its own stays on its frames.
    /// </summary>
    private bool Keyed => IsElement || (HasAnimator && Entity != 0);

    /// <summary>Moves the playhead to a time, on the sample it is nearest, within the clip or as far as the ruler shows (<see cref="Keyed"/>).</summary>
    public void SeekFrame(float time)
    {
        float rate = Samples;
        float last = Keyed ? Timeline.Reach : MathF.Max(0f, Timeline.Duration - (0.5f / rate));
        Timeline.Seek(Math.Clamp(MathF.Round(time * rate) / rate, 0f, MathF.Max(last, 0f)));
    }

    /// <summary>Moves the playhead a frame on, or back for fewer, within the clip.</summary>
    public void StepFrame(int by) => SeekFrame((FrameNumber + by) / Samples);

    /// <summary>Moves the playhead to the clip's last frame.</summary>
    public void ToEnd() => SeekFrame(Frames.Count > 0 ? Frames[^1].Time : Timeline.Duration);

    /// <summary>Shows the whole clip across the lanes, and a little more, and the Curves view what it draws.</summary>
    public void Fit()
    {
        FitValues();
        ViewStart = 0f;
        ViewLength = MathF.Max(Timeline.Duration, Keyed ? 1f : 1f / Samples) * 1.05f;
        Reached();
    }

    /// <summary>
    /// Lets the playhead go as far as the ruler shows where a key makes the clip longer
    /// (<see cref="Keyed"/>); a clip file opened on its own stays on its frames.
    /// </summary>
    private void Reached() => Timeline.Reach = Keyed ? ViewStart + ViewLength : 0f;

    /// <summary>Zooms the lanes about a time, by a factor: more than 1 shows less.</summary>
    public void Zoom(float about, float factor)
    {
        if (!(factor > 0f) || !float.IsFinite(about))
        {
            return;
        }

        float length = Math.Clamp(ViewLength / factor, 2f / Samples, 3600f);
        ViewStart = MathF.Max(0f, about - ((about - ViewStart) * (length / ViewLength)));
        ViewLength = length;
        Reached();
    }

    /// <summary>Moves what the lanes show along by some seconds, never before the start.</summary>
    public void Pan(float seconds)
    {
        if (float.IsFinite(seconds))
        {
            ViewStart = MathF.Max(0f, ViewStart + seconds);
            Reached();
        }
    }

    /// <summary>
    /// Moves the playhead on while it plays, and has the sprite followed drawn at the frame there while
    /// the window is <paramref name="shown"/>; taken away where it is not, or nothing is followed.
    /// Called each frame the editor draws.
    /// </summary>
    public void Tick(float seconds, bool shown)
    {
        Timeline.Advance(seconds);
        if (IsElement)
        {
            Pose(shown);
            return;
        }

        PoseShapes(shown);
        PoseScene(shown);
        if (!shown || Entity == 0 || Clip is not { Editable: true } || FrameAt(Timeline.Time) is not { } frame)
        {
            EndSpritePreview();
            return;
        }

        (ulong Entity, string Image, ulong? Slice) wanted = (Entity, ImageOf(frame), frame.Slice);
        if (_previewed == wanted)
        {
            return;
        }

        _previewed = wanted;
        _engine.Post(world =>
        {
            try
            {
                world.PreviewSpriteFrame(wanted.Entity, wanted.Image, wanted.Slice);
            }
            catch (Native.AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "animation", $"{wanted.Image} could not be shown: {refused.Message}");
            }
        });
    }

    /// <summary>Takes away the sprite's preview, lets go of the canvas, or the blend shapes' weights shown, where any is shown.</summary>
    public void EndPreview()
    {
        if (_posed is { } posed)
        {
            _posed = null;
            _engine.Post(world => world.EndUiCanvasPose(posed.Entity));
        }

        EndShapePose();
        EndScenePose();
        EndSpritePreview();
    }

    /// <summary>Takes away the sprite's preview, where it is shown.</summary>
    private void EndSpritePreview()
    {
        if (_previewed is not { } previewed)
        {
            return;
        }

        _previewed = null;
        _engine.Post(world => world.EndSpritePreview(previewed.Entity));
    }

    /// <summary>
    /// Shows the weights the picked clip's curves give the blend shapes under the Animator followed,
    /// at the playhead, in what is drawn alone - the scene saves its weights as they are - each
    /// frame the window is shown; lets go where it is not, or the clip sets no shape.
    /// </summary>
    private void PoseShapes(bool shown)
    {
        if (!shown || Entity == 0 || !HasAnimator || Clip is not { Editable: true } clip
            || !Lanes.CurvesOf(clip.Name).Any(curve => BlendShapes.ShapeOf(curve.Field) is not null))
        {
            EndShapePose();
            return;
        }

        if (_shapesPosed != 0 && _shapesPosed != Entity)
        {
            EndShapePose();
        }

        (ulong entity, string path, float time) = (Entity, clip.Path, Timeline.Time);
        _shapesPosed = entity;
        _engine.Post(world =>
        {
            try
            {
                if (!_clipIds.TryGetValue(path, out ClipId id))
                {
                    id = world.LoadClip(path);
                    _clipIds[path] = id;
                }

                world.PoseBlendShapes(entity, id, time);
            }
            catch (Native.AbyssException refused)
            {
                if (_poseRefused != path)
                {
                    _poseRefused = path;
                    Log.Write(LogSeverity.Warning, "animation", $"{path}'s blend shapes could not be shown: {refused.Message}");
                }
            }
        });
    }

    /// <summary>
    /// Shows the scene's objects under the Animator followed as the picked clip has them at the
    /// playhead - what its curves write and how it turns them - in what is drawn alone, each frame the
    /// window is shown: the scene the editor reads and saves stays as it is
    /// (<see cref="World.PoseScene"/>). Lets go where it is not shown, or follows no Animator.
    /// </summary>
    private void PoseScene(bool shown)
    {
        if (!shown || Entity == 0 || !HasAnimator || Clip is not { Editable: true } clip)
        {
            EndScenePose();
            return;
        }

        if (_scenePosed != 0 && _scenePosed != Entity)
        {
            EndScenePose();
        }

        (ulong entity, string path, float time) = (Entity, clip.Path, Timeline.Time);
        _scenePosed = entity;
        _engine.Post(world =>
        {
            try
            {
                if (!_clipIds.TryGetValue(path, out ClipId id))
                {
                    id = world.LoadClip(path);
                    _clipIds[path] = id;
                }

                world.PoseScene(entity, id, time);
            }
            catch (Native.AbyssException refused)
            {
                if (_poseRefused != path)
                {
                    _poseRefused = path;
                    Log.Write(LogSeverity.Warning, "animation", $"{path} could not be shown on the scene: {refused.Message}");
                }
            }
        });
    }

    /// <summary>Lets go of the scene's objects shown at the playhead, where they are.</summary>
    private void EndScenePose()
    {
        if (_scenePosed == 0)
        {
            return;
        }

        ulong entity = _scenePosed;
        _scenePosed = 0;
        _engine.Post(world =>
        {
            try
            {
                world.EndScenePose(entity);
            }
            catch (Native.AbyssException)
            {
                // Gone already, and what was shown with it.
            }
        });
    }

    /// <summary>Lets go of the blend shapes' weights shown, where they are.</summary>
    private void EndShapePose()
    {
        if (_shapesPosed == 0)
        {
            return;
        }

        ulong entity = _shapesPosed;
        _shapesPosed = 0;
        _engine.Post(world =>
        {
            try
            {
                world.EndBlendShapePose(entity);
            }
            catch (Native.AbyssException)
            {
                // Gone already, and its weights with it.
            }
        });
    }

    /// <summary>
    /// Holds what the canvas draws of the element's Animator at the playhead, each frame it is shown,
    /// as the canvas makes its copy again whenever the document changes; lets go where it is not.
    /// </summary>
    private void Pose(bool shown)
    {
        if (!shown || Entity == 0 || !HasAnimator || Clip is not { Editable: true } clip)
        {
            EndPreview();
            return;
        }

        (ulong entity, string path, float time) = (Entity, clip.Path, Timeline.Time);
        _posed = (entity, path);
        _engine.Post(world =>
        {
            try
            {
                if (!_clipIds.TryGetValue(path, out ClipId id))
                {
                    id = world.LoadClip(path);
                    _clipIds[path] = id;
                }

                world.PoseUiCanvas(entity, id, time);
                _poseRefused = null;
            }
            catch (Native.AbyssException refused)
            {
                if (_poseRefused != path)
                {
                    _poseRefused = path;
                    Log.Write(LogSeverity.Warning, "animation", $"{path} could not be shown on the canvas: {refused.Message}");
                }
            }
        });
    }

    /// <summary>Turns Record on or off; on only where <see cref="WhyNotRecord"/> says nothing.</summary>
    /// <returns>Whether it is on now.</returns>
    public bool SetRecording(bool on)
    {
        bool now = on && WhyNotRecord is null;
        if (now != Recording)
        {
            Recording = now;
        }

        return Recording;
    }

    /// <summary>
    /// Puts curves animating <paramref name="property"/> of <paramref name="element"/> on the picked
    /// clip, a key each at the playhead holding what the canvas shows of it now, so nothing moves
    /// until a key says otherwise; those it has already are left as they are. Read off the world, so
    /// done with the work posted to it.
    /// </summary>
    public void AddProperty(UiAnimated element, UiProperty property)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(property);
        if (Clip is not { Editable: true } || Document is null)
        {
            return;
        }

        float time = Snapped(Timeline.Time);
        _engine.Post(world =>
        {
            List<RecordedKey> keys = [];
            foreach (string field in property.Fields)
            {
                (float Value, LengthUnit Unit)? shown = null;
                try
                {
                    shown = world.CurveValue(element.Entity, field);
                }
                catch (Native.AbyssException refused)
                {
                    Log.Write(LogSeverity.Warning, "animation", $"{element.Name}'s {field} cannot be read: {refused.Message}");
                }

                (float value, LengthUnit unit) = shown ?? (0f, LengthUnit.Px);
                keys.Add(new RecordedKey(field, unit, value, value));
            }

            Edit($"add {element.Name} {property.Name}", document =>
            {
                foreach (RecordedKey key in keys.Where(key => !document.Curves.Exists(curve => curve.Path == element.Path && curve.Field == key.Field)))
                {
                    document.Curves.Add(new ClipCurve(key.Field, false, [new CurveKey(time, key.After)]) { Path = element.Path, Unit = key.Unit });
                }
            });
        });
    }

    /// <summary>A time on the sample it is nearest.</summary>
    private float Snapped(float time) => MathF.Round(time * Samples) / Samples;

    /// <summary>
    /// Makes a clip for the entity followed, named after it, in the folder the Project panel has open (or the open scene's), with nothing
    /// to type: a state playing it put in the controller its Animator names, or, where it names none,
    /// a controller made beside the clip, and the Animator asked for (<see cref="AnimatorWanted"/>).
    /// </summary>
    /// <returns>Whether a clip was made.</returns>
    public bool Create()
    {
        if (WhyNotCreate is not null)
        {
            return false;
        }

        AssetDatabase database = _database();
        string folder = _newFiles() ?? string.Empty;
        string name = SafeName(EntityName);
        string? why = AssetFiles.MakeFile(database.Root, folder, name, AnimationClipFiles.Extension, AnimationClipFiles.New, out string clip);
        if (why is not null
            || !database.Set(clip, ImportSettings.NothingSaid) || database.IdOf(clip) is not { Known: true } clipId)
        {
            Problem = $"No clip could be made: {why ?? "it could not be given an identity"}";
            return false;
        }

        string stem = System.IO.Path.GetFileNameWithoutExtension(clip);
        var state = new ControllerState { Name = stem, Clip = clip, Model = clipId };
        if (ControllerPath is { } controller && ReadController(controller) is { } document)
        {
            string before = document.Text();
            ControllerDocument copy = document.Copy();
            if (copy.Layers.Count == 0)
            {
                copy.Layers.Add(new ControllerLayer { Name = "Base" });
            }

            ControllerLayer layer = copy.Layers[0];
            state.Name = Unused(layer, stem);
            layer.States.Add(state);
            _read = null;
            _rescan();
            Changed?.Invoke(new ControllerFileChange(controller, before, copy.Text(), $"add {state.Name}"));
        }
        else
        {
            var made = new ControllerDocument();
            made.Layers.Add(new ControllerLayer { Name = "Base", States = { state } });
            string? unmade = AssetFiles.MakeFile(database.Root, System.IO.Path.GetDirectoryName(clip)?.Replace('\\', '/') ?? string.Empty, name, ControllerFiles.Extension, made.Text(), out string controllerPath);
            if (unmade is not null
                || !database.Set(controllerPath, ImportSettings.NothingSaid) || database.IdOf(controllerPath) is not { Known: true } controllerId)
            {
                Problem = $"No controller could be made: {unmade ?? "it could not be given an identity"}";
                return false;
            }

            _rescan();
            Controller = controllerId;
            HasAnimator = true;
            AnimatorWanted?.Invoke(new AnimateRequest(Entity, controllerPath, controllerId, IsElement));
        }

        _read = null;
        Clips = ClipsOf(ControllerPath);
        Pick(Clips.FirstOrDefault(listed => listed.Path == clip));
        return true;
    }

    /// <summary>
    /// The blend shapes of the meshes under the Animator followed, the Animator's own with them, each
    /// by the path down to it: what <b>+ Curve</b> lists. Each node's shapes are asked of the world
    /// once while the Animator is followed, so a node's are listed from the frame after it is first
    /// seen.
    /// </summary>
    private IReadOnlyList<CurveShape> ShapesUnder()
    {
        if (Entity == 0 || !HasAnimator)
        {
            return [];
        }

        if (_shapeNames.Animator != Entity)
        {
            _shapeNames = (Entity, []);
        }

        Dictionary<ulong, IReadOnlyList<string>> names = _shapeNames.Names;
        var shapes = new List<CurveShape>();
        foreach (UiAnimated under in _animated(Entity).Where(under => under.Carries.Contains(BlendShapes.List, StringComparer.Ordinal)))
        {
            if (names.TryGetValue(under.Entity, out IReadOnlyList<string>? known))
            {
                shapes.AddRange(known.Select(shape => new CurveShape(under.Path, shape)));
                continue;
            }

            names[under.Entity] = [];
            ulong node = under.Entity;
            _engine.Post(world =>
            {
                try
                {
                    names[node] = world.BlendShapeNames(node);
                }
                catch (Native.AbyssException)
                {
                    // Gone since, which the next look sees.
                }
            });
        }

        return shapes;
    }

    /// <summary>The sample a time is nearest, at <paramref name="rate"/> a second.</summary>
    private static int SampleOf(float time, float rate) => (int)MathF.Round(time * rate);

    /// <summary>Whether two clips have the same curves and tracks of orientations in the same places, by what each writes.</summary>
    private static bool SameCurves(AnimationClipDocument one, AnimationClipDocument other) =>
        one.Curves.Select(curve => (curve.Path, curve.Field)).SequenceEqual(other.Curves.Select(curve => (curve.Path, curve.Field)))
        && one.Orientations.Select(track => track.Path).SequenceEqual(other.Orientations.Select(track => track.Path));

    /// <summary>A frame as the rows pick it.</summary>
    private static SheetMark FrameMark(ClipFrame frame) => new(MarkKind.Frame, -1, frame.Time);

    /// <summary>What an edit of one thing calls it: <c>key</c>, <c>frame</c>.</summary>
    private static string Said(MarkKind kind) => kind switch
    {
        MarkKind.Frame => "frame",
        MarkKind.Event => "event",
        MarkKind.Marker => "marker",
        _ => "key",
    };

    /// <summary>
    /// What is picked along the rows, an event, marker or key the timeline was told to pick since
    /// taken in first: what edits under the rows pick is told before the clip they change is read.
    /// </summary>
    private HashSet<SheetMark> Picks
    {
        get
        {
            if (_pending)
            {
                _pending = false;
                _marks.Clear();
                _rows.Clear();
                if (TimelineMark() is { } mark)
                {
                    _marks.Add(mark);
                }
                else if (Timeline.PickedCurve is int curve)
                {
                    _rows.Add($"curve:{curve}");
                }
            }

            return _marks;
        }
    }

    /// <summary>What the timeline has picked, as the rows pick it; null for nothing, or a curve with no key.</summary>
    private SheetMark? TimelineMark()
    {
        if (Document is not { } document)
        {
            return null;
        }

        if (Timeline.PickedEvent is int placed && placed < document.Events.Count)
        {
            return new SheetMark(MarkKind.Event, -1, document.Events[placed].Time);
        }

        if (Timeline.PickedMarker is int marker && marker < document.Markers.Count)
        {
            return new SheetMark(MarkKind.Marker, -1, document.Markers[marker].Time);
        }

        return Timeline.PickedCurve is int curve && curve < document.Curves.Count && Timeline.PickedKey is int key && key < document.Curves[curve].Keys.Count
            ? new SheetMark(MarkKind.Key, curve, document.Curves[curve].Keys[key].Time)
            : null;
    }

    /// <summary>
    /// What is picked told to the timeline, so what is picked of one kind alone - an event, a marker,
    /// a curve's key or keys - is shown under the rows to edit; and told about.
    /// </summary>
    private void Picked()
    {
        HashSet<SheetMark> picks = Picks;
        _syncing = true;
        try
        {
            Timeline.PickEvent(null);
            Timeline.PickMarker(null);
            Timeline.PickCurve(null);
            if (Document is { } document && picks.Count > 0)
            {
                SheetMark first = picks.First();
                bool alike = picks.All(mark => mark.Kind == first.Kind && mark.Curve == first.Curve);
                bool once = picks.All(mark => mark.Time == first.Time);
                if (alike && once && first.Kind == MarkKind.Event)
                {
                    Timeline.PickEvent(document.Events.FindIndex(placed => placed.Time == first.Time));
                }
                else if (alike && once && first.Kind == MarkKind.Marker)
                {
                    Timeline.PickMarker(document.Markers.FindIndex(marker => marker.Time == first.Time));
                }
                else if (alike && first.Kind == MarkKind.Key && first.Curve < document.Curves.Count)
                {
                    int key = document.Curves[first.Curve].Keys.ToList().FindIndex(each => each.Time == first.Time);
                    Timeline.PickCurve(first.Curve, picks.Count == 1 ? key : null);
                }
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>Picks nothing, and no row's name, without telling the timeline: what a clip or an entity followed afresh starts with.</summary>
    private void ClearPicks()
    {
        _pending = false;
        _marks.Clear();
        _rows.Clear();
    }

    /// <summary>
    /// What is picked kept where it still is in <paramref name="document"/>; keys let go of where its
    /// curves are not the <paramref name="same"/> as before, as a key is picked by its curve's place,
    /// and an orientation by its track's.
    /// </summary>
    private void Prune(AnimationClipDocument document, bool same)
    {
        HashSet<SheetMark> picks = Picks;
        picks.IntersectWith(AnimationSheet.Everything(document));
        if (!same)
        {
            picks.RemoveWhere(mark => mark.Kind is MarkKind.Key or MarkKind.Orientation);
            _rows.RemoveWhere(row => row.StartsWith("curve:", StringComparison.Ordinal) || row.StartsWith("orient:", StringComparison.Ordinal));
        }
    }

    /// <summary>Keys curves and tracks of orientations at <paramref name="time"/>, on the sample it is nearest, at what they have there, and picks the keys.</summary>
    private bool KeyCurves(IReadOnlyList<int> curves, float time, IReadOnlyList<int>? tracks = null)
    {
        tracks ??= [];
        if (curves.Count + tracks.Count == 0 || !float.IsFinite(time))
        {
            return false;
        }

        List<SheetMark> keyed = [];
        return Edit(curves.Count + tracks.Count == 1 ? "key" : "keys", document => keyed.AddRange(AnimationSheet.Key(document, curves, time, tracks)), keyed);
    }

    /// <summary>A file's name made of an entity's: what a path cannot hold made underscores; Animation for nothing.</summary>
    private static string SafeName(string name) => AssetFiles.SafeName(name, "Animation");

    /// <summary>A name no state of <paramref name="layer"/> has: <paramref name="wanted"/>, or numbered on from it.</summary>
    private static string Unused(ControllerLayer layer, string wanted)
    {
        string name = wanted;
        for (int number = 1; layer.States.Any(state => state.Name == name); number++)
        {
            name = $"{wanted} {number}";
        }

        return name;
    }

    /// <summary>The clips a controller's states name, each where it is now, in their order, once each.</summary>
    private IReadOnlyList<AnimationWindowClip> ClipsOf(string? controller)
    {
        if (controller is null || _database().Root.Length == 0)
        {
            return [];
        }

        DateTime written;
        try
        {
            written = File.GetLastWriteTimeUtc(_database().OnDisk(controller));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }

        if (_read is { } read && read.Path == controller && read.Written == written)
        {
            return read.Clips;
        }

        AssetDatabase database = _database();
        List<AnimationWindowClip> clips = [];
        foreach (ControllerState state in ReadController(controller)?.Layers.SelectMany(layer => layer.States) ?? [])
        {
            IEnumerable<(string Clip, AssetGuid Model)> named = (state.Blend?.Points.Select(point => (point.Clip, point.Model)) ?? []).Prepend((state.Clip, state.Model));
            foreach ((string clip, AssetGuid model) in named.Where(each => each.Clip.Length > 0))
            {
                int at = clip.IndexOf('#', StringComparison.Ordinal);
                string now = at >= 0
                    ? (database.Resolve(model, clip[..at]) ?? clip[..at]) + clip[at..]
                    : database.Resolve(model, clip) ?? clip;
                string name = AnimationClipFiles.NameOf(now) ?? now;
                if (!clips.Exists(listed => listed.Path == now))
                {
                    clips.Add(new AnimationWindowClip(now, name, model));
                }
            }
        }

        _read = (controller, written, clips);
        return clips;
    }

    /// <summary>What a controller file says, or null where it cannot be read.</summary>
    private ControllerDocument? ReadController(string controller)
    {
        try
        {
            return ControllerDocument.Parse(File.ReadAllText(_database().OnDisk(controller)));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Reads the picked clip file.</summary>
    private void Read()
    {
        Document = null;
        Problem = null;
        if (Clip is { Editable: true } clip)
        {
            try
            {
                AnimationClipDocument read = AnimationClipDocument.Parse(File.ReadAllText(_database().OnDisk(clip.Path)));
                read.Order(SceneAnimation.Rank);
                Document = read;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
            {
                Problem = $"{clip.Path} cannot be read: {unread.Message}";
            }
        }
    }

    /// <summary>Reads the picked clip file again, keeping the playhead and the frames picked where they still are.</summary>
    private void Reread()
    {
        AnimationClipDocument? was = Document;
        Read();
        Timeline.Refresh(TimelineClip() is { } clip ? [clip] : []);
        if (Document is { } document)
        {
            Prune(document, was is not null && SameCurves(was, document));
        }
    }

    /// <summary>The picked clip as the timeline holds it, or null.</summary>
    private Abyss.Core.Scenes.ModelClip? TimelineClip() => Clip is not { } clip ? null
        : new Abyss.Core.Scenes.ModelClip(clip.Name, Document?.Length ?? 0f, Document?.Loop ?? false, 0, Document?.Frames.Count ?? 0);

    /// <summary>The picked clip's events, curves and markers as clip settings keep a clip's, under its name.</summary>
    private ClipSettings Settings()
    {
        if (Document is not { } document || Timeline.Clip is not { } clip)
        {
            return ClipSettings.Default;
        }

        return ClipSettings.Default with
        {
            Events = new Dictionary<string, IReadOnlyList<ClipEvent>>(StringComparer.Ordinal) { [clip.Name] = [.. document.Events] },
            Curves = new Dictionary<string, IReadOnlyList<ClipCurve>>(StringComparer.Ordinal) { [clip.Name] = [.. document.Curves] },
            Markers = new Dictionary<string, IReadOnlyList<ClipMarker>>(StringComparer.Ordinal) { [clip.Name] = [.. document.Markers] },
        };
    }

    /// <summary>What the lanes changed, written into the picked clip.</summary>
    private void EditSettings(ClipSettings settings)
    {
        if (Timeline.Clip is not { } clip)
        {
            return;
        }

        Edit("timeline", document =>
        {
            document.Events.Clear();
            document.Events.AddRange(settings.EventsOf(clip.Name));
            document.Curves.Clear();
            document.Curves.AddRange(settings.CurvesOf(clip.Name));
            document.Markers.Clear();
            document.Markers.AddRange(settings.MarkersOf(clip.Name));
        });
    }

    /// <summary>
    /// Changes a copy of the picked clip, and the file, raising the change; what is
    /// <paramref name="picked"/> picked once it is changed, or, where that is null, what is picked
    /// kept where it still is.
    /// </summary>
    private bool Edit(string what, Action<AnimationClipDocument> change, IReadOnlyCollection<SheetMark>? picked = null)
    {
        if (Clip is not { Editable: true } clip || Document is not { } document)
        {
            return false;
        }

        string before = document.Text();
        AnimationClipDocument copy = document.Copy();
        change(copy);

        // In the order the dopesheet lists them, so a curve added goes there in the file; what is picked
        // follows its curve or track to where it is now.
        (int[] curves, int[] tracks) = copy.Order(SceneAnimation.Rank);
        picked = picked?.Select(mark => mark.Kind switch
        {
            MarkKind.Key when mark.Curve >= 0 && mark.Curve < curves.Length => mark with { Curve = curves[mark.Curve] },
            MarkKind.Orientation when mark.Curve >= 0 && mark.Curve < tracks.Length => mark with { Curve = tracks[mark.Curve] },
            _ => mark,
        }).ToList();
        string after = copy.Text();
        if (after == before)
        {
            return false;
        }

        bool same = SameCurves(document, copy);
        Document = copy;
        Timeline.Refresh(TimelineClip() is { } shown ? [shown] : []);
        if (picked is not null)
        {
            _ = Picks;
            _marks.Clear();
            _marks.UnionWith(picked);
            Picked();
        }
        else
        {
            Prune(copy, same);
        }

        Changed?.Invoke(new AnimationClipFileChange(clip.Path, before, after, $"{clip.Name} {what}"));
        return true;
    }
}
