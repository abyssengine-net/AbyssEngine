using Abyss.Core;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// The other half of a model: the authored surface, rather than the shape.
/// </summary>
/// <remarks>
/// A loaded material lands in the same list as one created from a <see cref="MaterialSpec"/>, takes an
/// id from the same range, is attached by the same command and can be described in the same terms.
/// These check that it is indistinguishable downstream, and that what the engine says about it matches
/// the file. Headless, like every asset test: a surface is numbers and image handles until uploaded.
/// </remarks>
public sealed class MaterialLoadTests
{
    private const string Surface = "models/pyramid.gltf#Materials/Stone";

    private static string Root => Path.Combine(AppContext.BaseDirectory, "assets");

    private static World Loaded() =>
        World.Create(new WorldSetup { Assets = new AssetSetup(Root) });

    /// <summary>A world told of the model's import, which its materials are read out of.</summary>
    private static World Imported() => Loaded().WithModels(Root);

    /// <summary>Runs frames until a load gets where it is going, or long enough that it will not.</summary>
    private static AssetState Settle(World world, MaterialId material)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);

        while (DateTime.UtcNow < deadline)
        {
            world.RunBevyFrame();
            world.Tick();
            AssetState state = world.StateOf(material);

            if (state is AssetState.Loaded or AssetState.Failed)
            {
                return state;
            }

            Thread.Sleep(2);
        }

        return world.StateOf(material);
    }

    /// <summary>
    /// A material comes out of a glTF file's import and is usable before it has: on its way until
    /// the import is told of, and what it says from the tick after.
    /// </summary>
    [Fact]
    public void AMaterialLoadsOutOfAGltfFile()
    {
        using World world = Loaded();

        MaterialId material = world.LoadMaterial(Surface);

        Assert.Equal(Surface, world.PathOf(material));
        Assert.Equal(AssetState.Loading, world.StateOf(material));

        world.WithModels(Root);
        Assert.Equal(AssetState.Loaded, Settle(world, material));
    }

    /// <summary>And the engine can say what it is, in the same terms it describes its own.</summary>
    /// <remarks>
    /// The values are what <c>tools/make-pyramid.ps1</c> wrote into the file. This is the claim the
    /// widened spec was for: a surface authored somewhere else survives being read, rather than
    /// arriving as an id naming something nothing can describe.
    /// </remarks>
    [Fact]
    public void WhatTheFileSaysComesBackOut()
    {
        using World world = Imported();

        MaterialId material = world.LoadMaterial(Surface);
        Assert.Equal(AssetState.Loaded, Settle(world, material));

        MaterialSpec spec = world.SpecOf(material);

        // The model says its color linear, and a spec says it in sRGB.
        Color said = Color.FromLinear(new System.Numerics.Vector4(0.82f, 0.80f, 0.76f, 1f));
        Assert.Equal(said.R, spec.BaseColor.R, 5);
        Assert.Equal(said.G, spec.BaseColor.G, 5);
        Assert.Equal(said.B, spec.BaseColor.B, 5);
        Assert.Equal(1f, spec.BaseColor.A);
        Assert.Equal(0f, spec.Metallic);
        Assert.Equal(0.75f, spec.PerceptualRoughness, 5);
        Assert.False(spec.Unlit);
        Assert.Equal(AlphaMode.Opaque, spec.AlphaMode);
    }

    /// <summary>
    /// Its texture is an image id, named by the model's path and its label as the model's prefab
    /// names it, which is what lets a file refer to it.
    /// </summary>
    [Fact]
    public void TheTextureInTheModelBecomesAnImageOfItsOwn()
    {
        using World world = Imported();

        MaterialId material = world.LoadMaterial(Surface);
        Assert.Equal(AssetState.Loaded, Settle(world, material));

        MaterialSpec spec = world.SpecOf(material);
        Assert.NotEqual(Assets.None, spec.BaseColorTexture);

        var texture = new ImageId(spec.BaseColorTexture);
        Assert.Equal("models/pyramid.gltf#Textures/StoneTiles", world.PathOf(texture));
        Assert.Equal(AssetState.Loaded, world.StateOf(texture));

        // Asking twice is one image: two ids for one image would be two of everything downstream.
        Assert.Equal(spec.BaseColorTexture, world.SpecOf(material).BaseColorTexture);
    }

    /// <summary>A material that has not arrived is not describable, and says so.</summary>
    /// <remarks>
    /// The placeholder is a real material and an entity is already drawn with it, so describing it
    /// would answer "white" - a plausible-looking lie about what is in the file.
    /// </remarks>
    [Fact]
    public void AMaterialThatHasNotArrivedIsNotDescribed()
    {
        using World world = Loaded();

        MaterialId material = world.LoadMaterial(Surface);

        AbyssException refused = Assert.Throws<AbyssException>(() => world.SpecOf(material));
        Assert.Contains("loading", refused.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A loaded material is attached by exactly the path a created one is.</summary>
    /// <remarks>
    /// The claim the whole design rests on: reading a surface out of a file added a second way for
    /// a material to come into existence, not a second kind of material. If this needed anything
    /// the created path does not, the seam would be in the wrong place.
    /// </remarks>
    [Fact]
    public void ALoadedMaterialIsAttachedLikeAnyOther()
    {
        using World world = Loaded();

        MeshId mesh = world.LoadMesh("models/pyramid.gltf#Meshes/Pyramid");
        MaterialId material = world.LoadMaterial(Surface);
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

    /// <summary>Asking for the same material twice is one load and one id.</summary>
    [Fact]
    public void AMaterialAskedForTwiceIsLoadedOnce()
    {
        using World world = Loaded();

        Assert.Equal(world.LoadMaterial(Surface), world.LoadMaterial(Surface));
    }

    /// <summary>A material created rather than loaded came from no file, and says so.</summary>
    [Fact]
    public void ACreatedMaterialHasNoPathAndIsNeverLoading()
    {
        using World world = Loaded();

        MaterialId material = world.CreateMaterial(MaterialSpec.Colored(new Color(1f, 0f, 0f)));

        Assert.Equal(string.Empty, world.PathOf(material));
        Assert.Equal(AssetState.NotLoaded, world.StateOf(material));
    }
}
