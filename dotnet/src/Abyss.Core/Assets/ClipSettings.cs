using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// How a model's clips are imported, beside how its meshes are: whether they are at all, which of
/// them loop, and the events, curves and sync markers on each. A setting of each clip, by its name,
/// as the model's inspector edits it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Kept in the model's sidecar</b>, in its <c>import</c> block: <c>"importAnimation": false</c> where
/// clips are left out; <c>"loop"</c>, the names that loop; <c>"events"</c>, <c>"curves"</c>, <c>"markers"</c>
/// and <c>"rootMotion"</c> by clip name; <c>"rootBone"</c>, the bone root motion is taken from; and
/// <c>"clips"</c>, the clips cut from the file's takes (<see cref="Cuts"/>). Nothing for the defaults
/// (every clip imported, played once, with nothing on it).
/// </para>
/// <para>
/// <b>Not part of <see cref="ImportSettings"/></b>, a struct of numbers, as lists of names cannot cross
/// that way: it crosses as the JSON <see cref="ToJson"/> writes, which the engine's import reads beside it.
/// </para>
/// </remarks>
/// <param name="Import">Whether its clips are imported. Its skins are either way: a skin is how its meshes are drawn.</param>
/// <param name="Looped">The names of the clips that loop, in order; every other plays once.</param>
public sealed record ClipSettings(bool Import, IReadOnlyList<string> Looped)
{
    /// <summary>Every clip imported, each to play once: what a model nobody configured has.</summary>
    public static ClipSettings Default { get; } = new(true, []);

    /// <summary>The events on each clip that has any, by its name, each list in the order of its times.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<ClipEvent>> Events { get; init; } =
        new Dictionary<string, IReadOnlyList<ClipEvent>>(StringComparer.Ordinal);

    /// <summary>The curves on each clip that has any, by its name.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<ClipCurve>> Curves { get; init; } =
        new Dictionary<string, IReadOnlyList<ClipCurve>>(StringComparer.Ordinal);

    /// <summary>The sync markers on each clip that has any, by its name, each list in the order of its times.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<ClipMarker>> Markers { get; init; } =
        new Dictionary<string, IReadOnlyList<ClipMarker>>(StringComparer.Ordinal);

    /// <summary>
    /// The model whose skeleton these clips are for, by its identity, where they are another's — an
    /// animation exported on its own beside its model — or none for the file's own: what the clips'
    /// picture plays them on, and whose bones the Inspector lists theirs against. The editor's alone,
    /// kept in the sidecar as <c>"skeleton"</c>: the import never reads it, and an animator plays a
    /// clip on whatever skeleton it is over, its bones found by their names.
    /// </summary>
    public AssetGuid Skeleton { get; init; }

    /// <summary>What each clip's root motion takes out of its root bone and gives its animator's entity, by its name: only clips that take something.</summary>
    public IReadOnlyDictionary<string, RootMotionParts> RootMotion { get; init; } =
        new Dictionary<string, RootMotionParts>(StringComparer.Ordinal);

    /// <summary>
    /// The bone a clip's root motion is taken from, by the names of the nodes from the model's root
    /// down to it; none for the skeleton's top bone, which the import finds.
    /// </summary>
    public IReadOnlyList<string> RootBone { get; init; } = [];

    /// <summary>
    /// The clips cut from the file's takes, in order: a take one of them names is cut into those that
    /// name it, each by its own name, and any other is a clip of its own, whole, by the take's name.
    /// None for a model whose clips are its takes as the file names them.
    /// </summary>
    public IReadOnlyList<ClipCut> Cuts { get; init; } = [];

    /// <summary>Whether these are the defaults.</summary>
    public bool SaysNothing => Import && Looped.Count == 0 && Events.Count == 0 && Curves.Count == 0 && Markers.Count == 0 && RootMotion.Count == 0 && RootBone.Count == 0 && Cuts.Count == 0 && !Skeleton.Known;

