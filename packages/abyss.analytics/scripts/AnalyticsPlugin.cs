using Abyss.Analytics;
using Abyss.Core;

// The package's C#, as a plugin of every game that has it, built before the game's own.
[assembly: AbyssPlugin<AnalyticsPlugin>]

namespace Abyss.Analytics;

/// <summary>
/// Analytics as a plugin: the <see cref="Analytics"/> service, made each time the game plays from
/// Project Settings > Analytics, started as the game starts, told as it goes to the background and
/// comes back, and stopped as it stops.
/// </summary>
/// <remarks>
/// It is built before the plugins of the packages that need it, a service's, and before the game's
/// own, so each finds the service as it builds: a service's package to add itself, the game to send.
/// </remarks>
public sealed class AnalyticsPlugin : IPlugin
{
    private Analytics? _analytics;
    private GameApplication? _application;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        var analytics = new Analytics(world.Settings<AnalyticsSettings>(), AnalyticsState.In(world.Preferences));
        if (world.Services.TryGet(out Analytics? _))
        {
            world.Services.Remove<Analytics>();
        }

        world.Services.Add(analytics);
        _analytics = analytics;

        // The session going kept as seen playing now and then, by the clock, whatever the game's time does.
        schedule.AddFlow("Analytics", async flow =>
        {
            while (true)
            {
                await flow.NextFrame();
                analytics.Tick();
            }
        });
    }

    /// <summary>Starts sending, once every plugin has built and added its service, before the game's own start runs.</summary>
    /// <param name="start">The game starting.</param>
    public Task BeforeFirstScene(GameStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        if (_analytics is not { } analytics)
        {
            return Task.CompletedTask;
        }

        _application = start.World.Application;
        _application.InBackgroundChanged += Background;
        analytics.Start(_application.InEditor);
        return Task.CompletedTask;
    }

    /// <summary>Ends the session, and has the services send what they keep.</summary>
    /// <param name="world">The world, as the game left it.</param>
    public void Stopping(World world)
    {
        if (_application is not null)
        {
            _application.InBackgroundChanged -= Background;
            _application = null;
        }

        _analytics?.Stop();
    }

    private void Background()
    {
        if (_application is { } application)
        {
            _analytics?.Background(application.InBackground);
        }
    }
}
