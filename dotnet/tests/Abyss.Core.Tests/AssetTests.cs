using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Covers assets, which are the first thing to cross the boundary that is not plain data.
/// </summary>
/// <remarks>
/// <para>
/// Everything else this engine carries is a number at a byte offset. A Bevy asset handle is
/// reference-counted and has a destructor, so it cannot be one — the engine holds the handle and
/// hands back an id. These tests are mostly asking whether that indirection actually connects: a
/// number goes across, and an entity ends up carrying a real handle to the thing the number named.
/// </para>
/// <para>
/// None of it needs a GPU, which is the reason assets can be enabled without a renderer. Whether
/// any of it is <i>drawn</i> is a different question and one only the sample can answer.
/// </para>
/// </remarks>
public sealed class AssetTests
{
    /// <summary>The smallest thing that is a mesh.</summary>
    private static readonly float[] TrianglePositions =
    [
        0f, 0f, 0f,
        1f, 0f, 0f,
        0f, 1f, 0f,
    ];

    private static readonly uint[] TriangleIndices = [0, 1, 2];

    private static MeshId CreateTriangle(World world) =>
        world.CreateMesh(new MeshData
        {
            Positions = TrianglePositions,
            Indices = TriangleIndices,
        });

    [Fact]
    public void AssetsNeedEnablingAndSayingSoBeatsAnIdThatNamesNothing()
    {
        using var world = World.Create();

        AbyssException error = Assert.Throws<AbyssException>(() => CreateTriangle(world));

        Assert.Equal(AbyssStatus.AssetsNotEnabled, error.Status);
    }

    /// <summary>A mesh and a material, on a world with no window and no GPU.</summary>
    [Fact]
    public void AMeshAndAMaterialCanBeCreatedWithoutARenderer()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        MeshId mesh = CreateTriangle(world);
        MaterialId material = world.CreateMaterial(MaterialSpec.Default);

