using Abyss.Core;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Loading a file the way the file says it should be read.
/// </summary>
/// <remarks>
/// <para>
/// <b>What the managed side can check is the crossing, not the pixels.</b> Whether a converted
/// mesh really came back with its axes turned is asserted in the engine's own tests, where the
/// vertex data is reachable; what is asserted here is that the settings survive the boundary,
/// that a number this build does not name is refused rather than guessed at, and that a file
/// nobody configured is loaded exactly as it was before any of this existed.
/// </para>
/// <para>
/// Headless, like every other asset test.
/// </para>
/// </remarks>
public sealed class ImportLoadTests
{
    private const string Primitive = "models/pyramid.gltf#Mesh0/Primitive0";
    private const string Texture = "textures/checker.png";

    private static string Root => Path.Combine(AppContext.BaseDirectory, "assets");

    private static World Loaded() =>
        World.Create(new WorldSetup { Assets = new AssetSetup(Root) });

    /// <summary>Runs frames until an asset gets where it is going, or long enough that it will not.</summary>
    private static AssetState Settle(World world, Func<AssetState> state)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);

        while (DateTime.UtcNow < deadline)
        {
            world.RunBevyFrame();
            world.Tick();
            AssetState settled = state();

            if (settled is AssetState.Loaded or AssetState.Failed)
            {
                return settled;
            }

            Thread.Sleep(2);
        }

        return state();
    }

    /// <summary>A model imported with its axes converted still loads and is an ordinary mesh.</summary>
    [Fact]
    public void AConvertedModelIsStillAnOrdinaryMesh()
    {
        var converting = new ImportSettings(ImportAxes.Convert, default, default, default);
        using World world = Loaded().WithModels(Root, converting);

        MeshId mesh = world.LoadMesh(Primitive, converting);

        Assert.Equal(Primitive, world.PathOf(mesh));
        Assert.Equal(AssetState.Loaded, Settle(world, () => world.StateOf(mesh)));
    }

    /// <summary>An image asked for as data still loads and is an ordinary image.</summary>
    [Fact]
    public void AnImageReadAsDataIsStillAnOrdinaryImage()
    {
        using World world = Loaded();

        ImageId image = world.LoadImage(
            Texture,
            new ImportSettings(default, ImportColor.Linear, ImportFilter.Point, ImportWrap.Repeat));

        Assert.Equal(Texture, world.PathOf(image));
        Assert.Equal(AssetState.Loaded, Settle(world, () => world.StateOf(image)));
    }

    /// <summary>A number this build does not name is refused, and costs no id.</summary>
    /// <remarks>
    /// <b>C# can hold a value its enum does not name</b> — a cast is all it takes — so this is the
    /// shape a build mismatch would actually arrive in. Drawing the texture the old way would hide
    /// it; an exception does not.
    /// </remarks>
    [Fact]
    public void ASettingThisBuildDoesNotNameIsRefused()
    {
        using World world = Loaded();

        var impossible = new ImportSettings(default, default, (ImportFilter)7, default);

        Assert.Throws<AbyssException>(() => world.LoadImage(Texture, impossible));

        // And the refusal was about the settings, not about the file.
        ImageId image = world.LoadImage(Texture);
        Assert.Equal(Texture, world.PathOf(image));
    }

    /// <summary>
    /// A mesh and a material out of one file are asked for the same way, and both arrive.
    /// </summary>
    /// <remarks>
    /// The case the per-file arrangement exists for: these are two loads of
    /// <c>models/pyramid.gltf</c>, and both are read out of its one import, made as its settings
    /// said, so whichever is asked for first decides nothing.
    /// </remarks>
    [Fact]
    public void AMeshAndAMaterialOutOfOneFileAgree()
    {
        var converting = new ImportSettings(ImportAxes.Convert, default, default, default);
        using World world = Loaded().WithModels(Root, converting);

        MeshId mesh = world.LoadMesh(Primitive, converting);
        MaterialId material = world.LoadMaterial("models/pyramid.gltf#Material0", converting);

        Assert.Equal(AssetState.Loaded, Settle(world, () => world.StateOf(mesh)));
        Assert.Equal(AssetState.Loaded, Settle(world, () => world.StateOf(material)));
    }

    /// <summary>Nothing said is the load this engine has always made.</summary>
    [Fact]
    public void NothingSaidIsTheLoadItAlwaysWas()
    {
        using World world = Loaded();

        ImageId said = world.LoadImage(Texture, ImportSettings.NothingSaid);
        ImageId unsaid = world.LoadImage(Texture);

        Assert.Equal(said, unsaid);
        Assert.Equal(AssetState.Loaded, Settle(world, () => world.StateOf(said)));
    }
}
