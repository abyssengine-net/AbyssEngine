using System.Globalization;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A clip as a file of its own: an <c>.anim</c> in a game's assets holding one clip, with a sprite's
/// frames and the events, curves and sync markers a model's clip has.
/// </summary>
/// <remarks>
/// <para>
/// It plays like a model's clip: loaded by path with <see cref="World.LoadClip(string)"/>, played on an
/// animator, named by a controller's state. During play its frames are written into the animator's own
/// sprite (the image and its slice), each shown until the next, the last for one sample. It is JSON:
/// </para>
/// <code>
/// {
///   "abyssClip": 1,
///   "samples": 12,
///   "loop": true,
///   "frames": [
///     { "time": 0, "image": "sprites/coin.png", "guid": "bd0682ba36624411a3b60ffee2585e2a", "slice": "e1f027e90c274848" },
///     { "time": 0.083333336, "image": "sprites/coin.png", "guid": "bd0682ba36624411a3b60ffee2585e2a", "slice": "11ee6444f37c5ed7" }
///   ],
///   "events": [ { "time": 0.5, "type": "Footstep", "fields": {} } ],
///   "curves": [
///     {
///       "field": "Footing.Plant",
///       "smooth": true,
///       "keys": [
///         { "time": 0, "value": 0, "out": 0 },
///         { "time": 0.5, "value": 1, "ease": "constant" }
///       ]
///     }
///   ],
///   "orientations": [
///     {
///       "path": "Head",
///       "keys": [
///         { "time": 0, "rotation": [0, 0, 0, 1] },
///         { "time": 0.5, "rotation": [0, 0.7071068, 0, 0.7071068], "ease": "constant" }
///       ]
///     }
///   ],
///   "markers": [ { "time": 0, "name": "LeftDown" } ],
///   "root": {
///     "keys": [
///       { "time": 0, "move": [0, 0, 0], "turn": 0 },
///       { "time": 0.5, "move": [0, 0, 0.7], "turn": 0 }
///     ]
///   }
/// }
/// </code>
/// <para>
/// A frame names its image by path and, under <c>guid</c>, by identity, so a moved or renamed image is
/// still found; for an image cut into slices, it names the slice by identity.
/// </para>
/// <para>
/// A curve key has a <c>time</c> and a <c>value</c>, and optionally how it continues to the next key
/// (<c>ease</c>: <c>smooth</c>, <c>linear</c> or <c>constant</c>) and its <c>in</c> and <c>out</c> slopes, in
/// value per second; an omitted slope is the one between the neighboring keys
/// (<see cref="ClipCurve.AutoSlope"/>).
/// </para>
/// <para>
/// A rotation is keyed either as angles (curves of <c>Transform.rotation.x</c>, <c>.y</c> and <c>.z</c> in
/// degrees, as in the Inspector, which spin as far as their values say) or as orientations, each key a
/// whole quaternion (<see cref="ClipOrientation"/>). The engine plays either as a rotation.
/// </para>
/// <para>
/// A model's clip copied into a clip file brings the root motion its import took out of the root bone
/// (<see cref="ClipRootMotion"/>), which moves an animator applying root motion as the model's clip does.
/// </para>
/// </remarks>
public static class AnimationClipFiles
{
    /// <summary>The extension a clip file has.</summary>
    public const string Extension = ".anim";

    /// <summary>The version of a clip file this build writes, and the one it reads.</summary>
    public const int Version = 1;

    /// <summary>The key that says a file is a clip file, and which version.</summary>
    public const string Key = "abyssClip";

    /// <summary>How many samples a second a clip has where nothing says otherwise: twelve, as slices dragged together are played.</summary>
    public const float Samples = 12f;

    /// <summary>The most samples a second a clip may have.</summary>
    public const float MostSamples = 1000f;

    /// <summary>What a new clip file says: nothing on it yet, twelve samples a second, looping.</summary>
    public static string New => new AnimationClipDocument { Loop = true }.Text();

