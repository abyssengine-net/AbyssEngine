//! The engine's log: what the game and the editor say into it, and how a reader reads it back from
//! where it left off.

use super::*;

/// One entry of the engine's log, as [`abyss_log_read`] reports it.
///
/// Crosses by value, so its layout is part of the ABI. The text is not in it: the entry says how
/// long each part is, and the caller's buffer receives them.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct AbyssLogEntry {
    /// Its place in the stream, counting from one; a reader passes it back to read the next.
    pub sequence: u64,
    /// How many entries between the one asked after and this one the engine no longer holds.
    pub missed: u64,
    /// When it was said, in milliseconds since the Unix epoch.
    pub unix_ms: i64,
    /// How serious it is: 0 trace, 1 debug, 2 info, 3 warning, 4 error.
    pub severity: u32,
    /// Bytes of UTF-8 naming who said it, first in the caller's buffer.
    pub target_len: u32,
    /// Bytes of UTF-8 saying what, straight after the target.
    pub message_len: u32,
    /// Always zero.
    pub reserved: u32,
}

/// Says something into the engine's log, as `target`.
///
/// Both strings are UTF-8 of the given length, not NUL-terminated, so a message may hold anything
/// a string can. See `abyss_core::log::write` for where it goes.
///
/// # Safety
///
/// `target` and `message` must each be null with a zero length, or valid for reading that many
/// bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_log_write(
    severity: u32,
    target: *const u8,
    target_len: u32,
    message: *const u8,
    message_len: u32,
) -> i32 {
    guard(|| {
        let severity = abyss_core::log::Severity::from_code(severity)
            .ok_or(AbyssError::UnknownLogSeverity(severity))?;

        // SAFETY: forwarded to the caller's obligations on both pointers.
        let (target, message) = unsafe {
            (
                slice_from(target, target_len, "target")?,
                slice_from(message, message_len, "message")?,
            )
        };
        let target = core::str::from_utf8(target).map_err(|_| AbyssError::InvalidUtf8)?;
        let message = core::str::from_utf8(message).map_err(|_| AbyssError::InvalidUtf8)?;

        abyss_core::log::write(severity, target, message);
        Ok(())
    })
}

/// Reports the sequence number of the newest entry in the log, or zero while there is none.
///
/// A reader that starts from it reads only what is said afterwards.
///
/// # Safety
///
/// `out_sequence` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_log_latest(out_sequence: *mut u64) -> i32 {
    // SAFETY: forwarded to the caller's obligation on `out_sequence`.
    guard(|| unsafe { write_out(out_sequence, abyss_core::log::latest(), "out_sequence") })
}

/// Reads the first entry of the log after `after`.
///
/// Zero reads from the oldest entry the engine still holds. `out_found` is zero once there is
/// nothing newer, and `out_entry` then holds zeroes.
///
/// **The text arrives only if it fits.** The entry is always written, saying how many bytes the
/// target and the message are; they are copied into `text`, target first, when `capacity` holds
/// both. A caller whose buffer was too small grows it and asks again with the same `after` - the
/// entry is still there unless the log has since let go of it, in which case `missed` says so.
///
/// # Safety
///
/// `out_entry` and `out_found` must be valid for writing; `text` must be null, or valid for
/// writing `capacity` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_log_read(
    after: u64,
    out_entry: *mut AbyssLogEntry,
    text: *mut u8,
    capacity: u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        if out_entry.is_null() {
            return Err(AbyssError::NullArgument("out_entry"));
        }

        let read = abyss_core::log::read_after(after, |entry, missed| {
            let target = entry.target.as_bytes();
            let message = entry.message.as_bytes();

            if !text.is_null() && capacity as usize >= target.len() + message.len() {
                // SAFETY: checked against `capacity` immediately above, which the caller guarantees
                // `text` is writable for; the ring's strings cannot overlap a caller's buffer.
                unsafe {
                    ptr::copy_nonoverlapping(target.as_ptr(), text, target.len());
                    ptr::copy_nonoverlapping(
                        message.as_ptr(),
                        text.add(target.len()),
                        message.len(),
                    );
                }
            }

            // Both fit in a `u32`: the target is a module path or a caller's name, and the message
            // is cut to `abyss_core::log::MESSAGE_LIMIT` when it is kept.
            AbyssLogEntry {
                sequence: entry.sequence,
                missed,
                unix_ms: entry.unix_ms,
                severity: entry.severity as u32,
                target_len: target.len() as u32,
                message_len: message.len() as u32,
                reserved: 0,
            }
        });

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_entry, read.unwrap_or_default(), "out_entry")?;
            write_out(out_found, u32::from(read.is_some()), "out_found")
        }
    })
}
