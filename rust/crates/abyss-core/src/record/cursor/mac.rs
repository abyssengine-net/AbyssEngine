//! The cursor macOS shows, read through AppKit: `+[NSCursor currentSystemCursor]` is the one on the
//! screen, which a screen recording shows, whichever application set it (`currentCursor` is this
//! one's alone). Its image is drawn into a Core Graphics bitmap at the scale of the screen the
//! pointer is on, so a Retina screen gives the picture made for it, twice as many pixels each way,
//! and its hot spot, which AppKit gives in points from the image's top left, is scaled the same.
//!
//! # A deprecated call
//!
//! AppKit deprecates `currentSystemCursor`, saying it will always be nil in a future macOS and that
//! a screen capture should show the cursor instead (objc2-app-kit 0.3.2,
//! `src/generated/NSCursor.rs`, from the macOS SDK's `NSCursor.h`). Nothing else gives the cursor
//! on the screen short of capturing the screen, and it still answers on macOS 26. Where it gives
//! nil, the editor's own cursor is drawn: the cursor is drawn only over the Game view, a part of
//! the editor's window, whose cursor is the editor's own while it is in front.
//!
//! # Read every frame
//!
//! macOS names no cursor: each call gives a new `NSCursor`, a new image and new bitmaps, so none of
//! them can key the pictures read. A key made from its pixels costs about what reading it does, as
//! `bitmapData` decodes the image either way (on an M4, 0.17 ms against 0.19 ms for the whole
//! picture at 2x), so it is read again for each picture of the video, on the main thread, as AppKit
//! asks.
//!
//! # Drawn at its size
//!
//! A cursor's image holds a picture for each scale it is made for (the arrow's: 1x, 2x, 5x and
//! 10x). Drawn into a rectangle of exactly the pixels wanted, the image draws the one made for
//! them; `CGImageForProposedRect` with no context does not, and gave the 5x picture when 2x was
//! asked for. The bitmap holds red, green, blue and alpha, the colors multiplied by the alpha, as
//! Core Graphics draws into a bitmap with alpha only so (`kCGImageAlphaPremultipliedLast`), which
//! is undone ([`straight`]).

use objc2::MainThreadMarker;
use objc2::rc::autoreleasepool;
use objc2_app_kit::{NSCursor, NSEvent, NSGraphicsContext, NSScreen};
use objc2_core_foundation::{CGPoint, CGRect, CGSize};
use objc2_core_graphics::{
    CGBitmapContextCreate, CGColorSpace, CGImageAlphaInfo, kCGColorSpaceSRGB,
};

use super::CursorPicture;

/// The most pixels a side of a cursor's picture may have: macOS's largest, its 10x arrow, is 280 by
/// 400, so anything larger is no cursor's.
const LARGEST: f64 = 1024.0;

/// The cursor shown now, at the scale of the screen the pointer is on; `None` off the main thread,
/// where AppKit is not asked.
pub(super) fn shown() -> Option<CursorPicture> {
    let main = MainThreadMarker::new()?;
    autoreleasepool(|_| {
        #[allow(deprecated, reason = "the cursor on the screen; see the module's notes")]
        let cursor = NSCursor::currentSystemCursor().unwrap_or_else(NSCursor::currentCursor);
        picture_of(&cursor, scale_under_pointer(main))
    })
}

/// How many pixels a point is on the screen the pointer is on, or on the main screen where it is on
/// none: 2 on a Retina screen.
fn scale_under_pointer(main: MainThreadMarker) -> f64 {
    let at = NSEvent::mouseLocation();
    let screens = NSScreen::screens(main);
    let under = screens.iter().find(|screen| {
        let frame = screen.frame();
        at.x >= frame.origin.x
            && at.y >= frame.origin.y
            && at.x < frame.origin.x + frame.size.width
            && at.y < frame.origin.y + frame.size.height
    });
    under.or_else(|| NSScreen::mainScreen(main)).map_or(1.0, |screen| screen.backingScaleFactor())
}

/// The picture of `cursor` at `scale` pixels to a point; `None` where its image has no size, as a
/// cursor's has before an application is made, or a bitmap cannot be made for it.
pub(super) fn picture_of(cursor: &NSCursor, scale: f64) -> Option<CursorPicture> {
    let image = cursor.image();
    let size = image.size();
    let (width, height) = ((size.width * scale).round(), (size.height * scale).round());
    if !(1.0..=LARGEST).contains(&width) || !(1.0..=LARGEST).contains(&height) {
        return None;
    }
    #[allow(clippy::cast_possible_truncation, clippy::cast_sign_loss, reason = "1 to LARGEST")]
    let (width, height) = (width as usize, height as usize);

    let mut bytes = vec![0_u8; width * height * 4];
    // SAFETY: a constant Core Graphics defines, read once it is linked.
    let space = CGColorSpace::with_name(Some(unsafe { kCGColorSpaceSRGB }))?;
    // SAFETY: `bytes` holds width x height pixels of four bytes, a row width x 4 bytes, and
    // outlives the context, which is dropped below before they are read.
    let bitmap = unsafe {
        CGBitmapContextCreate(
            bytes.as_mut_ptr().cast(),
            width,
            height,
            8,
            width * 4,
            Some(&space),
            CGImageAlphaInfo::PremultipliedLast.0,
        )
    }?;
    let context = NSGraphicsContext::graphicsContextWithCGContext_flipped(&bitmap, false);
    NSGraphicsContext::saveGraphicsState_class();
    NSGraphicsContext::setCurrentContext(Some(&context));
    #[allow(clippy::cast_precision_loss, reason = "1 to LARGEST")]
    image.drawInRect(CGRect::new(CGPoint::ZERO, CGSize::new(width as f64, height as f64)));
    NSGraphicsContext::restoreGraphicsState_class();
    drop(context);
    drop(bitmap);

    let hot = cursor.hotSpot();
    #[allow(
        clippy::cast_possible_truncation,
        clippy::cast_sign_loss,
        reason = "within the picture"
    )]
    let along =
        |point: f64, side: usize| ((point * scale).floor().max(0.0) as u32).min(side as u32 - 1);
    // A bitmap's rows are top first, the way the image is drawn upright into it.
    let pixels = bytes.as_chunks::<4>().0.iter().map(|&pixel| straight(pixel)).collect();
    #[allow(clippy::cast_possible_truncation, reason = "1 to LARGEST")]
    Some(CursorPicture {
        width: width as u32,
        height: height as u32,
        hot: (along(hot.x, width), along(hot.y, height)),
        pixels,
        inverts: Vec::new(),
    })
}

/// One of Core Graphics' pixels, red, green, blue and alpha, the colors multiplied by the alpha: as
/// the same, the colors not.
pub(super) fn straight([r, g, b, a]: [u8; 4]) -> [u8; 4] {
    if a == 0 {
        return [0, 0, 0, 0];
    }
    let undo =
        |channel: u8| ((u32::from(channel) * 255 + u32::from(a) / 2) / u32::from(a)).min(255) as u8;
    [undo(r), undo(g), undo(b), a]
}
