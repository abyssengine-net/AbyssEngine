using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.App.Tests;

/// <summary>The editor saves its scene the way the game's project says scenes are written.</summary>
public sealed class SceneSaveTests
{
    /// <summary>
    /// A grid of cubes, saved as a project that says nothing writes them - nothing of a transform
    /// a load starts as it is - and as one that forces every field writes them: all ten numbers.
    /// </summary>
    [Fact]
    public void TheSceneIsSavedAsTheProjectSays()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var scene = new Scene(world);
        _ = new CubeGrid(world, scene.Id, 4);

        string folder = Path.Combine(Path.GetTempPath(), $"abyss-save-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);

        try
        {
            string some = Path.Combine(folder, "some.scene");
            string every = Path.Combine(folder, "every.scene");

            SceneCapture plain = scene.Save(some);
            scene.Writing = new SceneWriting { ForceSerializeAllFields = true };
            SceneCapture forced = scene.Save(every);

            int Fields(SceneCapture captured) =>
                captured.Document.Entities.Max(entity => entity.Components.Single(component => component.Name == "Transform").Fields.Count);

            Assert.True(Fields(plain) < 10);
            Assert.Equal(10, Fields(forced));
            Assert.True(new FileInfo(every).Length > new FileInfo(some).Length);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// A scene made in the Project panel opens with its Main Camera, Bevy's camera, a unit up and ten
    /// back, and its Directional Light, Bevy's, three up and casting shadows.
    /// </summary>
    [Fact]
    public void ANewSceneOpensWithItsCameraAndItsLight()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var scene = new Scene(world);

        string folder = Path.Combine(Path.GetTempPath(), $"abyss-new-scene-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);

        try
        {
            string path = Path.Combine(folder, "NewScene.scene");
            File.WriteAllText(path, SceneJson.ToJson(NewEntity.NewScene()));

            SceneLoad opened = scene.Open(path);
            Assert.Equal(["Main Camera", "Directional Light"], opened.Entities.Select(world.EntityName));

            ulong camera = opened.Entities[0];
            Assert.Contains(world.LayoutOf("Camera3d").Id, world.ComponentsOf(camera));
            Transform seeing = Placed(world, camera);
            Assert.Equal((0f, 1f, 10f), (seeing.TranslationX, seeing.TranslationY, seeing.TranslationZ));

            ulong light = opened.Entities[1];
            Assert.Contains(world.LayoutOf("DirectionalLight").Id, world.ComponentsOf(light));
            Assert.Equal(3f, Placed(world, light).TranslationY);

            SceneEntity saved = scene.Save(path).Document.Entities[1];
            Assert.Equal([1d], Assert.Single(saved.Components.Single(component => component.Name == "DirectionalLight").Fields).Values);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// A new scene takes the open one's place: what was open goes, the template's entities are the
    /// scene's, it is Untitled, and it saves as any scene does; one made from Empty holds nothing.
    /// </summary>
    [Fact]
    public void ANewSceneTakesTheOpenOnesPlace()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var scene = new Scene(world);
        scene.Make(NewEntity.Cube.Document("Old", atTop: true));
        SceneId was = scene.Id;
        int before = world.EntityCount;

        SceneLoad made = scene.New(SceneTemplate.Basic.Document());
        Assert.NotEqual(was, scene.Id);
        Assert.Equal(made.Scene, scene.Id);
        Assert.Equal("Untitled", world.EntityName(scene.Id.Value));
        Assert.Equal(["Main Camera", "Directional Light"], SceneFile.EntitiesIn(world, scene.Id).Select(world.EntityName));
        // The old scene and its cube gone, the new scene and its two come.
        Assert.Equal(before + 1, world.EntityCount);

        string folder = Path.Combine(Path.GetTempPath(), $"abyss-new-scene-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            SceneCapture saved = scene.Save(Path.Combine(folder, "fresh.scene"));
            Assert.Equal(["Main Camera", "Directional Light"], saved.Document.Entities.Select(entity => entity.Name));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        scene.New(SceneTemplate.Empty.Document());
        Assert.Empty(SceneFile.EntitiesIn(world, scene.Id));
    }

    /// <summary>Where <paramref name="entity"/> is, as its transform says.</summary>
    private static Transform Placed(World world, ulong entity)
    {
        using var query = world.CreateQuery(world.Transform().Read());
        using var chunks = query.Resolve();
        foreach (Chunk chunk in chunks)
        {
            int at = chunk.Entities.IndexOf(entity);
            if (at >= 0)
            {
                return chunk.GetReadOnlySpan<Transform>(0)[at];
            }
        }

        throw new InvalidOperationException($"{entity} has no transform");
    }

    /// <summary>
    /// What the hierarchy makes is the scene's: saved with it, a light with what it was made with,
    /// and there again when the file is opened.
    /// </summary>
    [Fact]
    public void AnEntityMadeInTheHierarchyIsSavedWithTheScene()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var scene = new Scene(world);
        ulong made = scene.Make(NewEntity.DirectionalLight.Document("Sun", atTop: true));
        Assert.NotEqual(0UL, made);

        string folder = Path.Combine(Path.GetTempPath(), $"abyss-made-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);

        try
        {
            string path = Path.Combine(folder, "lit.scene");
            SceneEntity saved = Assert.Single(scene.Save(path).Document.Entities);
            Assert.Equal("Sun", saved.Name);

            SceneComponent light = Assert.Single(saved.Components, component => component.Name == "DirectionalLight");
            Assert.Equal([1d], Assert.Single(light.Fields, field => field.Name == "shadow_maps_enabled").Values);
            Assert.Contains(saved.Components.Single(component => component.Name == "Transform").Fields, field => field.Name == "rotation.w");

            SceneLoad opened = scene.Open(path);
            ulong again = Assert.Single(opened.Entities);
            Assert.Equal("Sun", world.EntityName(again));
            Assert.Contains(world.LayoutOf("DirectionalLight").Id, world.ComponentsOf(again));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// The 3D objects made in the hierarchy are saved with the scene, each naming the engine's
    /// mesh it is drawn with and writing its white surface out; and opened in another world, as a
    /// built game opens it, nobody having given that world a mesh, each is drawn with the engine's
    /// again. The engine's names are its own, which nothing else is given.
    /// </summary>
    [Fact]
    public void AnObjectIsSavedNamingTheEnginesMeshAndOpenedAnywhere()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var scene = new Scene(world);
        foreach (NewEntity what in NewEntity.Objects)
        {
            Assert.NotEqual(0UL, scene.Make(what.Document(what.Name, atTop: true)));
        }

        string path = Path.Combine(Path.GetTempPath(), $"abyss-objects-{Guid.NewGuid():N}.scene");

        try
        {
            SceneDocument saved = scene.Save(path).Document;
            Assert.Equal(
                ["Capsule", "Cube", "Cylinder", "Plane", "Quad", "Sphere"],
                saved.Assets.Where(asset => asset.Kind == SceneAssetKind.Mesh).Select(asset => asset.Name).Order());
            Assert.All(saved.Assets.Where(asset => asset.Kind == SceneAssetKind.Mesh), mesh => Assert.Null(mesh.Path));
            Assert.All(saved.Entities, entity => Assert.Equal(entity.Name, entity.Mesh));

            using World elsewhere = World.Create(new WorldSetup { Assets = new AssetSetup() });
            SceneLoad opened = SceneFile.Apply(elsewhere, SceneJson.Parse(File.ReadAllText(path)), elsewhere.CreateScene(), AssetDatabase.Empty);

            Assert.Empty(opened.Notes);
            Assert.Equal(6, opened.Entities.Count);
            Assert.All(opened.Entities, entity =>
            {
                (MeshId mesh, MaterialId surface) = Assert.IsType<(MeshId, MaterialId)>(elsewhere.MeshOf(entity));
                Assert.Equal(elsewhere.EntityName(entity), elsewhere.NameOfMesh(mesh));
                Assert.Equal(1f, elsewhere.SpecOf(surface).BaseColor.G);
            });

            MeshId other = Assert.IsType<(MeshId, MaterialId)>(elsewhere.MeshOf(opened.Entities[0])).Item1;
            AbyssException refused = Assert.Throws<AbyssException>(() => elsewhere.NameMesh("Sphere", other));
            Assert.Equal(AbyssStatus.InvalidAssetName, refused.Status);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// What is deleted is not saved, and what is put back is the scene's again, under the names
    /// the scene gave it and where it was: a save before the delete and one after the undo agree to
    /// the byte.
    /// </summary>
    [Fact]
    public void AnEntityDeletedIsNotSavedAndOnePutBackIsAsItWas()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var scene = new Scene(world);
        ulong sun = scene.Make(NewEntity.DirectionalLight.Document("Sun", atTop: true));
        ulong lamp = scene.Make(NewEntity.PointLight.Document("Lamp", atTop: true));
        world.Place(scene.Make(NewEntity.Empty.Document("Ray", atTop: false)), sun, 0, keepWorld: false);

        string folder = Path.Combine(Path.GetTempPath(), $"abyss-deleted-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);

        try
        {
            string before = Path.Combine(folder, "before.scene");
            string after = Path.Combine(folder, "after.scene");
            scene.Save(before);

            TakenEntities taken = world.TakeEntities(sun, 1);
            Assert.Equal((new Placement(0, lamp), 2), (taken.Was, taken.Count));
            Assert.Equal(["Lamp"], scene.Save(after).Document.Entities.Select(entity => entity.Name));

            ulong back = world.PutBackEntities(1)[0].Is;
            world.Place(back, taken.Was.Parent, taken.Was.Before, keepWorld: false);
            scene.Save(after);

            Assert.Equal(File.ReadAllText(before), File.ReadAllText(after));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// The open scene's file goes where the Project panel puts it - renamed, or moved with a folder
    /// it is in - so Save writes the file that was opened; deleted, it is nowhere, and Save asks.
    /// A change to something else, one that was not made, or a scene outside the project, leaves it.
    /// </summary>
    [Fact]
    public void TheOpenScenesFileGoesWhereTheProjectPanelPutsIt()
    {
        // The Project panel's paths start from the project's folder, with the top-level folder first.
        string project = Path.Combine(Path.GetTempPath(), "abyss-follow");
        string scene = Path.Combine(project, "assets", "levels", "pylon.prefab");

        FileChange Moved(string from, string to) => new(FileChangeKind.Moved, from, to, string.Empty, true);

        Assert.Equal(
            Path.Combine(project, "assets", "levels", "tower.scene"),
            Program.Follow(project, scene, new FileChange(FileChangeKind.Renamed, "assets/levels/pylon.prefab", "assets/levels/tower.scene", string.Empty, true)));

        Assert.Equal(
            Path.Combine(project, "assets", "old", "levels", "pylon.prefab"),
            Program.Follow(project + Path.DirectorySeparatorChar, scene, Moved("assets/levels", "assets/old/levels")));

        Assert.Null(Program.Follow(project, scene, new FileChange(FileChangeKind.Deleted, "assets/levels", string.Empty, string.Empty, true)));

        Assert.Equal(scene, Program.Follow(project, scene, Moved("assets/textures", "assets/old/textures")));
        Assert.Equal(scene, Program.Follow(project, scene, Moved("scripts/levels", "scripts/old/levels")));
        Assert.Equal(scene, Program.Follow(project, scene, Moved("assets/levels", "assets/old") with { Done = false }));

        string outside = Path.Combine(Path.GetTempPath(), "elsewhere", "pylon.prefab");
        Assert.Equal(outside, Program.Follow(project, outside, new FileChange(FileChangeKind.Deleted, "..", string.Empty, string.Empty, true)));
    }
}
