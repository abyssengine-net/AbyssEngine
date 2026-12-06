namespace Abyss.Core.Tests;

/// <summary>
/// Numbers, dates and lengths of time as each language writes them, in a string's arguments and from
/// code; the digits a game writes in; and which languages are shown right to left.
/// </summary>
public sealed class LocalizationFormatTests : IDisposable
{
    private const char Nbsp = ' ';
    private const char Nnbsp = ' ';
    private static readonly AssetGuid Hud = new(Guid.Parse("1a2b3c4d5e6f47a8b9c0d1e2f3a4b5c6"));

    private const string HudTable = """
        {
          "abyssStrings": 1,
          "nextId": 5,
          "entries": {
            "Gold": { "id": 1, "text": { "en": "{gold} gold, {price:0.00} each, {done:percent}", "ru": "{gold} золота, {price:0.00} за штуку, {done:percent}" } },
            "Seen": { "id": 2, "text": { "en": "Seen {day:date long} at {day:time}; back in {left}", "ru": "Был {day:date long}; вернётся через {left}" } },
            "Year": { "id": 3, "text": { "en": "Since {year}, {wrong:date}", "ru": "С {year}" } },
            "Last": { "id": 4, "text": { "en": "Last seen {seen:relative}", "ru": "Был в сети {seen:relative}" } }
          }
        }
        """;

    private readonly World _world = World.Create();

    public void Dispose() => _world.Dispose();

    private Localization Localized(NumberDigits digits = NumberDigits.Language, params string[] languages)
    {
        Localization localization = _world.Localization;
        string[] codes = languages.Length == 0 ? ["en", "ru", "ar"] : languages;
        localization.Use(new LocalizationSettings { Enabled = true, Languages = [.. codes], Default = codes[0], Digits = digits });
        localization.UseTables([(Hud, StringTable.Parse(HudTable))]);
        return localization;
    }

    /// <summary>
    /// A number, a date and a length of time given as arguments are each their kind; a text, or a
    /// number given as text, is text; a date in UTC is the player's time.
    /// </summary>
    [Fact]
    public void AnArgumentIsTheKindItIsMadeFrom()
    {
        LocalizedArgument gold = ("gold", 1234);
        LocalizedArgument price = ("price", 9.5);
        LocalizedArgument exact = ("exact", 1.50m);
        LocalizedArgument year = ("year", "2026");
        LocalizedArgument left = ("left", TimeSpan.FromSeconds(7530.5));
        var local = new DateTime(2026, 12, 31, 15, 45, 30, DateTimeKind.Local);
        LocalizedArgument day = ("day", local);
        LocalizedArgument utc = ("day", local.ToUniversalTime());
        LocalizedArgument moment = ("day", new DateTimeOffset(local));

        Assert.Equal((ArgumentKind.Number, "1234"), (gold.Kind, gold.Value));
        Assert.Equal((ArgumentKind.Number, "9.5"), (price.Kind, price.Value));
        Assert.Equal("1.50", exact.Value);
        Assert.Equal((ArgumentKind.Text, "2026"), (year.Kind, year.Value));
        Assert.Equal((ArgumentKind.Duration, "7530.5"), (left.Kind, left.Value));
        Assert.Equal((ArgumentKind.Date, "2026-12-31T15:45:30"), (day.Kind, day.Value));
        Assert.Equal(day.Value, utc.Value);
        Assert.Equal(day.Value, moment.Value);
        Assert.Equal(ArgumentKind.Text, new LocalizedArgument("name", "Ada").Kind);
        LocalizedArgument fraction = ("price", 0.1f);
        Assert.Equal("0.1", fraction.Value);

        // A value alone is the same kind, as a string the build writes takes it.
        LocalizedValue[] values = [1234, 9.5, 1.50m, "2026", TimeSpan.FromSeconds(7530.5), local.ToUniversalTime(), 0.1f];
        Assert.Equal(
            [(ArgumentKind.Number, "1234"), (ArgumentKind.Number, "9.5"), (ArgumentKind.Number, "1.50"), (ArgumentKind.Text, "2026"), (ArgumentKind.Duration, "7530.5"), (ArgumentKind.Date, "2026-12-31T15:45:30"), (ArgumentKind.Number, "0.1")],
            values.Select(value => (value.Kind, value.ToString())));
        var named = new LocalizedArgument("gold", 1234);
        Assert.Equal(("gold", ArgumentKind.Number, "1234"), (named.Name, named.Kind, named.Value));
        string? none = null;
        Assert.Throws<ArgumentNullException>(() => (LocalizedValue)none!);
    }

