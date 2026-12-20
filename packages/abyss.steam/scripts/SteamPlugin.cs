using System.Diagnostics;
using System.Globalization;
using Abyss.Achievements;
using Abyss.Core;
using Abyss.Leaderboards;
using Abyss.Steam;

// The package's C#: Steam as the game plays, and the editor's: its mark on the games it starts, and its window.
[assembly: AbyssPlugin<SteamPlugin>]
[assembly: AbyssPlugin<SteamEditorPlugin>]

namespace Abyss.Steam;

/// <summary>
/// Steam as a plugin: the <see cref="Steam"/> service, connected as the game starts - at Play in the
/// editor, which Stop lets go of - and its events taken each frame, its floating keyboard shown for the field
/// being typed into, and Steam given to <see cref="PlayerAchievements"/> and <see cref="PlayerLeaderboards"/> to
/// keep the game's achievements and leaderboards. A built game opened outside Steam is opened again by Steam,
/// and starts in the language the player plays it in there.
/// </summary>
/// <remarks>
/// Built before the game's own plugins, so each finds the service as it builds, and Steam's language is
/// the game's before its first scene reads a string.
/// </remarks>
public sealed class SteamPlugin : IPlugin
{
    /// <summary>
    /// What Steam sets for a game it starts, and the editor for one it starts (see <see cref="SteamEditorPlugin"/>):
    /// the App ID, which a game opened from its folder has none of.
    /// </summary>
    internal const string AppIdVariable = "SteamAppId";

    private readonly Func<ISteamClient> _client;
    private Steam? _steam;

    /// <summary>Steam through Valve's library.</summary>
    public SteamPlugin()
        : this(() => new NativeSteam())
    {
    }

    /// <summary>Steam through what <paramref name="client"/> makes: a test's stand-in.</summary>
    internal SteamPlugin(Func<ISteamClient> client) => _client = client;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        // Read before connecting sets it: who started the game, not what it connects as.
        bool launched = Environment.GetEnvironmentVariable(AppIdVariable) is { Length: > 0 };
        var clock = Stopwatch.StartNew();
        var steam = new Steam(_client(), world.Settings<SteamSettings>(), world.Settings<AchievementsSettings>(), () => clock.Elapsed);
        if (world.Services.TryGet(out Steam? _))
        {
            world.Services.Remove<Steam>();
        }

        world.Services.Add(steam);
        _steam = steam;

        // Picked as the game starts where Steam connected by then: in a build, as the editor keeps its own.
        world.Services.Get<PlayerAchievements>().AddService(new SteamAchievementService(steam));
        world.Services.Get<PlayerLeaderboards>().AddService(new SteamLeaderboardService(steam));

        if (steam.Start(world.Application.InEditor, world.Application.IsHeadless, launched))
        {
            world.Application.Quit();
            return;
        }

        // The editor shows the language its Game panel picks.
        if (!world.Application.InEditor && steam.Language is { } language && world.Localization.Enabled)
        {
            world.Localization.StartIn(language);
        }

        Func<SteamTyping?> typing = () => SteamTyping.Of(world.Ui.Typing);
        schedule.AddFlow("Steam", async flow =>
        {
            while (true)
            {
                await flow.NextFrame();
                steam.Step();
                steam.Type(typing);
            }
        });
    }

    /// <summary>Sends what changed to Steam, and lets go of it.</summary>
    /// <param name="world">The world, as the game left it.</param>
    public void Stopping(World world)
    {
        _steam?.Stop();
        _steam = null;
    }
}

/// <summary>
/// The editor's part of Steam: the App ID in its environment, which a game Build And Run starts takes with
/// it, so that game plays as it is, as one Steam started does, rather than being opened again by Steam from
/// the player's library; and its window, Window > Steam > Player, of what Steam has of the player as the
/// game plays.
/// </summary>
[EditorOnly]
public sealed class SteamEditorPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        schedule.EditorWindow(SteamWindow.Path, SteamWindow.Draw);
        try
        {
            if (schedule.World.Settings<SteamSettings>() is { AppId: > 0 } settings)
            {
                Environment.SetEnvironmentVariable(SteamPlugin.AppIdVariable, settings.AppId.ToString(CultureInfo.InvariantCulture));
            }
        }
        catch (InvalidOperationException)
        {
            // Not registered yet, as the game's scripts load: Play marks it as it connects.
        }
    }
}
