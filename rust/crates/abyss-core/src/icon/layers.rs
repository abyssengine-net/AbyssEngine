//! A game's icon composed from layers, as the platforms that cut it to their own shape take it.
//!
//! **macOS** shows an app's icon as the image its bundle holds, and from macOS 26 puts one that
//! is not its rounded plate on a gray plate of its own. So the build lays the layers out on
//! Apple's grid itself, as the editor's own Dock icon does
//! (`dotnet/src/Abyss.Editor.App/MacIcon.cs`): an 824-pixel plate in a 1024-pixel canvas, its
//! sides the superellipse |x|^5 + |y|^5 = 1, a shadow under it, the background filling it and the
//! foreground over it, both clipped by its curve ([`mac`]).
//!
//! From macOS 26 an app's icon may be layers too, which macOS shows with Liquid Glass: an Icon
//! Composer file of the same layers, each the plate's whole ([`mac_layer`]), compiled by Xcode's
//! `actool` where a Mac has it, beside the picture above for the macOS before it.
//!
//! **Android** cuts an adaptive icon to the launcher's own shape itself, from two layers of 108 dp
//! each, the middle 72 dp shown; the build writes each layer at each density ([`android_layer`])
//! and the launcher composes them. [`android_preview`] shows them as a launcher does, clipped by a
//! circle.
//!
//! **iOS** cuts an app's icon to its rounded shape itself, from one opaque 1024-pixel square from
//! which Xcode's `actool` makes every size ([`ios`]); [`ios_preview`] shows it as a home screen
//! does, clipped by the same curve as a Mac's plate.

use std::path::Path;

use image::imageops::FilterType;
use image::{ImageEncoder, Rgba, RgbaImage};

use crate::error::{AbyssError, AbyssResult};

/// A layer under the rest: a color, or an image filling it.
#[derive(Debug, Clone, Copy)]
pub enum Background<'a> {
    /// One color, red, green, blue and alpha.
    Color([u8; 4]),
    /// An image, filling it, its middle kept where its shape is not the layer's.
    Image(&'a Path),
}

/// The Mac's canvas, in pixels: the largest size an app's icon is made at.
const CANVAS: u32 = 1024;

/// The plate on it: a square of this side in its middle, cut by the curve.
const PLATE: u32 = 824;

/// The curve of the plate's sides: |x|^n + |y|^n = 1.
const SQUARENESS: f32 = 5.0;

/// The layers of an adaptive icon, in dp, and the part of them a launcher shows.
const LAYER_DP: u32 = 108;
const SHOWN_DP: u32 = 72;

/// An icon for a Mac app of `size` pixels square, as a PNG: `background` and `foreground` on
/// Apple's plate, its shadow under it.
///
/// # Errors
///
/// [`AbyssError::InvalidWindowIcon`] for an image that cannot be read, or a size of nothing or past
/// 1024.
pub fn mac(
    background: Background<'_>,
    foreground: Option<&Path>,
    size: u32,
) -> AbyssResult<Vec<u8>> {
    encode(&mac_pixels(background, foreground, size)?, Path::new("icon"))
}

/// The same icon as [`mac`], as its pixels: `size` by `size`, four bytes each - what the editor
/// shows it with.
///
/// # Errors
///
/// As [`mac`].
pub fn mac_pixels(
    background: Background<'_>,
    foreground: Option<&Path>,
    size: u32,
) -> AbyssResult<RgbaImage> {
    check(size)?;

    let mut plate = layer(background, PLATE)?;
    if let Some(foreground) = foreground {
        image::imageops::overlay(&mut plate, &fitted(foreground, PLATE)?, 0, 0);
    }

    let mask = squircle(PLATE);
    for (pixel, covered) in plate.pixels_mut().zip(&mask) {
        pixel[3] = (f32::from(pixel[3]) * covered).round() as u8;
    }

    // The shadow: the plate's shape twelve pixels lower, softened, a third dark.
    let mut shadow = RgbaImage::new(CANVAS, CANVAS);
    let inset = (CANVAS - PLATE) / 2;
    for (at, covered) in mask.iter().enumerate() {
        let (x, y) = (at as u32 % PLATE, at as u32 / PLATE);
        shadow.put_pixel(
            x + inset,
            y + inset + 12,
            Rgba([0, 0, 0, (covered * 0.35 * 255.0).round() as u8]),
        );
    }
    let mut canvas = image::imageops::fast_blur(&shadow, 14.0);
    image::imageops::overlay(&mut canvas, &plate, i64::from(inset), i64::from(inset));

    Ok(if size == CANVAS {
        canvas
    } else {
        image::imageops::resize(&canvas, size, size, FilterType::Lanczos3)
    })
}

