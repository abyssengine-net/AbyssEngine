using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <remarks>Built games: what the Profiler shows, the editor or a game connected to its <see cref="Server"/>.</remarks>
public sealed partial class ProfilerViewModel
{
    private IReadOnlyList<ProfiledGame> _games = [];
    private int _gamesVersion = -1;
    private ProfiledGame? _shownStarted;

    /// <summary>Where built games connect to the Profiler.</summary>
    public ProfilerServer Server { get; } = new();

    /// <summary>The built games connected, in the order they connected.</summary>
    public IReadOnlyList<ProfiledGame> Games => _games;

    /// <summary>The game whose frames the Profiler shows; null while it shows the editor's own.</summary>
    public ProfiledGame? Target { get; private set; }

    /// <summary>Whether the frames shown have a kind of work: every kind but the editor's, which a built game has none of.</summary>
    public bool Has(ProfileKind kind) => kind != ProfileKind.Editor || Target is null;

    /// <summary>
    /// Shows <paramref name="game"/>'s frames from now on, or the editor's for null: the frames kept
    /// until now are let go, as they are another's, and the next come once it records.
    /// </summary>
    public void Watch(ProfiledGame? game)
    {
        if (game == Target)
        {
            return;
        }

        Target = game;
        Clear();
        Started();
        GpuBackend = null;
        GpuTimes = false;
        GpuCounts = false;
    }

    /// <summary>
    /// Follows the built games once a frame: the list of those connected brought up to date, the one
    /// Build And Run started shown as it connects, the editor's own again once the one shown goes;
    /// the one shown asked to record while <paramref name="wanted"/>, the GPU too while
    /// <see cref="GpuWanted"/>, and the rest not; and what it sent read. Interface thread.
    /// </summary>
    /// <param name="wanted">Whether the Profiler records: its Record button on and its panel open.</param>
    public void FollowGames(bool wanted)
    {
        if (Server.Version != _gamesVersion)
        {
            _gamesVersion = Server.Version;
            _games = Server.Games;
        }

        if (Server.Started is { Connected: true } started && started != _shownStarted)
        {
            _shownStarted = started;
            Watch(started);
        }

        if (Target is { Connected: false })
        {
            Watch(null);
        }

        foreach (ProfiledGame game in _games)
        {
            bool shown = game == Target;
            game.Ask(shown && wanted ? (byte)(ProfilerLink.Recording | (GpuWanted ? ProfilerLink.TimingGpu : 0)) : (byte)0);
            while (game.Take(out byte[] records))
            {
                if (shown)
                {
                    Read(records);
                }
            }
        }
    }
}
