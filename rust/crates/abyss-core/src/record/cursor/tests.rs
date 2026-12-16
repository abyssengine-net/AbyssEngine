//! The cursor drawn into a video: its pixels over a picture's by its hot spot, found over the game's
//! picture as an editor says where that is, and read from the system as it shows it.

use std::sync::Arc;

use bevy_ecs::prelude::*;
use bevy_math::Vec2;
use bevy_window::{CursorGrabMode, CursorOptions, PrimaryWindow, Window, WindowResolution};

use super::{CursorPicture, Placed, draw, over_picture};
use crate::input::actions::{GamePicture, InputActions, InputGate};

/// A picture `width` by `height` all of one gray, its rows `stride` bytes apart, the bytes past
/// each row's pixels 7, as a copy's padding is something.
fn gray(width: usize, height: usize, stride: usize) -> Vec<u8> {
    let mut bytes = vec![7; stride * height];
    for row in bytes.chunks_exact_mut(stride) {
        for pixel in row[..width * 4].as_chunks_mut::<4>().0 {
            pixel.copy_from_slice(&[100, 100, 100, 255]);
        }
    }
    bytes
}

fn pixel(bytes: &[u8], stride: usize, x: usize, y: usize) -> [u8; 4] {
    let at = y * stride + x * 4;
    bytes[at..at + 4].try_into().unwrap()
}

/// Two by two, pointing with its bottom right pixel: red, half-covering blue, nothing, and one that
/// turns what is under it to its opposite.
fn cursor() -> Arc<CursorPicture> {
    Arc::new(CursorPicture {
        width: 2,
        height: 2,
        hot: (1, 1),
        pixels: vec![[255, 0, 0, 255], [0, 0, 255, 128], [0, 0, 0, 0], [0, 0, 0, 0]],
        inverts: vec![false, false, false, true],
    })
}

/// Each of a cursor's pixels goes over the picture's as much as it covers it, its hot spot on the
/// pixel it points at, an inverting one turning it to its opposite; nothing of it off the picture
/// is drawn, its alpha and the bytes past each row are left as they were.
#[test]
fn a_cursor_is_drawn_over_a_picture_by_its_hot_spot() {
    let (width, height, stride) = (4, 3, 20);
    let mut bytes = gray(width, height, stride);
    draw(&Placed { picture: cursor(), at: (2, 2) }, &mut bytes, stride, 4, 3);
    assert_eq!(pixel(&bytes, stride, 1, 1), [255, 0, 0, 255], "opaque");
    // (255 x 128 + 100 x 127) / 255, and 100 x 127 / 255, rounded.
    assert_eq!(pixel(&bytes, stride, 2, 1), [50, 50, 178, 255], "half");
    assert_eq!(pixel(&bytes, stride, 1, 2), [100, 100, 100, 255], "transparent");
    assert_eq!(pixel(&bytes, stride, 2, 2), [155, 155, 155, 255], "inverted");
    assert_eq!(pixel(&bytes, stride, 0, 0), [100, 100, 100, 255], "outside it");
    assert!(bytes.chunks_exact(stride).all(|row| row[16..] == [7; 4]), "the padding kept");

    // At the top left corner, only the pixel it points with is on the picture.
    let mut bytes = gray(width, height, stride);
    draw(&Placed { picture: cursor(), at: (0, 0) }, &mut bytes, stride, 4, 3);
    assert_eq!(pixel(&bytes, stride, 0, 0), [155, 155, 155, 255]);
    let changed = (0..height)
        .flat_map(|y| (0..width).map(move |x| (x, y)))
        .filter(|&(x, y)| pixel(&bytes, stride, x, y) != [100, 100, 100, 255])
        .count();
    assert_eq!(changed, 1);

    // Past the bottom right, only its top left pixel is.
    let mut bytes = gray(width, height, stride);
    draw(&Placed { picture: cursor(), at: (4, 3) }, &mut bytes, stride, 4, 3);
    assert_eq!(pixel(&bytes, stride, 3, 2), [255, 0, 0, 255]);
    assert!(bytes.chunks_exact(stride).all(|row| row[16..] == [7; 4]), "nothing past a row");

    // Far off, nothing.
    let mut bytes = gray(width, height, stride);
    draw(&Placed { picture: cursor(), at: (-40, 90) }, &mut bytes, stride, 4, 3);
    assert_eq!(bytes, gray(width, height, stride));
}

