//! What a text or number field takes: the characters each kind of field lets in, the digits of
//! every script a keyboard can type, and a number read from what was typed and written as the
//! player's system writes one.
//!
//! A field refuses a character as it is typed through Bevy's `EditableTextFilter`, which every edit
//! that inserts text passes - a key, a paste, an input method's commit - and which refuses the whole
//! insert where one character fails (bevy_text 0.20.1, `src/text_edit.rs:583-604`). What a filter
//! of one character cannot say - a minus only at the start, one decimal separator - is checked once
//! the edit is made ([`takes_text`]), and an edit that breaks it is undone (`super::controls`).
//!
//! A number is typed as the player's keyboard has it: its own digits (an Arabic keyboard's U+0660
//! to U+0669, a Japanese input method's full-width ones), and `.`, `,` or Arabic's U+066B for the
//! decimal separator, which a field turns into the system's as it is typed. The game is given the
//! number, never the text to parse: a game is built with .NET's invariant culture, which reads
//! "2,5" as 25.

use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use crate::localization::system::SystemNumbers;

/// What a text field takes, and the keyboard a phone shows for it.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum UiTextContent {
    /// Any text.
    #[default]
    Text,
    /// Digits alone: a code or a PIN, its leading zeros kept. The game reads them as 0 to 9 in
    /// whatever script they were typed.
    Digits,
    /// A phone number: digits, spaces and `+ * # ( ) - . /`, its digits read as for Digits.
    Phone,
    /// An email address: no spaces.
    Email,
    /// A web address: no spaces.
    Url,
}

/// What a number field takes.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum UiNumberContent {
    /// Whole numbers.
    #[default]
    Integer,
    /// Numbers with a fraction, after the system's decimal separator.
    Decimal,
}

/// The keys an on-screen keyboard shows for a field, by what the field takes: numbered as the
/// engine's C# numbers `UiKeys`.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(u32)]
pub enum Keys {
    /// Letters, for any text.
    Text = 0,
    /// Digits alone: a Digits field, and a whole number none below zero.
    Digits = 1,
    /// Digits and the decimal separator: a decimal none below zero.
    Decimal = 2,
    /// Digits and punctuation, a minus among it: a number that takes one below zero, as a pad of
    /// digits has no minus.
    Signed = 3,
    /// A phone number's.
    Phone = 4,
    /// An email address's.
    Email = 5,
    /// A web address's.
    Url = 6,
    /// A password's letters, which suggest nothing and learn nothing typed.
    Password = 7,
    /// A PIN's digits alone, which learn nothing typed either.
    Pin = 8,
}

/// The text or number field being typed into, for a keyboard the engine does not show itself:
/// Steam's floating one on a Steam Deck, or a game's own. Here, outside the interface's module, so
/// a game built without the interface says it has none (`crate::world`).
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Typing {
    /// The field.
    pub field: bevy_ecs::entity::Entity,
    /// The keys it takes.
    pub keys: Keys,
    /// Where it is drawn: its left, top, width and height in physical pixels from the top-left of
    /// what its document is drawn on, the window in a built game; all zero for a field on a panel
    /// in the world, drawn on a texture there.
    pub rect: [f32; 4],
    /// A number that changes each time a keyboard is asked for: as focus comes to a field, and as
    /// the field that has it is pressed again, as a player whose keyboard closed asks for it back.
    pub asked: u32,
}

/// The first digit of each script's ten, the rest following it, as Unicode orders every set of
/// decimal digits: what a keyboard or an input method types for a number in the languages that
/// write their own.
const ZEROS: [u32; 37] = [
    0x0030, // Latin
    0x0660, // Arabic
    0x06F0, // Persian and Urdu
    0x07C0, // NKo
    0x0966, // Devanagari
    0x09E6, // Bengali
    0x0A66, // Gurmukhi
    0x0AE6, // Gujarati
    0x0B66, // Oriya
    0x0BE6, // Tamil
    0x0C66, // Telugu
    0x0CE6, // Kannada
    0x0D66, // Malayalam
    0x0DE6, // Sinhala
    0x0E50, // Thai
    0x0ED0, // Lao
    0x0F20, // Tibetan
    0x1040, // Myanmar
    0x1090, // Myanmar Shan
    0x17E0, // Khmer
    0x1810, // Mongolian
    0x1946, // Limbu
    0x19D0, // New Tai Lue
    0x1A80, // Tai Tham Hora
    0x1A90, // Tai Tham Tham
    0x1B50, // Balinese
    0x1BB0, // Sundanese
    0x1C40, // Lepcha
    0x1C50, // Ol Chiki
    0xA620, // Vai
    0xA8D0, // Saurashtra
    0xA900, // Kayah Li
    0xA9D0, // Javanese
    0xA9F0, // Myanmar Tai Laing
    0xAA50, // Cham
    0xABF0, // Meetei Mayek
    0xFF10, // full-width, as Chinese and Japanese input methods type them
];

/// What a keyboard types between a number's whole part and its fraction: Arabic's own among them.
/// Every system's decimal separator is one of these (`crate::localization::system`).
pub(crate) const SEPARATORS: [char; 3] = ['.', ',', '\u{066B}'];

/// What a keyboard types for a minus: the hyphen, or the minus sign some type.
const MINUSES: [char; 2] = ['-', '\u{2212}'];

/// What a phone number holds besides its digits.
const PHONE_MARKS: &str = " +*#()-./";

/// What `c` is as a digit, from 0 to 9, in whatever script; none where it is no digit.
pub fn digit_value(c: char) -> Option<u32> {
    let code = u32::from(c);
    ZEROS.iter().find(|&&zero| (zero..zero + 10).contains(&code)).map(|&zero| code - zero)
}

