using System.Numerics;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// A model's prefab, made of what its import says of its nodes, materials and textures: its shape,
/// what each entity draws, and the ids a scene's overrides name its entities by.
/// </summary>
/// <remarks>
/// <b>Documents in and out, no world and no file</b>, as the expansion's tests are: what reaches a
/// world is a prefab like any other, which those tests and the prefab scene tests already cover.
/// </remarks>
public sealed class ModelPrefabTests
{
    private const string Crate = "models/props/crate.gltf";

    private static readonly AssetGuid Model = new(Guid.Parse("b6120000-0000-0000-0000-000000000001"));

    private static readonly AssetGuid Wood = new(Guid.Parse("b6120000-0000-0000-0000-000000000002"));

    private static ModelNode Node(string name, int? mesh = null, Vector3? at = null, params int[] children) =>
        new(name, at ?? Vector3.Zero, Quaternion.Identity, Vector3.One, mesh, children);

    private static ModelMesh Mesh(int index, params int?[] materials) =>
        new($"Mesh{index}", [.. materials.Select((material, primitive) => new ModelPrimitive($"Mesh{index}/Primitive{primitive}", material is int at ? $"Mesh{index}.Paint{at}" : $"Mesh{index}", material))]);

    private static ModelMaterial Paint(int index, int? color = null, int? normal = null) =>
        new($"Paint{index}", $"Material{index}", new SceneMaterial { BaseColor = new Color(0.5f, 1f, 1f), Roughness = 0.25f }, color, null, normal, null, null);

    private static ModelDescription Describe(IReadOnlyList<int> roots, IReadOnlyList<ModelNode> nodes, IReadOnlyList<ModelMesh>? meshes = null, IReadOnlyList<ModelMaterial>? materials = null, IReadOnlyList<ModelTexture>? textures = null) =>
        new(null, roots, nodes, meshes ?? [], materials ?? [], textures ?? []);

    private static SceneDocument Build(ModelDescription model, bool keep = false, List<string>? notes = null) =>
        ModelPrefab.Build(model, Crate, Model, keep, path => path == "models/props/textures/wood.png" ? Wood : AssetGuid.None, notes ?? []);

    private static SceneEntity Named(SceneDocument document, string name) =>
        document.Entities.Single(entity => entity.Name == name);

    private static double Field(SceneEntity entity, string field) =>
        entity.Components.Single(component => component.Name == "Transform").Fields.Single(said => said.Name == field).Values[0].Number;

    private static SceneAsset Asset(SceneDocument document, string? key) =>
        document.Assets.Single(asset => asset.Name == key);

    /// <summary>
    /// A file with one node at its top makes that node the root, named after the file, placed as
    /// the node is and drawing its mesh itself; its children hang from it.
    /// </summary>
    [Fact]
    public void OneNodeAtTheTopIsTheRootNamedAfterTheFile()
    {
        SceneDocument prefab = Build(Describe(
            [0],
            [Node("Body", 0, new Vector3(1, 2, 3), 1), Node("Lid", null, new Vector3(0, 1, 0))],
            [Mesh(0, 0)],
            [Paint(0)]));

        Assert.Equal(2, prefab.Entities.Count);
        SceneEntity root = prefab.Entities[0];
        Assert.Equal("crate", root.Name);
        Assert.Null(root.Parent);
        Assert.Equal((1d, 2d, 3d), (Field(root, "translation.x"), Field(root, "translation.y"), Field(root, "translation.z")));
        Assert.Equal(1d, Field(root, "rotation.w"));

        SceneAsset mesh = Asset(prefab, root.Mesh);
        Assert.Equal((SceneAssetKind.Mesh, "models/props/crate.gltf#Mesh0/Primitive0", Model), (mesh.Kind, mesh.Path, mesh.Guid));

        SceneAsset paint = Asset(prefab, root.Material);
        Assert.Equal(("Paint0", SceneAssetKind.Material), (paint.Name, paint.Kind));
        Assert.Equal((0.5f, 0.25f), (paint.Material!.BaseColor.R, paint.Material.Roughness));

        Assert.Equal(0, Named(prefab, "Lid").Parent);

        // Every node seen as what it is under is, as Bevy's glTF loader spawns each.
        Assert.All(prefab.Entities, entity => Assert.Equal("\"Inherited\"", entity.Components.Single(component => component.Name == "Visibility").Fields.Single().Choice));
    }

