//! The platform's clipboard, which what the editor copies goes to and what it pastes comes from.
//!
//! **Bevy's crate for it**, `bevy_clipboard`, over `arboard`: the clipboard Windows, macOS and X11
//! each keep, read and written as text. So a number copied in the inspector pastes into a text
//! editor, and a line of a stack trace copied in a browser pastes into a name.
//!
//! **One for the whole process, not one for each world.** Bevy keeps its clipboard as a resource and
//! warns against duplicating it between worlds, since two used at once can deadlock on Windows
//! (bevy_clipboard 0.20.1, `src/lib.rs:181-189`); the engine makes an app for every world, so a
//! resource in each would be two as soon as there are two worlds. One is kept here, behind a lock,
//! and made the first time something asks.
//!
//! **Let go of at the end.** On X11 what is copied stays with the program that copied it, which
//! answers whoever pastes it; `arboard` hands it to the desktop's clipboard manager only when its
//! clipboard is dropped (arboard 3.6.1, `src/platform/linux/x11.rs:1082-1099`). A static is never
//! dropped, so [`release`] is what the end of the program calls, or what it copied last goes with
//! it.
//!
//! **Text, and an editor's screenshot.** Anything else on the clipboard, an image, reads as no
//! text, which is what `bevy_clipboard` says a read of content that is not what was asked for comes
//! to (`src/lib.rs:68-72`). A screenshot the editor copies goes there as a picture
//! ([`set_image`], with `bevy_clipboard`'s `image`, which a game is built without), so it pastes
//! into a chat or an image editor; see `crate::capture`.

use std::sync::{Mutex, MutexGuard, PoisonError};

use bevy_clipboard::{Clipboard, ClipboardError};

use crate::error::{AbyssError, AbyssResult};

/// The one clipboard, once something has asked for it; see the module's notes.
static CLIPBOARD: Mutex<Option<Clipboard>> = Mutex::new(None);

/// The text on the clipboard, or `None` when it holds none: nothing, or something that is not text.
///
/// # Errors
///
/// [`AbyssError::ClipboardRefused`], saying why, when the platform would not let it be read: another
/// program has it open, or there is no clipboard to reach, as with no X server.
pub fn text() -> AbyssResult<Option<String>> {
    let mut held = lock();
    let read = held.get_or_insert_with(Clipboard::default).fetch_text().poll_result();
    let read = read.map(|result| settle(&mut held, result));
    what_was_read(read)
}

/// Puts `text` on the clipboard, in place of whatever was there.
///
/// # Errors
///
/// [`AbyssError::ClipboardRefused`], saying why, when the platform would not take it; what was on
/// the clipboard is then still there.
pub fn set_text(text: &str) -> AbyssResult<()> {
    let mut held = lock();
    let written = held.get_or_insert_with(Clipboard::default).set_text(text);
    settle(&mut held, written).map_err(refused)
}

/// Puts a picture on the clipboard, `width` by `height` pixels of `rgba`, four sRGB bytes each, in
/// place of whatever was there.
///
/// # Errors
///
/// [`AbyssError::ClipboardRefused`], saying why, when the platform would not take it, and
/// [`AbyssError::InvalidImage`] for pixels that are not `width` by `height` of them.
#[cfg(feature = "editor")]
pub fn set_image(width: u32, height: u32, rgba: Vec<u8>) -> AbyssResult<()> {
    use bevy_render::render_resource::{Extent3d, TextureDimension, TextureFormat};

    if rgba.len() != width as usize * height as usize * 4 {
        return Err(AbyssError::InvalidImage(format!(
            "{} bytes are not a {width} × {height} picture's",
            rgba.len()
        )));
    }

    let picture = bevy_image::Image::new(
        Extent3d { width, height, depth_or_array_layers: 1 },
        TextureDimension::D2,
        rgba,
        TextureFormat::Rgba8UnormSrgb,
        bevy_asset::RenderAssetUsages::MAIN_WORLD,
    );
    let mut held = lock();
    let written = held.get_or_insert_with(Clipboard::default).set_image(&picture);
    settle(&mut held, written).map_err(refused)
}

