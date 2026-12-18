using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What a row of the Animation window's dopesheet stands for.</summary>
public enum SheetRowKind
{
    /// <summary>Every key of the clip, a diamond at each time anything is keyed.</summary>
    Summary,

    /// <summary>The sprite's frames.</summary>
    Sprite,

    /// <summary>The clip's events.</summary>
    Events,

    /// <summary>The clip's sync markers.</summary>
    Sync,

    /// <summary>What the Animator moves of one element, by its path: every curve on it.</summary>
    Element,

    /// <summary>A value of an element: a UI property's curves, or one field's.</summary>
    Property,

    /// <summary>One curve of a property of several: a color's part, a position's axis.</summary>
    Part,
}

/// <summary>What one thing a dopesheet picks is.</summary>
public enum MarkKind
{
    /// <summary>A curve's key.</summary>
    Key,

    /// <summary>A sprite's frame.</summary>
    Frame,

    /// <summary>An event.</summary>
    Event,

    /// <summary>A sync marker.</summary>
    Marker,

    /// <summary>A key of a track of orientations: a whole rotation.</summary>
    Orientation,
}

/// <summary>One thing on a clip's timeline as the dopesheet picks it: what it is, the curve or track a key is on (-1 for anything else), and its time.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Curve">The curve a key is on, or the track of orientations an orientation is on, by its place among the clip's; -1 for a frame, an event or a marker.</param>
/// <param name="Time">Its time, in seconds from the clip's start, as the file holds it.</param>
public readonly record struct SheetMark(MarkKind Kind, int Curve, float Time);

/// <summary>One diamond on a dopesheet row: everything of the row on one sample.</summary>
/// <param name="Sample">The sample it is on.</param>
/// <param name="Time">The time of the first of its marks, which it is drawn at.</param>
/// <param name="Marks">Everything of the row on that sample, in the order <see cref="AnimationSheet.MarksOf"/> lists them.</param>
/// <param name="Held">Whether every one of its marks is a key that holds its value to the next, <see cref="KeyEase.Constant"/>.</param>
public sealed record SheetDiamond(int Sample, float Time, IReadOnlyList<SheetMark> Marks, bool Held)
{
    /// <summary>Whether two say the same, mark for mark.</summary>
    public bool Equals(SheetDiamond? other) =>
        other is not null && Sample == other.Sample && Time == other.Time && Held == other.Held && Marks.SequenceEqual(other.Marks);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Sample, Time, Held, Marks.Count);
}

/// <summary>A row of the dopesheet: the names column's line and the lane beside it.</summary>
/// <param name="Kind">What it stands for.</param>
/// <param name="Key">What it is known by, kept across reads of the clip: <c>curve:3</c>, <c>el:Panel</c>.</param>
/// <param name="Label">What the names column calls it.</param>
/// <param name="Depth">How far in it is: an element 0, a property 1, a part 2.</param>
/// <param name="Curves">The curves its keys are of, by their places among the clip's; none for frames, events and markers.</param>
public sealed record SheetRow(SheetRowKind Kind, string Key, string Label, int Depth, IReadOnlyList<int> Curves)
{
    /// <summary>The element's path under the Animator: empty for the Animator itself.</summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>The UI property the row is, where it is one.</summary>
    public UiProperty? Property { get; init; }

    /// <summary>Whether rows fold under it.</summary>
    public bool Foldable { get; init; }

    /// <summary>Whether the rows under it are folded away.</summary>
    public bool Folded { get; init; }

    /// <summary>The tracks of orientations its keys are of too, by their places among the clip's: a turn keyed as whole rotations.</summary>
    public IReadOnlyList<int> Orientations { get; init; } = [];

    /// <summary>The angle of a track of orientations a part row shows, about X, Y or Z: 0, 1 or 2; -1 for any other row.</summary>
    public int Axis { get; init; } = -1;

    /// <summary>The turn in 3D the row keys, a transform's rotation or a game's, where it is one; null for any other row.</summary>
    public ClipTurn? Turn { get; init; }

    /// <summary>Whether it is one curve's, whose value can be keyed in its field.</summary>
    public bool IsCurve => Curves.Count == 1 && Kind is SheetRowKind.Property or SheetRowKind.Part;

    /// <summary>Whether it is one angle of a track of orientations, which its field shows at the playhead and a whole rotation is keyed by.</summary>
    public bool IsAngle => Orientations.Count == 1 && Axis >= 0 && Kind == SheetRowKind.Part;

    /// <summary>Whether it has anything to key: curves or orientations.</summary>
    public bool Keyable => Curves.Count > 0 || Orientations.Count > 0;

    /// <summary>Whether two say the same, curves and all.</summary>
    public bool Equals(SheetRow? other) =>
        other is not null && Kind == other.Kind && Key == other.Key && Label == other.Label && Depth == other.Depth
        && Curves.SequenceEqual(other.Curves) && Orientations.SequenceEqual(other.Orientations) && Axis == other.Axis
        && Path == other.Path && Property == other.Property && Foldable == other.Foldable && Folded == other.Folded
        && Equals(Turn, other.Turn);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Kind, Key, Folded);
}

/// <summary>What Copy took of a clip: each thing picked, by what it is on and how long after the first it is.</summary>
/// <param name="Items">What was copied.</param>
public sealed record SheetClipboard(IReadOnlyList<SheetCopied> Items);

/// <summary>
/// How a key's slopes are set: as its curve works them out, flat, set and kept one slope either side,
/// or set either side on its own.
/// </summary>
public enum KeyTangent
{
    /// <summary>Neither set: the slope between the keys either side (<see cref="ClipCurve.AutoSlope"/>).</summary>
    Auto,

    /// <summary>Both set to nothing, so the curve is level through the key.</summary>
    Flat,

