//! Built-in localization: a game's strings in each of its languages, the language the player uses,
//! and each language's plural forms. Off until a project turns it on, when it has languages.
//!
//! The strings are kept here, in Rust, one language's apart from another's, so what shows a string
//! (C# asking for one, and a UI text the engine fills) reads the same ones. A string is found by its
//! table's identity and its entry's, which a string table gives each entry when it is made and never
//! gives another, so a renamed entry is still found. One missing from the player's language is looked
//! for in the languages it falls back to: its own code shortened (`pt-BR` to `pt`) where the game has
//! that language, then the game's default.
//!
//! A language's strings come in the form [`Strings::read`] reads, which C# writes from a project's
//! `.strings` files.

use std::collections::HashMap;

use bevy_ecs::prelude::Resource;

use crate::error::{AbyssError, AbyssResult};

pub mod format;
pub mod languages;
pub mod plural;
pub mod system;

pub use format::{Digits, Kind};
use plural::{Category, Operands, Rules};

/// A string's argument: its name, its value as text, and what kind of value it is, which says how it
/// is written; see [`format`](mod@format).
pub type Argument<'a> = (&'a str, &'a str, Kind);

/// The argument a string with plural forms picks its form by, where it names none.
pub const COUNT: &str = "count";

/// One of a game's strings in one language.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Value {
    /// The same text whatever its arguments.
    Text(Box<str>),
    /// A text for each plural category the language has, picked by the number its argument `by`
    /// holds; a category missing takes Other's.
    Plural {
        /// The argument the form is picked by.
        by: Box<str>,
        /// The text of each category, numbered as [`Category`] is.
        forms: [Option<Box<str>>; 6],
    },
}

/// A string's place: its table's identity, as the 128 bits of its asset identity, and its entry's.
pub type Key = (u128, u32);

/// A table's identity as a file writes an asset's, thirty-two hex digits, as a [`Key`]'s: the bytes
/// .NET writes a `Guid` in, its first three groups little-endian, read little-endian, as C# packs a
/// table's. None for what is no identity.
pub fn table_of(text: &str) -> Option<u128> {
    if text.len() != 32 || !text.bytes().all(|byte| byte.is_ascii_hexdigit()) {
        return None;
    }
    let mut bytes = [0u8; 16];
    for (at, byte) in bytes.iter_mut().enumerate() {
        *byte = u8::from_str_radix(&text[at * 2..at * 2 + 2], 16).ok()?;
    }
    bytes[0..4].reverse();
    bytes[4..6].reverse();
    bytes[6..8].reverse();
    Some(u128::from_le_bytes(bytes))
}

/// A table's identity as a file writes it, thirty-two lowercase hex digits, from a [`Key`]'s: what
/// [`table_of`] reads back, and what .NET's `Guid.ToString("N")` writes.
pub fn table_text(table: u128) -> [u8; 32] {
    const HEX: &[u8; 16] = b"0123456789abcdef";
    let mut bytes = table.to_le_bytes();
    bytes[0..4].reverse();
    bytes[4..6].reverse();
    bytes[6..8].reverse();
    let mut text = [0u8; 32];
    for (at, byte) in bytes.iter().enumerate() {
        text[at * 2] = HEX[usize::from(byte >> 4)];
        text[at * 2 + 1] = HEX[usize::from(byte & 15)];
    }
    text
}

/// The strings of one language.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct Strings {
    values: HashMap<Key, Value>,
}

/// What a string is written as in [`Strings::read`]'s form.
const KIND_TEXT: u8 = 0;
const KIND_PLURAL: u8 = 1;

/// The length that writes a plural form as missing.
const NO_FORM: u32 = u32::MAX;

