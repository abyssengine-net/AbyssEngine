//! The cursor X11 shows, read through the XFixes extension: `XFixesGetCursorImage` gives the
//! pixels of the one shown, each an unsigned long holding 32 bits of alpha, red, green and blue,
//! the colors multiplied by the alpha, with a serial number that names that cursor (libXfixes'
//! `Xfixes.h`, `XFixesCursorImage`). Its libraries, Xlib's and XFixes', are loaded as a video
//! that draws the cursor is made, never linked, and the connection it asks over is its own.

use std::ffi::{c_char, c_int, c_short, c_ulong, c_ushort, c_void};
use std::ptr::null;
use std::sync::{Mutex, OnceLock};

use super::CursorPicture;

/// `XFixesCursorImage`, as `Xfixes.h` lays it out.
#[repr(C)]
#[allow(dead_code, reason = "every field laid out as Xfixes.h has it, not every one read")]
struct CursorImage {
    x: c_short,
    y: c_short,
    width: c_ushort,
    height: c_ushort,
    xhot: c_ushort,
    yhot: c_ushort,
    cursor_serial: c_ulong,
    pixels: *const c_ulong,
    atom: c_ulong,
    name: *const c_char,
}

/// The connection to the X server, and the functions asked over it, their libraries kept open.
struct X {
    display: *mut c_void,
    get_cursor_image: unsafe extern "C" fn(*mut c_void) -> *mut CursorImage,
    free: unsafe extern "C" fn(*mut c_void) -> c_int,
    _libraries: [libloading::Library; 2],
}

// SAFETY: the display is asked over under the mutex that holds it alone, one call at a time.
unsafe impl Send for X {}

/// The connection, opened once for the whole process; `None` where there is no X server, or no
/// XFixes on it.
fn x() -> Option<&'static Mutex<X>> {
    static OPENED: OnceLock<Option<Mutex<X>>> = OnceLock::new();
    OPENED.get_or_init(|| open().map(Mutex::new)).as_ref()
}

fn open() -> Option<X> {
    // SAFETY: Xlib's and XFixes' libraries, whose loading runs no code of the caller's.
    let (xlib, xfixes) = unsafe {
        (
            libloading::Library::new("libX11.so.6").ok()?,
            libloading::Library::new("libXfixes.so.3").ok()?,
        )
    };
    // SAFETY: each looked up as the type Xlib.h and Xfixes.h declare it.
    let (open_display, close_display, free, query_extension, get_cursor_image) = unsafe {
        (
            *xlib
                .get::<unsafe extern "C" fn(*const c_char) -> *mut c_void>(b"XOpenDisplay\0")
                .ok()?,
            *xlib.get::<unsafe extern "C" fn(*mut c_void) -> c_int>(b"XCloseDisplay\0").ok()?,
            *xlib.get::<unsafe extern "C" fn(*mut c_void) -> c_int>(b"XFree\0").ok()?,
            *xfixes
                .get::<unsafe extern "C" fn(*mut c_void, *mut c_int, *mut c_int) -> c_int>(
                    b"XFixesQueryExtension\0",
                )
                .ok()?,
            *xfixes
                .get::<unsafe extern "C" fn(*mut c_void) -> *mut CursorImage>(
                    b"XFixesGetCursorImage\0",
                )
                .ok()?,
        )
    };
    // SAFETY: the server DISPLAY names; a null where there is none.
    let display = unsafe { open_display(null()) };
    if display.is_null() {
        return None;
    }
    let (mut event, mut error) = (0, 0);
    // SAFETY: the display just opened, and two ints to write into.
    if unsafe { query_extension(display, &raw mut event, &raw mut error) } == 0 {
        // SAFETY: the display just opened, closed once.
        unsafe { close_display(display) };
        return None;
    }
    Some(X { display, get_cursor_image, free, _libraries: [xlib, xfixes] })
}

/// The cursor shown now: its serial, by which it is kept, and its picture; `None` where there is
/// no X server to ask.
pub(super) fn shown() -> Option<(u64, CursorPicture)> {
    let x = x()?.lock().ok()?;
    // SAFETY: the display this opened, asked over under its lock.
    let image = unsafe { (x.get_cursor_image)(x.display) };
    if image.is_null() {
        return None;
    }
    // SAFETY: what XFixes gave, its pixels width by height, until it is freed below.
    let read = unsafe {
        let image = &*image;
        let count = usize::from(image.width) * usize::from(image.height);
        let pixels = if image.pixels.is_null() || count == 0 {
            &[]
        } else {
            std::slice::from_raw_parts(image.pixels, count)
        };
        (image.cursor_serial, picture_of(image, pixels))
    };
    // SAFETY: XFixes' image, freed once, as Xfixes.h says to.
    unsafe { (x.free)(image.cast()) };
    Some(read)
}

/// A cursor's picture from XFixes' image of it, its colors divided by their alpha again.
fn picture_of(image: &CursorImage, pixels: &[c_ulong]) -> CursorPicture {
    let pixels: Vec<[u8; 4]> = pixels.iter().map(|&pixel| straight(pixel as u32)).collect();
    CursorPicture {
        width: if pixels.is_empty() { 0 } else { u32::from(image.width) },
        height: if pixels.is_empty() { 0 } else { u32::from(image.height) },
        hot: (u32::from(image.xhot), u32::from(image.yhot)),
        pixels,
        inverts: Vec::new(),
    }
}

/// One of XFixes' pixels, alpha, red, green and blue from the top byte down, its colors multiplied
/// by its alpha: as red, green, blue and alpha, the colors not.
pub(super) fn straight(argb: u32) -> [u8; 4] {
    let [a, r, g, b] = argb.to_be_bytes();
    if a == 0 {
        return [0, 0, 0, 0];
    }
    let undo =
        |channel: u8| ((u32::from(channel) * 255 + u32::from(a) / 2) / u32::from(a)).min(255) as u8;
    [undo(r), undo(g), undo(b), a]
}
