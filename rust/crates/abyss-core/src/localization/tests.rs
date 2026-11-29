use super::*;

const MENU: u128 = 0x0123_4567_89ab_cdef_0011_2233_4455_6677;
const HUD: u128 = 0xfedc_ba98_7654_3210_8899_aabb_ccdd_eeff;

fn text(value: &str) -> Value {
    Value::Text(value.into())
}

fn plural(by: &str, forms: &[(Category, &str)]) -> Value {
    let mut all: [Option<Box<str>>; 6] = Default::default();
    for &(category, form) in forms {
        all[category as usize] = Some(form.into());
    }
    Value::Plural { by: by.into(), forms: all }
}

fn strings(values: Vec<(Key, Value)>) -> Strings {
    let mut strings = Strings::default();
    for (key, value) in values {
        strings.insert(key, value);
    }
    strings
}

/// A game in English, Russian, Portuguese and Brazil's Portuguese, English its default.
fn game() -> Localization {
    let mut localization = Localization::default();
    localization.configure(&["en", "ru", "pt", "pt-BR"], "en", true).unwrap();
    let coins =
        |one: &str, other: &str| plural(COUNT, &[(Category::One, one), (Category::Other, other)]);
    localization
        .set_strings(
            "en",
            strings(vec![
                ((MENU, 1), text("Play")),
                ((MENU, 2), text("Settings")),
                ((MENU, 3), text("Quit")),
                ((HUD, 1), coins("{count} coin", "{count} coins")),
                ((HUD, 2), text("Score: {score}")),
            ]),
        )
        .unwrap();
    localization
        .set_strings(
            "ru",
            strings(vec![
                ((MENU, 1), text("Играть")),
                (
                    (HUD, 1),
                    plural(
                        COUNT,
                        &[
                            (Category::One, "{count} монета"),
                            (Category::Few, "{count} монеты"),
                            (Category::Many, "{count} монет"),
                            (Category::Other, "{count} монеты"),
                        ],
                    ),
                ),
            ]),
        )
        .unwrap();
    localization
        .set_strings(
            "pt",
            strings(vec![((MENU, 1), text("Jogar")), ((MENU, 2), text("Definições"))]),
        )
        .unwrap();
    localization.set_strings("pt-BR", strings(vec![((MENU, 2), text("Configurações"))])).unwrap();
    localization
}

/// A language's strings are written and read back as they were, a plural form left out included,
/// and what is not their form is refused, saying why.
#[test]
fn strings_are_read_as_they_were_written() {
    let written = strings(vec![
        ((MENU, 7), text("Play")),
        ((MENU, 1), text("")),
        (
            (HUD, 3),
            plural(
                "lives",
                &[(Category::One, "один"), (Category::Many, "много"), (Category::Other, "")],
            ),
        ),
    ]);
    let bytes = written.write();
    let read = Strings::read(&bytes).unwrap();
    assert_eq!(read, written);
    assert_eq!(read.len(), 3);
    assert_eq!(read.get((HUD, 3)), written.get((HUD, 3)));
    assert!(Strings::read(&0u32.to_le_bytes()).unwrap().is_empty());

    let refused = |bytes: &[u8]| match Strings::read(bytes) {
        Err(AbyssError::InvalidStrings(why)) => why,
        other => panic!("{other:?}"),
    };
    assert!(refused(&bytes[..bytes.len() - 1]).contains("end in the middle"));
    assert!(refused(&[bytes.as_slice(), &[0]].concat()).contains("1 bytes after"));
    assert!(refused(&[]).contains("end in the middle"));

    let one = |kind: u8, payload: &[u8]| {
        [&1u32.to_le_bytes()[..], &MENU.to_le_bytes(), &5u32.to_le_bytes(), &[kind], payload]
            .concat()
    };
    assert!(refused(&one(2, &[])).contains("kind 2"));
    assert!(
        refused(&one(KIND_TEXT, &[&2u32.to_le_bytes()[..], &[0xff, 0xfe]].concat()))
            .contains("not UTF-8")
    );

    let twice = [
        &2u32.to_le_bytes()[..],
        &one(KIND_TEXT, &0u32.to_le_bytes())[4..],
        &one(KIND_TEXT, &0u32.to_le_bytes())[4..],
    ]
    .concat();
    assert!(refused(&twice).contains("twice"));
}