/// A world with a primary window 800 by 600, the pointer at `at` over it, and the game's picture
/// where `picture` says, or the whole window.
fn world_with_pointer(at: Option<Vec2>, picture: Option<GamePicture>) -> (World, Entity) {
    let mut world = World::new();
    let mut window = Window { resolution: WindowResolution::new(800, 600), ..Window::default() };
    window.set_cursor_position(at);
    let entity = world.spawn((window, CursorOptions::default(), PrimaryWindow)).id();
    let mut actions = InputActions::default();
    actions.set_gate(InputGate { picture, ..InputGate::default() });
    world.insert_resource(actions);
    (world, entity)
}

/// The pointer is found over the game's picture as a part of its width and height from its top
/// left: over the whole window where no editor says where the picture is, and over the rectangle an
/// editor says; not off it, out of the window, or while the game hides it or holds it still.
#[test]
fn the_pointer_is_found_over_the_games_picture_where_it_is_seen() {
    let (mut world, _) = world_with_pointer(Some(Vec2::new(200.0, 450.0)), None);
    assert_eq!(over_picture(&mut world), Some(Vec2::new(0.25, 0.75)));

    // In an editor's Game view: 400 by 200 at 100, 50.
    let panel = |window| GamePicture {
        window,
        min: Vec2::new(100.0, 50.0),
        size: Vec2::new(400.0, 200.0),
        game: Vec2::new(1920.0, 1080.0),
    };
    let (mut world, window) = world_with_pointer(Some(Vec2::new(200.0, 200.0)), Some(panel(None)));
    assert_eq!(over_picture(&mut world), Some(Vec2::new(0.25, 0.75)));
    let mut actions = world.resource_mut::<InputActions>();
    actions.set_gate(InputGate { picture: Some(panel(Some(window))), ..InputGate::default() });
    assert_eq!(over_picture(&mut world), Some(Vec2::new(0.25, 0.75)), "its window named");

    for off in [Vec2::new(99.0, 100.0), Vec2::new(500.0, 100.0), Vec2::new(200.0, 250.0)] {
        world.get_mut::<Window>(window).unwrap().set_cursor_position(Some(off));
        assert_eq!(over_picture(&mut world), None, "{off} is off the picture");
    }
    world.get_mut::<Window>(window).unwrap().set_cursor_position(None);
    assert_eq!(over_picture(&mut world), None, "out of the window");

    world.get_mut::<Window>(window).unwrap().set_cursor_position(Some(Vec2::new(200.0, 200.0)));
    world.get_mut::<CursorOptions>(window).unwrap().visible = false;
    assert_eq!(over_picture(&mut world), None, "hidden");
    let mut options = world.get_mut::<CursorOptions>(window).unwrap();
    options.visible = true;
    options.grab_mode = CursorGrabMode::Locked;
    assert_eq!(over_picture(&mut world), None, "held still");
    world.get_mut::<CursorOptions>(window).unwrap().grab_mode = CursorGrabMode::Confined;
    assert_eq!(over_picture(&mut world), Some(Vec2::new(0.25, 0.75)), "kept in, and seen");
}

#[cfg(windows)]
mod windows_cursors {
    use windows_sys::Win32::Graphics::Gdi::{CreateBitmap, DeleteObject};
    use windows_sys::Win32::UI::WindowsAndMessaging::{
        CreateCursor, CreateIconIndirect, DestroyCursor, DestroyIcon, ICONINFO, IDC_ARROW,
        LoadCursorW,
    };

    use super::super::windows::picture_of;

