using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics3D.Tests;

/// <summary>
/// What Physics 3D bakes of a model's meshes as the editor imports it: a mesh saved and restored as
/// Jolt saves it, refused where another version saved it; a collider of a baked mesh restored
/// rather than made as the game plays; and a model ticked for baking as a Mesh Collider 3D of it is
/// added in the editor.
/// </summary>
public sealed partial class Physics3DTests
{
    private const string Pyramid = "models/pyramid.gltf";
    private const string PyramidMesh = "models/pyramid.gltf#Mesh0/Primitive0";

    private string PyramidImport => Path.Combine(_root, "cache", "pyramid" + ModelImporter.Extension);

    /// <summary>A mesh saved is restored with its triangles and its hull as they were; bytes another version of Jolt saved, or cut short, are none.</summary>
    [Fact]
    public void AMeshIsSavedAndRestoredAsJoltSavesIt()
    {
        nint made = Jolt.CreateMesh(new MeshGeometry([.. Enumerable.Range(0, CubeCorners.Length / 3).Select(at => new Vector3(CubeCorners[at * 3], CubeCorners[(at * 3) + 1], CubeCorners[(at * 3) + 2]))], CubeTriangles));
        byte[] saved = Jolt.Save(made);
        Vector3[] hull = Jolt.EdgesOf(made, hull: true);
        Jolt.DestroyMesh(made);

        nint restored = Jolt.Restore(saved);
        Assert.NotEqual(0, restored);
        Assert.Equal(hull, Jolt.EdgesOf(restored, hull: true));
        Assert.Equal(saved, Jolt.Save(restored));
        Jolt.DestroyMesh(restored);

        byte[] later = [.. saved];
        later[8]++;
        Assert.Equal(0, Jolt.Restore(later));
        Assert.Equal(0, Jolt.Restore([.. saved.Take(saved.Length - 3)]));
        Assert.Equal(0, Jolt.Restore([1, 2, 3]));

        // The triangles' shape cut short inside, its length said as cut: Jolt reads past what it was given.
        long triangles = BitConverter.ToInt64(saved, 12);
        byte[] cut = [.. saved.Take(12), .. BitConverter.GetBytes(triangles - 16), .. saved.Skip(20).Take((int)triangles - 16), .. saved.Skip(20 + (int)triangles)];
        Assert.Equal(0, Jolt.Restore(cut));
    }

    /// <summary>
    /// A Mesh Collider 3D of a mesh baked as its model was imported is restored from the bake rather
    /// than made as the game plays, and met as one made would be: a ray down onto the pyramid hits it.
    /// </summary>
    [Fact]
    public void AColliderOfABakedMeshIsRestoredFromTheBake()
    {
        MeshId mesh = ImportedPyramid();
        using var editing = new Schedule(_world);
        editing.AddPlugin(new MeshColliders3DBaking());
        using var done = new ManualResetEventSlim();
        _world.BakeModel(PyramidImport, [PhysicsWorld3D.Baker], _ => done.Set());
        Assert.True(done.Wait(TimeSpan.FromSeconds(30)), "baked");
        _world.ForgetBaked(Pyramid);

        Carrying(Spawn(Vector3.Zero, (_meshCollider, new MeshCollider3D())), mesh);
        Run(1);

        Assert.Equal((1, 1), (_physics.Bodies.MeshesRestored, _physics.Bodies.MeshCount));
        Assert.NotNull(_physics.Raycast(new Vector3(0f, 10f, 0f), -Vector3.UnitY));
    }

    /// <summary>A model is asked to be ticked for Physics 3D as a Mesh Collider 3D of one of its meshes is added in the editor; one of no model's asks nothing.</summary>
    [Fact]
    public void AMeshColliderAddedInTheEditorAsksForItsModelToBeBaked()
    {
        MeshId mesh = ImportedPyramid();
        using var editing = new Schedule(_world);
        editing.AddPlugin(new MeshColliders3DBaking());
        Assert.Contains(_world.Bakers(), baker => baker is { Name: PhysicsWorld3D.Baker, Title: "Physics 3D" });

        ulong shaped = Carrying(Spawn(Vector3.Zero, (_box, new BoxCollider3D())), mesh);
        _world.AddComponent(shaped, _meshCollider.Id);
        _world.FillAddedInEditor(shaped, _meshCollider.Id);
        ulong made = Carrying(Spawn(Vector3.Zero, (_box, new BoxCollider3D())), Mesh(CubeCorners, CubeTriangles));
        _world.AddComponent(made, _meshCollider.Id);
        _world.FillAddedInEditor(made, _meshCollider.Id);

        Assert.Equal([new BakeWanted(Pyramid, PhysicsWorld3D.Baker)], _world.BakesWanted(0));
    }

    /// <summary>The pyramid imported as the editor imports it, the world told of its import, and its mesh loaded.</summary>
    private MeshId ImportedPyramid([System.Runtime.CompilerServices.CallerFilePath] string here = "")
    {
        string source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "assets", "models", "pyramid.gltf"));
        ModelImporter.Import(source, ImportSettings.NothingSaid, PyramidImport);
        _world.UseImportedModel(Pyramid, PyramidImport);
        MeshId mesh = _world.LoadMesh(PyramidMesh);
        for (int step = 0; step < 5_000 && _world.StateOf(mesh) != AssetState.Loaded; step++)
        {
            _world.RunBevyFrame();
            _world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(AssetState.Loaded, _world.StateOf(mesh));
        return mesh;
    }
}
