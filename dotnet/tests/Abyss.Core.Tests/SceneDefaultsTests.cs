using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>Two numbers of a game's own, one of which is usually left at zero.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Stride
{
    /// <summary>How far a step goes.</summary>
    public float Length;

    /// <summary>How many a second, usually none.</summary>
    public float Pace;
}

/// <summary>Numbers a game keeps written down whatever a load would start them as.</summary>
[AbyssComponent]
[SerializeAllFields]
[StructLayout(LayoutKind.Sequential)]
public partial struct Ledger
{
    /// <summary>What is owned.</summary>
    public float Gold;

    /// <summary>What is owed, usually nothing.</summary>
    public float Debt;
}

/// <summary>
/// A scene leaves out a field that holds what a load starts it as — unless a component or the
/// project says every field is written.
/// </summary>
/// <remarks>
/// What a load starts a field as is what <see cref="World.Given"/> compares it with: the transform's
/// identity, zero for a component declared here, a light's own default for Bevy's. So each of these
/// saves, and then opens what it saved in another world, and checks both what the file says and
/// what came back.
/// </remarks>
public sealed class SceneDefaultsTests
{
    private static ulong Placed(World world, Transform transform)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = transform;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private static Transform TransformOf(World world, ulong entity)
    {
        var read = new Transform();
        world.ReadComponent(entity, world.Transform().Id, MemoryMarshal.AsBytes(new Span<Transform>(ref read)));
        return read;
    }

    private static T Read<T>(World world, ulong entity, ComponentLayout layout, string field)
        where T : unmanaged
    {
        var bytes = new byte[layout.Size];
        world.ReadComponent(entity, layout.Id, bytes);
        return MemoryMarshal.Read<T>(bytes.AsSpan(layout[field].Offset));
    }

    private static SceneComponent Named(SceneEntity entity, string name) =>
        Assert.Single(entity.Components, component => component.Name == name);

    private static string[] FieldsOf(SceneComponent component) =>
        [.. component.Fields.Select(field => field.Name)];

    private static SceneCapture Whole(World world, ulong entity) =>
        SceneFile.Capture(world, [entity], AssetDatabase.Empty, PrefabSource.None, new SceneWriting { ForceSerializeAllFields = true });

    /// <summary>
    /// A transform moved along X writes where it is along X and nothing else, and a component of
    /// the game's own writes the field that is not zero; a load gives back the rest as it was.
    /// </summary>
    [Fact]
    public void AFieldThatHoldsWhatALoadStartsItAsIsLeftOut()
    {
        string json;

        using (World source = World.Create())
        {
            ComponentType<Stride> stride = Stride.Register(source);
            Transform moved = Transform.Identity;
            moved.TranslationX = 2;
            ulong entity = Placed(source, moved);
            source.AddComponent(entity, stride.Id);
            source.WriteComponent(entity, stride.Id, 0, BitConverter.GetBytes(0.5f));

            SceneCapture captured = SceneFile.Capture(source, [entity]);
            SceneEntity written = Assert.Single(captured.Document.Entities);

            Assert.Equal(["translation.x"], FieldsOf(Named(written, "Transform")));
            Assert.Equal(["Length"], FieldsOf(Named(written, "Stride")));
            Assert.Empty(captured.Notes);

            json = SceneJson.ToJson(captured.Document);
        }

        Assert.Contains(
            """
                  "transform": {
                    "translation.x": 2
                  },
            """.ReplaceLineEndings("\n"),
            json,
            StringComparison.Ordinal);

        using World target = World.Create();
        ComponentLayout arrived = target.LayoutOf(Stride.Register(target).Id)!;
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(json));
        ulong back = Assert.Single(load.Entities);

