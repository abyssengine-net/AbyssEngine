using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A clip's events, sync markers and curves, as the lanes under its ruler draw and change them: a
/// model's clip in its import settings (<see cref="ImportViewModel"/>), or a clip file in the
/// Animation window (<see cref="AnimationWindowViewModel"/>).
/// </summary>
public interface IClipLanes
{
    /// <summary>Which clip is picked, where its playhead is, and what of it is picked.</summary>
    ClipTimeline Timeline { get; }

    /// <summary>The game's animation events: what the Events lane offers to place.</summary>
    Func<IReadOnlyList<AnimationEventType>> EventTypes { get; }

    /// <summary>The fields a curve can write: <c>Component.Field</c>.</summary>
    Func<IReadOnlyList<string>> CurveFields { get; }

    /// <summary>The blend shapes a curve can set the weight of: each mesh's under the animator, by the path down to its node.</summary>
    Func<IReadOnlyList<CurveShape>> CurveShapes { get; }

    /// <summary>Puts a curve setting a blend shape's weight on the picked clip, a key at the playhead, and picks it.</summary>
    void AddShapeCurve(CurveShape shape);

    /// <summary>The picked event, its fields to edit, or null where none is picked.</summary>
    ClipEventViewModel? PickedEvent { get; }

    /// <summary>The curves on a clip, by its name.</summary>
    IReadOnlyList<ClipCurve> CurvesOf(string clip);

    /// <summary>Puts a curve writing a field on the picked clip, a key at the playhead, and picks it.</summary>
    void AddCurve(string field);

    /// <summary>Takes one of the picked clip's curves off it.</summary>
    void RemoveCurve(int curve);

    /// <summary>Makes one of the picked clip's curves smooth or straight.</summary>
    void SetSmooth(int curve, bool smooth);

    /// <summary>Puts a key on one of the picked clip's curves at the playhead.</summary>
    void AddKey(int curve);

    /// <summary>Moves one key of one of the picked clip's curves.</summary>
    void MoveKey(int curve, int key, float time, float value);

    /// <summary>Takes one key off one of the picked clip's curves.</summary>
    void RemoveKey(int curve, int key);

    /// <summary>The sync markers on a clip, by its name, in the order of their times.</summary>
    IReadOnlyList<ClipMarker> MarkersOf(string clip);

    /// <summary>The names of the sync markers a marker can be named from.</summary>
    IReadOnlyList<string> MarkerNames();

    /// <summary>Puts a sync marker on the picked clip at its playhead, and picks it.</summary>
    void AddMarker(string name);

    /// <summary>Moves one of the picked clip's sync markers.</summary>
    void MoveMarker(int index, float time);

    /// <summary>Names one of the picked clip's sync markers again.</summary>
    void RenameMarker(int index, string name);

    /// <summary>Takes one of the picked clip's sync markers off it.</summary>
    void RemoveMarker(int index);

    /// <summary>The events on a clip, by its name, in the order of their times.</summary>
    IReadOnlyList<ClipEvent> EventsOf(string clip);

    /// <summary>Puts an event of a type on the picked clip at its playhead, and picks it.</summary>
    void AddEvent(string type);

    /// <summary>Moves one of the picked clip's events.</summary>
    void MoveEvent(int index, float time);

    /// <summary>Takes one of the picked clip's events off it.</summary>
    void RemoveEvent(int index);
}

/// <summary>A blend shape a clip's curve can set the weight of: on the mesh of the node the path names, under the animator.</summary>
/// <param name="Path">The names from the animator down to the node, with a <c>/</c> between them; empty for the animator itself.</param>
/// <param name="Shape">The shape's name, as its mesh calls it.</param>
public sealed record CurveShape(string Path, string Shape)
{
    /// <summary>The field the curve writes: <c>BlendShapes.Smile</c>.</summary>
    public string Field => BlendShapes.FieldOf(Shape);

    /// <summary>What a list of shapes calls it: the shape, after the node it is on where that is not the animator.</summary>
    public string Label => Path.Length == 0 ? Shape : $"{Path[(Path.LastIndexOf('/') + 1)..]} · {Shape}";
}