impl Strings {
    /// Reads one language's strings, as C# writes them, all numbers little-endian: how many there
    /// are as a `u32`; then each one's table as its 16 bytes, its entry as a `u32` and its kind as a
    /// byte, 0 for a text, its length as a `u32` and its UTF-8, or 1 for plural forms, the argument
    /// they are picked by as a length and UTF-8, then each category's text in [`Category`]'s order,
    /// a length and UTF-8, or `u32::MAX` for none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidStrings`] for bytes cut short or left over, text not UTF-8, a kind of
    /// neither number, or a string twice.
    pub fn read(bytes: &[u8]) -> AbyssResult<Strings> {
        let mut reader = Reader { bytes, at: 0 };
        let count = reader.number()?;
        let mut values = HashMap::with_capacity((count as usize).min(bytes.len() / 21));
        for _ in 0..count {
            let table = u128::from_le_bytes(reader.take(16)?.try_into().expect("sixteen bytes"));
            let entry = reader.number()?;
            let value = match reader.take(1)?[0] {
                KIND_TEXT => Value::Text(reader.text()?.into()),
                KIND_PLURAL => {
                    let by = reader.text()?.into();
                    let mut forms: [Option<Box<str>>; 6] = Default::default();
                    for form in &mut forms {
                        *form = reader.form()?.map(Into::into);
                    }
                    Value::Plural { by, forms }
                }
                kind => {
                    return Err(AbyssError::InvalidStrings(format!(
                        "a string of kind {kind}, which is none"
                    )));
                }
            };
            if values.insert((table, entry), value).is_some() {
                return Err(AbyssError::InvalidStrings(format!("entry {entry} of a table twice")));
            }
        }
        if reader.at != bytes.len() {
            return Err(AbyssError::InvalidStrings(format!(
                "{} bytes after the strings",
                bytes.len() - reader.at
            )));
        }
        Ok(Strings { values })
    }

    /// Writes the strings as [`Self::read`] reads them, in the order of their keys.
    pub fn write(&self) -> Vec<u8> {
        let mut keys: Vec<&Key> = self.values.keys().collect();
        keys.sort();
        let mut bytes = Vec::new();
        bytes.extend_from_slice(&(keys.len() as u32).to_le_bytes());
        let text = |bytes: &mut Vec<u8>, text: &str| {
            bytes.extend_from_slice(&(text.len() as u32).to_le_bytes());
            bytes.extend_from_slice(text.as_bytes());
        };
        for key in keys {
            bytes.extend_from_slice(&key.0.to_le_bytes());
            bytes.extend_from_slice(&key.1.to_le_bytes());
            match &self.values[key] {
                Value::Text(value) => {
                    bytes.push(KIND_TEXT);
                    text(&mut bytes, value);
                }
                Value::Plural { by, forms } => {
                    bytes.push(KIND_PLURAL);
                    text(&mut bytes, by);
                    for form in forms {
                        match form {
                            Some(form) => text(&mut bytes, form),
                            None => bytes.extend_from_slice(&NO_FORM.to_le_bytes()),
                        }
                    }
                }
            }
        }
        bytes
    }

    /// Puts a string in, in place of one at the same key.
    pub fn insert(&mut self, key: Key, value: Value) {
        self.values.insert(key, value);
    }

    /// The string at a key.
    pub fn get(&self, key: Key) -> Option<&Value> {
        self.values.get(&key)
    }

    /// How many strings there are.
    pub fn len(&self) -> usize {
        self.values.len()
    }

    /// Whether there are none.
    pub fn is_empty(&self) -> bool {
        self.values.is_empty()
    }
}

/// Reads [`Strings::read`]'s form a part at a time.
struct Reader<'a> {
    bytes: &'a [u8],
    at: usize,
}

impl<'a> Reader<'a> {
    fn take(&mut self, count: usize) -> AbyssResult<&'a [u8]> {
        let end = self.at.checked_add(count).filter(|&end| end <= self.bytes.len());
        let end = end.ok_or_else(|| {
            AbyssError::InvalidStrings("the strings end in the middle of one".to_owned())
        })?;
        let taken = &self.bytes[self.at..end];
        self.at = end;
        Ok(taken)
    }

    fn number(&mut self) -> AbyssResult<u32> {
        Ok(u32::from_le_bytes(self.take(4)?.try_into().expect("four bytes")))
    }

    fn text(&mut self) -> AbyssResult<&'a str> {
        let length = self.number()? as usize;
        let bytes = self.take(length)?;
        std::str::from_utf8(bytes)
            .map_err(|_| AbyssError::InvalidStrings("a string that is not UTF-8".to_owned()))
    }

    fn form(&mut self) -> AbyssResult<Option<&'a str>> {
        let at = self.at;
        if self.number()? == NO_FORM {
            return Ok(None);
        }
        self.at = at;
        self.text().map(Some)
    }
}

/// The game's languages and their strings, and the language the player uses.
#[derive(Resource, Debug, Default)]
pub struct Localization {
    /// The game's languages, as BCP 47 writes their codes, in the game's order; none while it is off.
    languages: Vec<String>,
    /// The language the game is written in, which every other falls back to.
    default: String,
    /// The language the player uses.
    current: String,
    /// Whether a string missing from the language in use is looked for in those it falls back to;
    /// otherwise it is not found, which shows a game's gaps as it plays.
    falls_back: bool,
    /// Each language's strings, by its code.
    strings: HashMap<String, Strings>,
    /// Each language's plural rules, by its code.
    rules: HashMap<String, Rules>,
    /// Moved on each time the language in use or any strings change: what a text filled from a
    /// string is compared with.
    version: u64,
    /// Which digits numbers are written in.
    digits: Digits,
    /// Whether the game is shown right to left whatever its language: the editor's Pseudo RTL.
    pseudo_right_to_left: bool,
}

