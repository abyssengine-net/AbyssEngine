using Abyss.Core;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Reading an asset off a disk, which is the first thing the engine does that takes time.
/// </summary>
/// <remarks>
/// <para>
/// Everything the asset boundary carried before this was already in memory: a mesh is vertex data
/// the caller had, a material is six numbers. A file is different in one way that changes the
/// shape of the API — <b>it is not there yet</b> — so an id has to mean something before the bytes
/// arrive, and the caller needs a way to ask whether they have.
/// </para>
/// <para>
/// These run headless. An image is bytes until something uploads it, so nothing here needs a GPU,
/// which is the same reason a world can be made with assets and no renderer.
/// </para>
/// </remarks>
public sealed class AssetLoadTests
{
    private static string Root => Path.Combine(AppContext.BaseDirectory, "assets");

    private static World Loaded() =>
        World.Create(new WorldSetup { Assets = new AssetSetup(Root) });

    /// <summary>Runs frames until an image gets where it is going, or long enough that it will not.</summary>
    private static AssetState Settle(World world, ImageId image)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);

        while (DateTime.UtcNow < deadline)
        {
            world.RunBevyFrame();

            AssetState state = world.StateOf(image);
            if (state is AssetState.Loaded or AssetState.Failed)
            {
                return state;
            }

            Thread.Sleep(2);
        }

        return world.StateOf(image);
    }

    /// <summary>An id is usable before the file behind it has been read.</summary>
    /// <remarks>
    /// The whole reason this call is shaped the way it is. Waiting for the disk would be simpler
    /// to explain and would stall a frame; instead the id exists at once and carries a state.
    /// </remarks>
    [Fact]
    public void AnIdMeansSomethingBeforeTheBytesArrive()
    {
        using World world = Loaded();

        ImageId image = world.LoadImage("textures/checker.png");

        Assert.NotEqual(Assets.None, image.Value);
        Assert.Equal("textures/checker.png", world.PathOf(image));
        Assert.True(world.StateOf(image) is AssetState.Loading or AssetState.Loaded);
    }

    /// <summary>And the bytes do arrive.</summary>
    [Fact]
    public void AnImageLoads()
    {
        using World world = Loaded();

        ImageId image = world.LoadImage("textures/checker.png");

        Assert.Equal(AssetState.Loaded, Settle(world, image));
    }

    /// <summary>
    /// A file that is not there fails rather than hanging.
    /// </summary>
    /// <remarks>
    /// The distinction is what makes polling possible: without a failed state a missing texture is
    /// indistinguishable from a slow disk, and the poll never ends.
    /// </remarks>
    [Fact]
    public void AMissingFileFails()
    {
        using World world = Loaded();

        ImageId image = world.LoadImage("textures/absent.png");

        Assert.Equal(AssetState.Failed, Settle(world, image));
    }

    /// <summary>The same path twice is one load and one id.</summary>
    [Fact]
    public void AskingTwiceGivesTheSameId()
    {
        using World world = Loaded();

        ImageId first = world.LoadImage("textures/checker.png");
        ImageId second = world.LoadImage("textures/checker.png");

        Assert.Equal(first, second);
    }

    /// <summary>
    /// A path that would leave the asset root is refused.
    /// </summary>
    /// <remarks>
    /// The root is the only boundary between a load and the disk. A game that loads a name a
    /// player typed — a mod, a save slot, a level from a server — would otherwise be handing the
    /// filesystem out, and that is a thing to stop at the boundary rather than to document.
    /// </remarks>
    [Theory]
    [InlineData("../../../etc/passwd")]
    [InlineData(@"..\..\windows\system32\config\sam")]
    [InlineData("textures/../../secrets.png")]
    [InlineData("/etc/passwd")]
    [InlineData(@"C:\Windows\win.ini")]
    public void APathThatLeavesTheRootIsRefused(string path)
    {
        using World world = Loaded();

        Assert.Throws<AbyssException>(() => world.LoadImage(path));
    }

    /// <summary>A material can be given a texture that has not arrived yet.</summary>
    /// <remarks>
    /// Refusing until the file landed would mean a scene could not be assembled on the first
    /// frame, which is when scenes are assembled.
    /// </remarks>
    [Fact]
    public void AMaterialCanReferenceAnImageThatIsStillLoading()
    {
        using World world = Loaded();

        ImageId image = world.LoadImage("textures/checker.png");
        MaterialId material = world.CreateMaterial(MaterialSpec.Default.WithTexture(image.Value));

        Assert.Equal(image.Value, world.SpecOf(material).BaseColorTexture);
        Assert.Equal(AssetState.Loading, world.StateOf(image));
    }

    /// <summary>A material given an id that names nothing is refused rather than quietly plain.</summary>
    /// <remarks>
    /// A dropped texture would look exactly like one that had not finished loading, and the caller
    /// would wait for a file nobody asked for.
    /// </remarks>
    [Fact]
    public void AMaterialWithAnUnknownTextureIsRefused()
    {
        using World world = Loaded();

        Assert.Throws<AbyssException>(
            () => world.CreateMaterial(MaterialSpec.Default.WithTexture(9_999_999)));
    }

    /// <summary>A material with no texture is still the ordinary case.</summary>
    [Fact]
    public void AMaterialWithNoTextureIsUnchanged()
    {
        using World world = Loaded();

        Assert.Equal(Assets.None, MaterialSpec.Default.BaseColorTexture);
        Assert.Equal(
            Assets.None,
            world.SpecOf(world.CreateMaterial(MaterialSpec.Default)).BaseColorTexture);
    }
}
