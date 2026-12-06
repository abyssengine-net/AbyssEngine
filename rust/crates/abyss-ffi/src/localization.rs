//! A game's languages and strings: which it has, each language's strings, the one in use, a string
//! filled in with its arguments, and what the engine knows of languages. See
//! `abyss_core::localization`.

use abyss_core::localization::{Digits, Kind, Localization, Strings, languages, plural};

use super::*;

/// Lines of text, each a language's code: what a list of languages crosses as.
fn lines(text: &str) -> Vec<&str> {
    text.split('\n').filter(|line| !line.is_empty()).collect()
}

/// Uses the languages `languages` names, a code a line, `default` among them, a string missing from
/// the language in use looked for in those it falls back to where `falls_back` is not 0; none turns
/// localization off. See `Localization::configure`.
///
/// # Safety
///
/// See [`abyss_world_create`]; both strings must be null-terminated UTF-8.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_configure(
    world: *mut AbyssWorldHandle,
    languages: *const c_char,
    default: *const c_char,
    falls_back: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let languages = lines(unsafe { text_arg(languages, "languages") }?);
        // SAFETY: as above.
        let default = unsafe { text_arg(default, "default") }?;
        handle.world.localization()?.configure(&languages, default, falls_back != 0)
    })
}

/// Puts the strings of the language `language` in, in place of what it had, from `length` bytes at
/// `bytes` in the form `Strings::read` reads.
///
/// # Safety
///
/// See [`abyss_world_create`]; `language` must be a null-terminated UTF-8 string, and `bytes` null
/// with `length` zero or valid for reading `length` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_set_strings(
    world: *mut AbyssWorldHandle,
    language: *const c_char,
    bytes: *const u8,
    length: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let language = unsafe { text_arg(language, "language") }?;
        // SAFETY: as above.
        let strings = Strings::read(unsafe { bytes_arg(bytes, length, "bytes") }?)?;
        handle.world.localization()?.set_strings(language, strings)
    })
}

/// Uses the game's language `code`. See `Localization::set_language`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `code` must be a null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_set_language(
    world: *mut AbyssWorldHandle,
    code: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let code = unsafe { text_arg(code, "code") }?;
        handle.world.localization()?.set_language(code)
    })
}

/// The language in use, as text in the two-call shape, and how many times the language or any strings
/// have changed into `out_version`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, `out_written`
/// valid for writing a `u32`, and `out_version` for a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_language(
    world: *mut AbyssWorldHandle,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
    out_version: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let localization = handle.world.localization()?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_text(localization.language(), out, capacity, out_written)?;
            write_out(out_version, localization.version(), "out_version")
        }
    })
}

/// Reads the arguments a string is filled in with: how many as a `u32`, then each one's kind as a
/// byte (`Kind`), its name and its value, each a `u32` length and UTF-8.
fn arguments(bytes: &[u8]) -> AbyssResult<Vec<(&str, &str, Kind)>> {
    let refused =
        || AbyssError::InvalidStrings("arguments not in the form they are read in".to_owned());
    let mut at = 0;
    let mut take = |count: usize| -> AbyssResult<&[u8]> {
        let end = at + count;
        let taken = bytes.get(at..end).ok_or_else(refused)?;
        at = end;
        Ok(taken)
    };
    let number = |bytes: &[u8]| u32::from_le_bytes(bytes.try_into().expect("four bytes")) as usize;
    let count = number(take(4)?);
    let mut read = Vec::with_capacity(count.min(bytes.len() / 8));
    for _ in 0..count {
        let kind = Kind::from_u8(take(1)?[0]).ok_or_else(refused)?;
        let name_length = number(take(4)?);
        let name = std::str::from_utf8(take(name_length)?).map_err(|_| refused())?;
        let value_length = number(take(4)?);
        let value = std::str::from_utf8(take(value_length)?).map_err(|_| refused())?;
        read.push((name, value, kind));
    }
    if at != bytes.len() {
        return Err(refused());
    }
    Ok(read)
}

/// Makes an element's text the entry `entry`, named `name`, of the string table `table` (its
/// identity's sixteen bytes, as .NET's `Guid` writes them, as [`abyss_localization_format`] takes
/// one), filled in with `arguments` (`arguments_length` bytes in the form [`arguments`] reads):
/// filled now, and again as the language changes; nothing done where it says that already, so a
/// game may ask it every frame. See `abyss_core::ui::localized`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `table` must be valid for reading sixteen bytes, `name` a
/// null-terminated UTF-8 string, and `arguments` null with `arguments_length` zero or valid for
/// reading that many bytes.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_localize(
    world: *mut AbyssWorldHandle,
    entity: u64,
    table: *const [u8; 16],
    entry: u32,
    name: *const c_char,
    arguments_bytes: *const u8,
    arguments_length: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        if table.is_null() {
            return Err(AbyssError::NullArgument("table"));
        }
        // SAFETY: as above.
        let table = u128::from_le_bytes(unsafe { table.read() });
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        // SAFETY: as above.
        let given =
            arguments(unsafe { bytes_arg(arguments_bytes, arguments_length, "arguments") }?)?;
        handle.world.localize_ui(entity, table, entry, name, &given)
    })
}

