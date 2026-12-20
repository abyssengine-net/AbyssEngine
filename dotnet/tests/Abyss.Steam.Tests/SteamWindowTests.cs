using System.Globalization;
using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.Steam.Tests;

/// <summary>
/// The editor's Window > Steam > Player against a stand-in for Steam: what Steam has of the player as the game
/// plays, an achievement locked again, and every stat and achievement reset.
/// </summary>
[Collection(SteamLog.Name)]
public sealed class SteamWindowTests : IDisposable
{
    private readonly AchievementDefinition _firstWin = new() { Name = "FirstWin", Id = "ACH_WIN_ONE_GAME" };
    private readonly FakeSteam _fake = new();
    private readonly FakeClock _clock = new();
    private readonly AchievementsSettings _achievements = new();
    private readonly SteamSettings _settings = new()
    {
        AppId = 480,
        Stats =
        [
            new() { Name = "Kills", ApiName = "NumKills", Kind = SteamStatKind.Int },
            new() { Name = "Distance", ApiName = "FeetTraveled", Kind = SteamStatKind.Float },
            new() { Name = "Gone", ApiName = "NumGone", Kind = SteamStatKind.Int },
        ],
        RichPresence = [new() { Name = "AtLevel" }],
    };

    private readonly World _world = World.Create();

    public SteamWindowTests()
    {
        _achievements.Achievements = [_firstWin];
        _fake.Achievements["ACH_WIN_ONE_GAME"] = true;
        _fake.Achievements["ACH_TRAVEL_FAR"] = false;
        _fake.AchievementNames["ACH_WIN_ONE_GAME"] = "Winner";
        _fake.AchievementNames["ACH_TRAVEL_FAR"] = "Interstellar";
        _fake.Ints["NumKills"] = 4;
        _fake.Floats["FeetTraveled"] = 10.5f;
    }

    public void Dispose() => _world.Dispose();

    /// <summary>Where the game isn't playing, or plays without Steam, the window says so and shows nothing else.</summary>
    [Fact]
    public void WithoutSteamTheWindowSaysSo()
    {
        Assert.Equal(["row Not connected to Steam Info"], Drawn());

        _world.Services.Add(Made());
        Assert.Equal(["row Not connected to Steam Info"], Drawn());
    }

    /// <summary>Until Steam has loaded the player's achievements and stats the window says it is loading.</summary>
    [Fact]
    public void UntilSteamHasLoadedTheWindowSaysSo()
    {
        _fake.Loaded = false;
        _world.Services.Add(Connected());

        Assert.Equal(["row Loading the player's achievements and stats Info"], Drawn());
    }

    /// <summary>
    /// A project whose settings list no achievement or stat finds that Steam has loaded them by Steam listing the
    /// app's achievements, which it does only once it has: Steam says it has only for a process's first connection,
    /// and the editor's process connects at each Play.
    /// </summary>
    [Fact]
    public void AProjectListingNothingFindsSteamLoadedByItsAchievements()
    {
        _achievements.Achievements = [];
        _settings.Stats = [];
        _fake.Loaded = false;
        Steam steam = Connected();
        _world.Services.Add(steam);
        Assert.Equal(["row Loading the player's achievements and stats Info"], Drawn());

        _fake.Loaded = true;
        Assert.Equal(
            [
                "heading Achievements",
                "row Winner  ACH_WIN_ONE_GAME##achievement ACH_WIN_ONE_GAME Check",
                "button Lock##ACH_WIN_ONE_GAME",
                "row Interstellar  ACH_TRAVEL_FAR##achievement ACH_TRAVEL_FAR None",
                "separator",
                "button Reset All",
            ],
            Drawn());
    }

    /// <summary>
    /// The window shows each of the app's achievements as Steam lists them, by name and API name, unlocked or not,
    /// with Lock on each unlocked one; each stat of Project Settings > Steam with its value on Steam, or none; and
    /// the player's rich presence as Steam has it.
    /// </summary>
    [Fact]
    public void TheWindowShowsWhatSteamHasOfThePlayer()
    {
        Steam steam = Connected();
        _world.Services.Add(steam);
        steam.ShowPresence(new SteamPresenceKey("AtLevel"), ("level", 3));
        string distance = 10.5.ToString(CultureInfo.CurrentCulture);

        Assert.Equal(
            [
                "heading Achievements",
                "row Winner  ACH_WIN_ONE_GAME##achievement ACH_WIN_ONE_GAME Check",
                "button Lock##ACH_WIN_ONE_GAME",
                "row Interstellar  ACH_TRAVEL_FAR##achievement ACH_TRAVEL_FAR None",
                "heading Stats",
                "row Kills  4##stat NumKills None",
                $"row Distance  {distance}##stat FeetTraveled None",
                "row Gone  none on Steam##stat NumGone Warning",
                "heading Rich Presence",
                "row level  3##presence level None",
                "row steam_display  #AtLevel##presence steam_display None",
                "separator",
                "button Reset All",
            ],
            Drawn());
    }

