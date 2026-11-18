//! The languages the engine knows by name: each one's BCP 47 code, its name in English and its name
//! in itself, which a game's language menu shows. A game can name any other code too; one this list
//! does not know is shown by its code.

/// A language the engine knows by name.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Known {
    /// Its code, as BCP 47 writes it: `ru`, `pt-BR`, `zh-Hans`, `es-419`.
    pub code: &'static str,
    /// Its name in English.
    pub english: &'static str,
    /// Its name in itself.
    pub native: &'static str,
}

const fn known(code: &'static str, english: &'static str, native: &'static str) -> Known {
    Known { code, english, native }
}

/// Every language the engine knows by name, by its English name.
pub static KNOWN: &[Known] = &[
    known("af", "Afrikaans", "Afrikaans"),
    known("sq", "Albanian", "Shqip"),
    known("am", "Amharic", "አማርኛ"),
    known("ar", "Arabic", "العربية"),
    known("hy", "Armenian", "Հայերեն"),
    known("az", "Azerbaijani", "Azərbaycan"),
    known("eu", "Basque", "Euskara"),
    known("be", "Belarusian", "Беларуская"),
    known("bn", "Bengali", "বাংলা"),
    known("bs", "Bosnian", "Bosanski"),
    known("bg", "Bulgarian", "Български"),
    known("my", "Burmese", "မြန်မာ"),
    known("ca", "Catalan", "Català"),
    known("zh-Hans", "Chinese (Simplified)", "简体中文"),
    known("zh-Hant", "Chinese (Traditional)", "繁體中文"),
    known("hr", "Croatian", "Hrvatski"),
    known("cs", "Czech", "Čeština"),
    known("da", "Danish", "Dansk"),
    known("nl", "Dutch", "Nederlands"),
    known("en", "English", "English"),
    known("en-GB", "English (United Kingdom)", "English (United Kingdom)"),
    known("en-US", "English (United States)", "English (United States)"),
    known("eo", "Esperanto", "Esperanto"),
    known("et", "Estonian", "Eesti"),
    known("fil", "Filipino", "Filipino"),
    known("fi", "Finnish", "Suomi"),
    known("fr", "French", "Français"),
    known("fr-CA", "French (Canada)", "Français (Canada)"),
    known("gl", "Galician", "Galego"),
    known("ka", "Georgian", "ქართული"),
    known("de", "German", "Deutsch"),
    known("el", "Greek", "Ελληνικά"),
    known("gu", "Gujarati", "ગુજરાતી"),
    known("he", "Hebrew", "עברית"),
    known("hi", "Hindi", "हिन्दी"),
    known("hu", "Hungarian", "Magyar"),
    known("is", "Icelandic", "Íslenska"),
    known("id", "Indonesian", "Bahasa Indonesia"),
    known("ga", "Irish", "Gaeilge"),
    known("it", "Italian", "Italiano"),
    known("ja", "Japanese", "日本語"),
    known("kn", "Kannada", "ಕನ್ನಡ"),
    known("kk", "Kazakh", "Қазақ тілі"),
    known("km", "Khmer", "ខ្មែរ"),
    known("ko", "Korean", "한국어"),
    known("ky", "Kyrgyz", "Кыргызча"),
    known("lo", "Lao", "ລາວ"),
    known("lv", "Latvian", "Latviešu"),
    known("lt", "Lithuanian", "Lietuvių"),
    known("lb", "Luxembourgish", "Lëtzebuergesch"),
    known("mk", "Macedonian", "Македонски"),
    known("ms", "Malay", "Bahasa Melayu"),
    known("ml", "Malayalam", "മലയാളം"),
    known("mt", "Maltese", "Malti"),
    known("mr", "Marathi", "मराठी"),
    known("mn", "Mongolian", "Монгол"),
    known("ne", "Nepali", "नेपाली"),
    known("nb", "Norwegian (Bokmål)", "Norsk bokmål"),
    known("nn", "Norwegian (Nynorsk)", "Norsk nynorsk"),
    known("fa", "Persian", "فارسی"),
    known("pl", "Polish", "Polski"),
    known("pt-BR", "Portuguese (Brazil)", "Português (Brasil)"),
    known("pt-PT", "Portuguese (Portugal)", "Português (Portugal)"),
    known("pa", "Punjabi", "ਪੰਜਾਬੀ"),
    known("ro", "Romanian", "Română"),
    known("ru", "Russian", "Русский"),
    known("sr", "Serbian", "Српски"),
    known("si", "Sinhala", "සිංහල"),
    known("sk", "Slovak", "Slovenčina"),
    known("sl", "Slovenian", "Slovenščina"),
    known("es-419", "Spanish (Latin America)", "Español (Latinoamérica)"),
    known("es", "Spanish (Spain)", "Español (España)"),
    known("sw", "Swahili", "Kiswahili"),
    known("sv", "Swedish", "Svenska"),
    known("tg", "Tajik", "Тоҷикӣ"),
    known("ta", "Tamil", "தமிழ்"),
    known("te", "Telugu", "తెలుగు"),
    known("th", "Thai", "ไทย"),
    known("tr", "Turkish", "Türkçe"),
    known("uk", "Ukrainian", "Українська"),
    known("ur", "Urdu", "اردو"),
    known("uz", "Uzbek", "Oʻzbekcha"),
    known("vi", "Vietnamese", "Tiếng Việt"),
    known("cy", "Welsh", "Cymraeg"),
    known("zu", "Zulu", "isiZulu"),
];

