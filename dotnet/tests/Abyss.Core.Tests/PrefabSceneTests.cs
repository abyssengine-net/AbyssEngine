using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Text.Json.Nodes;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A prefab instanced into a real world, and folded back into a reference on the way out.
/// </summary>
/// <remarks>
/// <b>What the document tests cannot check is that the world agrees.</b> Expanding an instance is
/// arithmetic on a document and is tested as such; these are about the two ends of it — that the
/// entities really get spawned and parented, that the root is marked with where it came from, and
/// that a capture afterwards writes one line rather than the subtree it is looking at.
/// </remarks>
public sealed class PrefabSceneTests : IDisposable
{
    /// <summary>Prefabs a test wrote, found by the identity it was given.</summary>
    private sealed class Shelf : IPrefabSource
    {
        private readonly Dictionary<AssetGuid, SceneDocument> _held = [];

        public AssetGuid Add(SceneDocument prefab)
        {
            var id = new AssetGuid(Guid.NewGuid());
            _held[id] = prefab;
            return id;
        }

        public void Put(AssetGuid id, SceneDocument prefab) => _held[id] = prefab;

        public SceneDocument? Open(AssetGuid id, string? path, out string why)
        {
            if (_held.TryGetValue(id, out SceneDocument? found))
            {
                why = string.Empty;
                return found;
            }

            why = "nothing on this shelf has that identity";
            return null;
        }
    }

    private readonly Shelf _shelf = new();
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    /// <summary>A world that knows the components these scenes name.</summary>
    private World Ready()
    {
        World world = World.Create();
        _worlds.Add(world);

        world.Transform();
        world.GlobalTransform();

        return world;
    }

    private static SceneComponent Placed(double x, double y, double z) =>
        new()
        {
            Name = "Transform",
            Fields =
            [
                new SceneField("translation.x", [x]),
                new SceneField("translation.y", [y]),
                new SceneField("translation.z", [z]),
                new SceneField("rotation.x", [0]),
                new SceneField("rotation.y", [0]),
                new SceneField("rotation.z", [0]),
                new SceneField("rotation.w", [1]),
                new SceneField("scale.x", [1]),
                new SceneField("scale.y", [1]),
                new SceneField("scale.z", [1]),
            ],
        };

    /// <summary>What the lamp's three entities are called inside its own document.</summary>
    /// <remarks>
    /// <b>Written down rather than generated, because these are what the overrides point at.</b> A
    /// real prefab's names are minted when it is first saved; a test's are chosen so that a reader
    /// can see which entity an override is about without following anything.
    /// </remarks>
    private const ulong LampRoot = 1001;
    private const ulong Bulb = 1002;
    private const ulong Shade = 1003;

    /// <summary>A lamp: a placed root with two children hanging off it.</summary>
    private AssetGuid Lamp() => _shelf.Add(LampDocument());

    /// <summary>The lamp's own document.</summary>
    private static SceneDocument LampDocument()
    {
        var prefab = new SceneDocument();

        prefab.Entities.Add(new SceneEntity { Id = LampRoot, Name = "Lamp", Components = [Placed(0, 1, 0)] });
        prefab.Entities.Add(new SceneEntity { Id = Bulb, Name = "Bulb", Parent = 0, Components = [Placed(0, 2, 0)] });
        prefab.Entities.Add(new SceneEntity { Id = Shade, Name = "Shade", Parent = 0, Components = [Placed(0, 3, 0)] });

        return prefab;
    }

    private static SceneDocument Scene(AssetGuid prefab, params SceneEntity[] entities)
    {
        var scene = new SceneDocument();

        scene.Assets.Add(new SceneAsset
        {
            Name = "lamp",
            Kind = SceneAssetKind.Prefab,
            Path = "prefabs/lamp.prefab",
            Guid = prefab,
        });

        scene.Entities.AddRange(entities);
        return scene;
    }