    /// <summary>
    /// A string with its arguments, as the build writes one, is filled in as the same key and arguments
    /// are; it holds as many arguments as a method of the build's takes, and refuses more.
    /// </summary>
    [Fact]
    public void AStringWithItsArgumentsIsFilledInAsItsKeyIs()
    {
        Localization localization = Localized();
        StringKey gold = new(Hud, 1, "Hud.Gold");
        var text = new LocalizedText(gold, new("gold", 1234567), new("price", 9.5f), new("done", 0.45));

        Assert.Equal((gold, 3, "Hud.Gold"), (text.Key, text.Arguments.Length, text.ToString()));
        Assert.Equal("1,234,567 gold, 9.50 each, 45%", localization.Text(text));
        Assert.Equal(localization.Format(gold, ("gold", 1234567), ("price", 9.5f), ("done", 0.45)), localization.Text(text));
        Assert.Equal("{gold} gold, {price:0.00} each, {done:percent}", localization.Text(new LocalizedText(gold)));

        LocalizedArgument[] most = [.. Enumerable.Range(0, LocalizedText.MostArguments).Select(at => new LocalizedArgument($"a{at}", at))];
        Assert.Equal(LocalizedText.MostArguments, new LocalizedText(gold, most).Arguments.Length);
        Assert.Throws<ArgumentException>(() => new LocalizedText(gold, [.. most, ("one more", 1)]));
    }

    /// <summary>
    /// Filled in every frame, as a HUD's code fills a label in with nothing kept of its own, a string
    /// makes nothing while what it says stays the same - the one written last is given again - and so
    /// does every value written from code; a new value is written at once, and so is every string as
    /// the language changes.
    /// </summary>
    [Fact]
    public void FillingAStringInEveryFrameMakesNothing()
    {
        Localization localization = Localized();
        StringKey gold = new(Hud, 1, "Hud.Gold");
        StringKey seen = new(Hud, 2, "Hud.Seen");
        var day = new DateTime(2026, 12, 31, 15, 45, 30, DateTimeKind.Local);
        TimeSpan left = TimeSpan.FromSeconds(4321);

        void EveryFrame()
        {
            localization.Format(gold, ("gold", 1234567), ("price", 9.5f), ("done", 0.45));
            localization.Text(new LocalizedText(gold, new("gold", 7654321), new("price", 9.5f), new("done", 0.45)));
            localization.Format(seen, ("day", day), ("left", TimeSpan.FromSeconds(75)));
            localization.Text(gold);
            localization.FormatNumber(1234567.5, "0.00");
            localization.FormatDuration(left, DurationStyle.Timer);
            localization.FormatDate(day, DateLength.Full);
            localization.FormatTime(day, seconds: true);
        }

        EveryFrame();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 50; frame++)
        {
            EveryFrame();
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal("1:12:01", localization.FormatDuration(left, DurationStyle.Timer));
        Assert.Equal("1:12:02", localization.FormatDuration(left + TimeSpan.FromSeconds(1), DurationStyle.Timer));
        Assert.Equal("1,234,568 gold, 9.50 each, 45%", localization.Format(gold, ("gold", 1234568), ("price", 9.5f), ("done", 0.45)));

        localization.Preview(Language.Of("ru"));
        Assert.Equal($"1{Nbsp}234{Nbsp}568 золота, 9,50 за штуку, 45{Nbsp}%", localization.Format(gold, ("gold", 1234568), ("price", 9.5f), ("done", 0.45)));
        Assert.Equal("1 234 567,50", localization.FormatNumber(1234567.5, "0.00").Replace(Nbsp, ' '));
    }

