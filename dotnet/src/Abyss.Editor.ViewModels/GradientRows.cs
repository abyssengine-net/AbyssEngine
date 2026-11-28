using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What a gradient is drawn as: along a line, out from a center, or round one.</summary>
public enum GradientKind
{
    /// <summary>Along a line at an angle: Bevy's <c>LinearGradient</c>.</summary>
    Linear,

    /// <summary>Out from a center: Bevy's <c>RadialGradient</c>.</summary>
    Radial,

    /// <summary>Round a center: Bevy's <c>ConicGradient</c>.</summary>
    Conic,
}

/// <summary>One color stop of a gradient, as its row shows it.</summary>
/// <param name="Color">Its color.</param>
/// <param name="At">
/// Where it is along the gradient, from zero to one - round it, for a conic one: where it is set,
/// or where it falls between the stops either side where it is left to fall, as a browser places
/// one with no position.
/// </param>
/// <param name="Placed">Whether it is set where it is.</param>
public readonly record struct GradientStop(LinearColor Color, double At, bool Placed);

/// <summary>One of an element's gradients, as its rows show it.</summary>
/// <param name="Kind">What it is drawn as.</param>
/// <param name="Space">The color space it mixes its stops in, by Bevy's name: <c>Oklaba</c>.</param>
/// <param name="Degrees">A linear one's angle, zero up and turning clockwise; a conic one's start; zero for a radial one.</param>
/// <param name="CenterX">A radial or conic one's center across the element, from zero at its left to one at its right.</param>
/// <param name="CenterY">And down it, from zero at its top.</param>
/// <param name="Shape">A radial one's shape, by Bevy's name; empty for the others.</param>
/// <param name="Stops">Its stops, in order.</param>
public sealed record GradientShown(GradientKind Kind, string Space, double Degrees, double CenterX, double CenterY, string Shape, IReadOnlyList<GradientStop> Stops);