    /// <summary>Set, one slope through the key: dragging one handle turns the other with it.</summary>
    Free,

    /// <summary>Set either side on its own: each handle dragged alone.</summary>
    Broken,
}

/// <summary>One thing copied off a clip, and how long after the first thing copied it was.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="After">Seconds after the first thing copied.</param>
public sealed record SheetCopied(MarkKind Kind, float After)
{
    /// <summary>A key's curve: what it writes on, the field, the unit of a length, and whether it is smooth; null for anything else.</summary>
    public ClipCurve? Curve { get; init; }

    /// <summary>A key: its value, how it goes on and its slopes; its time is where it is pasted.</summary>
    public CurveKey Key { get; init; }

    /// <summary>An orientation's track: what it turns and whether it is smooth; null for anything else.</summary>
    public ClipOrientation? Track { get; init; }

    /// <summary>An orientation: its rotation and how it goes on; its time is where it is pasted.</summary>
    public OrientationKey Turn { get; init; }

    /// <summary>A frame, an event or a marker, as it was.</summary>
    public ClipFrame? Frame { get; init; }

    /// <summary>An event, as it was.</summary>
    public ClipEvent? Event { get; init; }

    /// <summary>A marker, as it was.</summary>
    public ClipMarker? Marker { get; init; }
}

