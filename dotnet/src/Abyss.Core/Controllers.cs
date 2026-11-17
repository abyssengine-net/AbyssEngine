using System.Numerics;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// An animator controller as a file of its own: a <c>.controller</c> in a game's assets, which says
/// what an animator plays and when, as layers of states in order.
/// </summary>
/// <remarks>
/// <para>
/// <b>Named by an animator</b>, by its file's identity, in the Animator's Controller slot. While a game
/// plays, the first of a layer's states whose condition holds plays, faded into from what played
/// before; a condition reads a game's own fields, <c>Movement.Speed &gt; 0.1</c>, on the animator's
/// entity or the nearest parent with the component. A clip played from code plays over the list until
/// done. A state plays a clip or a blend space, its points' clips mixed by where one field or two
/// falls among them and kept in step. It is JSON:
/// </para>
/// <code>
/// {
///   "abyssController": 3,
///   "layers": [
///     {
///       "name": "Base",
///       "fade": 0.25,
///       "curve": "smooth",
///       "fades": [ { "from": "Jump", "to": "Fall", "seconds": 0.1 } ],
///       "states": [
///         { "name": "Fall", "when": "!Movement.Grounded &amp;&amp; Movement.VerticalSpeed &lt; -2", "clip": "models/hero.glb#Fall", "model": "6d33cf113bfc4cd183855291b38be3c0" },
///         { "name": "Jump", "when": "!Movement.Grounded", "clip": "models/hero.glb#Jump", "leaves": "end" },
///         { "name": "Move", "when": "Movement.Speed &gt; 0.1", "blend": { "along": "Movement.Speed", "points": [ { "clip": "models/hero.glb#Walk", "at": 1.5 }, { "clip": "models/hero.glb#Run", "at": 5 } ] } },
///         { "name": "Idle", "clip": "models/hero.glb#Idle", "leaves": { "after": 0.3 } }
///       ]
///     }
///   ]
/// }
/// </code>
/// <para>
/// A clip names its model by path and, under <c>model</c>, by identity, so a moved model is still found;
/// a clip file, <c>sprites/coin.anim</c>, likewise (see <see cref="AnimationClipFiles"/>). <b>Layers stack</b>,
/// the first at the bottom, each laid over what is under it as much as its <c>weight</c>: replacing it on
/// the bones its <c>mask</c> names, or adding its clips' movement from their first frames,
/// <c>"blending": "additive"</c>.
/// </para>
/// </remarks>
public static class ControllerFiles
{
    /// <summary>The extension a controller file has.</summary>
    public const string Extension = ".controller";

    /// <summary>The version of a controller file this build writes; it reads this and every one before it.</summary>
    /// <remarks>Version 1 had no blend spaces, and version 2 no layer's weight, blending or mask.</remarks>
    public const int Version = 3;

    /// <summary>The key that says a file is a controller file, and which version.</summary>
    public const string Key = "abyssController";

    /// <summary>What a new controller file says: one layer, Base, with no states.</summary>
    public static string New => new ControllerDocument { Layers = { new ControllerLayer { Name = "Base" } } }.Text();

    /// <summary>Whether a path names a controller file, by its extension.</summary>
    public static bool Is(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
}

/// <summary>How a fade goes from one state to the next.</summary>
public enum FadeCurve
{
    /// <summary>At one pace from start to end.</summary>
    Linear,

    /// <summary>Slowly at first and last, quickest in the middle.</summary>
    Smooth,
}

/// <summary>When a state may be left.</summary>
public enum Leaving
{
    /// <summary>As soon as its condition stops holding.</summary>
    Condition,

    /// <summary>When its clip is done, or at the end of a lap for one that loops.</summary>
    End,

    /// <summary>Once it has played for at least <see cref="ControllerState.After"/> seconds.</summary>
    After,
}

/// <summary>A fade a layer gives one change of state rather than its own.</summary>
public sealed class FadeRule
{
    /// <summary>The state it fades from, or null for any.</summary>
    public string? From { get; set; }

