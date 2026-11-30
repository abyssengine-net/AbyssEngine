use super::*;

const LATIN: SystemNumbers = SystemNumbers { separator: '.', zero: '0' };
const COMMA: SystemNumbers = SystemNumbers { separator: ',', zero: '0' };
const ARABIC: SystemNumbers = SystemNumbers { separator: '\u{066B}', zero: '\u{0660}' };

/// Each script's ten are digits as Unicode says, read 0 to 9; the characters either side are not
/// read as digits of that script.
#[test]
fn every_script_s_ten_digits_are_read_in_order() {
    for zero in ZEROS {
        for digit in 0..10 {
            let c = char::from_u32(zero + digit).unwrap();
            assert!(c.is_numeric(), "{c:?} is a digit");
            assert_eq!(digit_value(c), Some(digit), "{c:?}");
        }
        let after = char::from_u32(zero + 10).unwrap();
        assert!(digit_value(after).is_none_or(|digit| digit == 0), "{after:?} ends the ten");
    }
    assert_eq!(digit_value('a'), None);
    assert_eq!(digit_value('\u{0663}'), Some(3), "Arabic three");
    assert_eq!(digit_value('\u{FF17}'), Some(7), "a full-width seven");
}

/// Each kind of text field lets in what it takes, and nothing else.
#[test]
fn each_kind_of_text_field_takes_its_own_characters() {
    assert!("Hero 1 @!".chars().all(|c| takes_char(UiTextContent::Text, c)));

    assert!(takes_text(UiTextContent::Digits, "0042"));
    assert!(takes_text(UiTextContent::Digits, "\u{0660}\u{0664}\u{0662}"), "Arabic digits");
    assert!(!takes_char(UiTextContent::Digits, 'a'));
    assert!(!takes_char(UiTextContent::Digits, '-'));
    assert!(!takes_char(UiTextContent::Digits, ' '));

    assert!(takes_text(UiTextContent::Phone, "+1 (555) 010-9999"));
    assert!(takes_text(UiTextContent::Phone, "030/123.45 *31#"));
    assert!(!takes_char(UiTextContent::Phone, 'x'));

    for content in [UiTextContent::Email, UiTextContent::Url] {
        assert!(takes_text(content, "name@example.com"));
        assert!(takes_text(content, "https://example.com/a?b=c"));
        assert!(!takes_char(content, ' '));
        assert!(!takes_char(content, '\t'));
        assert!(!takes_char(content, '\n'));
    }
}

/// A number field takes a number or the start of one as it is typed, and not what more typing
/// cannot make one; a field that takes no number below zero takes no minus.
#[test]
fn a_number_is_taken_as_it_is_typed() {
    use UiNumberContent::{Decimal, Integer};
    for text in ["", "-", "1", "-12", "\u{2212}7", "\u{0661}\u{0662}"] {
        assert!(takes_number_text(Integer, true, text), "{text:?}");
    }
    for text in ["1.", "1.5", ".5", "-.", "2,75", "-0,5", "\u{0663}\u{066B}\u{0665}"] {
        assert!(takes_number_text(Decimal, true, text), "{text:?}");
    }
    for text in ["1-", "--1", "1.5", "a", "1 2"] {
        assert!(!takes_number_text(Integer, true, text), "{text:?}");
    }
    for text in ["1.5.", "1,5,", "1.5,2", "1-.5"] {
        assert!(!takes_number_text(Decimal, true, text), "{text:?}");
    }
    assert!(!takes_number_text(Integer, false, "-1"), "unsigned");
    assert!(takes_number_char(Integer, true, '-'));
    assert!(!takes_number_char(Integer, false, '-'));
    assert!(!takes_number_char(Integer, true, '.'));
    assert!(takes_number_char(Decimal, false, ','));
    assert!(!takes_number_char(Decimal, true, 'e'), "no exponent, which .NET's parse would read");
}