        // Each kind says itself in its top byte, so an id of one kind can never be mistaken for an
        // id of the other — and zero, an empty slot, is neither.
        Assert.Equal(1UL << 56, mesh.Value);
        Assert.NotEqual(Assets.None, mesh.Value);
        Assert.NotEqual(mesh.Value, material.Value);
        Assert.Throws<AbyssException>(() => world.SpecOf(new MaterialId(mesh.Value)));
    }

    /// <summary>A mesh's corners and triangles read back as it was made, what a collider is made of; and an id that names no mesh refused.</summary>
    [Fact]
    public void AMeshsCornersAndTrianglesAreReadBack()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        MeshId mesh = world.CreateMesh(new MeshData
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 1f, 1f, 0f, 0f, 1f, 0f],
            Indices = [0, 1, 2, 0, 2, 3],
        });

        MeshGeometry geometry = world.MeshGeometry(mesh)!;
        Assert.Equal([new(0f, 0f, 0f), new(1f, 0f, 0f), new(1f, 1f, 0f), new(0f, 1f, 0f)], geometry.Positions);
        Assert.Equal([0u, 1u, 2u, 0u, 2u, 3u], geometry.Indices);
        Assert.Equal(2, geometry.Triangles);
        Assert.Throws<AbyssException>(() => world.MeshGeometry(new MeshId(mesh.Value + 7)));
    }

    /// <summary>
    /// A mesh made by code is replaced whole under its id, read back as the new data, its revision
    /// counting up; data that is not whole triples, or that cannot be a mesh, an id naming none, and one
    /// of the engine's own shapes are refused, the mesh left as it was.
    /// </summary>
    [Fact]
    public void AMeshMadeByCodeIsReplacedWholeUnderItsId()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        MeshId mesh = CreateTriangle(world);
        Assert.Equal(0u, world.MeshRevision(mesh));

        world.UpdateMesh(mesh, new MeshData
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 1f, 1f, 0f, 0f, 1f, 0f],
            Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f],
            Indices = [0, 1, 2, 0, 2, 3],
        });

        Assert.Equal(1u, world.MeshRevision(mesh));
        Assert.Equal(2, world.MeshGeometry(mesh)!.Triangles);
        Assert.Throws<ArgumentException>(() => world.UpdateMesh(mesh, new MeshData { Positions = [0f, 0f], Indices = [] }));
        Assert.Throws<AbyssException>(() => world.UpdateMesh(mesh, new MeshData { Positions = TrianglePositions, Indices = [0, 1, 5] }));
        Assert.Throws<AbyssException>(() => world.UpdateMesh(new MeshId(mesh.Value + 7), new MeshData { Positions = TrianglePositions, Indices = TriangleIndices }));
        MeshId cube = world.MeshByName("Cube")!.Value;
        AbyssException refused = Assert.Throws<AbyssException>(() => world.UpdateMesh(cube, new MeshData { Positions = TrianglePositions, Indices = TriangleIndices }));
        Assert.Contains("engine's own", refused.Message, StringComparison.Ordinal);
        Assert.Equal((1u, 0u), (world.MeshRevision(mesh), world.MeshRevision(cube)));
        Assert.Equal(2, world.MeshGeometry(mesh)!.Triangles);
    }

    [Fact]
    public void IdsCountUpWithinTheirOwnKind()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        // Each kind from its own first id, which says its kind in the top byte.
        ulong meshes = CreateTriangle(world).Value;
        Assert.Equal(1UL << 56, meshes);
        Assert.Equal(meshes + 1, CreateTriangle(world).Value);
        Assert.Equal("mesh 1", new MeshId(meshes + 1).ToString());

        ulong first = world.CreateMaterial(MaterialSpec.Default).Value;
        Assert.Equal(2UL << 56, first);
        Assert.Equal(first + 1, world.CreateMaterial(MaterialSpec.Default).Value);
    }

    /// <summary>
    /// Vertex data is checked here rather than on the GPU, where the failure has no caller in it.
    /// </summary>
    [Fact]
    public void AnIndexPastTheEndIsRejectedWithTheNumberInIt()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        uint[] pastTheEnd = [0, 1, 9];
        AbyssException error = Assert.Throws<AbyssException>(
            () => world.CreateMesh(new MeshData
            {
                Positions = TrianglePositions,
                Indices = pastTheEnd,
            }));

        Assert.Equal(AbyssStatus.InvalidMesh, error.Status);
        Assert.Contains("9", error.Message);
    }

    [Fact]
    public void AnAttributeOfTheWrongLengthIsRejected()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        float[] oneNormal = [0f, 0f, 1f];
        AbyssException error = Assert.Throws<AbyssException>(
            () => world.CreateMesh(new MeshData
            {
                Positions = TrianglePositions,
                Normals = oneNormal,
                Indices = TriangleIndices,
            }));

        Assert.Equal(AbyssStatus.InvalidMesh, error.Status);
    }

    /// <summary>
    /// A mesh made or replaced with colors, as floats or as four bytes each; colors that are not whole
    /// quadruples refused before the boundary; given both ways, or a count that is not the corners',
    /// refused by the engine, saying so, the mesh left as it was.
    /// </summary>
    [Fact]
    public void AMeshIsMadeWithColorsAsFloatsOrBytes()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        float[] floats = [1f, 0.5f, 0.25f, 1f, 0f, 0f, 0f, 1f, 0.2f, 0.4f, 0.6f, 0.8f];
        uint[] packed = [0xFF00FF80, 0xFF000000, 0x804020FF];

        MeshId mesh = world.CreateMesh(new MeshData { Positions = TrianglePositions, Colors = floats, Indices = TriangleIndices });
        world.UpdateMesh(mesh, new MeshData { Positions = TrianglePositions, Colors32 = packed, Indices = TriangleIndices });
        Assert.Equal(1u, world.MeshRevision(mesh));
        world.CreateMesh(new MeshData { Positions = TrianglePositions, Colors32 = packed, Indices = TriangleIndices });

        Assert.Contains("colors whole r, g, b, a quadruples", Assert.Throws<ArgumentException>(
            () => world.CreateMesh(new MeshData { Positions = TrianglePositions, Colors = floats[..10], Indices = TriangleIndices })).Message, StringComparison.Ordinal);
        Assert.Contains("not both", Assert.Throws<AbyssException>(
            () => world.UpdateMesh(mesh, new MeshData { Positions = TrianglePositions, Colors = floats, Colors32 = packed, Indices = TriangleIndices })).Message, StringComparison.Ordinal);

        AbyssException error = Assert.Throws<AbyssException>(
            () => world.UpdateMesh(mesh, new MeshData { Positions = TrianglePositions, Colors32 = packed[..2], Indices = TriangleIndices }));
        Assert.Equal(AbyssStatus.InvalidMesh, error.Status);
        Assert.Contains("2 colors for 3 vertices", error.Message, StringComparison.Ordinal);
        Assert.Equal(1u, world.MeshRevision(mesh));
    }

    [Fact]
    public void PositionsThatAreNotWholeTriplesAreRejectedBeforeTheBoundary()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        float[] ragged = [0f, 0f];
        Assert.Throws<ArgumentException>(
            () => world.CreateMesh(new MeshData { Positions = ragged, Indices = [] }));
    }

    /// <summary>
    /// The end-to-end claim: a number crosses, and the entity ends up carrying a real handle.
    /// </summary>
    [Fact]
    public void ACommandGivesEntitiesAMeshByItsId()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        MeshId mesh = CreateTriangle(world);
        MaterialId material = world.CreateMaterial(MaterialSpec.Colored(1f, 0f, 0f));

        var transform = world.Transform();
        var node = world.CreateArchetype(transform.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 3);
        batch.GetSpan<Transform>(0).Fill(Transform.Identity);
        ulong[] entities = batch.Entities.ToArray();
        world.Apply(commands);

        commands.SetMesh(entities, mesh, material);
        CommandOutcome outcome = world.Apply(commands);

        Assert.Equal(3, outcome.Added);
        foreach (ulong entity in entities)
        {
            Assert.Equal((mesh, material), world.MeshOf(entity));
        }
    }

    /// <summary>Entities can be given different meshes in one command.</summary>
    [Fact]
    public void EachEntityCanBeGivenItsOwnMesh()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        MeshId first = CreateTriangle(world);
        MeshId second = CreateTriangle(world);
        MaterialId material = world.CreateMaterial(MaterialSpec.Default);

        var transform = world.Transform();
        var node = world.CreateArchetype(transform.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 2);
        batch.GetSpan<Transform>(0).Fill(Transform.Identity);
        ulong[] entities = batch.Entities.ToArray();
        world.Apply(commands);

        commands.SetMesh(entities, [first.Value, second.Value], [material.Value, material.Value]);
        world.Apply(commands);

        Assert.Equal(first, world.MeshOf(entities[0])!.Value.Mesh);
        Assert.Equal(second, world.MeshOf(entities[1])!.Value.Mesh);
    }

    /// <summary>
    /// An id naming no asset is an error, unlike an entity that died — the caller chose the number.
    /// </summary>
    [Fact]
    public void AnUnknownAssetIdIsAnErrorRatherThanASilentlyUndrawnEntity()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        var transform = world.Transform();
        var node = world.CreateArchetype(transform.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 1);
        batch.GetSpan<Transform>(0).Fill(Transform.Identity);
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        commands.SetMesh(entity, new MeshId(7), new MaterialId(0));
        AbyssException error = Assert.Throws<AbyssException>(() => world.Apply(commands));

        Assert.Equal(AbyssStatus.AssetNotFound, error.Status);
        Assert.Contains("7", error.Message);
    }

    /// <summary>An entity with no mesh reports none rather than a zero that looks like one.</summary>
    [Fact]
    public void AnEntityWithNoMeshReportsNone()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        var transform = world.Transform();
        world.Spawn(1, transform.Id);

        using var query = world.CreateQuery(transform.Read());
        using var chunks = query.Resolve();
        ulong entity = chunks[0].Entities[0];

        Assert.Null(world.MeshOf(entity));
    }

    /// <summary>
    /// Giving an entity a mesh gives it a transform too, because Bevy's <c>Mesh3d</c> requires one.
    /// </summary>
    /// <remarks>
    /// Nothing in this repository arranges that, which is why it is worth pinning: an entity
    /// spawned with nothing but a marker is positioned and propagated the moment something draws
    /// it.
    /// </remarks>
    [Fact]
    public void AttachingAMeshBringsATransformWithIt()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        MeshId mesh = CreateTriangle(world);
        MaterialId material = world.CreateMaterial(MaterialSpec.Default);

        var health = world.RegisterComponent<Health>();
        var node = world.CreateArchetype(health.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 1);
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        commands.SetMesh(entity, mesh, material);
        world.Apply(commands);

        // The entity now matches a query it did not match before, and nobody named the component.
        var transform = world.Transform();
        using var query = world.CreateQuery(transform.Read());
        using var chunks = query.Resolve();

        Assert.Equal(1, chunks.EntityCount);
    }

    /// <summary>
    /// Recording a mesh is a structural change and has to be declared, like a despawn.
    /// </summary>
    [Fact]
    public void ASystemThatDidNotDeclareSetMeshCannotRecordOne()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        MeshId mesh = CreateTriangle(world);
        MaterialId material = world.CreateMaterial(MaterialSpec.Default);

        var health = world.RegisterComponent<Health>();
        world.Spawn(1, health.Id);

        InvalidOperationException? refused = null;
        using var schedule = new Schedule(world);
        schedule.Add("Decorate", [health.Read()], context =>
        {
            try
            {
                context.Commands.SetMesh(1ul, mesh, material);
            }
            catch (InvalidOperationException error)
            {
                refused = error;
            }
        });

        schedule.Run(1f / 60f);

        Assert.NotNull(refused);
        Assert.Contains("AndSetMesh", refused.Message);
    }

    /// <summary>The same system declaring it is allowed to.</summary>
    [Fact]
    public void ASystemThatDeclaredSetMeshCanRecordOne()
    {
        using var world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        MeshId mesh = CreateTriangle(world);
        MaterialId material = world.CreateMaterial(MaterialSpec.Default);

        var transform = world.Transform();
        var node = world.CreateArchetype(transform.Id);
        world.Spawn(1, transform.Id);

        ulong seen = 0;
        using var schedule = new Schedule(world);
        schedule.Add(
            "Decorate",
            [transform.Read()],
            context =>
            {
                foreach (var chunk in context.Chunks)
                {
                    foreach (ulong entity in chunk.Entities)
                    {
                        seen = entity;
                        context.Commands.SetMesh(entity, mesh, material);
                    }
                }
            },
            structural: StructuralAccess.Using(node).AndSetMesh);

        schedule.Run(1f / 60f);

        Assert.Equal(0, schedule.FailureCount);
        Assert.Equal((mesh, material), world.MeshOf(seen));
    }

    [Fact]
    public void MismatchedSpansAreRejected()
    {
        using var world = World.Create();
        var commands = world.CreateCommandBuffer();

        ulong[] entities = [1, 2, 3];
        ulong[] meshes = [0];
        ulong[] materials = [0, 0, 0];

        Assert.Throws<ArgumentException>(() => commands.SetMesh(entities, meshes, materials));
    }
}
