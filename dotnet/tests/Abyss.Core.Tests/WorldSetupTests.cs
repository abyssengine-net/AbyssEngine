using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// What a world is made with, which is what a game's plugins find; see <see cref="WorldSetup"/>.
/// </summary>
/// <remarks>
/// A window cannot be made from a test — the platform wants the process's main thread — so what is
/// asserted here is everything short of one, and the editor is where the rest is seen.
/// </remarks>
public sealed unsafe class WorldSetupTests
{
    /// <summary>The setup crosses by pointer, laid out as the engine reads it.</summary>
    /// <remarks>
    /// Two pointers, four floats, three counts, a place and the cameras' samples, padded to a pointer:
    /// in a 64-bit process the same numbers the engine's own test pins its side to.
    /// </remarks>
    [Fact]
    public void TheSetupIsLaidOutAsTheEngineReadsIt()
    {
        int pointer = sizeof(nint);
        NativeWorldSetup setup = default;
        byte* start = (byte*)&setup;

        Assert.Equal(pointer, (byte*)&setup.AssetRoot - start);
        Assert.Equal(2 * pointer, (byte*)setup.Clear - start);
        Assert.Equal(2 * pointer + 16, (byte*)&setup.Parts - start);
        Assert.Equal(2 * pointer + 20, (byte*)&setup.Width - start);
        Assert.Equal(2 * pointer + 24, (byte*)&setup.Height - start);
        Assert.Equal(2 * pointer + 28, (byte*)&setup.X - start);
        Assert.Equal(2 * pointer + 32, (byte*)&setup.Y - start);
        Assert.Equal(2 * pointer + 36, (byte*)&setup.CameraMsaa - start);
        Assert.Equal((2 * pointer + 40 + pointer - 1) / pointer * pointer, sizeof(NativeWorldSetup));
    }

