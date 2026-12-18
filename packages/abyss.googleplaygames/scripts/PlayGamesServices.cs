using Abyss.Core;
using Abyss.GooglePlayGames;

// Built after Achievements' plugin, which the package needs, so the service is there to add Play Games to.
[assembly: AbyssPlugin<GooglePlayGamesPlugin>]

namespace Abyss.GooglePlayGames;

public sealed partial class GooglePlayGamesPlugin
{
    /// <summary>Play Games through the package's Java, on Android.</summary>
    public GooglePlayGamesPlugin()
        : this(new PlayGamesInJava(), OperatingSystem.IsAndroid())
    {
    }
}

/// <summary>
/// The package's Java, <c>android/java/abyss/googleplaygames/PlayGamesServices.java</c>, which reaches Play
/// Games Services: the player's achievements answered with JSON, read as <see cref="PlayAchievement"/>.
/// </summary>
internal static partial class PlayGamesServices
{
    [JavaImport]
    internal static partial Task<bool> SignedIn();

    [JavaImport]
    internal static partial Task<List<PlayAchievement>> Achievements();

    [JavaImport]
    internal static partial void Unlock(string id);

    [JavaImport]
    internal static partial void SetSteps(string id, int steps);
}

/// <summary>Play Games Services through the package's Java.</summary>
internal sealed class PlayGamesInJava : IPlayGames
{
    /// <inheritdoc/>
    public Task<bool> SignedIn() => PlayGamesServices.SignedIn();

    /// <inheritdoc/>
    public Task<List<PlayAchievement>> Achievements() => PlayGamesServices.Achievements();

    /// <inheritdoc/>
    public void Unlock(string id) => PlayGamesServices.Unlock(id);

    /// <inheritdoc/>
    public void SetSteps(string id, int steps) => PlayGamesServices.SetSteps(id, steps);
}