    /// <summary>
    /// A string writes each argument as the language it was found in writes its kind, in the style
    /// its place asks for; a number given as text as it is; a style its kind has not as written.
    /// </summary>
    [Fact]
    public void AStringWritesItsArgumentsAsItsLanguageDoes()
    {
        Localization localization = Localized();
        StringKey gold = new(Hud, 1, "Hud.Gold");
        StringKey seen = new(Hud, 2, "Hud.Seen");
        StringKey since = new(Hud, 3, "Hud.Year");
        var day = new DateTime(2026, 12, 31, 15, 45, 30, DateTimeKind.Local);

        Assert.Equal("1,234,567.5 gold, 9.50 each, 45%", localization.Format(gold, ("gold", 1234567.5), ("price", 9.5), ("done", 0.45)));
        Assert.Equal($"Seen December 31, 2026 at 3:45{Nnbsp}PM; back in 2 hr, 5 min", localization.Format(seen, ("day", day), ("left", TimeSpan.FromSeconds(7530))));
        Assert.Equal("Since 2026, {wrong:date}", localization.Format(since, ("year", "2026"), ("wrong", 5)));

        localization.Preview(Language.Of("ru"));
        Assert.Equal($"1{Nbsp}234{Nbsp}567,5 золота, 9,50 за штуку, 45{Nbsp}%", localization.Format(gold, ("gold", 1234567.5), ("price", 9.5), ("done", 0.45)));
        Assert.Equal($"Был 31 декабря 2026{Nnbsp}г.; вернётся через 2 ч 5 мин", localization.Format(seen, ("day", day), ("left", TimeSpan.FromSeconds(7530))));

        // Arabic has none of these strings: found in English, written as English writes them.
        localization.Preview(Language.Of("ar"));
        Assert.Equal("1,234 gold, 9.50 each, 45%", localization.Format(gold, ("gold", 1234), ("price", 9.5), ("done", 0.45)));
    }

    /// <summary>
    /// Code writes a number, a date, a time and a length of time as the language in use does; a style
    /// a number has not is refused.
    /// </summary>
    [Fact]
    public void CodeWritesAValueAsTheLanguageInUseDoes()
    {
        Localization localization = Localized();
        localization.Preview(Language.Of("ru"));
        var day = new DateTime(2026, 12, 31, 15, 45, 30, DateTimeKind.Local);

        Assert.Equal($"1{Nbsp}234,5", localization.FormatNumber(1234.5));
        Assert.Equal($"1{Nbsp}234", localization.FormatNumber(1234L));
        Assert.Equal("1,50", localization.FormatNumber(1.50m));
        Assert.Equal($"1,2{Nbsp}млн", localization.FormatNumber(1234567, "compact"));
        Assert.Equal("31.12.2026", localization.FormatDate(day, DateLength.Short));
        Assert.Equal($"31 дек. 2026{Nnbsp}г.", localization.FormatDate(day));
        Assert.Equal("15:45", localization.FormatTime(day));
        Assert.Equal("15:45:30", localization.FormatTime(day, seconds: true));
        Assert.Equal("2 ч 5 мин", localization.FormatDuration(TimeSpan.FromSeconds(7530)));
        Assert.Equal("2:05:30", localization.FormatDuration(TimeSpan.FromSeconds(7530), DurationStyle.Timer));
        Assert.Throws<ArgumentException>(() => localization.FormatNumber(1, "currency"));
    }

