//! CSS's logical properties, whose sides follow the language: `margin-inline-start` is the left
//! margin in English and the right one in Arabic.
//!
//! bevy_flair knows only the physical sides (bevy_flair_core 0.8.1, `src/impls.rs:290-353`), and
//! keeps what a rule sets of them private to the blocks it parses them into
//! (bevy_flair_style 0.8.1, `src/style_block.rs:103-110`). So the engine gives it no new property
//! to resolve while styling; it rewrites a sheet's text as the asset server reads it, before flair
//! parses it ([`physical`]), each logical property renamed to the physical one it maps to. A sheet
//! is read this way for a document shown left to right, and as its right-to-left twin,
//! `menu.rtl.css` beside `menu.css`, for a mirrored one ([`sheet_file`], [`right_to_left_path`]):
//! the same file with its logical sides reversed, and its imports read as twins too. Flair parses
//! plain physical CSS either way, so a later rule overrides an earlier one as on the web, whichever
//! names the side, and what a sheet names by `url()` is the same asset in both.
//!
//! A file whose own name ends in `.rtl.css` is never read as itself: its name is its twin's.

use std::path::{Path, PathBuf};

/// What a stylesheet's right-to-left twin's name ends in.
const TWIN: &str = ".rtl.css";

/// A side of an element as the language reads it.
#[derive(Clone, Copy)]
enum Side {
    Start,
    End,
}

/// Each logical property of one side, and its physical name, `{}` its side: `left` or `right`.
const LONGHANDS: [(&str, &str, Side); 16] = [
    ("margin-inline-start", "margin-{}", Side::Start),
    ("margin-inline-end", "margin-{}", Side::End),
    ("padding-inline-start", "padding-{}", Side::Start),
    ("padding-inline-end", "padding-{}", Side::End),
    ("inset-inline-start", "{}", Side::Start),
    ("inset-inline-end", "{}", Side::End),
    ("border-inline-start", "border-{}", Side::Start),
    ("border-inline-end", "border-{}", Side::End),
    ("border-inline-start-width", "border-{}-width", Side::Start),
    ("border-inline-end-width", "border-{}-width", Side::End),
    ("border-inline-start-color", "border-{}-color", Side::Start),
    ("border-inline-end-color", "border-{}-color", Side::End),
    ("border-start-start-radius", "border-top-{}-radius", Side::Start),
    ("border-start-end-radius", "border-top-{}-radius", Side::End),
    ("border-end-start-radius", "border-bottom-{}-radius", Side::Start),
    ("border-end-end-radius", "border-bottom-{}-radius", Side::End),
];

/// Each logical shorthand of both sides, its first value the start's and its second the end's, one
/// value both; and the physical name, `{}` its side.
const PAIRS: [(&str, &str); 5] = [
    ("margin-inline", "margin-{}"),
    ("padding-inline", "padding-{}"),
    ("inset-inline", "{}"),
    ("border-inline-width", "border-{}-width"),
    ("border-inline-color", "border-{}-color"),
];

/// A logical shorthand whose whole value is each side's: `border-inline: 2px solid red`.
const BOTH: (&str, &str) = ("border-inline", "border-{}");

/// The file a stylesheet's `path` is read from and whether it is read as its right-to-left twin;
/// `None` for what is no stylesheet.
pub(crate) fn sheet_file(path: &Path) -> Option<(PathBuf, bool)> {
    let name = path.file_name()?.to_str()?;
    if let Some(stem) = name.strip_suffix(TWIN) {
        return Some((path.with_file_name(format!("{stem}.css")), true));
    }
    name.ends_with(".css").then(|| (path.to_path_buf(), false))
}

/// The path of the right-to-left twin of the stylesheet at `path`: `ui/menu.css` read as
/// `ui/menu.rtl.css`. A path that is no stylesheet's is as it is.
pub(crate) fn right_to_left_path(path: &str) -> String {
    match path.strip_suffix(".css") {
        Some(stem) if !path.ends_with(TWIN) => format!("{stem}{TWIN}"),
        _ => path.to_owned(),
    }
}