/// A game's languages are written as BCP 47 writes them; the language in use is kept while the game
/// still has it and is the default otherwise; strings of a language taken away go with it; and none
/// turns localization off.
#[test]
fn a_games_languages_are_used_as_they_are_set() {
    let mut localization = Localization::default();
    assert!(!localization.is_enabled());
    assert_eq!((localization.language(), localization.default_language()), ("", ""));

    localization.configure(&["EN", "pt_br"], "en", true).unwrap();
    assert_eq!(localization.languages(), ["en", "pt-BR"]);
    assert_eq!(localization.language(), "en");
    localization.set_language("PT-BR").unwrap();
    localization.set_strings("pt-BR", strings(vec![((MENU, 1), text("Jogar"))])).unwrap();

    localization.configure(&["ru", "pt-BR"], "ru", true).unwrap();
    assert_eq!((localization.language(), localization.default_language()), ("pt-BR", "ru"));
    assert!(localization.strings("pt-BR").is_some());
    localization.configure(&["ru"], "ru", true).unwrap();
    assert_eq!(localization.language(), "ru");
    assert!(localization.strings("pt-BR").is_none());

    let before = localization.version();
    for (languages, default) in
        [(&["ru", "xyz1"][..], "ru"), (&["ru", "RU"][..], "ru"), (&["ru"][..], "en")]
    {
        assert!(matches!(
            localization.configure(languages, default, true),
            Err(AbyssError::InvalidStrings(_))
        ));
    }
    assert_eq!(
        (localization.languages(), localization.version()),
        (&["ru".to_owned()][..], before)
    );
    assert!(matches!(localization.set_language("de"), Err(AbyssError::InvalidStrings(_))));
    assert!(matches!(
        localization.set_strings("de", Strings::default()),
        Err(AbyssError::InvalidStrings(_))
    ));

    localization.configure(&[], "", true).unwrap();
    assert!(!localization.is_enabled());
    assert_eq!(localization.language(), "");
    assert_eq!(localization.find((MENU, 1)), None);
}

/// A string missing from the language in use is found in its shortened code's language, then in the
/// default; one none of them has is none.
#[test]
fn a_missing_string_falls_back_to_the_shorter_code_then_the_default() {
    let mut localization = game();
    localization.set_language("pt-BR").unwrap();
    assert_eq!(localization.chain(), ["pt-BR", "pt", "en"]);
    assert_eq!(localization.format((MENU, 2), &[]).as_deref(), Some("Configurações"));
    assert_eq!(localization.format((MENU, 1), &[]).as_deref(), Some("Jogar"));
    assert_eq!(localization.format((MENU, 3), &[]).as_deref(), Some("Quit"));
    assert_eq!(localization.find((MENU, 3)).map(|(code, _)| code), Some("en"));
    assert_eq!(localization.format((MENU, 99), &[]), None);
    assert_eq!(localization.format((HUD + 1, 1), &[]), None);

    localization.set_language("en").unwrap();
    assert_eq!(localization.chain(), ["en"]);
    assert_eq!(localization.format((MENU, 2), &[]).as_deref(), Some("Settings"));

    // Not falling back, a gap is a gap: the language in use alone.
    localization.configure(&["en", "ru", "pt", "pt-BR"], "en", false).unwrap();
    localization.set_language("pt-BR").unwrap();
    assert_eq!(localization.chain(), ["pt-BR"]);
    assert_eq!(localization.format((MENU, 2), &[]).as_deref(), Some("Configurações"));
    assert_eq!(localization.format((MENU, 1), &[]), None);
}