/// One layer of a Mac app's icon of Apple's newer layers, `size` pixels square, as a PNG, for an
/// Icon Composer file Xcode's `actool` compiles for macOS 26's Liquid Glass: the image at `source`
/// filling it as a background, or fitted in it as a foreground, its shape kept, in its middle - as
/// [`mac`] puts each on the plate, whose whole that file's canvas is, cut by macOS itself.
///
/// # Errors
///
/// As [`mac`].
pub fn mac_layer(source: &Path, size: u32, foreground: bool) -> AbyssResult<Vec<u8>> {
    check(size)?;
    let made =
        if foreground { fitted(source, size)? } else { layer(Background::Image(source), size)? };
    encode(&made, source)
}

/// An icon for an iOS app of `size` pixels square, as a PNG of red, green and blue alone:
/// `background` filling the square and `foreground` over it, over white where they leave it clear.
/// iOS cuts the square to its own rounded shape itself, and an app icon holds no transparency:
/// what is clear in one is shown black on a device, and App Store Connect refuses one with an alpha
/// channel at all, opaque or not (ITMS-90717).
///
/// # Errors
///
/// As [`mac`].
pub fn ios(
    background: Background<'_>,
    foreground: Option<&Path>,
    size: u32,
) -> AbyssResult<Vec<u8>> {
    let opaque =
        image::DynamicImage::ImageRgba8(ios_square(background, foreground, size)?).to_rgb8();
    let mut written = Vec::new();
    image::codecs::png::PngEncoder::new(&mut written)
        .write_image(opaque.as_raw(), size, size, image::ExtendedColorType::Rgb8)
        .map_err(|why| AbyssError::InvalidWindowIcon(format!("icon: {why}")))?;
    Ok(written)
}

/// The same icon as [`ios`] as a home screen shows it, cut by its rounded shape, `size` pixels
/// square, as its pixels: what the editor shows.
///
/// # Errors
///
/// As [`mac`].
pub fn ios_preview(
    background: Background<'_>,
    foreground: Option<&Path>,
    size: u32,
) -> AbyssResult<RgbaImage> {
    let mut square = ios_square(background, foreground, size)?;
    for (pixel, covered) in square.pixels_mut().zip(&squircle(size)) {
        pixel[3] = (covered * 255.0).round() as u8;
    }
    Ok(square)
}

/// The layers of an iOS icon on white, `size` square: the background filling it, the foreground
/// fitted over it.
fn ios_square(
    background: Background<'_>,
    foreground: Option<&Path>,
    size: u32,
) -> AbyssResult<RgbaImage> {
    check(size)?;
    let mut square = RgbaImage::from_pixel(size, size, Rgba([255, 255, 255, 255]));
    image::imageops::overlay(&mut square, &layer(background, size)?, 0, 0);
    if let Some(foreground) = foreground {
        image::imageops::overlay(&mut square, &fitted(foreground, size)?, 0, 0);
    }
    Ok(square)
}

/// One layer of an Android app's adaptive icon, `size` pixels square - its 108 dp at a density - as
/// a PNG: the image at `source` filling it; or, `inset`, shrunk to the 72 dp a launcher shows, its
/// edges carried out to the layer's, as a game's own square icon is put there before it is given
/// layers of its own.
///
/// # Errors
///
/// As [`mac`].
pub fn android_layer(source: &Path, size: u32, inset: bool) -> AbyssResult<Vec<u8>> {
    check(size)?;
    let made =
        if inset { inset_layer(source, size)? } else { layer(Background::Image(source), size)? };
    encode(&made, source)
}

/// An adaptive icon as a launcher shows it, cut by a circle, `size` pixels square: the middle
/// 72 dp of `background` - `inset` as [`android_layer`] puts a game's own icon there - with
/// `foreground` over it.
///
/// # Errors
///
/// As [`mac`].
pub fn android_preview(
    background: Background<'_>,
    inset: bool,
    foreground: Option<&Path>,
    size: u32,
) -> AbyssResult<RgbaImage> {
    check(size)?;

    // The whole layer at the size its shown part is `size`, and that part cut out.
    let whole = size * LAYER_DP / SHOWN_DP;
    let mut layers = match (background, inset) {
        (Background::Image(source), true) => inset_layer(source, whole)?,
        _ => layer(background, whole)?,
    };
    if let Some(foreground) = foreground {
        image::imageops::overlay(&mut layers, &layer(Background::Image(foreground), whole)?, 0, 0);
    }

    let from = (whole - size) / 2;
    let mut shown = image::imageops::crop_imm(&layers, from, from, size, size).to_image();
    let half = size as f32 / 2.0;
    for (x, y, pixel) in shown.enumerate_pixels_mut() {
        let covered = coverage(|u, v| u * u + v * v <= 1.0, x, y, half);
        pixel[3] = (f32::from(pixel[3]) * covered).round() as u8;
    }

    Ok(shown)
}

