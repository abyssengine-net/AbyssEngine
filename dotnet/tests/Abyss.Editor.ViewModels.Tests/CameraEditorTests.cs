using System.Globalization;
using System.Text.Json;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The camera as the inspector shows it: one section, its projection as a list, Field of View in
/// degrees or Size in world units, and the clipping planes - over Bevy's three components and its
/// radians and scaling modes.
/// </summary>
public sealed class CameraEditorTests
{
    private const ulong Entity = 1;

    /// <summary>A camera's projection as the engine writes Bevy's default one, its aspect ratio worked out.</summary>
    private const string Perspective =
        """{"Perspective":{"fov":0.7853982,"aspect_ratio":1.6,"near":0.1,"far":1000.0,"near_clip_plane":[0.0,0.0,-1.0,-0.1]}}""";

    /// <summary>Bevy's 3D orthographic projection, one world unit to a pixel, before its area is worked out.</summary>
    private const string Flat =
        """{"Orthographic":{"near":0.0,"far":1000.0,"viewport_origin":[0.5,0.5],"scaling_mode":"WindowSize","scale":1.0,"area":{"min":[-1.0,-1.0],"max":[1.0,1.0]}}}""";

    private static readonly ComponentChoice Projections = new(
        string.Empty,
        [
            new ChoiceVariant(
                "Perspective",
                """{"Perspective":{"fov":0.7853982,"aspect_ratio":1.0,"near":0.1,"far":1000.0,"near_clip_plane":[0.0,0.0,-1.0,-0.1]}}"""),
            new ChoiceVariant("Orthographic", Flat),
            new ChoiceVariant("Custom", null),
        ]);

    /// <summary>What a 3D camera carries that the section shows, in an order the engine might list them.</summary>
    private static ComponentSnapshot[] Camera(string projection, ComponentChoice? projections = null) =>
    [
        Snapshots.Described(3, "Camera", 16, Snapshots.Field("order", 0, 0, FieldKind.I64)) with
        {
            Required = true,
            RequiredBy = ["Camera3d"],
        },
        Snapshots.Described(4, "Camera3d", 4, Snapshots.Field("screen_space_specular_transmission_steps", 0, 1, FieldKind.I64)),
        Snapshots.Undescribed(5, "Projection", 48) with
        {
            Choices = [new ChoiceSnapshot(projections ?? Projections, projection)],
            ComputedFields = ["Perspective.aspect_ratio", "Orthographic.area"],
            Required = true,
            RequiredBy = ["Camera3d"],
        },
    ];

    private static InspectionSnapshot Capture(long sequence, string projection) =>
        Snapshots.Of(sequence, [Snapshots.Entity(1)], selected: Entity, components: Camera(projection));