    /// <summary>
    /// These settings with a clip called <paramref name="name"/> instead: its cut, or for a take
    /// imported whole a cut of all of it, named so; and its loop, events, curves, sync markers and root
    /// motion with it. A whole take named back as its file names it needs no cut, and has none.
    /// </summary>
    /// <param name="clip">The clip, by its name now.</param>
    /// <param name="name">What it is to be called.</param>
    public ClipSettings WithName(string clip, string name)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(name);
        if (clip == name)
        {
            return this;
        }

        List<ClipCut> cuts = [.. Cuts];
        int at = cuts.FindIndex(cut => cut.Name == clip);
        if (at < 0)
        {
            cuts.Add(new ClipCut(name, clip, null, null));
        }
        else
        {
            cuts[at] = cuts[at] with { Name = name };
        }

        static IReadOnlyDictionary<string, T> Moved<T>(IReadOnlyDictionary<string, T> all, string from, string to)
        {
            var moved = new Dictionary<string, T>(all, StringComparer.Ordinal);
            if (moved.Remove(from, out T? value))
            {
                moved[to] = value;
            }

            return moved;
        }

        return (this with
        {
            Cuts = Plain(cuts),
            Looped = [.. Looped.Select(each => each == clip ? name : each).Order(StringComparer.Ordinal)],
            Events = Moved(Events, clip, name),
            Curves = Moved(Curves, clip, name),
            Markers = Moved(Markers, clip, name),
            RootMotion = Moved(RootMotion, clip, name),
        });
    }

    /// <summary>
    /// These settings with a clip cut as <paramref name="cut"/> says — its take, its start and its
    /// end — in place of <paramref name="clip"/>'s cut, or of the whole take it was; a clip added
    /// where <paramref name="clip"/> is null, after its take's whole clip where the take had no cut.
    /// </summary>
    /// <param name="clip">The clip, by its name now; null for a new one.</param>
    /// <param name="cut">How it is cut, and its name.</param>
    public ClipSettings WithCut(string? clip, ClipCut cut)
    {
        ArgumentNullException.ThrowIfNull(cut);
        List<ClipCut> cuts = [.. Cuts];
        int at = clip is null ? -1 : cuts.FindIndex(each => each.Name == clip);
        if (at >= 0)
        {
            cuts[at] = cut;
        }
        else
        {
            // A new clip of a take imported whole: the take's clip stays, whole, before it.
            if (clip is null && !cuts.Any(each => each.Take == cut.Take))
            {
                cuts.Add(new ClipCut(cut.Take, cut.Take, null, null));
            }

            cuts.Add(cut);
        }

        return this with { Cuts = Plain(cuts) };
    }

    /// <summary>These settings without a clip cut from a take, and with nothing of it left: its loop, events, curves, sync markers and root motion.</summary>
    /// <param name="clip">The clip, by its name.</param>
    public ClipSettings WithoutClip(string clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        var events = new Dictionary<string, IReadOnlyList<ClipEvent>>(Events, StringComparer.Ordinal);
        var curves = new Dictionary<string, IReadOnlyList<ClipCurve>>(Curves, StringComparer.Ordinal);
        var markers = new Dictionary<string, IReadOnlyList<ClipMarker>>(Markers, StringComparer.Ordinal);
        var root = new Dictionary<string, RootMotionParts>(RootMotion, StringComparer.Ordinal);
        events.Remove(clip);
        curves.Remove(clip);
        markers.Remove(clip);
        root.Remove(clip);
        return this with
        {
            Cuts = Plain([.. Cuts.Where(cut => cut.Name != clip)]),
            Looped = [.. Looped.Where(each => each != clip)],
            Events = events,
            Curves = curves,
            Markers = markers,
            RootMotion = root,
        };
    }

    /// <summary>
    /// Cuts with those that say nothing left out: a take's only cut that is all of it, by the take's
    /// own name, which is how the take comes in without it.
    /// </summary>
    private static ClipCut[] Plain(List<ClipCut> cuts) =>
        [.. cuts.Where(cut => !(cut.Name == cut.Take && cut.From is null && cut.To is null && cuts.Count(each => each.Take == cut.Take) == 1))];

    /// <summary>What a clip's root motion takes out of it, by its name; nothing for a clip that keeps its root bone's motion.</summary>
    public RootMotionParts RootMotionOf(string clip) =>
        RootMotion.TryGetValue(clip, out RootMotionParts parts) ? parts : default;

    /// <summary>These settings with a clip's root motion as given; nothing takes the clip's away.</summary>
    /// <param name="clip">The clip, by its name.</param>
    /// <param name="parts">What its root motion takes out of its root bone.</param>
    public ClipSettings WithRootMotion(string clip, RootMotionParts parts)
    {
        ArgumentNullException.ThrowIfNull(clip);
        var all = new Dictionary<string, RootMotionParts>(RootMotion, StringComparer.Ordinal);
        if (parts.Any)
        {
            all[clip] = parts;
        }
        else
        {
            all.Remove(clip);
        }

        return this with { RootMotion = all };
    }

    /// <summary>The sync markers on a clip, by its name, in the order of their times; none for a clip with none.</summary>
    public IReadOnlyList<ClipMarker> MarkersOf(string clip) =>
        Markers.TryGetValue(clip, out IReadOnlyList<ClipMarker>? on) ? on : [];

    /// <summary>These settings with a clip's sync markers as given, put in the order of their times; none takes the clip's away.</summary>
    /// <param name="clip">The clip, by its name.</param>
    /// <param name="markers">Its markers.</param>
    public ClipSettings WithMarkers(string clip, IEnumerable<ClipMarker> markers)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(markers);
        var all = new Dictionary<string, IReadOnlyList<ClipMarker>>(Markers, StringComparer.Ordinal);
        ClipMarker[] ordered = [.. markers.OrderBy(marker => marker.Time)];
        if (ordered.Length == 0)
        {
            all.Remove(clip);
        }
        else
        {
            all[clip] = ordered;
        }

        return this with { Markers = all };
    }

    /// <summary>
    /// A clip's curves in the order an editor lists them, as a clip file keeps its own
    /// (<see cref="AnimationClipDocument.Ordered"/>): by path, then a game's fields before blend shapes'
    /// weights, then by name — what a model's clip's curves can write.
    /// </summary>
    private static IEnumerable<ClipCurve> Listed(IEnumerable<ClipCurve> curves) =>
        AnimationClipDocument.Ordered(curves, field => BlendShapes.ShapeOf(field) is null ? 0 : 1);

    /// <summary>The curves on a clip, by its name; none for a clip with none.</summary>
    public IReadOnlyList<ClipCurve> CurvesOf(string clip) =>
        Curves.TryGetValue(clip, out IReadOnlyList<ClipCurve>? on) ? on : [];

    /// <summary>These settings with a clip's curves as given; none takes the clip's away.</summary>
    /// <param name="clip">The clip, by its name.</param>
    /// <param name="curves">Its curves, each with its keys in the order of their times.</param>
    public ClipSettings WithCurves(string clip, IEnumerable<ClipCurve> curves)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(curves);
        var all = new Dictionary<string, IReadOnlyList<ClipCurve>>(Curves, StringComparer.Ordinal);
        ClipCurve[] kept = [.. Listed(curves.Select(curve => curve with { Keys = [.. curve.Keys.OrderBy(key => key.Time)] }))];
        if (kept.Length == 0)
        {
            all.Remove(clip);
        }
        else
        {
            all[clip] = kept;
        }

        return this with { Curves = all };
    }

    /// <summary>The events on a clip, by its name, in the order of their times; none for a clip with none.</summary>
    public IReadOnlyList<ClipEvent> EventsOf(string clip) =>
        Events.TryGetValue(clip, out IReadOnlyList<ClipEvent>? on) ? on : [];

    /// <summary>These settings with a clip's events as given, put in the order of their times; none takes the clip's away.</summary>
    /// <param name="clip">The clip, by its name.</param>
    /// <param name="events">Its events.</param>
    public ClipSettings WithEvents(string clip, IEnumerable<ClipEvent> events)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(events);
        var all = new Dictionary<string, IReadOnlyList<ClipEvent>>(Events, StringComparer.Ordinal);
        ClipEvent[] ordered = [.. events.OrderBy(placed => placed.Time)];
        if (ordered.Length == 0)
        {
            all.Remove(clip);
        }
        else
        {
            all[clip] = ordered;
        }

        return this with { Events = all };
    }

    /// <summary>Whether a clip loops, by its name.</summary>
    public bool Loops(string clip) => Looped.Contains(clip, StringComparer.Ordinal);

    /// <summary>These settings with a clip looping, or not.</summary>
    /// <param name="clip">The clip, by its name.</param>
    /// <param name="loops">Whether it loops.</param>
    public ClipSettings WithLoop(string clip, bool loops)
    {
        ArgumentNullException.ThrowIfNull(clip);
        List<string> looped = [.. Looped.Where(name => name != clip)];
        if (loops)
        {
            looped.Add(clip);
        }

        return this with { Looped = [.. looped.Order(StringComparer.Ordinal)] };
    }

    /// <summary>What the engine's import reads: null for the defaults. The skeleton is the editor's, and left out.</summary>
    public string? ToJson()
    {
        if ((this with { Skeleton = AssetGuid.None }).SaysNothing)
        {
            return null;
        }

        return JsonFiles.Text(writer =>
        {
            writer.WriteStartObject();
            if (!Import)
            {
                writer.WriteBoolean("import", false);
            }

            if (Looped.Count > 0)
            {
                writer.WriteStartArray("loop");
                foreach (string name in Looped)
                {
                    writer.WriteStringValue(name);
                }

                writer.WriteEndArray();
            }

            WriteEvents(writer);
            WriteCurves(writer);
            WriteMarkers(writer);
            WriteRootMotion(writer);
            WriteCuts(writer);
            writer.WriteEndObject();
        });
    }

    /// <summary>
    /// Writes <c>"clips"</c>, each cut in order as its <c>name</c>, its <c>take</c>, and its
    /// <c>from</c> and <c>to</c> in seconds where it has them; nothing where there are none.
    /// </summary>
    internal void WriteCuts(Utf8JsonWriter writer)
    {
        if (Cuts.Count == 0)
        {
            return;
        }

        writer.WriteStartArray("clips");
        foreach (ClipCut cut in Cuts)
        {
            writer.WriteStartObject();
            writer.WriteString("name", cut.Name);
            writer.WriteString("take", cut.Take);
            if (cut.From is { } from)
            {
                writer.WriteNumber("from", from);
            }

            if (cut.To is { } to)
            {
                writer.WriteNumber("to", to);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>
    /// The cuts <see cref="WriteCuts"/> wrote in <paramref name="import"/>; one that is not a name, a
    /// take and times of zero or more is left out, said in <paramref name="notes"/>.
    /// </summary>
    internal ClipSettings ReadCuts(JsonElement import, string relative, List<string> notes)
    {
        if (!import.TryGetProperty("clips", out JsonElement listed))
        {
            return this;
        }

        if (listed.ValueKind != JsonValueKind.Array)
        {
            notes.Add($"'{relative}' lists its clips as {listed.GetRawText()}, which is not a list");
            return this;
        }

        var cuts = new List<ClipCut>();
        foreach (JsonElement written in listed.EnumerateArray())
        {
            static float? Time(JsonElement cut, string name, ref bool whole)
            {
                if (!cut.TryGetProperty(name, out JsonElement time) || time.ValueKind == JsonValueKind.Null)
                {
                    return null;
                }

                if (time.ValueKind == JsonValueKind.Number && time.GetSingle() is var at && float.IsFinite(at) && at >= 0f)
                {
                    return at;
                }

                whole = false;
                return null;
            }

            bool whole = written.ValueKind == JsonValueKind.Object
                && written.TryGetProperty("name", out JsonElement name) && name.GetString() is { Length: > 0 }
                && written.TryGetProperty("take", out JsonElement take) && take.GetString() is { Length: > 0 };
            float? from = whole ? Time(written, "from", ref whole) : null;
            float? to = whole ? Time(written, "to", ref whole) : null;
            if (!whole)
            {
                notes.Add($"'{relative}' lists a clip that is not a name, a take and times: {written.GetRawText()}");
                continue;
            }

            cuts.Add(new ClipCut(written.GetProperty("name").GetString()!, written.GetProperty("take").GetString()!, from, to));
        }

        return this with { Cuts = cuts };
    }

    /// <summary>
    /// Writes <c>"events"</c>, each clip's by its name in the order of the names — each event its
    /// <c>time</c>, its <c>type</c> and its <c>fields</c> — or nothing where there are none.
    /// </summary>
    internal void WriteEvents(Utf8JsonWriter writer)
    {
        if (Events.Count == 0)
        {
            return;
        }

        writer.WriteStartObject("events");
        foreach ((string clip, IReadOnlyList<ClipEvent> events) in Events.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            writer.WriteStartArray(clip);
            foreach (ClipEvent placed in events)
            {
                writer.WriteStartObject();
                writer.WriteNumber("time", placed.Time);
                writer.WriteString("type", placed.Type);
                writer.WritePropertyName("fields");
                using (JsonDocument fields = JsonDocument.Parse(placed.Fields))
                {
                    fields.RootElement.WriteTo(writer);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes <c>"curves"</c>, each clip's by its name in the order of the names, or nothing where there are none.</summary>
    internal void WriteCurves(Utf8JsonWriter writer)
    {
        if (Curves.Count == 0)
        {
            return;
        }

        writer.WriteStartObject("curves");
        foreach ((string clip, IReadOnlyList<ClipCurve> curves) in Curves.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            writer.WriteStartArray(clip);
            foreach (ClipCurve curve in curves)
            {
                curve.Write(writer);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes <c>"markers"</c>, each clip's by its name in the order of the names, or nothing where there are none.</summary>
    internal void WriteMarkers(Utf8JsonWriter writer)
    {
        if (Markers.Count == 0)
        {
            return;
        }

        writer.WriteStartObject("markers");
        foreach ((string clip, IReadOnlyList<ClipMarker> markers) in Markers.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            writer.WriteStartArray(clip);
            foreach (ClipMarker marker in markers)
            {
                marker.Write(writer);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// Writes <c>"rootBone"</c>, where one is named, and <c>"rootMotion"</c>, each clip's parts by its
    /// name in the order of the names, only those on; nothing where there are none.
    /// </summary>
    internal void WriteRootMotion(Utf8JsonWriter writer)
    {
        if (RootBone.Count > 0)
        {
            writer.WriteStartArray("rootBone");
            foreach (string name in RootBone)
            {
                writer.WriteStringValue(name);
            }

            writer.WriteEndArray();
        }

        if (RootMotion.Count == 0)
        {
            return;
        }

        writer.WriteStartObject("rootMotion");
        foreach ((string clip, RootMotionParts parts) in RootMotion.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            writer.WriteStartObject(clip);
            if (parts.Moves)
            {
                writer.WriteBoolean("moves", true);
            }

            if (parts.Turns)
            {
                writer.WriteBoolean("turns", true);
            }

            if (parts.Height)
            {
                writer.WriteBoolean("height", true);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// These settings with the root bone and each clip's root motion out of what
    /// <see cref="WriteRootMotion"/> wrote in <paramref name="import"/>; what is not a path of names, or
    /// parts each true or false, is left out, said in <paramref name="notes"/>.
    /// </summary>
    internal ClipSettings ReadRootMotion(JsonElement import, string relative, List<string> notes)
    {
        ClipSettings read = this;
        if (import.TryGetProperty("rootBone", out JsonElement bone))
        {
            if (bone.ValueKind == JsonValueKind.Array && bone.EnumerateArray().All(name => name.ValueKind == JsonValueKind.String))
            {
                read = read with { RootBone = [.. bone.EnumerateArray().Select(name => name.GetString()!)] };
            }
            else
            {
                notes.Add($"'{relative}' names its root bone as {bone.GetRawText()}, which is not a path of names");
            }
        }

        if (!import.TryGetProperty("rootMotion", out JsonElement clips))
        {
            return read;
        }

        if (clips.ValueKind != JsonValueKind.Object)
        {
            notes.Add($"'{relative}' keeps its clips' root motion as {clips.GetRawText()}, which is not an object of them by clip");
            return read;
        }

        foreach (JsonProperty clip in clips.EnumerateObject())
        {
            bool whole = clip.Value.ValueKind == JsonValueKind.Object
                && clip.Value.EnumerateObject().All(part => part.Value.ValueKind is JsonValueKind.True or JsonValueKind.False);
            if (!whole)
            {
                notes.Add($"'{relative}' says {clip.Name}'s root motion as {clip.Value.GetRawText()}, which is not its parts, each true or false");
                continue;
            }

            bool Part(string name) => clip.Value.TryGetProperty(name, out JsonElement on) && on.ValueKind == JsonValueKind.True;
            read = read.WithRootMotion(clip.Name, new RootMotionParts(Part("moves"), Part("turns"), Part("height")));
        }

        return read;
    }

    /// <summary>
    /// Each clip's sync markers out of what <see cref="WriteMarkers"/> wrote, in the order of their
    /// times; one that is not a time of zero or more and a name is left out, said in
    /// <paramref name="notes"/>.
    /// </summary>
    internal static Dictionary<string, IReadOnlyList<ClipMarker>> ReadMarkers(JsonElement markers, string relative, List<string> notes)
    {
        var read = new Dictionary<string, IReadOnlyList<ClipMarker>>(StringComparer.Ordinal);
        if (markers.ValueKind != JsonValueKind.Object)
        {
            notes.Add($"'{relative}' keeps its clips' sync markers as {markers.GetRawText()}, which is not an object of them by clip");
            return read;
        }

        foreach (JsonProperty clip in markers.EnumerateObject())
        {
            if (clip.Value.ValueKind != JsonValueKind.Array)
            {
                notes.Add($"'{relative}' lists {clip.Name}'s sync markers as {clip.Value.GetRawText()}, which is not a list");
                continue;
            }

            var on = new List<ClipMarker>();
            foreach (JsonElement written in clip.Value.EnumerateArray())
            {
                if (ClipMarker.Read(written) is { } marker)
                {
                    on.Add(marker);
                }
                else
                {
                    notes.Add($"'{relative}' has a sync marker on {clip.Name} that is not a time and a name: {written.GetRawText()}");
                }
            }

            if (on.Count > 0)
            {
                read[clip.Name] = [.. on.OrderBy(marker => marker.Time)];
            }
        }

        return read;
    }

    /// <summary>
    /// Each clip's curves out of what <see cref="WriteCurves"/> wrote; one that is not a field and
    /// keys of times and values is left out, said in <paramref name="notes"/>.
    /// </summary>
    internal static Dictionary<string, IReadOnlyList<ClipCurve>> ReadCurves(JsonElement curves, string relative, List<string> notes)
    {
        var read = new Dictionary<string, IReadOnlyList<ClipCurve>>(StringComparer.Ordinal);
        if (curves.ValueKind != JsonValueKind.Object)
        {
            notes.Add($"'{relative}' keeps its clips' curves as {curves.GetRawText()}, which is not an object of them by clip");
            return read;
        }

        foreach (JsonProperty clip in curves.EnumerateObject())
        {
            if (clip.Value.ValueKind != JsonValueKind.Array)
            {
                notes.Add($"'{relative}' lists {clip.Name}'s curves as {clip.Value.GetRawText()}, which is not a list");
                continue;
            }

            var on = new List<ClipCurve>();
            foreach (JsonElement written in clip.Value.EnumerateArray())
            {
                if (ClipCurve.Read(written) is { } curve)
                {
                    on.Add(curve);
                }
                else
                {
                    notes.Add($"'{relative}' has a curve on {clip.Name} that is not a field and keys of times and values: {written.GetRawText()}");
                }
            }

            if (on.Count > 0)
            {
                read[clip.Name] = [.. Listed(on)];
            }
        }

        return read;
    }

    /// <summary>
    /// Each clip's events out of what <see cref="WriteEvents"/> wrote, in the order of their times; an
    /// event that is not a time of zero or more, a type and fields is left out, said in
    /// <paramref name="notes"/>.
    /// </summary>
    internal static Dictionary<string, IReadOnlyList<ClipEvent>> ReadEvents(JsonElement events, string relative, List<string> notes)
    {
        var read = new Dictionary<string, IReadOnlyList<ClipEvent>>(StringComparer.Ordinal);
        if (events.ValueKind != JsonValueKind.Object)
        {
            notes.Add($"'{relative}' keeps its clips' events as {events.GetRawText()}, which is not an object of them by clip");
            return read;
        }

        foreach (JsonProperty clip in events.EnumerateObject())
        {
            if (clip.Value.ValueKind != JsonValueKind.Array)
            {
                notes.Add($"'{relative}' lists {clip.Name}'s events as {clip.Value.GetRawText()}, which is not a list");
                continue;
            }

            var on = new List<ClipEvent>();
            foreach (JsonElement placed in clip.Value.EnumerateArray())
            {
                bool whole = placed.ValueKind == JsonValueKind.Object
                    && placed.TryGetProperty("time", out JsonElement time) && time.ValueKind == JsonValueKind.Number && time.GetSingle() is var at && float.IsFinite(at) && at >= 0f
                    && placed.TryGetProperty("type", out JsonElement type) && type.GetString() is { Length: > 0 }
                    && (!placed.TryGetProperty("fields", out JsonElement fields) || fields.ValueKind == JsonValueKind.Object);
                if (!whole)
                {
                    notes.Add($"'{relative}' has an event on {clip.Name} that is not a time, a type and fields: {placed.GetRawText()}");
                    continue;
                }

                on.Add(ClipEvent.Read(placed));
            }

            if (on.Count > 0)
            {
                read[clip.Name] = [.. on.OrderBy(placed => placed.Time)];
            }
        }

        return read;
    }

    /// <summary>Whether two say the same, lists and events and all.</summary>
    public bool Equals(ClipSettings? other) =>
        other is not null
        && Import == other.Import
        && Looped.SequenceEqual(other.Looped, StringComparer.Ordinal)
        && Events.Count == other.Events.Count
        && Events.All(pair => other.Events.TryGetValue(pair.Key, out IReadOnlyList<ClipEvent>? theirs) && pair.Value.SequenceEqual(theirs))
        && Curves.Count == other.Curves.Count
        && Curves.All(pair => other.Curves.TryGetValue(pair.Key, out IReadOnlyList<ClipCurve>? theirs) && pair.Value.SequenceEqual(theirs))
        && Markers.Count == other.Markers.Count
        && Markers.All(pair => other.Markers.TryGetValue(pair.Key, out IReadOnlyList<ClipMarker>? theirs) && pair.Value.SequenceEqual(theirs))
        && RootMotion.Count == other.RootMotion.Count
        && RootMotion.All(pair => other.RootMotion.TryGetValue(pair.Key, out RootMotionParts theirs) && pair.Value == theirs)
        && RootBone.SequenceEqual(other.RootBone, StringComparer.Ordinal)
        && Cuts.SequenceEqual(other.Cuts)
        && Skeleton == other.Skeleton;

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Import);
        foreach (string name in Looped)
        {
            hash.Add(name, StringComparer.Ordinal);
        }

        hash.Add(Events.Count);
        hash.Add(Curves.Count);
        hash.Add(Markers.Count);
        hash.Add(RootMotion.Count);
        hash.Add(RootBone.Count);
        hash.Add(Cuts.Count);
        hash.Add(Skeleton);
        return hash.ToHashCode();
    }
}

/// <summary>
/// A clip cut from one of a model's takes — the animations its file holds — by its name, the take,
/// and where in the take it starts and ends.
/// </summary>
/// <param name="Name">What the clip is called: what code and a controller's state name it by.</param>
/// <param name="Take">The take it is cut from, by the name the file gives it.</param>
/// <param name="From">Where in the take it starts, in seconds; null for the take's start.</param>
/// <param name="To">Where in the take it ends, in seconds; null for the take's end.</param>
public sealed record ClipCut(string Name, string Take, float? From, float? To);

/// <summary>
/// What a clip's root motion takes out of its root bone and gives its animator's entity; each part
/// off stays in the clip, on the bone.
/// </summary>
/// <param name="Moves">Its travel along the ground.</param>
/// <param name="Turns">Its turning about the up axis.</param>
/// <param name="Height">Its rising and falling.</param>
public readonly record struct RootMotionParts(bool Moves, bool Turns, bool Height)
{
    /// <summary>Whether it takes anything out.</summary>
    public bool Any => Moves || Turns || Height;
}
