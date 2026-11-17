//! Numbers, dates and durations as each language writes them.

use super::*;

const NBSP: char = '\u{a0}';
const NNBSP: char = '\u{202f}';

fn n(code: &str, text: &str, style: &str) -> Option<String> {
    number(code, text, style, Digits::Language)
}

/// A number is grouped and pointed as its language writes it, its fraction as it was written; a
/// language whose groups need two digits past one leaves 1234 whole; Hindi groups by twos after the
/// first three; what is no number is none.
#[test]
fn a_number_is_written_as_its_language_writes_it() {
    assert_eq!(n("en", "1234567.5", "").unwrap(), "1,234,567.5");
    assert_eq!(n("de", "1234567.5", "").unwrap(), "1.234.567,5");
    assert_eq!(n("fr", "1234567.5", "").unwrap(), format!("1{NNBSP}234{NNBSP}567,5"));
    assert_eq!(n("ru", "1234567.5", "").unwrap(), format!("1{NBSP}234{NBSP}567,5"));
    assert_eq!(n("hi", "1234567.5", "").unwrap(), "12,34,567.5");
    assert_eq!(n("es", "1234", "").unwrap(), "1234");
    assert_eq!(n("es", "12345", "").unwrap(), "12.345");
    assert_eq!(n("en", "999", "").unwrap(), "999");
    assert_eq!(n("en", "-0.25", "").unwrap(), "-0.25");
    assert_eq!(n("en", "1.50", "").unwrap(), "1.50", "its fraction as written");
    assert_eq!(n("en", "1E-07", "").unwrap(), "0.0000001");
    assert_eq!(n("en", "5E+20", "").unwrap(), "500,000,000,000,000,000,000");
    assert_eq!(n("en", "-0", "").unwrap(), "0");
    assert_eq!(n("en-US", "1234", "").unwrap(), "1,234", "a code CLDR has not is its language's");
    assert_eq!(n("pt-BR", "1234.5", "").unwrap(), "1.234,5");
    assert_eq!(n("xx", "1234.5", "").unwrap(), "1,234.5", "a language CLDR has not is English");
    for none in ["", "abc", "1.2.3", "NaN", "Infinity", "1e", "--1"] {
        assert_eq!(n("en", none, ""), None, "{none}");
    }
}

/// Places a pattern asks for are rounded to, half to even, the text as it is rather than the double
/// it came from; at least the zeros, at most the zeros and hashes.
#[test]
fn a_pattern_says_how_many_places() {
    assert_eq!(n("en", "9.5", "0.00").unwrap(), "9.50");
    assert_eq!(n("de", "9.5", "0.00").unwrap(), "9,50");
    assert_eq!(n("en", "2.675", "0.00").unwrap(), "2.68");
    assert_eq!(n("en", "2.665", "0.00").unwrap(), "2.66");
    assert_eq!(n("en", "2.6651", "0.00").unwrap(), "2.67");
    assert_eq!(n("en", "9.995", "0.00").unwrap(), "10.00");
    assert_eq!(n("en", "1234.5", "0").unwrap(), "1,234");
    assert_eq!(n("en", "1235.5", "0").unwrap(), "1,236");
    assert_eq!(n("en", "1.5", "0.##").unwrap(), "1.5");
    assert_eq!(n("en", "1.234", "0.##").unwrap(), "1.23");
    assert_eq!(n("en", "2", "0.0#").unwrap(), "2.0");
    assert_eq!(
        n("en", "-0.004", "0.00").unwrap(),
        "0.00",
        "a negative rounded to nothing has no sign"
    );
    for none in ["0.#0", "x.00", "0.00 percent", "currency"] {
        assert_eq!(n("en", "1", none), None, "{none}");
    }
}