/// The language the engine knows by this code, whatever its letters' case.
pub fn known_as(code: &str) -> Option<&'static Known> {
    KNOWN.iter().find(|known| known.code.eq_ignore_ascii_case(code))
}

/// A code as BCP 47 writes it, from one written as a system or a person may: `pt_br` and `PT-BR`
/// become `pt-BR`, `zh-hans` becomes `zh-Hans`; a language in lowercase, a four-letter script with
/// its first letter up, a region in capitals or as its three digits. None for what no code is: an
/// empty part, or a part not of letters and digits.
pub fn canonical(code: &str) -> Option<String> {
    let mut parts = Vec::new();
    for (index, part) in code.trim().split(['-', '_']).enumerate() {
        if part.is_empty()
            || part.len() > 8
            || !part.bytes().all(|byte| byte.is_ascii_alphanumeric())
        {
            return None;
        }
        let written = if index == 0 {
            if !(2..=3).contains(&part.len())
                || !part.bytes().all(|byte| byte.is_ascii_alphabetic())
            {
                return None;
            }
            part.to_ascii_lowercase()
        } else if part.len() == 4 && part.bytes().all(|byte| byte.is_ascii_alphabetic()) {
            let mut script = part.to_ascii_lowercase();
            script[..1].make_ascii_uppercase();
            script
        } else if part.len() == 2 && part.bytes().all(|byte| byte.is_ascii_alphabetic()) {
            part.to_ascii_uppercase()
        } else {
            part.to_ascii_lowercase()
        };
        parts.push(written);
    }
    Some(parts.join("-"))
}

/// The language of `languages` a wanted code is best given: the same code, else one of the same
/// language (a system's `pt-PT` given a game's `pt-BR`, `zh-Hans-CN` given `zh-Hans`), the longest
/// match of its parts first. None where none is of the same language.
pub fn best_match<'a>(wanted: &str, languages: &'a [String]) -> Option<&'a str> {
    let wanted = canonical(wanted)?;
    let parts: Vec<&str> = wanted.split('-').collect();
    let shared = |code: &str| {
        code.split('-')
            .zip(&parts)
            .take_while(|(theirs, ours)| theirs.eq_ignore_ascii_case(ours))
            .count()
    };
    languages
        .iter()
        .map(|code| (shared(code), code))
        .filter(|&(count, _)| count > 0)
        // The most parts shared, then the fewest parts left over: `pt-PT` takes `pt` before `pt-BR`.
        .max_by(|(a, first), (b, second)| {
            a.cmp(b).then_with(|| second.split('-').count().cmp(&first.split('-').count()))
        })
        .map(|(_, code)| code.as_str())
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Every code the list knows is written as BCP 47 writes it, once, and its plural rules are
    /// CLDR's own or its language's.
    #[test]
    fn the_known_languages_are_written_canonically_once() {
        for (index, known) in KNOWN.iter().enumerate() {
            assert_eq!(canonical(known.code).as_deref(), Some(known.code), "{}", known.code);
            assert!(
                KNOWN[index + 1..].iter().all(|other| other.code != known.code),
                "{} twice",
                known.code
            );
            assert!(!known.native.is_empty() && !known.english.is_empty());
            let rules = super::super::plural::Rules::of(known.code);
            assert!(rules.categories().contains(&super::super::plural::Category::Other));
        }
        assert!(KNOWN.windows(2).all(|pair| pair[0].english < pair[1].english), "by English name");
        assert_eq!(known_as("PT-br").map(|known| known.native), Some("Português (Brasil)"));
        assert_eq!(known_as("tlh"), None);
    }

    /// A code is written as BCP 47 writes it, whichever way it came, and what is no code is refused.
    #[test]
    fn a_code_is_written_canonically() {
        assert_eq!(canonical("pt_br").as_deref(), Some("pt-BR"));
        assert_eq!(canonical("ZH-hans-cn").as_deref(), Some("zh-Hans-CN"));
        assert_eq!(canonical("es-419").as_deref(), Some("es-419"));
        assert_eq!(canonical(" EN ").as_deref(), Some("en"));
        assert_eq!(canonical("tlh").as_deref(), Some("tlh"));
        for wrong in ["", "e", "english", "en-", "-en", "en--us", "en us", "1n", "en-ÜS"] {
            assert_eq!(canonical(wrong), None, "{wrong:?}");
        }
    }

    /// A wanted language is given the game's same code, else its nearest of the same language, and
    /// none of another.
    #[test]
    fn a_wanted_language_is_given_the_nearest_of_the_games() {
        let game: Vec<String> = ["en", "pt-BR", "pt", "zh-Hans", "ru"].map(String::from).to_vec();
        assert_eq!(best_match("ru", &game), Some("ru"));
        assert_eq!(best_match("ru-RU", &game), Some("ru"));
        assert_eq!(best_match("pt-BR", &game), Some("pt-BR"));
        assert_eq!(best_match("pt-PT", &game), Some("pt"));
        assert_eq!(best_match("zh-Hans-CN", &game), Some("zh-Hans"));
        assert_eq!(best_match("en_US", &game), Some("en"));
        assert_eq!(best_match("de-DE", &game), None);
        assert_eq!(best_match("", &game), None);

        let brazil: Vec<String> = ["en", "pt-BR"].map(String::from).to_vec();
        assert_eq!(best_match("pt-PT", &brazil), Some("pt-BR"));

        // The language alone before a region of it, whichever comes first.
        let both: Vec<String> = ["pt", "pt-BR"].map(String::from).to_vec();
        assert_eq!(best_match("pt-PT", &both), Some("pt"));
        assert_eq!(best_match("pt-BR", &both), Some("pt-BR"));
    }
}