/// Lets go of the clipboard: on X11, what was copied is handed to the desktop's clipboard manager
/// where there is one. Anything asked afterwards makes it again.
pub fn release() {
    // Dropped as the statement ends; in a browser nothing is held to let go of.
    lock().take();
}

fn lock() -> MutexGuard<'static, Option<Clipboard>> {
    // A panic under the lock leaves nothing of the engine's half done: what is in it is the
    // platform's.
    CLIPBOARD.lock().unwrap_or_else(PoisonError::into_inner)
}

/// Passes on what a read or a write came to, letting go of a clipboard that could not be reached
/// at all, so the next call tries again: `bevy_clipboard` makes `arboard`'s once, and one it could
/// not make is none from then on (bevy_clipboard 0.20.1, `src/lib.rs:214-226` and `:236-238`).
fn settle<T>(
    held: &mut Option<Clipboard>,
    result: Result<T, ClipboardError>,
) -> Result<T, ClipboardError> {
    if matches!(result, Err(ClipboardError::ClipboardNotSupported)) {
        *held = None;
    }

    result
}

/// What a read comes to: text, no text, or a refusal. `None` is a read not finished, which only a
/// browser's is.
fn what_was_read(read: Option<Result<String, ClipboardError>>) -> AbyssResult<Option<String>> {
    match read {
        Some(Ok(text)) => Ok(Some(text)),
        Some(Err(ClipboardError::ContentNotAvailable | ClipboardError::ConversionFailure))
        | None => Ok(None),
        Some(Err(error)) => Err(refused(error)),
    }
}

fn refused(error: ClipboardError) -> AbyssError {
    AbyssError::ClipboardRefused(error.to_string())
}

#[cfg(test)]
mod tests {
    use super::*;

    // Nothing here writes the clipboard: a test that did would overwrite whatever the person
    // running it had copied. The driven editor copies and pastes through it.

    #[test]
    fn text_is_read_as_it_is() {
        assert_eq!(
            what_was_read(Some(Ok("Vector3(1,2,3)".into()))).unwrap().as_deref(),
            Some("Vector3(1,2,3)")
        );
    }

    /// An image, or nothing at all, is no text rather than a failure: the Paste it grays is not
    /// something that went wrong.
    #[test]
    fn what_is_not_text_is_no_text() {
        assert_eq!(what_was_read(Some(Err(ClipboardError::ContentNotAvailable))).unwrap(), None);
        assert_eq!(what_was_read(Some(Err(ClipboardError::ConversionFailure))).unwrap(), None);
        assert_eq!(what_was_read(None).unwrap(), None);
    }

    /// A clipboard another program is holding is a failure that says so.
    #[test]
    fn a_refusal_says_why() {
        let Err(AbyssError::ClipboardRefused(why)) =
            what_was_read(Some(Err(ClipboardError::ClipboardOccupied)))
        else {
            panic!("a clipboard held elsewhere read as something");
        };
        assert!(why.contains("locked by another process"), "{why}");

        let Err(AbyssError::ClipboardRefused(why)) =
            what_was_read(Some(Err(ClipboardError::ClipboardNotSupported)))
        else {
            panic!("no clipboard read as something");
        };
        assert!(why.contains("no suitable clipboard backend"), "{why}");
    }

    /// A clipboard that could not be reached is made again next time; one that was busy is kept.
    #[test]
    fn a_clipboard_not_reached_is_tried_again() {
        let mut held = Some(Clipboard::default());
        assert!(settle(&mut held, Err::<(), _>(ClipboardError::ClipboardOccupied)).is_err());
        assert!(held.is_some());

        assert!(settle(&mut held, Ok(())).is_ok());
        assert!(held.is_some());

        assert!(settle(&mut held, Err::<(), _>(ClipboardError::ClipboardNotSupported)).is_err());
        assert!(held.is_none());
    }
}