/// <summary>
/// A clip's lanes over the clip settings they are kept in: each edit made to a copy of what
/// <c>read</c> gives, handed to <c>edit</c>, the lanes' picks kept in the timeline. What a model's
/// import settings and a clip file's Animation window edit a clip's events, sync markers and curves
/// with.
/// </summary>
public sealed class ClipLanes : IClipLanes
{
    private readonly Func<ClipSettings> _read;
    private readonly Action<ClipSettings> _edit;
    private readonly Func<IReadOnlyList<AnimationEventType>> _eventTypes;
    private readonly Func<IReadOnlyList<string>> _curveFields;
    private readonly Func<IReadOnlyList<CurveShape>> _curveShapes;

    /// <summary>
    /// What a clip as imported is called in the settings now - the name a rename not yet applied gave
    /// it - which its events, curves and sync markers are kept under; its own name where it is given
    /// nothing.
    /// </summary>
    public Func<string, string> SettingsName { get; init; } = name => name;

    /// <summary>The name the timeline's clip has in the settings now.</summary>
    private string Key(Abyss.Core.Scenes.ModelClip picked) => SettingsName(picked.Name);

    /// <summary>Lanes over the settings <paramref name="read"/> gives, changed by <paramref name="edit"/>.</summary>
    /// <param name="timeline">The clip picked and its playhead, which a clip is named in the settings by.</param>
    /// <param name="read">The settings as they are now.</param>
    /// <param name="edit">What takes settings changed.</param>
    /// <param name="eventTypes">The game's animation events.</param>
    /// <param name="curveFields">The fields a curve can write.</param>
    /// <param name="curveShapes">The blend shapes a curve can set; none where it is not given.</param>
    public ClipLanes(ClipTimeline timeline, Func<ClipSettings> read, Action<ClipSettings> edit, Func<IReadOnlyList<AnimationEventType>> eventTypes, Func<IReadOnlyList<string>> curveFields, Func<IReadOnlyList<CurveShape>>? curveShapes = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(eventTypes);
        ArgumentNullException.ThrowIfNull(curveFields);
        Timeline = timeline;
        _read = read;
        _edit = edit;
        _eventTypes = eventTypes;
        _curveFields = curveFields;
        _curveShapes = curveShapes ?? (static () => []);
    }

    /// <inheritdoc/>
    public ClipTimeline Timeline { get; }

    /// <inheritdoc/>
    public Func<IReadOnlyList<AnimationEventType>> EventTypes => _eventTypes;

    /// <inheritdoc/>
    public Func<IReadOnlyList<string>> CurveFields => _curveFields;

    /// <inheritdoc/>
    public Func<IReadOnlyList<CurveShape>> CurveShapes => _curveShapes;

    /// <summary>
    /// Puts a curve setting <paramref name="shape"/>'s weight on the picked clip, written on the node
    /// its path names, one key of nothing at the playhead, and picks it; the clip's curve already
    /// setting it there is picked instead.
    /// </summary>
    public void AddShapeCurve(CurveShape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        AddCurveOn(shape.Field, shape.Path);
    }

    /// <summary>The settings as they are now.</summary>
    private ClipSettings Clips => _read();

    /// <summary>The curves on a clip, by its name, as they are being edited.</summary>
    public IReadOnlyList<ClipCurve> CurvesOf(string clip) => Clips.CurvesOf(SettingsName(clip));

    /// <summary>
    /// Puts a curve writing <paramref name="field"/> on the picked clip, one key of nothing at the
    /// playhead, and picks it; the clip's curve already writing it is picked instead.
    /// </summary>
    /// <param name="field">The field: <c>Component.Field</c>.</param>
    public void AddCurve(string field) => AddCurveOn(field, string.Empty);

    /// <summary>
    /// Puts a curve writing <paramref name="field"/> on what <paramref name="path"/> names under the
    /// animator on the picked clip, one key of nothing at the playhead, and picks it; the clip's
    /// curve already writing it there is picked instead.
    /// </summary>
    private void AddCurveOn(string field, string path)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (Timeline.Clip is not { } clip)
        {
            return;
        }