    /// <summary>An instance spawns the prefab's entities, parented and placed.</summary>
    [Fact]
    public void AnInstanceBuildsThePrefabsEntities()
    {
        World world = Ready();
        AssetGuid lamp = Lamp();

        SceneLoad loaded = SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity { Prefab = "lamp", Components = [Placed(7, 1, 0)] }),
            world.CreateScene(),
            AssetDatabase.Empty,
            _shelf);

        Assert.Empty(loaded.Notes);
        Assert.Equal(3, loaded.Entities.Count);

        ulong root = loaded.Named["Lamp"];
        Assert.Equal(root, world.ParentOf(loaded.Named["Bulb"]));
        Assert.Equal(root, world.ParentOf(loaded.Named["Shade"]));

        // The override reached the world; the fields it said nothing about did not.
        ComponentType<Transform> transform = world.Transform();
        var placed = new Transform();
        world.ReadComponent(root, transform.Id, System.Runtime.InteropServices.MemoryMarshal.AsBytes(
            new Span<Transform>(ref placed)));

        Assert.Equal(7f, placed.TranslationX);
        Assert.Equal(1f, placed.TranslationY);
    }

    /// <summary>The root of an instance is marked with which prefab it came from.</summary>
    [Fact]
    public void TheRootIsMarkedWithItsPrefab()
    {
        World world = Ready();
        AssetGuid lamp = Lamp();

        SceneLoad loaded = SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity { Prefab = "lamp" }),
            world.CreateScene(),
            AssetDatabase.Empty,
            _shelf);

        ComponentId mark = Assert.IsType<ComponentId>(world.ComponentByName("PrefabInstance"));
        ulong root = loaded.Named["Lamp"];

        var bytes = new byte[16];
        world.ReadComponent(root, mark, bytes);

        Assert.Equal(lamp, System.Runtime.InteropServices.MemoryMarshal.Read<PrefabInstance>(bytes).Prefab);

        // And the entities the prefab supplied are not marked: one mark per instance, on the one
        // entity a capture has to recognize.
        Assert.DoesNotContain(
            world.ComponentsOf(loaded.Named["Bulb"]),
            held => held.Value == mark.Value);
    }

    /// <summary>Saving an instanced scene writes one entry, not the subtree.</summary>
    /// <remarks>
    /// <b>This is the whole feature in one assertion.</b> Three entities went into the world and
    /// one line comes back out, pointing at the prefab — so editing the lamp afterwards reaches
    /// every scene that used it.
    /// </remarks>
    [Fact]
    public void CapturingAnInstanceWritesAReference()
    {
        World world = Ready();
        AssetGuid lamp = Lamp();
        SceneId scene = world.CreateScene();

        SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity { Prefab = "lamp", Components = [Placed(7, 1, 0)] }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        SceneCapture captured = SceneFile.Capture(
            world,
            SceneFile.EntitiesIn(world, scene),
            AssetDatabase.Empty,
            _shelf);

        Assert.Single(captured.Document.Entities);

        SceneEntity written = captured.Document.Entities[0];
        Assert.NotNull(written.Prefab);

        SceneAsset reference = Assert.Single(captured.Document.Assets);
        Assert.Equal(SceneAssetKind.Prefab, reference.Kind);
        Assert.Equal(lamp, reference.Guid);
        Assert.Equal(written.Prefab, reference.Name);
    }

    /// <summary>
    /// An instance whose prefab cannot be read is still an instance: its stand-in is marked with its
    /// prefab, and saved it names the prefab where the file said it was, with what it changed and added
    /// below the prefab's root, the mesh one change draws with, and what it took off, as the file had
    /// them. Once the prefab can be read again, the saved scene builds it with all of that.
    /// </summary>
    [Fact]
    public void AnInstanceWhosePrefabCannotBeReadIsSavedAsTheInstanceItWas()
    {
        World world = Ready();
        var lamp = new AssetGuid(Guid.NewGuid());
        SceneDocument file = Scene(lamp, new SceneEntity
        {
            Id = 77,
            Prefab = "lamp",
            Components = [Placed(7, 1, 0)],
            Removed = ["Visibility"],
            Overrides =
            [
                new SceneOverride { Id = Bulb, Mesh = "cube", Components = [Placed(0, 9, 0)] },
                new SceneOverride { Id = 4242, Parent = Shade, Name = "Moth" },
            ],
        });
        file.Assets.Add(new SceneAsset { Name = "cube", Kind = SceneAssetKind.Mesh, Path = "models/cube.gltf#Mesh0/Primitive0" });
        SceneId scene = world.CreateScene();

        SceneLoad loaded = SceneFile.Apply(world, file, scene, AssetDatabase.Empty, _shelf);
        Assert.Contains(loaded.Notes, note => note.Contains("could not be built", StringComparison.Ordinal));
        ulong standIn = Assert.Single(loaded.Entities);
        Assert.Equal(lamp, SceneFile.PrefabOf(world, standIn));

        SceneDocument saved = SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document;
        SceneEntity written = Assert.Single(saved.Entities);
        SceneAsset reference = Assert.Single(saved.Assets, asset => asset.Name == written.Prefab);
        Assert.Equal((lamp, "prefabs/lamp.prefab"), (reference.Guid, reference.Path));
        Assert.Equal(["Visibility"], written.Removed);
        Assert.Equal([Bulb, 4242ul], written.Overrides.Select(change => change.Id));
        SceneAsset cube = Assert.Single(saved.Assets, asset => asset.Name == written.Overrides[0].Mesh);
        Assert.Equal("models/cube.gltf#Mesh0/Primitive0", cube.Path);
        Assert.Equal(("Moth", Shade), (written.Overrides[1].Name, written.Overrides[1].Parent));
        Assert.Contains(written.Components, component => component.Name == "Transform");

        _shelf.Put(lamp, LampDocument());
        World again = Ready();
        SceneLoad rebuilt = SceneFile.Apply(again, saved, again.CreateScene(), AssetDatabase.Empty, _shelf);
        Assert.Equal(4, rebuilt.Entities.Count);
        Assert.Equal(rebuilt.Named["Shade"], again.ParentOf(rebuilt.Named["Moth"]));
        ComponentType<Transform> transform = again.Transform();
        var placed = new Transform();
        again.ReadComponent(rebuilt.Named["Bulb"], transform.Id, MemoryMarshal.AsBytes(new Span<Transform>(ref placed)));
        Assert.Equal(9f, placed.TranslationY);
        again.ReadComponent(rebuilt.Named["Lamp"], transform.Id, MemoryMarshal.AsBytes(new Span<Transform>(ref placed)));
        Assert.Equal(7f, placed.TranslationX);
    }

    /// <summary>Only what differs from the prefab is written.</summary>
    /// <remarks>
    /// <b>The comparison has to survive the trip through an <c>f32</c>.</b> A prefab saying
    /// <c>1</c> comes back from the world as a float widened to a double, and comparing the file's
    /// text against that naively reports every field as overridden — which is a scene that has
    /// quietly stopped following its prefab.
    /// </remarks>
    [Fact]
    public void OnlyWhatDiffersIsWritten()
    {
        World world = Ready();
        AssetGuid lamp = Lamp();
        SceneId scene = world.CreateScene();

        SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity { Prefab = "lamp", Components = [Placed(7, 1, 0)] }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        SceneCapture captured = SceneFile.Capture(
            world,
            SceneFile.EntitiesIn(world, scene),
            AssetDatabase.Empty,
            _shelf);

        SceneComponent written = Assert.Single(
            captured.Document.Entities[0].Components,
            component => component.Name == "Transform");

        // Only x moved. The prefab's y of 1 and its identity rotation and scale are all the
        // prefab's, and none of them is in the file.
        SceneField only = Assert.Single(written.Fields);
        Assert.Equal("translation.x", only.Name);
        Assert.Equal(7, only.Values[0]);
    }

    /// <summary>A lamp whose root is a light, hidden or left as the light brings it.</summary>
    private AssetGuid Light(bool hidden)
    {
        var prefab = new SceneDocument();
        List<SceneComponent> components = [new() { Name = "DirectionalLight" }, Placed(0, 1, 0)];

        if (hidden)
        {
            components.Add(new() { Name = "Visibility", Fields = [new SceneField(string.Empty, [], "\"Hidden\"")] });
        }

        prefab.Entities.Add(new SceneEntity { Id = LampRoot, Name = "Lamp", Components = components });
        return _shelf.Add(prefab);
    }

    /// <summary>
    /// What a load would bring back by itself is still written of an instance where the prefab says
    /// something else: a prefab's hidden light, shown again in one instance, stays shown.
    /// </summary>
    /// <remarks>
    /// A light requires a <c>Visibility</c>, and shown is what it brings, so a scene leaves one out
    /// — except here, where leaving it out would let the prefab's hide the light again.
    /// </remarks>
    [Fact]
    public void AnInstanceSaysWhatALoadWouldBringWhereThePrefabSaysOtherwise()
    {
        World world = Ready();
        AssetGuid lamp = Light(hidden: true);
        SceneId scene = world.CreateScene();

        SceneLoad loaded = SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity { Prefab = "lamp" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        ulong root = Find(world, loaded.Entities, "Lamp");
        ComponentId visibility = world.LayoutOf("Visibility").Id;
        Assert.Equal("\"Hidden\"", world.ChoicesIn(root, visibility)[string.Empty]);

        world.SetChoice(root, visibility, string.Empty, "\"Inherited\"");

        SceneCapture captured = SceneFile.Capture(
            world,
            SceneFile.EntitiesIn(world, scene),
            AssetDatabase.Empty,
            _shelf);

        SceneComponent written = Assert.Single(
            captured.Document.Entities[0].Components,
            component => component.Name == "Visibility");
        Assert.Equal("\"Inherited\"", Assert.Single(written.Fields).Choice);
    }

    /// <summary>And where the prefab leaves it to the load, so does an instance.</summary>
    [Fact]
    public void AnInstanceLeavesToTheLoadWhatThePrefabLeavesToIt()
    {
        World world = Ready();
        AssetGuid lamp = Light(hidden: false);
        SceneId scene = world.CreateScene();

        SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity { Prefab = "lamp" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        SceneCapture captured = SceneFile.Capture(
            world,
            SceneFile.EntitiesIn(world, scene),
            AssetDatabase.Empty,
            _shelf);

        Assert.DoesNotContain(captured.Document.Entities[0].Components, component => component.Name == "Visibility");
    }

    /// <summary>A lamp whose root is a camera, its projection written as this build writes one: its near plane alone.</summary>
    private AssetGuid Lensed() => Lensed("""{"Perspective":{"near":0.5}}""");

    /// <summary>A lamp whose root is a camera, its projection written as <paramref name="projection"/>.</summary>
    private AssetGuid Lensed(string projection, string camera = "Camera3d")
    {
        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity
        {
            Id = LampRoot,
            Name = "Lamp",
            Components =
            [
                new SceneComponent { Name = camera },
                new SceneComponent { Name = "Projection", Fields = [new SceneField(string.Empty, [], projection)] },
                Placed(0, 1, 0),
            ],
        });

        return _shelf.Add(prefab);
    }

    /// <summary>
    /// An enum the prefab writes as what differs of it is no override of an instance holding what
    /// the prefab gives it. Changed further, or put back to what a load starts it as, it is written
    /// whole, and comes back as the instance held it.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("""{"Perspective":{"near":0.25}}""")]
    [InlineData("""{"Perspective":{"near":0.1}}""")]
    public void AnInstanceWritesAnEnumThePrefabWritesInPartOnlyWhereItDiffers(string? differs)
    {
        World world = Ready();
        AssetGuid lamp = Lensed();
        SceneId scene = world.CreateScene();

        SceneLoad loaded = SceneFile.Apply(world, Scene(lamp, new SceneEntity { Prefab = "lamp" }), scene, AssetDatabase.Empty, _shelf);
        ulong root = Find(world, loaded.Entities, "Lamp");
        ComponentId projection = world.ComponentByName("Projection")!.Value;
        Assert.Empty(loaded.Notes);
        Assert.Contains("\"near\":0.5", world.ChoicesIn(root, projection)[string.Empty], StringComparison.Ordinal);

        if (differs is not null)
        {
            world.SetChoice(root, projection, string.Empty, differs);
        }

        string held = world.ChoicesIn(root, projection)[string.Empty];

        SceneDocument document = SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document;
        SceneEntity instance = document.Entities[0];

        if (differs is null)
        {
            Assert.Empty(instance.Components);
            return;
        }

        // Whole, less the aspect ratio Bevy works out, which no scene writes.
        SceneComponent written = Assert.Single(instance.Components);
        Assert.Equal("Projection", written.Name);
        JsonNode whole = JsonNode.Parse(held)!;
        whole["Perspective"]!.AsObject().Remove("aspect_ratio");
        Assert.True(JsonNode.DeepEquals(whole, JsonNode.Parse(Assert.Single(written.Fields).Choice!)));

        World other = Ready();
        SceneLoad reloaded = SceneFile.Apply(other, SceneJson.Parse(SceneJson.ToJson(document)), other.CreateScene(), AssetDatabase.Empty, _shelf);
        Assert.Equal(held, other.ChoicesIn(Find(other, reloaded.Entities, "Lamp"), other.ComponentByName("Projection")!.Value)[string.Empty]);
    }

    /// <summary>
    /// A prefab written before a scene left the aspect ratio to Bevy holds its camera's, alone or
    /// beside what somebody set, and an instance of it is no override of it: untouched, or drawn at
    /// another shape, as Bevy would draw it, it writes nothing. One whose field of view changed
    /// writes its projection.
    /// </summary>
    [Theory]
    [InlineData("""{"Perspective":{"aspect_ratio":2.0}}""")]
    [InlineData("""{"Perspective":{"near":0.5,"aspect_ratio":2.0}}""")]
    public void AnInstanceIsNoOverrideOfAnAspectRatioItsPrefabHolds(string held)
    {
        World world = Ready();
        AssetGuid lamp = Lensed(held);
        SceneId scene = world.CreateScene();

        SceneLoad loaded = SceneFile.Apply(world, Scene(lamp, new SceneEntity { Prefab = "lamp" }), scene, AssetDatabase.Empty, _shelf);
        ulong root = Find(world, loaded.Entities, "Lamp");
        ComponentId projection = world.ComponentByName("Projection")!.Value;
        Assert.Contains("\"aspect_ratio\":2.0", world.ChoicesIn(root, projection)[string.Empty], StringComparison.Ordinal);

        Assert.Empty(SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document.Entities[0].Components);

        // The whole value with another shape, as Bevy draws it: a part would give the rest of a
        // perspective projection its default (see choice.rs).
        JsonNode drawn = JsonNode.Parse(world.ChoicesIn(root, projection)[string.Empty])!;
        drawn["Perspective"]!["aspect_ratio"] = 1.6;
        world.SetChoice(root, projection, string.Empty, drawn.ToJsonString());
        Assert.Empty(SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document.Entities[0].Components);

        world.SetChoice(root, projection, string.Empty, """{"Perspective":{"fov":1.0}}""");
        SceneComponent written = Assert.Single(SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document.Entities[0].Components);
        Assert.Equal("Projection", written.Name);
    }

    /// <summary>
    /// A prefab of a 2D camera made perspective, its part naming the variant and only the aspect
    /// ratio Bevy works out, overrides an instance put back to the orthographic projection a load
    /// gives it: the part says the variant, which the instance does not hold, so the instance writes
    /// its own and comes back orthographic.
    /// </summary>
    [Fact]
    public void AnInstanceOverridesAPrefabsPartNamingAnotherVariant()
    {
        World world = Ready();
        AssetGuid lamp = Lensed("""{"Perspective":{"aspect_ratio":2.0}}""", "Camera2d");
        SceneId scene = world.CreateScene();

        SceneLoad loaded = SceneFile.Apply(world, Scene(lamp, new SceneEntity { Prefab = "lamp" }), scene, AssetDatabase.Empty, _shelf);
        ulong root = Find(world, loaded.Entities, "Lamp");
        ComponentId projection = world.ComponentByName("Projection")!.Value;
        Assert.Equal("Perspective", ComponentChoice.VariantOf(world.ChoicesIn(root, projection)[string.Empty]));

        // What a 2D camera starts as, read off one made from nothing.
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong flat = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);
        Assert.True(world.AddComponent(flat, world.ComponentByName("Camera2d")!.Value));
        string given = world.ChoicesIn(flat, projection)[string.Empty];
        Assert.Equal("Orthographic", ComponentChoice.VariantOf(given));
        world.SetChoice(root, projection, string.Empty, given);

        SceneDocument document = SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document;
        SceneComponent written = Assert.Single(document.Entities[0].Components);
        Assert.Equal("Projection", written.Name);

        World other = Ready();
        SceneLoad reloaded = SceneFile.Apply(other, SceneJson.Parse(SceneJson.ToJson(document)), other.CreateScene(), AssetDatabase.Empty, _shelf);
        Assert.Empty(reloaded.Notes);
        string back = other.ChoicesIn(Find(other, reloaded.Entities, "Lamp"), other.ComponentByName("Projection")!.Value)[string.Empty];
        Assert.Equal("Orthographic", ComponentChoice.VariantOf(back));
    }

    /// <summary>A lamp written as this build writes one: its root's transform says only its height.</summary>
    private AssetGuid Sparse(double height)
    {
        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity
        {
            Id = LampRoot,
            Name = "Lamp",
            Components = [new SceneComponent { Name = "Transform", Fields = [new SceneField("translation.y", [height])] }],
        });

        return _shelf.Add(prefab);
    }

    /// <summary>
    /// A field the prefab leaves out, because a load starts it as it is, is written of an instance
    /// only where the instance holds something else: an untouched instance writes nothing, and one
    /// moved along X writes that.
    /// </summary>
    [Fact]
    public void AnInstanceWritesAFieldThePrefabLeavesOutOnlyWhereItDiffers()
    {
        World world = Ready();
        AssetGuid lamp = Sparse(1);
        SceneId scene = world.CreateScene();

        SceneLoad loaded = SceneFile.Apply(world, Scene(lamp, new SceneEntity { Prefab = "lamp" }), scene, AssetDatabase.Empty, _shelf);
        ulong root = Find(world, loaded.Entities, "Lamp");
        Assert.Equal(1f, Local(world, root).ScaleX);

        SceneEntity untouched = SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document.Entities[0];
        Assert.Empty(untouched.Components);

        Move(world, root, 7, 1, 0);

        SceneEntity moved = SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document.Entities[0];
        SceneComponent written = Assert.Single(moved.Components);
        Assert.Equal(["translation.x"], written.Fields.Select(field => field.Name));
    }

    /// <summary>
    /// An instance that puts a field back to what a load starts it as, where the prefab says
    /// something else, writes it: left out, the prefab's would come back.
    /// </summary>
    [Fact]
    public void AnInstanceWritesWhatALoadStartsAFieldAsWhereThePrefabSaysOtherwise()
    {
        World world = Ready();
        AssetGuid lamp = Sparse(1);
        SceneId scene = world.CreateScene();

        SceneLoad loaded = SceneFile.Apply(world, Scene(lamp, new SceneEntity { Prefab = "lamp" }), scene, AssetDatabase.Empty, _shelf);
        ulong root = Find(world, loaded.Entities, "Lamp");

        Move(world, root, 0, 0, 0);

        SceneCaptureAndReload(world, scene, out SceneComponent written, out float height);
        Assert.Equal(["translation.y"], written.Fields.Select(field => field.Name));
        Assert.Equal(0, written.Fields[0].Values[0]);
        Assert.Equal(0f, height);
    }

    /// <summary>
    /// A component an instance has and its prefab does not is written as an entity of the scene's
    /// own writes it: what a load would not give back, and no more.
    /// </summary>
    [Fact]
    public void AComponentAnInstanceAddsWritesWhatALoadWouldNotGive()
    {
        World world = Ready();
        ComponentType<Stride> stride = Stride.Register(world);
        AssetGuid lamp = Sparse(1);
        SceneId scene = world.CreateScene();

        SceneLoad loaded = SceneFile.Apply(world, Scene(lamp, new SceneEntity { Prefab = "lamp" }), scene, AssetDatabase.Empty, _shelf);
        ulong root = Find(world, loaded.Entities, "Lamp");
        world.AddComponent(root, stride.Id);
        world.WriteComponent(root, stride.Id, 0, BitConverter.GetBytes(0.5f));

        SceneEntity written = SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document.Entities[0];
        SceneComponent added = Assert.Single(written.Components);

        Assert.Equal("Stride", added.Name);
        Assert.Equal(["Length"], added.Fields.Select(field => field.Name));
    }

    /// <summary>Captures an instanced scene, and opens what it wrote in another world.</summary>
    private void SceneCaptureAndReload(World world, SceneId scene, out SceneComponent written, out float height)
    {
        SceneDocument document = SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document;
        written = Assert.Single(document.Entities[0].Components);

        World other = Ready();
        SceneLoad reloaded = SceneFile.Apply(other, SceneJson.Parse(SceneJson.ToJson(document)), other.CreateScene(), AssetDatabase.Empty, _shelf);
        height = Local(other, Find(other, reloaded.Entities, "Lamp")).TranslationY;
    }

    /// <summary>An instance that changed nothing writes no values at all.</summary>
    [Fact]
    public void AnUntouchedInstanceWritesNoOverrides()
    {
        World world = Ready();
        AssetGuid lamp = Lamp();
        SceneId scene = world.CreateScene();

        SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity { Prefab = "lamp" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        SceneCapture captured = SceneFile.Capture(
            world,
            SceneFile.EntitiesIn(world, scene),
            AssetDatabase.Empty,
            _shelf);

        SceneEntity written = captured.Document.Entities[0];

        Assert.DoesNotContain(written.Components, component => component.Name == "Transform");
        Assert.Equal("Lamp", written.Name);
    }

    // ---------------------------------------------------------------------------------------
    // Below the root
    // ---------------------------------------------------------------------------------------

    /// <summary>The entity a name ended up as in a world, by what it is called.</summary>
    private static ulong Find(World world, IReadOnlyList<ulong> entities, string name)
    {
        foreach (ulong entity in entities)
        {
            if (world.EntityName(entity) == name)
            {
                return entity;
            }
        }

        return 0;
    }

    /// <summary>An entity's local transform, read out of the world.</summary>
    private static Transform Local(World world, ulong entity)
    {
        Span<byte> bytes = stackalloc byte[ComponentType<Transform>.Size];
        world.ReadComponent(entity, world.Transform().Id, bytes);
        return MemoryMarshal.Read<Transform>(bytes);
    }

    /// <summary>
    /// Moves an entity the way anything that is not a scene file does: through the world.
    /// </summary>
    /// <remarks>
    /// Field by field at the offsets the engine describes, rather than as a struct, because
    /// <c>Transform</c> is one of Bevy's and the engine refuses a byte-at-a-time write to anything
    /// it did not lay out itself. That refusal is the whole reason the field tables exist.
    /// </remarks>
    private static void Move(World world, ulong entity, float x, float y, float z)
    {
        ComponentId id = world.Transform().Id;
        ComponentLayout layout = world.LayoutOf(id)!;

        Put("translation.x", x);
        Put("translation.y", y);
        Put("translation.z", z);

        void Put(string field, float value)
        {
            foreach (ComponentField held in layout.Fields)
            {
                if (held.Name == field)
                {
                    world.WriteComponent(entity, id, held.Offset, BitConverter.GetBytes(value));
                    return;
                }
            }

            throw new InvalidOperationException($"a transform has no '{field}'");
        }
    }

    /// <summary>Spawns an entity into a scene, placed, and hangs it off another one.</summary>
    private static ulong Add(World world, SceneId scene, ulong parent, string name, float z)
    {
        ComponentType<Transform> transform = world.Transform();
        Archetype node = world.CreateArchetype(transform.Id);

        CommandBuffer spawning = world.CreateCommandBuffer();
        SpawnBatch batch = spawning.Spawn(node, 1, scene);
        ulong entity = batch.Entities[0];

        // Placed here rather than written afterwards: a spawn hands the engine the whole component
        // at once, which is the one moment it does not have to be described field by field.
        batch.GetSpan<Transform>(0)[0] = new Transform
        {
            Rotation = Vector128.Create(0f, 0f, 0f, 1f),
            TranslationZ = z,
            ScaleX = 1f,
            ScaleY = 1f,
            ScaleZ = 1f,
        };

        world.Apply(spawning);

        // A second buffer, because the parent is a thing to do to an entity that exists rather
        // than a value to create it with.
        CommandBuffer parenting = world.CreateCommandBuffer();
        parenting.SetParent(entity, parent);
        world.Apply(parenting);

        world.SetEntityName(entity, name);
        return entity;
    }

    /// <summary>Moving something inside an instance writes one override, not a copy.</summary>
    /// <remarks>
    /// <b>Both halves matter and the second is the point.</b> Writing the change is easy; writing
    /// <i>only</i> the change is what keeps the instance an instance — a capture that fell back to
    /// copying the subtree would produce a scene that no longer follows the prefab, and would do
    /// it silently.
    /// </remarks>
    [Fact]
    public void MovingSomethingInsideAnInstanceWritesAnOverride()
    {
        World world = Ready();
        AssetGuid lamp = Lamp();
        SceneId scene = world.CreateScene();

        SceneLoad loaded = SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity { Prefab = "lamp" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        ulong shade = Find(world, loaded.Entities, "Shade");
        Assert.NotEqual(0ul, shade);

        // Moved the way the editor moves one: the world is written, not the document.
        Move(world, shade, 5f, 3f, 0f);

        SceneCapture captured = SceneFile.Capture(
            world,
            SceneFile.EntitiesIn(world, scene),
            AssetDatabase.Empty,
            _shelf);

        // Still one entity in the file: the shade is not a second entry, it is a line inside the
        // instance's own.
        SceneEntity written = Assert.Single(captured.Document.Entities);
        SceneOverride over = Assert.Single(written.Overrides);

        Assert.Equal(Shade, over.Id);
        Assert.Null(over.Parent);

        SceneField only = Assert.Single(
            Assert.Single(over.Components, component => component.Name == "Transform").Fields,
            field => field.Name == "translation.x");

        Assert.Equal(5d, only.Values[0]);
    }

    /// <summary>An instance nobody touched still writes nothing below its root.</summary>
    [Fact]
    public void AnUntouchedInstanceWritesNothingBelowItsRoot()
    {
        World world = Ready();
        AssetGuid lamp = Lamp();
        SceneId scene = world.CreateScene();

        SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity { Prefab = "lamp" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        SceneCapture captured = SceneFile.Capture(
            world,
            SceneFile.EntitiesIn(world, scene),
            AssetDatabase.Empty,
            _shelf);

        Assert.Empty(captured.Document.Entities[0].Overrides);
    }

    /// <summary>A change below the root survives being written down and read back.</summary>
    [Fact]
    public void AnOverrideBelowTheRootSurvivesARoundTrip()
    {
        World first = Ready();
        AssetGuid lamp = Lamp();
        SceneId scene = first.CreateScene();

        SceneLoad loaded = SceneFile.Apply(
            first,
            Scene(lamp, new SceneEntity { Prefab = "lamp" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        Move(first, Find(first, loaded.Entities, "Bulb"), 0f, 8f, 0f);

        SceneCapture captured = SceneFile.Capture(
            first,
            SceneFile.EntitiesIn(first, scene),
            AssetDatabase.Empty,
            _shelf);

        // Through the text, because an override that only survives in memory is not a format.
        SceneDocument reread = SceneJson.Parse(SceneJson.ToJson(captured.Document));

        World second = Ready();
        SceneId there = second.CreateScene();
        SceneLoad again = SceneFile.Apply(second, reread, there, AssetDatabase.Empty, _shelf);

        Assert.Empty(again.Notes);

        ulong bulb = Find(second, again.Entities, "Bulb");
        Assert.NotEqual(0ul, bulb);
        Assert.Equal(8f, Local(second, bulb).TranslationY, 3);
    }

    /// <summary>An instance opened and saved keeps the id it was saved with.</summary>
    [Fact]
    public void AnInstanceKeepsItsIdThroughAnOpenAndASave()
    {
        World world = Ready();
        SceneId scene = world.CreateScene();

        SceneFile.Apply(
            world,
            Scene(Lamp(), new SceneEntity { Id = 4242, Prefab = "lamp" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        SceneCapture captured = SceneFile.Capture(
            world,
            SceneFile.EntitiesIn(world, scene),
            AssetDatabase.Empty,
            _shelf);

        Assert.Equal(4242ul, Assert.Single(captured.Document.Entities).Id);
    }

    /// <summary>What the room's entities are called inside its own document.</summary>
    private const ulong RoomRoot = 2001;
    private const ulong RoomLamp = 2002;

    /// <summary>A room: a root with a lamp instanced under it, the shade lowered by the room.</summary>
    private AssetGuid Room(AssetGuid lamp) =>
        _shelf.Add(Scene(
            lamp,
            new SceneEntity { Id = RoomRoot, Name = "Room", Components = [Placed(0, 0, 0)] },
            new SceneEntity
            {
                Id = RoomLamp,
                Parent = 0,
                Prefab = "lamp",
                Components = [Placed(2, 1, 0)],
                Overrides = [new SceneOverride { Id = Shade, Components = [Placed(0, 9, 0)] }],
            }));

    /// <summary>A scene of rooms.</summary>
    private static SceneDocument Rooms(AssetGuid room, params SceneEntity[] entities)
    {
        var scene = new SceneDocument();

        scene.Assets.Add(new SceneAsset
        {
            Name = "room",
            Kind = SceneAssetKind.Prefab,
            Path = "prefabs/room.prefab",
            Guid = room,
        });

        scene.Entities.AddRange(entities);
        return scene;
    }

    /// <summary>A room placed and saved untouched writes nothing, the room's own change included.</summary>
    /// <remarks>
    /// <b>The room's change to its lamp is the room's, not the scene's.</b> A load that dropped it
    /// left the world disagreeing with the room, and the save wrote the disagreement down as the
    /// scene's own override — undoing the room's change in that scene for good.
    /// </remarks>
    [Fact]
    public void ARoomPlacedAndSavedUntouchedWritesNothingBelowIt()
    {
        World world = Ready();
        SceneId scene = world.CreateScene();

        SceneLoad loaded = SceneFile.Apply(
            world,
            Rooms(Room(Lamp()), new SceneEntity { Prefab = "room" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        Assert.Empty(loaded.Notes);
        Assert.Equal(9f, Local(world, Find(world, loaded.Entities, "Shade")).TranslationY, 3);

        SceneCapture captured = SceneFile.Capture(
            world,
            SceneFile.EntitiesIn(world, scene),
            AssetDatabase.Empty,
            _shelf);

        Assert.Empty(captured.Notes);
        Assert.Empty(Assert.Single(captured.Document.Entities).Overrides);
    }

    /// <summary>A change inside an instance inside a prefab is written, and comes back.</summary>
    /// <remarks>
    /// <para>
    /// <b>The lamp's root has an id</b>, so the save can tell it from something the scene added and
    /// writes what is below the room.
    /// </para>
    /// <para>
    /// The bulb is the lamp's, so the room calls it through the lamp: its id and the lamp's together.
    /// </para>
    /// </remarks>
    [Fact]
    public void AChangeInsideAnInstanceInsideAPrefabSurvivesARoundTrip()
    {
        World first = Ready();
        SceneId scene = first.CreateScene();

        SceneLoad loaded = SceneFile.Apply(
            first,
            Rooms(Room(Lamp()), new SceneEntity { Prefab = "room" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        Move(first, Find(first, loaded.Entities, "Lamp"), 6f, 1f, 0f);
        Move(first, Find(first, loaded.Entities, "Bulb"), 0f, 8f, 0f);

        SceneCapture captured = SceneFile.Capture(
            first,
            SceneFile.EntitiesIn(first, scene),
            AssetDatabase.Empty,
            _shelf);

        Assert.Empty(captured.Notes);

        SceneEntity written = Assert.Single(captured.Document.Entities);
        Assert.Contains(written.Overrides, over => over.Id == RoomLamp);
        Assert.Contains(written.Overrides, over => over.Id == PrefabExpansion.Through(RoomLamp, Bulb));

        World second = Ready();
        SceneLoad again = SceneFile.Apply(
            second,
            SceneJson.Parse(SceneJson.ToJson(captured.Document)),
            second.CreateScene(),
            AssetDatabase.Empty,
            _shelf);

        Assert.Empty(again.Notes);
        Assert.Equal(6f, Local(second, Find(second, again.Entities, "Lamp")).TranslationX, 3);
        Assert.Equal(8f, Local(second, Find(second, again.Entities, "Bulb")).TranslationY, 3);
        Assert.Equal(9f, Local(second, Find(second, again.Entities, "Shade")).TranslationY, 3);
    }

    /// <summary>An entity added inside an instance is written and comes back where it was put.</summary>
    /// <remarks>
    /// A capture says where inside a prefab something was added. Saved as a root of the scene
    /// instead, the entity would survive and its place would not, and nothing about the file would
    /// say which.
    /// </remarks>
    [Fact]
    public void AnEntityAddedInsideAnInstanceKeepsItsPlace()
    {
        World first = Ready();
        AssetGuid lamp = Lamp();
        SceneId scene = first.CreateScene();

        SceneLoad loaded = SceneFile.Apply(
            first,
            Scene(lamp, new SceneEntity { Prefab = "lamp" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        ulong shade = Find(first, loaded.Entities, "Shade");

        // The way anything else adds one: spawn it into the scene and park it under the shade.
        ulong tassel = Add(first, scene, shade, "Tassel", 4f);

        SceneCapture captured = SceneFile.Capture(
            first,
            SceneFile.EntitiesIn(first, scene),
            AssetDatabase.Empty,
            _shelf);

        Assert.Single(captured.Document.Entities);

        SceneOverride added = Assert.Single(
            captured.Document.Entities[0].Overrides,
            over => over.Name == "Tassel");

        Assert.Equal(Shade, added.Parent);

        World second = Ready();
        SceneId there = second.CreateScene();
        SceneLoad again = SceneFile.Apply(
            second,
            SceneJson.Parse(SceneJson.ToJson(captured.Document)),
            there,
            AssetDatabase.Empty,
            _shelf);

        ulong rebuilt = Find(second, again.Entities, "Tassel");
        Assert.NotEqual(0ul, rebuilt);

        // Under the shade, not at the root.
        ulong under = Assert.IsType<ulong>(second.ParentOf(rebuilt));
        Assert.Equal("Shade", second.EntityName(under));
    }

    /// <summary>Two captures of an unchanged scene write the same names.</summary>
    /// <remarks>
    /// <b>A name minted and forgotten would break the one property a scene in a repository has to
    /// have.</b> Every entity that has no name gets one while the file is being written, and it is
    /// put on the entity — because otherwise the second save would invent different names for the
    /// same entities and the file would differ from itself when nothing had changed.
    /// </remarks>
    [Fact]
    public void TwoCapturesOfAnUnchangedSceneAgree()
    {
        World world = Ready();
        SceneId scene = world.CreateScene();

        SceneFile.Apply(
            world,
            Scene(Lamp(), new SceneEntity { Name = "Post", Components = [Placed(1, 0, 0)] }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        string first = SceneJson.ToJson(
            SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf)
                .Document);

        string second = SceneJson.ToJson(
            SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf)
                .Document);

        Assert.Equal(first, second);
        Assert.Contains("\"id\":", first);
    }

    /// <summary>
    /// An instance built by one load is still an instance, under its name, after another builds
    /// one beside it — a prefab instanced into a scene that was opened — and both are written as
    /// what they are.
    /// </summary>
    [Fact]
    public void AnInstanceStaysOneAfterAnotherIsBuiltBesideIt()
    {
        World world = Ready();
        AssetGuid lamp = Lamp();
        SceneId scene = world.CreateScene();

        SceneFile.Apply(world, Scene(lamp, new SceneEntity { Id = 77, Prefab = "lamp" }), scene, AssetDatabase.Empty, _shelf);
        SceneFile.Apply(world, Scene(lamp, new SceneEntity { Id = 78, Prefab = "lamp" }), scene, AssetDatabase.Empty, _shelf);

        SceneDocument written = SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document;
        Assert.Equal([77ul, 78ul], written.Entities.Select(entity => entity.Id ?? 0).Order());
        Assert.All(written.Entities, entity => Assert.NotNull(entity.Prefab));
    }

    /// <summary>
    /// A loaded entity keeps its name through a save that names a new one, and through the save
    /// after: naming the new one finds the name a load gave, rather than making another of its kind.
    /// </summary>
    [Fact]
    public void ALoadedEntityKeepsItsNameThroughASaveThatNamesANewOne()
    {
        World world = Ready();
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity { Id = 5, Name = "Post", Components = [Placed(1, 0, 0)] });
        SceneLoad loaded = SceneFile.Apply(world, document, world.CreateScene(), AssetDatabase.Empty);
        Add(world, loaded.Scene, Find(world, loaded.Entities, "Post"), "Sign", 1f);

        string Names() => string.Join(
            ",",
            SceneFile.Capture(world, SceneFile.EntitiesIn(world, loaded.Scene), AssetDatabase.Empty, _shelf)
                .Document.Entities.Select(entity => $"{entity.Name}={entity.Id}"));

        string first = Names();
        Assert.Contains("Post=5", first, StringComparison.Ordinal);
        Assert.Equal(first, Names());
    }

    /// <summary>A prefab whose entities have no names says so instead of duplicating them.</summary>
    /// <remarks>
    /// <b>The failure this prevents is silent and permanent.</b> Without a name there is no way to
    /// tell an entity the prefab supplied from one the scene added — so writing the subtree anyway
    /// would record every one of the prefab's entities as an addition, and the next load would
    /// build them twice, for ever.
    /// </remarks>
    [Fact]
    public void APrefabWithNoNamesIsANoteRatherThanADuplicate()
    {
        World world = Ready();

        var nameless = new SceneDocument();
        nameless.Entities.Add(new SceneEntity { Name = "Lamp", Components = [Placed(0, 1, 0)] });
        nameless.Entities.Add(new SceneEntity { Name = "Bulb", Parent = 0, Components = [Placed(0, 2, 0)] });

        AssetGuid lamp = _shelf.Add(nameless);
        SceneId scene = world.CreateScene();

        SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity { Prefab = "lamp" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        SceneCapture captured = SceneFile.Capture(
            world,
            SceneFile.EntitiesIn(world, scene),
            AssetDatabase.Empty,
            _shelf);

        Assert.Empty(captured.Document.Entities[0].Overrides);
        Assert.Contains(captured.Notes, note => note.Contains("no names"));
    }

    /// <summary>A scene saved and opened again is the same scene.</summary>
    /// <remarks>
    /// <para>
    /// Through a second world, which is the test that catches a file holding a number that only
    /// meant something in the first one.
    /// </para>
    /// <para>
    /// <b>What is compared is what the two files say, not the order they say it in.</b> A capture
    /// writes entities in the order the engine reports them, which is stable within a world and is
    /// not the order they were spawned — so a scene that has been through a world may list its
    /// entities differently, which this document records as a gap of its own.
    /// </para>
    /// </remarks>
    [Fact]
    public void AnInstancedSceneSurvivesARoundTrip()
    {
        World first = Ready();
        AssetGuid lamp = Lamp();
        SceneId scene = first.CreateScene();

        SceneFile.Apply(
            first,
            Scene(
                lamp,
                new SceneEntity { Prefab = "lamp", Components = [Placed(7, 1, 0)] },
                new SceneEntity { Prefab = "lamp", Components = [Placed(-7, 1, 0)] }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        SceneCapture captured = SceneFile.Capture(
            first,
            SceneFile.EntitiesIn(first, scene),
            AssetDatabase.Empty,
            _shelf);

        Assert.Equal(2, captured.Document.Entities.Count);

        World second = Ready();
        SceneLoad reloaded = SceneFile.Apply(
            second,
            captured.Document,
            second.CreateScene(),
            AssetDatabase.Empty,
            _shelf);

        Assert.Empty(reloaded.Notes);
        Assert.Equal(6, reloaded.Entities.Count);

        SceneCapture again = SceneFile.Capture(
            second,
            SceneFile.EntitiesIn(second, reloaded.Scene),
            AssetDatabase.Empty,
            _shelf);

        Assert.Equal(2, again.Document.Entities.Count);
        Assert.Equal(Placements(captured.Document), Placements(again.Document));

        // And both files point at the one prefab, by the identity it was given.
        Assert.Equal(lamp, Assert.Single(again.Document.Assets).Guid);
    }

    /// <summary>Where each instance in a document was put, in an order two files agree on.</summary>
    private static double[] Placements(SceneDocument document)
    {
        var found = new List<double>();

        foreach (SceneEntity entity in document.Entities)
        {
            Assert.NotNull(entity.Prefab);

            foreach (SceneComponent component in entity.Components)
            {
                foreach (SceneField field in component.Fields)
                {
                    if (field.Name == "translation.x")
                    {
                        found.Add(field.Values[0].Number);
                    }
                }
            }
        }

        found.Sort();
        return [.. found];
    }

    /// <summary>A scene with no prefab source still opens; its instances are notes.</summary>
    [Fact]
    public void WithoutASourceAnInstanceIsANote()
    {
        World world = Ready();
        AssetGuid lamp = Lamp();

        SceneLoad loaded = SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity { Name = "Lamp", Prefab = "lamp" }),
            world.CreateScene(),
            AssetDatabase.Empty);

        Assert.Contains(loaded.Notes, note => note.Contains("could not be built", StringComparison.Ordinal));

        // The entity is still there, so anything the scene hung off it still has somewhere to be.
        Assert.Single(loaded.Entities);
    }

    /// <summary>
    /// A copy, as the hierarchy's Duplicate makes one, of an entity of the scene and of an instance:
    /// each copy of the scene's entities has a name of its own when it is written, and the copy of
    /// the instance is another instance, whose entities keep the prefab's names however far down
    /// they are — so what was changed inside it is written as a change, not as something added —
    /// and both come back.
    /// </summary>
    [Fact]
    public void ACopyHasNamesOfItsOwnAndACopiedInstanceIsAnInstance()
    {
        World world = Ready();

        // A lamp post: the post, an arm on it and a globe at the end of the arm, two levels down.
        var post = new SceneDocument();
        post.Entities.Add(new SceneEntity { Id = 1101, Name = "Post", Components = [Placed(0, 0, 0)] });
        post.Entities.Add(new SceneEntity { Id = 1102, Name = "Arm", Parent = 0, Components = [Placed(0, 3, 0)] });
        post.Entities.Add(new SceneEntity { Id = 1103, Name = "Globe", Parent = 1, Components = [Placed(1, 0, 0)] });
        AssetGuid prefab = _shelf.Add(post);
        SceneId scene = world.CreateScene();

        SceneLoad loaded = SceneFile.Apply(
            world,
            Scene(
                prefab,
                new SceneEntity { Id = 5, Name = "Crate", Components = [Placed(0, 0, 0)] },
                new SceneEntity { Id = 6, Name = "Lid", Parent = 0, Components = [Placed(0, 1, 0)] },
                new SceneEntity { Id = 7, Prefab = "lamp" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        Move(world, Find(world, loaded.Entities, "Globe"), 0f, 8f, 0f);

        IReadOnlyList<ulong> crate = Copy(world, Find(world, loaded.Entities, "Crate"));
        IReadOnlyList<ulong> posts = Copy(world, Find(world, loaded.Entities, "Post"));

        ComponentId named = world.ComponentByName("SceneEntityId")!.Value;
        Assert.All(crate, copy => Assert.DoesNotContain(named, world.ComponentsOf(copy)));
        Assert.DoesNotContain(named, world.ComponentsOf(posts[0]));
        Assert.Equal(3, posts.Count);
        Assert.All(posts.Skip(1), copy => Assert.Contains(named, world.ComponentsOf(copy)));

        SceneDocument written = SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document;

        Assert.Equal(6, written.Entities.Count);
        Assert.Equal(6, written.Entities.Select(entity => entity.Id).Distinct().Count());
        Assert.Equal(2, written.Entities.Count(entity => entity.Name == "Crate"));

        SceneEntity[] instances = [.. written.Entities.Where(entity => entity.Prefab is not null)];
        Assert.Equal(2, instances.Length);
        Assert.All(instances, instance =>
        {
            SceneOverride moved = Assert.Single(instance.Overrides);
            Assert.Equal((1103UL, (ulong?)null), (moved.Id, moved.Parent));
        });

        World second = Ready();
        SceneLoad again = SceneFile.Apply(second, SceneJson.Parse(SceneJson.ToJson(written)), second.CreateScene(), AssetDatabase.Empty, _shelf);

        Assert.Empty(again.Notes);
        ulong[] globes = [.. again.Entities.Where(entity => second.EntityName(entity) == "Globe")];
        Assert.Equal(2, globes.Length);
        Assert.All(globes, globe => Assert.Equal(8f, Local(second, globe).TranslationY, 3));
        Assert.Equal(2, again.Entities.Count(entity => second.EntityName(entity) == "Lid"));
    }

    /// <summary>Copies an entity and what is under it, as the hierarchy's Duplicate does, and gives each copy.</summary>
    private static IReadOnlyList<ulong> Copy(World world, ulong entity)
    {
        world.KeepEntities(entity, 1);
        IReadOnlyList<(ulong Was, ulong Is)> copies = world.PutBackEntities(1);
        world.ForgetEntities(1);

        ulong[] made = [.. copies.Select(pair => pair.Is)];
        SceneFile.Copied(world, made);
        return made;
    }

    /// <summary>A world with no instances in it never registers the mark.</summary>
    /// <remarks>
    /// Every scene in this project is one of those, and a feature nobody is using should not make
    /// every world carry a component it will never store.
    /// </remarks>
    [Fact]
    public void AWorldWithNoInstancesNeverLearnsTheMark()
    {
        World world = Ready();

        var scene = new SceneDocument();
        scene.Entities.Add(new SceneEntity { Name = "Cube", Components = [Placed(0, 0, 0)] });

        SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _shelf);

        Assert.Null(world.ComponentByName("PrefabInstance"));
        Assert.Null(world.ComponentByName("PrefabPart"));
    }

    /// <summary>The entity called <paramref name="name"/> directly under <paramref name="parent"/>.</summary>
    private static ulong Under(World world, ulong parent, string name) =>
        SceneFile.EntitiesIn(world, world.SceneOf(parent))
            .Single(entity => world.ParentOf(entity) == parent && world.EntityName(entity) == name);

    /// <summary>
    /// What a prefab supplied inside an instance is marked as that prefab's when it is built; the
    /// instance's root and what the scene added inside it are not, and no file says the mark.
    /// </summary>
    [Fact]
    public void WhatAPrefabSuppliedIsMarkedAsItsAndWhatTheSceneAddedIsNot()
    {
        World world = Ready();
        AssetGuid lamp = Lamp();
        SceneLoad loaded = SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity
            {
                Prefab = "lamp",
                Overrides = [new SceneOverride { Id = 9001, Parent = Shade, Name = "Tassel", Components = [Placed(0, 0, 4)] }],
            }),
            world.CreateScene(),
            AssetDatabase.Empty,
            _shelf);

        Dictionary<ulong, AssetGuid> parts = SceneFile.Parts(world, [.. loaded.Entities]);

        Assert.Equal(["Bulb", "Shade"], parts.Keys.Select(entity => world.EntityName(entity)!).Order());
        Assert.All(parts.Values, by => Assert.Equal(lamp, by));
        SceneCapture captured = SceneFile.Capture(world, SceneFile.EntitiesIn(world, loaded.Scene), AssetDatabase.Empty, _shelf);
        Assert.DoesNotContain("PrefabPart", SceneJson.ToJson(captured.Document), StringComparison.Ordinal);
    }

    /// <summary>
    /// A lamp put inside another lamp's shade is written as an instance the scene added there, with
    /// what was changed inside it, at version 10 — and comes back an instance of the lamp where it
    /// was put, changed as it was, its parts the lamp's; and is written again the same.
    /// </summary>
    [Fact]
    public void AnInstancePutInsideAnotherStaysOneThroughASave()
    {
        World first = Ready();
        AssetGuid lamp = Lamp();
        SceneId scene = first.CreateScene();
        SceneFile.Apply(
            first,
            Scene(lamp, new SceneEntity { Id = 7, Prefab = "lamp" }, new SceneEntity { Id = 8, Name = "Spare", Prefab = "lamp" }),
            scene,
            AssetDatabase.Empty,
            _shelf);

        ulong[] all = SceneFile.EntitiesIn(first, scene);
        ulong outer = all.Single(entity => first.EntityName(entity) == "Lamp");
        ulong spare = Find(first, all, "Spare");
        first.Place(spare, Under(first, outer, "Shade"), 0, keepWorld: false);
        Move(first, Under(first, spare, "Bulb"), 0f, 8f, 0f);

        SceneDocument written = SceneFile.Capture(first, SceneFile.EntitiesIn(first, scene), AssetDatabase.Empty, _shelf).Document;
        string json = SceneJson.ToJson(written);

        SceneOverride added = Assert.Single(Assert.Single(written.Entities).Overrides);
        Assert.Equal((8UL, (ulong?)Shade, written.Entities[0].Prefab, "Spare"), (added.Id, added.Parent, added.Prefab, added.Name));
        SceneOverride moved = Assert.Single(added.Overrides);
        Assert.Equal((Bulb, (ulong?)null), (moved.Id, moved.Parent));
        Assert.Contains("\"abyssScene\": 10", json, StringComparison.Ordinal);

        World second = Ready();
        SceneLoad again = SceneFile.Apply(second, SceneJson.Parse(json), second.CreateScene(), AssetDatabase.Empty, _shelf);

        Assert.Empty(again.Notes);
        Assert.Equal(6, again.Entities.Count);
        ulong back = Find(second, again.Entities, "Spare");
        ulong outerAgain = again.Entities.Single(entity => second.EntityName(entity) == "Lamp");
        Assert.Equal(lamp, SceneFile.Instanced(second, [back])[back]);
        Assert.Equal(Under(second, outerAgain, "Shade"), second.ParentOf(back));
        Assert.Equal(8f, Local(second, Under(second, back, "Bulb")).TranslationY, 3);
        Assert.Equal(2f, Local(second, Under(second, outerAgain, "Bulb")).TranslationY, 3);
        Assert.Equal(4, SceneFile.Parts(second, [.. again.Entities]).Count);
        Assert.False(SceneFile.Parts(second, [back]).ContainsKey(back));
        Assert.Equal(json, SceneJson.ToJson(SceneFile.Capture(second, [.. again.Entities], AssetDatabase.Empty, _shelf).Document));
    }

    /// <summary>
    /// An instance added inside one added inside another keeps the prefab it names through a save,
    /// though nothing else in the scene names it, and comes back an instance of it.
    /// </summary>
    [Fact]
    public void AnInstanceAddedDeeperStillKeepsItsPrefabThroughASave()
    {
        World first = Ready();
        AssetGuid lamp = Lamp();
        var post = new SceneDocument();
        post.Entities.Add(new SceneEntity { Id = 4001, Name = "Post", Components = [Placed(0, 0, 0)] });
        var crate = new SceneDocument();
        crate.Entities.Add(new SceneEntity { Id = 5001, Name = "Crate", Components = [Placed(0, 0, 0)] });

        SceneDocument document = Scene(lamp, new SceneEntity
        {
            Id = 7,
            Prefab = "lamp",
            Overrides =
            [
                new SceneOverride
                {
                    Id = 8,
                    Parent = Shade,
                    Prefab = "post",
                    Overrides = [new SceneOverride { Id = 9, Parent = 4001, Prefab = "crate" }],
                },
            ],
        });
        document.Assets.Add(new SceneAsset { Name = "post", Kind = SceneAssetKind.Prefab, Path = "prefabs/post.prefab", Guid = _shelf.Add(post) });
        AssetGuid crates = _shelf.Add(crate);
        document.Assets.Add(new SceneAsset { Name = "crate", Kind = SceneAssetKind.Prefab, Path = "prefabs/crate.prefab", Guid = crates });
        SceneLoad loaded = SceneFile.Apply(first, document, first.CreateScene(), AssetDatabase.Empty, _shelf);
        Assert.Empty(loaded.Notes);

        SceneDocument written = SceneFile.Capture(first, SceneFile.EntitiesIn(first, loaded.Scene), AssetDatabase.Empty, _shelf).Document;
        World second = Ready();
        SceneLoad again = SceneFile.Apply(second, SceneJson.Parse(SceneJson.ToJson(written)), second.CreateScene(), AssetDatabase.Empty, _shelf);

        Assert.Equal(3, written.Assets.Count(asset => asset.Kind == SceneAssetKind.Prefab));
        Assert.Empty(again.Notes);
        ulong back = Find(second, again.Entities, "Crate");
        Assert.Equal(crates, SceneFile.Instanced(second, [back])[back]);
        Assert.Equal("Post", second.EntityName(second.ParentOf(back)!.Value));
    }

    /// <summary>
    /// A copy of an instance keeps the prefab's names for what a prefab supplied in it, and gives
    /// what the scene added inside it names of its own, an instance added there included; a part
    /// copied on its own is the scene's, with neither the prefab's name nor its mark.
    /// </summary>
    [Fact]
    public void ACopyOfAnInstanceNamesWhatTheSceneAddedInsideItAfresh()
    {
        World world = Ready();
        AssetGuid lamp = Lamp();
        SceneLoad loaded = SceneFile.Apply(
            world,
            Scene(lamp, new SceneEntity
            {
                Id = 7,
                Prefab = "lamp",
                Overrides =
                [
                    new SceneOverride { Id = 9001, Parent = Shade, Name = "Tassel", Components = [Placed(0, 0, 4)] },
                    new SceneOverride { Id = 9002, Parent = Bulb, Name = "Spare", Prefab = "lamp" },
                ],
            }),
            world.CreateScene(),
            AssetDatabase.Empty,
            _shelf);

        Assert.Empty(loaded.Notes);
        IReadOnlyList<ulong> copies = Copy(world, Find(world, loaded.Entities, "Lamp"));

        ComponentId named = world.ComponentByName("SceneEntityId")!.Value;
        Assert.Equal(7, copies.Count);
        Assert.Equal(
            ["Bulb", "Bulb", "Shade", "Shade"],
            copies.Where(copy => world.ComponentsOf(copy).Contains(named)).Select(copy => world.EntityName(copy)!).Order());

        SceneDocument written = SceneFile.Capture(world, SceneFile.EntitiesIn(world, loaded.Scene), AssetDatabase.Empty, _shelf).Document;
        Assert.Equal(2, written.Entities.Count);
        ulong[] additions = [.. written.Entities.SelectMany(entity => entity.Overrides).Select(over => over.Id)];
        Assert.Equal(4, additions.Distinct().Count());
        Assert.All(written.Entities, entity => Assert.Single(entity.Overrides, over => over.Prefab == entity.Prefab));

        ulong shade = Copy(world, Under(world, Find(world, loaded.Entities, "Lamp"), "Shade"))[0];
        ComponentId part = world.ComponentByName("PrefabPart")!.Value;
        Assert.DoesNotContain(named, world.ComponentsOf(shade));
        Assert.DoesNotContain(part, world.ComponentsOf(shade));
    }
}