    /// A cursor of two colors, 16 by 2, pointing with its third pixel: its top row black, white,
    /// nothing and inverted across its first four pixels, and the rest nothing; its bottom row
    /// nothing.
    #[test]
    fn a_cursor_of_two_colors_is_read_with_the_pixels_it_inverts() {
        // A row of 16 pixels is two bytes, padded to a word. AND set: undrawn; XOR set: white,
        // or inverted where undrawn.
        let and: [u8; 4] = [0b0011_1111, 0xFF, 0xFF, 0xFF];
        let xor: [u8; 4] = [0b0101_0000, 0, 0, 0];
        // SAFETY: planes of 16 by 2 pixels at a bit each, as CreateCursor reads them; the cursor
        // made is destroyed below.
        let cursor =
            unsafe { CreateCursor(0, 2, 0, 16, 2, and.as_ptr().cast(), xor.as_ptr().cast()) };
        assert_ne!(cursor, 0, "the cursor was not made");
        let picture = picture_of(cursor).expect("read");
        // SAFETY: the cursor made above, destroyed once.
        unsafe { DestroyCursor(cursor) };

        assert_eq!((picture.width, picture.height, picture.hot), (16, 2, (2, 0)));
        assert_eq!(
            &picture.pixels[..4],
            &[[0, 0, 0, 255], [255, 255, 255, 255], [0, 0, 0, 0], [0, 0, 0, 0]]
        );
        assert_eq!(&picture.inverts[..4], &[false, false, false, true]);
        assert!(picture.pixels[4..].iter().all(|pixel| pixel[3] == 0), "the rest undrawn");
        assert_eq!(picture.inverts.iter().filter(|inverts| **inverts).count(), 1);
    }

    /// A color cursor is drawn by its pixels' alpha, its colors as they are; one whose alphas are
    /// all zero, by its mask.
    #[test]
    fn a_color_cursor_is_read_by_its_alpha_or_else_its_mask() {
        // Two pixels a row of blue, green, red and alpha: half-covering orange, then nothing.
        let alpha: [u8; 8] = [0, 128, 255, 128, 9, 9, 9, 0];
        let none: [u8; 8] = [0, 128, 255, 0, 9, 9, 9, 0];
        // The mask, a word a row: the second pixel undrawn.
        let mask: [u8; 2] = [0b0100_0000, 0];
        for (color, want) in [
            (alpha, [[255, 128, 0, 128], [9, 9, 9, 0]]),
            (none, [[255, 128, 0, 255], [9, 9, 9, 0]]),
        ] {
            // SAFETY: bitmaps of 2 by 1 pixels made from these bytes, and the cursor made of them,
            // each deleted below.
            let picture = unsafe {
                let color = CreateBitmap(2, 1, 1, 32, color.as_ptr().cast());
                let mask = CreateBitmap(2, 1, 1, 1, mask.as_ptr().cast());
                let info =
                    ICONINFO { fIcon: 0, xHotspot: 1, yHotspot: 0, hbmMask: mask, hbmColor: color };
                let cursor = CreateIconIndirect(&raw const info);
                assert_ne!(cursor, 0, "the cursor was not made");
                let picture = picture_of(cursor).expect("read");
                DestroyIcon(cursor);
                DeleteObject(color);
                DeleteObject(mask);
                picture
            };
            assert_eq!((picture.width, picture.height, picture.hot), (2, 1, (1, 0)));
            assert_eq!(picture.pixels, want);
            assert!(picture.inverts.is_empty());
        }
    }

    /// Windows' own arrow is read, pointing with a pixel of it, some of it drawn.
    #[test]
    fn the_systems_arrow_is_read() {
        // SAFETY: one of the system's shared cursors, which is not destroyed.
        let arrow = unsafe { LoadCursorW(0, IDC_ARROW) };
        let picture = picture_of(arrow).expect("read");
        assert!(
            picture.width >= 16 && picture.height >= 16,
            "{} by {}",
            picture.width,
            picture.height
        );
        assert!(picture.hot.0 < picture.width && picture.hot.1 < picture.height);
        assert_eq!(picture.pixels.len(), (picture.width * picture.height) as usize);
        assert!(picture.pixels.iter().any(|pixel| pixel[3] == 255), "none of it drawn");
        assert!(picture.pixels.iter().any(|pixel| pixel[3] == 0), "all of it drawn");
    }
}

