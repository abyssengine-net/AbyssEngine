//! A game's icon at the sizes a platform's executable carries it.
//!
//! A game names one image as its icon — a PNG, a JPEG, a BMP, a TGA or a WebP, as a texture may
//! be — and a Windows executable carries it at every size Explorer, the taskbar and the title bar
//! ask for — 256 down to 16 pixels — so a build makes each from it,
//! unless the game gave a size an image of its own. Each is a PNG, which an icon may hold at any
//! size since Windows Vista; the build writes them into the executable (see the editor's
//! `WindowsResources`). A Mac's and an Android app's icon, which each cuts to a shape of its own, is
//! put together of layers; see [`layers`].

pub mod layers;

use std::path::Path;

use image::ImageEncoder;
use image::imageops::FilterType;

use crate::error::{AbyssError, AbyssResult};

/// The image at `source` made into an icon of `size` pixels square: as it is where it is that size
/// already — drawn for it, a pixel at a time — and otherwise scaled to fit, its shape kept, in the
/// middle of a transparent square. Always eight bits a channel with alpha, which every icon reader
/// takes.
///
/// # Errors
///
/// [`AbyssError::InvalidWindowIcon`] for a file that cannot be read or is no image this build
/// decodes, and for a size of nothing or past what an icon holds.
pub fn png(source: &Path, size: u32) -> AbyssResult<Vec<u8>> {
    let square = square(source, size)?;
    let mut written = Vec::new();
    image::codecs::png::PngEncoder::new(&mut written)
        .write_image(square.as_raw(), size, size, image::ExtendedColorType::Rgba8)
        .map_err(|why| refused(source, &why))?;
    Ok(written)
}

/// The same icon as [`png`] makes, as its pixels: `size` by `size`, four bytes each, red first,
/// row by row from the top — what the editor shows it with before a build.
///
/// # Errors
///
/// As [`png`].
pub fn pixels(source: &Path, size: u32) -> AbyssResult<Vec<u8>> {
    Ok(square(source, size)?.into_raw())
}

fn refused(source: &Path, why: &dyn std::fmt::Display) -> AbyssError {
    AbyssError::InvalidWindowIcon(format!("{}: {why}", source.display()))
}