    /// <summary>Whether a path names a clip file, by its extension, and not one of a model's clips.</summary>
    public static bool Is(string path) =>
        path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) && !path.Contains('#', StringComparison.Ordinal);

    /// <summary>What a clip is called: a model's by its name after the <c>#</c>, a clip file by its file's name; null for a path that is neither.</summary>
    public static string? NameOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int at = path.IndexOf('#', StringComparison.Ordinal);
        return at >= 0 ? path[(at + 1)..] : Is(path) ? System.IO.Path.GetFileNameWithoutExtension(path) : null;
    }
}

/// <summary>One frame of a clip file: the image a sprite shows from a time on, and the slice of it.</summary>
/// <param name="Time">When it is shown from, in seconds from the clip's start.</param>
/// <param name="Image">The image, by its path under the asset root.</param>
/// <param name="Guid">The image's identity, which finds it where it has moved; <see cref="AssetGuid.None"/> where it is not known.</param>
/// <param name="Slice">The slice of it, by its identity; null for the whole image.</param>
public readonly record struct ClipFrame(float Time, string Image, AssetGuid Guid, ulong? Slice);

/// <summary>What a clip file says, to read and change; see <see cref="AnimationClipFiles"/>.</summary>
public sealed class AnimationClipDocument
{
    /// <summary>How many samples a second it has, which its frames are placed by.</summary>
    public float Samples { get; set; } = AnimationClipFiles.Samples;

    /// <summary>Whether it loops when nothing says otherwise.</summary>
    public bool Loop { get; set; }

    /// <summary>Its frames, in the order of their times.</summary>
    public List<ClipFrame> Frames { get; } = [];

    /// <summary>What it fires as it passes, in the order of their times.</summary>
    public List<ClipEvent> Events { get; } = [];

    /// <summary>The fields it writes as it plays.</summary>
    public List<ClipCurve> Curves { get; } = [];

    /// <summary>What it turns, keyed as whole rotations.</summary>
    public List<ClipOrientation> Orientations { get; } = [];

    /// <summary>Its sync markers, in the order of their times.</summary>
    public List<ClipMarker> Markers { get; } = [];

    /// <summary>The root motion of the model's clip it was copied from; null for any other.</summary>
    public ClipRootMotion? Root { get; set; }

    /// <summary>
    /// How long it is, in seconds, as the engine plays it: as far as what is on it reaches - its last
    /// frame and a sample, its curves' and orientations' last keys, its events, its markers and its root
    /// motion's last key - and a sample at least.
    /// </summary>
    public float Length
    {
        get
        {
            float sample = 1f / Samples;
            float length = Frames.Count > 0 ? Frames[^1].Time + sample : 0f;
            IEnumerable<float> reached = Curves.Where(curve => curve.Keys.Count > 0).Select(curve => curve.Keys[^1].Time)
                .Concat(Orientations.Where(track => track.Keys.Count > 0).Select(track => track.Keys[^1].Time))
                .Concat(Events.Select(placed => placed.Time))
                .Concat(Markers.Select(marker => marker.Time))
                .Concat(Root is { Keys.Count: > 0 } root ? [root.Keys[^1].Time] : []);
            return reached.Aggregate(MathF.Max(length, sample), MathF.Max);
        }
    }

    /// <summary>
    /// A clip of <paramref name="frames"/> one after another, a sample apart, at
    /// <paramref name="samples"/> a second, looping: what images or slices dragged together make.
    /// </summary>
    /// <param name="frames">Each frame's image, its identity and its slice, in the order they are shown.</param>
    /// <param name="samples">How many samples a second.</param>
    public static AnimationClipDocument Of(IEnumerable<(string Image, AssetGuid Guid, ulong? Slice)> frames, float samples = AnimationClipFiles.Samples)
    {
        ArgumentNullException.ThrowIfNull(frames);
        var made = new AnimationClipDocument { Samples = samples, Loop = true };
        int at = 0;
        foreach ((string image, AssetGuid guid, ulong? slice) in frames)
        {
            made.Frames.Add(new ClipFrame(at++ / samples, image, guid, slice));
        }

        return made;
    }