/// A number is read in whatever script its digits and with whichever separator, and none where what
/// is typed says none yet.
#[test]
fn a_number_is_read_in_any_script() {
    use UiNumberContent::{Decimal, Integer};
    assert_eq!(read_number(Integer, "42"), Some(42.0));
    assert_eq!(read_number(Integer, "-42"), Some(-42.0));
    assert_eq!(read_number(Integer, "\u{2212}42"), Some(-42.0), "the minus sign");
    assert_eq!(read_number(Integer, "007"), Some(7.0));
    assert_eq!(read_number(Decimal, "2,5"), Some(2.5), "a comma is the separator, not a group");
    assert_eq!(read_number(Decimal, "2.5"), Some(2.5));
    assert_eq!(read_number(Decimal, "1."), Some(1.0));
    assert_eq!(read_number(Decimal, ",5"), Some(0.5));
    assert_eq!(read_number(Decimal, "\u{0663}\u{066B}\u{0665}"), Some(3.5), "Arabic");
    assert_eq!(read_number(Decimal, "\u{06F1}\u{06F2}"), Some(12.0), "Persian");
    assert_eq!(read_number(Integer, "\u{FF11}\u{FF12}"), Some(12.0), "full-width");
    assert_eq!(read_number(Integer, "-0"), Some(0.0));
    assert!(read_number(Integer, "-0").unwrap().is_sign_positive(), "no negative zero");
    for none in ["", "-", ".", "-,", "1-"] {
        assert_eq!(read_number(Decimal, none), None, "{none:?}");
    }
    assert_eq!(read_number(Integer, "1.5"), None, "no fraction in a whole number");
}

/// A number is written as the system writes them: its separator and its digits, whole for an
/// Integer field, in as few digits as tell it apart and never with an exponent.
#[test]
fn a_number_is_written_as_the_system_writes_them() {
    use UiNumberContent::{Decimal, Integer};
    assert_eq!(write_number(Decimal, 2.5, LATIN), "2.5");
    assert_eq!(write_number(Decimal, 2.5, COMMA), "2,5");
    assert_eq!(write_number(Decimal, -0.25, COMMA), "-0,25");
    assert_eq!(write_number(Decimal, 2.0, COMMA), "2");
    assert_eq!(write_number(Decimal, 3.5, ARABIC), "\u{0663}\u{066B}\u{0665}");
    assert_eq!(write_number(Integer, 2.9, LATIN), "2");
    assert_eq!(write_number(Integer, -2.9, LATIN), "-2");
    assert_eq!(write_number(Integer, -0.0, LATIN), "0");
    assert_eq!(write_number(Integer, 1e21, LATIN), "1000000000000000000000");
    assert_eq!(write_number(Decimal, 1e-7, LATIN), "0.0000001");
    assert_eq!(write_number(Integer, 120.0, ARABIC), "\u{0661}\u{0662}\u{0660}");
    for value in [0.1, 1.0 / 3.0, 123_456.789, -5e-9] {
        let written = write_number(Decimal, value, COMMA);
        assert_eq!(read_number(Decimal, &written), Some(value), "{written} reads back");
    }
}

/// A code or a phone number is read with its digits 0 to 9, whatever script it was typed in.
#[test]
fn a_code_is_read_with_latin_digits() {
    assert_eq!(latin_digits("\u{0660}\u{0660}\u{0664}\u{0662}"), "0042");
    assert_eq!(latin_digits("+\u{0967} (\u{0968})"), "+1 (2)");
    assert_eq!(latin_digits("abc 12"), "abc 12");
}

/// A separator typed as another is made the system's; text already written with it is left alone.
#[test]
fn a_separator_is_made_the_system_s() {
    assert_eq!(with_separator("2.5", ','), Some("2,5".into()));
    assert_eq!(with_separator("2,5", ','), None);
    assert_eq!(with_separator("2\u{066B}5", '.'), Some("2.5".into()));
    assert_eq!(with_separator("25", ','), None);
}

/// What a password field holds is read back from what its editor shows after each kind of edit:
/// each bullet stands for the character it covers, and what was typed ends at the caret.
#[test]
fn a_password_field_s_text_is_read_from_its_bullets_and_what_was_typed() {
    let shown = |text: &str| text.replace('*', &MASK.to_string());
    assert_eq!(masked("h\u{e9}llo"), shown("*****"), "one bullet a character");
    // Typed at the caret, into nothing, and over a selection.
    assert_eq!(unmasked("hello", &shown("**a***"), 3), "heallo");
    assert_eq!(unmasked("", "a", 1), "a");
    assert_eq!(unmasked("hello", &shown("*Z*"), 2), "hZo", "over \"ell\"");
    assert_eq!(unmasked("hello", "xyz", 3), "xyz", "pasted over it all");
    // Taken away: a selection, Backspace at the end, Delete in the middle, everything.
    assert_eq!(unmasked("hello", &shown("***"), 1), "hlo");
    assert_eq!(unmasked("hello", &shown("****"), 4), "hell");
    assert_eq!(unmasked("hello", &shown("****"), 2), "helo");
    assert_eq!(unmasked("hello", "", 0), "");
    // The caret moved, nothing changed.
    assert_eq!(unmasked("hello", &shown("*****"), 2), "hello");
}