/// A layer `side` pixels square: a color all over, or an image filling it, its middle kept.
fn layer(background: Background<'_>, side: u32) -> AbyssResult<RgbaImage> {
    Ok(match background {
        Background::Color(color) => RgbaImage::from_pixel(side, side, Rgba(color)),
        Background::Image(source) => {
            image::imageops::resize(&read(source)?, side, side, FilterType::Lanczos3)
        }
    })
}

/// An image fitted in a square `side` pixels, its shape kept, in its middle.
fn fitted(source: &Path, side: u32) -> AbyssResult<RgbaImage> {
    let image = read(source)?;
    let longest = image.width().max(image.height()) as f32;
    let scaled =
        |length: u32| ((length as f32 * side as f32 / longest).round() as u32).clamp(1, side);
    let (width, height) = (scaled(image.width()), scaled(image.height()));
    let resized = image::imageops::resize(&image, width, height, FilterType::Lanczos3);
    let mut square = RgbaImage::new(side, side);
    image::imageops::overlay(
        &mut square,
        &resized,
        i64::from((side - width) / 2),
        i64::from((side - height) / 2),
    );
    Ok(square)
}

/// A layer `size` square with the image at `source` filling its middle 72 dp, the texel at each of
/// its edges carried out to the layer's edge.
fn inset_layer(source: &Path, size: u32) -> AbyssResult<RgbaImage> {
    let shown = (size * SHOWN_DP / LAYER_DP).max(1);
    let middle = image::imageops::resize(&read(source)?, shown, shown, FilterType::Lanczos3);
    let from = (size - shown) / 2;
    Ok(RgbaImage::from_fn(size, size, |x, y| {
        let inside = |at: u32| at.saturating_sub(from).min(shown - 1);
        *middle.get_pixel(inside(x), inside(y))
    }))
}

/// How much of each pixel of a square `side` the superellipse covers, row by row.
fn squircle(side: u32) -> Vec<f32> {
    let half = side as f32 / 2.0;
    (0..side * side)
        .map(|at| {
            coverage(
                |u, v| u.abs().powf(SQUARENESS) + v.abs().powf(SQUARENESS) <= 1.0,
                at % side,
                at / side,
                half,
            )
        })
        .collect()
}

/// How much of pixel (`x`, `y`) of a square whose half is `half` a shape covers, sampled four by
/// four, the shape given in the square's own units, -1 to 1 across.
fn coverage(inside: impl Fn(f32, f32) -> bool, x: u32, y: u32, half: f32) -> f32 {
    let mut covered = 0u32;
    for sy in 0..4 {
        for sx in 0..4 {
            let u = (x as f32 + (sx as f32 + 0.5) / 4.0 - half) / half;
            let v = (y as f32 + (sy as f32 + 0.5) / 4.0 - half) / half;
            covered += u32::from(inside(u, v));
        }
    }
    covered as f32 / 16.0
}

fn check(size: u32) -> AbyssResult<()> {
    if size == 0 || size > CANVAS {
        return Err(AbyssError::InvalidWindowIcon(format!("{size} pixels is no icon's size")));
    }
    Ok(())
}

fn read(source: &Path) -> AbyssResult<RgbaImage> {
    let refused = |why: &dyn std::fmt::Display| {
        AbyssError::InvalidWindowIcon(format!("{}: {why}", source.display()))
    };
    Ok(image::ImageReader::open(source)
        .and_then(|reader| reader.with_guessed_format())
        .map_err(|why| refused(&why))?
        .decode()
        .map_err(|why| refused(&why))?
        .to_rgba8())
}

fn encode(image: &RgbaImage, named: &Path) -> AbyssResult<Vec<u8>> {
    let mut written = Vec::new();
    image::codecs::png::PngEncoder::new(&mut written)
        .write_image(image.as_raw(), image.width(), image.height(), image::ExtendedColorType::Rgba8)
        .map_err(|why| AbyssError::InvalidWindowIcon(format!("{}: {why}", named.display())))?;
    Ok(written)
}

#[cfg(test)]
mod tests;
