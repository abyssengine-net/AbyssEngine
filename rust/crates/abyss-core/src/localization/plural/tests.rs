use super::*;

mod samples;

/// The numbers a sample list of CLDR's names: each number, each of a range's from its first to its
/// last by its last digit's step, and not the `...` that says more follow.
fn sampled(list: &str) -> Vec<String> {
    let mut numbers = Vec::new();
    for item in list.split(',').map(str::trim).filter(|item| !item.is_empty() && *item != "…") {
        let Some((first, last)) = item.split_once('~') else {
            numbers.push(item.to_owned());
            continue;
        };
        if first.contains('c') || last.contains('c') {
            numbers.extend([first.to_owned(), last.to_owned()]);
            continue;
        }

        // Counted in units of the last digit: 0.0~1.5 goes 0.0, 0.1, ... 1.5.
        let places = first.split_once('.').map_or(0, |(_, fraction)| fraction.len());
        let scaled = |text: &str| text.replace('.', "").parse::<u64>().expect("a sample number");
        for unit in scaled(first)..=scaled(last) {
            let digits = format!("{unit:0width$}", width = places + 1);
            numbers.push(if places == 0 {
                digits
            } else {
                format!("{}.{}", &digits[..digits.len() - places], &digits[digits.len() - places..])
            });
        }
    }
    numbers
}

/// Every condition of every language CLDR gives rules for is read, and each of CLDR's own samples of
/// each category falls in that category.
#[test]
fn every_cldr_sample_takes_its_category() {
    let mut checked = 0;
    for &(language, category, integers, decimals) in samples::SAMPLES {
        let rules = Rules::of(language);
        assert!(rules.categories().contains(&category), "{language} has {category:?}");
        for number in sampled(integers).into_iter().chain(sampled(decimals)) {
            let operands =
                Operands::of_text(&number).unwrap_or_else(|| panic!("{language}: {number} read"));
            assert_eq!(rules.select(&operands), category, "{language}: {number}");
            checked += 1;
        }
    }
    assert!(checked > 5000, "{checked} samples");
    assert_eq!(cldr::CARDINAL.len(), 225);
    assert!(cldr::CARDINAL.windows(2).all(|pair| pair[0].0 < pair[1].0), "sorted, each once");
}

/// A number's operands are read from how it is written: its point, its trailing zeros and its compact
/// exponent count, its sign does not, and anything else is no number.
#[test]
fn a_numbers_operands_are_how_it_is_written() {
    let read = |text: &str| Operands::of_text(text).expect(text);
    let one = read("1");
    assert_eq!((one.integer.low, one.visible, one.fraction.low), (1, 0, 0));

    let written = read("-12.50");
    assert_eq!((written.integer.low, written.visible, written.visible_trimmed), (12, 2, 1));
    assert_eq!((written.fraction.low, written.trimmed.low), (50, 5));

    let compact = read("1.0000001c6");
    assert_eq!(
        (compact.integer.low, compact.visible, compact.fraction.low, compact.exponent),
        (1_000_000, 1, 1, 6)
    );
    assert_eq!(read("1c3").integer.low, 1000);
    assert_eq!(read("1.2e3").integer.low, 1200);

    // Past what is kept: the last digits, and that there were more.
    let long = read("123456789012345678901");
    assert!(long.integer.longer);
    assert_eq!(long.integer.low % 1000, 901);
    assert_eq!(Operands::of_integer(-21), read("21"));

    for nothing in ["", "abc", "1.", ".5", "1..2", "1.2.3", "--1", "1c", "1x"] {
        assert_eq!(Operands::of_text(nothing), None, "{nothing:?}");
    }
}

/// A language's rules are its code's own, or those of the code shortened a part at a time; a language
/// CLDR does not know has only Other.
#[test]
fn a_language_is_found_by_its_code_or_a_shorter_one() {
    let few = Operands::of_text("3").unwrap();
    assert_eq!(Rules::of("ru").select(&few), Category::Few);
    assert_eq!(Rules::of("ru_RU").select(&few), Category::Few);
    assert_eq!(Rules::of("RU-ru").select(&few), Category::Few);

    // Portugal has a rule of its own, Brazil the language's.
    let zero = Operands::of_text("0").unwrap();
    assert_eq!(Rules::of("pt-PT").select(&zero), Category::Other);
    assert_eq!(Rules::of("pt-BR").select(&zero), Category::One);
    assert_eq!(Rules::of("zh-Hant-TW").categories(), vec![Category::Other]);

    let unknown = Rules::of("xx-unknown");
    assert_eq!(unknown.categories(), vec![Category::Other]);
    assert_eq!(unknown.select(&few), Category::Other);
    assert_eq!(Rules::of("ar").categories(), Category::ALL.to_vec());
    assert_eq!(Rules::of("en").categories(), vec![Category::One, Category::Other]);
}

/// A category is written by its name and back, and numbered as it is kept.
#[test]
fn a_category_is_written_by_its_name() {
    for category in Category::ALL {
        assert_eq!(Category::named(category.name()), Some(category));
        assert_eq!(Category::from_index(category as u8), Some(category));
    }
    assert_eq!(Category::named("One"), None);
    assert_eq!(Category::from_index(6), None);
}

/// A condition that is not CLDR's syntax is refused, saying where.
#[test]
fn a_condition_out_of_cldrs_syntax_is_refused() {
    for wrong in [
        "",
        "n",
        "n =",
        "x = 1",
        "n = 1 and",
        "n = 2..1",
        "n % 0 = 1",
        "n = 1 xor i = 2",
        "n # 1",
        "n = 99999999999999999999",
    ] {
        assert!(Condition::parse(wrong).is_err(), "{wrong:?}");
    }
    let condition = Condition::parse("n mod 10 = 1,3..4 or v != 0").unwrap();
    assert!(condition.holds(&Operands::of_text("13").unwrap()));
    assert!(condition.holds(&Operands::of_text("2.5").unwrap()));
    assert!(!condition.holds(&Operands::of_text("12").unwrap()));
}