/// Writes the localization's version to `out_version`: another number each time the languages,
/// the language in use, the strings or how numbers are written change, so what was written of them
/// before is known to be stale; zero in a world with none.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_version` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_localization_version(
    world: *mut AbyssWorldHandle,
    out_version: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let version = handle.world.localization_version()?;
        // SAFETY: forwarded to the caller's obligation on `out_version`.
        unsafe { write_out(out_version, version, "out_version") }
    })
}

/// Stops filling an element's text from the game's strings: it says what it was written as again.
/// See `abyss_core::ui::localized`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_unlocalize(world: *mut AbyssWorldHandle, entity: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.unlocalize_ui(entity)
    })
}

/// The string of the table whose identity is the 16 bytes at `table` and its entry `entry`, filled
/// in with `arguments` (`arguments_length` bytes in the form [`arguments`] reads), as the player is
/// shown it: its UTF-8 into `out` in the two-call shape, and into `out_found` 1, or 0 where none of
/// the languages it is looked for in has it. See `Localization::format`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `table` must be valid for reading 16 bytes, `arguments` null with
/// `arguments_length` zero or valid for reading that many bytes, `out` null or valid for writing
/// `capacity` bytes, and the other out pointers valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_format(
    world: *mut AbyssWorldHandle,
    table: *const [u8; 16],
    entry: u32,
    arguments_bytes: *const u8,
    arguments_length: u64,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        if table.is_null() {
            return Err(AbyssError::NullArgument("table"));
        }
        // SAFETY: checked non-null; the caller guarantees 16 readable bytes.
        let table = u128::from_le_bytes(unsafe { table.read() });
        // SAFETY: forwarded to the caller's obligations.
        let given =
            arguments(unsafe { bytes_arg(arguments_bytes, arguments_length, "arguments") }?)?;
        let text = handle.world.localization()?.format((table, entry), &given);
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_bytes(
                text.as_deref().unwrap_or_default().as_bytes(),
                out,
                capacity,
                out_written,
            )?;
            write_out(out_found, u32::from(text.is_some()), "out_found")
        }
    })
}

/// The languages the engine knows by name, a line each, its code, English name and own name apart by
/// tabs, as text in the two-call shape. See `abyss_core::localization::languages`.
///
/// # Safety
///
/// `out` must be null or valid for writing `capacity` bytes, and `out_written` valid for writing a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_known(
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        let listed: String = languages::KNOWN
            .iter()
            .map(|known| format!("{}\t{}\t{}\n", known.code, known.english, known.native))
            .collect();
        // SAFETY: forwarded to the caller's obligations.
        unsafe { write_text(&listed, out, capacity, out_written) }
    })
}

/// The language the system is set to, as text in the two-call shape: empty where it does not say.
/// See `abyss_core::localization::system_language`.
///
/// # Safety
///
/// `out` must be null or valid for writing `capacity` bytes, and `out_written` valid for writing a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_system(
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        let system = abyss_core::localization::system_language().unwrap_or_default();
        // SAFETY: forwarded to the caller's obligations.
        unsafe { write_text(&system, out, capacity, out_written) }
    })
}

/// Which of `languages`, a code a line, `wanted` is best given, as its place in them, into
/// `out_index`: -1 where none is of the same language. See `languages::best_match`.
///
/// # Safety
///
/// Both strings must be null-terminated UTF-8, and `out_index` valid for writing an `i32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_best_match(
    wanted: *const c_char,
    languages: *const c_char,
    out_index: *mut i32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let wanted = unsafe { text_arg(wanted, "wanted") }?;
        // SAFETY: as above.
        let given: Vec<String> = lines(unsafe { text_arg(languages, "languages") }?)
            .into_iter()
            .map(str::to_owned)
            .collect();
        let index = languages::best_match(wanted, &given)
            .and_then(|found| given.iter().position(|code| code == found))
            .map_or(-1, |index| index as i32);
        // SAFETY: forwarded to the caller's obligation on `out_index`.
        unsafe { write_out(out_index, index, "out_index") }
    })
}

