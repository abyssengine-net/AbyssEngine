//! A game's data encrypted and decrypted, and the platform's random bytes: no world needed. See
//! `abyss_core::encryption`.

use super::*;

/// Encrypts the `length` bytes at `data` with the `key_length` bytes at `key` into the
/// `out_length` bytes at `out`, which are `length` and `abyss_core::encryption::OVERHEAD`.
///
/// # Safety
///
/// `key`, `data` and `out` must each be null with its length zero, or valid for that many bytes,
/// `out` for writing; `out` must not overlap `key` or `data`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_encrypt(
    key: *const u8,
    key_length: u32,
    data: *const u8,
    length: u32,
    out: *mut u8,
    out_length: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let key = unsafe { slice_from(key, key_length, "key") }?;
        // SAFETY: as above.
        let data = unsafe { slice_from(data, length, "data") }?;
        // SAFETY: as above.
        let out = unsafe { slice_out(out, out_length, "out") }?;
        abyss_core::encryption::encrypt(key, data, out)
    })
}

/// Decrypts the `length` bytes at `data`, written by [`abyss_encrypt`], with the `key_length`
/// bytes at `key` into the `out_length` bytes at `out`, which are `length` less
/// `abyss_core::encryption::OVERHEAD`, or none; and whether it could to `out_opened`, 0 for data
/// changed, cut short or encrypted with another key, `out` then zeroed.
///
/// # Safety
///
/// As [`abyss_encrypt`]; `out_opened` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_decrypt(
    key: *const u8,
    key_length: u32,
    data: *const u8,
    length: u32,
    out: *mut u8,
    out_length: u32,
    out_opened: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let key = unsafe { slice_from(key, key_length, "key") }?;
        // SAFETY: as above.
        let data = unsafe { slice_from(data, length, "data") }?;
        // SAFETY: as above.
        let out = unsafe { slice_out(out, out_length, "out") }?;
        let opened = abyss_core::encryption::decrypt(key, data, out)?;
        // SAFETY: as above.
        unsafe { write_out(out_opened, u32::from(opened), "out_opened") }
    })
}

/// Fills the `length` bytes at `out` with random ones from the platform, as unguessable as it
/// makes them: a new key's.
///
/// # Safety
///
/// `out` must be null with `length` zero, or valid for writing `length` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_random_fill(out: *mut u8, length: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let out = unsafe { slice_out(out, length, "out") }?;
        abyss_core::encryption::fill_random(out)
    })
}

/// The `length` bytes at `out` to write to: [`slice_from`]'s counterpart.
///
/// # Safety
///
/// `out` must be null with `length` zero, or valid for writing `length` bytes that nothing else
/// reads or writes while the slice is used.
pub(crate) unsafe fn slice_out<'a>(
    out: *mut u8,
    length: u32,
    name: &'static str,
) -> AbyssResult<&'a mut [u8]> {
    if length == 0 {
        return Ok(&mut []);
    }
    if out.is_null() {
        return Err(AbyssError::NullArgument(name));
    }
    // SAFETY: the caller guarantees `out` is valid for writing `length` bytes, and `length > 0`
    // here.
    Ok(unsafe { slice::from_raw_parts_mut(out, length as usize) })
}