    private static (InspectorViewModel Inspector, ProjectionRow Row, List<ChoiceChange> Changes) Inspecting(string projection)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Capture(1, projection));

        List<ChoiceChange> changes = [];
        inspector.Changed += change =>
        {
            if (change is ChoiceChange chosen)
            {
                changes.Add(chosen);
            }
        };

        ProjectionRow row = Assert.IsType<ProjectionRow>(Assert.Single(inspector.Sections).Rows?[0]);
        return (inspector, row, changes);
    }

    /// <summary>An orthographic projection that sees 800 by 600 world units, kept by a scaling mode and a scale.</summary>
    private static string Orthographic(string mode, double scale) =>
        """{"Orthographic":{"near":0.0,"far":1000.0,"viewport_origin":[0.5,0.5],"scaling_mode":"""
        + mode
        + ",\"scale\":"
        + scale.ToString("0.0###", CultureInfo.InvariantCulture)
        + ""","area":{"min":[-400.0,-300.0],"max":[400.0,300.0]}}}""";

    /// <summary>The variant a value holds, and what it holds.</summary>
    private static (string Variant, JsonElement Content) Held(string value)
    {
        JsonProperty only = Assert.Single(JsonDocument.Parse(value).RootElement.EnumerateObject());
        return (only.Name, only.Value);
    }

    /// <summary>
    /// <c>Camera3d</c>, <c>Camera</c> and <c>Projection</c> are one section, Camera, whatever order the
    /// engine lists them in: the projection's rows, then the rest of the camera as it was, then the
    /// rest of <c>Camera3d</c>. A perspective camera shows its field of view in degrees, and no size.
    /// </summary>
    [Fact]
    public void TheCameraIsOneSection()
    {
        (InspectorViewModel inspector, ProjectionRow row, _) = Inspecting(Perspective);

        InspectorSection camera = Assert.Single(inspector.Sections);
        Assert.Equal("Camera", camera.Title);
        Assert.IsType<CameraEditor>(camera.Editor);
        Assert.Equal(["Camera3d", "Camera", "Projection"], camera.Components.Select(component => component.Name));
        Assert.Equal(["Projection", "Camera", "Camera3d"], camera.Rows!.Select(each => each.Label));
        Assert.Equal("Camera", Assert.IsType<FieldsRow>(camera.Rows![1]).Component.Name);
        Assert.Equal("Camera3d", Assert.IsType<FieldsRow>(camera.Rows![2]).Component.Name);

        Assert.Equal("Perspective", row.Variant);
        Assert.Equal(45, row.FieldOfView!.Value, 4);
        Assert.Null(row.Size);
        Assert.Equal((0.1, 1000.0), (row.Near!.Value, row.Far!.Value));
    }

    /// <summary>
    /// The layers a camera draws, the engine's <c>CullingMask</c> every camera has, are a row of the
    /// section after the projection's, a list of the layers to tick rather than a number; each pick is
    /// the mask written as its number.
    /// </summary>
    [Fact]
    public void TheLayersACameraDrawsAreARowToTick()
    {
        var inspector = new InspectorViewModel();
        List<FieldEdit> edits = Changes.Fields(inspector);
        inspector.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                .. Camera(Perspective),
                Snapshots.Described(9, "CullingMask", 4, Snapshots.Field("mask", 0, uint.MaxValue, FieldKind.U32)) with
                {
                    Hints = [new FieldHint("mask") { LayerMask = true }],
                    Required = true,
                    RequiredBy = ["Camera"],
                },
            ]));

        InspectorSection camera = Assert.Single(inspector.Sections);
        Assert.Equal(["Projection", "Culling Mask", "Camera", "Camera3d"], camera.Rows!.Select(each => each.Label));
        FieldViewModel mask = Assert.IsType<FieldRow>(camera.Rows![1]).Field;
        Assert.True(mask.IsLayerMask);
        Assert.Equal(uint.MaxValue, mask.LayerMask);

        Assert.True(mask.UseLayerMask(0x101));
        Assert.Equal(new FieldEdit(Entity, new ComponentId(9), 0, FieldKind.U32, FieldValue.Whole(0x101UL)), Assert.Single(edits));
        FieldViewModel order = camera.Rows!.OfType<FieldsRow>().Single(row => row.Component.Name == "Camera").Component.Fields.Single();
        Assert.Equal((false, (uint?)null), (order.IsLayerMask, order.LayerMask));
    }

    /// <summary>
    /// A camera whose projection is not Bevy's enum of them shows the fields of all three, as they
    /// come, rather than a projection with rows missing.
    /// </summary>
    [Theory]
    [InlineData("Perspective")]
    [InlineData("Orthographic")]
    public void ACameraWithoutBevysProjectionsShowsItsFields(string only)
    {
        var lens = new ComponentChoice(string.Empty, [new ChoiceVariant(only, $"{{\"{only}\":{{}}}}"), new ChoiceVariant("Pinhole", "\"Pinhole\"")]);
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: Entity, components: Camera("\"Pinhole\"", lens)));

        InspectorSection camera = Assert.Single(inspector.Sections);
        Assert.Equal("Camera", camera.Title);
        Assert.Null(camera.Rows);
    }

    /// <summary>
    /// Field of View set in degrees is written as radians, in the engine's 32-bit number, into the
    /// whole projection - its aspect ratio as it was - and named as the code names it. It is held
    /// between 0.00001 and 179 degrees.
    /// </summary>
    [Fact]
    public void FieldOfViewIsDegreesWrittenAsRadians()
    {
        (_, ProjectionRow row, List<ChoiceChange> changes) = Inspecting(Perspective);

        row.SetFieldOfView(60);

        ChoiceChange change = Assert.Single(changes);
        Assert.Equal("Projection.fov", change.Name);
        Assert.Contains("\"fov\":1.0471976", change.After, StringComparison.Ordinal);
        Assert.Contains("\"aspect_ratio\":1.6", change.After, StringComparison.Ordinal);
        Assert.Equal(60, row.FieldOfView!.Value, 4);

        row.SetFieldOfView(500);
        Assert.Equal((float)(179 * Math.PI / 180), Held(changes[^1].After).Content.GetProperty("fov").GetSingle());

        row.SetFieldOfView(-5);
        Assert.Equal((float)(0.00001 * Math.PI / 180), Held(changes[^1].After).Content.GetProperty("fov").GetSingle());

        // Not a projection that has one.
        row.SetSize(5);
        Assert.Equal(3, changes.Count);
    }

    /// <summary>
    /// Made orthographic, a camera starts at a Size of 5 - Bevy's height of 10 - rather than Bevy's
    /// one world unit to a pixel, with the clipping planes it had.
    /// </summary>
    [Fact]
    public void OrthographicStartsAtSizeFiveWithThePlanesItHad()
    {
        const string set =
            """{"Perspective":{"fov":0.7853982,"aspect_ratio":1.6,"near":0.3,"far":500.0,"near_clip_plane":[0.0,0.0,-1.0,-0.1]}}""";
        (_, ProjectionRow row, List<ChoiceChange> changes) = Inspecting(set);

        Assert.True(row.Choose("Orthographic"));

        ChoiceChange change = Assert.Single(changes);
        Assert.Equal("Projection to Orthographic", change.Name);
        (string variant, JsonElement content) = Held(change.After);
        Assert.Equal("Orthographic", variant);
        Assert.Equal(10f, content.GetProperty("scaling_mode").GetProperty("FixedVertical").GetProperty("viewport_height").GetSingle());
        Assert.Equal(1f, content.GetProperty("scale").GetSingle());
        Assert.Equal((0.3f, 500f), (content.GetProperty("near").GetSingle(), content.GetProperty("far").GetSingle()));

        Assert.Equal(5, row.Size);
        Assert.Null(row.FieldOfView);
        Assert.False(row.Choose("Orthographic"));
        Assert.False(row.Choose("Custom"));
    }

    /// <summary>
    /// Made perspective, a camera is Bevy's, with its far plane as it was; a near plane at the camera,
    /// which an orthographic one may have and a perspective one cannot draw with, is Bevy's instead.
    /// </summary>
    [Fact]
    public void PerspectiveIsBevysWithTheFarPlaneItHad()
    {
        const string flat =
            """{"Orthographic":{"near":0.0,"far":250.0,"viewport_origin":[0.5,0.5],"scaling_mode":"WindowSize","scale":1.0,"area":{"min":[-1.0,-1.0],"max":[1.0,1.0]}}}""";
        (_, ProjectionRow row, List<ChoiceChange> changes) = Inspecting(flat);

        Assert.True(row.Choose("Perspective"));

        (string variant, JsonElement content) = Held(Assert.Single(changes).After);
        Assert.Equal("Perspective", variant);
        Assert.Equal((0.1f, 250f), (content.GetProperty("near").GetSingle(), content.GetProperty("far").GetSingle()));
        Assert.Equal(45, row.FieldOfView!.Value, 4);
    }

    /// <summary>
    /// Size is half the height the camera sees: a fixed height times the scale over two, and under any
    /// other scaling mode half the height of the area Bevy worked out.
    /// </summary>
    [Theory]
    [InlineData("\"WindowSize\"", 1.0, 300.0)]
    [InlineData("{\"FixedVertical\":{\"viewport_height\":4.0}}", 0.5, 1.0)]
    [InlineData("{\"FixedVertical\":{\"viewport_height\":10.0}}", 1.0, 5.0)]
    [InlineData("{\"AutoMin\":{\"min_width\":4.0,\"min_height\":3.0}}", 1.0, 300.0)]
    public void SizeIsHalfTheHeightItSees(string mode, double scale, double size)
    {
        (_, ProjectionRow row, _) = Inspecting(Orthographic(mode, scale));

        Assert.Equal(size, row.Size);
        Assert.Null(row.FieldOfView);
    }

    /// <summary>
    /// Size set is a height Bevy keeps, over the scale a game zooms by, so it reads back as set; a
    /// scale that cannot be divided by is put back to 1.
    /// </summary>
    [Theory]
    [InlineData(0.5, 3.0, 12f, 0.5f)]
    [InlineData(1.0, 2.5, 5f, 1f)]
    [InlineData(0.0, 2.0, 4f, 1f)]
    public void SizeSetIsAHeightBevyKeeps(double scale, double size, float height, float kept)
    {
        (_, ProjectionRow row, List<ChoiceChange> changes) = Inspecting(Orthographic("\"WindowSize\"", scale));

        row.SetSize(size);

        ChoiceChange change = Assert.Single(changes);
        Assert.Equal("Projection.scaling_mode", change.Name);
        JsonElement content = Held(change.After).Content;
        Assert.Equal(height, content.GetProperty("scaling_mode").GetProperty("FixedVertical").GetProperty("viewport_height").GetSingle());
        Assert.Equal(kept, content.GetProperty("scale").GetSingle());
        Assert.Equal(size, row.Size);
    }

    /// <summary>
    /// Near and Far are set in whichever projection holds them; a projection the engine could not
    /// write out shows none of its numbers and takes no edit.
    /// </summary>
    [Fact]
    public void ThePlanesAreSetInWhicheverProjectionHoldsThem()
    {
        (_, ProjectionRow row, List<ChoiceChange> changes) = Inspecting(Flat);

        row.SetNear(-5);
        row.SetFar(40);

        Assert.Equal(["Projection.near", "Projection.far"], changes.Select(change => change.Name));
        JsonElement content = Held(changes[^1].After).Content;
        Assert.Equal((-5f, 40f), (content.GetProperty("near").GetSingle(), content.GetProperty("far").GetSingle()));
        Assert.Equal((-5.0, 40.0), (row.Near!.Value, row.Far!.Value));

        (_, ProjectionRow custom, List<ChoiceChange> none) = Inspecting(string.Empty);
        Assert.Null(custom.Variant);
        Assert.Null(custom.FieldOfView);
        Assert.Null(custom.Size);
        Assert.Null(custom.Near);
        Assert.Null(custom.Far);

        custom.SetNear(1);
        custom.SetFieldOfView(30);
        custom.SetSize(2);
        Assert.Empty(none);
    }

    /// <summary>
    /// While somebody is choosing or dragging, what the world says does not move the projection
    /// under them; letting go shows it.
    /// </summary>
    [Fact]
    public void ChoosingOrDraggingHoldsTheProjection()
    {
        (InspectorViewModel inspector, ProjectionRow row, _) = Inspecting(Perspective);

        row.Editing = true;
        inspector.Apply(Capture(2, Flat));
        Assert.Equal("Perspective", row.Variant);

        row.Editing = false;
        Assert.Equal("Orthographic", row.Variant);
        Assert.Equal(1, row.Size);
    }

    /// <summary>
    /// Add Component offers the camera once, as Camera: Bevy's <c>Camera</c> and <c>Projection</c>
    /// come with <c>Camera3d</c>, and a second "Camera" beside it would be Bevy's alone, which draws
    /// nothing. A 2D camera is offered as Camera 2D; and neither to an entity that is a camera already.
    /// </summary>
    [Fact]
    public void AddComponentOffersTheCameraOnce()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: Entity, components: []) with
        {
            Addable =
            [
                new("Camera", "bevy_camera"),
                new("Camera2d", "bevy_camera"),
                new("Camera3d", "bevy_camera"),
                new("Projection", "bevy_camera"),
                new("Transform", "bevy_transform"),
            ],
        });

        Assert.Equal(
            [("Camera", "Camera3d"), ("Camera 2D", "Camera2d"), ("Transform", "Transform")],
            inspector.AddComponent.Results.Select(entry => (entry.Title, entry.Component)));

        // An entity that is a camera is offered neither: it cannot be a 2D camera and a 3D one.
        var camera = new InspectorViewModel();
        camera.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: Entity, components: [Snapshots.Undescribed(3, "Camera", 8)]) with
        {
            Addable = [new("Camera2d", "bevy_camera"), new("Camera3d", "bevy_camera"), new("Transform", "bevy_transform")],
        });
        Assert.Equal(["Transform"], camera.AddComponent.Results.Select(entry => entry.Component));
    }

    /// <summary>
    /// A camera's section holds how it draws, which Bevy gives every camera as it is made: MSAA,
    /// Tonemapping and Deband Dither, each a list, and a 3D camera's Color Grading under its heading;
    /// none of them a section of its own.
    /// </summary>
    [Fact]
    public void ACamerasSectionHoldsHowItDraws()
    {
        static ComponentSnapshot Whole(uint id, string name, params string[] variants) =>
            Snapshots.Undescribed(id, name, 4) with
            {
                Choices = [new ChoiceSnapshot(new ComponentChoice(string.Empty, [.. variants.Select(variant => new ChoiceVariant(variant, $"\"{variant}\""))]), $"\"{variants[0]}\"")],
                Required = true,
            };

        ComponentSnapshot[] drawing =
        [
            Whole(6, "Msaa", "Sample4", "Off"),
            Whole(7, "Tonemapping", "TonyMcMapface", "None"),
            Whole(8, "DebandDither", "Enabled", "Disabled"),
        ];
        ComponentSnapshot graded = Snapshots.Described(9, "ColorGrading", 4, Snapshots.Field("global.exposure", 0, 0, FieldKind.F32)) with { Required = true };

        foreach (bool threeD in new[] { true, false })
        {
            var inspector = new InspectorViewModel();
            inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: Entity, components: [.. Camera(Perspective), .. drawing, .. threeD ? [graded] : Array.Empty<ComponentSnapshot>()]));

            InspectorSection camera = Assert.Single(inspector.Sections);
            Assert.Equal("Camera", camera.Title);
            Assert.Equal(["MSAA", "Tonemapping", "Deband Dither"], camera.Rows!.OfType<ChoiceRow>().Select(row => row.Label));
            Assert.Equal(threeD ? ["Color Grading"] : [], camera.Rows!.OfType<FieldsRow>().Select(row => row.Heading).OfType<string>());
        }
    }
}