/// A string's form is picked by the plural rules of the language it was found in, by the number its
/// argument holds as written; with no number, or no such form, Other's.
#[test]
fn a_plural_form_is_picked_by_the_found_languages_rules() {
    let mut localization = game();
    localization.set_language("ru").unwrap();
    let coins = |count: &str| localization.format((HUD, 1), &[(COUNT, count, Kind::Text)]).unwrap();
    assert_eq!(coins("1"), "1 монета");
    assert_eq!(coins("21"), "21 монета");
    assert_eq!(coins("3"), "3 монеты");
    assert_eq!(coins("5"), "5 монет");
    assert_eq!(coins("12"), "12 монет");
    assert_eq!(coins("1.5"), "1.5 монеты");
    assert_eq!(coins("lots"), "lots монеты");
    assert_eq!(localization.format((HUD, 1), &[]).unwrap(), "{count} монеты");

    // Brazil's Portuguese has no coins: English's string, by English's rules, where 0 is plural.
    localization.set_language("pt-BR").unwrap();
    assert_eq!(localization.format((HUD, 1), &[(COUNT, "0", Kind::Text)]).unwrap(), "0 coins");
    assert_eq!(localization.format((HUD, 1), &[(COUNT, "1", Kind::Text)]).unwrap(), "1 coin");
    assert_eq!(localization.format((HUD, 1), &[(COUNT, "1.0", Kind::Text)]).unwrap(), "1.0 coins");

    // A form left out is Other's; with no Other, the first there is.
    let mut sparse = game();
    let few_only = plural("n", &[(Category::Few, "a few")]);
    let few_and_other = plural("n", &[(Category::Few, "a few"), (Category::Other, "some")]);
    let values = vec![
        ((HUD, 5), plural("n", &[(Category::Other, "some")])),
        ((HUD, 6), few_only),
        ((HUD, 7), few_and_other),
    ];
    sparse.set_strings("en", strings(values)).unwrap();
    assert_eq!(sparse.format((HUD, 5), &[("n", "1", Kind::Text)]).unwrap(), "some");
    assert_eq!(sparse.format((HUD, 6), &[("n", "1", Kind::Text)]).unwrap(), "a few");
    assert_eq!(sparse.format((HUD, 7), &[("n", "1", Kind::Text)]).unwrap(), "some");
}

/// Arguments go where their names are; braces are written twice; a name no argument has, and a brace
/// alone, stay as written.
#[test]
fn arguments_go_where_their_names_are() {
    let arguments = [("score", "120", Kind::Text), ("name", "Ада", Kind::Text)];
    assert_eq!(fill("Score: {score}", &arguments, "en", Digits::Language), "Score: 120");
    assert_eq!(
        fill("{name} has {score}, {name}!", &arguments, "en", Digits::Language),
        "Ада has 120, Ада!"
    );
    assert_eq!(fill("{{score}} is {score}", &arguments, "en", Digits::Language), "{score} is 120");
    assert_eq!(
        fill("{missing} and {score}", &arguments, "en", Digits::Language),
        "{missing} and 120"
    );
    assert_eq!(fill("a } b { c", &arguments, "en", Digits::Language), "a } b { c");
    assert_eq!(fill("{sc{score}", &arguments, "en", Digits::Language), "{sc120");
    assert_eq!(fill("{score", &arguments, "en", Digits::Language), "{score");
    assert_eq!(fill("", &arguments, "en", Digits::Language), "");
    assert_eq!(fill("{}", &[("", "empty", Kind::Text)], "en", Digits::Language), "empty");
    assert_eq!(game().format((HUD, 2), &arguments).as_deref(), Some("Score: 120"));
}

/// A language's plural categories are its rules', those a string's forms are written for.
#[test]
fn a_languages_categories_are_its_rules() {
    assert_eq!(
        Localization::categories("ru"),
        [Category::One, Category::Few, Category::Many, Category::Other]
    );
    assert_eq!(Localization::categories("ja"), [Category::Other]);
    if let Some(system) = system_language() {
        assert_eq!(languages::canonical(&system).as_deref(), Some(system.as_str()));
    }
}

/// A table's identity as a file writes it is read in the bytes .NET writes a `Guid` in, so a key
/// made from a file's identity is the one C# packed the table's strings under; what is no identity
/// is none.
#[test]
fn a_tables_identity_is_read_as_dotnet_writes_it() {
    // `Guid.Parse("0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b").ToByteArray()`.
    let dotnet = [
        0x2e, 0x3c, 0x8a, 0x0f, 0x1d, 0x7b, 0x5f, 0x4e, 0x9a, 0x6b, 0x8c, 0x7d, 0x6e, 0x5f, 0x4a,
        0x3b,
    ];
    assert_eq!(table_of("0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b"), Some(u128::from_le_bytes(dotnet)));
    assert_eq!(table_of("0F8A3C2E7B1D4E5F9A6B8C7D6E5F4A3B"), Some(u128::from_le_bytes(dotnet)));
    for wrong in [
        "",
        "0f8a3c2e",
        "0f8a3c2e-7b1d-4e5f-9a6b-8c7d6e5f4a3b",
        "0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3g",
        "0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b0",
    ] {
        assert_eq!(table_of(wrong), None, "{wrong:?}");
    }
}