/// The path of the sheet a stylesheet's `path` is read from, a twin's its sheet's:
/// `ui/menu.rtl.css` is `ui/menu.css`.
pub(crate) fn sheet_path(path: &str) -> String {
    match path.strip_suffix(TWIN) {
        Some(stem) => format!("{stem}.css"),
        None => path.to_owned(),
    }
}

/// The text of the stylesheet at `path` as flair parses it: its sheet's file, `read` by its path,
/// with its logical properties physical ones, right to left for a twin.
pub(crate) fn sheet_text(path: &str, read: impl Fn(&str) -> Option<String>) -> Option<String> {
    let sheet = sheet_path(path);
    read(&sheet).map(|text| physical(&text, path.ends_with(TWIN), &sheet))
}

/// The bytes of the stylesheet at `sheet`, by its path as the engine names it, with each logical
/// property its physical one, the start its left, or its right where `right_to_left`; bytes that
/// are no text are as they are. See [`physical`].
pub(crate) fn physical_bytes(bytes: Vec<u8>, right_to_left: bool, sheet: &str) -> Vec<u8> {
    match String::from_utf8(bytes) {
        Ok(text) => physical(&text, right_to_left, sheet).into_bytes(),
        Err(not_text) => not_text.into_bytes(),
    }
}

/// The text of the stylesheet at `sheet`, by its path as the engine names it, with each logical
/// property its physical one: the start's side left, or right where `right_to_left`, and a
/// shorthand of both sides two declarations. Right to left, an `@import`ed sheet is its twin. A
/// `background` that may hold a conic gradient or an image is named as the engine's twin of it,
/// which reads its angles as written and its image as the engine reads one ([`super::conic`]). A
/// web page's `env(safe-area-inset-top)` and the other sides are the variables the engine gives a
/// document's top ([`safe_area`]). Its `@sound` rules are left out, which flair does not read, and
/// a file a sound property names is found from the sheet's folder ([`super::sound`]). Comments and
/// strings, and every other declaration, are as they are.
pub(crate) fn physical(css: &str, right_to_left: bool, sheet: &str) -> String {
    let kept = super::sound::without_sounds(css);
    let css = kept.as_ref();
    let sides = if right_to_left { ("right", "left") } else { ("left", "right") };
    let mut out = String::with_capacity(css.len());
    let mut at = 0;
    // Whether what comes next may be a declaration's name: after `{`, `;` or `}`.
    let mut declaration = true;
    while at < css.len() {
        let rest = &css[at..];
        if let Some(comment) = rest.strip_prefix("/*") {
            let close = comment.find("*/").map_or(rest.len(), |found| found + 4);
            out.push_str(&rest[..close]);
            at += close;
            continue;
        }
        if !declaration
            && !out.ends_with(|letter: char| letter.is_ascii_alphanumeric() || letter == '-')
            && let Some((written, read)) = safe_area(rest)
        {
            out.push_str(&written);
            at += read;
            continue;
        }
        match rest.as_bytes()[0] {
            b'"' | b'\'' => {
                let length = quoted(rest);
                out.push_str(&rest[..length]);
                at += length;
                declaration = false;
            }
            b'{' | b';' | b'}' => {
                out.push_str(&rest[..1]);
                at += 1;
                declaration = true;
            }
            b'@' if right_to_left && rest.starts_with("@import") => {
                let length = statement(rest);
                out.push_str(&imported_twin(&rest[..length]));
                at += length;
                declaration = false;
            }
            byte if byte.is_ascii_whitespace() => {
                out.push_str(&rest[..1]);
                at += 1;
            }
            byte if declaration && (byte.is_ascii_alphabetic() || byte == b'-') => {
                declaration = false;
                let name_length = rest
                    .find(|letter: char| {
                        !(letter.is_ascii_alphanumeric() || letter == '-' || letter == '_')
                    })
                    .unwrap_or(rest.len());
                match logical(rest, name_length, sides, sheet) {
                    Some((written, read)) => {
                        out.push_str(&written);
                        at += read;
                    }
                    None => {
                        out.push_str(&rest[..name_length]);
                        at += name_length;
                    }
                }
            }
            _ => {
                let letter = rest.chars().next().map_or(1, char::len_utf8);
                out.push_str(&rest[..letter]);
                at += letter;
                declaration = false;
            }
        }
    }
    out
}