/// A percent is a hundred times its number in its language's pattern; a compact number its first
/// two digits, or its whole part, in its power's pattern for its plural category.
#[test]
fn percents_and_compact_numbers() {
    assert_eq!(n("en", "0.45", "percent").unwrap(), "45%");
    assert_eq!(n("de", "0.45", "percent").unwrap(), format!("45{NBSP}%"));
    assert_eq!(n("tr", "0.45", "percent").unwrap(), "%45");
    assert_eq!(n("en", "0.4567", "percent 0.0").unwrap(), "45.7%");
    assert_eq!(n("en", "-0.5", "percent").unwrap(), "-50%");
    assert_eq!(n("en", "12.5", "percent").unwrap(), "1,250%");

    assert_eq!(n("en", "1234567", "compact").unwrap(), "1.2M");
    assert_eq!(n("en", "1500", "compact").unwrap(), "1.5K");
    assert_eq!(n("en", "12345", "compact").unwrap(), "12K");
    assert_eq!(n("en", "123456", "compact").unwrap(), "123K");
    assert_eq!(n("en", "999", "compact").unwrap(), "999");
    assert_eq!(n("en", "1.25", "compact").unwrap(), "1.2");
    assert_eq!(n("en", "-1500", "compact").unwrap(), "-1.5K");
    assert_eq!(n("de", "1234567", "compact").unwrap(), format!("1,2{NBSP}Mio."));
    assert_eq!(n("de", "1234", "compact").unwrap(), "1234", "German has no short thousands");
    assert_eq!(n("ru", "1234567", "compact").unwrap(), format!("1,2{NBSP}млн"));
    assert_eq!(n("ja", "1234567", "compact").unwrap(), "123万");
    assert_eq!(
        n("af", "1234567", "compact").unwrap(),
        format!("1,2{NBSP}m."),
        "a pattern's quotes taken away"
    );
}

/// A language writes its own digits where CLDR says it does, unless told Latin ones; told its own,
/// every language with some writes them, Arabic its own symbols with them.
#[test]
fn digits_are_the_language_s_or_as_told() {
    assert_eq!(number("bn", "1234.5", "", Digits::Language).unwrap(), "১,২৩৪.৫");
    assert_eq!(number("bn", "1234.5", "", Digits::Latin).unwrap(), "1,234.5");
    assert_eq!(number("ar", "1234.5", "", Digits::Language).unwrap(), "1,234.5");
    assert_eq!(number("ar", "1234.5", "", Digits::Native).unwrap(), "١٬٢٣٤٫٥");
    assert_eq!(
        number("en", "1234.5", "", Digits::Native).unwrap(),
        "1,234.5",
        "English has none of its own"
    );
    assert_eq!(number("fa", "12", "", Digits::Language).unwrap(), "۱۲");
    assert_eq!(Digits::from_u32(2), Some(Digits::Native));
    assert_eq!(Digits::from_u32(3), None);
}

/// A date is written in its language's pattern of each length, its weekday worked out; a time in its
/// language's clock.
#[test]
fn a_date_is_written_as_its_language_writes_it() {
    let day = "2026-12-31T15:45:30";
    let d = |code: &str, style: &str| date(code, day, style, Digits::Language).unwrap();
    assert_eq!(d("en", "date"), "Dec 31, 2026");
    assert_eq!(d("en", ""), "Dec 31, 2026");
    assert_eq!(d("en", "date short"), "12/31/26");
    assert_eq!(d("en", "date long"), "December 31, 2026");
    assert_eq!(d("en", "date full"), "Thursday, December 31, 2026");
    assert_eq!(d("en", "time"), format!("3:45{NNBSP}PM"));
    assert_eq!(d("en", "time medium"), format!("3:45:30{NNBSP}PM"));
    assert_eq!(d("de", "date"), "31.12.2026");
    assert_eq!(d("de", "time"), "15:45");
    assert_eq!(d("ru", "date long"), format!("31 декабря 2026{NNBSP}г."));
    assert_eq!(d("ja", "date full"), "2026年12月31日木曜日");
    assert_eq!(
        d("fi", "date full"),
        "torstai 31. joulukuuta 2026",
        "a weekday alone as Finnish writes it"
    );
    assert_eq!(d("fi", "time"), "15.45");
    assert!(d("th", "date long").contains("ค.ศ."), "Thai names the era: {}", d("th", "date long"));
    assert_eq!(d("bn", "date short"), "৩১/১২/২৬", "in Bengali's own digits");
    assert_eq!(
        date("en", "2026-12-31T00:05:00", "time", Digits::Language).unwrap(),
        format!("12:05{NNBSP}AM")
    );
    assert_eq!(
        date("en", "2000-02-29", "date full", Digits::Language).unwrap(),
        "Tuesday, February 29, 2000"
    );
    assert_eq!(
        date("en", "1900-03-01", "date full", Digits::Language).unwrap(),
        "Thursday, March 1, 1900"
    );
    for none in ["2026-13-01", "nope", "2026-12-31T25:00", ""] {
        assert_eq!(date("en", none, "date", Digits::Language), None, "{none}");
    }
    assert_eq!(date("en", day, "date tiny", Digits::Language), None);
    assert_eq!(date("en", day, "duration", Digits::Language), None);
}