impl Localization {
    /// Uses `languages`, `default` among them, keeping the language in use where it is one of them
    /// and the strings of those that are; none turns localization off. A string missing from the
    /// language in use is looked for in those it falls back to where `falls_back` says.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidStrings`] for a code that is none, one twice, or a default the languages
    /// do not have. Nothing changes.
    pub fn configure(
        &mut self,
        languages: &[&str],
        default: &str,
        falls_back: bool,
    ) -> AbyssResult<()> {
        let mut codes: Vec<String> = Vec::with_capacity(languages.len());
        for &code in languages {
            let written = languages::canonical(code).ok_or_else(|| {
                AbyssError::InvalidStrings(format!("{code:?} is no language's code"))
            })?;
            if codes.contains(&written) {
                return Err(AbyssError::InvalidStrings(format!(
                    "{written} is among the languages twice"
                )));
            }
            codes.push(written);
        }
        let default = match codes.is_empty() {
            true => String::new(),
            false => languages::canonical(default)
                .filter(|default| codes.contains(default))
                .ok_or_else(|| {
                    AbyssError::InvalidStrings(format!(
                        "the default, {default:?}, is not among the languages"
                    ))
                })?,
        };

        self.strings.retain(|code, _| codes.contains(code));
        self.rules = codes.iter().map(|code| (code.clone(), Rules::of(code))).collect();
        if !codes.contains(&self.current) {
            self.current = default.clone();
        }
        self.languages = codes;
        self.default = default;
        self.falls_back = falls_back;
        self.version += 1;
        Ok(())
    }

    /// Whether the game has languages.
    pub fn is_enabled(&self) -> bool {
        !self.languages.is_empty()
    }

    /// The game's languages, in its order.
    pub fn languages(&self) -> &[String] {
        &self.languages
    }

    /// The language the game is written in; empty while localization is off.
    pub fn default_language(&self) -> &str {
        &self.default
    }

    /// The language the player uses; empty while localization is off.
    pub fn language(&self) -> &str {
        &self.current
    }

    /// What [`Self::version`] counts.
    pub fn version(&self) -> u64 {
        self.version
    }

    /// Writes numbers in `digits` from now on.
    pub fn set_digits(&mut self, digits: Digits) {
        if digits != self.digits {
            self.digits = digits;
            self.version += 1;
        }
    }

    /// Which digits numbers are written in.
    pub fn digits(&self) -> Digits {
        self.digits
    }

    /// Shows the game right to left whatever its language, as the editor's Pseudo RTL does, or not.
    pub fn set_pseudo_right_to_left(&mut self, on: bool) {
        if on != self.pseudo_right_to_left {
            self.pseudo_right_to_left = on;
            self.version += 1;
        }
    }

    /// Whether the game is shown right to left: its language in use is written so, or Pseudo RTL is on.
    pub fn right_to_left(&self) -> bool {
        self.pseudo_right_to_left
            || (!self.current.is_empty() && format::right_to_left(&self.current))
    }

    /// A value written as the language in use writes it, in the game's digits, by its kind and
    /// `style`; see [`format::value`]. English's while the game is not localized.
    pub fn value(&self, kind: Kind, value: &str, style: &str) -> Option<String> {
        format::value(&self.current, kind, value, style, self.digits)
    }

    /// Uses a language of the game's, by its code in any case.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidStrings`] for a language the game does not have.
    pub fn set_language(&mut self, code: &str) -> AbyssResult<()> {
        let found =
            languages::canonical(code).filter(|code| self.languages.contains(code)).ok_or_else(
                || AbyssError::InvalidStrings(format!("the game has no language {code:?}")),
            )?;
        if found != self.current {
            self.current = found;
            self.version += 1;
        }
        Ok(())
    }

    /// Puts a language's strings in, in place of what it had.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidStrings`] for a language the game does not have.
    pub fn set_strings(&mut self, code: &str, strings: Strings) -> AbyssResult<()> {
        let found =
            languages::canonical(code).filter(|code| self.languages.contains(code)).ok_or_else(
                || AbyssError::InvalidStrings(format!("the game has no language {code:?}")),
            )?;
        self.strings.insert(found, strings);
        self.version += 1;
        Ok(())
    }

