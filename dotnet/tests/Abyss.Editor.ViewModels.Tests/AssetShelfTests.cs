using Abyss.Core;
using Abyss.Core.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The other engine-thread half: asking for files, and watching what becomes of them.
/// </summary>
/// <remarks>
/// The same shape as <see cref="WorldInspectorTests"/>, against the boundary that has time in it.
/// What is worth guarding here is that <b>nothing on this path throws</b>: a missing file, a path
/// that tried to leave the asset root, a project full of things the engine cannot read — all of
/// them have to end up as something a panel can say, because an editor that threw on a bad file
/// would be an editor that could not open a folder containing one.
/// </remarks>
public sealed class AssetShelfTests
{
    private static string Root => Path.Combine(AppContext.BaseDirectory, "assets");

    private static World Loaded() =>
        World.Create(new WorldSetup { Assets = new AssetSetup(Root) });

    private static IReadOnlyDictionary<string, AssetStatus> Settle(AssetShelf shelf, World world, string path)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);

        while (DateTime.UtcNow < deadline)
        {
            world.RunBevyFrame();
            world.Tick();
            IReadOnlyDictionary<string, AssetStatus> statuses = shelf.Pump(world);

            if (statuses.TryGetValue(path, out AssetStatus status)
                && status.State is AssetState.Loaded or AssetState.Failed)
            {
                return statuses;
            }

            Thread.Sleep(2);
        }

        return shelf.Latest;
    }

    /// <summary>A file asked for is loaded, and the result is published.</summary>
    [Fact]
    public void AFileAskedForIsLoaded()
    {
        using World world = Loaded();
        var shelf = new AssetShelf();

        shelf.Want("textures/checker.png");
        IReadOnlyDictionary<string, AssetStatus> statuses =
            Settle(shelf, world, "textures/checker.png");

        Assert.Equal(AssetState.Loaded, statuses["textures/checker.png"].State);
        Assert.Equal(statuses, shelf.Latest);
    }

    /// <summary>Nothing has been asked for before anything is asked for.</summary>
    [Fact]
    public void NothingIsKnownUntilSomethingIsAsked()
    {
        var shelf = new AssetShelf();

        Assert.Empty(shelf.Latest);
    }

    /// <summary>A file is in flight before it has arrived, which is what a panel shows.</summary>
    [Fact]
    public void AFileIsReportedWhileItIsStillComing()
    {
        using World world = Loaded();
        var shelf = new AssetShelf();

        shelf.Want("textures/checker.png");
        IReadOnlyDictionary<string, AssetStatus> first = shelf.Pump(world);

        Assert.True(first["textures/checker.png"].State is AssetState.Loading or AssetState.Loaded);
    }

    /// <summary>A missing file fails, and says so rather than throwing.</summary>
    [Fact]
    public void AMissingFileIsReportedRatherThanThrown()
    {
        using World world = Loaded();
        var shelf = new AssetShelf();

        shelf.Want("textures/absent.png");
        IReadOnlyDictionary<string, AssetStatus> statuses =
            Settle(shelf, world, "textures/absent.png");

        Assert.Equal(AssetState.Failed, statuses["textures/absent.png"].State);
    }

    /// <summary>
    /// A path the engine refuses becomes a complaint on the row, not an exception.
    /// </summary>
    /// <remarks>
    /// The refusal is the engine's and the right one — the asset root is the only boundary between
    /// a load and the disk — and this is the layer that has to turn it into something readable.
    /// </remarks>
    [Fact]
    public void ARefusedPathBecomesAComplaint()
    {
        using World world = Loaded();
        var shelf = new AssetShelf();

        shelf.Want("../../../etc/passwd");
        IReadOnlyDictionary<string, AssetStatus> statuses = shelf.Pump(world);

        AssetStatus status = statuses["../../../etc/passwd"];
        Assert.Equal(AssetState.Failed, status.State);
        Assert.Equal(Assets.None, status.Id);
        Assert.False(string.IsNullOrEmpty(status.Complaint));
    }

    /// <summary>Asking twice loads once.</summary>
    [Fact]
    public void AskingTwiceLoadsOnce()
    {
        using World world = Loaded();
        var shelf = new AssetShelf();

        shelf.Want("textures/checker.png");
        shelf.Want("textures/checker.png");
        IReadOnlyDictionary<string, AssetStatus> statuses = shelf.Pump(world);

        Assert.Single(statuses);
    }

    /// <summary>A model asked for by file name is loaded as its first primitive.</summary>
    /// <remarks>
    /// The panel has only a file name and a glTF file holds several meshes, so something has to
    /// choose which one. That choice lives here rather than in the engine, which is told exactly
    /// which primitive to load and asked to guess nothing.
    /// </remarks>
    [Fact]
    public void AModelIsLoadedAsItsFirstPrimitive()
    {
        using World world = Loaded().WithModels(Root);
        var shelf = new AssetShelf();

        shelf.Want("models/pyramid.gltf");
        IReadOnlyDictionary<string, AssetStatus> statuses =
            Settle(shelf, world, "models/pyramid.gltf");

        Assert.Equal(AssetState.Loaded, statuses["models/pyramid.gltf"].State);

        // And what the engine holds under that id is the geometry, found by the label the shelf
        // decided on rather than by the name the panel had.
        Assert.Equal(
            "models/pyramid.gltf#Mesh0/Primitive0",
            world.PathOf(new MeshId(statuses["models/pyramid.gltf"].Id)));
    }

    /// <summary>A file with no loader behind it is reported rather than attempted.</summary>
    [Fact]
    public void AFileWithNoLoaderIsReportedRatherThanAttempted()
    {
        using World world = Loaded();
        var shelf = new AssetShelf();

        shelf.Want("notes.txt");
        AssetStatus status = shelf.Pump(world)["notes.txt"];

        Assert.Equal(AssetState.Failed, status.State);
        Assert.Equal(Assets.None, status.Id);
        Assert.False(string.IsNullOrEmpty(status.Complaint));
    }

    /// <summary>Pumping with nothing asked for is not an error and changes nothing.</summary>
    [Fact]
    public void PumpingWithNothingWantedIsHarmless()
    {
        using World world = Loaded();
        var shelf = new AssetShelf();

        Assert.Empty(shelf.Pump(world));
        Assert.Empty(shelf.Pump(world));
    }
}