/// A number argument is written as the language its string was found in writes it, in the style its
/// place asks for; one found in English though Russian is in use is written as English writes it; a
/// style its kind has not is left as written; and the plural form is picked by the number as given.
#[test]
fn an_argument_is_written_as_the_string_s_language_writes_its_kind() {
    let mut localization = game();
    localization.set_language("ru").unwrap();
    assert_eq!(
        localization.format((HUD, 1), &[(COUNT, "1234", Kind::Number)]).unwrap(),
        "1\u{a0}234 монеты",
        "Russian's form for 1234, its number grouped"
    );
    localization
        .set_strings(
            "ru",
            strings(vec![((HUD, 2), text("Очки: {score}, {done:percent}, {score:weird}"))]),
        )
        .unwrap();
    let score = [("score", "1234567.5", Kind::Number), ("done", "0.45", Kind::Number)];
    assert_eq!(
        localization.format((HUD, 2), &score).unwrap(),
        "Очки: 1\u{a0}234\u{a0}567,5, 45\u{a0}%, {score:weird}"
    );

    localization.set_strings("ru", strings(vec![])).unwrap();
    assert_eq!(
        localization.format((HUD, 2), &score).unwrap(),
        "Score: 1,234,567.5",
        "found in English, written as English writes it"
    );
    assert_eq!(
        localization.value(Kind::Number, "1234.5", "").as_deref(),
        Some("1\u{a0}234,5"),
        "a value in the language in use"
    );
}

/// Digits told change what every number is written in, and what a string filled with one says.
#[test]
fn the_digits_a_game_writes_in() {
    let mut localization = Localization::default();
    localization.configure(&["en", "ar"], "en", true).unwrap();
    localization.set_language("ar").unwrap();
    assert_eq!(localization.value(Kind::Number, "1234.5", "").as_deref(), Some("1,234.5"));
    let version = localization.version();
    localization.set_digits(Digits::Native);
    assert!(localization.version() > version, "a text filled is filled again");
    assert_eq!(localization.digits(), Digits::Native);
    assert_eq!(localization.value(Kind::Number, "1234.5", "").as_deref(), Some("١٬٢٣٤٫٥"));
    let version = localization.version();
    localization.set_digits(Digits::Native);
    assert_eq!(localization.version(), version, "told again, nothing changes");
}

/// A game is shown right to left while its language is written so, or while Pseudo RTL is on.
#[test]
fn a_game_is_shown_right_to_left_in_arabic_or_pseudo_rtl() {
    let mut localization = Localization::default();
    assert!(!localization.right_to_left(), "not localized");
    localization.configure(&["en", "ar", "he"], "en", true).unwrap();
    assert!(!localization.right_to_left());
    localization.set_language("he").unwrap();
    assert!(localization.right_to_left());
    localization.set_language("en").unwrap();
    let version = localization.version();
    localization.set_pseudo_right_to_left(true);
    assert!(localization.right_to_left() && localization.version() > version);
    localization.set_pseudo_right_to_left(false);
    assert!(!localization.right_to_left());
}

/// What a system says of its numbers is kept where a field can write it - a separator a keyboard
/// types, a digit zero - and is `.` and Latin digits where it is not, or says nothing; the system
/// this runs on says something a field can write.
#[test]
fn a_system_s_number_format_is_kept_where_a_field_can_write_it() {
    use super::system::{SystemNumbers, system_numbers};
    let told = SystemNumbers::told(Some(','), Some('\u{0660}'));
    assert_eq!(told, SystemNumbers { separator: ',', zero: '\u{0660}' });
    assert_eq!(SystemNumbers::told(None, None), SystemNumbers::default());
    assert_eq!(SystemNumbers::told(Some('x'), Some('1')), SystemNumbers::default());
    let here = system_numbers();
    assert!(crate::ui::entry::SEPARATORS.contains(&here.separator));
    assert_eq!(crate::ui::entry::digit_value(here.zero), Some(0));
}