        Transform expected = Transform.Identity;
        expected.TranslationX = 2;
        Assert.Equal(expected, TransformOf(target, back));
        Assert.Equal(0.5f, Read<float>(target, back, arrived, "Length"));
        Assert.Equal(0f, Read<float>(target, back, arrived, "Pace"));
        Assert.Empty(load.Notes);
    }

    /// <summary>
    /// A transform at the origin still says it is there, and says nothing else: it comes back as the
    /// identity, its scale one, not as zeroes.
    /// </summary>
    [Fact]
    public void ATransformAtTheOriginIsWrittenEmptyAndComesBackAsTheIdentity()
    {
        string json;

        using (World source = World.Create())
        {
            ulong entity = Placed(source, Transform.Identity);
            json = SceneJson.ToJson(SceneFile.Capture(source, [entity]).Document);
        }

        Assert.Contains("\"transform\": {}", json, StringComparison.Ordinal);

        using World target = World.Create();
        ulong back = Assert.Single(SceneFile.Apply(target, SceneJson.Parse(json)).Entities);
        Assert.Equal(Transform.Identity, TransformOf(target, back));
    }

    /// <summary>
    /// A light writes the brightness somebody set, and nothing it starts as — its color, its
    /// shadows — and comes back as it was.
    /// </summary>
    [Fact]
    public void ALightWritesWhatDiffersFromWhatItStartsAs()
    {
        SceneDocument document;
        string color;
        bool shadows;

        using (World source = World.Create())
        {
            ulong entity = Placed(source, Transform.Identity);
            ComponentLayout light = source.LayoutOf("DirectionalLight");
            Assert.True(source.AddComponent(entity, light.Id));
            source.WriteComponent(entity, light.Id, light["illuminance"].Offset, BitConverter.GetBytes(1234f));
            color = source.ChoicesIn(entity, light.Id)["color"];
            shadows = Read<bool>(source, entity, light, "shadow_maps_enabled");

            SceneCapture captured = SceneFile.Capture(source, [entity]);
            Assert.Equal(["illuminance"], FieldsOf(Named(captured.Document.Entities[0], "DirectionalLight")));
            Assert.Empty(captured.Notes);
            document = SceneJson.Parse(SceneJson.ToJson(captured.Document));
        }

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, document);
        ulong lit = Assert.Single(load.Entities);
        ComponentLayout arrived = target.LayoutOf("DirectionalLight");

        Assert.Equal(1234f, Read<float>(target, lit, arrived, "illuminance"));
        Assert.Equal(color, target.ChoicesIn(lit, arrived.Id)["color"]);
        Assert.Equal(shadows, Read<bool>(target, lit, arrived, "shadow_maps_enabled"));
        Assert.Empty(load.Notes);
    }

    /// <summary>A camera, which brings its projection with it: Bevy's enum over ways to project.</summary>
    private static (ulong Entity, ComponentId Projection) Camera(World world)
    {
        ulong entity = Placed(world, Transform.Identity);
        Assert.True(world.AddComponent(entity, world.ComponentByName("Camera3d")!.Value));
        return (entity, world.ComponentByName("Projection")!.Value);
    }

    /// <summary>
    /// A camera whose field of view alone changed writes that of its projection, which is an enum,
    /// and comes back as it was; one whose planes changed writes those; and a number with
    /// serialization of its own inside the variant, its clip plane, is written whole.
    /// </summary>
    [Theory]
    [InlineData("""{"Perspective":{"fov":0.5}}""")]
    [InlineData("""{"Perspective":{"near":0.5,"far":250.0}}""")]
    [InlineData("""{"Perspective":{"near_clip_plane":[0.0,0.0,-1.0,-0.5]}}""")]
    public void AnEnumIsWrittenAsWhatDiffersOfIt(string differs)
    {
        string json;
        string whole;

        using (World source = World.Create())
        {
            (ulong entity, ComponentId projection) = Camera(source);
            source.SetChoice(entity, projection, string.Empty, differs);
            whole = source.ChoicesIn(entity, projection)[string.Empty];
            Assert.NotEqual(differs, whole);

            SceneCapture captured = SceneFile.Capture(source, [entity]);
            SceneField field = Assert.Single(Named(captured.Document.Entities[0], "Projection").Fields);
            Assert.Equal((string.Empty, differs), (field.Name, field.Choice));

            // Every field asked for writes the rest of it, less the aspect ratio Bevy works out.
            SceneField every = Assert.Single(Named(Whole(source, entity).Document.Entities[0], "Projection").Fields);
            JsonNode expected = JsonNode.Parse(whole)!;
            expected["Perspective"]!.AsObject().Remove("aspect_ratio");
            Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(every.Choice!)), every.Choice);

            json = SceneJson.ToJson(captured.Document);
        }

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(json));

        Assert.Equal(whole, target.ChoicesIn(Assert.Single(load.Entities), target.ComponentByName("Projection")!.Value)[string.Empty]);
        Assert.Empty(load.Notes);
    }

    /// <summary>
    /// A camera whose aspect ratio alone changed writes nothing of its projection, which Bevy works
    /// out again from where the camera draws, and a load gives it what a load gives; one whose
    /// field of view changed too writes that alone. Every field asked for writes every field but it.
    /// </summary>
    [Fact]
    public void AnAspectRatioIsLeftToBevy()
    {
        string json;
        string given;

        using (World source = World.Create())
        {
            (ulong entity, ComponentId projection) = Camera(source);
            given = source.ChoicesIn(entity, projection)[string.Empty];
            source.SetChoice(entity, projection, string.Empty, """{"Perspective":{"aspect_ratio":2.0}}""");
            Assert.NotEqual(given, source.ChoicesIn(entity, projection)[string.Empty]);

            SceneCapture captured = SceneFile.Capture(source, [entity]);
            Assert.DoesNotContain(captured.Document.Entities[0].Components, component => component.Name == "Projection");
            Assert.Empty(captured.Notes);
            string every = Assert.Single(Named(Whole(source, entity).Document.Entities[0], "Projection").Fields).Choice!;
            Assert.DoesNotContain("aspect_ratio", every, StringComparison.Ordinal);
            Assert.Contains("\"fov\"", every, StringComparison.Ordinal);

            json = SceneJson.ToJson(captured.Document);

            source.SetChoice(entity, projection, string.Empty, """{"Perspective":{"fov":0.5}}""");
            SceneField field = Assert.Single(Named(SceneFile.Capture(source, [entity]).Document.Entities[0], "Projection").Fields);
            Assert.Equal("""{"Perspective":{"fov":0.5}}""", field.Choice);
        }

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(json));

        Assert.Equal(given, target.ChoicesIn(Assert.Single(load.Entities), target.ComponentByName("Projection")!.Value)[string.Empty]);
        Assert.Empty(load.Notes);
    }

    /// <summary>
    /// A camera made orthographic writes what differs from Bevy's 3D orthographic projection, which
    /// choosing that variant starts it as, its <c>FromWorld</c> giving it (bevy_camera 0.19.1,
    /// <c>src/projection.rs:760-764</c>): its scale alone, or every field when every field is asked
    /// for, and never the area, which Bevy works out. It comes back orthographic, at its scale.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOrthographicProjectionIsWrittenAsWhatDiffersFromBevys(bool every)
    {
        const string Flat =
            """{"Orthographic":{"near":0.0,"far":1000.0,"viewport_origin":[0.5,0.5],"scaling_mode":"WindowSize","scale":2.0,"area":{"min":[-1.0,-1.0],"max":[1.0,1.0]}}}""";
        string json;

        using (World source = World.Create())
        {
            (ulong entity, ComponentId projection) = Camera(source);
            source.SetChoice(entity, projection, string.Empty, Flat);

            SceneCapture captured = every ? Whole(source, entity) : SceneFile.Capture(source, [entity]);
            SceneField field = Assert.Single(Named(captured.Document.Entities[0], "Projection").Fields);
            Assert.DoesNotContain("\"area\"", field.Choice, StringComparison.Ordinal);

            if (every)
            {
                Assert.Contains("\"far\":1000.0", field.Choice, StringComparison.Ordinal);
                Assert.Contains("\"scale\":2.0", field.Choice, StringComparison.Ordinal);
            }
            else
            {
                Assert.Equal("""{"Orthographic":{"scale":2.0}}""", field.Choice);
            }

            json = SceneJson.ToJson(captured.Document);
        }

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(json));
        string back = target.ChoicesIn(Assert.Single(load.Entities), target.ComponentByName("Projection")!.Value)[string.Empty];

        Assert.Empty(load.Notes);
        Assert.Equal("Orthographic", ComponentChoice.VariantOf(back));
        Assert.Contains("\"scale\":2.0", back, StringComparison.Ordinal);
    }

    /// <summary>
    /// A light's color is written whole where it differs: each of Bevy's color spaces has
    /// serialization of its own, which reads one whole.
    /// </summary>
    [Theory]
    [InlineData("""{"Srgba":{"red":0.5,"green":1.0,"blue":1.0,"alpha":1.0}}""")]
    [InlineData("""{"LinearRgba":{"red":0.25,"green":1.0,"blue":1.0,"alpha":1.0}}""")]
    public void AColorIsWrittenWhole(string color)
    {
        using World world = World.Create();
        ulong entity = Placed(world, Transform.Identity);
        ComponentLayout light = world.LayoutOf("DirectionalLight");
        Assert.True(world.AddComponent(entity, light.Id));
        world.SetChoice(entity, light.Id, "color", color);

        SceneField field = Assert.Single(Named(SceneFile.Capture(world, [entity]).Document.Entities[0], "DirectionalLight").Fields);
        Assert.Equal(("color", color), (field.Name, field.Choice));
    }

    /// <summary>
    /// A component marked <see cref="SerializeAllFieldsAttribute"/> writes every field, the one at
    /// zero included; one beside it that is not marked leaves its zero out.
    /// </summary>
    [Fact]
    public void AComponentMarkedToSerializeAllFieldsIsWrittenWhole()
    {
        using World world = World.Create();
        ComponentType<Ledger> ledger = Ledger.Register(world);
        ComponentType<Stride> stride = Stride.Register(world);
        ulong entity = Placed(world, Transform.Identity);
        world.AddComponent(entity, ledger.Id);
        world.AddComponent(entity, stride.Id);
        world.WriteComponent(entity, ledger.Id, 0, BitConverter.GetBytes(40f));
        world.WriteComponent(entity, stride.Id, 0, BitConverter.GetBytes(1f));

        Assert.True(world.SerializesAllFields(ledger.Id));
        Assert.False(world.SerializesAllFields(stride.Id));

        SceneEntity written = Assert.Single(SceneFile.Capture(world, [entity]).Document.Entities);

        Assert.Equal(["Gold", "Debt"], FieldsOf(Named(written, "Ledger")));
        Assert.Equal(["Length"], FieldsOf(Named(written, "Stride")));
        Assert.Empty(FieldsOf(Named(written, "Transform")));
    }

    /// <summary>
    /// The project's switch writes every field of every component, and what a light brings as it
    /// is — its visibility — as well; off, neither is written.
    /// </summary>
    [Fact]
    public void TheProjectsSwitchWritesEveryFieldOfEveryComponent()
    {
        using World world = World.Create();
        ulong entity = Placed(world, Transform.Identity);
        Assert.True(world.AddComponent(entity, world.LayoutOf("DirectionalLight").Id));

        SceneEntity some = Assert.Single(SceneFile.Capture(world, [entity]).Document.Entities);
        SceneCapture all = Whole(world, entity);
        SceneEntity every = Assert.Single(all.Document.Entities);

        Assert.Empty(FieldsOf(Named(some, "Transform")));
        Assert.Empty(FieldsOf(Named(some, "DirectionalLight")));
        Assert.DoesNotContain(some.Components, component => component.Name == "Visibility");

        Assert.Equal(10, Named(every, "Transform").Fields.Count);
        Assert.Contains("illuminance", FieldsOf(Named(every, "DirectionalLight")));
        Assert.Contains("color", FieldsOf(Named(every, "DirectionalLight")));
        Assert.Equal("\"Inherited\"", Assert.Single(Named(every, "Visibility").Fields).Choice);

        // And nothing more is said for it: what it could not write, it could not write either way.
        Assert.Empty(all.Notes);
    }

    /// <summary>A file written either way opens as the same entity.</summary>
    [Fact]
    public void AFileWrittenEitherWayOpensTheSame()
    {
        string some;
        string every;

        using (World source = World.Create())
        {
            Transform placed = Transform.Identity;
            placed.TranslationY = 3;
            placed.ScaleZ = 2;
            ulong entity = Placed(source, placed);
            ComponentLayout light = source.LayoutOf("DirectionalLight");
            source.AddComponent(entity, light.Id);
            source.WriteComponent(entity, light.Id, light["illuminance"].Offset, BitConverter.GetBytes(50f));
            source.AddComponent(entity, Stride.Register(source).Id);

            some = SceneJson.ToJson(SceneFile.Capture(source, [entity]).Document);
            every = SceneJson.ToJson(Whole(source, entity).Document);
        }

        Assert.True(every.Length > some.Length);

        // Opened where the game's component is declared, as an editor with the game loaded opens it.
        // Where nothing declares it, each file's Stride is kept as that file wrote it, and one that
        // left out both its fields, at zero, cannot say what they were called.
        string Reopened(string json)
        {
            using World target = World.Create();
            Stride.Register(target);
            ulong back = Assert.Single(SceneFile.Apply(target, SceneJson.Parse(json)).Entities);
            return SceneJson.ToJson(Whole(target, back).Document);
        }

        Assert.Equal(Reopened(every), Reopened(some));
    }

    /// <summary>
    /// What a load spawns a plain component with is what adding one gives it: the transform's
    /// identity, a game's zeroes, and nothing at all for Bevy's, whose own type makes it.
    /// </summary>
    [Fact]
    public void APlainComponentStartsAsAddingOneGivesIt()
    {
        using World world = World.Create();

        Transform started = MemoryMarshal.Read<Transform>(world.StartOf(world.Transform().Id));
        Assert.Equal(Transform.Identity, started);
        Assert.Equal(new byte[8], world.StartOf(Stride.Register(world).Id));

        AbyssException refused = Assert.Throws<AbyssException>(() => world.StartOf(world.LayoutOf("DirectionalLight").Id));
        Assert.Equal(AbyssStatus.ComponentNotPlainData, refused.Status);
    }

    /// <summary>
    /// The engine answers field by field, by the names the layout gives the fields and the paths it
    /// gives the enums, and says whether the load brings the component at all.
    /// </summary>
    [Fact]
    public void WhatALoadGivesIsAnsweredFieldByField()
    {
        using World world = World.Create();
        Transform moved = Transform.Identity;
        moved.ScaleY = 4;
        ulong entity = Placed(world, moved);
        ComponentId transform = world.Transform().Id;
        ComponentId light = world.LayoutOf("DirectionalLight").Id;
        world.AddComponent(entity, light);

        ComponentGiven[] given = world.Given(entity, [transform, light], [transform, light, world.LayoutOf("Visibility").Id]);

        Assert.All(given, answer => Assert.True(answer.Brought));
        Assert.DoesNotContain("scale.y", given[0].Same);
        Assert.Contains("scale.x", given[0].Same);
        Assert.Contains("color", given[1].Same);
        Assert.Contains(string.Empty, given[2].Same);
        Assert.All(given, answer => Assert.Empty(answer.Differences));

        Assert.Empty(world.Given(entity, [transform], []));
    }

    /// <summary>
    /// Of an enum that differs, the engine answers what differs: its variant, with only the fields
    /// that do. However long that is, it is answered whole.
    /// </summary>
    [Fact]
    public void WhatDiffersOfAnEnumIsAnswered()
    {
        using World world = World.Create();
        (ulong entity, ComponentId projection) = Camera(world);
        ComponentId[] roots = [world.Transform().Id, world.ComponentByName("Camera3d")!.Value];
        world.SetChoice(entity, projection, string.Empty, """{"Perspective":{"fov":1.0}}""");

        ComponentGiven answer = world.Given(entity, roots, [projection])[0];
        Assert.True(answer.Brought);
        Assert.DoesNotContain(string.Empty, answer.Same);
        Assert.Equal(new Dictionary<string, string> { [string.Empty] = """{"Perspective":{"fov":1.0}}""" }, answer.Differences);

        // Past what is first asked with, which is asked for again.
        ComponentId[] many = [.. Enumerable.Repeat(projection, 60)];
        Assert.All(world.Given(entity, roots, many), each => Assert.Equal("""{"Perspective":{"fov":1.0}}""", each.Differences[string.Empty]));
    }
}