/// The declaration `rest` starts with, its name `name_length` long, written with physical sides,
/// `sides` the start's and the end's, a `background` named as the engine's twin of it, or a sound's
/// file found from the folder of the sheet at `sheet`; and how much of `rest` it was. `None` for
/// any other declaration, or what is no declaration.
fn logical(
    rest: &str,
    name_length: usize,
    (start, end): (&str, &str),
    sheet: &str,
) -> Option<(String, usize)> {
    let name = &rest[..name_length];
    let colon = name_length + rest[name_length..].find(|letter: char| !letter.is_whitespace())?;
    if !rest[colon..].starts_with(':') {
        return None;
    }
    if let Some((_, physical, on)) = LONGHANDS.iter().find(|(logical, ..)| *logical == name) {
        let side = match on {
            Side::Start => start,
            Side::End => end,
        };
        return Some((physical.replace("{}", side), name_length));
    }
    let value_end = colon + 1 + value_length(&rest[colon + 1..]);
    let value = rest[colon + 1..value_end].trim();
    // To the value's end: the spaces after it are copied as they are.
    let value_end = colon + 1 + rest[colon + 1..value_end].trim_end().len();
    if super::sound::is_sound_property(name) {
        let (file, important) = split_important(value);
        return super::sound::value_found(file, sheet)
            .map(|found| (format!("{name}: {found}{important}"), value_end));
    }
    if let Some(twin) = super::conic::twin(name, value) {
        return Some((twin.to_owned(), name_length));
    }
    let rewritten = with_safe_area(value);
    let value = rewritten.as_str();
    if let Some((_, physical)) = PAIRS.iter().find(|(logical, _)| *logical == name) {
        let (values, important) = split_important(value);
        let words = top_level_words(values);
        let first = words.first().copied().unwrap_or_default();
        let second = words.get(1).copied().unwrap_or(first);
        let written = format!(
            "{}: {first}{important}; {}: {second}{important}",
            physical.replace("{}", start),
            physical.replace("{}", end),
        );
        return Some((written, value_end));
    }
    (name == BOTH.0).then(|| {
        let written = format!(
            "{}: {value}; {}: {value}",
            BOTH.1.replace("{}", start),
            BOTH.1.replace("{}", end)
        );
        (written, value_end)
    })
}

/// The `env()` `rest` starts with, where it names a side of the safe area, as the variable the
/// engine gives a document's top for it (`super::style::compose`), and how much of `rest` it was:
/// `env(safe-area-inset-top)` as `var(--safe-area-inset-top)`. A fallback after a comma is left
/// out: the variable is always there, and flair passes over a `var()` with one
/// (`super::sheet::falls_back`). `None` for anything else, which flair reads as it does.
fn safe_area(rest: &str) -> Option<(String, usize)> {
    let inside = rest.get(..4).filter(|name| name.eq_ignore_ascii_case("env("))?;
    let close = inside.len() + rest[inside.len()..].find(')')?;
    let named = rest[inside.len()..close].split(',').next()?.trim();
    let side = named.strip_prefix(super::style::SAFE_AREA_VARIABLE)?;
    ["top", "right", "bottom", "left"]
        .contains(&side)
        .then(|| (format!("var(--{}{side})", super::style::SAFE_AREA_VARIABLE), close + 1))
}