/// The image at `source` made into a square of `size` pixels; see [`png`].
fn square(source: &Path, size: u32) -> AbyssResult<image::RgbaImage> {
    let refused = |why: &dyn std::fmt::Display| refused(source, why);

    if size == 0 || size > 1024 {
        return Err(refused(&format!("{size} pixels is no icon's size")));
    }

    // Its format from its name, then from what it starts with, as a texture's source is read: a
    // TGA has no signature to find, and a file misnamed is still read as what it is.
    let image = image::ImageReader::open(source)
        .and_then(|reader| reader.with_guessed_format())
        .map_err(|why| refused(&why))?
        .decode()
        .map_err(|why| refused(&why))?
        .to_rgba8();

    Ok(if image.width() == size && image.height() == size {
        image
    } else {
        let longest = image.width().max(image.height()) as f32;
        let scaled =
            |side: u32| ((side as f32 * size as f32 / longest).round() as u32).clamp(1, size);
        let (width, height) = (scaled(image.width()), scaled(image.height()));

        // Lanczos, as an image shrunk to a few pixels wants: a box filter would gray its edges.
        let resized = image::imageops::resize(&image, width, height, FilterType::Lanczos3);
        let mut square = image::RgbaImage::new(size, size);
        image::imageops::overlay(
            &mut square,
            &resized,
            i64::from((size - width) / 2),
            i64::from((size - height) / 2),
        );
        square
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A PNG of `width` by `height`, its left half red and its right half blue, all opaque.
    fn halves(path: &Path, width: u32, height: u32) {
        let image = image::RgbaImage::from_fn(width, height, |x, _| {
            if x < width / 2 {
                image::Rgba([255, 0, 0, 255])
            } else {
                image::Rgba([0, 0, 255, 255])
            }
        });
        image.save(path).unwrap();
    }

    fn decoded(bytes: &[u8]) -> image::RgbaImage {
        image::load_from_memory_with_format(bytes, image::ImageFormat::Png).unwrap().to_rgba8()
    }

    fn folder(name: &str) -> std::path::PathBuf {
        let root = std::env::temp_dir().join(format!("abyss-icon-{name}-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&root);
        std::fs::create_dir_all(&root).unwrap();
        root
    }

    /// An image drawn at the size asked for is kept pixel for pixel; a bigger one is scaled down to
    /// it, its halves still red and blue.
    #[test]
    fn an_icon_is_kept_at_its_size_and_scaled_to_another() {
        let root = folder("scaled");
        let drawn = root.join("drawn.png");
        halves(&drawn, 16, 16);
        let kept = decoded(&png(&drawn, 16).unwrap());
        assert_eq!(kept, decoded(&std::fs::read(&drawn).unwrap()));

        let big = root.join("big.png");
        halves(&big, 256, 256);
        let small = decoded(&png(&big, 32).unwrap());
        assert_eq!((small.width(), small.height()), (32, 32));
        assert_eq!(small.get_pixel(4, 16)[0], 255);
        assert_eq!(small.get_pixel(28, 16)[2], 255);
        let _ = std::fs::remove_dir_all(&root);
    }

    /// One that is not square keeps its shape, in the middle of a transparent square.
    #[test]
    fn an_icon_that_is_not_square_keeps_its_shape() {
        let root = folder("wide");
        let wide = root.join("wide.png");
        halves(&wide, 64, 32);

        let icon = decoded(&png(&wide, 16).unwrap());
        assert_eq!((icon.width(), icon.height()), (16, 16));
        assert_eq!(icon.get_pixel(8, 1)[3], 0, "above the image, nothing");
        assert_eq!(icon.get_pixel(8, 14)[3], 0, "below it, nothing");
        assert_eq!(icon.get_pixel(2, 8)[3], 255, "the image itself, in the middle");

        // And one taller than it is wide, the other way.
        let tall = root.join("tall.png");
        halves(&tall, 32, 64);
        let icon = decoded(&png(&tall, 16).unwrap());
        assert_eq!(icon.get_pixel(1, 8)[3], 0, "left of the image, nothing");
        assert_eq!(icon.get_pixel(14, 8)[3], 0, "right of it, nothing");
        assert_eq!(icon.get_pixel(8, 2)[3], 255, "the image itself, in the middle");
        let _ = std::fs::remove_dir_all(&root);
    }

    /// Its pixels are the PNG's, four bytes each.
    #[test]
    fn an_icon_s_pixels_are_its_png_s() {
        let root = folder("pixels");
        let big = root.join("big.png");
        halves(&big, 64, 64);

        let pixels = pixels(&big, 24).unwrap();
        assert_eq!(pixels.len(), 24 * 24 * 4);
        assert_eq!(pixels, decoded(&png(&big, 24).unwrap()).into_raw());
        assert!(super::pixels(&big, 0).is_err());
        let _ = std::fs::remove_dir_all(&root);
    }

    /// A JPEG, a BMP and a TGA make an icon as a PNG does, read by their names: a TGA has no
    /// signature to be found by.
    #[test]
    fn an_icon_is_made_from_a_jpeg_a_bmp_or_a_tga() {
        let root = folder("formats");
        let made = image::RgbaImage::from_fn(64, 64, |x, _| {
            if x < 32 { image::Rgba([255, 0, 0, 255]) } else { image::Rgba([0, 0, 255, 255]) }
        });

        for name in ["photo.jpg", "flat.bmp", "old.tga"] {
            let source = root.join(name);
            if name.ends_with(".jpg") {
                image::DynamicImage::ImageRgba8(made.clone()).to_rgb8().save(&source).unwrap();
            } else {
                made.save(&source).unwrap();
            }

            let icon = decoded(&png(&source, 16).unwrap());
            assert_eq!((icon.width(), icon.height()), (16, 16), "{name}");
            assert!(
                icon.get_pixel(2, 8)[0] > 200 && icon.get_pixel(2, 8)[2] < 60,
                "{name}: red on the left"
            );
            assert!(
                icon.get_pixel(13, 8)[2] > 200 && icon.get_pixel(13, 8)[0] < 60,
                "{name}: blue on the right"
            );
        }
        let _ = std::fs::remove_dir_all(&root);
    }

    /// What is no image, and a size no icon has, are refused, saying which file.
    #[test]
    fn what_is_no_icon_is_refused() {
        let root = folder("refused");
        let text = root.join("notes.png");
        std::fs::write(&text, "not an image").unwrap();

        assert!(
            matches!(png(&text, 32), Err(AbyssError::InvalidWindowIcon(why)) if why.contains("notes.png"))
        );
        assert!(png(&root.join("gone.png"), 32).is_err());

        let fine = root.join("fine.png");
        halves(&fine, 8, 8);
        assert!(png(&fine, 0).is_err());
        assert!(png(&fine, 4096).is_err());
        let _ = std::fs::remove_dir_all(&root);
    }
}