#[cfg(target_os = "linux")]
mod x11_cursors {
    use super::super::x11::{shown, straight};

    /// XFixes' pixels have their colors multiplied by their alpha, which is undone.
    #[test]
    fn xfixes_pixels_are_divided_by_their_alpha() {
        assert_eq!(straight(0xFF20_4060), [0x20, 0x40, 0x60, 0xFF]);
        assert_eq!(straight(0x8040_2000), [0x80, 0x40, 0x00, 0x80]);
        assert_eq!(straight(0x0000_0000), [0, 0, 0, 0]);
        assert_eq!(straight(0x0002_0304), [0, 0, 0, 0], "no alpha: nothing");
        assert_eq!(straight(0x10FF_FFFF), [255, 255, 255, 0x10], "kept within a byte");
    }

    /// With an X server, the cursor it shows is read, pointing with a pixel of it.
    #[test]
    fn the_cursor_an_x_server_shows_is_read() {
        if std::env::var_os("DISPLAY").is_none() {
            return;
        }
        let (_, picture) = shown().expect("an X server with XFixes shows a cursor");
        assert!(picture.width > 0 && picture.height > 0);
        assert!(picture.hot.0 < picture.width && picture.hot.1 < picture.height);
        assert_eq!(picture.pixels.len(), (picture.width * picture.height) as usize);
    }
}

#[cfg(target_os = "macos")]
mod mac_cursors {
    use objc2_app_kit::NSCursor;

    use super::super::mac::{picture_of, straight};

    /// Core Graphics' pixels have their colors multiplied by their alpha, which is undone.
    #[test]
    fn core_graphics_pixels_are_divided_by_their_alpha() {
        assert_eq!(straight([0x20, 0x40, 0x60, 0xFF]), [0x20, 0x40, 0x60, 0xFF]);
        assert_eq!(straight([0x40, 0x20, 0x00, 0x80]), [0x80, 0x40, 0x00, 0x80]);
        assert_eq!(straight([0, 0, 0, 0]), [0, 0, 0, 0]);
        assert_eq!(straight([2, 3, 4, 0]), [0, 0, 0, 0], "no alpha: nothing");
        assert_eq!(straight([0xFF, 0xFF, 0xFF, 0x10]), [255, 255, 255, 0x10], "kept within a byte");
    }

    /// The cursor on the screen is read through the function the recorder reads it with: at 2x it
    /// is twice as many pixels each way as at 1x, its hot spot scaled with it and inside it, some
    /// of it drawn and some of it clear.
    ///
    /// macOS's arrow itself (`+[NSCursor arrowCursor]`) is nil here: AppKit makes its cursors with
    /// an `NSApplication`, which wants the main thread, and libtest runs each test on a thread of
    /// its own. The cursor the window server shows needs neither; with no window server to ask, as
    /// in a session with no screen, there is nothing to read and nothing is checked.
    #[test]
    fn the_cursor_on_the_screen_is_read() {
        #[allow(deprecated, reason = "what the recorder reads; see record::cursor::mac")]
        let Some(cursor) = NSCursor::currentSystemCursor() else {
            return;
        };
        let one = picture_of(&cursor, 1.0).expect("read at 1x");
        let two = picture_of(&cursor, 2.0).expect("read at 2x");
        assert!(one.width >= 8 && one.height >= 8, "{} by {}", one.width, one.height);
        assert_eq!((two.width, two.height), (one.width * 2, one.height * 2));
        assert!(two.hot.0.abs_diff(one.hot.0 * 2) <= 1 && two.hot.1.abs_diff(one.hot.1 * 2) <= 1);
        for picture in [&one, &two] {
            assert!(picture.hot.0 < picture.width && picture.hot.1 < picture.height);
            assert_eq!(picture.pixels.len(), (picture.width * picture.height) as usize);
            assert!(picture.pixels.iter().any(|pixel| pixel[3] == 255), "none of it drawn");
            assert!(picture.pixels.iter().any(|pixel| pixel[3] == 0), "all of it drawn");
            assert!(picture.inverts.is_empty());
        }
    }
}