/// <summary>
/// The Animation window's dopesheet over a clip file: its rows - every key, the sprite's frames,
/// events, sync markers, then each element the clip animates, its properties and their parts - what
/// of the clip each row's diamonds are, and what picking, moving, copying, pasting and keying them
/// does to the clip. Times are kept as the file holds them and compared on the clip's samples.
/// </summary>
public static class AnimationSheet
{
    /// <summary>
    /// The rows of <paramref name="document"/>: every key first; the sprite's frames where
    /// <paramref name="sprite"/>; events and sync markers; then each element its curves write on, in
    /// the order the clip first names it - the Animator itself as <paramref name="animator"/> - each
    /// property of it a UI element's or a scene object's is a row and its parts under it, a turn keyed
    /// as orientations a Rotation row of its angles, a game's turn as one too, under its own name, a
    /// value of its material last, its parts under it, and any other field a row of its own.
    /// </summary>
    /// <param name="document">The clip.</param>
    /// <param name="animator">What the Animator's own entity is called.</param>
    /// <param name="sprite">Whether the sprite's frames have a row: the clip has frames, or the entity a sprite.</param>
    /// <param name="flipped">Rows folded otherwise than at first: an element is open and a property of parts folded until flipped.</param>
    /// <param name="turns">The game's turns, <c>Component.Field</c> (<see cref="ClipTurn"/>); none where not said.</param>
    public static IReadOnlyList<SheetRow> Rows(AnimationClipDocument document, string animator, bool sprite, IReadOnlySet<string> flipped, IReadOnlyList<string>? turns = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(animator);
        ArgumentNullException.ThrowIfNull(flipped);
        List<int> every = [.. Enumerable.Range(0, document.Curves.Count)];
        List<int> tracks = [.. Enumerable.Range(0, document.Orientations.Count)];
        List<SheetRow> rows = [new SheetRow(SheetRowKind.Summary, "summary", "Every key", 0, every) { Orientations = tracks }];
        if (sprite)
        {
            rows.Add(new SheetRow(SheetRowKind.Sprite, "sprite-lane", "Sprite.Image", 0, []));
        }

        rows.Add(new SheetRow(SheetRowKind.Events, "events-lane", "Events", 0, []));
        rows.Add(new SheetRow(SheetRowKind.Sync, "markers-lane", "Sync", 0, []));

        IEnumerable<string> paths = document.Curves.Select(curve => curve.Path).Concat(document.Orientations.Select(track => track.Path));
        foreach (string path in paths.Distinct(StringComparer.Ordinal))
        {
            List<int> on = [.. every.Where(at => document.Curves[at].Path == path)];
            List<int> tracked = [.. tracks.Where(at => document.Orientations[at].Path == path)];
            string element = $"el:{path}";
            bool folded = flipped.Contains(element);
            string label = path.Length == 0 ? animator : path[(path.LastIndexOf('/') + 1)..];
            rows.Add(new SheetRow(SheetRowKind.Element, element, label, 0, on) { Path = path, Orientations = tracked, Foldable = true, Folded = folded });
            if (folded)
            {
                continue;
            }

            // A turn's tracks of orientations, each a row its angles fold under.
            void Oriented(ClipTurn turn, UiProperty property)
            {
                foreach (int track in tracked.Where(at => turn.Keys(document.Orientations[at])))
                {
                    string key = $"orient:{track}";
                    bool shown = flipped.Contains(key);
                    rows.Add(new SheetRow(SheetRowKind.Property, key, property.Name, 1, []) { Path = path, Property = property, Orientations = [track], Foldable = true, Folded = !shown, Turn = turn });
                    if (shown)
                    {
                        rows.AddRange(Enumerable.Range(0, 3).Select(axis =>
                            new SheetRow(SheetRowKind.Part, $"orient:{track}:{axis}", Last(property.Fields[axis]), 2, []) { Path = path, Property = property, Orientations = [track], Axis = axis, Turn = turn }));
                    }
                }
            }

            HashSet<int> placed = [];
            foreach (UiProperty property in SceneAnimation.Grouped)
            {
                ClipTurn? turned = property == SceneAnimation.Rotation ? ClipTurn.Rotation : null;
                if (turned is not null)
                {
                    Oriented(turned, property);
                }

                List<int> parts = [.. property.Fields
                    .Select(field => on.FirstOrDefault(at => document.Curves[at].Field == field, -1))
                    .Where(at => at >= 0 && !placed.Contains(at))];
                if (parts.Count == 0)
                {
                    continue;
                }

                placed.UnionWith(parts);
                if (parts.Count == 1)
                {
                    rows.Add(new SheetRow(SheetRowKind.Property, $"curve:{parts[0]}", PartLabel(property, document.Curves[parts[0]].Field), 1, parts) { Path = path, Property = property, Turn = turned });
                    continue;
                }

                string key = $"prop:{path}:{property.Name}";
                bool open = flipped.Contains(key);
                rows.Add(new SheetRow(SheetRowKind.Property, key, property.Name, 1, parts) { Path = path, Property = property, Foldable = true, Folded = !open, Turn = turned });
                if (open)
                {
                    rows.AddRange(parts.Select(at => new SheetRow(SheetRowKind.Part, $"curve:{at}", Last(document.Curves[at].Field), 2, [at]) { Path = path, Property = property, Turn = turned }));
                }
            }

            // A game's turn as a transform's rotation is: its orientations, or its angles under its name.
            foreach (ClipTurn game in (turns ?? []).Select(ClipTurn.Of))
            {
                var property = new UiProperty(game.Name, string.Empty, game.Angles);
                Oriented(game, property);
                List<int> angles = [.. game.Angles
                    .Select(field => on.FirstOrDefault(at => document.Curves[at].Field == field && !placed.Contains(at), -1))
                    .Where(at => at >= 0)];
                if (angles.Count == 0)
                {
                    continue;
                }

                placed.UnionWith(angles);
                string key = $"prop:{path}:{game.Field}";
                bool open = flipped.Contains(key);
                rows.Add(new SheetRow(SheetRowKind.Property, key, game.Name, 1, angles) { Path = path, Property = property, Foldable = true, Folded = !open, Turn = game });
                if (open)
                {
                    rows.AddRange(angles.Select(at => new SheetRow(SheetRowKind.Part, $"curve:{at}", Last(document.Curves[at].Field), 2, [at]) { Path = path, Property = property, Turn = game }));
                }
            }

            // A material's values after the rest, as they are ranked (SceneAnimation.Rank): never a vector of a game's.
            List<int> materials = [.. on.Where(at => !placed.Contains(at) && MaterialAnimation.Split(document.Curves[at].Field) is not null)];
            placed.UnionWith(materials);

            // A game's vector by its name, its axes under it, as a place's are.
            List<int> left = [.. on.Where(at => !placed.Contains(at))];
            foreach ((string stem, IReadOnlyList<string> fields) in SceneAnimation.Vectors([.. left.Select(at => document.Curves[at].Field)]).Where(vector => vector.Fields.Count > 1))
            {
                List<int> parts = [.. fields.Select(field => left.First(at => document.Curves[at].Field == field))];
                placed.UnionWith(parts);
                var vector = new UiProperty(Last(stem), string.Empty, fields);
                string key = $"prop:{path}:{stem}";
                bool open = flipped.Contains(key);
                rows.Add(new SheetRow(SheetRowKind.Property, key, vector.Name, 1, parts) { Path = path, Property = vector, Foldable = true, Folded = !open });
                if (open)
                {
                    rows.AddRange(parts.Select(at => new SheetRow(SheetRowKind.Part, $"curve:{at}", Last(document.Curves[at].Field), 2, [at]) { Path = path, Property = vector }));
                }
            }

            // A blend shape's weight by the shape's name alone, under the node it is on.
            rows.AddRange(on.Where(at => !placed.Contains(at)).Select(at =>
                new SheetRow(SheetRowKind.Property, $"curve:{at}", BlendShapes.ShapeOf(document.Curves[at].Field) ?? document.Curves[at].Field, 1, [at]) { Path = path }));

            // A material's value by its name, Material Glow Color, its parts under it in their order: r before g.
            foreach (IGrouping<string, int> value in materials.GroupBy(at => MaterialAnimation.Split(document.Curves[at].Field)!.Value.Value, StringComparer.Ordinal))
            {
                List<int> parts = [.. value.OrderBy(at => MaterialAnimation.Split(document.Curves[at].Field)!.Value.Part ?? -1)];
                var property = new UiProperty(MaterialAnimation.Label(value.Key), MaterialAnimation.Component, [.. parts.Select(at => document.Curves[at].Field)]);
                if (parts.Count == 1)
                {
                    string field = document.Curves[parts[0]].Field;
                    string named = MaterialAnimation.Split(field)!.Value.Part is null ? property.Name : $"{property.Name} {Last(field)}";
                    rows.Add(new SheetRow(SheetRowKind.Property, $"curve:{parts[0]}", named, 1, parts) { Path = path, Property = property });
                    continue;
                }

                string key = $"prop:{path}:{MaterialAnimation.Component}.{value.Key}";
                bool open = flipped.Contains(key);
                rows.Add(new SheetRow(SheetRowKind.Property, key, property.Name, 1, parts) { Path = path, Property = property, Foldable = true, Folded = !open });
                if (open)
                {
                    rows.AddRange(parts.Select(at => new SheetRow(SheetRowKind.Part, $"curve:{at}", Last(document.Curves[at].Field), 2, [at]) { Path = path, Property = property }));
                }
            }
        }

        return rows;
    }