/// A code as BCP 47 writes it, as text in the two-call shape, and into `out_valid` 1, or 0 where it
/// is no code. See `languages::canonical`.
///
/// # Safety
///
/// `code` must be a null-terminated UTF-8 string, `out` null or valid for writing `capacity` bytes,
/// and both other out pointers valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_canonical(
    code: *const c_char,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
    out_valid: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let written = languages::canonical(unsafe { text_arg(code, "code") }?);
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_text(written.as_deref().unwrap_or_default(), out, capacity, out_written)?;
            write_out(out_valid, u32::from(written.is_some()), "out_valid")
        }
    })
}

/// The plural categories of the language `code` as bits, a bit for each `plural::Category` by its
/// number, into `out_categories`. See `Localization::categories`.
///
/// # Safety
///
/// `code` must be a null-terminated UTF-8 string, and `out_categories` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_categories(
    code: *const c_char,
    out_categories: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let code = unsafe { text_arg(code, "code") }?;
        let bits = Localization::categories(code)
            .into_iter()
            .fold(0u32, |bits, category| bits | 1 << category as u32);
        // SAFETY: forwarded to the caller's obligation on `out_categories`.
        unsafe { write_out(out_categories, bits, "out_categories") }
    })
}

/// The plural category a number written as `number` takes in the language `code`, by its number, into
/// `out_category`; Other's for what is no number. See `plural::Rules::select`.
///
/// # Safety
///
/// Both strings must be null-terminated UTF-8, and `out_category` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_select(
    code: *const c_char,
    number: *const c_char,
    out_category: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let code = unsafe { text_arg(code, "code") }?;
        // SAFETY: as above.
        let number = unsafe { text_arg(number, "number") }?;
        let category = plural::Operands::of_text(number)
            .map_or(plural::Category::Other, |operands| plural::Rules::of(code).select(&operands));
        // SAFETY: forwarded to the caller's obligation on `out_category`.
        unsafe { write_out(out_category, category as u32, "out_category") }
    })
}

/// Says the localized asset at `path` shows the file at `file` from now on, or its default for a
/// null or empty `file`, and has the image, the sound or the font loaded of it show it, in place.
/// See `abyss_core::asset::localized`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string, and `file` null or
/// one.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localized_use(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    file: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        // SAFETY: as above.
        let file = unsafe { optional_text(file) }?;
        handle.world.use_localized(path, (!file.is_empty()).then_some(file))
    })
}

/// Writes numbers in `digits` from now on - 0 each language's as CLDR says, 1 Latin, 2 each
/// language's own - and shows the game right to left whatever its language where
/// `pseudo_right_to_left` is not 0. See `Localization::set_digits`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_set_options(
    world: *mut AbyssWorldHandle,
    digits: u32,
    pseudo_right_to_left: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let digits = Digits::from_u32(digits)
            .ok_or_else(|| AbyssError::InvalidStrings(format!("{digits} names no digits")))?;
        let localization = handle.world.localization()?;
        localization.set_digits(digits);
        localization.set_pseudo_right_to_left(pseudo_right_to_left != 0);
        Ok(())
    })
}

/// Whether the language `code` is written right to left, into `out_right_to_left` as 1 or 0. See
/// `abyss_core::localization::format::right_to_left`.
///
/// # Safety
///
/// `code` must be a null-terminated UTF-8 string, and `out_right_to_left` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_right_to_left(
    code: *const c_char,
    out_right_to_left: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let code = unsafe { text_arg(code, "code") }?;
        let found = languages::canonical(code)
            .is_some_and(|code| abyss_core::localization::format::right_to_left(&code));
        // SAFETY: forwarded to the caller's obligation on `out_right_to_left`.
        unsafe { write_out(out_right_to_left, u32::from(found), "out_right_to_left") }
    })
}

/// A value of the kind `kind` (`Kind`), as text in `value`, written as the language in use writes it
/// in the game's digits, in `style`: its UTF-8 into `out` in the two-call shape, and into `out_found`
/// 1, or 0 for a style its kind has not or a value that is not of its kind. See
/// `Localization::value`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `value` and `style` must be null-terminated UTF-8 strings, `out` null
/// or valid for writing `capacity` bytes, and the other out pointers valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_localization_value(
    world: *mut AbyssWorldHandle,
    kind: u32,
    value: *const c_char,
    style: *const c_char,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let value = unsafe { text_arg(value, "value") }?;
        // SAFETY: as above.
        let style = unsafe { text_arg(style, "style") }?;
        let kind = u8::try_from(kind)
            .ok()
            .and_then(Kind::from_u8)
            .ok_or_else(|| AbyssError::InvalidStrings(format!("{kind} names no kind of value")))?;
        let written = handle.world.localization()?.value(kind, value, style);
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_text(written.as_deref().unwrap_or_default(), out, capacity, out_written)?;
            write_out(out_found, u32::from(written.is_some()), "out_found")
        }
    })
}