/// `value` with each `env()` of the safe area in it its variable, as [`safe_area`] writes one: for
/// a declaration written whole, a shorthand's two, which the reading of a sheet does not go
/// through.
fn with_safe_area(value: &str) -> String {
    let mut out = String::with_capacity(value.len());
    let mut at = 0;
    while at < value.len() {
        let rest = &value[at..];
        if !out.ends_with(|letter: char| letter.is_ascii_alphanumeric() || letter == '-')
            && let Some((written, read)) = safe_area(rest)
        {
            out.push_str(&written);
            at += read;
            continue;
        }
        let letter = rest.chars().next().map_or(1, char::len_utf8);
        out.push_str(&rest[..letter]);
        at += letter;
    }
    out
}

/// The length of the string literal `text` starts with, its closing quote included.
fn quoted(text: &str) -> usize {
    let quote = text.as_bytes()[0];
    let mut escaped = false;
    for (index, byte) in text.bytes().enumerate().skip(1) {
        match byte {
            _ if escaped => escaped = false,
            b'\\' => escaped = true,
            _ if byte == quote => return index + 1,
            _ => {}
        }
    }
    text.len()
}

/// The length of the statement `text` starts with, to its `;` included, or to the end.
fn statement(text: &str) -> usize {
    let mut at = 0;
    while at < text.len() {
        let rest = &text[at..];
        match rest.as_bytes()[0] {
            b'"' | b'\'' => at += quoted(rest),
            b';' => return at + 1,
            _ => at += rest.chars().next().map_or(1, char::len_utf8),
        }
    }
    text.len()
}

/// The length of the value `text` starts with: to its declaration's `;` or the `}` closing its
/// rule, neither included, past strings and what parentheses hold.
fn value_length(text: &str) -> usize {
    let mut depth = 0usize;
    let mut at = 0;
    while at < text.len() {
        let rest = &text[at..];
        match rest.as_bytes()[0] {
            b'"' | b'\'' => {
                at += quoted(rest);
                continue;
            }
            b'(' => depth += 1,
            b')' => depth = depth.saturating_sub(1),
            b';' | b'}' if depth == 0 => return at,
            _ => {}
        }
        at += rest.chars().next().map_or(1, char::len_utf8);
    }
    text.len()
}

/// A value and its `!important`, written as it goes after each side's value; none where it has
/// none.
fn split_important(value: &str) -> (&str, &'static str) {
    match value.strip_suffix("!important") {
        Some(rest) => (rest.trim_end(), " !important"),
        None => (value, ""),
    }
}

/// A value's words apart by spaces, a function's parentheses and what they hold one word.
fn top_level_words(value: &str) -> Vec<&str> {
    let mut words = Vec::new();
    let mut depth = 0usize;
    let mut begun: Option<usize> = None;
    for (index, letter) in value.char_indices() {
        match letter {
            '(' => depth += 1,
            ')' => depth = depth.saturating_sub(1),
            _ if letter.is_whitespace() && depth == 0 => {
                if let Some(from) = begun.take() {
                    words.push(&value[from..index]);
                }
                continue;
            }
            _ => {}
        }
        begun.get_or_insert(index);
    }
    if let Some(from) = begun {
        words.push(&value[from..]);
    }
    words
}

/// An `@import` statement with the sheet it names its right-to-left twin.
fn imported_twin(statement: &str) -> String {
    let mut out = String::with_capacity(statement.len() + 4);
    let mut at = 0;
    while at < statement.len() {
        let rest = &statement[at..];
        if matches!(rest.as_bytes()[0], b'"' | b'\'') {
            let length = quoted(rest);
            let quote = &rest[..1];
            let inner = &rest[1..length.saturating_sub(1).max(1)];
            out.push_str(quote);
            out.push_str(&right_to_left_path(inner));
            out.push_str(&rest[length.saturating_sub(1).max(1)..length]);
            at += length;
            continue;
        }
        let letter = rest.chars().next().map_or(1, char::len_utf8);
        out.push_str(&rest[..letter]);
        at += letter;
    }
    out
}

#[cfg(test)]
mod tests;