/// A duration is its two largest units, each in its plural form, together as its language puts two;
/// a timer its hours, minutes and seconds.
#[test]
fn a_duration_is_its_two_largest_units() {
    let t = |code: &str, seconds: &str, style: &str| {
        duration(code, seconds, style, Digits::Language).unwrap()
    };
    assert_eq!(t("en", "7530", ""), "2 hr, 5 min");
    assert_eq!(t("en", "7530", "duration"), "2 hr, 5 min");
    assert_eq!(t("en", "7200", ""), "2 hr");
    assert_eq!(t("en", "90061", ""), "1 day, 1 hr");
    assert_eq!(t("en", "172800", ""), "2 days");
    assert_eq!(t("en", "59.9", ""), "59 sec");
    assert_eq!(t("en", "0", ""), "0 sec");
    assert_eq!(t("en", "-90", ""), "-1 min, 30 sec");
    assert_eq!(t("ru", "7530", ""), "2 ч 5 мин");
    assert_eq!(t("fr", "7530", ""), format!("2{NNBSP}h et 5{NBSP}min"));
    assert_eq!(t("en", "7530", "timer"), "2:05:30");
    assert_eq!(t("en", "330", "timer"), "5:30");
    assert_eq!(t("en", "450000", "timer"), "125:00:00");
    assert_eq!(t("fi", "7530", "timer"), "2.05.30");
    assert_eq!(duration("bn", "7530", "timer", Digits::Language).unwrap(), "২:০৫:৩০");
    assert_eq!(duration("en", "x", "", Digits::Language), None);
    assert_eq!(duration("en", "60", "date", Digits::Language), None);
}

/// Arabic, Hebrew, Persian and Urdu are written right to left, by their codes or longer ones.
#[test]
fn which_languages_are_written_right_to_left() {
    for code in ["ar", "he", "fa", "ur", "ar-EG"] {
        assert!(right_to_left(code), "{code}");
    }
    for code in ["en", "ru", "ja", "zz"] {
        assert!(!right_to_left(code), "{code}");
    }
}

/// A value of each kind is written in the style it asks for; text with a style is none, and so is a
/// kind's value in another kind's style.
#[test]
fn a_value_is_written_by_its_kind() {
    assert_eq!(value("en", Kind::Text, "Ada", "", Digits::Language).as_deref(), Some("Ada"));
    assert_eq!(value("en", Kind::Text, "Ada", "0.00", Digits::Language), None);
    assert_eq!(
        value("en", Kind::Number, "1234", " 0.00 ", Digits::Language).as_deref(),
        Some("1,234.00")
    );
    assert_eq!(
        value("en", Kind::Date, "2026-12-31T15:45:30", "date short", Digits::Language).as_deref(),
        Some("12/31/26")
    );
    assert_eq!(
        value("en", Kind::Duration, "65", "timer", Digits::Language).as_deref(),
        Some("1:05")
    );
    assert_eq!(value("en", Kind::Number, "1", "date", Digits::Language), None);
    assert_eq!(Kind::from_u8(3), Some(Kind::Duration));
    assert_eq!(Kind::from_u8(4), None);
}