    /// <summary>The state it fades to.</summary>
    public string To { get; set; } = string.Empty;

    /// <summary>How long, in seconds.</summary>
    public float Seconds { get; set; }

    /// <summary>Along what.</summary>
    public FadeCurve Curve { get; set; }

    /// <summary>A copy, for an edit to change without touching this.</summary>
    public FadeRule Copy() => (FadeRule)MemberwiseClone();
}

/// <summary>How a layer above the first is laid over the layers under it.</summary>
public enum LayerBlending
{
    /// <summary>In place of what is under it, on the bones its mask names.</summary>
    Override,

    /// <summary>Its clips' movement away from their own first frames, added on top.</summary>
    Additive,
}

/// <summary>The bones a layer moves, by their names, as ticked on a model's tree of them.</summary>
public sealed class BoneMask
{
    /// <summary>The model they were ticked on, by its path: what the editor draws their tree from.</summary>
    public string From { get; set; } = string.Empty;

    /// <summary>The model's identity, or <see cref="AssetGuid.None"/>.</summary>
    public AssetGuid Model { get; set; }

    /// <summary>The names of the bones it moves.</summary>
    public List<string> Bones { get; } = [];

    /// <summary>A copy, its bones copied too.</summary>
    public BoneMask Copy()
    {
        var copy = new BoneMask { From = From, Model = Model };
        copy.Bones.AddRange(Bones);
        return copy;
    }
}

/// <summary>One of a blend space's clips, and where it is placed.</summary>
public sealed class BlendPoint
{
    /// <summary>Its clip, <c>models/hero.glb#Walk</c>, or empty for none.</summary>
    public string Clip { get; set; } = string.Empty;

    /// <summary>The identity of the clip's model, or <see cref="AssetGuid.None"/>.</summary>
    public AssetGuid Model { get; set; }

    /// <summary>Where it is along the first field.</summary>
    public float X { get; set; }

    /// <summary>Where it is along the second field, on a plane; 0 on a line.</summary>
    public float Y { get; set; }

    /// <summary>A copy, for an edit to change without touching this.</summary>
    public BlendPoint Copy() => (BlendPoint)MemberwiseClone();
}

/// <summary>The clips a state mixes by where one field or two fall among the places they are given.</summary>
/// <remarks>
/// <para>
/// <b>On a line</b>, a value between two points is shared between them, more of the nearer; before
/// the first, all the first's, and past the last, all the last's. <b>On a plane</b>, the points are
/// joined into triangles and a value is shared between the corners of the one it is in, or between
/// the ends of the nearest edge where it is in none. Of points at one place, the first plays.
/// </para>
/// <para>
/// The engine mixes it, and says how (<see cref="Shares"/>, <see cref="Triangles"/>), so what the
/// editor draws is what a game plays.
/// </para>
/// </remarks>
public sealed class BlendSpace
{
    /// <summary>The most points a blend space may have.</summary>
    public const int MostPoints = 64;

    /// <summary>The fields it is placed along, <c>Component.Field</c>: one for a line, two for a plane; empty text for one not given yet.</summary>
    public List<string> Along { get; } = [string.Empty];

    /// <summary>Its clips and their places.</summary>
    public List<BlendPoint> Points { get; } = [];

    /// <summary>Whether it is placed along two fields.</summary>
    public bool OnPlane => Along.Count == 2;

    /// <summary>A copy, its points copied too.</summary>
    public BlendSpace Copy()
    {
        var copy = new BlendSpace();
        copy.Along.Clear();
        copy.Along.AddRange(Along);
        copy.Points.AddRange(Points.Select(point => point.Copy()));
        return copy;
    }

    /// <summary>Each point's share of the mix where its fields are <paramref name="at"/>, as the engine mixes it: together 1, where it has a point.</summary>
    public unsafe float[] Shares(Vector2 at)
    {
        float[] places = Places();
        var shares = new float[Points.Count];
        if (shares.Length == 0)
        {
            return shares;
        }

        fixed (float* points = places)
        fixed (float* output = shares)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_blend_shares(points, (uint)Points.Count, OnPlane ? 1u : 0u, at.X, at.Y, output), nameof(AbyssFfi.abyss_blend_shares));
        }

