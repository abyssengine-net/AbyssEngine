using Abyss.Core;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Geometry that came out of a file somebody modeled.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is worth testing here is how little is new.</b> A loaded mesh lands in the same list as
/// one built from vertex data, takes an id from the same range, and is attached to an entity by
/// the same command — so these check that it really is indistinguishable downstream, and that the
/// one thing which <i>is</i> different, the path it came from, is readable.
/// </para>
/// <para>
/// Headless, like every other asset test: geometry is numbers until something uploads it.
/// </para>
/// </remarks>
public sealed class MeshLoadTests
{
    private const string Primitive = "models/pyramid.gltf#Mesh0/Primitive0";

    private static readonly float[] Triangle = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f];
    private static readonly uint[] Winding = [0, 1, 2];

    private static string Root => Path.Combine(AppContext.BaseDirectory, "assets");

    private static World Loaded() =>
        World.Create(new WorldSetup { Assets = new AssetSetup(Root) });

    /// <summary>Runs frames until a mesh gets where it is going, or long enough that it will not.</summary>
    private static AssetState Settle(World world, MeshId mesh)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);

        while (DateTime.UtcNow < deadline)
        {
            world.RunBevyFrame();
            world.Tick();
            AssetState state = world.StateOf(mesh);

            if (state is AssetState.Loaded or AssetState.Failed)
            {
                return state;
            }

            Thread.Sleep(2);
        }

        return world.StateOf(mesh);
    }

    /// <summary>
    /// A mesh comes out of a glTF file's import and is usable before it has: on its way, with
    /// nothing drawn, until the import is told of — a model is never read from its source.
    /// </summary>
    [Fact]
    public void AMeshLoadsOutOfAGltfFile()
    {
        using World world = Loaded();

        MeshId mesh = world.LoadMesh(Primitive);

        Assert.Equal(Primitive, world.PathOf(mesh));
        for (int frame = 0; frame < 20; frame++)
        {
            world.RunBevyFrame();
            world.Tick();
        }

        Assert.Equal(AssetState.Loading, world.StateOf(mesh));

        world.WithModels(Root);
        Assert.Equal(AssetState.Loaded, Settle(world, mesh));
    }

    /// <summary>A loaded mesh is drawn by exactly the path a built one is.</summary>
    /// <remarks>
    /// The claim the whole design rests on: glTF added a second way for a mesh to come into
    /// existence, not a second kind of mesh. If this needed anything the built path does not, the
    /// seam would be in the wrong place.
    /// </remarks>
    [Fact]
    public void ALoadedMeshIsAttachedLikeAnyOther()
    {
        using World world = Loaded();

        MeshId mesh = world.LoadMesh(Primitive);
        MaterialId material = world.CreateMaterial(MaterialSpec.Default);
        ComponentType<Transform> transform = world.Transform();

        Archetype node = world.CreateArchetype(transform.Id);
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong[] entities = commands.Spawn(node, 1).Entities.ToArray();
        world.Apply(commands);

        commands.SetMesh(entities[0], mesh, material);
        world.Apply(commands);

        (MeshId Mesh, MaterialId Material) drawn = world.MeshOf(entities[0])!.Value;
        Assert.Equal(mesh, drawn.Mesh);
        Assert.Equal(material, drawn.Material);
    }

    /// <summary>Asking for the same primitive twice is one load and one id.</summary>
    [Fact]
    public void AskingForTheSamePrimitiveTwiceLoadsOnce()
    {
        using World world = Loaded();

        Assert.Equal(world.LoadMesh(Primitive), world.LoadMesh(Primitive));
    }

    /// <summary>A mesh built from vertex data came from no file, and says so.</summary>
    [Fact]
    public void AMeshBuiltFromVertexDataHasNoPath()
    {
        using World world = Loaded();

        MeshId mesh = world.CreateMesh(new MeshData { Positions = Triangle, Indices = Winding });

        Assert.Equal(string.Empty, world.PathOf(mesh));
        Assert.Equal(AssetState.NotLoaded, world.StateOf(mesh));
    }

    /// <summary>A model that is not there fails rather than loading for ever.</summary>
    [Fact]
    public void AMissingModelFails()
    {
        using World world = Loaded();

        Assert.Equal(AssetState.Failed, Settle(world, world.LoadMesh("models/absent.gltf#Mesh0/Primitive0")));
    }

    /// <summary>A path that would leave the asset root is refused, label and all.</summary>
    [Fact]
    public void AModelCannotEscapeTheAssetRoot()
    {
        using World world = Loaded();

        Assert.Throws<AbyssException>(() => world.LoadMesh("../../models/pyramid.gltf#Mesh0/Primitive0"));
    }

    /// <summary>
    /// A material id cannot be mistaken for a mesh id, which is what the kind in an id buys.
    /// </summary>
    /// <remarks>
    /// Harmless while nothing could ask both kinds the same question, and not harmless the moment
    /// a mesh could be loading: asking how far along an id's load is would have had to guess which
    /// list the number belonged to. The kind is what turns a mixed-up id into a refusal instead
    /// of whichever asset happened to share the number.
    /// </remarks>
    [Fact]
    public void AMaterialIdIsNotAMeshId()
    {
        using World world = Loaded();

        MeshId mesh = world.CreateMesh(new MeshData { Positions = Triangle, Indices = Winding });
        MaterialId material = world.CreateMaterial(MaterialSpec.Default);

        Assert.Equal(1UL << 56, mesh.Value);
        Assert.Equal(2UL << 56, material.Value);

        // A mesh id names no material.
        Assert.Throws<AbyssException>(() => world.SpecOf(new MaterialId(mesh.Value)));

        // And a material id is not geometry: attaching one is refused rather than drawing
        // whichever mesh happened to share the number.
        Archetype node = world.CreateArchetype(world.Transform().Id);
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong[] entities = commands.Spawn(node, 1).Entities.ToArray();
        world.Apply(commands);

        commands.SetMesh(entities[0], new MeshId(material.Value), material);
        Assert.Throws<AbyssException>(() => world.Apply(commands));
    }
}