/// Every language's patterns are ones the writer reads: each of its dates written makes text with no
/// field left as a letter, each table has its days and months, and a relative time of every unit,
/// long and short, before now and after, has its number in.
#[test]
fn every_language_writes_a_date_and_a_number() {
    for formats in cldr::FORMATS {
        let code = formats.code;
        for style in ["date short", "date medium", "date long", "date full", "time", "time medium"]
        {
            let written = date(code, "2026-12-31T15:45:30", style, Digits::Language).unwrap();
            assert!(
                !written.is_empty() && !written.contains("MMM") && !written.contains("EEEE"),
                "{code} {style}: {written}"
            );
        }
        assert!(
            number(code, "1234567.5", "", Digits::Language)
                .is_some_and(|written| !written.is_empty()),
            "{code}"
        );
        assert!(number(code, "1234567", "compact", Digits::Native).is_some(), "{code}");
        assert!(
            duration(code, "7530", "", Digits::Language)
                .is_some_and(|written| written.contains('2') || !written.is_ascii()),
            "{code}"
        );
        for short in [false, true] {
            for size in RELATIVE_UNITS {
                for direction in [-1.0, 1.0] {
                    let written = relative(code, direction * 5.0 * size, short, Digits::Language);
                    assert!(
                        !written.is_empty() && !written.contains("{0}"),
                        "{code} {size} {direction}: {written}"
                    );
                }
            }
        }
    }
}

fn r(code: &str, seconds: f64, style: &str) -> Option<String> {
    duration(code, &seconds.to_string(), style, Digits::Language)
}

/// A relative time is in the largest unit it is one or more of, rounded, before now or after, in
/// the plural form its count takes; the last, this or the next of a unit is the word the language
/// has for it; `relative-short` is the short form.
#[test]
fn a_relative_time_is_in_the_unit_that_fits() {
    assert_eq!(r("en", -300.0, "relative").as_deref(), Some("5 minutes ago"));
    assert_eq!(r("en", 3.0 * 3_600.0, "relative").as_deref(), Some("in 3 hours"));
    assert_eq!(r("en", -86_400.0, "relative").as_deref(), Some("yesterday"));
    assert_eq!(r("en", 86_400.0, "relative").as_deref(), Some("tomorrow"));
    assert_eq!(r("en", 0.2, "relative").as_deref(), Some("now"));
    assert_eq!(r("en", -604_800.0, "relative").as_deref(), Some("last week"));
    assert_eq!(r("en", -21.0 * 86_400.0, "relative").as_deref(), Some("3 weeks ago"));
    assert_eq!(r("en", 2.0 * 2_629_746.0, "relative").as_deref(), Some("in 2 months"));
    assert_eq!(r("en", -31_556_952.0, "relative").as_deref(), Some("last year"));
    assert_eq!(
        r("en", -59.6, "relative").as_deref(),
        Some("1 minute ago"),
        "rounded up to a minute"
    );
    assert_eq!(r("en", -300.0, "relative-short").as_deref(), Some("5 min. ago"));
    assert_eq!(r("en", -300.0, "relative long"), None, "no such style");

    assert_eq!(r("ru", -300.0, "relative").as_deref(), Some("5 минут назад"));
    assert_eq!(r("ru", -120.0, "relative").as_deref(), Some("2 минуты назад"));
    assert_eq!(r("ru", -86_400.0, "relative").as_deref(), Some("вчера"));
    assert_eq!(r("ar", -300.0, "relative").as_deref(), Some("قبل 5 دقائق"));
    assert_eq!(duration("ar", "-300", "relative", Digits::Native).as_deref(), Some("قبل ٥ دقائق"));
    assert_eq!(r("ja", -300.0, "relative").as_deref(), Some("5 分前"));
    assert_eq!(r("pt-BR", 3.0 * 3_600.0, "relative"), r("pt", 3.0 * 3_600.0, "relative"));
}
