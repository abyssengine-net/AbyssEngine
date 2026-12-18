using Abyss.Core;
using Abyss.GameCenter;

// Built after Achievements' plugin, which the package needs, so the service is there to add Game Center to.
[assembly: AbyssPlugin<GameCenterPlugin>]

namespace Abyss.GameCenter;

public sealed partial class GameCenterPlugin
{
    /// <summary>Game Center through the package's Swift, on an iPhone or an iPad.</summary>
    public GameCenterPlugin()
        : this(new GameCenterInSwift(), OperatingSystem.IsIOS())
    {
    }
}

/// <summary>
/// The package's Swift, <c>ios/swift/GameCenterKit.swift</c>, which reaches GameKit: how far the player is in
/// each achievement answered with JSON, read as <see cref="GameCenterProgress"/>.
/// </summary>
internal static partial class GameCenterKit
{
    /// <summary>The Game Center GameKit's sign-in handler tells of the player: the one the game plays with.</summary>
    internal static GameCenter? Center { get; set; }

    [SwiftImport]
    internal static partial void Authenticate();

    [SwiftImport]
    internal static partial Task<List<GameCenterProgress>> Achievements();

    [SwiftImport]
    internal static partial Task Report(List<GameCenterProgress> reports);

    /// <summary>What GameKit's sign-in handler said, which Swift calls from GameKit's thread; run at the next frame.</summary>
    [SwiftExport]
    internal static void Authenticated(string? player, string? failure) => _ = Center?.Authenticated(player, failure);
}

/// <summary>GameKit through the package's Swift.</summary>
internal sealed class GameCenterInSwift : IGameCenter
{
    /// <inheritdoc/>
    public void Authenticate(GameCenter center)
    {
        GameCenterKit.Center = center;
        GameCenterKit.Authenticate();
    }

    /// <inheritdoc/>
    public Task<List<GameCenterProgress>> Achievements() => GameCenterKit.Achievements();

    /// <inheritdoc/>
    public Task Report(List<GameCenterProgress> reports) => GameCenterKit.Report(reports);
}
