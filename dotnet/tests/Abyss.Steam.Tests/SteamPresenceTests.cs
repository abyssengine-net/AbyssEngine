using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.Steam.Tests;

/// <summary>
/// Rich presence against a stand-in for Steam: a presence's token and values sent once, what changed sent
/// alone, a value no longer given taken away, all of it cleared, and what Steam would not take refused.
/// </summary>
[Collection(SteamLog.Name)]
public sealed class SteamPresenceTests
{
    private static readonly SteamPresenceKey AtLevel = new("AtLevel");
    private static readonly SteamPresenceKey InMenu = new("InMenu");
    private static readonly SteamPresenceKey Gone = new("Gone");

    private readonly FakeSteam _fake = new();
    private readonly SteamSettings _settings = new()
    {
        AppId = 480,
        RichPresence = [new() { Name = "AtLevel" }, new() { Name = "InMenu", Token = "#Status_Menu" }],
    };

    /// <summary>
    /// A presence sends its values, then its token as what the friends list shows, its own unless the list gives
    /// one; a number is written as C# writes it with no culture's.
    /// </summary>
    [Fact]
    public void APresenceShowsItsTokenWithItsValues()
    {
        Steam steam = Connected();

        steam.ShowPresence(AtLevel, ("level", 12345), ("difficulty", "Hard"));

        Assert.Equal(["presence level 12345", "presence difficulty Hard", "presence steam_display #AtLevel"], _fake.Calls);
        Assert.Equal(
            [new("level", "12345"), new("difficulty", "Hard"), new("steam_display", "#AtLevel")],
            _fake.Presence);
    }

    /// <summary>
    /// The same presence again, its values in any order, sends nothing, so it can be shown every frame; a value
    /// changed is sent alone, and a presence that leaves a value out takes it away before its token is sent.
    /// </summary>
    [Fact]
    public void OnlyWhatChangedIsSent()
    {
        Steam steam = Connected();
        steam.ShowPresence(AtLevel, ("level", 3), ("difficulty", "Hard"));
        _fake.Calls.Clear();

        steam.ShowPresence(AtLevel, ("level", 3), ("difficulty", "Hard"));
        steam.ShowPresence(AtLevel, ("difficulty", "Hard"), ("level", 3));
        Assert.Empty(_fake.Calls);

        steam.ShowPresence(AtLevel, ("level", 4), ("difficulty", "Hard"));
        Assert.Equal(["presence level 4"], _fake.Calls);
        _fake.Calls.Clear();

        steam.ShowPresence(InMenu, ("level", 4));
        Assert.Equal(["presence difficulty ", "presence steam_display #Status_Menu"], _fake.Calls);
        Assert.Equal([new("level", "4"), new("steam_display", "#Status_Menu")], _fake.Presence);
    }

    /// <summary>Clearing takes all of it away once; the presence shown after it is sent whole.</summary>
    [Fact]
    public void ClearingTakesItAllAway()
    {
        Steam steam = Connected();
        steam.ShowPresence(AtLevel, ("level", 3));
        _fake.Calls.Clear();

        steam.ClearPresence();
        steam.ClearPresence();
        Assert.Equal(["clear presence"], _fake.Calls);
        Assert.Empty(_fake.Presence);

        steam.ShowPresence(AtLevel, ("level", 3));
        Assert.Equal(["clear presence", "presence level 3", "presence steam_display #AtLevel"], _fake.Calls);
    }

    /// <summary>Stop takes the presence away before letting go of Steam: in the editor the process outlives Play.</summary>
    [Fact]
    public void StopTakesThePresenceAway()
    {
        Steam steam = Connected();
        steam.ShowPresence(AtLevel, ("level", 3));
        _fake.Calls.Clear();

        steam.Stop();

        Assert.Equal(["clear presence"], _fake.Calls);
        Assert.Equal(1, _fake.Disconnects);
    }

