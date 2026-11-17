using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// An element's gradients as their rows read and write them: Bevy's list, each gradient's kind,
/// angle, center, shape and color space, and its stops placed along it, added, moved, taken away
/// and given a color — each one change of every element picked.
/// </summary>
public sealed class GradientRowsTests
{
    private const ulong A = 1;
    private const ulong B = 2;

    private const string White = "{\"Srgba\":{\"red\":1.0,\"green\":1.0,\"blue\":1.0,\"alpha\":1.0}}";
    private const string Black = "{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":1.0}}";

    /// <summary>Bevy's list of gradients, as the engine describes it: kept whole, no variants.</summary>
    private static readonly ComponentChoice List = new("0", []);

    private static string Linear(string stops, double angle = 0d) =>
        $"{{\"Linear\":{{\"color_space\":\"Oklaba\",\"angle\":{angle.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"stops\":[{stops}]}}}}";

    private static string Stop(string color, string point = "\"Auto\"") => $"{{\"color\":{color},\"point\":{point},\"hint\":0.5}}";

    private static ComponentSnapshot Gradients(string list) =>
        Snapshots.Undescribed(20, "BackgroundGradient", 24) with { Choices = [new ChoiceSnapshot(List, list)] };

    private static InspectorViewModel Inspecting(string list, string? other = null)
    {
        var inspector = new InspectorViewModel();
        if (other is not null)
        {
            inspector.Inspect(A, [B]);
        }

        ComponentSnapshot node = Snapshots.Undescribed(9, "Node", 64);
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2)], selected: A, components: [node, Gradients(list)]) with
        {
            Also = other is null ? [] : [new InspectionSnapshot(1, B, 2, 0, [], [node, Gradients(other)])],
        });
        return inspector;
    }

    private static GradientsRow Row(InspectorViewModel inspector) =>
        inspector.Sections.Single(section => section.Title == "Node").Rows!.OfType<LayerRow>()
            .Single(layer => layer.Code == "BackgroundGradient").Rows.OfType<GradientsRow>().Single();

    private static List<string> Written(InspectorViewModel inspector)
    {
        List<string> written = [];
        inspector.Changed += change =>
        {
            foreach (Change each in change is ManyChange many ? many.Changes : [change])
            {
                if (each is ChoiceChange chosen)
                {
                    written.Add(chosen.After);
                }
            }
        };

        return written;
    }

    private static JsonObject Body(string list, int gradient = 0) =>
        (JsonObject)((JsonObject)JsonNode.Parse(list)![gradient]!).First().Value!;

    /// <summary>
    /// A list is read as its gradients: a linear one's angle in degrees, its stops placed where
    /// they are set and those left between placed evenly; a radial one's center and shape; a conic
    /// one's start and its stops round it.
    /// </summary>
    [Fact]
    public void AListIsReadAsItsGradients()
    {
        string list = "[" + Linear($"{Stop(White)},{Stop(Black, "{\"Percent\":50.0}")},{Stop(White)},{Stop(Black)}", Math.PI / 2d) + "," +
            "{\"Radial\":{\"color_space\":\"Srgba\",\"position\":{\"anchor\":[0.25,-0.5],\"x\":{\"Px\":0.0},\"y\":{\"Px\":0.0}},\"shape\":{\"Circle\":{\"Percent\":50.0}},\"stops\":[" + Stop(White) + "]}}," +
            "{\"Conic\":{\"color_space\":\"Oklaba\",\"start\":3.1415927,\"position\":{\"anchor\":[0.0,0.0],\"x\":{\"Px\":0.0},\"y\":{\"Px\":0.0}},\"stops\":[{\"color\":" + White + ",\"angle\":null,\"hint\":0.5},{\"color\":" + Black + ",\"angle\":1.5707964,\"hint\":0.5}]}}]";
        IReadOnlyList<GradientShown> gradients = Row(Inspecting(list)).Gradients;

        Assert.Equal([GradientKind.Linear, GradientKind.Radial, GradientKind.Conic], gradients.Select(gradient => gradient.Kind));
        Assert.Equal(90d, gradients[0].Degrees, 3);
        Assert.Equal([0d, 0.5d, 0.75d, 1d], gradients[0].Stops.Select(stop => Math.Round(stop.At, 4)));
        Assert.Equal([false, true, false, false], gradients[0].Stops.Select(stop => stop.Placed));
        Assert.Equal(new LinearColor(0d, 0d, 0d, 1d), gradients[0].Stops[1].Color);
        Assert.Equal(("Srgba", 0.75d, 0d, "Circle"), (gradients[1].Space, gradients[1].CenterX, gradients[1].CenterY, gradients[1].Shape));
        Assert.Equal(180d, gradients[2].Degrees, 3);
        Assert.Equal([0d, 0.25d], gradients[2].Stops.Select(stop => Math.Round(stop.At, 4)));
        Assert.Empty(Row(Inspecting("[]")).Gradients);

        // A color in sRGB is read as light adds up, and one in linear as it is.
        const string Gray = "{\"Srgba\":{\"red\":0.5,\"green\":0.5,\"blue\":0.5,\"alpha\":1.0}}";
        const string Linear50 = "{\"LinearRgba\":{\"red\":0.5,\"green\":0.5,\"blue\":0.5,\"alpha\":1.0}}";
        IReadOnlyList<GradientStop> grays = Row(Inspecting("[" + Linear($"{Stop(Gray)},{Stop(Linear50)}") + "]")).Gradients[0].Stops;
        Assert.Equal(ColorSpace.ToLinear(0.5d), grays[0].Color.R, 6);
        Assert.Equal(0.5d, grays[1].Color.R, 6);
    }

    /// <summary>
    /// A stop added where the bar is clicked takes the color the gradient is there and places every
    /// stop where it is drawn; one moved past another is put in order, saying where it went; one taken
    /// away goes, and the last two stay; and one given a color has it, written in sRGB.
    /// </summary>
    [Fact]
    public void StopsAreAddedMovedTakenAwayAndColored()
    {
        InspectorViewModel inspector = Inspecting("[" + Linear($"{Stop(White)},{Stop(Black)}") + "]");
        GradientsRow row = Row(inspector);
        List<string> written = Written(inspector);

        Assert.True(row.AddStop(0, 0.5d));
        JsonArray stops = (JsonArray)Body(written[^1])["stops"]!;
        Assert.Equal(3, stops.Count);
        Assert.Equal([0f, 50f, 100f], stops.Select(stop => stop!["point"]!["Percent"]!.GetValue<float>()));
        Assert.Equal(ColorSpace.ToSrgb(0.5d), stops[1]!["color"]!["Srgba"]!["red"]!.GetValue<float>(), 3);

        inspector = Inspecting(written[^1]);
        row = Row(inspector);
        written = Written(inspector);
        Assert.Equal(1, row.MoveStop(0, 0, 0.75d));
        Assert.Equal([50f, 75f, 100f], ((JsonArray)Body(written[^1])["stops"]!).Select(stop => stop!["point"]!["Percent"]!.GetValue<float>()));
        Assert.Null(row.MoveStop(0, 9, 0.5d));

        Assert.True(row.RemoveStop(0, 1));
        Assert.Equal(2, ((JsonArray)Body(written[^1])["stops"]!).Count);
        Assert.False(row.RemoveStop(0, 0));
        Assert.Equal(2, ((JsonArray)Body(written[^1])["stops"]!).Count);

        Assert.True(row.SetStopColor(0, 0, new LinearColor(1d, 0d, 0d, 0.5d)));
        JsonNode color = ((JsonArray)Body(written[^1])["stops"]!)[0]!["color"]!["Srgba"]!;
        Assert.Equal((1f, 0f, 0.5f), (color["red"]!.GetValue<float>(), color["green"]!.GetValue<float>(), color["alpha"]!.GetValue<float>()));
        ColorViewModel picked = row.StopColor(0, 0)!;
        Assert.Same(picked, row.StopColor(0, 0));
        Assert.Null(row.StopColor(0, 9));
    }

    /// <summary>
    /// A gradient's kind changed keeps its stops — positions turned into angles round a conic one —
    /// and its color space; its angle is written in radians, its center as Bevy's anchor, its shape
    /// and space by Bevy's names; a gradient added is drawn over the rest, and one taken away goes,
    /// the last staying.
    /// </summary>
    [Fact]
    public void AGradientsKindAngleCenterShapeAndSpaceAreSet()
    {
        InspectorViewModel inspector = Inspecting("[" + Linear($"{Stop(White)},{Stop(Black, "{\"Percent\":50.0}")}") + "]");
        GradientsRow row = Row(inspector);
        List<string> written = Written(inspector);

        Assert.True(row.SetKind(0, GradientKind.Conic));
        JsonObject conic = (JsonObject)((JsonArray)JsonNode.Parse(written[^1])!)[0]!;
        Assert.Equal("Conic", conic.First().Key);
        JsonArray turned = (JsonArray)conic["Conic"]!["stops"]!;
        Assert.Null(turned[0]!["angle"]);
        Assert.Equal(Math.PI, turned[1]!["angle"]!.GetValue<float>(), 3);
        Assert.Equal("Oklaba", conic["Conic"]!["color_space"]!.GetValue<string>());

        inspector = Inspecting(written[^1]);
        row = Row(inspector);
        written = Written(inspector);
        Assert.True(row.SetDegrees(0, 90d));
        Assert.Equal(Math.PI / 2d, Body(written[^1])["start"]!.GetValue<float>(), 3);
        Assert.True(row.SetCenter(0, 1d, 0.25d));
        Assert.Equal([0.5f, -0.25f], ((JsonArray)Body(written[^1])["position"]!["anchor"]!).Select(each => each!.GetValue<float>()));
        Assert.False(row.SetShape(0, "Circle"), "a conic one has no shape");
        Assert.True(row.SetSpace(0, "Hsla"));
        Assert.Equal("Hsla", Body(written[^1])["color_space"]!.GetValue<string>());
        Assert.False(row.SetSpace(0, "Purple"));

        inspector = Inspecting("[{\"Radial\":{\"color_space\":\"Oklaba\",\"position\":{\"anchor\":[0.0,0.0],\"x\":{\"Px\":0.0},\"y\":{\"Px\":0.0}},\"shape\":\"ClosestCorner\",\"stops\":[" + Stop(White) + "]}}]");
        row = Row(inspector);
        written = Written(inspector);
        Assert.True(row.SetShape(0, "Ellipse"));
        Assert.Equal("Ellipse", ((JsonObject)Body(written[^1])["shape"]!).First().Key);
        Assert.False(row.SetDegrees(0, 45d), "a radial one has no angle");

        Assert.True(row.AddGradient());
        JsonArray two = (JsonArray)JsonNode.Parse(written[^1])!;
        Assert.Equal(["Radial", "Linear"], two.Select(each => ((JsonObject)each!).First().Key));
        inspector = Inspecting(written[^1]);
        row = Row(inspector);
        written = Written(inspector);
        Assert.True(row.RemoveGradient(0));
        Assert.Equal(["Linear"], ((JsonArray)JsonNode.Parse(written[^1])!).Select(each => ((JsonObject)each!).First().Key));
        Assert.False(Row(Inspecting("[" + Linear(Stop(White)) + "]")).RemoveGradient(0));
    }

    /// <summary>
    /// With several picked, each is given the change by its own list, as one change; holding other
    /// gradients, they are a dash; and a gradient layer put on starts as one gradient, white to black.
    /// </summary>
    [Fact]
    public void SeveralPickedAreEachChangedAndAGradientStartsWhiteToBlack()
    {
        string one = "[" + Linear($"{Stop(White)},{Stop(Black)}") + "]";
        InspectorViewModel inspector = Inspecting(one, one);
        List<Change> changes = [];
        inspector.Changed += changes.Add;
        Assert.False(Row(inspector).Mixed);
        Assert.True(Row(inspector).SetSpace(0, "Srgba"));
        Assert.Equal([A, B], Assert.IsType<ManyChange>(Assert.Single(changes)).Changes.Cast<ChoiceChange>().Select(change => change.Entity));
        Assert.Equal("gradient color space on 2 entities", changes[0].Name);

        Assert.True(Row(Inspecting(one, "[]")).Mixed);

        var bare = new InspectorViewModel();
        bare.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: A, components: [Snapshots.Undescribed(9, "Node", 64)]));
        changes = [];
        bare.Changed += changes.Add;
        bare.Sections.Single(section => section.Title == "Node").Rows!.OfType<LayerRow>().Single(layer => layer.Code == "BackgroundGradient").Add();
        AddComponentChange added = Assert.IsType<AddComponentChange>(Assert.Single(changes));
        Assert.Equal("BackgroundGradient", added.Component);
        IReadOnlyList<GradientShown> starting = GradientsRow.Read(added.Choices!.Single().Value);
        Assert.Equal((GradientKind.Linear, 180d), (Assert.Single(starting).Kind, Math.Round(starting[0].Degrees)));
        Assert.Equal([new LinearColor(1d, 1d, 1d, 1d), new LinearColor(0d, 0d, 0d, 1d)], starting[0].Stops.Select(stop => stop.Color));
    }
}
