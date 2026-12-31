using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// What a running game can do with assets: copy a material so one entity looks different, make an
/// image from pixels, and let go of what it no longer needs - from inside its systems.
/// </summary>
/// <remarks>
/// The rule under all of it: letting go of an asset is the world letting go, and the asset stays
/// while anything else holds it. These tests ask whether that is what a script sees.
/// </remarks>
public sealed class AssetLifetimeTests
{
    private static World Assets() => World.Create(new WorldSetup { Assets = new AssetSetup() });

    private static MaterialSpec Red => MaterialSpec.Colored(new Color(1f, 0f, 0f));

    /// <summary>
    /// The cubes of a scene, all drawn with one material, as a scene file draws them.
    /// </summary>
    private static (ulong[] Cubes, MaterialId Shared) Cubes(World world, int count)
    {
        MeshId cube = world.MeshByName("Cube")!.Value;
        MaterialId shared = world.CreateMaterial(MaterialSpec.Default);

        CommandBuffer commands = world.CreateCommandBuffer();
        ulong[] cubes = commands.Spawn(world.CreateArchetype(world.Transform().Id), count).Entities.ToArray();
        world.Apply(commands);

        commands.SetMesh(cubes, cube, shared);
        world.Apply(commands);
        return (cubes, shared);
    }

    /// <summary>A copy is a material of its own: changing it leaves the original as it was.</summary>
    [Fact]
    public void ACopyIsAMaterialOfItsOwn()
    {
        using World world = Assets();
        MaterialId original = world.CreateMaterial(Red);

        MaterialId copy = world.CopyMaterial(original);
        Assert.NotEqual(original, copy);
        Assert.True(world.SpecOf(copy).Matches(Red), "a copy starts as the original is");

        world.UpdateMaterial(copy, MaterialSpec.Colored(new Color(0f, 0f, 1f)));

        Assert.True(world.SpecOf(original).Matches(Red));
        Assert.Equal("material 1", copy.ToString());
    }

    /// <summary>
    /// The example the whole of this is for: one cube of several gets a color of its own, from a
    /// system, while the game runs - and its copy goes when the cube does.
    /// </summary>
    [Fact]
    public void ASystemGivesOneCubeAColorOfItsOwn()
    {
        using World world = Assets();
        (ulong[] cubes, MaterialId shared) = Cubes(world, 3);
        ulong odd = cubes[1];
        MaterialId? mine = null;

        using var schedule = new Schedule(world);
        schedule.Add(
            "Tint one",
            [world.Transform().Read()],
            context =>
            {
                foreach (Chunk chunk in context.Chunks)
                {
                    foreach (ulong entity in chunk.Entities)
                    {
                        if (entity != odd)
                        {
                            continue;
                        }

                        MaterialId copy = context.Assets.CopyMaterial(context.Assets.MaterialOf(entity)!.Value);
                        context.Assets.UpdateMaterial(copy, context.Assets.SpecOf(copy) with { BaseColor = context.Assets.SpecOf(copy).BaseColor with { G = 0f, B = 0f } });
                        context.Commands.SetMaterial(entity, copy);

                        // The cube keeps it: let go of at once, it lasts as long as the cube does.
                        context.Assets.Release(copy);
                        mine = copy;
                    }
                }
            },
            structural: StructuralAccess.None.AndSetMaterial);

        schedule.Run(1f / 60f);
        world.Tick();

        Assert.Equal(0, schedule.FailureCount);
        Assert.Equal(shared, world.MaterialOf(cubes[0]));
        Assert.Equal(mine, world.MaterialOf(odd));
        Assert.Equal(shared, world.MaterialOf(cubes[2]));
        Assert.Equal(world.MeshOf(cubes[0])!.Value.Mesh, world.MeshOf(odd)!.Value.Mesh);
        Assert.True(world.SpecOf(mine!.Value).Matches(Red), "only the copy is red");
        Assert.True(world.SpecOf(shared).Matches(MaterialSpec.Default), "the others are as they were");

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn(odd);
        world.Apply(commands);
        world.Tick();

        AbyssException gone = Assert.Throws<AbyssException>(() => world.SpecOf(mine.Value));
        Assert.Equal(AbyssStatus.AssetReleased, gone.Status);
        Assert.Contains("material 1", gone.Message);
        Assert.Equal(AssetState.Unloaded, world.StateOf(mine.Value));
    }

