//! The mouse cursor drawn into a video, as a screen recording shows it: the system's own picture of
//! the cursor it is showing, at its own size in pixels, with the pixel it points with over the place
//! in the Game view's picture the pointer is over. Nothing where the pointer is off the picture, or
//! the game hides or holds it ([`over_picture`]).
//!
//! # The system's picture
//!
//! On Windows, the cursor `GetCursorInfo` says is shown, its bitmaps read through GDI
//! (`record::cursor::windows`); on Linux, X11's, through the XFixes extension, which gives the
//! pixels of the one shown (`record::cursor::x11`). Each is read once a cursor, and kept by the
//! system's name for it ([`Cursors`]). On macOS, AppKit's picture of the cursor on the screen,
//! drawn at the scale of the screen it is on (`record::cursor::mac`); macOS names no cursor, so it
//! is read for each picture. Elsewhere none is read, and nothing is drawn. The three are named, not
//! linked: each is built on its own system alone, where the others are no link.

use std::sync::Arc;

#[cfg(any(windows, target_os = "linux"))]
use std::collections::HashMap;

use bevy_ecs::prelude::*;
use bevy_math::Vec2;
use bevy_window::{CursorGrabMode, CursorOptions, PrimaryWindow, Window};

use crate::input::actions::InputActions;

#[cfg(target_os = "macos")]
mod mac;
#[cfg(test)]
mod tests;
#[cfg(windows)]
mod windows;
#[cfg(target_os = "linux")]
mod x11;

/// A picture of a cursor as the system draws it.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct CursorPicture {
    /// Pixels across.
    pub width: u32,
    /// Pixels down.
    pub height: u32,
    /// The pixel it points with, from its top left.
    pub hot: (u32, u32),
    /// Its pixels, row by row from the top: red, green, blue, and how much of each it covers, its
    /// colors not multiplied by it.
    pub pixels: Vec<[u8; 4]>,
    /// The pixels that turn what is under them into its opposite color, as a Windows cursor of two
    /// colors may (an I-beam over text); empty where none do.
    pub inverts: Vec<bool>,
}

/// A cursor's picture and the pixel of a video's picture it points at.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Placed {
    /// What is drawn.
    pub picture: Arc<CursorPicture>,
    /// The pixel its hot spot goes on, from the top left of the video's picture.
    pub at: (i32, i32),
}

/// The pictures of the cursors the system has shown, read once each, by the system's name for it.
#[derive(Default)]
pub struct Cursors {
    #[cfg(any(windows, target_os = "linux"))]
    read: HashMap<u64, Arc<CursorPicture>>,
    /// Given in place of the system's, for a test.
    #[cfg(test)]
    pub(super) given: Option<Arc<CursorPicture>>,
}

impl Cursors {
    /// The picture of the cursor the system shows now, or `None` where it shows none, or has none
    /// this can read.
    pub fn shown(&mut self) -> Option<Arc<CursorPicture>> {
        #[cfg(test)]
        if let Some(given) = &self.given {
            return Some(given.clone());
        }
        #[cfg(windows)]
        {
            let (name, read) = windows::shown()?;
            Some(self.read.entry(name).or_insert_with(|| Arc::new(read())).clone())
        }
        #[cfg(target_os = "linux")]
        {
            let (name, picture) = x11::shown()?;
            Some(self.read.entry(name).or_insert_with(|| Arc::new(picture)).clone())
        }
        #[cfg(target_os = "macos")]
        {
            mac::shown().map(Arc::new)
        }
        #[cfg(not(any(windows, target_os = "linux", target_os = "macos")))]
        None
    }
}

/// Where the pointer is over the game's picture, as a part of its width and of its height from its
/// top left, each from 0 up to 1; `None` where it is off the picture or out of its window, or the
/// game hides it or holds it still for a camera turned by the mouse, as it is then out of sight.
///
/// The picture is where an editor said the game's is (`InputGate::picture`), and otherwise the
/// whole of the primary window.
pub fn over_picture(world: &mut World) -> Option<Vec2> {
    let picture = world.get_resource::<InputActions>().and_then(|actions| actions.gate().picture);
    let shown = picture.and_then(|picture| picture.window);
    let mut windows =
        world.query::<(Entity, &Window, Option<&CursorOptions>, Has<PrimaryWindow>)>();
    let (_, window, options, _) = windows
        .iter(world)
        .find(|(entity, _, _, primary)| shown.map_or(*primary, |shown| *entity == shown))?;
    if options
        .is_some_and(|options| !options.visible || options.grab_mode == CursorGrabMode::Locked)
    {
        return None;
    }
    let at = window.cursor_position()?;
    let (min, size) =
        picture.map_or((Vec2::ZERO, window.size()), |picture| (picture.min, picture.size));
    let along = (at - min) / size;
    (along.x >= 0.0 && along.y >= 0.0 && along.x < 1.0 && along.y < 1.0).then_some(along)
}

/// Draws a cursor into a picture `width` by `height`, its rows `stride` bytes apart of red, green,
/// blue and alpha: each of its pixels over the one under it as much as it covers it, an inverting
/// one turning it to its opposite; what falls off the picture is left out. The picture's own alpha
/// stays as it is.
pub fn draw(placed: &Placed, bytes: &mut [u8], stride: usize, width: u32, height: u32) {
    let picture = &placed.picture;
    let left = i64::from(placed.at.0) - i64::from(picture.hot.0);
    let top = i64::from(placed.at.1) - i64::from(picture.hot.1);
    for row in 0..picture.height {
        let y = top + i64::from(row);
        if y < 0 || y >= i64::from(height) {
            continue;
        }
        for column in 0..picture.width {
            let x = left + i64::from(column);
            if x < 0 || x >= i64::from(width) {
                continue;
            }
            let index = (row * picture.width + column) as usize;
            let at = y as usize * stride + x as usize * 4;
            let Some(under) = bytes.get_mut(at..at + 3) else {
                continue;
            };
            if picture.inverts.get(index).copied().unwrap_or(false) {
                for channel in under {
                    *channel = 255 - *channel;
                }
                continue;
            }
            let [r, g, b, covers] = picture.pixels[index];
            let covers = u32::from(covers);
            for (channel, over) in under.iter_mut().zip([r, g, b]) {
                let mixed = u32::from(over) * covers + u32::from(*channel) * (255 - covers);
                *channel = ((mixed + 127) / 255) as u8;
            }
        }
    }
}
