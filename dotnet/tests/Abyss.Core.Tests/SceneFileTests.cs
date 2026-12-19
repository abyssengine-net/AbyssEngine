using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>A component with no field table, to stand in for everything the engine cannot describe.</summary>
public struct Bare
{
    /// <summary>Some bytes nobody can name.</summary>
    public int Count;
}

/// <summary>A component a game marks entities with that holds nothing: a spawn point, say.</summary>
[AbyssComponent]
public partial struct Waypoint;

/// <summary>
/// A world written to a file, and the file built back into a world.
/// </summary>
/// <remarks>
/// The claim under test is that a scene file contains no number that means something only in the
/// process that wrote it. Entity, component and asset ids are all of that kind, so a capture leaking
/// one would load into the world that saved it and nowhere else, which a round trip through a second
/// world catches and one through the same world does not. So most tests save from one world and load
/// into another, and the strongest compares the file the second world writes with the first one's.
/// </remarks>
public sealed class SceneFileTests
{
    private static string Root => Path.Combine(AppContext.BaseDirectory, "assets");

    private static readonly float[] Triangle = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f];
    private static readonly uint[] Winding = [0, 1, 2];

    /// <summary>A world with a transform, a global transform and a game's own component in it.</summary>
    private static (World World, Archetype Node) Populated()
    {
        World world = World.Create();
        ComponentType<Transform> transform = world.Transform();
        ComponentType<GlobalTransform> global = world.GlobalTransform();
        ComponentType<Thrust> thrust = Thrust.Register(world);

        return (world, world.CreateArchetype(transform.Id, global.Id, thrust.Id));
    }

    /// <summary>Spawns <paramref name="count"/> entities with values that are easy to recognize.</summary>
    private static ulong[] Spawn(World world, Archetype node, int count)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(node, count);

        Span<Transform> transforms = batch.GetSpan<Transform>(0);
        Span<Thrust> thrusts = batch.GetSpan<Thrust>(2);

        for (int i = 0; i < count; i++)
        {
            transforms[i] = Transform.Identity;
            transforms[i].TranslationX = i + 0.5f;
            transforms[i].TranslationZ = -i;
            thrusts[i].Speed = 0.25f * (i + 1);
            thrusts[i].Enabled = i % 2 == 0;
        }

        ulong[] entities = batch.Entities.ToArray();
        world.Apply(commands);
        return entities;
    }

    /// <summary>
    /// A scene saved from one world and loaded into another produces the same file again.
    /// </summary>
    /// <remarks>
    /// The whole feature in one assertion. The second world has different entity ids, different
    /// component ids and a different asset registry, so a capture that had written any of those
    /// down could not possibly come back the same - and the values have to survive exactly,
    /// because a float that was rounded on the way through would show up as a different file.
    /// </remarks>
    [Fact]
    public void ASceneSurvivesBeingSavedInOneWorldAndLoadedInAnother()
    {
        string first;
        SceneDocument document;

        using (World source = World.Create())
        {
            ComponentType<Transform> transform = source.Transform();
            ComponentType<GlobalTransform> global = source.GlobalTransform();
            ComponentType<Thrust> thrust = Thrust.Register(source);
            Archetype node = source.CreateArchetype(transform.Id, global.Id, thrust.Id);

            ulong[] entities = Spawn(source, node, 4);
            SceneCapture captured = SceneFile.Capture(source, entities);

            document = captured.Document;
            first = SceneJson.ToJson(document);
        }

        using World target = World.Create();
        Thrust.Register(target);

        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(first));

        Assert.Equal(4, load.Entities.Count);
        Assert.Equal(5, target.EntityCount); // and the scene they are in, which is an entity too

        SceneCapture again = SceneFile.Capture(target, [.. load.Entities]);
        Assert.Equal(first, SceneJson.ToJson(again.Document));
    }

    /// <summary>The values really are in the world, read back through the world's own path.</summary>
    /// <remarks>
    /// The round-trip test above would also pass if both captures were wrong in the same way, so
    /// this one asks the world rather than the document.
    /// </remarks>
    [Fact]
    public void TheValuesArriveInTheEntitiesThemselves()
    {
        (World source, Archetype node) = Populated();
        SceneDocument document;

        using (source)
        {
            document = SceneFile.Capture(source, Spawn(source, node, 3)).Document;
        }

        using World target = World.Create();
        ComponentType<Transform> transform = target.Transform();
        ComponentType<Thrust> thrust = Thrust.Register(target);

        SceneLoad load = SceneFile.Apply(target, document);
        ComponentLayout layout = target.LayoutOf(thrust.Id)!;

        for (int i = 0; i < load.Entities.Count; i++)
        {
            var bytes = new byte[target.SizeOf(transform.Id)!.Value];
            target.ReadComponent(load.Entities[i], transform.Id, bytes);

            ComponentLayout positions = target.LayoutOf(transform.Id)!;
            double x = positions["translation.x"].Kind.Decode(
                bytes.AsSpan(positions["translation.x"].Offset, 4)).Number;

            Assert.Equal(i + 0.5, x, 6);

            var own = new byte[target.SizeOf(thrust.Id)!.Value];
            target.ReadComponent(load.Entities[i], thrust.Id, own);

            Assert.Equal(
                0.25 * (i + 1),
                layout["Speed"].Kind.Decode(own.AsSpan(layout["Speed"].Offset, 4)).Number,
                6);
            Assert.Equal(
                i % 2 == 0 ? 1 : 0,
                layout["Enabled"].Kind.Decode(own.AsSpan(layout["Enabled"].Offset, 1)));
        }
    }

    /// <summary>A parent is written as a key and comes back as a relationship.</summary>
    [Fact]
    public void AParentSurvivesAsAKeyRatherThanAnId()
    {
        SceneDocument document;

        using (World source = World.Create())
        {
            ComponentType<Transform> transform = source.Transform();
            ComponentType<GlobalTransform> global = source.GlobalTransform();
            Archetype node = source.CreateArchetype(transform.Id, global.Id);

            CommandBuffer commands = source.CreateCommandBuffer();
            ulong[] entities = commands.Spawn(node, 2).Entities.ToArray();
            source.Apply(commands);

            commands.SetParent(entities[1], entities[0]);
            source.Apply(commands);

            source.SetEntityName(entities[0], "Rig");

            SceneCapture captured = SceneFile.Capture(source, entities);
            document = captured.Document;

            // A parent is a position in the file's own array, so no key has to be invented for
            // it - and the name field went back to meaning the entity's name.
            Assert.Equal("Rig", document.Entities[0].Name);
            Assert.Null(document.Entities[1].Name);
            Assert.Equal(0, document.Entities[1].Parent);
        }

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, document);

        Assert.Equal(load.Entities[0], target.ParentOf(load.Entities[1]));
        Assert.Null(target.ParentOf(load.Entities[0]));

        // And the name is a real name in the new world, not a key the file made up.
        Assert.Equal("Rig", target.EntityName(load.Entities[0]));
        Assert.Equal(load.Entities[0], load.Named["Rig"]);
    }

    /// <summary>
    /// A loaded scene knows what is in it, and keeps knowing when the world changes underneath.
    /// </summary>
    /// <remarks>
    /// The whole argument for membership being a mark rather than a list, in one test: an entity
    /// a system spawns into the scene afterwards is part of it and an entity that died is not,
    /// and a list the caller kept could have known neither.
    /// </remarks>
    [Fact]
    public void AScenesMembershipComesFromTheWorldRatherThanAList()
    {
        (World source, Archetype node) = Populated();
        SceneDocument document;

        using (source)
        {
            document = SceneFile.Capture(source, Spawn(source, node, 3)).Document;
        }

        (World target, Archetype other) = Populated();

        using (target)
        {
            SceneLoad load = SceneFile.Apply(target, document);

            Assert.Equal(load.Entities.Order(), SceneFile.EntitiesIn(target, load.Scene).Order());

            // Something else spawns into the scene after the load, the way a gameplay system
            // would, and says which scene.
            Archetype joined = target.CreateArchetype(target.Transform().Id);

            CommandBuffer commands = target.CreateCommandBuffer();
            SpawnBatch batch = commands.Spawn(joined, 1, load.Scene);
            ulong[] late = batch.Entities.ToArray();
            target.Apply(commands);

            Assert.Equal(4, SceneFile.EntitiesIn(target, load.Scene).Length);
            Assert.Contains(late[0], SceneFile.EntitiesIn(target, load.Scene));

            // And one that dies leaves.
            commands.Despawn(load.Entities[0]);
            target.Apply(commands);

            Assert.Equal(3, SceneFile.EntitiesIn(target, load.Scene).Length);
        }
    }

    /// <summary>Two scenes in one world do not see each other.</summary>
    [Fact]
    public void TwoScenesInOneWorldAreSeparate()
    {
        (World source, Archetype node) = Populated();
        SceneDocument document;

        using (source)
        {
            document = SceneFile.Capture(source, Spawn(source, node, 2)).Document;
        }

        using World target = World.Create();
        Thrust.Register(target);

        SceneLoad first = SceneFile.Apply(target, document);
        SceneLoad second = SceneFile.Apply(target, document);

        Assert.NotEqual(first.Scene, second.Scene);
        Assert.Equal(6, target.EntityCount);
        Assert.Equal(2, SceneFile.EntitiesIn(target, first.Scene).Length);
        Assert.Equal([first.Scene, second.Scene], target.Scenes());

        // Each is an entity, so the world counts four entities and two scenes. And unloading one
        // leaves the other alone, which is what "open a scene twice" needs.
        Assert.Equal(2, target.UnloadScene(first.Scene));
        Assert.Equal([second.Scene], target.Scenes());
        Assert.Equal(2, SceneFile.EntitiesIn(target, second.Scene).Length);
        Assert.Equal(3, target.EntityCount);
    }

    /// <summary>Which scene an entity is in is never in the file, and nor is the scene.</summary>
    /// <remarks>
    /// A <see cref="SceneId"/> is an entity of one run, which is precisely the kind of number the
    /// format exists to keep out - so a capture leaves the link out entirely rather than listing it
    /// empty, and the scene's own entity, which is in no scene, is not among what it captures.
    /// </remarks>
    [Fact]
    public void MembershipIsNeverWrittenDown()
    {
        (World source, Archetype node) = Populated();

        using (source)
        {
            SceneId scene = source.CreateScene("orbit", "scenes/orbit.scene");
            CommandBuffer commands = source.CreateCommandBuffer();
            commands.MoveToScene(Spawn(source, node, 1), scene);
            source.Apply(commands);

            SceneCapture captured = SceneFile.Capture(source, scene);

            Assert.Single(captured.Document.Entities);
            Assert.DoesNotContain("InScene", SceneJson.ToJson(captured.Document), StringComparison.Ordinal);
            Assert.DoesNotContain(
                captured.Document.Entities[0].Components,
                component => component.Name == "InScene");
        }
    }

    /// <summary>A name survives, and a nameless entity stays nameless.</summary>
    [Fact]
    public void ANameSurvivesAndAnAbsentOneIsNotInvented()
    {
        (World source, Archetype node) = Populated();
        SceneDocument document;

        using (source)
        {
            ulong[] entities = Spawn(source, node, 2);
            source.SetEntityName(entities[0], "Player");
            document = SceneFile.Capture(source, entities).Document;

            Assert.Equal("Player", document.Entities[0].Name);
            Assert.Null(document.Entities[1].Name);
        }

        using World target = World.Create();
        Thrust.Register(target);
        SceneLoad load = SceneFile.Apply(target, document);

        Assert.Equal("Player", target.EntityName(load.Entities[0]));
        Assert.Null(target.EntityName(load.Entities[1]));
        Assert.Equal(load.Entities[0], load.Named["Player"]);

        // A name is Bevy's `Name` and is carried as text rather than as bytes, so it should not
        // show up as a component the capture could not describe.
        Assert.DoesNotContain(
            SceneFile.Capture(target, [.. load.Entities]).Notes,
            note => note.Contains("Name", StringComparison.Ordinal));
    }

    /// <summary>A parent outside the scene is reported rather than dangling.</summary>
    [Fact]
    public void AParentOutsideTheSceneIsReported()
    {
        using World source = World.Create();
        ComponentType<Transform> transform = source.Transform();
        Archetype node = source.CreateArchetype(transform.Id);

        CommandBuffer commands = source.CreateCommandBuffer();
        ulong[] entities = commands.Spawn(node, 2).Entities.ToArray();
        source.Apply(commands);

        commands.SetParent(entities[1], entities[0]);
        source.Apply(commands);

        SceneCapture captured = SceneFile.Capture(source, [entities[1]]);

        Assert.Null(captured.Document.Entities[0].Parent);
        Assert.Contains(
            captured.Notes,
            note => note.Contains("not part of this scene", StringComparison.Ordinal));
    }

    /// <summary>
    /// <c>GlobalTransform</c> is not in the file at all, and a load brings it back with the
    /// transform.
    /// </summary>
    /// <remarks>
    /// It is derived: propagation recomputes it every frame, so a value in a file could only be a
    /// stale copy. The transform requires it, so it comes back anyway.
    /// </remarks>
    [Fact]
    public void ADerivedComponentIsNotWrittenAndComesBackWithTheTransform()
    {
        (World source, Archetype node) = Populated();
        SceneDocument document;

        using (source)
        {
            document = SceneFile.Capture(source, Spawn(source, node, 1)).Document;
            SceneEntity entity = document.Entities[0];

            Assert.DoesNotContain(entity.Components, component => component.Name == "GlobalTransform");
            Assert.NotEmpty(entity.Components.Single(c => c.Name == "Transform").Fields);
        }

        using World target = World.Create();
        target.Transform();
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(SceneJson.ToJson(document)));

        Assert.Contains(target.GlobalTransform().Id, target.ComponentsOf(Assert.Single(load.Entities)));
    }

    /// <summary>A component this world has never heard of is reported and the rest still loads.</summary>
    [Fact]
    public void AComponentThisWorldDoesNotHaveIsReported()
    {
        (World source, Archetype node) = Populated();
        SceneDocument document;

        using (source)
        {
            document = SceneFile.Capture(source, Spawn(source, node, 2)).Document;
        }

        // Nothing registers Thrust here, which is what a scene meeting a game that has moved on
        // looks like.
        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, document);

        Assert.Equal(2, load.Entities.Count);
        Assert.Contains(load.Notes, note => note.Contains("Thrust", StringComparison.Ordinal));
    }

    /// <summary>A component with no field table is reported once, with a count.</summary>
    /// <remarks>
    /// A world of four hundred cubes raises the same complaint four hundred times, and a report
    /// somebody has to scroll is one nobody reads.
    /// </remarks>
    [Fact]
    public void RepeatedNotesAreCollapsed()
    {
        using World source = World.Create();
        ComponentType<Transform> transform = source.Transform();
        ComponentType<Bare> bare = source.RegisterComponent<Bare>("Bare");
        Archetype node = source.CreateArchetype(transform.Id, bare.Id);

        CommandBuffer commands = source.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(node, 3);
        batch.GetSpan<Bare>(1).Fill(new Bare { Count = 7 });
        ulong[] entities = batch.Entities.ToArray();
        source.Apply(commands);

        SceneCapture captured = SceneFile.Capture(source, entities);

        string note = Assert.Single(
            captured.Notes,
            candidate => candidate.Contains("Bare", StringComparison.Ordinal));

        Assert.Contains("(x3)", note, StringComparison.Ordinal);
    }

    /// <summary>
    /// A camera's components, as a file lists them, are added so that each arrives with all it requires:
    /// Camera3d, which brings the Camera with its render graph, before AmbientLight, which requires a
    /// Camera alone; and the Camera both require, last, onto the one they brought.
    /// </summary>
    [Fact]
    public void ACamerasComponentsAreAddedWithWhatTheyRequireWhole()
    {
        using World world = World.Create();
        List<(ComponentId Id, SceneComponent Component)> added =
        [
            .. new[] { "AmbientLight", "AudioListener", "Camera", "Camera3d" }
                .Select(name => (world.ComponentByName(name)!.Value, new SceneComponent { Name = name })),
        ];

        string[] order = [.. SceneFile.AddingOrder(added, static pair => pair.Id, world.Requires).Select(pair => pair.Component.Name)];

        Assert.True(Array.IndexOf(order, "Camera3d") < Array.IndexOf(order, "AmbientLight"), string.Join(", ", order));
        Assert.Equal("Camera", order[^1]);
    }

    /// <summary>
    /// A component that describes no fields is saved by its name, so a load puts it back: a game's
    /// marker - a spawn point - quietly, its presence being all it holds; and one holding bytes
    /// nobody can name with a note, where they are not what a load gives it.
    /// </summary>
    [Fact]
    public void AComponentThatDescribesNoFieldsIsSavedByItsName()
    {
        string first;
        using (World source = World.Create())
        {
            ComponentType<Transform> transform = source.Transform();
            ComponentType<Waypoint> waypoint = Waypoint.Register(source);
            ComponentType<Bare> bare = source.RegisterComponent<Bare>("Bare");

            CommandBuffer commands = source.CreateCommandBuffer();
            ulong[] marked = commands.Spawn(source.CreateArchetype(transform.Id, waypoint.Id), 2).Entities.ToArray();
            ulong[] plain = commands.Spawn(source.CreateArchetype(transform.Id, bare.Id), 1).Entities.ToArray();
            SpawnBatch counted = commands.Spawn(source.CreateArchetype(transform.Id, bare.Id), 1);
            counted.GetSpan<Bare>(1)[0].Count = 7;
            ulong[] held = counted.Entities.ToArray();
            source.Apply(commands);

            SceneCapture quiet = SceneFile.Capture(source, [.. marked, .. plain]);
            Assert.Empty(quiet.Notes);
            first = SceneJson.ToJson(quiet.Document);

            SceneCapture lost = SceneFile.Capture(source, held);
            Assert.Contains(lost.Notes, note => note.Contains("Bare", StringComparison.Ordinal));
            Assert.Contains(Assert.Single(lost.Document.Entities).Components, component => component.Name == "Bare");
        }

        using World target = World.Create();
        target.Transform();
        ComponentType<Waypoint> again = Waypoint.Register(target);
        ComponentType<Bare> bareAgain = target.RegisterComponent<Bare>("Bare");

        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(first));

        Assert.Empty(load.Notes);
        Assert.Equal(3, load.Entities.Count);
        Assert.Equal(2, load.Entities.Count(entity => target.ComponentsOf(entity).Contains(again.Id)));
        Assert.Single(load.Entities, entity => target.ComponentsOf(entity).Contains(bareAgain.Id));
        Assert.Equal(first, SceneJson.ToJson(SceneFile.Capture(target, [.. load.Entities]).Document));
    }

    /// <summary>A mesh crosses as a name and a material crosses as its values.</summary>
    /// <remarks>
    /// The two halves of the asset decision, in one test. A material is six numbers and a texture
    /// reference, so the file holds all of it and the loading world makes a new one. A mesh is
    /// vertex data in no file, so the scene carries the name and the loading world supplies the
    /// geometry - a different mesh id, the same name.
    /// </remarks>
    [Fact]
    public void AMeshCrossesByNameAndAMaterialByValue()
    {
        SceneDocument document;

        using (World source = World.Create(new WorldSetup { Assets = new AssetSetup(Root) }))
        {

            MeshId mesh = source.CreateMesh(new MeshData { Positions = Triangle, Indices = Winding });
            source.NameMesh("triangle", mesh);

            ImageId texture = source.LoadImage("textures/checker.png");
            MaterialId material = source.CreateMaterial(
                MaterialSpec.Colored(0.5f, 0.25f, 0.75f).WithTexture(texture.Value));

            ComponentType<Transform> transform = source.Transform();
            ComponentType<GlobalTransform> global = source.GlobalTransform();
            Archetype node = source.CreateArchetype(transform.Id, global.Id);

            CommandBuffer commands = source.CreateCommandBuffer();
            ulong[] entities = commands.Spawn(node, 1).Entities.ToArray();
            source.Apply(commands);

            commands.SetMesh(entities[0], mesh, material);
            source.Apply(commands);

            SceneCapture captured = SceneFile.Capture(source, entities);
            document = captured.Document;

            Assert.Equal("triangle", document.Entities[0].Mesh);
            Assert.Contains(
                document.Assets,
                asset => asset.Kind == SceneAssetKind.Image && asset.Path == "textures/checker.png");

            SceneMaterial written = document.Assets
                .Single(asset => asset.Kind == SceneAssetKind.Material).Material!;

            Assert.Equal(0.5f, written.Red);
            Assert.Equal(0.25f, written.Green);
            Assert.Equal("textures/checker.png", written.Texture);
        }

        using World target = World.Create(new WorldSetup { Assets = new AssetSetup(Root) });

        // A different mesh, under the same name, which is the whole point of naming one.
        MeshId supplied = target.CreateMesh(new MeshData { Positions = Triangle, Indices = Winding });
        target.CreateMesh(new MeshData { Positions = Triangle, Indices = Winding });
        target.NameMesh("triangle", supplied);

        SceneLoad load = SceneFile.Apply(target, document);
        (MeshId Mesh, MaterialId Material) drawn = target.MeshOf(load.Entities[0])!.Value;

        Assert.Equal(supplied, drawn.Mesh);

        MaterialSpec rebuilt = target.SpecOf(drawn.Material);
        Assert.Equal(0.5f, rebuilt.Red);
        Assert.NotEqual(Assets.None, rebuilt.BaseColorTexture);
        Assert.Equal("textures/checker.png", target.PathOf(new ImageId(rebuilt.BaseColorTexture)));
    }

    /// <summary>
    /// A mesh that came from a file travels as a path, and needs nothing from whoever opens it.
    /// </summary>
    /// <remarks>
    /// A mesh a program generated can only be a name somebody has to satisfy; a mesh with a file
    /// behind it is a reference the engine can resolve on its own - so this loads into a world that
    /// has been given no meshes at all and still draws.
    /// </remarks>
    [Fact]
    public void AMeshFromAFileTravelsAsAPath()
    {
        const string Primitive = "models/pyramid.gltf#Mesh0/Primitive0";
        SceneDocument document;

        using (World source = World.Create(new WorldSetup { Assets = new AssetSetup(Root) }))
        {

            MeshId mesh = source.LoadMesh(Primitive);
            MaterialId material = source.CreateMaterial(MaterialSpec.Default);

            ComponentType<Transform> transform = source.Transform();
            ComponentType<GlobalTransform> global = source.GlobalTransform();
            Archetype node = source.CreateArchetype(transform.Id, global.Id);

            CommandBuffer commands = source.CreateCommandBuffer();
            ulong[] entities = commands.Spawn(node, 1).Entities.ToArray();
            source.Apply(commands);

            commands.SetMesh(entities[0], mesh, material);
            source.Apply(commands);

            SceneCapture captured = SceneFile.Capture(source, entities);
            document = captured.Document;

            SceneAsset written = document.Assets.Single(asset => asset.Kind == SceneAssetKind.Mesh);
            Assert.Equal(Primitive, written.Name);
            Assert.Equal(Primitive, written.Path);
            Assert.DoesNotContain(
                captured.Notes,
                note => note.Contains("no name", StringComparison.Ordinal));
        }

        // Nothing is supplied here: no CreateMesh, no NameMesh. The path is the whole reference.
        using World target = World.Create(new WorldSetup { Assets = new AssetSetup(Root) });

        SceneLoad load = SceneFile.Apply(target, document);

        Assert.DoesNotContain(load.Notes, note => note.Contains("mesh", StringComparison.Ordinal));

        (MeshId Mesh, MaterialId Material) drawn = target.MeshOf(load.Entities[0])!.Value;
        Assert.Equal(Primitive, target.PathOf(drawn.Mesh));
    }

    /// <summary>
    /// A sprite in a world that draws is saved without the square mesh and the material Bevy gives every sprite
    /// to draw it with (bevy_sprite_render 0.20.1, <c>src/sprite_mesh/mod.rs:47-80</c>), and nothing is said of
    /// them: a load gives them back from the sprite.
    /// </summary>
    [Fact]
    public void ASpriteIsSavedWithoutWhatBevyDrawsItWith()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Root), Rendering = new RenderSetup { Gpu = false } });
        SceneDocument made = SceneJson.Parse("""
            {
              "abyssScene": 1,
              "entities": [{ "name": "Hero", "transform": {}, "components": { "Sprite": {} } }]
            }
            """);
        ulong hero = SceneFile.Apply(world, made).Entities[0];
        for (int frame = 0; frame < 3; frame++)
        {
            world.RunBevyFrame();
        }

        Assert.Contains("Mesh2d", world.ComponentsOf(hero).Select(world.NameOf));

        SceneCapture captured = SceneFile.Capture(world, [hero]);
        Assert.Empty(captured.Notes);
        SceneEntity written = Assert.Single(captured.Document.Entities);
        Assert.Contains(written.Components, component => component.Name == "Sprite");
        Assert.DoesNotContain(written.Components, component => component.Name.StartsWith("Mesh", StringComparison.Ordinal));
    }

    /// <summary>
    /// A material that came from a model travels as a path too, and carries none of its numbers.
    /// </summary>
    /// <remarks>
    /// The same decision a mesh's path is made under, applied to the other half of a model. The
    /// file is the description, so writing the numbers instead would freeze a copy of what the
    /// model said the day the scene was saved - and re-exporting the model would then change how
    /// it looks everywhere except in the scene that uses it.
    /// </remarks>
    [Fact]
    public void AMaterialFromAModelTravelsAsAPath()
    {
        const string Primitive = "models/pyramid.gltf#Mesh0/Primitive0";
        const string Surface = "models/pyramid.gltf#Material0";
        SceneDocument document;

        using (World source = World.Create(new WorldSetup { Assets = new AssetSetup(Root) }))
        {

            MeshId mesh = source.LoadMesh(Primitive);
            MaterialId material = source.LoadMaterial(Surface);

            ComponentType<Transform> transform = source.Transform();
            ComponentType<GlobalTransform> global = source.GlobalTransform();
            Archetype node = source.CreateArchetype(transform.Id, global.Id);

            CommandBuffer commands = source.CreateCommandBuffer();
            ulong[] entities = commands.Spawn(node, 1).Entities.ToArray();
            source.Apply(commands);

            commands.SetMesh(entities[0], mesh, material);
            source.Apply(commands);

            // Captured before the file has arrived, deliberately: a scene is assembled on the
            // first frame, and a capture that needed the bytes would be a capture that waits.
            SceneCapture captured = SceneFile.Capture(source, entities);
            document = captured.Document;

            SceneAsset written = document.Assets
                .Single(asset => asset.Kind == SceneAssetKind.Material);

            Assert.Equal(Surface, written.Name);
            Assert.Equal(Surface, written.Path);
            Assert.Null(written.Material);
            Assert.DoesNotContain(
                captured.Notes,
                note => note.Contains("material", StringComparison.OrdinalIgnoreCase));
        }

        // And the file says so too: a material block with a path in it and no color.
        string json = SceneJson.ToJson(document);
        Assert.Contains(Surface, json, StringComparison.Ordinal);

        using World target = World.Create(new WorldSetup { Assets = new AssetSetup(Root) });

        SceneLoad load = SceneFile.Apply(target, document);
        Assert.Empty(load.Notes);

        (MeshId Mesh, MaterialId Material) drawn = target.MeshOf(load.Entities[0])!.Value;
        Assert.Equal(Surface, target.PathOf(drawn.Material));
        Assert.Equal(Primitive, target.PathOf(drawn.Mesh));
    }

    /// <summary>
    /// A material from a model that somebody has since changed travels as numbers instead.
    /// </summary>
    /// <remarks>
    /// <b>This is the whole reason editing a loaded material drops its path.</b> The rule above -
    /// the file is the description, so write the path - is right until somebody changes the
    /// surface, at which point the file is no longer the description and writing the path would
    /// silently discard the edit the next time the scene was opened. Nothing in the scene writer
    /// knows any of that; it asks the world whether the material came from a file, and after an
    /// edit the honest answer is no.
    /// </remarks>
    [Fact]
    public void AMaterialSomebodyChangedTravelsAsNumbers()
    {
        const string Primitive = "models/pyramid.gltf#Mesh0/Primitive0";
        const string Surface = "models/pyramid.gltf#Material0";
        SceneDocument document;

        using (World source = World.Create(new WorldSetup { Assets = new AssetSetup(Root) }).WithModels(Root))
        {
            MeshId mesh = source.LoadMesh(Primitive);
            MaterialId material = source.LoadMaterial(Surface);

            // The description has to have arrived before it can be changed: an edit is a whole
            // spec, and the spec somebody starts from is the one the file supplied.
            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            while (source.StateOf(material) == AssetState.Loading && DateTime.UtcNow < deadline)
            {
                source.RunBevyFrame();
                source.Tick();
                Thread.Sleep(2);
            }

            Assert.Equal(AssetState.Loaded, source.StateOf(material));

            MaterialSpec edited = source.SpecOf(material);
            edited.Metallic = 1f;
            edited.Transparency = AlphaKind.Blend;
            source.UpdateMaterial(material, edited);

            ComponentType<Transform> transform = source.Transform();
            ComponentType<GlobalTransform> global = source.GlobalTransform();
            Archetype node = source.CreateArchetype(transform.Id, global.Id);

            CommandBuffer commands = source.CreateCommandBuffer();
            ulong[] entities = commands.Spawn(node, 1).Entities.ToArray();
            source.Apply(commands);

            commands.SetMesh(entities[0], mesh, material);
            source.Apply(commands);

            SceneCapture captured = SceneFile.Capture(source, entities);
            document = captured.Document;

            SceneAsset written = document.Assets
                .Single(asset => asset.Kind == SceneAssetKind.Material);

            // Numbers, not the path - and the texture the model brought with it survives, because
            // an adopted image has a path of its own and that has not changed.
            Assert.Null(written.Path);
            Assert.NotNull(written.Material);
            Assert.Equal(1f, written.Material!.Metallic);
            Assert.Equal(AlphaKind.Blend, written.Material!.Transparency);
            Assert.StartsWith("models/pyramid.gltf#", written.Material!.Texture!, StringComparison.Ordinal);
        }

        using World target = World.Create(new WorldSetup { Assets = new AssetSetup(Root) });

        SceneLoad load = SceneFile.Apply(target, document);
        Assert.Empty(load.Notes);

        (MeshId Mesh, MaterialId Material) drawn = target.MeshOf(load.Entities[0])!.Value;
        MaterialSpec reopened = target.SpecOf(drawn.Material);

        Assert.Equal(1f, reopened.Metallic);
        Assert.Equal(AlphaKind.Blend, reopened.Transparency);
        Assert.NotEqual(Assets.None, reopened.BaseColorTexture);
    }

    /// <summary>Everything the widened material can say survives the round trip through a world.</summary>
    /// <remarks>
    /// The document test covers the file; this covers the two translations either side of it, which
    /// is where a field quietly dropped would actually happen.
    /// </remarks>
    [Fact]
    public void EveryPropertyOfAMaterialSurvivesAWorld()
    {
        SceneDocument document;

        using (World source = World.Create(new WorldSetup { Assets = new AssetSetup(Root) }))
        {

            ImageId texture = source.LoadImage("textures/checker.png");
            MaterialId material = source.CreateMaterial(new MaterialSpec
            {
                Red = 0.2f,
                Green = 0.4f,
                Blue = 0.6f,
                Alpha = 0.8f,
                EmissiveRed = 0.05f,
                EmissiveGreen = 0.1f,
                EmissiveBlue = 0.15f,
                EmissiveAlpha = 1f,
                Metallic = 0.9f,
                PerceptualRoughness = 0.3f,
                Reflectance = 0.7f,
                AlphaCutoff = 0.4f,
                TilingX = 3f,
                TilingY = 2f,
                OffsetX = 0.5f,
                OffsetY = 0.25f,
                Unlit = 1,
                DoubleSided = 1,
                FlipNormalMapY = 1,
                AlphaMode = (uint)AlphaKind.Mask,
                BaseColorTexture = texture.Value,
                EmissiveTexture = texture.Value,
                MetallicRoughnessTexture = texture.Value,
                NormalMapTexture = texture.Value,
                OcclusionTexture = texture.Value,
            });

            MeshId mesh = source.CreateMesh(new MeshData { Positions = Triangle, Indices = Winding });
            source.NameMesh("triangle", mesh);

            ComponentType<Transform> transform = source.Transform();
            Archetype node = source.CreateArchetype(transform.Id);

            CommandBuffer commands = source.CreateCommandBuffer();
            ulong[] entities = commands.Spawn(node, 1).Entities.ToArray();
            source.Apply(commands);
            commands.SetMesh(entities[0], mesh, material);
            source.Apply(commands);

            document = SceneJson.Parse(SceneJson.ToJson(SceneFile.Capture(source, entities).Document));
        }

        using World target = World.Create(new WorldSetup { Assets = new AssetSetup(Root) });

        MeshId supplied = target.CreateMesh(new MeshData { Positions = Triangle, Indices = Winding });
        target.NameMesh("triangle", supplied);

        SceneLoad load = SceneFile.Apply(target, document);
        MaterialSpec rebuilt = target.SpecOf(target.MeshOf(load.Entities[0])!.Value.Material);

        Assert.Equal(0.2f, rebuilt.Red);
        Assert.Equal(0.8f, rebuilt.Alpha);
        Assert.Equal(0.05f, rebuilt.EmissiveRed);
        Assert.Equal(0.15f, rebuilt.EmissiveBlue);
        Assert.Equal(0.9f, rebuilt.Metallic);
        Assert.Equal(0.3f, rebuilt.PerceptualRoughness);
        Assert.Equal(0.7f, rebuilt.Reflectance);
        Assert.Equal(0.4f, rebuilt.AlphaCutoff);
        Assert.Equal((3f, 2f, 0.5f, 0.25f), (rebuilt.TilingX, rebuilt.TilingY, rebuilt.OffsetX, rebuilt.OffsetY));
        Assert.Equal(1u, rebuilt.Unlit);
        Assert.Equal(1u, rebuilt.DoubleSided);
        Assert.Equal(1u, rebuilt.FlipNormalMapY);
        Assert.Equal(AlphaKind.Mask, rebuilt.Transparency);

        // One image, five slots: the keys are shared, so the scene loads the file once.
        Assert.Equal(rebuilt.BaseColorTexture, rebuilt.NormalMapTexture);
        Assert.Equal(rebuilt.EmissiveTexture, rebuilt.OcclusionTexture);
        Assert.Equal(
            "textures/checker.png",
            target.PathOf(new ImageId(rebuilt.MetallicRoughnessTexture)));
    }

    /// <summary>A mesh nobody named cannot be saved, and the capture says so.</summary>
    [Fact]
    public void AMeshWithNoNameIsReportedRatherThanGuessedAt()
    {
        using World source = World.Create(new WorldSetup { Assets = new AssetSetup(Root) });

        MeshId mesh = source.CreateMesh(new MeshData { Positions = Triangle, Indices = Winding });
        MaterialId material = source.CreateMaterial(MaterialSpec.Default);

        ComponentType<Transform> transform = source.Transform();
        Archetype node = source.CreateArchetype(transform.Id);

        CommandBuffer commands = source.CreateCommandBuffer();
        ulong[] entities = commands.Spawn(node, 1).Entities.ToArray();
        source.Apply(commands);

        commands.SetMesh(entities[0], mesh, material);
        source.Apply(commands);

        SceneCapture captured = SceneFile.Capture(source, entities);

        Assert.Null(captured.Document.Entities[0].Mesh);
        Assert.Null(captured.Document.Entities[0].Material);
        Assert.Contains(captured.Notes, note => note.Contains("no name", StringComparison.Ordinal));
    }

    /// <summary>A mesh the loading world was never given is reported, and the rest still loads.</summary>
    [Fact]
    public void AMeshNobodySuppliedIsReported()
    {
        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset { Name = "cube", Kind = SceneAssetKind.Mesh });
        document.Entities.Add(new SceneEntity
        {
            Mesh = "cube",
            Material = "material0",
            Components = [new SceneComponent { Name = "Transform" }],
        });

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, document);

        Assert.Single(load.Entities);
        Assert.Null(target.MeshOf(load.Entities[0]));
        Assert.Contains(load.Notes, note => note.Contains("cube", StringComparison.Ordinal));
    }

    /// <summary>A scene goes to a file on disk and comes back off it.</summary>
    [Fact]
    public void ASceneGoesThroughAFile()
    {
        string path = Path.Combine(Path.GetTempPath(), $"abyss-scene-{Guid.NewGuid():N}.json");
        (World source, Archetype node) = Populated();

        try
        {
            using (source)
            {
                SceneFile.Save(source, Spawn(source, node, 2), path);
            }

            Assert.True(File.Exists(path));

            using World target = World.Create();
            Thrust.Register(target);

            Assert.Equal(2, SceneFile.Open(target, path).Entities.Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Applying a scene adds to a world rather than replacing it.</summary>
    /// <remarks>
    /// What else is in the world - a camera, a light, another scene - is not the file's business,
    /// and a caller that wants a clean world despawns first.
    /// </remarks>
    [Fact]
    public void ASceneIsAppliedToAWorldRatherThanReplacingIt()
    {
        (World source, Archetype node) = Populated();
        SceneDocument document;

        using (source)
        {
            document = SceneFile.Capture(source, Spawn(source, node, 2)).Document;
        }

        (World target, Archetype other) = Populated();

        using (target)
        {
            Spawn(target, other, 5);
            SceneFile.Apply(target, document);

            // Five, two, and the scene the two are in.
            Assert.Equal(8, target.EntityCount);
        }
    }
}