/// Whether a text field of `content` lets `c` in.
pub fn takes_char(content: UiTextContent, c: char) -> bool {
    match content {
        UiTextContent::Text => true,
        UiTextContent::Digits => digit_value(c).is_some(),
        UiTextContent::Phone => digit_value(c).is_some() || PHONE_MARKS.contains(c),
        UiTextContent::Email | UiTextContent::Url => !c.is_whitespace() && !c.is_control(),
    }
}

/// Whether a number field of `content` lets `c` in anywhere, a minus only where it takes a number
/// below zero (`signed`); [`takes_number_text`] says where.
pub fn takes_number_char(content: UiNumberContent, signed: bool, c: char) -> bool {
    digit_value(c).is_some()
        || (signed && MINUSES.contains(&c))
        || (content == UiNumberContent::Decimal && SEPARATORS.contains(&c))
}

/// Whether `text` is what a text field of `content` holds: each of its characters one it takes.
pub fn takes_text(content: UiTextContent, text: &str) -> bool {
    text.chars().all(|c| takes_char(content, c))
}

/// Whether `text` is a number of `content` or the start of one as it is typed - empty, a minus
/// alone, digits with a separator and nothing after it yet - rather than something no more typing
/// makes one: a minus after a digit, a second separator, or any minus where it is not `signed`.
pub fn takes_number_text(content: UiNumberContent, signed: bool, text: &str) -> bool {
    let mut rest = text.chars().peekable();
    if signed && rest.peek().is_some_and(|c| MINUSES.contains(c)) {
        rest.next();
    }
    let mut separated = false;
    for c in rest {
        if digit_value(c).is_some() {
            continue;
        }
        if content == UiNumberContent::Decimal && SEPARATORS.contains(&c) && !separated {
            separated = true;
            continue;
        }
        return false;
    }
    true
}

/// The number `text` says, in whatever script its digits and with whichever separator; none where it
/// says none yet (empty, a minus alone, a separator alone) or is no number of `content`.
pub fn read_number(content: UiNumberContent, text: &str) -> Option<f64> {
    if !takes_number_text(content, true, text) {
        return None;
    }
    let mut latin = String::with_capacity(text.len());
    let mut digits = false;
    for c in text.chars() {
        if let Some(digit) = digit_value(c) {
            latin.push(char::from_digit(digit, 10)?);
            digits = true;
        } else if MINUSES.contains(&c) {
            latin.push('-');
        } else {
            latin.push('.');
        }
    }
    if !digits {
        return None;
    }
    let number: f64 = latin.parse().ok()?;
    // A minus before zero is no negative number, and Rust would write it "-0".
    Some(if number == 0.0 { 0.0 } else { number })
}

/// `value` written for a number field of `content` as `system` writes numbers: its digits and its
/// separator, whole for an Integer field, and as few fraction digits as tell it apart.
pub fn write_number(content: UiNumberContent, value: f64, system: SystemNumbers) -> String {
    let value = match content {
        UiNumberContent::Integer => value.trunc(),
        UiNumberContent::Decimal => value,
    };
    let value = if value == 0.0 { 0.0 } else { value };
    // Rust writes a float with no exponent, in the fewest digits that read back as the same
    // number: 1.5, not 1.50000001.
    let zero = u32::from(system.zero);
    value
        .to_string()
        .chars()
        .map(|c| match c {
            '.' => system.separator,
            digit if digit.is_ascii_digit() => {
                char::from_u32(zero + (u32::from(digit) - u32::from('0'))).unwrap_or(digit)
            }
            other => other,
        })
        .collect()
}

/// `text` with each digit written as 0 to 9, what a game reads of a Digits or Phone field: a code
/// typed in Arabic digits is the same code.
pub fn latin_digits(text: &str) -> String {
    text.chars()
        .map(|c| digit_value(c).and_then(|digit| char::from_digit(digit, 10)).unwrap_or(c))
        .collect()
}

/// `text` with its decimal separator the system's, where it was typed as another; none where it is
/// already. Its byte length can change (U+066B is two bytes in UTF-8, `.` one).
pub fn with_separator(text: &str, separator: char) -> Option<String> {
    text.chars().any(|c| SEPARATORS.contains(&c) && c != separator).then(|| {
        text.chars().map(|c| if SEPARATORS.contains(&c) { separator } else { c }).collect()
    })
}

/// What a password field shows for each character: a bullet, U+2022, which a password field
/// refuses as typed, so each one it shows stands for a character it holds.
pub const MASK: char = '\u{2022}';

/// What a password field shows for `text`: a bullet for each character.
pub fn masked(text: &str) -> String {
    text.chars().map(|_| MASK).collect()
}

/// What a password field holds after an edit, from what it held `before` and what its editor shows
/// now: a bullet for each character kept and each character typed as it is, the caret `caret`
/// characters in, after what was typed. What was typed is one run of characters, ending at the
/// caret; what it took the place of, if anything, is told by how many characters follow the caret,
/// which the edit kept. So a selection typed over, Backspace, Delete and a paste each read right,
/// whatever characters the bullets stand for.
pub fn unmasked(before: &str, shown: &str, caret: usize) -> String {
    let (held, now) = (before.chars().count(), shown.chars().count());
    let caret = caret.min(now);
    let typed_from = shown.chars().position(|c| c != MASK).map_or(caret, |at| at.min(caret));
    let after = now - caret;
    let kept_to = held.saturating_sub(after).max(typed_from.min(held));
    let mut text: String = before.chars().take(typed_from.min(held)).collect();
    text.extend(shown.chars().skip(typed_from).take(caret - typed_from));
    text.extend(before.chars().skip(kept_to));
    text
}

#[cfg(test)]
mod tests;