    /// A language's strings.
    pub fn strings(&self, code: &str) -> Option<&Strings> {
        self.strings.get(code)
    }

    /// The languages a string is looked for in, in turn: the one in use, then where the game falls
    /// back, its code shortened a part at a time where the game has that language, then the default.
    pub fn chain(&self) -> Vec<&str> {
        if !self.falls_back {
            return self
                .languages
                .iter()
                .filter(|code| **code == self.current)
                .map(String::as_str)
                .collect();
        }
        let mut chain: Vec<&str> = Vec::new();
        let mut code = self.current.as_str();
        loop {
            if let Some(found) = self.languages.iter().find(|language| language.as_str() == code) {
                chain.push(found);
            }
            match code.rfind('-') {
                Some(at) => code = &code[..at],
                None => break,
            }
        }
        if !self.default.is_empty() && !chain.contains(&self.default.as_str()) {
            chain.push(&self.default);
        }
        chain
    }

    /// A string as the player is shown it, and the language it was found in: in the language in use,
    /// else in those it falls back to. None where none of them has it.
    pub fn find(&self, key: Key) -> Option<(&str, &Value)> {
        self.chain()
            .into_iter()
            .find_map(|code| self.strings.get(code)?.get(key).map(|value| (code, value)))
    }

    /// A string filled in with `arguments`, as the player is shown it, each written as the language it
    /// was found in writes its kind of value; see [`fill`]. None where no language it is looked for in
    /// has it.
    pub fn format(&self, key: Key, arguments: &[Argument]) -> Option<String> {
        let (code, value) = self.find(key)?;
        let template = match value {
            Value::Text(text) => text,
            Value::Plural { by, forms } => {
                let number = arguments
                    .iter()
                    .find(|(name, _, _)| *name == &**by)
                    .and_then(|(_, value, _)| Operands::of_text(value));
                let category = match (number, self.rules.get(code)) {
                    (Some(number), Some(rules)) => rules.select(&number),
                    _ => Category::Other,
                };
                forms[category as usize]
                    .as_deref()
                    .or(forms[Category::Other as usize].as_deref())
                    .or_else(|| forms.iter().flatten().next().map(|form| &**form))
                    .unwrap_or_default()
            }
        };
        Some(fill(template, arguments, code, self.digits))
    }

    /// The plural categories a language has, Other last: those a string's forms are written for.
    pub fn categories(code: &str) -> Vec<Category> {
        Rules::of(code).categories()
    }
}

/// A string's text with its arguments in their places, as the language `code` writes them in
/// `digits`: `{name}` gives the argument of that name, written as its kind is, `{name:style}` in a
/// style its kind has (`{price:0.00}`, `{day:date long}`; see [`format::value`]), `{{` and `}}` a
/// brace, and a name no argument has, or a style its kind has not, is left as it is written, so a
/// mistake shows rather than vanishes.
pub fn fill(template: &str, arguments: &[Argument], code: &str, digits: Digits) -> String {
    let mut filled = String::with_capacity(template.len());
    let mut rest = template;
    while let Some(at) = rest.find(['{', '}']) {
        filled.push_str(&rest[..at]);
        let brace = rest.as_bytes()[at];
        rest = &rest[at..];
        if rest.as_bytes().get(1) == Some(&brace) {
            filled.push(brace as char);
            rest = &rest[2..];
            continue;
        }
        let named = (brace == b'{')
            .then(|| rest[1..].find(['{', '}']).filter(|&end| rest.as_bytes()[1 + end] == b'}'))
            .flatten()
            .map(|end| &rest[1..1 + end]);
        let shown = named.and_then(|named| {
            let (name, style) = named.split_once(':').unwrap_or((named, ""));
            let &(_, value, kind) = arguments.iter().find(|(given, _, _)| *given == name)?;
            format::value(code, kind, value, style, digits).map(|shown| (named, shown))
        });
        match shown {
            Some((named, shown)) => {
                filled.push_str(&shown);
                rest = &rest[named.len() + 2..];
            }
            None => {
                filled.push(brace as char);
                rest = &rest[1..];
            }
        }
    }
    filled.push_str(rest);
    filled
}

/// The language the system is set to, as BCP 47 writes it, its encoding and variant left off
/// (`en_US.UTF-8` is `en-US`); none where it does not say, or says no language (`C`).
pub fn system_language() -> Option<String> {
    sys_locale::get_locale().and_then(|locale| {
        languages::canonical(locale.split(['.', '@']).next().unwrap_or_default())
    })
}

#[cfg(test)]
mod tests;