    /// <summary>
    /// Letting go twice is a script that thinks it owns what it gave away, and is refused; a number
    /// the world never gave out is a different mistake, and says so.
    /// </summary>
    [Fact]
    public void LettingGoTwiceIsRefusedAndANumberNeverGivenIsNotFound()
    {
        using World world = Assets();
        MaterialId material = world.CreateMaterial(MaterialSpec.Default);

        world.Release(material);
        AbyssException twice = Assert.Throws<AbyssException>(() => world.Release(material));
        Assert.Equal(AbyssStatus.AssetReleased, twice.Status);

        AbyssException never = Assert.Throws<AbyssException>(() => world.Release(new MaterialId(material.Value + 50)));
        Assert.Equal(AbyssStatus.AssetNotFound, never.Status);
    }

    /// <summary>An id is never given out again, so a number kept from before cannot name another.</summary>
    [Fact]
    public void AnIdIsNeverGivenOutAgain()
    {
        using World world = Assets();
        MaterialId first = world.CreateMaterial(MaterialSpec.Default);
        world.Release(first);
        world.Tick();

        MaterialId second = world.CreateMaterial(Red);

        Assert.NotEqual(first, second);
        Assert.Equal(AssetState.Unloaded, world.StateOf(first));
        Assert.True(world.SpecOf(second).Matches(Red));
    }

    /// <summary>An image made from pixels is an ordinary image: a material is textured with it.</summary>
    [Fact]
    public void AnImageIsMadeFromPixelsAndTexturesAMaterial()
    {
        using World world = Assets();
        byte[] checker = [255, 255, 255, 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255, 255];

        ImageId image = world.CreateImage(2, 2, checker);
        MaterialId material = world.CreateMaterial(MaterialSpec.Default.WithTexture(image.Value));

        Assert.Equal(image.Value, world.SpecOf(material).BaseColorTexture);
        Assert.Equal("image 0", image.ToString());
        Assert.Equal(AssetState.NotLoaded, world.StateOf(image));
        Assert.Equal(string.Empty, world.PathOf(image));

        // In place, and at another size.
        world.UpdateImage(image, 1, 1, [9, 9, 9, 255]);
        Assert.Equal(image.Value, world.SpecOf(material).BaseColorTexture);
    }

    /// <summary>
    /// An image's pixels read back as they were made and as they were changed, a texel at a time
    /// too; an id naming no image is refused.
    /// </summary>
    [Fact]
    public void AnImagesPixelsAreReadBack()
    {
        using World world = Assets();
        byte[] made = [255, 0, 0, 255, 0, 255, 0, 128, 0, 0, 255, 0, 9, 9, 9, 255, 1, 2, 3, 4, 5, 6, 7, 8];
        ImageId image = world.CreateImage(3, 2, made);

        ImagePixels pixels = world.PixelsOf(image);
        Assert.Equal((3, 2), (pixels.Width, pixels.Height));
        Assert.Equal(made, pixels.Rgba);
        Assert.Equal([9, 9, 9, 255], pixels.At(0, 1).ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => pixels.At(3, 0));

        world.UpdateImage(image, 1, 1, [4, 3, 2, 1]);
        Assert.Equal(new ImagePixels(1, 1, [4, 3, 2, 1]).Rgba, world.PixelsOf(image).Rgba);
        Assert.Throws<AbyssException>(() => world.PixelsOf(new ImageId(12_345)));
    }

