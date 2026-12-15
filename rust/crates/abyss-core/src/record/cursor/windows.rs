//! The cursor Windows shows, read through GDI: `GetCursorInfo` names it, and `GetIconInfo` gives
//! its bitmaps - a color one with a mask, or a mask alone for a cursor of two colors - which are
//! read as 32 bits a pixel.
//!
//! What a cursor's mask means (Microsoft's "About Cursors" and "Icons", as `DrawIconEx` draws them):
//! where its AND bit is clear the pixel is drawn, and where it is set what is under it shows; a
//! cursor of two colors has its XOR half under the AND half in the same bitmap, twice as tall, a set
//! XOR bit making a drawn pixel white and an undrawn one turn what is under it to its opposite. A
//! color cursor whose pixels carry an alpha is drawn by that alpha alone, its colors not multiplied
//! by it; one whose alphas are all zero is drawn where its mask says.

use windows_sys::Win32::Foundation::POINT;
use windows_sys::Win32::Graphics::Gdi::{
    BI_RGB, BITMAP, BITMAPINFO, BITMAPINFOHEADER, CreateCompatibleDC, DIB_RGB_COLORS, DeleteDC,
    DeleteObject, GetDIBits, GetObjectW, HBITMAP, RGBQUAD,
};
use windows_sys::Win32::UI::WindowsAndMessaging::{
    CURSOR_SHOWING, CURSORINFO, GetCursorInfo, GetIconInfo, HCURSOR, ICONINFO,
};

use super::CursorPicture;

/// The cursor shown now: its handle, by which it is kept, and what reads its picture; `None` where
/// none is shown, as while Windows hides it as a key is typed.
pub(super) fn shown() -> Option<(u64, impl FnOnce() -> CursorPicture)> {
    let mut info = CURSORINFO {
        cbSize: size_of::<CURSORINFO>() as u32,
        flags: 0,
        hCursor: 0,
        ptScreenPos: POINT { x: 0, y: 0 },
    };
    // SAFETY: a CURSORINFO whose size is said in it, as the call asks.
    let ok = unsafe { GetCursorInfo(&raw mut info) } != 0;
    if !ok || info.flags & CURSOR_SHOWING == 0 || info.hCursor == 0 {
        return None;
    }
    let cursor = info.hCursor;
    Some((cursor as u64, move || picture_of(cursor).unwrap_or_else(empty)))
}

/// A cursor of no pixels, for one whose bitmaps could not be read: drawn as nothing.
fn empty() -> CursorPicture {
    CursorPicture { width: 0, height: 0, hot: (0, 0), pixels: Vec::new(), inverts: Vec::new() }
}

/// The picture of the cursor `cursor`, or `None` where its bitmaps cannot be read.
pub(super) fn picture_of(cursor: HCURSOR) -> Option<CursorPicture> {
    let mut info = ICONINFO { fIcon: 0, xHotspot: 0, yHotspot: 0, hbmMask: 0, hbmColor: 0 };
    // SAFETY: an ICONINFO to write into; the bitmaps it makes are this one's to delete, below.
    if unsafe { GetIconInfo(cursor, &raw mut info) } == 0 {
        return None;
    }
    let read = read(&info);
    for bitmap in [info.hbmMask, info.hbmColor] {
        if bitmap != 0 {
            // SAFETY: a bitmap GetIconInfo made for this call, deleted once.
            unsafe { DeleteObject(bitmap) };
        }
    }
    read
}

/// The picture of a cursor from its bitmaps.
fn read(info: &ICONINFO) -> Option<CursorPicture> {
    let (mask_width, mask_height, mask) = pixels(info.hbmMask)?;
    let hot = (info.xHotspot, info.yHotspot);
    if info.hbmColor == 0 {
        // Two colors: the AND half above the XOR half.
        let height = mask_height / 2;
        let count = (mask_width * height) as usize;
        let (and, xor) = mask.split_at(count);
        let mut pixels = Vec::with_capacity(count);
        let mut inverts = vec![false; count];
        for (index, (and, xor)) in and.iter().zip(xor).enumerate() {
            let (and, xor) = (set(*and), set(*xor));
            pixels.push(match (and, xor) {
                (false, false) => [0, 0, 0, 255],
                (false, true) => [255, 255, 255, 255],
                (true, _) => [0, 0, 0, 0],
            });
            inverts[index] = and && xor;
        }
        if !inverts.contains(&true) {
            inverts.clear();
        }
        return Some(CursorPicture { width: mask_width, height, hot, pixels, inverts });
    }

    let (width, height, color) = pixels(info.hbmColor)?;
    let count = (width * height) as usize;
    let alpha = color.iter().any(|pixel| pixel[3] != 0);
    let pixels = color
        .iter()
        .enumerate()
        .map(|(index, &[b, g, r, a])| {
            let covers = if alpha {
                a
            } else if mask.get(index).is_some_and(|and| set(*and)) {
                0
            } else {
                255
            };
            [r, g, b, covers]
        })
        .collect::<Vec<_>>();
    (pixels.len() == count).then_some(CursorPicture {
        width,
        height,
        hot,
        pixels,
        inverts: Vec::new(),
    })
}

/// Whether a mask's pixel, read at 32 bits, is a set bit: white.
fn set(pixel: [u8; 4]) -> bool {
    pixel[0] != 0
}

/// A bitmap's size and its pixels, row by row from the top, blue, green, red and a fourth byte
/// each, as GDI converts any bitmap to 32 bits a pixel.
fn pixels(bitmap: HBITMAP) -> Option<(u32, u32, Vec<[u8; 4]>)> {
    if bitmap == 0 {
        return None;
    }
    let mut about = BITMAP {
        bmType: 0,
        bmWidth: 0,
        bmHeight: 0,
        bmWidthBytes: 0,
        bmPlanes: 0,
        bmBitsPixel: 0,
        bmBits: std::ptr::null_mut(),
    };
    // SAFETY: a BITMAP to write into, its size said.
    let wrote = unsafe { GetObjectW(bitmap, size_of::<BITMAP>() as i32, (&raw mut about).cast()) };
    if wrote == 0 || about.bmWidth <= 0 || about.bmHeight <= 0 {
        return None;
    }
    let (width, height) = (about.bmWidth.unsigned_abs(), about.bmHeight.unsigned_abs());
    let mut header = BITMAPINFO {
        bmiHeader: BITMAPINFOHEADER {
            biSize: size_of::<BITMAPINFOHEADER>() as u32,
            biWidth: about.bmWidth,
            // Negative: the rows from the top down.
            biHeight: -about.bmHeight,
            biPlanes: 1,
            biBitCount: 32,
            biCompression: BI_RGB,
            biSizeImage: 0,
            biXPelsPerMeter: 0,
            biYPelsPerMeter: 0,
            biClrUsed: 0,
            biClrImportant: 0,
        },
        bmiColors: [RGBQUAD { rgbBlue: 0, rgbGreen: 0, rgbRed: 0, rgbReserved: 0 }],
    };
    let mut pixels = vec![[0u8; 4]; (width * height) as usize];
    // SAFETY: a device context of its own for the conversion, deleted below; the buffer holds
    // `height` rows of `width` pixels at 32 bits, which have no padding.
    let rows = unsafe {
        let context = CreateCompatibleDC(0);
        let rows = GetDIBits(
            context,
            bitmap,
            0,
            height,
            pixels.as_mut_ptr().cast(),
            &raw mut header,
            DIB_RGB_COLORS,
        );
        DeleteDC(context);
        rows
    };
    (rows == height as i32).then_some((width, height, pixels))
}