    /// <summary>
    /// Preserve Hierarchy, or a file with several nodes at its top, gives the prefab a root of its
    /// own, named after the file and placed nowhere in particular, the nodes under it.
    /// </summary>
    [Fact]
    public void PreserveHierarchyOrSeveralNodesAtTheTopGiveARootOfItsOwn()
    {
        ModelDescription one = Describe([0], [Node("Body", null, new Vector3(1, 2, 3))]);
        SceneDocument kept = Build(one, keep: true);

        Assert.Equal(["crate", "Body"], kept.Entities.Select(entity => entity.Name));
        Assert.Equal(0d, Field(kept.Entities[0], "translation.x"));
        Assert.Equal(0, kept.Entities[1].Parent);
        Assert.Equal(1d, Field(kept.Entities[1], "translation.x"));

        SceneDocument several = Build(Describe([0, 1], [Node("Left"), Node("Right")]));
        Assert.Equal(["crate", "Left", "Right"], several.Entities.Select(entity => entity.Name));
        Assert.Equal([null, 0, 0], several.Entities.Select(entity => entity.Parent));
    }

    /// <summary>
    /// A node keeps its id with Preserve Hierarchy on or off, and through an import made again:
    /// the id is the model's identity and the names above it, nothing else.
    /// </summary>
    [Fact]
    public void ANodesIdIsItsModelAndTheNamesAboveIt()
    {
        ModelDescription model = Describe([0], [Node("Body", null, null, 1), Node("Lid")]);

        SceneDocument plain = Build(model);
        SceneDocument kept = Build(model, keep: true);
        SceneDocument again = Build(model with { Nodes = [Node("Body", null, new Vector3(5, 5, 5), 1), Node("Lid", null, Vector3.UnitY)] });

        ulong lid = Assert.IsType<ulong>(Named(plain, "Lid").Id);
        Assert.Equal(lid, Named(kept, "Lid").Id);
        Assert.Equal(lid, Named(again, "Lid").Id);
        Assert.Equal(plain.Entities[0].Id, Named(kept, "Body").Id);
        Assert.NotEqual(kept.Entities[0].Id, Named(kept, "Body").Id);

        Assert.InRange(lid, 1ul, (1ul << 48) - 1);

        SceneDocument other = ModelPrefab.Build(model, Crate, new AssetGuid(Guid.NewGuid()), false, _ => AssetGuid.None, []);
        Assert.NotEqual(lid, Named(other, "Lid").Id);
    }

    /// <summary>
    /// A mesh of several primitives has a child for each, named as Bevy's loader names them; two
    /// siblings of one name are told apart, and every id in a prefab is its own.
    /// </summary>
    [Fact]
    public void AMeshOfSeveralPrimitivesHasAChildForEach()
    {
        SceneDocument prefab = Build(Describe(
            [0],
            [Node("Body", 0, null, 1, 2), Node("Leg"), Node("Leg")],
            [Mesh(0, 0, 1, null)],
            [Paint(0), Paint(1)]));

        SceneEntity root = prefab.Entities[0];
        Assert.Null(root.Mesh);

        SceneEntity[] parts = [.. prefab.Entities.Where(entity => entity.Parent == 0 && entity.Mesh is not null)];
        Assert.Equal(["Mesh0.Paint0", "Mesh0.Paint1", "Mesh0"], parts.Select(part => part.Name));
        Assert.Equal(["models/props/crate.gltf#Mesh0/Primitive0", "models/props/crate.gltf#Mesh0/Primitive1", "models/props/crate.gltf#Mesh0/Primitive2"], parts.Select(part => Asset(prefab, part.Mesh).Path));
        Assert.Equal(["Paint0", "Paint1", "DefaultMaterial"], parts.Select(part => part.Material));
        Assert.Equal(new SceneMaterial(), Asset(prefab, "DefaultMaterial").Material);

        // Primitives with no material of their own and with vertex colors are tinted by them.
        SceneDocument colored = Build(Describe([0], [Node("Body", 0)], [Mesh(0, (int?)null)]) with { DefaultVertexColors = true });
        Assert.Equal(new SceneMaterial { VertexColors = true }, Asset(colored, "DefaultMaterial").Material);

        Assert.Equal(2, prefab.Entities.Count(entity => entity.Name == "Leg"));
        Assert.Equal(prefab.Entities.Count, prefab.Entities.Select(entity => entity.Id).Distinct().Count());
    }