/// <summary>
/// An element's gradients - Bevy's <c>BackgroundGradient</c>, or its border's - as rows: each
/// gradient's kind, its angle or its center, and its stops along a bar, a stop added, moved, taken
/// away and given a color there.
/// </summary>
/// <remarks>
/// <para>
/// The gradients are a list the engine keeps whole (<c>abyss_core::choice</c>), as Bevy's reflection
/// writes it, so each edit writes the list again: held, undone and given to every element picked as
/// any enum is, each element's own list changed as this one's is.
/// </para>
/// <para>
/// <b>A stop is placed as it is moved</b>: Bevy, as a browser, puts a stop with no position between
/// the ones either side, and a stop moved or added sets every stop of its gradient where it is
/// drawn, so nothing else moves under it. Stops are kept in the order they are along the gradient.
/// </para>
/// </remarks>
public sealed class GradientsRow : InspectorRow
{
    /// <summary>A gradient as one is made: white at the top to black at the bottom, mixed in Oklab, as Bevy mixes by default.</summary>
    internal const string Starting =
        "{\"Linear\":{\"color_space\":\"Oklaba\",\"angle\":3.1415927,\"stops\":[" +
        "{\"color\":{\"Srgba\":{\"red\":1.0,\"green\":1.0,\"blue\":1.0,\"alpha\":1.0}},\"point\":\"Auto\",\"hint\":0.5}," +
        "{\"color\":{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":1.0}},\"point\":\"Auto\",\"hint\":0.5}]}}";

    /// <summary>The fewest stops a gradient keeps: Bevy draws it between each stop and the next, so one alone draws nothing.</summary>
    public const int FewestStops = 2;

    /// <summary>The color spaces Bevy mixes a gradient's stops in, in the order it declares them.</summary>
    public static IReadOnlyList<string> Spaces { get; } = ["Oklaba", "Oklcha", "OklchaLong", "Srgba", "LinearRgba", "Hsla", "HslaLong", "Hsva", "HsvaLong"];

    /// <summary>A radial gradient's shapes, in the order Bevy declares them.</summary>
    public static IReadOnlyList<string> Shapes { get; } = ["ClosestSide", "FarthestSide", "ClosestCorner", "FarthestCorner", "Circle", "Ellipse"];

    private readonly Dictionary<(int Gradient, int Stop), ColorViewModel> _colors = [];

    internal GradientsRow(string label, ChoiceViewModel choice)
        : base(label, choice.Path) => Choice = choice;

    /// <summary>The list, as the engine keeps it.</summary>
    public ChoiceViewModel Choice { get; }

    /// <summary>The gradients, as they are now.</summary>
    public IReadOnlyList<GradientShown> Gradients => Read(Choice.Value);

    /// <summary>Whether those picked hold other gradients: shown and not edited while they do.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Whether it shows the Animation window's clip at the playhead.</summary>
    public bool Animated => Choice.Animated;

    /// <summary>Whether Bevy works it out for itself, so it is shown and not set.</summary>
    public bool Computed => Choice.Computed;

    /// <summary>Whether a stop is being dragged or its color picked: the list held against the world meanwhile.</summary>
    public bool Editing
    {
        get => Choice.Editing;
        set => Choice.Editing = value;
    }

    /// <summary>Makes <paramref name="gradient"/> drawn as <paramref name="kind"/>, keeping its stops and the space it mixes them in.</summary>
    public bool SetKind(int gradient, GradientKind kind) => Edit(gradient, $"gradient {kind}", (name, body) =>
    {
        if (name == kind.ToString())
        {
            return null;
        }

        var stops = new JsonArray();
        GradientStop[] placed = Placed(name, body);
        JsonArray held = body["stops"] as JsonArray ?? [];
        for (int at = 0; at < held.Count; at++)
        {
            JsonNode color = held[at]?["color"]?.DeepClone() ?? Color(new LinearColor(1d, 1d, 1d, 1d));
            double hint = held[at]?["hint"]?.GetValue<double>() ?? 0.5d;
            stops.Add((JsonNode)(kind == GradientKind.Conic
                ? new JsonObject { ["color"] = color, ["angle"] = placed[at].Placed ? (float)(placed[at].At * Math.Tau) : null, ["hint"] = hint }
                : new JsonObject { ["color"] = color, ["point"] = placed[at].Placed ? Percent(placed[at].At) : "Auto", ["hint"] = hint }));
        }

        JsonNode space = body["color_space"]?.DeepClone() ?? "Oklaba";
        JsonObject made = kind switch
        {
            GradientKind.Linear => new JsonObject { ["color_space"] = space, ["angle"] = (float)Math.PI, ["stops"] = stops },
            GradientKind.Radial => new JsonObject { ["color_space"] = space, ["position"] = Center(body), ["shape"] = "ClosestCorner", ["stops"] = stops },
            _ => new JsonObject { ["color_space"] = space, ["start"] = 0f, ["position"] = Center(body), ["stops"] = stops },
        };
        return new JsonObject { [kind.ToString()] = made };
    });

    /// <summary>Gives a linear gradient its angle, or a conic one where it starts, in degrees: zero up, turning clockwise.</summary>
    public bool SetDegrees(int gradient, double degrees) => Edit(gradient, "gradient angle", (name, body) =>
    {
        string? field = name switch { "Linear" => "angle", "Conic" => "start", _ => null };
        if (field is null || !double.IsFinite(degrees))
        {
            return null;
        }

        body[field] = (float)(degrees * Math.PI / 180d);
        return Whole(name, body);
    });

    /// <summary>Puts a radial or conic gradient's center at <paramref name="x"/> across and <paramref name="y"/> down, each from zero to one.</summary>
    public bool SetCenter(int gradient, double x, double y) => Edit(gradient, "gradient center", (name, body) =>
    {
        if (name == "Linear" || !double.IsFinite(x) || !double.IsFinite(y))
        {
            return null;
        }

        body["position"] = new JsonObject
        {
            ["anchor"] = new JsonArray((float)(Math.Clamp(x, 0d, 1d) - 0.5d), (float)(Math.Clamp(y, 0d, 1d) - 0.5d)),
            ["x"] = new JsonObject { ["Px"] = 0f },
            ["y"] = new JsonObject { ["Px"] = 0f },
        };
        return Whole(name, body);
    });

    /// <summary>Gives a radial gradient the shape <paramref name="shape"/>, one of <see cref="Shapes"/>: a circle or an ellipse reaching halfway.</summary>
    public bool SetShape(int gradient, string shape) => Edit(gradient, "gradient shape", (name, body) =>
    {
        if (name != "Radial" || !Shapes.Contains(shape))
        {
            return null;
        }

        body["shape"] = shape switch
        {
            "Circle" => new JsonObject { ["Circle"] = new JsonObject { ["Percent"] = 50f } },
            "Ellipse" => new JsonObject { ["Ellipse"] = new JsonArray(new JsonObject { ["Percent"] = 50f }, new JsonObject { ["Percent"] = 50f }) },
            _ => shape,
        };
        return Whole(name, body);
    });

    /// <summary>Mixes <paramref name="gradient"/>'s stops in <paramref name="space"/>, one of <see cref="Spaces"/>.</summary>
    public bool SetSpace(int gradient, string space) => Edit(gradient, "gradient color space", (name, body) =>
    {
        if (!Spaces.Contains(space))
        {
            return null;
        }

        body["color_space"] = space;
        return Whole(name, body);
    });

    /// <summary>Adds a stop at <paramref name="at"/>, the color the gradient is there, every stop placed where it is drawn.</summary>
    public bool AddStop(int gradient, double at) => Edit(gradient, "gradient stop added", (name, body) =>
    {
        if (!double.IsFinite(at) || body["stops"] is not JsonArray stops)
        {
            return null;
        }

        at = Math.Clamp(at, 0d, 1d);
        GradientStop[] placed = Placed(name, body);
        LinearColor color = ColorAt(placed, at);
        Place(name, stops, placed);
        int into = Array.FindIndex(placed, stop => stop.At > at);
        JsonObject added = name == "Conic"
            ? new JsonObject { ["color"] = Color(color), ["angle"] = (float)(at * Math.Tau), ["hint"] = 0.5f }
            : new JsonObject { ["color"] = Color(color), ["point"] = Percent(at), ["hint"] = 0.5f };
        stops.Insert(into < 0 ? stops.Count : into, added);
        return Whole(name, body);
    });

    /// <summary>
    /// Moves stop <paramref name="stop"/> of <paramref name="gradient"/> to <paramref name="at"/>,
    /// every stop placed where it is drawn and kept in the order they are along it.
    /// </summary>
    /// <returns>Where the stop is in the order after it moved, or null where nothing was asked of the world.</returns>
    public int? MoveStop(int gradient, int stop, double at)
    {
        int? now = null;
        Edit(gradient, "gradient stop moved", (name, body) =>
        {
            if (!double.IsFinite(at) || body["stops"] is not JsonArray stops || stop < 0 || stop >= stops.Count)
            {
                return null;
            }

            GradientStop[] placed = Placed(name, body);
            placed[stop] = placed[stop] with { At = Math.Clamp(at, 0d, 1d), Placed = true };
            Place(name, stops, placed);
            JsonNode moved = stops[stop]!;
            List<(JsonNode Node, double At)> ordered = [.. stops.Select((node, index) => (node!, placed[index].At)).OrderBy(each => each.At)];
            stops.Clear();
            foreach ((JsonNode node, _) in ordered)
            {
                stops.Add(node.DeepClone());
            }

            now ??= ordered.FindIndex(each => ReferenceEquals(each.Node, moved));
            return Whole(name, body);
        });
        return now;
    }

    /// <summary>Takes stop <paramref name="stop"/> away from <paramref name="gradient"/>; the last <see cref="FewestStops"/> of one stay.</summary>
    public bool RemoveStop(int gradient, int stop) => Edit(gradient, "gradient stop taken away", (name, body) =>
    {
        if (body["stops"] is not JsonArray stops || stops.Count <= FewestStops || stop < 0 || stop >= stops.Count)
        {
            return null;
        }

        stops.RemoveAt(stop);
        return Whole(name, body);
    });

    /// <summary>Gives stop <paramref name="stop"/> of <paramref name="gradient"/> the color <paramref name="color"/>.</summary>
    public bool SetStopColor(int gradient, int stop, LinearColor color) => Edit(gradient, "gradient stop color", (name, body) =>
    {
        if (body["stops"] is not JsonArray stops || stop < 0 || stop >= stops.Count || stops[stop] is not JsonObject held)
        {
            return null;
        }

        held["color"] = Color(color);
        return Whole(name, body);
    });

    /// <summary>Adds a gradient after the others, drawn over them, as one is made.</summary>
    public bool AddGradient() => EditAll("gradient added", list =>
    {
        list.Add(JsonNode.Parse(Starting));
        return true;
    });

    /// <summary>Takes gradient <paramref name="gradient"/> away; the last one stays, taken away with the layer.</summary>
    public bool RemoveGradient(int gradient) => EditAll("gradient taken away", list =>
    {
        if (list.Count < 2 || gradient < 0 || gradient >= list.Count)
        {
            return false;
        }

        list.RemoveAt(gradient);
        return true;
    });

    /// <summary>
    /// Stop <paramref name="stop"/>'s color of <paramref name="gradient"/>, as a color picked as
    /// any is: picked, given to the stop. The same one while the stop is, so a picker open on it
    /// stays open.
    /// </summary>
    public ColorViewModel? StopColor(int gradient, int stop)
    {
        if (Gradients is not { } gradients || gradient < 0 || gradient >= gradients.Count || stop < 0 || stop >= gradients[gradient].Stops.Count)
        {
            return null;
        }

        LinearColor now = gradients[gradient].Stops[stop].Color;
        if (_colors.TryGetValue((gradient, stop), out ColorViewModel? held))
        {
            held.Update(now);
            return held;
        }

        var made = new ColorViewModel($"stop{stop}", now, color => SetStopColor(gradient, stop, color), alpha: true, computed: Computed, held: holding => Editing = holding);
        _colors[(gradient, stop)] = made;
        return made;
    }

    /// <inheritdoc/>
    internal override void Refresh()
    {
        IReadOnlyList<GradientShown> gradients = Gradients;
        foreach (((int gradient, int stop), ColorViewModel color) in _colors)
        {
            if (gradient < gradients.Count && stop < gradients[gradient].Stops.Count)
            {
                color.Update(gradients[gradient].Stops[stop].Color);
            }
        }
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<GradientsRow>().Any(peer => !JsonText.Same.Equals(peer.Choice.Value, Choice.Value));
        if (mixed != Mixed)
        {
            Mixed = mixed;
            Notify(nameof(Mixed));
        }
    }

    /// <summary>The gradients a list holds, as Bevy writes it; none where it is not one.</summary>
    internal static IReadOnlyList<GradientShown> Read(string value)
    {
        if (Parsed(value) is not { } list)
        {
            return [];
        }

        var gradients = new List<GradientShown>(list.Count);
        foreach (JsonNode? each in list)
        {
            if (each is not JsonObject { Count: 1 } one || one.First().Value is not JsonObject body)
            {
                continue;
            }

            string name = one.First().Key;
            GradientKind kind = name switch { "Radial" => GradientKind.Radial, "Conic" => GradientKind.Conic, _ => GradientKind.Linear };
            double degrees = (Number(body[name == "Conic" ? "start" : "angle"]) ?? 0d) * 180d / Math.PI;
            JsonArray? anchor = body["position"]?["anchor"] as JsonArray;
            double x = (Number(anchor?[0]) ?? 0d) + 0.5d;
            double y = (Number(anchor?[1]) ?? 0d) + 0.5d;
            string shape = body["shape"] switch
            {
                JsonValue word => word.GetValue<string>(),
                JsonObject held when held.Count == 1 => held.First().Key,
                _ => string.Empty,
            };
            gradients.Add(new GradientShown(kind, body["color_space"]?.GetValue<string>() ?? "Oklaba", name == "Radial" ? 0d : degrees, x, y, name == "Radial" ? shape : string.Empty, Placed(name, body)));
        }

        return gradients;
    }

    /// <summary>
    /// Each stop of a gradient, where it is drawn: where it is set, or between the stops either side
    /// where it is not - the first at the start and the last at the end where they are not - as a
    /// browser places them.
    /// </summary>
    private static GradientStop[] Placed(string name, JsonObject body)
    {
        JsonArray stops = body["stops"] as JsonArray ?? [];
        var placed = new GradientStop[stops.Count];
        for (int at = 0; at < stops.Count; at++)
        {
            JsonNode? stop = stops[at];
            double? set = name == "Conic"
                ? Number(stop?["angle"]) is { } angle ? angle / Math.Tau : null
                : stop?["point"] is JsonObject { Count: 1 } point && point.First().Key == "Percent" ? Number(point.First().Value) / 100d : null;
            placed[at] = new GradientStop(ColorOf(stop?["color"]), set ?? double.NaN, set is not null);
        }

        // Unset ends at the ends; unset between, evenly between the set either side.
        if (placed.Length > 0 && !placed[0].Placed)
        {
            placed[0] = placed[0] with { At = 0d };
        }

        if (placed.Length > 1 && !placed[^1].Placed)
        {
            placed[^1] = placed[^1] with { At = 1d };
        }

        for (int at = 0; at < placed.Length; at++)
        {
            if (!double.IsNaN(placed[at].At))
            {
                continue;
            }

            int before = at - 1;
            int after = Array.FindIndex(placed, at, stop => !double.IsNaN(stop.At));
            double from = placed[before].At;
            double to = placed[after].At;
            for (int between = at; between < after; between++)
            {
                placed[between] = placed[between] with { At = from + ((to - from) * (between - before) / (after - before)) };
            }
        }

        return placed;
    }

    /// <summary>Sets every stop of a gradient where it is drawn.</summary>
    private static void Place(string name, JsonArray stops, GradientStop[] placed)
    {
        for (int at = 0; at < stops.Count && at < placed.Length; at++)
        {
            if (stops[at] is not JsonObject stop)
            {
                continue;
            }

            if (name == "Conic")
            {
                stop["angle"] = (float)(placed[at].At * Math.Tau);
            }
            else
            {
                stop["point"] = Percent(placed[at].At);
            }
        }
    }

    /// <summary>The color a gradient is at <paramref name="at"/>, between the stops either side, mixed as light adds up.</summary>
    private static LinearColor ColorAt(GradientStop[] placed, double at)
    {
        if (placed.Length == 0)
        {
            return new LinearColor(1d, 1d, 1d, 1d);
        }

        GradientStop[] ordered = [.. placed.OrderBy(stop => stop.At)];
        if (at <= ordered[0].At)
        {
            return ordered[0].Color;
        }

        for (int next = 1; next < ordered.Length; next++)
        {
            if (at <= ordered[next].At)
            {
                (LinearColor a, LinearColor b) = (ordered[next - 1].Color, ordered[next].Color);
                double span = ordered[next].At - ordered[next - 1].At;
                double t = span <= 0d ? 0d : (at - ordered[next - 1].At) / span;
                return new LinearColor(a.R + ((b.R - a.R) * t), a.G + ((b.G - a.G) * t), a.B + ((b.B - a.B) * t), a.A + ((b.A - a.A) * t));
            }
        }

        return ordered[^1].Color;
    }

    /// <summary>A stop's color, as the engine writes it: sRGB, as a stylesheet's colors are.</summary>
    private static JsonObject Color(LinearColor color) => new()
    {
        ["Srgba"] = new JsonObject
        {
            ["red"] = (float)ColorSpace.ToSrgb(color.R),
            ["green"] = (float)ColorSpace.ToSrgb(color.G),
            ["blue"] = (float)ColorSpace.ToSrgb(color.B),
            ["alpha"] = (float)color.A,
        },
    };

    /// <summary>A color as Bevy writes one, as light adds up; mid gray for a space other than sRGB and linear.</summary>
    private static LinearColor ColorOf(JsonNode? color)
    {
        if (color is not JsonObject { Count: 1 } one || one.First().Value is not JsonObject channels)
        {
            return new LinearColor(0.5d, 0.5d, 0.5d, 1d);
        }

        double Channel(string name) => Number(channels[name]) ?? 0d;
        return one.First().Key switch
        {
            "Srgba" => new LinearColor(ColorSpace.ToLinear(Channel("red")), ColorSpace.ToLinear(Channel("green")), ColorSpace.ToLinear(Channel("blue")), Channel("alpha")),
            "LinearRgba" => new LinearColor(Channel("red"), Channel("green"), Channel("blue"), Channel("alpha")),
            _ => new LinearColor(0.5d, 0.5d, 0.5d, Number(channels["alpha"]) ?? 1d),
        };
    }

    private static JsonObject Percent(double at) => new() { ["Percent"] = (float)(Math.Clamp(at, 0d, 1d) * 100d) };

    /// <summary>A radial or conic gradient's position, or the middle for a linear one.</summary>
    private static JsonNode Center(JsonObject body) =>
        body["position"]?.DeepClone()
        ?? new JsonObject { ["anchor"] = new JsonArray(0f, 0f), ["x"] = new JsonObject { ["Px"] = 0f }, ["y"] = new JsonObject { ["Px"] = 0f } };

    private static JsonObject Whole(string name, JsonObject body) => new() { [name] = body.DeepClone() };

    private static double? Number(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out double number) ? number : null;

    private static JsonArray? Parsed(string value)
    {
        try
        {
            return value.Length == 0 ? null : JsonNode.Parse(value) as JsonArray;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Changes gradient <paramref name="gradient"/> on every element picked, each by its own list:
    /// <paramref name="change"/> gives the gradient made of its kind and its body, or null to leave it.
    /// </summary>
    private bool Edit(int gradient, string what, Func<string, JsonObject, JsonObject?> change) => EditAll(what, list =>
    {
        if (gradient < 0 || gradient >= list.Count || list[gradient] is not JsonObject { Count: 1 } one || one.First().Value is not JsonObject body)
        {
            return false;
        }

        if (change(one.First().Key, (JsonObject)body.DeepClone()) is not { } made)
        {
            return false;
        }

        list[gradient] = made;
        return true;
    });

    /// <summary>Changes the list on every element picked, each its own, as one change.</summary>
    /// <remarks>The picked are changed across, which gathers them (<see cref="ChoiceViewModel.Picked"/>).</remarks>
    private bool EditAll(string what, Func<JsonArray, bool> change)
    {
        bool done = false;
        Choice.Picked(each =>
        {
            if (Parsed(each.Value) is { } list && change(list))
            {
                done |= each.Write(list.ToJsonString(), what);
            }
        });
        return done;
    }
}
