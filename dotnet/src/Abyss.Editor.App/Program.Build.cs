using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// <c>--build</c>: builds a game with no window, GPU or interface, then quits with an exit code saying
/// whether it worked; for scripts and build machines, with or without a screen.
/// </summary>
/// <remarks>
/// <para>
/// It does what the editor does to build and nothing else: builds the game's C# and loads its scripts,
/// editor-only plugins included (they bake); reads the project and opens the cache and the game's
/// shader variant list; then builds as Build Settings' Build does, importing every asset the cache
/// lacks (all of them in a fresh copy), compiling each listed variant for the platform, writing the
/// packs and making the executable.
/// </para>
/// <para>
/// Bevy's renderer runs without a GPU (<see cref="RenderSetup.Gpu"/>), set up as in the editor so the
/// game's shaders compile against the library they are drawn with, but drawing nothing. Output goes
/// to the terminal it was run from: the editor is a desktop program, so on Windows it attaches to its
/// parent's console and writes the engine's log there; a build machine piping it reads it either way.
/// </para>
/// </remarks>
internal static partial class Program
{
    /// <summary>The console of what started the process, on Windows; see the remarks above.</summary>
    private const uint AttachParentProcess = 0xFFFFFFFF;

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(uint process);

    /// <summary>Builds the game <paramref name="launch"/> names into <paramref name="into"/>, its own builds folder for an empty one, and says whether it was built.</summary>
    /// <param name="launch">What the editor was started with.</param>
    /// <param name="into">The folder to build into; empty for the game's own <c>builds/&lt;platform&gt;</c>.</param>
    /// <param name="said">What was said before there was a log to say it in.</param>
    /// <returns>The process's exit code: 0 for built, 1 for not.</returns>
    internal static int BuildWithoutWindow(Launch launch, string into, List<(LogSeverity Severity, string Text)> said)
    {
        if (OperatingSystem.IsWindows())
        {
            AttachConsole(AttachParentProcess);
        }

        // A command line not wholly understood builds nothing: a script's mistyped switch or a version
        // that is not one would otherwise make the build Player says, and exit as if it had made the one
        // asked for.
        if (launch.Problems.Count > 0)
        {
            foreach (string problem in launch.Problems)
            {
                Console.Error.WriteLine(problem);
            }

            Console.Error.WriteLine("nothing was built, as the command line was not understood");
            return 1;
        }

        if (launch.Project is not { } asked)
        {
            Console.Error.WriteLine("--build builds a game: name it with --project <its folder>.");
            return 1;
        }

        GamePlatform platform = GamePlatform.Host;
        if (launch.Platform is { } named)
        {
            if (GamePlatform.Named(named) is not { Builds: true } wanted)
            {
                Console.Error.WriteLine($"this editor builds for no platform called {named}: it builds for {string.Join(", ", GamePlatform.All.Where(each => each.Builds).Select(each => each.Folder))}");
                return 1;
            }

            platform = wanted;
        }

        GameProject game;
        try
        {
            game = GameProject.Find(asked);
        }
        catch (GameProjectException missing)
        {
            Console.Error.WriteLine(missing.Message);
            return 1;
        }

        (GameBuild? built, string? library) = OpenGame(game, said, null, CancellationToken.None);
        Host.OpenGame(game);

        using World world = World.Create(new WorldSetup
        {
            Assets = new AssetSetup(Host.AssetRoot),
            Rendering = new RenderSetup { Gpu = false },
        });

        foreach ((LogSeverity severity, string text) in said)
        {
            Log.Write(severity, GameSource, text);
        }

        if (built?.Built != true)
        {
            Log.Write(LogSeverity.Error, GameSource, $"nothing to build into {(into.Length == 0 ? "the game's builds folder" : into)}: the game's C# did not build");
            return 1;
        }

        GamePackages.PutInto(world, game.Folder);
        ListPackages(game.Folder);
        Scene.ScanAssets();
        world.SceneLoader.Database = Scene.Assets;
        world.SceneLoader.Prefabs = new PrefabFolder(Scene.Assets);

        using GameScripts scripts = Scripts(world, game, built, library);
        var host = new Host();
        var editor = new EditorViewModel(host);
        editor.Build.Publisher = game;

        // The game's editor-only plugins, built as the editor builds them as it opens: their bakers
        // bake what a model's import settings tick, which the build packs.
        List<string> unbuilt = [];
        using var play = new PlayMode(world, Plugins(game, scripts.Code, scripts.Packages), 0, unbuilt);
        foreach (string note in unbuilt)
        {
            Log.Write(LogSeverity.Warning, GameSource, note);
        }

        // Its shaders, whose identities its materials are packed by, as the editor reads them.
        editor.Project.ShadersFolder = GameProject.ShadersFolder;
        editor.Project.Scan(Host.AssetRoot, Scene.Assets, Host.Beside);
        editor.Questions.Stamp(ask: false, () => { });

        int? exit = null;
        editor.Build.Built += result => exit = result.Succeeded ? 0 : 1;
        editor.Build.CommandLine = launch.Overrides;
        editor.Build.Platform = platform;

        // What the game's code declares - the settings a build packs, the kinds of data asset, the
        // bakers - is told by a capture of the world, as the editor's first frame has it; then the build.
        bool started = false;
        while (exit is null)
        {
            if (!started)
            {
                editor.Refresh();
            }

            host.Drain(world);
            world.RunBevyFrame();
            world.Tick();
            editor.Show();

            if (!started && editor.Shown > 0)
            {
                started = true;
                if (into.Length == 0)
                {
                    editor.Build.StartDefault();
                }
                else
                {
                    editor.Build.Start(Path.GetFullPath(into));
                }
            }

            Thread.Sleep(1);
        }

        editor.Variants.Finish();
        return exit.Value;
    }
}