    /// <summary>
    /// A texture the model carries is the image its import made, named by the model's identity and
    /// its label; one beside the model is the project's file, by its identity; one that could not
    /// be imported, or is outside the asset root, is left out of the material, the second said.
    /// </summary>
    [Fact]
    public void ATexturesImageIsTheImportsOrTheProjectsFile()
    {
        ModelTexture[] textures =
        [
            new("Texture0", null, ImportSettings.NothingSaid, null),
            new("Texture1", "textures/wood.png", ImportSettings.NothingSaid, null),
            new("Texture2", null, ImportSettings.NothingSaid, "a JPEG"),
            new("Texture3", "../../../outside.png", ImportSettings.NothingSaid, null),
        ];
        var notes = new List<string>();
        SceneDocument prefab = Build(
            Describe([0, 1, 2, 3], [Node("A", 0), Node("B", 1), Node("C", 2), Node("D", 3)], [Mesh(0, 0), Mesh(1, 1), Mesh(2, 2), Mesh(3, 3)], [Paint(0, 0, 0), Paint(1, 1), Paint(2, 2), Paint(3, 3)], textures),
            notes: notes);

        SceneMaterial carried = Asset(prefab, "Paint0").Material!;
        Assert.Equal(carried.Texture, carried.NormalMapTexture);
        SceneAsset image = Asset(prefab, carried.Texture);
        Assert.Equal((SceneAssetKind.Image, "models/props/crate.gltf#Texture0", Model), (image.Kind, image.Path, image.Guid));

        SceneAsset beside = Asset(prefab, Asset(prefab, "Paint1").Material!.Texture);
        Assert.Equal(("models/props/textures/wood.png", Wood), (beside.Path, beside.Guid));

        Assert.Null(Asset(prefab, "Paint2").Material!.Texture);
        Assert.Null(Asset(prefab, "Paint3").Material!.Texture);
        Assert.Contains("../../../outside.png", Assert.Single(notes), StringComparison.Ordinal);
        Assert.Equal(2, prefab.Assets.Count(asset => asset.Kind == SceneAssetKind.Image));
    }