        List<ClipCurve> curves = [.. Clips.CurvesOf(Key(clip))];
        int at = curves.FindIndex(curve => curve.Field == field && curve.Path == path);
        if (at < 0)
        {
            curves.Add(new ClipCurve(field, false, [new CurveKey(Timeline.Time, 0f)]) { Path = path });
            _edit(Clips.WithCurves(Key(clip), curves));

            // Found again where the clip put it: a clip file keeps its curves in the order they are listed.
            List<ClipCurve> now = [.. Clips.CurvesOf(Key(clip))];
            at = now.FindIndex(curve => curve.Field == field && curve.Path == path);
            if (at < 0)
            {
                return;
            }
        }

        Timeline.PickCurve(at, 0);
    }

    /// <summary>Takes one of the picked clip's curves off it, picking none.</summary>
    /// <param name="curve">Which.</param>
    public void RemoveCurve(int curve) =>
        EditCurves(curve, curves =>
        {
            curves.RemoveAt(curve);
            Timeline.PickCurve(null);
        });

    /// <summary>Makes one of the picked clip's curves smooth between its keys, or straight.</summary>
    /// <param name="curve">Which.</param>
    /// <param name="smooth">Whether it is smooth.</param>
    public void SetSmooth(int curve, bool smooth) =>
        EditCurves(curve, curves => curves[curve] = curves[curve] with { Smooth = smooth });

    /// <summary>
    /// Puts a key on one of the picked clip's curves at the playhead, with the curve's value there,
    /// and picks it; a key already there is picked instead.
    /// </summary>
    /// <param name="curve">Which.</param>
    public void AddKey(int curve) =>
        EditCurves(curve, curves =>
        {
            ClipCurve on = curves[curve];
            float time = Timeline.Time;
            int there = on.Keys.ToList().FindIndex(key => key.Time == time);
            if (there < 0)
            {
                var added = new CurveKey(time, on.Sample(time));
                List<CurveKey> keys = [.. on.Keys, added];
                keys.Sort((a, b) => a.Time.CompareTo(b.Time));
                curves[curve] = on with { Keys = keys };
                there = keys.IndexOf(added);
            }

            Timeline.PickCurve(curve, there);
        });

    /// <summary>Moves one key of one of the picked clip's curves, within the clip, keeping it picked where it lands, and going on and sloped as it was.</summary>
    /// <param name="curve">Which curve.</param>
    /// <param name="key">Which of its keys, in the order of their times.</param>
    /// <param name="time">Seconds from the clip's start.</param>
    /// <param name="value">Its value.</param>
    public void MoveKey(int curve, int key, float time, float value)
    {
        if (!float.IsFinite(time) || !float.IsFinite(value))
        {
            return;
        }

        EditCurves(curve, curves =>
        {
            ClipCurve on = curves[curve];
            if (key < 0 || key >= on.Keys.Count)
            {
                return;
            }

            CurveKey moved = on.Keys[key] with { Time = Math.Clamp(time, 0f, Timeline.Duration), Value = value };
            List<CurveKey> keys = [.. on.Keys];
            keys[key] = moved;
            keys.Sort((a, b) => a.Time.CompareTo(b.Time));
            curves[curve] = on with { Keys = keys };
            Timeline.PickCurve(curve, keys.IndexOf(moved));
        });
    }

    /// <summary>Takes one key off one of the picked clip's curves; its last key taken takes the curve off.</summary>
    /// <param name="curve">Which curve.</param>
    /// <param name="key">Which of its keys, in the order of their times.</param>
    public void RemoveKey(int curve, int key) =>
        EditCurves(curve, curves =>
        {
            ClipCurve on = curves[curve];
            if (key < 0 || key >= on.Keys.Count)
            {
                return;
            }

            if (on.Keys.Count == 1)
            {
                curves.RemoveAt(curve);
                Timeline.PickCurve(null);
                return;
            }

            curves[curve] = on with { Keys = [.. on.Keys.Where((_, at) => at != key)] };
            Timeline.PickCurve(curve);
        });

    /// <summary>Changes the picked clip's curves as <paramref name="change"/> does, for a curve that is one of them.</summary>
    private void EditCurves(int curve, Action<List<ClipCurve>> change)
    {
        if (Timeline.Clip is not { } clip)
        {
            return;
        }

        List<ClipCurve> curves = [.. Clips.CurvesOf(Key(clip))];
        if (curve < 0 || curve >= curves.Count)
        {
            return;
        }

        change(curves);
        _edit(Clips.WithCurves(Key(clip), curves));
    }

    /// <summary>The sync markers on a clip, by its name, in the order of their times, as they are being edited.</summary>
    public IReadOnlyList<ClipMarker> MarkersOf(string clip) => Clips.MarkersOf(SettingsName(clip));

    /// <summary>
    /// The names of the sync markers on any of the model's clips, as they are being edited, in the
    /// order of the names: what a marker is named from, so two clips' markers of a moment match.
    /// </summary>
    public IReadOnlyList<string> MarkerNames() =>
        [.. Clips.Markers.Values.SelectMany(on => on).Select(marker => marker.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Puts a sync marker named <paramref name="name"/> on the picked clip at its playhead, and picks
    /// it; a name of nothing but spaces puts none. Applied with the clip's other settings.
    /// </summary>
    /// <param name="name">What it is called, without the spaces around it.</param>
    public void AddMarker(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        name = name.Trim();
        if (Timeline.Clip is not { } clip || name.Length == 0)
        {
            return;
        }

        var placed = new ClipMarker(Timeline.Time, name);
        PlaceMarker(Key(clip), [.. Clips.MarkersOf(Key(clip)), placed], placed);
    }

    /// <summary>Moves one of the picked clip's sync markers to <paramref name="time"/>, within the clip, keeping it picked where it lands.</summary>
    /// <param name="index">Which, in the order of their times.</param>
    /// <param name="time">Seconds from the clip's start.</param>
    public void MoveMarker(int index, float time)
    {
        if (!float.IsFinite(time))
        {
            return;
        }

        ReplaceMarker(index, marker => marker with { Time = Math.Clamp(time, 0f, Timeline.Duration) });
    }

    /// <summary>Names one of the picked clip's sync markers again; a name of nothing but spaces leaves it as it was.</summary>
    /// <param name="index">Which, in the order of their times.</param>
    /// <param name="name">Its new name, without the spaces around it.</param>
    public void RenameMarker(int index, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        name = name.Trim();
        if (name.Length == 0)
        {
            return;
        }

        ReplaceMarker(index, marker => marker with { Name = name });
    }

    /// <summary>Takes one of the picked clip's sync markers off it, picking none.</summary>
    /// <param name="index">Which, in the order of their times.</param>
    public void RemoveMarker(int index)
    {
        if (Timeline.Clip is not { } clip || index < 0 || index >= Clips.MarkersOf(Key(clip)).Count)
        {
            return;
        }

        List<ClipMarker> markers = [.. Clips.MarkersOf(Key(clip))];
        markers.RemoveAt(index);
        _edit(Clips.WithMarkers(Key(clip), markers));
        Timeline.PickMarker(null);
    }

    /// <summary>One of the picked clip's sync markers changed as <paramref name="change"/> says, picked where it lands.</summary>
    private void ReplaceMarker(int index, Func<ClipMarker, ClipMarker> change)
    {
        if (Timeline.Clip is not { } clip || index < 0 || index >= Clips.MarkersOf(Key(clip)).Count)
        {
            return;
        }

        List<ClipMarker> markers = [.. Clips.MarkersOf(Key(clip))];
        markers[index] = change(markers[index]);
        PlaceMarker(Key(clip), markers, markers[index]);
    }

    /// <summary>A clip's sync markers as given, put in the order of their times, and <paramref name="picked"/> picked where it lands.</summary>
    private void PlaceMarker(string clip, List<ClipMarker> markers, ClipMarker picked)
    {
        _edit(Clips.WithMarkers(clip, markers));
        Timeline.PickMarker(Clips.MarkersOf(clip).ToList().IndexOf(picked));
    }

    /// <summary>The events on a clip, by its name, in the order of their times, as they are being edited.</summary>
    public IReadOnlyList<ClipEvent> EventsOf(string clip) => Clips.EventsOf(SettingsName(clip));

    /// <summary>
    /// Puts an event of <paramref name="type"/> on the picked clip at its playhead, its fields as its
    /// struct starts, and picks it. Applied with the clip's other settings.
    /// </summary>
    /// <param name="type">The name its struct is registered by.</param>
    public void AddEvent(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (Timeline.Clip is not { } clip)
        {
            return;
        }

        var placed = new ClipEvent(Timeline.Time, type, "{}");
        Place(Key(clip), [.. Clips.EventsOf(Key(clip)), placed], placed);
    }

    /// <summary>Moves one of the picked clip's events to <paramref name="time"/>, within the clip, keeping it picked.</summary>
    /// <param name="index">Which, in the order of their times.</param>
    /// <param name="time">Seconds from the clip's start.</param>
    public void MoveEvent(int index, float time)
    {
        if (Timeline.Clip is not { } clip || index < 0 || index >= Clips.EventsOf(Key(clip)).Count || !float.IsFinite(time))
        {
            return;
        }

        ClipEvent moved = Clips.EventsOf(Key(clip))[index] with { Time = Math.Clamp(time, 0f, clip.Duration) };
        ReplaceEvent(index, moved);
    }

    /// <summary>Takes one of the picked clip's events off it, picking none.</summary>
    /// <param name="index">Which, in the order of their times.</param>
    public void RemoveEvent(int index)
    {
        if (Timeline.Clip is not { } clip || index < 0 || index >= Clips.EventsOf(Key(clip)).Count)
        {
            return;
        }

        List<ClipEvent> events = [.. Clips.EventsOf(Key(clip))];
        events.RemoveAt(index);
        _edit(Clips.WithEvents(Key(clip), events));
        Timeline.PickEvent(null);
    }

    /// <summary>
    /// The picked event, its fields to edit, or null where none is picked: made again when another is
    /// picked or the settings are put back, and kept while its own fields are edited.
    /// </summary>
    public ClipEventViewModel? PickedEvent
    {
        get
        {
            if (Timeline.Clip is not { } clip || Timeline.PickedEvent is not int index || index >= Clips.EventsOf(Key(clip)).Count)
            {
                _eventEditor = null;
                return null;
            }

            ClipEvent placed = Clips.EventsOf(Key(clip))[index];
            if (_eventEditor is { } kept && _eventEditorOf == (Key(clip), index) && kept.Event == placed)
            {
                return kept;
            }

            AnimationEventType? type = _eventTypes().FirstOrDefault(known => known.Name == placed.Type);
            _eventEditorOf = (Key(clip), index);
            _eventEditor = new ClipEventViewModel(placed, type, changed => ReplaceEvent(index, changed));
            return _eventEditor;
        }
    }

    private ClipEventViewModel? _eventEditor;
    private (string Clip, int Index) _eventEditorOf;

    /// <summary>One of the picked clip's events as it is changed, picked where it lands in the order of their times.</summary>
    private void ReplaceEvent(int index, ClipEvent changed)
    {
        if (Timeline.Clip is not { } clip)
        {
            return;
        }

        List<ClipEvent> events = [.. Clips.EventsOf(Key(clip))];
        if (index < 0 || index >= events.Count)
        {
            return;
        }

        events[index] = changed;
        Place(Key(clip), events, changed);
    }

    /// <summary>A clip's events as given, put in the order of their times, and <paramref name="picked"/> picked where it lands, found by what it says: the clip may be read again from its file as it is written.</summary>
    private void Place(string clip, List<ClipEvent> events, ClipEvent picked)
    {
        _edit(Clips.WithEvents(clip, events));
        IReadOnlyList<ClipEvent> placed = Clips.EventsOf(clip);
        int at = -1;
        for (int i = 0; i < placed.Count; i++)
        {
            if (placed[i] == picked)
            {
                at = i;
                break;
            }
        }

        Timeline.PickEvent(at);
    }

}