    /// <summary>A copy, every list copied too.</summary>
    public AnimationClipDocument Copy()
    {
        var copy = new AnimationClipDocument { Samples = Samples, Loop = Loop, Root = Root };
        copy.Frames.AddRange(Frames);
        copy.Events.AddRange(Events);
        copy.Curves.AddRange(Curves);
        copy.Orientations.AddRange(Orientations);
        copy.Markers.AddRange(Markers);
        return copy;
    }

    /// <summary>Reads a clip file's text: its frames, events and markers put in the order of their times.</summary>
    /// <exception cref="FormatException">It is not JSON, not a clip file, of a newer version, or of the wrong shape.</exception>
    public static AnimationClipDocument Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        JsonDocument json;
        try
        {
            json = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException error)
        {
            throw new FormatException($"It is not JSON: {error.Message}", error);
        }

        using (json)
        {
            JsonElement root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty(AnimationClipFiles.Key, out JsonElement version)
                || version.ValueKind != JsonValueKind.Number)
            {
                throw new FormatException($"It does not say \"{AnimationClipFiles.Key}\": {AnimationClipFiles.Version}, so it is not a clip file.");
            }

            if (!version.TryGetInt32(out int number) || number != AnimationClipFiles.Version)
            {
                throw new FormatException($"It is version {version.GetRawText()}, and this build reads version {AnimationClipFiles.Version} alone.");
            }

            var document = new AnimationClipDocument();
            if (root.TryGetProperty("samples", out JsonElement samples))
            {
                if (samples.ValueKind != JsonValueKind.Number || samples.GetSingle() is not (> 0f and <= AnimationClipFiles.MostSamples and var rate) || !float.IsFinite(rate))
                {
                    throw new FormatException($"Its samples, {samples.GetRawText()}, are not above 0 and at most {AnimationClipFiles.MostSamples}.");
                }

                document.Samples = rate;
            }