    /// <summary>The description the engine writes is read as it says it.</summary>
    [Fact]
    public void TheEnginesDescriptionIsReadAsItSaysIt()
    {
        const string written = """
            {"importer":1,"scene":"Yard","roots":[0],
             "nodes":[{"name":"Crate","translation":[1,2,3],"rotation":[0,1,0,0],"scale":[2,2,2],"mesh":0,"children":[]}],
             "meshes":[{"name":"Crate","primitives":[{"label":"Mesh0/Primitive0","name":"Crate.Wood","material":0}]}],
             "materials":[{"name":"Wood","label":"Material0","baseColor":[0.5,0.25,0.125,0.75],"baseColorTexture":0,"metallic":1,"roughness":0.5,
                           "metallicRoughnessTexture":null,"normalTexture":1,"occlusionTexture":null,"emissive":[4,2,0],"emissiveTexture":null,
                           "alpha":"mask","alphaCutoff":0.25,"doubleSided":true,"unlit":false,"vertexColors":true,"uv1Textures":24}],
             "textures":[{"label":"Texture0","file":null,"color":0,"filter":1,"wrap":1,"wrapV":2,"textureType":0,"problem":null},
                         {"label":"Texture1","file":"bump.png","color":2,"filter":3,"wrap":3,"wrapV":0,"textureType":1,"problem":"no"}],
             "clips":[],"takes":[],"skins":[],"morphChannels":0,"defaultVertexColors":true,"paths":[],"rootBone":null}
            """;

        ModelDescription read = ModelDescription.Parse(written);
        Assert.Equal("Yard", read.Scene);

        ModelNode crate = Assert.Single(read.Nodes);
        Assert.Equal(("Crate", new Vector3(1, 2, 3), new Quaternion(0, 1, 0, 0), new Vector3(2), 0), (crate.Name, crate.Translation, crate.Rotation, crate.Scale, crate.Mesh));
        Assert.Equal(new ModelPrimitive("Mesh0/Primitive0", "Crate.Wood", 0), Assert.Single(Assert.Single(read.Meshes).Primitives));

        ModelMaterial wood = Assert.Single(read.Materials);
        // The description says its colors linear, as Bevy's material holds them; a scene's material says them in sRGB.
        Assert.Equal(Color.FromLinear(new Vector4(0.5f, 0.25f, 0.125f, 0.75f)), wood.Surface.BaseColor);
        Assert.Equal(Color.FromLinear(new Vector4(4f, 2f, 0f, 1f)), wood.Surface.Emissive);
        Assert.Equal((AlphaKind.Mask, 0.25f, true, false), (wood.Surface.Transparency, wood.Surface.AlphaCutoff, wood.Surface.DoubleSided, wood.Surface.Unlit));
        Assert.Equal((0, 1, (int?)null), (wood.BaseColorTexture, wood.NormalTexture, wood.OcclusionTexture));
        Assert.Equal(StandardTextures.Normal | StandardTextures.Occlusion, wood.Surface.Uv1Textures);
        Assert.True(wood.Surface.VertexColors);
        Assert.True(read.DefaultVertexColors);

        ModelTexture bump = read.Textures[1];
        Assert.Equal(("bump.png", "no"), (bump.File, bump.Problem));
        Assert.Equal((ImportColor.Linear, ImportFilter.Trilinear, ImportWrap.Mirror, ImportTextureType.NormalMap), (bump.Settings.Color, bump.Settings.Filter, bump.Settings.Wrap, bump.Settings.TextureType));
        Assert.Equal(ImportWrap.Default, bump.Settings.WrapV);
        Assert.Equal((ImportFilter.Point, ImportWrap.Clamp, ImportWrap.Repeat), (read.Textures[0].Settings.Filter, read.Textures[0].Settings.Wrap, read.Textures[0].Settings.WrapV));

        Assert.Throws<InvalidDataException>(() => ModelDescription.Parse("{\"roots\": 3}"));
    }

    /// <summary>
    /// Cast Shadows and Receive Shadows off put Bevy's markers on every entity drawing one of the
    /// model's meshes, and on nothing else; on, nothing.
    /// </summary>
    [Fact]
    public void ShadowsOffMarkEveryMeshTheModelDraws()
    {
        ModelDescription model = Describe(
            [0],
            [Node("Body", 0, null, 1, 2), Node("Lid", 1), Node("Hinge")],
            [Mesh(0, 0), Mesh(1, 0, 1)],
            [Paint(0), Paint(1)]);

        static IEnumerable<string> Marked(SceneDocument prefab, string marker) =>
            prefab.Entities.Where(entity => entity.Components.Any(component => component.Name == marker)).Select(entity => entity.Name!);

        SceneDocument plain = Build(model);
        Assert.Empty(Marked(plain, ModelPrefab.NoShadowCast));
        Assert.Empty(Marked(plain, ModelPrefab.NoShadowReceived));

        SceneDocument dark = ModelPrefab.Build(model, Crate, Model, false, _ => AssetGuid.None, [], remapped: null, castShadows: false, receiveShadows: false);
        string[] drawn = [.. dark.Entities.Where(entity => entity.Mesh is not null).Select(entity => entity.Name!)];
        Assert.Equal(3, drawn.Length);
        Assert.Equal(drawn, Marked(dark, ModelPrefab.NoShadowCast));
        Assert.Equal(drawn, Marked(dark, ModelPrefab.NoShadowReceived));
        Assert.DoesNotContain("Hinge", Marked(dark, ModelPrefab.NoShadowCast));

        SceneDocument lit = ModelPrefab.Build(model, Crate, Model, false, _ => AssetGuid.None, [], remapped: null, castShadows: false);
        Assert.Equal(drawn, Marked(lit, ModelPrefab.NoShadowCast));
        Assert.Empty(Marked(lit, ModelPrefab.NoShadowReceived));
    }