    /// <summary>
    /// A presence Project Settings doesn't list, or values Steam wouldn't take - a name given twice in any case,
    /// Steam's own steam_display, none, a name or value longer than Steam takes, more than it keeps - is said
    /// once, and nothing is sent.
    /// </summary>
    [Theory]
    [InlineData("gone", "SteamPresence.Gone is not in Project Settings > Steam")]
    [InlineData("twice", "SteamPresence.AtLevel was not shown: Level is given twice")]
    [InlineData("display", "SteamPresence.AtLevel was not shown: steam_display is the text's own, which the presence names")]
    [InlineData("unnamed", "SteamPresence.AtLevel was not shown: a value has no name")]
    [InlineData("long name", "SteamPresence.AtLevel was not shown: the name NNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNN is longer than the 63 bytes Steam takes")]
    [InlineData("long value", "SteamPresence.AtLevel was not shown: level is longer than the 255 bytes Steam takes")]
    [InlineData("many", "SteamPresence.AtLevel was not shown: Steam keeps 30 values at most, the text's own among them, and it was given 30")]
    public void WhatSteamWouldNotTakeIsSaidOnce(string what, string said)
    {
        Steam steam = Connected();
        LogReader log = LogReader.FromNow();

        for (int time = 0; time < 2; time++)
        {
            switch (what)
            {
                case "gone":
                    steam.ShowPresence(Gone);
                    break;
                case "twice":
                    steam.ShowPresence(AtLevel, ("level", 3), ("Level", 4));
                    break;
                case "display":
                    steam.ShowPresence(AtLevel, ("Steam_Display", "#Other"));
                    break;
                case "unnamed":
                    steam.ShowPresence(AtLevel, (string.Empty, 3));
                    break;
                case "long name":
                    steam.ShowPresence(AtLevel, (new string('N', 64), 3));
                    break;
                case "long value":
                    steam.ShowPresence(AtLevel, ("level", new string('V', 256)));
                    break;
                case "many":
                    steam.ShowPresence(AtLevel, [.. Enumerable.Range(0, 30).Select(at => new SteamPresenceValue($"value{at}", at))]);
                    break;
            }
        }

        Assert.Empty(_fake.Calls);
        Assert.Equal([said], SteamLog.Said(log, LogSeverity.Error));
    }

    /// <summary>The most Steam keeps, 29 values and the text, is sent; so are a name and a value at their longest.</summary>
    [Fact]
    public void TheMostSteamTakesIsSent()
    {
        Steam steam = Connected();

        steam.ShowPresence(AtLevel, [.. Enumerable.Range(0, 28).Select(at => new SteamPresenceValue($"value{at}", at)), new(new string('N', 63), new string('V', 255))]);

        Assert.Equal(30, _fake.Presence.Count);
    }

    /// <summary>A key Steam does not take is said once.</summary>
    [Fact]
    public void AKeySteamDoesNotTakeIsSaid()
    {
        Steam steam = Connected();
        _fake.TakesPresence = false;
        LogReader log = LogReader.FromNow();

        steam.ShowPresence(AtLevel, ("level", 3));
        steam.ShowPresence(AtLevel, ("level", 4));

        Assert.Equal(
            ["Steam did not take the rich presence level", "Steam did not take the rich presence steam_display"],
            SteamLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>Where the game plays without Steam, showing and clearing a presence does nothing.</summary>
    [Fact]
    public void WithoutSteamNothingIsShown()
    {
        _settings.AppId = 0;
        Steam steam = Made();
        Assert.False(steam.Start(inEditor: true, headless: false, launched: false));

        steam.ShowPresence(AtLevel, ("level", 3));
        steam.ClearPresence();

        Assert.Empty(_fake.Calls);
    }

    /// <summary>Two values are alike by name and what they show, a number and the same text apart.</summary>
    [Fact]
    public void ValuesAreAlikeByNameAndWhatTheyShow()
    {
        Assert.Equal(new SteamPresenceValue("level", 3), ("level", 3));
        Assert.Equal(new SteamPresenceValue("level", "3"), ("level", "3"));
        Assert.NotEqual(new SteamPresenceValue("level", 3), ("level", "3"));
        Assert.NotEqual(new SteamPresenceValue("level", 3), ("Level", 3));
        Assert.Equal("3", new SteamPresenceValue("level", 3).Text);
        Assert.Equal("level=-1234567890123", new SteamPresenceValue("level", -1234567890123L).ToString());
    }

    private Steam Made() => new(_fake, _settings, new AchievementsSettings(), () => TimeSpan.Zero);

    private Steam Connected()
    {
        Steam steam = Made();
        Assert.False(steam.Start(inEditor: true, headless: false, launched: false));
        Assert.True(steam.Connected);
        return steam;
    }
}
