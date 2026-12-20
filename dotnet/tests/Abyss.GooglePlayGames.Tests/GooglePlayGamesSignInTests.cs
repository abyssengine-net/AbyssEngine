using Abyss.Achievements;
using Abyss.Core;
using Abyss.Leaderboards;

namespace Abyss.GooglePlayGames.Tests;

/// <summary>
/// <see cref="GooglePlayGames.SignIn"/> against a stand-in for Play Games Services: a player who declined as the
/// game started signs in from the game, and what waited for them is sent; a player signed in already isn't asked;
/// one who declines again, or a sign-in Play Games fails, answers false; and off Android nothing is asked.
/// </summary>
[Collection(PlayGamesLog.Name)]
public sealed class GooglePlayGamesSignInTests
{
    private const string FirstWinId = "CgkI0vPx1tUWEAIQAQ";

    private readonly AchievementDefinition _firstWin = new() { Name = "FirstWin", Id = "first_win" };
    private readonly LeaderboardDefinition _highScore = new() { Name = "HighScore", Id = "high_score" };
    private readonly FakePlayGames _fake = new();
    private readonly AchievementsSettings _achievements = new();
    private readonly GooglePlayGamesSettings _settings = new()
    {
        ProjectId = "1234567890",
        Achievements = [new() { Achievement = new("FirstWin"), Id = FirstWinId }],
    };

    private bool _signedIn;

    public GooglePlayGamesSignInTests()
    {
        _achievements.Achievements = [_firstWin];
        _fake.Known.Add(new PlayAchievement(FirstWinId, Unlocked: false, Incremental: false, TotalSteps: 0, CurrentSteps: 0));
        _fake.SignedInAnswer = () => Task.FromResult(_signedIn);
        _fake.SignInAnswer = () =>
        {
            _signedIn = true;
            return Task.FromResult(true);
        };
    }

    /// <summary>
    /// A player who declined the sign-in as the game started is shown Play Games' sign-in by <see cref="GooglePlayGames.SignIn"/>;
    /// once they sign in, their achievements are loaded and what the game did meanwhile is sent.
    /// </summary>
    [Fact]
    public async Task APlayerWhoDeclinedSignsInFromTheGame()
    {
        GooglePlayGames games = Made();
        await games.Connect();
        Assert.False(games.SignedIn);
        games.Unlock(_firstWin);
        games.Submit(_highScore, 500);

        Assert.True(await games.SignIn());
        Assert.True(games.SignedIn);
        Assert.True(games.Loaded);
        Assert.Equal(["signed in?", "signed in?", "sign in", "signed in?", "score high_score 500", "achievements", $"unlock {FirstWinId}"], _fake.Calls);
    }

    /// <summary>A player Play Games has signed in already isn't shown its sign-in: the answer is true at once.</summary>
    [Fact]
    public async Task APlayerSignedInAlreadyIsNotAsked()
    {
        _signedIn = true;
        GooglePlayGames games = Made();
        await games.Connect();

        Assert.True(await games.SignIn());
        Assert.DoesNotContain("sign in", _fake.Calls);
    }

    /// <summary>A sign-in asked for as Play Games answers whether the player is signed in, as the game starts, waits for that answer rather than asking again.</summary>
    [Fact]
    public async Task ASignInAsTheGameStartsWaitsForItsAnswer()
    {
        var answer = new TaskCompletionSource<bool>();
        _fake.SignedInAnswer = () => answer.Task;
        GooglePlayGames games = Made();
        Task connecting = games.Connect();

        Task<bool> signing = games.SignIn();
        Assert.False(signing.IsCompleted);
        answer.SetResult(true);
        await connecting;

        Assert.True(await signing);
        Assert.Equal(["signed in?", "achievements"], _fake.Calls);
    }

    /// <summary>A player who declines again, or a sign-in Play Games fails, answers false, the log saying which, and what waits keeps waiting.</summary>
    [Fact]
    public async Task ADeclinedOrFailedSignInAnswersFalse()
    {
        GooglePlayGames games = Made();
        await games.Connect();
        games.Submit(_highScore, 500);

        // A reader moves past what it reads: one for each severity.
        LogReader infos = LogReader.FromNow();
        LogReader warnings = LogReader.FromNow();

        _fake.SignInAnswer = () => Task.FromResult(false);
        Assert.False(await games.SignIn());
        _fake.SignInAnswer = () => Task.FromException<bool>(new JavaException("com.google.android.gms.common.api.ApiException: 7: NETWORK_ERROR"));
        Assert.False(await games.SignIn());

        Assert.False(games.SignedIn);
        Assert.DoesNotContain("score high_score 500", _fake.Calls);
        Assert.Equal(["the player didn't sign in to Google Play Games"], PlayGamesLog.Said(infos, LogSeverity.Info));
        Assert.Equal(["Google Play Games could not sign the player in: com.google.android.gms.common.api.ApiException: 7: NETWORK_ERROR"], PlayGamesLog.Said(warnings, LogSeverity.Warning));
    }

    /// <summary>Off Android, or in the editor, a sign-in answers false and asks Play Games nothing.</summary>
    [Fact]
    public async Task OffAndroidASignInAsksNothing()
    {
        GooglePlayGames games = Made(runsHere: false);

        Assert.False(games.RunsHere);
        Assert.False(await games.SignIn());
        Assert.Empty(_fake.Calls);
    }

    private GooglePlayGames Made(bool runsHere = true) => new(_fake, _settings, _achievements, runsHere);
}
