using Abyss.Core;
using Abyss.GooglePlayGames;

// Built after Achievements' and Leaderboards' plugins, which the package needs, so their services are there to add Play Games to.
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
/// Games Services: the player's achievements and a leaderboard's scores answered with JSON, read as
/// <see cref="PlayAchievement"/> and <see cref="PlayScores"/>.
/// </summary>
internal static partial class PlayGamesServices
{
    [JavaImport]
    internal static partial Task<bool> SignedIn();

    [JavaImport]
    internal static partial Task<bool> SignIn();

    [JavaImport]
    internal static partial Task<List<PlayAchievement>> Achievements();

    [JavaImport]
    internal static partial void Unlock(string id);

    [JavaImport]
    internal static partial void SetSteps(string id, int steps);

    [JavaImport]
    internal static partial void SubmitScore(string id, long score);

    [JavaImport]
    internal static partial Task<PlayScores> Scores(string id, int span, bool friends, bool around, int count);

    [JavaImport]
    internal static partial Task Show(string id, int span);
}

/// <summary>Play Games Services through the package's Java.</summary>
internal sealed class PlayGamesInJava : IPlayGames
{
    /// <inheritdoc/>
    public Task<bool> SignedIn() => PlayGamesServices.SignedIn();

    /// <inheritdoc/>
    public Task<bool> SignIn() => PlayGamesServices.SignIn();

    /// <inheritdoc/>
    public Task<List<PlayAchievement>> Achievements() => PlayGamesServices.Achievements();

    /// <inheritdoc/>
    public void Unlock(string id) => PlayGamesServices.Unlock(id);

    /// <inheritdoc/>
    public void SetSteps(string id, int steps) => PlayGamesServices.SetSteps(id, steps);

    /// <inheritdoc/>
    public void SubmitScore(string id, long score) => PlayGamesServices.SubmitScore(id, score);

    /// <inheritdoc/>
    public Task<PlayScores> Scores(string id, int span, bool friends, bool around, int count) => PlayGamesServices.Scores(id, span, friends, around, count);

    /// <inheritdoc/>
    public Task Show(string id, int span) => PlayGamesServices.Show(id, span);
}