        return shares;
    }

    /// <summary>The triangles its points are joined into on a plane, by their places, as the engine joins them; none on a line.</summary>
    public unsafe IReadOnlyList<(int A, int B, int C)> Triangles()
    {
        if (!OnPlane || Points.Count < 3)
        {
            return [];
        }

        float[] places = Places();
        var corners = new uint[3 * 2 * Points.Count];
        uint written;
        uint total;
        fixed (float* points = places)
        fixed (uint* output = corners)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_blend_triangles(points, (uint)Points.Count, output, (uint)(corners.Length / 3), &written, &total), nameof(AbyssFfi.abyss_blend_triangles));
        }

        var triangles = new List<(int A, int B, int C)>((int)written);
        for (int at = 0; at < written; at++)
        {
            triangles.Add(((int)corners[3 * at], (int)corners[(3 * at) + 1], (int)corners[(3 * at) + 2]));
        }

        return triangles;
    }

    /// <summary>Its points' places, each two numbers.</summary>
    private float[] Places()
    {
        var places = new float[2 * Points.Count];
        for (int at = 0; at < Points.Count; at++)
        {
            places[2 * at] = Points[at].X;
            places[(2 * at) + 1] = OnPlane ? Points[at].Y : 0f;
        }

        return places;
    }
}

/// <summary>One state of a layer.</summary>
public sealed class ControllerState
{
    /// <summary>Its name, which fades and a game's code know it by.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>When it may play; empty for always.</summary>
    public string When { get; set; } = string.Empty;

    /// <summary>The clip it plays, <c>models/hero.glb#Walk</c> or a clip file, <c>sprites/coin.anim</c>, or empty for none or a blend space.</summary>
    public string Clip { get; set; } = string.Empty;

    /// <summary>The identity of the file the clip is in, its model or its clip file, or <see cref="AssetGuid.None"/>.</summary>
    public AssetGuid Model { get; set; }

    /// <summary>How fast it plays its clip, 1 as it was made.</summary>
    public float Speed { get; set; } = 1f;

    /// <summary>When it may be left.</summary>
    public Leaving Leaves { get; set; }

    /// <summary>How long it plays at least, in seconds, where it leaves <see cref="Leaving.After"/>.</summary>
    public float After { get; set; }

    /// <summary>The blend space it plays rather than a clip; null for none.</summary>
    public BlendSpace? Blend { get; set; }

    /// <summary>A copy, for an edit to change without touching this, its blend space copied too.</summary>
    public ControllerState Copy()
    {
        var copy = (ControllerState)MemberwiseClone();
        copy.Blend = Blend?.Copy();
        return copy;
    }
}

/// <summary>One layer of a controller.</summary>
public sealed class ControllerLayer
{
    /// <summary>How long a change of state fades where a file does not say, in seconds.</summary>
    public const float DefaultFade = 0.25f;

    /// <summary>
    /// What a layer's name is known by across to the engine: the 64-bit FNV-1a hash of its UTF-8,
    /// never 0, as the engine makes it.
    /// </summary>
    /// <param name="name">The layer's name.</param>
    public static ulong KeyOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        ulong key = 0xcbf29ce484222325;
        Span<byte> bytes = name.Length <= 128 ? stackalloc byte[System.Text.Encoding.UTF8.GetMaxByteCount(name.Length)] : new byte[System.Text.Encoding.UTF8.GetMaxByteCount(name.Length)];
        int written = System.Text.Encoding.UTF8.GetBytes(name, bytes);
        foreach (byte one in bytes[..written])
        {
            key ^= one;
            key *= 0x100000001b3;
        }

