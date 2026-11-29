//! What is asked of the platform with no world: a file put in the trash, the clipboard, a link
//! opened, and a browser asking before the game's page is left.

use super::*;

/// Moves a file or a folder, and everything in it, to the platform's trash: the Recycle Bin on
/// Windows, the Trash elsewhere. See `abyss_core::recycle`.
///
/// `path` is UTF-8 of `path_len` bytes, and has to be a whole path. Fails with the code for
/// [`AbyssError::NotTrashed`] when nothing is there or the platform refused, and then nothing was
/// deleted; the message says why. Needs no world, and waits for the platform, which for a folder
/// of thousands of files is a while.
///
/// # Safety
///
/// `path` must be readable for `path_len` bytes, or null when `path_len` is zero.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_trash_put(path: *const u8, path_len: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on the pointer.
        let path = unsafe { slice_from(path, path_len, "path")? };
        let path = core::str::from_utf8(path).map_err(|_| AbyssError::InvalidUtf8)?;
        abyss_core::recycle::put_in_trash(std::path::Path::new(path))
    })
}

/// Writes the text on the platform's clipboard into `out`, as null-terminated UTF-8. See
/// `abyss_core::clipboard`.
///
/// The same shape as [`abyss_entity_name`]: `out_written` always reports the bytes needed, and
/// `out_found` is zero when the clipboard holds no text - nothing, or an image - which an empty
/// text would otherwise be indistinguishable from. Each call reads the clipboard afresh, so another
/// program can have changed it between the call that asks how long and the one that copies. Fails
/// with the code for [`AbyssError::ClipboardRefused`] when the platform would not let it be read.
/// Needs no world.
///
/// # Safety
///
/// `out` must be null or valid for writing `capacity` bytes, and the out pointers valid for writing
/// a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_clipboard_text(
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        let text = abyss_core::clipboard::text()?;

        // SAFETY: forwarded to the caller's obligations on the pointers.
        unsafe {
            write_text(text.as_deref().unwrap_or_default(), out, capacity, out_written)?;
            write_out(out_found, u32::from(text.is_some()), "out_found")
        }
    })
}

/// Puts `text`, UTF-8 of `text_len` bytes, on the platform's clipboard in place of whatever was
/// there. Fails with the code for [`AbyssError::ClipboardRefused`] when the platform would not take
/// it, and what was there is then still there. Needs no world.
///
/// # Safety
///
/// `text` must be readable for `text_len` bytes, or null when `text_len` is zero.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_clipboard_set_text(text: *const u8, text_len: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on the pointer.
        let text = unsafe { slice_from(text, text_len, "text")? };
        let text = core::str::from_utf8(text).map_err(|_| AbyssError::InvalidUtf8)?;
        abyss_core::clipboard::set_text(text)
    })
}

/// Lets go of the platform's clipboard, which the end of a program does: on X11, what it copied is
/// then handed to the desktop's clipboard manager, and would otherwise go with it. A later call
/// reaches the clipboard again. See `abyss_core::clipboard`.
#[unsafe(no_mangle)]
pub extern "C" fn abyss_clipboard_release() -> i32 {
    guard(|| {
        abyss_core::clipboard::release();
        Ok(())
    })
}

/// Opens `url`, a web page's link: in the system's browser, or in a new tab where the game plays in
/// a browser. Fails with the code for [`AbyssError::InvalidLink`] for what is not an `http` or
/// `https` link naming a site. Needs no world. See `abyss_core::link`.
///
/// # Safety
///
/// `url` must be a valid null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_open_link(url: *const c_char) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `url`.
        let url = unsafe { text_arg(url, "url") }?;
        abyss_core::link::open(url)
    })
}

/// Says whether the browser asks before the game's page is left, `held` nonzero: its tab closed or
/// reloaded. Does nothing outside a browser. Needs no world. See `abyss_core::leave`.
#[unsafe(no_mangle)]
pub extern "C" fn abyss_hold_leave(held: u32) -> i32 {
    guard(|| {
        abyss_core::leave::hold(held != 0);
        Ok(())
    })
}
