using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.Steam.Tests;

/// <summary>
/// Steam's floating keyboard against a stand-in for Steam: shown for the field being typed into each time a keyboard is
/// asked for in Big Picture, left as it is for a press on the field it is shown for, shown again once it closed, and
/// taken away as focus leaves; nothing outside Big Picture, with Show Keyboard off, or without Steam.
/// </summary>
[Collection(SteamLog.Name)]
public sealed class SteamKeyboardTests
{
    private const ulong Name = 11;
    private const ulong Mail = 12;

    private readonly FakeSteam _fake = new();
    private readonly SteamSettings _settings = new() { AppId = 480 };

    /// <summary>
    /// Focus come to a field shows the keyboard of its keys where it is drawn; the frames it keeps focus show nothing
    /// more; focus gone takes it away, once.
    /// </summary>
    [Fact]
    public void ItComesUpForTheFieldAndGoesAsFocusLeaves()
    {
        Steam steam = Connected();

        steam.Type(() => new SteamTyping(Mail, UiKeys.Email, 1, 40, 300, 400, 48));
        steam.Type(() => new SteamTyping(Mail, UiKeys.Email, 1, 40, 300, 400, 48));
        Assert.Equal(["keyboard 2 40 300 400 48"], _fake.Calls);

        steam.Type(() => null);
        steam.Type(() => null);
        Assert.Equal(["keyboard 2 40 300 400 48", "dismiss keyboard"], _fake.Calls);
    }

    /// <summary>
    /// A press on the field it is shown for, which places the caret, leaves it as it is; once Steam says it closed, the
    /// next press shows it again. Focus moved to another field shows that one's.
    /// </summary>
    [Fact]
    public void APressShowsItAgainOnceItClosed()
    {
        Steam steam = Connected();
        steam.Type(() => new SteamTyping(Name, UiKeys.Text, 1, 0, 0, 200, 30));
        _fake.Calls.Clear();

        steam.Type(() => new SteamTyping(Name, UiKeys.Text, 2, 0, 0, 200, 30));
        Assert.Empty(_fake.Calls);

        _fake.Posted.Enqueue(new SteamEvent.KeyboardClosed());
        steam.Step();
        steam.Type(() => new SteamTyping(Name, UiKeys.Text, 2, 0, 0, 200, 30));
        Assert.Empty(_fake.Calls);
        steam.Type(() => new SteamTyping(Name, UiKeys.Text, 3, 0, 0, 200, 30));
        Assert.Equal(["keyboard 0 0 0 200 30"], _fake.Calls);

        steam.Type(() => new SteamTyping(Mail, UiKeys.Email, 4, 0, 40, 200, 30));
        Assert.Equal(["keyboard 0 0 0 200 30", "keyboard 2 0 40 200 30"], _fake.Calls);
    }

    /// <summary>
    /// Outside Big Picture nothing is shown, Steam asked once for each ask rather than every frame; a field the player
    /// leaves and comes back to is asked for again.
    /// </summary>
    [Fact]
    public void ItComesUpOnlyInBigPicture()
    {
        Steam steam = Connected();
        _fake.InBigPicture = false;

        steam.Type(() => new SteamTyping(Name, UiKeys.Text, 1, 0, 0, 200, 30));
        steam.Type(() => new SteamTyping(Name, UiKeys.Text, 1, 0, 0, 200, 30));
        steam.Type(() => null);
        Assert.Empty(_fake.Calls);
        Assert.Equal(1, _fake.BigPictureAsked);

        _fake.InBigPicture = true;
        steam.Type(() => new SteamTyping(Name, UiKeys.Text, 2, 0, 0, 200, 30));
        Assert.Equal(["keyboard 0 0 0 200 30"], _fake.Calls);
    }

    /// <summary>With Show Keyboard off, or without Steam, the field being typed into is not even read.</summary>
    [Fact]
    public void ShowKeyboardOffReadsNothing()
    {
        int read = 0;
        SteamTyping? Typing()
        {
            read++;
            return new SteamTyping(Name, UiKeys.Text, 1, 0, 0, 200, 30);
        }

        Made().Type(Typing);
        _settings.ShowKeyboard = false;
        Connected().Type(Typing);

        Assert.Equal(0, read);
        Assert.Empty(_fake.Calls);
    }

    /// <summary>A keyboard Steam does not show is said once, a warning, however often it is asked for.</summary>
    [Fact]
    public void AKeyboardSteamDoesNotShowIsSaidOnce()
    {
        Steam steam = Connected();
        _fake.ShowsKeyboard = false;
        LogReader log = LogReader.FromNow();

        steam.Type(() => new SteamTyping(Name, UiKeys.Text, 1, 0, 0, 200, 30));
        steam.Type(() => new SteamTyping(Name, UiKeys.Text, 2, 0, 0, 200, 30));

        Assert.Equal(["Steam did not show its keyboard for the text field typed into"], SteamLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>The game stopping takes a keyboard it showed away; one it did not show is left alone.</summary>
    [Fact]
    public void StoppingTakesItAway()
    {
        Steam steam = Connected();
        steam.Type(() => new SteamTyping(Name, UiKeys.Text, 1, 0, 0, 200, 30));
        steam.Stop();
        Assert.Equal(["keyboard 0 0 0 200 30", "dismiss keyboard"], _fake.Calls);

        _fake.Calls.Clear();
        Connected().Stop();
        Assert.DoesNotContain("dismiss keyboard", _fake.Calls);
    }

    /// <summary>
    /// An email field gets Steam's email keys, a field of digits alone its digits, and the rest letters, which have
    /// the minus, separator and marks a pad of digits may not.
    /// </summary>
    [Theory]
    [InlineData(UiKeys.Text, SteamKeyboardMode.SingleLine)]
    [InlineData(UiKeys.Email, SteamKeyboardMode.Email)]
    [InlineData(UiKeys.Digits, SteamKeyboardMode.Numeric)]
    [InlineData(UiKeys.Pin, SteamKeyboardMode.Numeric)]
    [InlineData(UiKeys.Decimal, SteamKeyboardMode.SingleLine)]
    [InlineData(UiKeys.Signed, SteamKeyboardMode.SingleLine)]
    [InlineData(UiKeys.Phone, SteamKeyboardMode.SingleLine)]
    [InlineData(UiKeys.Url, SteamKeyboardMode.SingleLine)]
    [InlineData(UiKeys.Password, SteamKeyboardMode.SingleLine)]
    public void EachFieldGetsTheKeysItTakes(UiKeys keys, int mode) =>
        Assert.Equal(mode, new SteamTyping(Name, keys, 1, 0, 0, 1, 1).Mode);

    /// <summary>Steam's word that its keyboard closed is read from its callback, a struct with no fields; no field typed into is none to Steam.</summary>
    [Fact]
    public void SteamsWordThatItClosedIsRead()
    {
        Assert.IsType<SteamEvent.KeyboardClosed>(SteamEvents.Read(SteamEvents.KeyboardDismissed, [0], SteamLayout.Here));
        Assert.Null(SteamTyping.Of(null));
    }

    private Steam Made() => new(_fake, _settings, new AchievementsSettings(), () => TimeSpan.Zero);

    private Steam Connected()
    {
        Steam steam = Made();
        Assert.False(steam.Start(inEditor: true, headless: false, launched: false));
        return steam;
    }
}