        return key == 0 ? 1 : key;
    }

    /// <summary>Its name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>How much of it is laid over the layers under it, from 0 to 1; the first's is not read.</summary>
    public float Weight { get; set; } = 1f;

    /// <summary>How it is laid over the layers under it; the first's is not read.</summary>
    public LayerBlending Blending { get; set; }

    /// <summary>The bones it moves where it overrides; null for every bone. The first's is not read.</summary>
    public BoneMask? Mask { get; set; }

    /// <summary>How long a change of state fades, in seconds, where no rule says otherwise.</summary>
    public float Fade { get; set; } = DefaultFade;

    /// <summary>Along what.</summary>
    public FadeCurve Curve { get; set; }

    /// <summary>The changes that fade otherwise.</summary>
    public List<FadeRule> Fades { get; } = [];

    /// <summary>Its states, the first to hold playing.</summary>
    public List<ControllerState> States { get; } = [];

    /// <summary>A copy, its rules and states copied too.</summary>
    public ControllerLayer Copy()
    {
        var copy = new ControllerLayer { Name = Name, Weight = Weight, Blending = Blending, Mask = Mask?.Copy(), Fade = Fade, Curve = Curve };
        copy.Fades.AddRange(Fades.Select(rule => rule.Copy()));
        copy.States.AddRange(States.Select(state => state.Copy()));
        return copy;
    }
}

/// <summary>What a controller file says, to read, change and write back.</summary>
/// <remarks>
/// The engine reads the same file and is the judge of it: a condition is checked by the world
/// (<see cref="World.CheckCondition"/>), and a value out of its range is refused when the file is
/// read. This reads what it can and says what it cannot.
/// </remarks>
public sealed class ControllerDocument
{
    /// <summary>Its layers, the first at the bottom.</summary>
    public List<ControllerLayer> Layers { get; } = [];

    /// <summary>A copy, every layer copied too.</summary>
    public ControllerDocument Copy()
    {
        var copy = new ControllerDocument();
        copy.Layers.AddRange(Layers.Select(layer => layer.Copy()));
        return copy;
    }

    /// <summary>Reads a controller file's text.</summary>
    /// <exception cref="FormatException">It is not JSON, not a controller file, of a newer version, or of the wrong shape.</exception>
    public static ControllerDocument Parse(string text)
    {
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
                || !root.TryGetProperty(ControllerFiles.Key, out JsonElement version)
                || version.ValueKind != JsonValueKind.Number)
            {
                throw new FormatException($"It does not say \"{ControllerFiles.Key}\": {ControllerFiles.Version}, so it is not a controller file.");
            }

            if (!version.TryGetInt32(out int number) || number < 1 || number > ControllerFiles.Version)
            {
                throw new FormatException($"It is version {version.GetRawText()}, and this build reads 1 to {ControllerFiles.Version}.");
            }

            var document = new ControllerDocument();
            foreach (JsonElement layer in Items(root, "layers"))
            {
                document.Layers.Add(ReadLayer(layer));
            }