    /// <summary>
    /// Lock locks the achievement again on Steam, stored at the end of the frame, and the game sees it locked, so
    /// its next unlock is sent again.
    /// </summary>
    [Fact]
    public void LockLocksAnAchievementAgain()
    {
        Steam steam = Connected();
        _world.Services.Add(steam);
        Assert.True(steam.IsUnlocked(_firstWin));

        Drawn("Lock##ACH_WIN_ONE_GAME");
        steam.Step();

        Assert.Equal(["lock ACH_WIN_ONE_GAME", "store"], _fake.Calls);
        Assert.False(_fake.Achievements["ACH_WIN_ONE_GAME"]);
        Assert.False(steam.IsUnlocked(_firstWin));
        steam.Unlock(_firstWin);
        Assert.Equal("unlock ACH_WIN_ONE_GAME", _fake.Calls[^1]);
    }

    /// <summary>Reset All sets back every stat and locks every achievement on Steam, and the game reads them as Steam has them now.</summary>
    [Fact]
    public void ResetAllSetsBackEveryStatAndAchievement()
    {
        Steam steam = Connected();
        _world.Services.Add(steam);
        Assert.Equal(4, steam.Stat(new SteamStatKey("Kills")));
        Assert.True(steam.IsUnlocked(_firstWin));

        Drawn("Reset All");

        Assert.Equal(["reset"], _fake.Calls);
        Assert.Equal(0, steam.Stat(new SteamStatKey("Kills")));
        Assert.False(steam.IsUnlocked(_firstWin));
    }

    /// <summary>A reset Steam refuses is said, and what the game kept of Steam stays.</summary>
    [Fact]
    public void AResetSteamRefusesIsSaid()
    {
        Steam steam = Connected();
        _world.Services.Add(steam);
        _fake.Resets = false;
        Assert.True(steam.StatsLoaded);
        LogReader log = LogReader.FromNow();

        Drawn("Reset All");

        Assert.Equal(["Steam did not reset the player's stats and achievements"], SteamLog.Said(log, LogSeverity.Warning));
        Assert.True(steam.IsUnlocked(_firstWin));
    }

    private List<string> Drawn(string? pressed = null)
    {
        var ui = new Pressing(pressed);
        SteamWindow.Draw(ui, _world);
        return ui.Said;
    }

    private Steam Made() => new(_fake, _settings, _achievements, () => _clock.Now);

    private Steam Connected()
    {
        Steam steam = Made();
        Assert.False(steam.Start(inEditor: true, headless: false, launched: false));
        return steam;
    }

    /// <summary>A window's draw, as a list of what it was asked for, pressing the one button named.</summary>
    private sealed class Pressing(string? pressed) : EditorUi
    {
        public List<string> Said { get; } = [];

        public override bool Fields<T>(ref T state) => Done($"fields {typeof(T).Name}");

        public override bool Number(string label, ref float value) => Done($"number {label}");

        public override bool Number(string label, ref int value) => Done($"number {label}");

        public override bool Toggle(string label, ref bool value) => Done($"toggle {label} {value}");

        public override bool Text(string label, ref string value) => Done($"text {label}");

        public override bool Button(string label)
        {
            Said.Add($"button {label}");
            return label == pressed;
        }

        public override void Command(string label, Action<World> run) => Done($"command {label}");

        public override void Heading(string text) => Done($"heading {text}");

        public override void Label(string text) => Done($"label {text}");

        public override bool Row(string text, EditorIcon icon = EditorIcon.None, ulong pick = 0) => Done($"row {text} {icon}");

        public override void Separator() => Done("separator");

        private bool Done(string what)
        {
            Said.Add(what);
            return false;
        }
    }
}