    /// <summary>
    /// A node carrying a camera is Bevy's 3D camera, switched off, projecting as the file says: in
    /// perspective by its field of view and planes, or orthographically by its height; loaded into a
    /// world, it is off and its projection is the file's.
    /// </summary>
    [Fact]
    public void ACameraNodeIsACameraSwitchedOff()
    {
        ModelDescription model = Describe(
            [0, 1],
            [
                Node("Lens") with { Camera = new ModelCamera(0.75f, 0f, 0.25f, 500f) },
                Node("Map") with { Camera = new ModelCamera(null, 12f, 0.5f, 100f) },
            ]);
        SceneDocument prefab = Build(model);

        SceneEntity lens = Named(prefab, "Lens");
        Assert.Contains(lens.Components, component => component.Name == "Camera3d");
        SceneField active = Assert.Single(lens.Components.Single(component => component.Name == "Camera").Fields);
        Assert.Equal(("is_active", 0d), (active.Name, active.Values[0].Number));
        Assert.Equal("""{"Perspective":{"fov":0.75,"near":0.25,"far":500}}""", lens.Components.Single(component => component.Name == "Projection").Fields[0].Choice);
        Assert.Equal(
            """{"Orthographic":{"scaling_mode":{"FixedVertical":{"viewport_height":12}},"near":0.5,"far":100}}""",
            Named(prefab, "Map").Components.Single(component => component.Name == "Projection").Fields[0].Choice);

        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();
        SceneLoad load = SceneFile.Apply(world, prefab);
        Assert.Empty(load.Notes);
        ulong placed = load.Named["Lens"];
        ComponentLayout camera = world.LayoutOf("Camera");
        var bytes = new byte[camera.Size];
        world.ReadComponent(placed, camera.Id, bytes);
        Assert.Equal(0, bytes[camera["is_active"].Offset]);
        Assert.Contains("\"fov\":0.75", world.ChoicesIn(placed, world.LayoutOf("Projection").Id)[string.Empty], StringComparison.Ordinal);
    }

    private sealed class Shelf(SceneDocument prefab) : IPrefabSource
    {
        public AssetGuid Id { get; } = new(Guid.NewGuid());

        public SceneDocument? Open(AssetGuid id, string? path, out string why)
        {
            why = id == Id ? string.Empty : "nothing on this shelf has that identity";
            return id == Id ? prefab : null;
        }
    }

    /// <summary>
    /// A camera whose clip distances are the ones Bevy starts a projection at says only its field of
    /// view or height, as a scene says of an instance's, so an instance of the model no one changed
    /// is saved with no override of it.
    /// </summary>
    [Fact]
    public void ACameraAtBevysClipDistancesIsNoOverrideOfItsInstance()
    {
        ModelDescription model = Describe(
            [0, 1],
            [
                Node("Lens") with { Camera = new ModelCamera(0.6939552f, 0f, 0.1f, 1000f) },
                Node("Map") with { Camera = new ModelCamera(null, 12f, 0f, 1000f) },
            ]);
        SceneDocument prefab = Build(model);
        Assert.Equal("""{"Perspective":{"fov":0.6939552}}""", Named(prefab, "Lens").Components.Single(component => component.Name == "Projection").Fields[0].Choice);
        Assert.Equal(
            """{"Orthographic":{"scaling_mode":{"FixedVertical":{"viewport_height":12}}}}""",
            Named(prefab, "Map").Components.Single(component => component.Name == "Projection").Fields[0].Choice);

        using World world = World.Create();
        world.Transform();
        world.GlobalTransform();
        var shelf = new Shelf(prefab);
        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "model", Kind = SceneAssetKind.Prefab, Path = Crate, Guid = shelf.Id });
        scene.Entities.Add(new SceneEntity { Id = 1, Name = "Crate", Prefab = "model" });
        SceneId id = world.CreateScene();
        Assert.Empty(SceneFile.Apply(world, scene, id, AssetDatabase.Empty, shelf).Notes);

        SceneCapture captured = SceneFile.Capture(world, SceneFile.EntitiesIn(world, id), AssetDatabase.Empty, shelf);
        Assert.Empty(Assert.Single(captured.Document.Entities).Overrides);
    }
}