            if (root.TryGetProperty("loop", out JsonElement loop))
            {
                document.Loop = loop.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    _ => throw new FormatException($"It says whether it loops with {loop.GetRawText()}, which is neither true nor false."),
                };
            }

            foreach (JsonElement frame in Items(root, "frames"))
            {
                document.Frames.Add(ReadFrame(frame));
            }

            foreach (JsonElement placed in Items(root, "events"))
            {
                bool whole = placed.ValueKind == JsonValueKind.Object
                    && placed.TryGetProperty("time", out JsonElement time) && time.ValueKind == JsonValueKind.Number && time.GetSingle() is var at && float.IsFinite(at) && at >= 0f
                    && placed.TryGetProperty("type", out JsonElement type) && type.GetString() is { Length: > 0 }
                    && (!placed.TryGetProperty("fields", out JsonElement fields) || fields.ValueKind == JsonValueKind.Object);
                document.Events.Add(whole ? ClipEvent.Read(placed) : throw new FormatException($"It has an event that is not a time, a type and fields: {placed.GetRawText()}"));
            }

            foreach (JsonElement curve in Items(root, "curves"))
            {
                document.Curves.Add(ClipCurve.Read(curve) ?? throw new FormatException($"It has a curve that is not a field and keys of times and values: {curve.GetRawText()}"));
            }

            foreach (JsonElement track in Items(root, "orientations"))
            {
                document.Orientations.Add(ClipOrientation.Read(track) ?? throw new FormatException($"It has orientations that are not keys of a time and a quaternion: {track.GetRawText()}"));
            }

            foreach (JsonElement marker in Items(root, "markers"))
            {
                document.Markers.Add(ClipMarker.Read(marker) ?? throw new FormatException($"It has a sync marker that is not a time and a name: {marker.GetRawText()}"));
            }

            if (root.TryGetProperty("root", out JsonElement moved) && moved.ValueKind != JsonValueKind.Null)
            {
                document.Root = ClipRootMotion.Read(moved)
                    ?? throw new FormatException($"It has root motion that is not keys of a time, a travel of three numbers and a turn, in order: {moved.GetRawText()}");
            }

            document.Order();
            return document;
        }
    }

    /// <summary>
    /// Puts its frames, events and markers in the order of their times, and its curves and orientations
    /// in the order an editor lists them: by what each animates, its path - the Animator's own first, an
    /// object before what is under it - then on one path by <paramref name="rank"/> of a curve's field,
    /// then by the field's name; a track of orientations of a transform's rotation before a game's turn's.
    /// So a curve added goes where it is listed, not at the end of the file.
    /// </summary>
    /// <param name="rank">Where a curve's field goes among one path's: lower first.</param>
    /// <returns>Where each curve and each track of orientations is now, by where it was.</returns>
    public (int[] Curves, int[] Orientations) Order(Func<string, int> rank)
    {
        ArgumentNullException.ThrowIfNull(rank);
        Order();
        int[] curves = [.. Enumerable.Range(0, Curves.Count)
            .OrderBy(at => Curves[at].Path, Paths)
            .ThenBy(at => rank(Curves[at].Field))
            .ThenBy(at => Curves[at].Field, StringComparer.Ordinal)];
        int[] tracks = [.. Enumerable.Range(0, Orientations.Count)
            .OrderBy(at => Orientations[at].Path, Paths)
            .ThenBy(at => Orientations[at].Field is null ? 0 : 1)
            .ThenBy(at => Orientations[at].Field ?? string.Empty, StringComparer.Ordinal)];
        return (Rearranged(Curves, curves), Rearranged(Orientations, tracks));
    }

    /// <summary>
    /// <paramref name="curves"/> in the order <see cref="Order(Func{string, int})"/> puts a clip's: by path, the
    /// Animator's own first and an object before what is under it, then by <paramref name="rank"/> of their
    /// fields, then by the field's name.
    /// </summary>
    public static IEnumerable<ClipCurve> Ordered(IEnumerable<ClipCurve> curves, Func<string, int> rank)
    {
        ArgumentNullException.ThrowIfNull(curves);
        ArgumentNullException.ThrowIfNull(rank);
        return curves.OrderBy(curve => curve.Path, Paths).ThenBy(curve => rank(curve.Field)).ThenBy(curve => curve.Field, StringComparer.Ordinal);
    }

    /// <summary>Paths compared a name at a time, so what is under an object comes right after it: <c>Arm</c>, <c>Arm/Hand</c>, <c>Arm 2</c>.</summary>
    private static readonly Comparer<string> Paths = Comparer<string>.Create((left, right) =>
    {
        string[] a = left.Length == 0 ? [] : left.Split('/');
        string[] b = right.Length == 0 ? [] : right.Split('/');
        for (int at = 0; at < Math.Min(a.Length, b.Length); at++)
        {
            int named = string.CompareOrdinal(a[at], b[at]);
            if (named != 0)
            {
                return named;
            }
        }

        return a.Length.CompareTo(b.Length);
    });

    /// <summary>Puts <paramref name="items"/> in the order <paramref name="order"/> lists their places; gives each one's new place by its old.</summary>
    private static int[] Rearranged<T>(List<T> items, int[] order)
    {
        T[] was = [.. items];
        int[] moved = new int[order.Length];
        items.Clear();
        for (int now = 0; now < order.Length; now++)
        {
            items.Add(was[order[now]]);
            moved[order[now]] = now;
        }

        return moved;
    }

    /// <summary>Puts its frames, events and markers in the order of their times, keeping the order of those at one time.</summary>
    public void Order()
    {
        ClipFrame[] frames = [.. Frames.OrderBy(frame => frame.Time)];
        Frames.Clear();
        Frames.AddRange(frames);
        ClipEvent[] events = [.. Events.OrderBy(placed => placed.Time)];
        Events.Clear();
        Events.AddRange(events);
        ClipMarker[] markers = [.. Markers.OrderBy(marker => marker.Time)];
        Markers.Clear();
        Markers.AddRange(markers);
    }

    /// <summary>The file's text: two spaces in, its keys in one order, a list with nothing in it left out, and root motion only where it has some.</summary>
    public string Text()
    {
        return JsonFiles.FileText(json =>
        {
            json.WriteStartObject();
            json.WriteNumber(AnimationClipFiles.Key, AnimationClipFiles.Version);
            json.WriteNumber("samples", Samples);
            json.WriteBoolean("loop", Loop);
            if (Frames.Count > 0)
            {
                json.WriteStartArray("frames");
                foreach (ClipFrame frame in Frames)
                {
                    json.WriteStartObject();
                    json.WriteNumber("time", frame.Time);
                    json.WriteString("image", frame.Image);
                    if (frame.Guid.Known)
                    {
                        json.WriteString("guid", frame.Guid.ToString());
                    }

                    if (frame.Slice is ulong slice)
                    {
                        json.WriteString("slice", slice.ToString("x16", CultureInfo.InvariantCulture));
                    }

                    json.WriteEndObject();
                }

                json.WriteEndArray();
            }

            if (Events.Count > 0)
            {
                json.WriteStartArray("events");
                foreach (ClipEvent placed in Events)
                {
                    json.WriteStartObject();
                    json.WriteNumber("time", placed.Time);
                    json.WriteString("type", placed.Type);
                    json.WritePropertyName("fields");
                    using (JsonDocument fields = JsonDocument.Parse(placed.Fields))
                    {
                        fields.RootElement.WriteTo(json);
                    }

                    json.WriteEndObject();
                }

                json.WriteEndArray();
            }

            if (Curves.Count > 0)
            {
                json.WriteStartArray("curves");
                foreach (ClipCurve curve in Curves)
                {
                    curve.Write(json);
                }

                json.WriteEndArray();
            }

            if (Orientations.Count > 0)
            {
                json.WriteStartArray("orientations");
                foreach (ClipOrientation track in Orientations)
                {
                    track.Write(json);
                }

                json.WriteEndArray();
            }

            if (Markers.Count > 0)
            {
                json.WriteStartArray("markers");
                foreach (ClipMarker marker in Markers)
                {
                    marker.Write(json);
                }

                json.WriteEndArray();
            }

            if (Root is { } moved)
            {
                json.WritePropertyName("root");
                moved.Write(json);
            }

            json.WriteEndObject();
        }, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    private static IEnumerable<JsonElement> Items(JsonElement owner, string key)
    {
        if (!owner.TryGetProperty(key, out JsonElement list) || list.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        if (list.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException($"Its \"{key}\" are not a list.");
        }

        return [.. list.EnumerateArray()];
    }

    private static ClipFrame ReadFrame(JsonElement frame)
    {
        if (frame.ValueKind != JsonValueKind.Object
            || !frame.TryGetProperty("time", out JsonElement time) || time.ValueKind != JsonValueKind.Number || time.GetSingle() is not (>= 0f and var at) || !float.IsFinite(at)
            || !frame.TryGetProperty("image", out JsonElement image) || image.GetString() is not { } path || string.IsNullOrWhiteSpace(path))
        {
            throw new FormatException($"It has a frame that is not a time and an image: {frame.GetRawText()}");
        }

        AssetGuid guid = AssetGuid.None;
        if (frame.TryGetProperty("guid", out JsonElement identity) && identity.ValueKind != JsonValueKind.Null)
        {
            guid = AssetGuid.Parse(identity.ValueKind == JsonValueKind.String ? identity.GetString() : null);
            if (!guid.Known)
            {
                throw new FormatException($"It has a frame whose image's identity, {identity.GetRawText()}, is not one.");
            }
        }

        ulong? slice = null;
        if (frame.TryGetProperty("slice", out JsonElement sliced) && sliced.ValueKind != JsonValueKind.Null)
        {
            slice = (sliced.ValueKind == JsonValueKind.String ? SpriteSlice.ParseId(sliced.GetString()) : null)
                ?? throw new FormatException($"It has a frame whose slice, {sliced.GetRawText()}, is not sixteen hexadecimal digits.");
        }

        return new ClipFrame(at, path, guid, slice);
    }
}

public sealed unsafe partial class World
{
    /// <summary>Reads a clip file again into the clips loaded of it, so what plays it plays it as it is now.</summary>
    /// <remarks>What the editor does when a clip file is saved. One nothing has loaded is left to be read when it is.</remarks>
    /// <param name="path">Relative to the asset root.</param>
    /// <exception cref="AbyssException">The path is not a clip file's, or it cannot be read; the one read before is kept.</exception>
    public void ReloadAnimationClip(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_clip_file_reload(_handle, path));
        }
    }

    /// <summary>What a built game reads of a clip file: each frame's image named where it is now, and no JSON.</summary>
    /// <param name="path">Relative to the asset root.</param>
    /// <exception cref="AbyssException">The path is not a clip file's, or it cannot be read.</exception>
    public byte[] PackAnimationClip(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        lock (_assets)
        {
            return World.CallForBytes(
                (output, capacity, written) => AbyssFfi.abyss_clip_file_pack(_handle, path, output, capacity, written),
                nameof(AbyssFfi.abyss_clip_file_pack));
        }
    }

    /// <summary>
    /// Has an entity's sprite draw the slice called <paramref name="slice"/> of
    /// <paramref name="image"/>, an image cut into slices, giving it a <c>Sprite</c> if it carries
    /// none; false where the entity is gone.
    /// </summary>
    /// <remarks>
    /// A slice is found by the name the Sprite Editor gave it, <c>coins_3</c>; the image's own
    /// settings place it, by the slice's pivot. A scene keeps the slice by its identity, as it keeps
    /// one picked in the inspector.
    /// </remarks>
    /// <exception cref="AbyssException">
    /// The image is no file's, is not cut into slices, or has no slice of that name - the message
    /// lists the ones it has - or the id names no image.
    /// </exception>
    public bool SetSpriteImage(ulong entity, ImageId image, string slice) => SetSpriteSlice(entity, image, slice);

    /// <summary>
    /// Has an entity's sprite draw <paramref name="slice"/>, a slice's key - its image loaded as
    /// <see cref="LoadImage(ImageAddress)"/> loads it - giving it a <c>Sprite</c> if it carries none;
    /// false where the entity is gone.
    /// </summary>
    /// <exception cref="AbyssException">As <see cref="SetSpriteImage(ulong, ImageId, string)"/>, and where the image cannot be loaded.</exception>
    public bool SetSpriteImage(ulong entity, SliceAddress slice)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(slice);
        return SetSpriteSlice(entity, LoadImage(slice.Image), slice.Slice);
    }

    /// <summary>Has an entity's sprite draw the slice called <paramref name="slice"/> of <paramref name="image"/>.</summary>
    private bool SetSpriteSlice(ulong entity, ImageId image, string slice)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(slice);

        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_set_sprite_slice(_handle, entity, image.Value, slice, &found));
        }

        return found != 0;
    }

    /// <summary>
    /// Has an entity's sprite drawn at another frame - the image at <paramref name="image"/>, and its
    /// slice of identity <paramref name="slice"/> or the whole of it - by a stand-in the engine owns,
    /// which copies the sprite's place, size and sorting and is never saved; the sprite itself is left
    /// as it is, only not drawn. What the editor previews a clip's playhead with. False where the
    /// entity is gone.
    /// </summary>
    /// <exception cref="AbyssException">The path is outside the asset root, or the image cannot be loaded.</exception>
    public bool PreviewSpriteFrame(ulong entity, string image, ulong? slice)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(image);

        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_sprite_preview_frame(_handle, entity, image, slice ?? 0, &found));
        }

        return found != 0;
    }

    /// <summary>Stops drawing an entity's sprite at another frame: its stand-in taken away. False where it was not.</summary>
    public bool EndSpritePreview(ulong entity)
    {
        ThrowIfDisposed();

        uint found;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_sprite_preview_end(_handle, entity, &found));
        return found != 0;
    }
}