    /// <summary>
    /// An image made from pixels is told how to be drawn and keeps its pixels; what is no filter, or
    /// a negative count, is refused, and so is an image that is not there.
    /// </summary>
    [Fact]
    public void AnImageMadeFromPixelsIsToldHowToBeDrawn()
    {
        using World world = Assets();
        byte[] made = [.. Enumerable.Range(0, 8 * 8 * 4).Select(i => (byte)i)];
        ImageId image = world.CreateImage(8, 8, made);

        world.SetImageSampling(image, new ImageSampling { Filter = ImportFilter.Point, Wrap = ImportWrap.Clamp, MipLevels = 0 });
        Assert.Equal(made, world.PixelsOf(image).Rgba);
        world.UpdateImage(image, 8, 8, made);
        Assert.Equal(made, world.PixelsOf(image).Rgba);

        AbyssException noFilter = Assert.Throws<AbyssException>(() => world.SetImageSampling(image, new ImageSampling { Filter = (ImportFilter)9 }));
        Assert.Contains("filter", noFilter.Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => world.SetImageSampling(image, new ImageSampling { MipLevels = -1 }));
        Assert.Throws<AbyssException>(() => world.SetImageSampling(new ImageId(12_345), new ImageSampling()));
        Assert.Equal(1, new ImageSampling().MipLevels);
    }

    /// <summary>Pixels that are not a whole image of the size given are refused, saying how.</summary>
    [Fact]
    public void PixelsThatAreNotAWholeImageAreRefused()
    {
        using World world = Assets();

        AbyssException shortOf = Assert.Throws<AbyssException>(() => world.CreateImage(2, 2, new byte[15]));
        Assert.Equal(AbyssStatus.InvalidImage, shortOf.Status);
        Assert.Contains("16 bytes", shortOf.Message);

        AbyssException empty = Assert.Throws<AbyssException>(() => world.CreateImage(0, 4, []));
        Assert.Equal(AbyssStatus.InvalidImage, empty.Status);

        int wide = Abyss.Core.Assets.LargestImage + 1;
        AbyssException tooWide = Assert.Throws<AbyssException>(() => world.CreateImage(wide, 1, new byte[wide * 4]));
        Assert.Equal(AbyssStatus.InvalidImage, tooWide.Status);
    }

    /// <summary>
    /// Systems running in parallel may both make assets: the world holds a lock round every asset
    /// call, and every copy gets an id of its own.
    /// </summary>
    [Fact]
    public void SystemsRunningInParallelCanBothMakeAssets()
    {
        using World world = Assets();
        MaterialId shared = world.CreateMaterial(MaterialSpec.Default);
        var health = world.RegisterComponent<Health>();
        world.Spawn(1, health.Id);

        var made = new System.Collections.Concurrent.ConcurrentBag<MaterialId>();
        using var schedule = new Schedule(world);

        foreach (string name in new[] { "Left", "Right" })
        {
            schedule.Add(name, [health.Read()], context =>
            {
                for (int i = 0; i < 200; i++)
                {
                    made.Add(context.Assets.CopyMaterial(shared));
                }
            });
        }

        schedule.RunParallel(1f / 60f);

        Assert.Equal(0, schedule.FailureCount);
        Assert.Equal(400, made.Distinct().Count());
        Assert.All(made, copy => Assert.True(world.SpecOf(copy).Matches(MaterialSpec.Default)));
    }

    /// <summary>
    /// Giving an entity a material is a structural change and has to be declared, as giving it a
    /// mesh does - and the refusal says what to declare.
    /// </summary>
    [Fact]
    public void ASystemThatDidNotDeclareSetMaterialCannotRecordOne()
    {
        using World world = Assets();
        MaterialId material = world.CreateMaterial(MaterialSpec.Default);
        var health = world.RegisterComponent<Health>();
        world.Spawn(1, health.Id);

        InvalidOperationException? refused = null;
        using var schedule = new Schedule(world);
        schedule.Add(
            "Tint",
            [health.Read()],
            context =>
            {
                try
                {
                    context.Commands.SetMaterial(1ul, material);
                }
                catch (InvalidOperationException error)
                {
                    refused = error;
                }
            },
            structural: StructuralAccess.None.AndSetMesh);

        schedule.Run(1f / 60f);

        Assert.NotNull(refused);
        Assert.Contains("AndSetMaterial", refused.Message);
        Assert.Contains("set mesh", refused.Message);
    }

    /// <summary>An entity drawn with nothing the engine made has no material to report.</summary>
    [Fact]
    public void AnEntityWithNoMaterialHasNoneToReport()
    {
        using World world = Assets();
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);

        Assert.Null(world.MaterialOf(entity));
    }
}