    /// <summary>The cameras' MSAA is a number of samples a camera can draw with, and another is refused before anything crosses.</summary>
    [Fact]
    public void ACameraMsaaOfNoSamplesACameraHasIsRefused()
    {
        foreach (int samples in (int[])[0, 3, 16])
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => World.Create(new WorldSetup { Rendering = new RenderSetup { CameraMsaa = samples } }));
        }
    }

    /// <summary>A renderer presents into a window, so one asked for without is refused, with the engine's reason.</summary>
    [Fact]
    public void ARendererWithNoWindowIsRefused()
    {
        AbyssException refused = Assert.Throws<AbyssException>(
            () => World.Create(new WorldSetup { Rendering = new RenderSetup() }));

        Assert.Equal(AbyssStatus.NoWindow, refused.Status);
        Assert.Contains("no window", refused.Message);
    }

    /// <summary>
    /// A renderer with no GPU draws nothing and needs no window, as a build on a computer with none
    /// makes one; it is not the world's to draw with, and a game's shader compiles against its library.
    /// </summary>
    [Fact]
    public void ARendererWithNoGpuNeedsNoWindow()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.GetTempPath()), Rendering = new RenderSetup { Gpu = false } });

        world.RunBevyFrame();
        using ShaderCompiler compiler = world.ShaderCompiler();
    }

    /// <summary>A window with no title or no size is refused before anything crosses.</summary>
    [Fact]
    public void AWindowWithNoTitleOrNoSizeIsRefusedBeforeTheBoundary()
    {
        Assert.Throws<ArgumentException>(() => World.Create(new WorldSetup { Window = new WindowSetup("") }));
        Assert.Throws<ArgumentOutOfRangeException>(() => World.Create(new WorldSetup { Window = new WindowSetup(Width: 0) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => World.Create(new WorldSetup { Window = new WindowSetup(Height: -1) }));
    }

    /// <summary>
    /// On Windows a window asked for on a thread in a multithreaded apartment — a game's Main not
    /// marked [STAThread] — is refused before anything crosses, saying so in the game's words rather
    /// than the window library's panic in COM's.
    /// </summary>
    [Fact]
    public void AWindowOnAMultithreadedApartmentIsRefusedSayingWhy()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Exception? refused = null;
        var thread = new Thread(() => refused = Record.Exception(() => World.Create(new WorldSetup { Window = new WindowSetup() })));
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        thread.Join();

        Assert.IsType<InvalidOperationException>(refused);
        Assert.Contains("a game's Main is to be marked [STAThread]", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A thread .NET did not start — as a built game's is, its Rust's — is in no apartment, which COM
    /// calls a multithreaded one's while any thread of the process is in one: it is not taken for one
    /// put there, the window library being the one to put it in a single-threaded one. A thread .NET
    /// started is put in a multithreaded one, and is taken for one; one set single-threaded is not.
    /// </summary>
    [Fact]
    public unsafe void OnlyAThreadPutInAMultithreadedApartmentIsTakenForOne()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        bool put = false;
        var managed = new Thread(() => put = OperatingSystem.IsWindows() && Apartment.IsMultithreaded());
        managed.Start();
        managed.Join();
        Assert.True(put);

        // And one put in a single-threaded one, as a [STAThread] Main is, is not.
        var single = new Thread(() => put = OperatingSystem.IsWindows() && Apartment.IsMultithreaded());
        single.SetApartmentState(ApartmentState.STA);
        single.Start();
        single.Join();
        Assert.False(put);

        _native = -1;
        uint id;
        nint thread = CreateThread(0, 0, &AskFromNative, 0, 0, &id);
        Assert.NotEqual(0, thread);
        Assert.Equal(0u, WaitForSingleObject(thread, 10_000));
        CloseHandle(thread);
        Assert.Equal(0, _native);
    }

    /// <summary>What <see cref="Apartment.IsMultithreaded"/> said on a thread of the platform's: 1, 0, or -1 before it was asked.</summary>
    private static int _native = -1;

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static uint AskFromNative(nint parameter)
    {
        _native = OperatingSystem.IsWindows() && Apartment.IsMultithreaded() ? 1 : 0;
        return 0;
    }

    [System.Runtime.InteropServices.DllImport("kernel32")]
    private static extern unsafe nint CreateThread(nint attributes, nuint stack, delegate* unmanaged<nint, uint> start, nint parameter, uint flags, uint* id);

    [System.Runtime.InteropServices.DllImport("kernel32")]
    private static extern uint WaitForSingleObject(nint handle, uint milliseconds);

    [System.Runtime.InteropServices.DllImport("kernel32")]
    private static extern int CloseHandle(nint handle);

    /// <summary>
    /// What a world was made with is where it starts, as what Bevy made is: the asset server's
    /// resources are entities of their own, and none of them is anybody's.
    /// </summary>
    [Fact]
    public void AWorldMadeWithAssetsStartsWithNoEntitiesOfAnybodys()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        Assert.Equal(0, world.EntityCount);
        Assert.NotEqual(Assets.None, world.CreateMaterial(MaterialSpec.Default).Value);
    }

    /// <summary>
    /// The root crosses as UTF-8 and is read as it was written: a project in a folder named in
    /// Cyrillic loads from it.
    /// </summary>
    /// <remarks>
    /// Under a name only that folder has, so a root lost on the way — which leaves Bevy's default
    /// beside the tests, holding the same checkerboard as <c>checker.png</c> — cannot pass for it.
    /// </remarks>
    [Fact]
    public void AnAssetRootInAnyScriptIsWhereAssetsAreReadFrom()
    {
        string root = Path.Combine(Path.GetTempPath(), $"abyss-ресурсы-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "textures"));
        File.Copy(
            Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"),
            Path.Combine(root, "textures", "only-here.png"));

        try
        {
            using World world = World.Create(new WorldSetup { Assets = new AssetSetup(root) });
            ImageId image = world.LoadImage("textures/only-here.png");

            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            while (world.StateOf(image) is AssetState.Loading && DateTime.UtcNow < deadline)
            {
                world.RunBevyFrame();
                Thread.Sleep(2);
            }

            Assert.Equal(AssetState.Loaded, world.StateOf(image));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
