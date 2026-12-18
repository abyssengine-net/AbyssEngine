using Abyss.Analytics;
using Abyss.Analytics.GameAnalytics;
using Abyss.Core;

// Built after Analytics' plugin, which the package needs, so the service is there to add GameAnalytics to.
[assembly: AbyssPlugin<GameAnalyticsPlugin>]

namespace Abyss.Analytics.GameAnalytics;

/// <summary>
/// GameAnalytics as a service of Analytics: added as the game's plugins build, with the keys of
/// Project Settings > Analytics > GameAnalytics for the platform the game runs on, and stepped each
/// frame, which writes what waits and sends it once it is time.
/// </summary>
public sealed class GameAnalyticsPlugin : IPlugin
{
    /// <summary>
    /// How long the game waits for what waits to be sent as it stops, so a batch GameAnalytics took is
    /// crossed off: not at all in a browser, whose one thread the sending needs.
    /// </summary>
    private static readonly TimeSpan StopWait = TimeSpan.FromSeconds(2);

    private GameAnalyticsService? _service;
    private bool _web;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;
        bool web = world.Application.IsWeb;
        GameAnalyticsPlatform platform = GameAnalyticsDevice.PlatformHere(web);
        GameAnalyticsKeys? keys = GameAnalyticsRules.KeysFor(world.Settings<GameAnalyticsSettings>(), platform, out string? why);
        if (why is not null && (!world.Application.InEditor || world.Settings<AnalyticsSettings>().SendInEditor))
        {
            Log.Write(LogSeverity.Warning, "gameanalytics", why + ", so nothing is sent to GameAnalytics from it.");
        }

        var service = new GameAnalyticsService(
            keys,
            platform,
            () => Here(platform),
            world.Application.Version,
            GameAnalyticsFiles.In(world.Preferences.Folder),
            managedSigning: web);
        world.Services.Get<Analytics>().AddService(service);
        _service = service;
        _web = web;

        schedule.AddFlow("GameAnalytics", async flow =>
        {
            while (true)
            {
                await flow.NextFrame();
                service.Step();
            }
        });
    }

    /// <summary>Sends what waits, waiting a little for it where the platform lets the game wait.</summary>
    /// <param name="world">The world, as the game left it.</param>
    public void Stopping(World world)
    {
        _service?.Stop(_web ? TimeSpan.Zero : StopWait);
        _service = null;
    }

    /// <summary>The device the game runs on on <paramref name="platform"/>, as the platform says: a phone's from its own system, a browser's from its page.</summary>
    private static GameAnalyticsDevice Here(GameAnalyticsPlatform platform) => platform switch
    {
        GameAnalyticsPlatform.Web => GameAnalyticsDevice.Browser(Asked(GameAnalyticsPage.OsVersion)),
        GameAnalyticsPlatform.Android => GameAnalyticsDevice.Android(Asked(GameAnalyticsAndroid.Release), Asked(GameAnalyticsAndroid.Manufacturer), Asked(GameAnalyticsAndroid.Model)),
        GameAnalyticsPlatform.IOS => GameAnalyticsDevice.Ios(Asked(GameAnalyticsIos.Version), Asked(GameAnalyticsIos.Model)),
        _ => GameAnalyticsDevice.Desktop(platform, Environment.OSVersion.Version),
    };

    /// <summary>What <paramref name="asked"/> of the platform answers, or null where it fails: a device left unknown never stops sending.</summary>
    private static string? Asked(Func<string?> asked)
    {
        try
        {
            return asked();
        }
        catch (Exception failed) when (failed is JavaException or SwiftException or JSException or PlatformNotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>
/// The package's Java, <c>android/java/abyss/analytics/gameanalytics/GameAnalyticsAndroid.java</c>:
/// Android's own names of the device and its version.
/// </summary>
internal static partial class GameAnalyticsAndroid
{
    [JavaImport]
    internal static partial string? Model();

    [JavaImport]
    internal static partial string? Manufacturer();

    [JavaImport]
    internal static partial string? Release();
}

/// <summary>The package's Swift, <c>ios/swift/GameAnalyticsIos.swift</c>: iOS's own name of the device's model and its version.</summary>
internal static partial class GameAnalyticsIos
{
    [SwiftImport]
    internal static partial string? Model();

    [SwiftImport]
    internal static partial string? Version();
}

/// <summary>The package's script for the page, <c>web/GameAnalyticsPage.js</c>: the system the browser runs on, from its user agent.</summary>
internal static partial class GameAnalyticsPage
{
    [JSImport]
    internal static partial string? OsVersion();
}