            return document;
        }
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

        return list.EnumerateArray().ToArray();
    }

    private static string? Text(JsonElement owner, string key) =>
        owner.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static float? Number(JsonElement owner, string key) =>
        owner.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetSingle() : null;

    private static FadeCurve CurveOf(JsonElement owner) =>
        Text(owner, "curve") == "smooth" ? FadeCurve.Smooth : FadeCurve.Linear;

    private static ControllerLayer ReadLayer(JsonElement layer)
    {
        if (layer.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("It has a layer that is not a JSON object.");
        }

        var read = new ControllerLayer
        {
            Name = Text(layer, "name") ?? string.Empty,
            Weight = Number(layer, "weight") ?? 1f,
            Blending = Text(layer, "blending") == "additive" ? LayerBlending.Additive : LayerBlending.Override,
            Fade = Number(layer, "fade") ?? ControllerLayer.DefaultFade,
            Curve = CurveOf(layer),
        };
        if (layer.TryGetProperty("mask", out JsonElement mask) && mask.ValueKind == JsonValueKind.Object)
        {
            read.Mask = new BoneMask { From = Text(mask, "from") ?? string.Empty, Model = AssetGuid.Parse(Text(mask, "model")) };
            read.Mask.Bones.AddRange(Items(mask, "bones").Where(bone => bone.ValueKind == JsonValueKind.String).Select(bone => bone.GetString() ?? string.Empty));
        }
        foreach (JsonElement rule in Items(layer, "fades"))
        {
            if (rule.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            read.Fades.Add(new FadeRule
            {
                From = Text(rule, "from") is { Length: > 0 } from ? from : null,
                To = Text(rule, "to") ?? string.Empty,
                Seconds = Number(rule, "seconds") ?? 0f,
                Curve = CurveOf(rule),
            });
        }

        foreach (JsonElement state in Items(layer, "states"))
        {
            if (state.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException($"The layer \"{read.Name}\" has a state that is not a JSON object.");
            }

            var each = new ControllerState
            {
                Name = Text(state, "name") ?? string.Empty,
                When = Text(state, "when") ?? string.Empty,
                Clip = Text(state, "clip") ?? string.Empty,
                Model = AssetGuid.Parse(Text(state, "model")),
                Speed = Number(state, "speed") ?? 1f,
            };
            if (state.TryGetProperty("blend", out JsonElement blend) && blend.ValueKind == JsonValueKind.Object)
            {
                each.Blend = ReadBlend(blend);
            }

            if (state.TryGetProperty("leaves", out JsonElement leaves))
            {
                if (leaves.ValueKind == JsonValueKind.String && leaves.GetString() == "end")
                {
                    each.Leaves = Leaving.End;
                }
                else if (leaves.ValueKind == JsonValueKind.Object && Number(leaves, "after") is { } after)
                {
                    each.Leaves = Leaving.After;
                    each.After = after;
                }
            }

            read.States.Add(each);
        }

        return read;
    }

    private static BlendSpace ReadBlend(JsonElement blend)
    {
        var read = new BlendSpace();
        if (blend.TryGetProperty("along", out JsonElement along))
        {
            if (along.ValueKind == JsonValueKind.String)
            {
                read.Along[0] = along.GetString() ?? string.Empty;
            }
            else if (along.ValueKind == JsonValueKind.Array && along.GetArrayLength() is 1 or 2)
            {
                read.Along.Clear();
                read.Along.AddRange(along.EnumerateArray().Select(field => field.ValueKind == JsonValueKind.String ? field.GetString() ?? string.Empty : string.Empty));
            }
        }

        foreach (JsonElement point in Items(blend, "points"))
        {
            if (point.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var each = new BlendPoint { Clip = Text(point, "clip") ?? string.Empty, Model = AssetGuid.Parse(Text(point, "model")) };
            if (point.TryGetProperty("at", out JsonElement at))
            {
                if (at.ValueKind == JsonValueKind.Number)
                {
                    each.X = at.GetSingle();
                }
                else if (at.ValueKind == JsonValueKind.Array && at.GetArrayLength() == 2
                    && at[0].ValueKind == JsonValueKind.Number && at[1].ValueKind == JsonValueKind.Number)
                {
                    each.X = at[0].GetSingle();
                    each.Y = at[1].GetSingle();
                }
            }

            read.Points.Add(each);
        }

        return read;
    }

    /// <summary>The file's text: two spaces in, its keys in one order, what is as it starts left out.</summary>
    /// <remarks>A condition is written as it was typed, <c>&amp;&amp;</c> and <c>&lt;</c> as they are, not escaped for a web page.</remarks>
    public string Text()
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteNumber(ControllerFiles.Key, ControllerFiles.Version);
            json.WriteStartArray("layers");
            foreach (ControllerLayer layer in Layers)
            {
                json.WriteStartObject();
                json.WriteString("name", layer.Name);
                if (layer.Weight != 1f)
                {
                    json.WriteNumber("weight", Round(layer.Weight));
                }

                if (layer.Blending == LayerBlending.Additive)
                {
                    json.WriteString("blending", "additive");
                }

                if (layer.Mask is { } bones)
                {
                    json.WriteStartObject("mask");
                    json.WriteString("from", bones.From);
                    if (bones.Model.Known)
                    {
                        json.WriteString("model", bones.Model.ToString());
                    }

                    json.WriteStartArray("bones");
                    foreach (string bone in bones.Bones)
                    {
                        json.WriteStringValue(bone);
                    }

                    json.WriteEndArray();
                    json.WriteEndObject();
                }

                json.WriteNumber("fade", Round(layer.Fade));
                if (layer.Curve == FadeCurve.Smooth)
                {
                    json.WriteString("curve", "smooth");
                }

                if (layer.Fades.Count > 0)
                {
                    json.WriteStartArray("fades");
                    foreach (FadeRule rule in layer.Fades)
                    {
                        json.WriteStartObject();
                        if (rule.From is { Length: > 0 } from)
                        {
                            json.WriteString("from", from);
                        }

                        json.WriteString("to", rule.To);
                        json.WriteNumber("seconds", Round(rule.Seconds));
                        if (rule.Curve == FadeCurve.Smooth)
                        {
                            json.WriteString("curve", "smooth");
                        }

                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                }

                json.WriteStartArray("states");
                foreach (ControllerState state in layer.States)
                {
                    json.WriteStartObject();
                    json.WriteString("name", state.Name);
                    if (state.When.Length > 0)
                    {
                        json.WriteString("when", state.When);
                    }

                    if (state.Clip.Length > 0)
                    {
                        json.WriteString("clip", state.Clip);
                        if (state.Model.Known)
                        {
                            json.WriteString("model", state.Model.ToString());
                        }
                    }

                    if (state.Blend is { } blend)
                    {
                        WriteBlend(json, blend);
                    }

                    if (state.Speed != 1f)
                    {
                        json.WriteNumber("speed", Round(state.Speed));
                    }

                    switch (state.Leaves)
                    {
                        case Leaving.End:
                            json.WriteString("leaves", "end");
                            break;
                        case Leaving.After:
                            json.WriteStartObject("leaves");
                            json.WriteNumber("after", Round(state.After));
                            json.WriteEndObject();
                            break;
                    }

                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static void WriteBlend(Utf8JsonWriter json, BlendSpace blend)
    {
        json.WriteStartObject("blend");
        if (blend.OnPlane)
        {
            json.WriteStartArray("along");
            json.WriteStringValue(blend.Along[0]);
            json.WriteStringValue(blend.Along[1]);
            json.WriteEndArray();
        }
        else
        {
            json.WriteString("along", blend.Along.Count > 0 ? blend.Along[0] : string.Empty);
        }

        json.WriteStartArray("points");
        foreach (BlendPoint point in blend.Points)
        {
            json.WriteStartObject();
            if (point.Clip.Length > 0)
            {
                json.WriteString("clip", point.Clip);
                if (point.Model.Known)
                {
                    json.WriteString("model", point.Model.ToString());
                }
            }

            if (blend.OnPlane)
            {
                json.WriteStartArray("at");
                json.WriteNumberValue(Round(point.X));
                json.WriteNumberValue(Round(point.Y));
                json.WriteEndArray();
            }
            else
            {
                json.WriteNumber("at", Round(point.X));
            }

            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    /// <summary>A number as a person typed it: no more than four places, which a float holds.</summary>
    private static double Round(float value) => Math.Round((double)value, 4);
}

/// <summary>A mistake in a condition, as the world finds it: what is wrong, and where, in characters into the text.</summary>
/// <param name="Message">What is wrong, as a person reads it.</param>
/// <param name="At">Where, in characters into the text.</param>
public sealed record ConditionMistake(string Message, int At);

/// <summary>A field a condition can read.</summary>
/// <param name="Name">The component's name and the field's: <c>Movement.Speed</c>.</param>
/// <param name="IsFlag">Whether it is true or false rather than a number.</param>
/// <param name="Component">
/// The component it is in, as <paramref name="Name"/> starts with it: a game's in full,
/// <c>Abyss.Orbit.Wobble</c>; null for its first word.
/// </param>
public readonly record struct ConditionField(string Name, bool IsFlag, string? Component = null)
{
    /// <summary>The component it is in: <see cref="Component"/>, or its name's first word.</summary>
    public string ComponentName => Component ?? (Name.IndexOf('.', StringComparison.Ordinal) is int dot and > 0 ? Name[..dot] : Name);
}

/// <summary>One state of an animator's layer, as it runs it.</summary>
/// <param name="Weight">How much of what is drawn its clip, or its blend space, is.</param>
/// <param name="Holds">Its condition held on the last frame run.</param>
/// <param name="Plays">It is the state its layer plays.</param>
/// <param name="Waits">It plays, and another is wanted that it may not be left for yet.</param>
/// <param name="Broken">Its condition cannot be run, or its blend space placed: a mistake in it, or a field the world does not have.</param>
public readonly record struct StateRun(float Weight, bool Holds, bool Plays, bool Waits, bool Broken)
{
    /// <summary>Each of its blend space's points' share of the mix where its fields are now, in order; none for a state that plays a clip.</summary>
    public IReadOnlyList<float> Shares { get; init; } = [];

    /// <summary>Where its blend space's fields are now: along its first, and its second on a plane.</summary>
    public Vector2 At { get; init; }
}

/// <summary>One layer of an animator, as its controller runs it.</summary>
/// <param name="Current">The state it plays, by its place; -1 for none.</param>
/// <param name="Action">A clip played over it from code, or <see cref="ClipId.None"/>.</param>
/// <param name="ActionWeight">How much of what is drawn that clip is.</param>
/// <param name="States">Each of its states, in order.</param>
public sealed record LayerRun(int Current, ClipId Action, float ActionWeight, IReadOnlyList<StateRun> States)
{
    /// <summary>How much of it is laid over the layers under it: its weight times how far it is there; 1 for the first.</summary>
    public float Weight { get; init; } = 1f;

    /// <summary>The priority of the clip played over it from code; 0 for none.</summary>
    public int ActionPriority { get; init; }
}

public sealed unsafe partial class World
{
    /// <summary>Reads an animator controller again for every animator naming it, what each plays kept by its name.</summary>
    /// <remarks>What the editor does when a controller file is saved. One no animator has named yet is left to be read when one does.</remarks>
    /// <param name="path">Relative to the asset root.</param>
    /// <exception cref="AbyssException">The path is not a controller file's, or it cannot be read; the one read before is kept.</exception>
    public void ReloadController(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_controller_reload(_handle, path), nameof(AbyssFfi.abyss_controller_reload));
        }
    }

    /// <summary>What a built game reads of an animator controller: each clip named where its model is now, and no JSON.</summary>
    /// <param name="path">Relative to the asset root.</param>
    /// <exception cref="AbyssException">The path is not a controller file's, or it cannot be read.</exception>
    public byte[] PackController(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        lock (_assets)
        {
            uint needed;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_controller_pack(_handle, path, null, 0, &needed), nameof(AbyssFfi.abyss_controller_pack));
            var bytes = new byte[needed];
            fixed (byte* output = bytes)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_controller_pack(_handle, path, output, needed, &needed), nameof(AbyssFfi.abyss_controller_pack));
            }

            return bytes;
        }
    }

    /// <summary>
    /// The mistake in a controller state's condition in this world, or null for none: a character it
    /// cannot have, something missing or left over, a field no component has, a number where true or
    /// false goes. An empty one always holds.
    /// </summary>
    public ConditionMistake? CheckCondition(string text)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(text);

        uint needed;
        uint at;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_condition_check(_handle, text, null, 0, &needed, &at), nameof(AbyssFfi.abyss_condition_check));
        var bytes = new byte[needed];
        fixed (byte* output = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_condition_check(_handle, text, output, needed, &needed, &at), nameof(AbyssFfi.abyss_condition_check));
        }

        string message = Encoding.UTF8.GetString(bytes, 0, Math.Max(0, (int)needed - 1));
        if (message.Length == 0)
        {
            return null;
        }

        // Bytes into the text, as characters.
        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        int characters = Encoding.UTF8.GetCharCount(utf8, 0, (int)Math.Min(at, (uint)utf8.Length));
        return new ConditionMistake(message, characters);
    }

    /// <summary>Every field a controller state's condition can read: a game's own components' first, then the engine's, each in the order of their names.</summary>
    public IReadOnlyList<ConditionField> ConditionFields()
    {
        ThrowIfDisposed();

        uint needed;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_condition_fields(_handle, null, 0, &needed), nameof(AbyssFfi.abyss_condition_fields));
        var bytes = new byte[needed];
        fixed (byte* output = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_condition_fields(_handle, output, needed, &needed), nameof(AbyssFfi.abyss_condition_fields));
        }

        string text = Encoding.UTF8.GetString(bytes, 0, Math.Max(0, (int)needed - 1));
        var fields = new List<ConditionField>();
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            // Its name, whether it is a flag, and how long its component's name is.
            string[] parts = line.Split('\t');
            if (parts is [{ Length: > 0 } name, string flag, ..])
            {
                // Said only where it is no first word: a game's component, named in full.
                string? component = parts is [_, _, string length, ..] && int.TryParse(length, out int at) && at > 0 && at < name.Length && name.AsSpan(0, at).Contains('.') ? name[..at] : null;
                fields.Add(new ConditionField(name, flag == "1", component));
            }
        }

        return fields;
    }

    /// <summary>What an animator plays, layer by layer, as its controller runs it; none for an animator no controller runs, or not run yet.</summary>
    /// <exception cref="AbyssException">The entity is not there, or has no animator.</exception>
    public IReadOnlyList<LayerRun> LayersOf(ulong entity)
    {
        ThrowIfDisposed();

        uint layerCount = 4;
        uint stateCount = 32;
        uint shareCount = 32;
        while (true)
        {
            var layers = new NativeLayerReport[layerCount];
            var states = new NativeStateReport[stateCount];
            var shares = new float[shareCount];
            uint layersWritten, layersTotal, statesWritten, statesTotal, sharesWritten, sharesTotal;
            fixed (NativeLayerReport* layerRows = layers)
            fixed (NativeStateReport* stateRows = states)
            fixed (float* shareRows = shares)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_animator_layers(_handle, entity, layerRows, layerCount, &layersWritten, &layersTotal, stateRows, stateCount, &statesWritten, &statesTotal, shareRows, shareCount, &sharesWritten, &sharesTotal),
                    nameof(AbyssFfi.abyss_animator_layers));
            }

            if (layersTotal > layerCount || statesTotal > stateCount || sharesTotal > shareCount)
            {
                layerCount = Math.Max(layerCount, layersTotal);
                stateCount = Math.Max(stateCount, statesTotal);
                shareCount = Math.Max(shareCount, sharesTotal);
                continue;
            }

            var runs = new List<LayerRun>((int)layersWritten);
            int next = 0;
            int share = 0;
            for (int at = 0; at < layersWritten; at++)
            {
                NativeLayerReport layer = layers[at];
                var each = new List<StateRun>((int)layer.States);
                for (int state = 0; state < layer.States && next < statesWritten; state++, next++)
                {
                    NativeStateReport row = states[next];
                    int points = (int)Math.Min(row.Points, sharesWritten - (uint)share);
                    each.Add(new StateRun(row.Weight, (row.Flags & 1) != 0, (row.Flags & 2) != 0, (row.Flags & 4) != 0, (row.Flags & 8) != 0)
                    {
                        Shares = points == 0 ? [] : shares[share..(share + points)],
                        At = new Vector2(row.AtX, row.AtY),
                    });
                    share += points;
                }

                runs.Add(new LayerRun(layer.Current, new ClipId(layer.Action), layer.ActionWeight, each) { Weight = layer.Weight, ActionPriority = layer.Priority });
            }

            return runs;
        }
    }
}