    /// <summary>What a row's diamonds are: its curves' keys and its orientations, the frames, events or markers, or, for every key, all of them.</summary>
    public static IReadOnlyList<SheetMark> MarksOf(AnimationClipDocument document, SheetRow row)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(row);
        IEnumerable<SheetMark> keys = row.Curves.Where(at => at < document.Curves.Count)
            .SelectMany(at => document.Curves[at].Keys.Select(key => new SheetMark(MarkKind.Key, at, key.Time)))
            .Concat(row.Orientations.Where(at => at < document.Orientations.Count)
                .SelectMany(at => document.Orientations[at].Keys.Select(key => new SheetMark(MarkKind.Orientation, at, key.Time))));
        IEnumerable<SheetMark> frames = document.Frames.Select(frame => new SheetMark(MarkKind.Frame, -1, frame.Time));
        IEnumerable<SheetMark> events = document.Events.Select(placed => new SheetMark(MarkKind.Event, -1, placed.Time));
        IEnumerable<SheetMark> markers = document.Markers.Select(marker => new SheetMark(MarkKind.Marker, -1, marker.Time));
        return row.Kind switch
        {
            SheetRowKind.Sprite => [.. frames],
            SheetRowKind.Events => [.. events],
            SheetRowKind.Sync => [.. markers],
            SheetRowKind.Summary => [.. keys.Concat(frames).Concat(events).Concat(markers)],
            _ => [.. keys],
        };
    }

    /// <summary>The times a row has diamonds at, a sample apart at least, in order: where several of its keys share a sample, the first.</summary>
    public static IReadOnlyList<float> TimesOf(AnimationClipDocument document, SheetRow row) => [.. DiamondsOf(document, row).Select(diamond => diamond.Time)];

    /// <summary>
    /// A row's diamonds, in the order of their samples: what <see cref="MarksOf"/> lists, gathered by
    /// the sample each is on, each key's ease read as its curve is walked.
    /// </summary>
    /// <remarks>One walk of the row's keys: a motion capture's copy has tens of thousands, and the dopesheet draws them every frame.</remarks>
    public static IReadOnlyList<SheetDiamond> DiamondsOf(AnimationClipDocument document, SheetRow row)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(row);
        float rate = document.Samples;
        var gathered = new Dictionary<int, (float Time, List<SheetMark> Marks, bool Held)>();
        void Gather(SheetMark mark, bool held)
        {
            int sample = Sample(mark.Time, rate);
            if (gathered.TryGetValue(sample, out (float Time, List<SheetMark> Marks, bool Held) there))
            {
                there.Marks.Add(mark);
                if (there.Held && !held)
                {
                    gathered[sample] = there with { Held = false };
                }
            }
            else
            {
                gathered[sample] = (mark.Time, [mark], held);
            }
        }

        if (row.Kind is not (SheetRowKind.Sprite or SheetRowKind.Events or SheetRowKind.Sync))
        {
            foreach (int at in row.Curves.Where(at => at < document.Curves.Count))
            {
                ClipCurve curve = document.Curves[at];
                foreach (CurveKey key in curve.Keys)
                {
                    Gather(new SheetMark(MarkKind.Key, at, key.Time), curve.EaseOf(key) == KeyEase.Constant);
                }
            }

            foreach (int at in row.Orientations.Where(at => at < document.Orientations.Count))
            {
                ClipOrientation track = document.Orientations[at];
                foreach (OrientationKey key in track.Keys)
                {
                    Gather(new SheetMark(MarkKind.Orientation, at, key.Time), track.EaseOf(key) == KeyEase.Constant);
                }
            }
        }

        if (row.Kind is SheetRowKind.Sprite or SheetRowKind.Summary)
        {
            foreach (ClipFrame frame in document.Frames)
            {
                Gather(new SheetMark(MarkKind.Frame, -1, frame.Time), false);
            }
        }

        if (row.Kind is SheetRowKind.Events or SheetRowKind.Summary)
        {
            foreach (ClipEvent placed in document.Events)
            {
                Gather(new SheetMark(MarkKind.Event, -1, placed.Time), false);
            }
        }

        if (row.Kind is SheetRowKind.Sync or SheetRowKind.Summary)
        {
            foreach (ClipMarker marker in document.Markers)
            {
                Gather(new SheetMark(MarkKind.Marker, -1, marker.Time), false);
            }
        }

        return [.. gathered.OrderBy(pair => pair.Key).Select(pair => new SheetDiamond(pair.Key, pair.Value.Time, pair.Value.Marks, pair.Value.Held))];
    }

    /// <summary>What of a row is at <paramref name="time"/>: everything it has on that sample.</summary>
    public static IReadOnlyList<SheetMark> At(AnimationClipDocument document, SheetRow row, float time)
    {
        ArgumentNullException.ThrowIfNull(document);
        int sample = Sample(time, document.Samples);
        return [.. MarksOf(document, row).Where(mark => Sample(mark.Time, document.Samples) == sample)];
    }

    /// <summary>What of a row is from one time to another, either way round, those times too.</summary>
    public static IReadOnlyList<SheetMark> Between(AnimationClipDocument document, SheetRow row, float from, float to)
    {
        ArgumentNullException.ThrowIfNull(document);
        (float low, float high) = (MathF.Min(from, to) - 1e-4f, MathF.Max(from, to) + 1e-4f);
        return [.. MarksOf(document, row).Where(mark => mark.Time >= low && mark.Time <= high)];
    }

    /// <summary>The sample a time is nearest, at <paramref name="rate"/> a second.</summary>
    public static int Sample(float time, float rate) => (int)MathF.Round(time * rate);

    /// <summary>How far <paramref name="marks"/> can go for a move of <paramref name="samples"/>: none before the clip's start.</summary>
    public static int Movable(IReadOnlyCollection<SheetMark> marks, int samples, float rate)
    {
        ArgumentNullException.ThrowIfNull(marks);
        return marks.Count == 0 ? 0 : Math.Max(samples, -marks.Min(mark => Sample(mark.Time, rate)));
    }

    /// <summary>Where a time lands moved along by <paramref name="samples"/>: on the sample it is nearest, so many on.</summary>
    public static float Moved(float time, int samples, float rate) => (Sample(time, rate) + samples) / rate;

    /// <summary>
    /// Moves <paramref name="marks"/> along by whole samples - what <see cref="Movable"/> allows - and
    /// a key's value by <paramref name="value"/>, or, where <paramref name="copy"/>, puts copies of
    /// them there and leaves them where they were. What they land on of the same curve, or a frame on
    /// the same sample, is replaced; events and markers are not. Returns the marks where they landed.
    /// </summary>
    public static IReadOnlyList<SheetMark> Move(AnimationClipDocument document, IReadOnlyCollection<SheetMark> marks, int samples, bool copy, float value = 0f)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(marks);
        float rate = document.Samples;
        samples = Movable(marks, samples, rate);
        List<SheetMark> landed = [];
        if (samples == 0 && value == 0f && !copy)
        {
            return [.. marks];
        }

        foreach (IGrouping<int, SheetMark> curve in marks.Where(mark => mark.Kind == MarkKind.Key && mark.Curve < document.Curves.Count).GroupBy(mark => mark.Curve))
        {
            ClipCurve held = document.Curves[curve.Key];
            HashSet<float> picked = [.. curve.Select(mark => mark.Time)];
            List<CurveKey> moved = [.. held.Keys.Where(key => picked.Contains(key.Time)).Select(key => key with { Time = Moved(key.Time, samples, rate), Value = key.Value + value })];
            HashSet<int> landing = [.. moved.Select(key => Sample(key.Time, rate))];
            List<CurveKey> kept = [.. held.Keys.Where(key => (copy || !picked.Contains(key.Time)) && !landing.Contains(Sample(key.Time, rate)))];
            document.Curves[curve.Key] = held with { Keys = [.. kept.Concat(moved).OrderBy(key => key.Time)] };
            landed.AddRange(moved.Select(key => new SheetMark(MarkKind.Key, curve.Key, key.Time)));
        }

        foreach (IGrouping<int, SheetMark> track in marks.Where(mark => mark.Kind == MarkKind.Orientation && mark.Curve >= 0 && mark.Curve < document.Orientations.Count).GroupBy(mark => mark.Curve))
        {
            ClipOrientation held = document.Orientations[track.Key];
            HashSet<float> picked = [.. track.Select(mark => mark.Time)];
            List<OrientationKey> moved = [.. held.Keys.Where(key => picked.Contains(key.Time)).Select(key => key with { Time = Moved(key.Time, samples, rate) })];
            HashSet<int> landing = [.. moved.Select(key => Sample(key.Time, rate))];
            List<OrientationKey> kept = [.. held.Keys.Where(key => (copy || !picked.Contains(key.Time)) && !landing.Contains(Sample(key.Time, rate)))];
            document.Orientations[track.Key] = held with { Keys = [.. kept.Concat(moved).OrderBy(key => key.Time)] };
            landed.AddRange(moved.Select(key => new SheetMark(MarkKind.Orientation, track.Key, key.Time)));
        }

        HashSet<float> frames = [.. marks.Where(mark => mark.Kind == MarkKind.Frame).Select(mark => mark.Time)];
        if (frames.Count > 0)
        {
            List<ClipFrame> moved = [.. document.Frames.Where(frame => frames.Contains(frame.Time)).Select(frame => frame with { Time = Moved(frame.Time, samples, rate) })];
            HashSet<int> landing = [.. moved.Select(frame => Sample(frame.Time, rate))];
            List<ClipFrame> kept = [.. document.Frames.Where(frame => (copy || !frames.Contains(frame.Time)) && !landing.Contains(Sample(frame.Time, rate)))];
            document.Frames.Clear();
            document.Frames.AddRange(kept.Concat(moved));
            landed.AddRange(moved.Select(frame => new SheetMark(MarkKind.Frame, -1, frame.Time)));
        }

        HashSet<float> events = [.. marks.Where(mark => mark.Kind == MarkKind.Event).Select(mark => mark.Time)];
        List<ClipEvent> movedEvents = [.. document.Events.Where(placed => events.Contains(placed.Time)).Select(placed => placed with { Time = Moved(placed.Time, samples, rate) })];
        if (!copy)
        {
            document.Events.RemoveAll(placed => events.Contains(placed.Time));
        }

        document.Events.AddRange(movedEvents);
        landed.AddRange(movedEvents.Select(placed => new SheetMark(MarkKind.Event, -1, placed.Time)));

        HashSet<float> markers = [.. marks.Where(mark => mark.Kind == MarkKind.Marker).Select(mark => mark.Time)];
        List<ClipMarker> movedMarkers = [.. document.Markers.Where(marker => markers.Contains(marker.Time)).Select(marker => marker with { Time = Moved(marker.Time, samples, rate) })];
        if (!copy)
        {
            document.Markers.RemoveAll(marker => markers.Contains(marker.Time));
        }

        document.Markers.AddRange(movedMarkers);
        landed.AddRange(movedMarkers.Select(marker => new SheetMark(MarkKind.Marker, -1, marker.Time)));
        document.Order();
        return landed;
    }

    /// <summary>
    /// What moving <paramref name="marks"/> along by <paramref name="samples"/> - as far as
    /// <see cref="Movable"/> lets them - would replace: the keys of their curves and the frames on the
    /// samples they land on, but those moving themselves; where <paramref name="copy"/>, what is left
    /// behind is replaced too.
    /// </summary>
    public static IReadOnlySet<SheetMark> Replaced(AnimationClipDocument document, IReadOnlyCollection<SheetMark> marks, int samples, bool copy)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(marks);
        float rate = document.Samples;
        samples = Movable(marks, samples, rate);
        if (samples == 0)
        {
            return new HashSet<SheetMark>();
        }

        HashSet<(MarkKind Kind, int Curve, int Sample)> landing =
            [.. marks.Where(mark => mark.Kind is MarkKind.Key or MarkKind.Orientation or MarkKind.Frame).Select(mark => (mark.Kind, mark.Curve, Sample(mark.Time, rate) + samples))];
        return Everything(document)
            .Where(mark => landing.Contains((mark.Kind, mark.Curve, Sample(mark.Time, rate))) && (copy || !marks.Contains(mark)))
            .ToHashSet();
    }

    /// <summary>Everything on the clip as the rows pick it: each curve's keys, each track's orientations, the frames, the events and the markers.</summary>
    public static IReadOnlyList<SheetMark> Everything(AnimationClipDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return MarksOf(document, new SheetRow(SheetRowKind.Summary, "summary", string.Empty, 0, [.. Enumerable.Range(0, document.Curves.Count)])
        {
            Orientations = [.. Enumerable.Range(0, document.Orientations.Count)],
        });
    }

    /// <summary>Takes <paramref name="marks"/> off the clip; a curve or a track left with no key goes with them.</summary>
    public static void Remove(AnimationClipDocument document, IReadOnlyCollection<SheetMark> marks)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(marks);
        HashSet<SheetMark> gone = [.. marks];
        for (int at = document.Curves.Count - 1; at >= 0; at--)
        {
            ClipCurve curve = document.Curves[at];
            List<CurveKey> kept = [.. curve.Keys.Where(key => !gone.Contains(new SheetMark(MarkKind.Key, at, key.Time)))];
            if (kept.Count == curve.Keys.Count)
            {
                continue;
            }

            if (kept.Count == 0)
            {
                document.Curves.RemoveAt(at);
            }
            else
            {
                document.Curves[at] = curve with { Keys = kept };
            }
        }

        for (int at = document.Orientations.Count - 1; at >= 0; at--)
        {
            ClipOrientation track = document.Orientations[at];
            List<OrientationKey> kept = [.. track.Keys.Where(key => !gone.Contains(new SheetMark(MarkKind.Orientation, at, key.Time)))];
            if (kept.Count == track.Keys.Count)
            {
                continue;
            }

            if (kept.Count == 0)
            {
                document.Orientations.RemoveAt(at);
            }
            else
            {
                document.Orientations[at] = track with { Keys = kept };
            }
        }

        document.Frames.RemoveAll(frame => gone.Contains(new SheetMark(MarkKind.Frame, -1, frame.Time)));
        document.Events.RemoveAll(placed => gone.Contains(new SheetMark(MarkKind.Event, -1, placed.Time)));
        document.Markers.RemoveAll(marker => gone.Contains(new SheetMark(MarkKind.Marker, -1, marker.Time)));
    }

    /// <summary>What Copy takes of <paramref name="marks"/>: each, by what it is on and how long after the first it is.</summary>
    public static SheetClipboard Copy(AnimationClipDocument document, IReadOnlyCollection<SheetMark> marks)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(marks);
        if (marks.Count == 0)
        {
            return new SheetClipboard([]);
        }

        float first = marks.Min(mark => mark.Time);
        List<SheetCopied> items = [];
        foreach (SheetMark mark in marks.Distinct().OrderBy(mark => mark.Time))
        {
            float after = mark.Time - first;
            switch (mark.Kind)
            {
                case MarkKind.Key when mark.Curve >= 0 && mark.Curve < document.Curves.Count:
                    ClipCurve curve = document.Curves[mark.Curve];
                    items.AddRange(curve.Keys.Where(key => key.Time == mark.Time)
                        .Select(key => new SheetCopied(MarkKind.Key, after) { Curve = curve with { Keys = [] }, Key = key }));
                    break;
                case MarkKind.Orientation when mark.Curve >= 0 && mark.Curve < document.Orientations.Count:
                    ClipOrientation track = document.Orientations[mark.Curve];
                    items.AddRange(track.Keys.Where(key => key.Time == mark.Time)
                        .Select(key => new SheetCopied(MarkKind.Orientation, after) { Track = track with { Keys = [] }, Turn = key }));
                    break;
                case MarkKind.Frame:
                    items.AddRange(document.Frames.Where(frame => frame.Time == mark.Time).Select(frame => new SheetCopied(MarkKind.Frame, after) { Frame = frame }));
                    break;
                case MarkKind.Event:
                    items.AddRange(document.Events.Where(placed => placed.Time == mark.Time).Select(placed => new SheetCopied(MarkKind.Event, after) { Event = placed }));
                    break;
                case MarkKind.Marker:
                    items.AddRange(document.Markers.Where(marker => marker.Time == mark.Time).Select(marker => new SheetCopied(MarkKind.Marker, after) { Marker = marker }));
                    break;
            }
        }

        return new SheetClipboard(items);
    }

    /// <summary>
    /// Puts what was copied onto the clip from <paramref name="at"/> on, each as far after it as it
    /// was after the first copied, on the sample it is nearest: a key onto the curve of its element
    /// and field, made where there is none, replacing a key on its sample; a frame replacing one on
    /// its sample. Returns what was put on, as marks.
    /// </summary>
    public static IReadOnlyList<SheetMark> Paste(AnimationClipDocument document, SheetClipboard clipboard, float at)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(clipboard);
        float rate = document.Samples;
        List<SheetMark> pasted = [];
        foreach (SheetCopied item in clipboard.Items)
        {
            float time = MathF.Max(0f, Sample(at + item.After, rate) / rate);
            switch (item.Kind)
            {
                case MarkKind.Key when item.Curve is { } shape:
                    int curve = document.Curves.FindIndex(each => each.Path == shape.Path && each.Field == shape.Field);
                    if (curve < 0)
                    {
                        document.Curves.Add(shape with { Keys = [item.Key with { Time = time }] });
                        curve = document.Curves.Count - 1;
                    }
                    else
                    {
                        document.Curves[curve] = WithKey(document.Curves[curve], item.Key with { Time = time }, rate);
                    }

                    pasted.Add(new SheetMark(MarkKind.Key, curve, time));
                    break;
                case MarkKind.Orientation when item.Track is { } turns:
                    int track = document.Orientations.FindIndex(each => each.Path == turns.Path && each.Field == turns.Field);
                    if (track < 0)
                    {
                        document.Orientations.Add(turns with { Keys = [item.Turn with { Time = time }] });
                        track = document.Orientations.Count - 1;
                    }
                    else
                    {
                        document.Orientations[track] = WithTurn(document.Orientations[track], item.Turn with { Time = time }, rate);
                    }

                    pasted.Add(new SheetMark(MarkKind.Orientation, track, time));
                    break;
                case MarkKind.Frame when item.Frame is { } frame:
                    document.Frames.RemoveAll(each => Sample(each.Time, rate) == Sample(time, rate));
                    document.Frames.Add(frame with { Time = time });
                    pasted.Add(new SheetMark(MarkKind.Frame, -1, time));
                    break;
                case MarkKind.Event when item.Event is { } placed:
                    document.Events.Add(placed with { Time = time });
                    pasted.Add(new SheetMark(MarkKind.Event, -1, time));
                    break;
                case MarkKind.Marker when item.Marker is { } marker:
                    document.Markers.Add(marker with { Time = time });
                    pasted.Add(new SheetMark(MarkKind.Marker, -1, time));
                    break;
            }
        }

        document.Order();
        return pasted;
    }

    /// <summary>
    /// Keys each of <paramref name="curves"/>, and each track of <paramref name="orientations"/>, at
    /// <paramref name="time"/>, on the sample it is nearest, at the value or the rotation it has there
    /// now, so its shape does not change. Returns the keys, as marks.
    /// </summary>
    public static IReadOnlyList<SheetMark> Key(AnimationClipDocument document, IEnumerable<int> curves, float time, IEnumerable<int>? orientations = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(curves);
        float rate = document.Samples;
        float at = MathF.Max(0f, Sample(time, rate) / rate);
        List<SheetMark> keyed = [];
        foreach (int curve in curves.Distinct().Where(curve => curve >= 0 && curve < document.Curves.Count))
        {
            document.Curves[curve] = WithKey(document.Curves[curve], at, document.Curves[curve].Sample(at), rate);
            keyed.Add(new SheetMark(MarkKind.Key, curve, at));
        }

        foreach (int track in (orientations ?? []).Distinct().Where(track => track >= 0 && track < document.Orientations.Count))
        {
            document.Orientations[track] = WithTurn(document.Orientations[track], at, document.Orientations[track].Sample(at), rate);
            keyed.Add(new SheetMark(MarkKind.Orientation, track, at));
        }

        return keyed;
    }

    /// <summary>
    /// <paramref name="track"/> with a key of <paramref name="rotation"/> at <paramref name="time"/>,
    /// replacing one on its sample, and going on as the key it replaces did.
    /// </summary>
    public static ClipOrientation WithTurn(ClipOrientation track, float time, Quaternion rotation, float rate)
    {
        ArgumentNullException.ThrowIfNull(track);
        int sample = Sample(time, rate);
        OrientationKey was = track.Keys.FirstOrDefault(key => Sample(key.Time, rate) == sample);
        return WithTurn(track, was with { Time = time, Rotation = rotation }, rate);
    }

    /// <summary><paramref name="track"/> with <paramref name="key"/> on it, replacing one on its sample.</summary>
    public static ClipOrientation WithTurn(ClipOrientation track, OrientationKey key, float rate)
    {
        ArgumentNullException.ThrowIfNull(track);
        int sample = Sample(key.Time, rate);
        return track with { Keys = [.. track.Keys.Where(each => Sample(each.Time, rate) != sample).Append(key).OrderBy(each => each.Time)] };
    }

    /// <summary>
    /// <paramref name="curve"/> with a key of <paramref name="value"/> at <paramref name="time"/>,
    /// replacing one on its sample: going on as <paramref name="ease"/> says, or, where that is null,
    /// as the key it replaces did, and at that key's slopes - a value changed keeps how a key goes on.
    /// </summary>
    public static ClipCurve WithKey(ClipCurve curve, float time, float value, float rate, KeyEase? ease = null)
    {
        ArgumentNullException.ThrowIfNull(curve);
        int sample = Sample(time, rate);
        CurveKey was = curve.Keys.FirstOrDefault(key => Sample(key.Time, rate) == sample);
        return WithKey(curve, was with { Time = time, Value = value, Ease = ease ?? was.Ease }, rate);
    }

    /// <summary><paramref name="curve"/> with <paramref name="key"/> on it, replacing one on its sample.</summary>
    public static ClipCurve WithKey(ClipCurve curve, CurveKey key, float rate)
    {
        ArgumentNullException.ThrowIfNull(curve);
        int sample = Sample(key.Time, rate);
        return curve with { Keys = [.. curve.Keys.Where(each => Sample(each.Time, rate) != sample).Append(key).OrderBy(each => each.Time)] };
    }

    /// <summary>How a key's slopes are set, by what it says of them.</summary>
    public static KeyTangent TangentOf(CurveKey key) => key switch
    {
        { Broken: true } => KeyTangent.Broken,
        { In: null, Out: null } => KeyTangent.Auto,
        { In: 0f, Out: 0f } => KeyTangent.Flat,
        _ => KeyTangent.Free,
    };

    /// <summary>How the keys among <paramref name="marks"/> have their slopes set, where they all have them alike; null where they differ, or none is a key.</summary>
    public static KeyTangent? TangentOf(AnimationClipDocument document, IEnumerable<SheetMark> marks)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(marks);
        // Each curve walked once for the times picked on it, as EaseOf does.
        var set = new HashSet<KeyTangent>();
        foreach (IGrouping<int, SheetMark> on in marks.Where(mark => mark.Kind == MarkKind.Key && mark.Curve >= 0 && mark.Curve < document.Curves.Count).GroupBy(mark => mark.Curve))
        {
            HashSet<float> times = [.. on.Select(mark => mark.Time)];
            set.UnionWith(document.Curves[on.Key].Keys.Where(key => times.Contains(key.Time)).Select(TangentOf));
            if (set.Count > 1)
            {
                return null;
            }
        }

        return set.Count == 1 ? set.First() : null;
    }

    /// <summary>
    /// Has the keys among <paramref name="marks"/> set their slopes as <paramref name="tangent"/>
    /// says. Free and Broken start from the slopes the keys have, so the curve keeps its shape: Free
    /// takes the slope a key leaves at for both sides, Broken each side's own.
    /// </summary>
    public static void SetTangent(AnimationClipDocument document, IReadOnlyCollection<SheetMark> marks, KeyTangent tangent)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(marks);
        foreach (IGrouping<int, SheetMark> curve in marks.Where(mark => mark.Kind == MarkKind.Key && mark.Curve >= 0 && mark.Curve < document.Curves.Count).GroupBy(mark => mark.Curve))
        {
            HashSet<float> picked = [.. curve.Select(mark => mark.Time)];
            ClipCurve held = document.Curves[curve.Key];
            document.Curves[curve.Key] = held with
            {
                Keys = [.. held.Keys.Select((key, at) =>
                {
                    if (!picked.Contains(key.Time))
                    {
                        return key;
                    }

                    (float slopeIn, float slopeOut) = held.SlopesOf(at);
                    return tangent switch
                    {
                        KeyTangent.Flat => key with { In = 0f, Out = 0f, Broken = false },
                        KeyTangent.Free => key with { In = slopeOut, Out = slopeOut, Broken = false },
                        KeyTangent.Broken => key with { In = slopeIn, Out = slopeOut, Broken = true },
                        _ => key with { In = null, Out = null, Broken = false },
                    };
                })],
            };
        }
    }

    /// <summary>
    /// Sets the slope key <paramref name="mark"/> comes in at, where <paramref name="coming"/>, or goes
    /// out at, in its value a second: a handle dragged. A key not Broken keeps one slope, set on both sides.
    /// </summary>
    public static void SetSlope(AnimationClipDocument document, SheetMark mark, bool coming, float slope)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (mark.Kind != MarkKind.Key || mark.Curve < 0 || mark.Curve >= document.Curves.Count || !float.IsFinite(slope))
        {
            return;
        }

        ClipCurve held = document.Curves[mark.Curve];
        document.Curves[mark.Curve] = held with
        {
            Keys = [.. held.Keys.Select(key => key.Time != mark.Time ? key
                : key.Broken ? (coming ? key with { In = slope } : key with { Out = slope })
                : key with { In = slope, Out = slope })],
        };
    }

    /// <summary>Has the keys among <paramref name="marks"/> go on as <paramref name="ease"/> says.</summary>
    public static void SetEase(AnimationClipDocument document, IReadOnlyCollection<SheetMark> marks, KeyEase ease)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(marks);
        foreach (IGrouping<int, SheetMark> curve in marks.Where(mark => mark.Kind == MarkKind.Key && mark.Curve >= 0 && mark.Curve < document.Curves.Count).GroupBy(mark => mark.Curve))
        {
            HashSet<float> picked = [.. curve.Select(mark => mark.Time)];
            ClipCurve held = document.Curves[curve.Key];
            document.Curves[curve.Key] = held with { Keys = [.. held.Keys.Select(key => picked.Contains(key.Time) ? key with { Ease = ease } : key)] };
        }

        foreach (IGrouping<int, SheetMark> track in marks.Where(mark => mark.Kind == MarkKind.Orientation && mark.Curve >= 0 && mark.Curve < document.Orientations.Count).GroupBy(mark => mark.Curve))
        {
            HashSet<float> picked = [.. track.Select(mark => mark.Time)];
            ClipOrientation held = document.Orientations[track.Key];
            document.Orientations[track.Key] = held with { Keys = [.. held.Keys.Select(key => picked.Contains(key.Time) ? key with { Ease = ease } : key)] };
        }
    }

    /// <summary>How the keys and orientations among <paramref name="marks"/> go on, as their curves and tracks have them, where they all go on alike; null where they differ, or none is a key.</summary>
    public static KeyEase? EaseOf(AnimationClipDocument document, IEnumerable<SheetMark> marks)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(marks);
        // Each curve walked once for the times picked on it: a whole motion capture's keys can be picked.
        var eases = new HashSet<KeyEase>();
        foreach (IGrouping<(MarkKind Kind, int Curve), SheetMark> on in marks.GroupBy(mark => (mark.Kind, mark.Curve)))
        {
            HashSet<float> times = [.. on.Select(mark => mark.Time)];
            switch (on.Key)
            {
                case (MarkKind.Key, int at) when at >= 0 && at < document.Curves.Count:
                    ClipCurve curve = document.Curves[at];
                    eases.UnionWith(curve.Keys.Where(key => times.Contains(key.Time)).Select(curve.EaseOf));
                    break;
                case (MarkKind.Orientation, int at) when at >= 0 && at < document.Orientations.Count:
                    ClipOrientation track = document.Orientations[at];
                    eases.UnionWith(track.Keys.Where(key => times.Contains(key.Time)).Select(track.EaseOf));
                    break;
            }

            if (eases.Count > 1)
            {
                return null;
            }
        }

        return eases.Count == 1 ? eases.First() : null;
    }

    /// <summary>What a part row is called: the last of its field's names, <c>r</c>, <c>x</c>; a property of one curve its own name.</summary>
    private static string PartLabel(UiProperty property, string field) => property.Fields.Count == 1 ? property.Name : $"{property.Name} {Last(field)}";

    private static string Last(string field) => field[(field.LastIndexOf('.') + 1)..];
}
