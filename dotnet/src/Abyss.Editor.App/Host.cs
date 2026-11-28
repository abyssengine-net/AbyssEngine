using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// Where the panels put work that has to run where the world is.
/// </summary>
/// <remarks>
/// <para>
/// The engine owns the thread and the panels are drawn inside its frame, so this is a queue drained
/// a few lines later, once the interface is built.
/// </para>
/// <para>
/// <b>A queue rather than a direct call, deliberately.</b> A panel is drawn in the middle of
/// building an interface frame; running its work there would let the world change under the panels
/// not drawn yet, so a hierarchy and an inspector could describe two different worlds in one
/// picture. Draining after the interface is built keeps a frame's panels consistent.
/// </para>
/// </remarks>
internal sealed class Host : IEngineGateway
{
    /// <summary>
    /// What the panels asked for, waiting for a safe moment.
    /// </summary>
    /// <remarks>
    /// <b>Concurrent, for one caller.</b> Almost everything here is posted from the frame thread
    /// and drained on it a few lines later, which needs no locking at all - but a file dialog runs
    /// on a thread of its own so that the editor keeps drawing while it is up, and it posts the
    /// work from there. One writer on another thread is enough to make an ordinary queue wrong.
    /// </remarks>
    private readonly System.Collections.Concurrent.ConcurrentQueue<Action<World>> _work = new();

    /// <summary>Where the editor's own files are - its typeface and its icon - whatever game is open.</summary>
    /// <remarks>Declared first: <see cref="AssetRoot"/> starts as this, and statics start in order.</remarks>
    public static string EditorAssets { get; } = Path.Combine(AppContext.BaseDirectory, "assets");

    /// <summary>Where the editor resolves every asset path from.</summary>
    /// <remarks>
    /// The open game's <c>assets</c> folder; see <see cref="OpenGame"/>. Before one is open, the
    /// editor's own, so there is always a root, and a load cannot leave it.
    /// </remarks>
    public static string AssetRoot { get; private set; } = EditorAssets;

    /// <summary>
    /// The folders beside the asset root that the Project panel shows as top-level folders too: a
    /// game's shaders, scripts, Rust and scripts for its page, each where it is there.
    /// </summary>
    public static IReadOnlyList<string> Beside { get; private set; } = [];

    /// <summary>Makes a game's assets the root every path is resolved from, and shows its scripts beside them.</summary>
    /// <remarks>Once, before anything has been resolved against the root it replaces.</remarks>
    public static void OpenGame(GameProject game)
    {
        ArgumentNullException.ThrowIfNull(game);
        AssetRoot = game.Assets;
        // The shaders before the scripts: most people never open the shaders, and the scripts last
        // are not a folder away from a slip of the mouse into them. The Rust after them, shown only
        // with something in it, as most games have none (see ProjectViewModel.NewCrate). The scripts
        // of the game's page last, shown where the game has its web folder.
        Beside = [GameProject.ShadersFolder, GameProject.ScriptsFolder, GameProject.RustFolder, GameProject.WebFolder];

        // Made where a game has none, as an empty folder, so the Project panel has somewhere to make
        // its first shader: a top-level folder is shown only where it is on the disk.
        try
        {
            Directory.CreateDirectory(game.Shaders);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A game in a folder the editor may not write to shows no shaders folder, which is all
            // that costs.
        }
    }

    /// <summary>What went wrong the last time posted work threw, if it did.</summary>
    public string? Failure { get; private set; }

    /// <inheritdoc/>
    /// <remarks>Safe from any thread; see the note on the queue for the one that is not the loop's.</remarks>
    public void Post(Action<World> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        _work.Enqueue(work);
    }

    /// <summary>Runs everything that was posted, and clears the queue.</summary>
    /// <remarks>
    /// A panel's mistake must not take the editor down with it - the same rule a throwing system
    /// gets, and the same rule the two-thread version had: report it and keep the frame.
    /// </remarks>
    public void Drain(World world)
    {
        while (_work.TryDequeue(out Action<World>? job))
        {
            try
            {
                job(world);
            }
            catch (Exception error)
            {
                Failure = error.Message;
                Log.Write(LogSeverity.Error, Program.LogSource, $"editor work failed: {error}");
            }
        }
    }
}
