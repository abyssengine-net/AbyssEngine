namespace Abyss.Steam;

/// <summary>
/// Steam's names of the languages a player plays a game in (its API language codes,
/// https://partner.steamgames.com/doc/store/localization/languages), written as BCP 47 writes them and as
/// the engine's own list of languages names each: <c>schinese</c> is <c>zh-Hans</c>, <c>brazilian</c> is <c>pt-BR</c>.
/// </summary>
internal static class SteamLanguages
{
    private static readonly Dictionary<string, string> Codes = new(StringComparer.Ordinal)
    {
        ["arabic"] = "ar",
        ["brazilian"] = "pt-BR",
        ["bulgarian"] = "bg",
        ["czech"] = "cs",
        ["danish"] = "da",
        ["dutch"] = "nl",
        ["english"] = "en",
        ["finnish"] = "fi",
        ["french"] = "fr",
        ["german"] = "de",
        ["greek"] = "el",
        ["hungarian"] = "hu",
        ["indonesian"] = "id",
        ["italian"] = "it",
        ["japanese"] = "ja",
        ["koreana"] = "ko",
        ["latam"] = "es-419",
        ["malay"] = "ms",

        // Steam's Norwegian is Bokmal, which the engine names by its own code, as BCP 47 prefers.
        ["norwegian"] = "nb",
        ["polish"] = "pl",
        ["portuguese"] = "pt-PT",
        ["romanian"] = "ro",
        ["russian"] = "ru",
        ["schinese"] = "zh-Hans",

        // Steam's Spanish is Spain's, which the engine names "es", its Latin America's being "es-419".
        ["spanish"] = "es",
        ["swedish"] = "sv",
        ["tchinese"] = "zh-Hant",
        ["thai"] = "th",
        ["turkish"] = "tr",
        ["ukrainian"] = "uk",
        ["vietnamese"] = "vi",
    };

    /// <summary>Steam's language <paramref name="steam"/> as BCP 47 writes it; null for a name Steam does not use.</summary>
    public static string? Bcp47(string steam) => Codes.TryGetValue(steam, out string? code) ? code : null;
}