    /// <summary>
    /// A relative time, from code and in a string, is in the unit that fits, before now or after, with
    /// the word the language has for the last, this or the next; and from a moment, measured from now.
    /// </summary>
    [Fact]
    public void ARelativeTimeIsWrittenInTheUnitThatFits()
    {
        Localization localization = Localized();
        Assert.Equal("5 minutes ago", localization.FormatRelative(TimeSpan.FromMinutes(-5)));
        Assert.Equal("in 3 hours", localization.FormatRelative(TimeSpan.FromHours(3)));
        Assert.Equal("yesterday", localization.FormatRelative(TimeSpan.FromDays(-1)));
        Assert.Equal("5 min. ago", localization.FormatRelative(TimeSpan.FromMinutes(-5), RelativeStyle.Short));
        Assert.Equal("2 days ago", localization.FormatRelative(DateTime.Now.AddDays(-2)));
        Assert.Equal("3 hours ago", localization.FormatRelative(DateTime.UtcNow.AddHours(-3)));

        StringKey last = new(Hud, 4, "Hud.Last");
        Assert.Equal("Last seen 5 minutes ago", localization.Format(last, ("seen", TimeSpan.FromMinutes(-5))));
        localization.Preview(Language.Of("ru"));
        Assert.Equal("Был в сети 5 минут назад", localization.Format(last, ("seen", TimeSpan.FromMinutes(-5))));
        Assert.Equal("вчера", localization.FormatRelative(TimeSpan.FromDays(-1)));
    }

    /// <summary>
    /// A game writes its numbers in each language's digits, Latin ones, or each language's own, as its
    /// settings say; the settings keep their digits only where they are not the language's.
    /// </summary>
    [Fact]
    public void TheDigitsAreTheGames()
    {
        Localization localization = Localized(NumberDigits.Language, "en", "ar", "bn");
        localization.Preview(Language.Of("ar"));
        Assert.Equal("1,234.5", localization.FormatNumber(1234.5));
        localization.Preview(Language.Of("bn"));
        Assert.Equal("১,২৩৪.৫", localization.FormatNumber(1234.5));

        localization = Localized(NumberDigits.Native, "en", "ar", "bn");
        localization.Preview(Language.Of("ar"));
        Assert.Equal("١٬٢٣٤٫٥", localization.FormatNumber(1234.5));

        localization = Localized(NumberDigits.Latin, "en", "ar", "bn");
        localization.Preview(Language.Of("bn"));
        Assert.Equal("1,234.5", localization.FormatNumber(1234.5));

        var settings = new LocalizationSettings { Enabled = true, Languages = ["en"], Default = "en" };
        Assert.DoesNotContain("digits", settings.ToJson(), StringComparison.Ordinal);
        settings.Digits = NumberDigits.Native;
        Assert.Contains("\"digits\": \"native\"", settings.ToJson(), StringComparison.Ordinal);
        Assert.Equal(NumberDigits.Native, LocalizationSettings.Parse(settings.ToJson()).Digits);
        settings.Digits = NumberDigits.Latin;
        Assert.Equal(NumberDigits.Latin, LocalizationSettings.Parse(settings.ToJson()).Digits);
        Assert.Throws<FormatException>(() => LocalizationSettings.Parse(settings.ToJson().Replace("\"latin\"", "\"roman\"", StringComparison.Ordinal)));
    }

    /// <summary>Arabic and Hebrew are written right to left and a game shown in one is; Pseudo RTL shows any language so.</summary>
    [Fact]
    public void AGameInArabicIsShownRightToLeft()
    {
        Assert.True(Language.Of("ar").RightToLeft);
        Assert.True(Language.Of("he").RightToLeft);
        Assert.False(Language.Of("en").RightToLeft);
        Assert.False(_world.Localization.RightToLeft, "not localized");

        Localization localization = Localized();
        Assert.False(localization.RightToLeft);
        localization.Preview(Language.Of("ar"));
        Assert.True(localization.RightToLeft);
        localization.Preview(Language.Of("en"));
        localization.PseudoRightToLeft = true;
        Assert.True(localization.RightToLeft && localization.PseudoRightToLeft);
        localization.PseudoRightToLeft = false;
        Assert.False(localization.RightToLeft);
    }
}
