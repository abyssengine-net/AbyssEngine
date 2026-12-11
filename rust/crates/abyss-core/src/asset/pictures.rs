//! The pictures a package's importer of files reads and makes: a picture file read as its pixels,
//! four bytes each, and pixels written as a PNG, which the editor then imports as it imports any
//! image file. Off the engine's thread: an importer runs on one of its own.

use std::path::Path;

use crate::{AbyssError, AbyssResult};

/// The size of the picture at `path`, read from what its file says before its pixels.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`] for a file that cannot be read, or is no picture the engine reads.
pub fn size(path: &Path) -> AbyssResult<(u32, u32)> {
    image::ImageReader::open(path)
        .and_then(|reader| reader.with_guessed_format())
        .map_err(|error| refused(path, &error.to_string()))?
        .into_dimensions()
        .map_err(|error| refused(path, &error.to_string()))
}

/// The picture at `path` as its pixels: rows from its top, each pixel red, green, blue and alpha, a
/// byte each, its alpha not multiplied in; with its width and height.
///
/// # Errors
///
/// As [`size`].
pub fn pixels(path: &Path) -> AbyssResult<(u32, u32, Vec<u8>)> {
    let decoded = image::ImageReader::open(path)
        .and_then(|reader| reader.with_guessed_format())
        .map_err(|error| refused(path, &error.to_string()))?
        .decode()
        .map_err(|error| refused(path, &error.to_string()))?
        .into_rgba8();
    Ok((decoded.width(), decoded.height(), decoded.into_raw()))
}

/// Writes `pixels`, `width` by `height` as [`pixels`] gives them, to the file `path` as a PNG,
/// whole or not at all.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`] for a size of none, pixels not four bytes each of it, or a file
/// that cannot be written.
pub fn write_png(path: &Path, width: u32, height: u32, pixels: &[u8]) -> AbyssResult<()> {
    let expected = u64::from(width) * u64::from(height) * 4;
    if width == 0 || height == 0 || pixels.len() as u64 != expected {
        return Err(AbyssError::InvalidImage(format!(
            "{} cannot be written: {width} x {height} pixels are {expected} bytes, not {}",
            path.display(),
            pixels.len()
        )));
    }
    let picture = image::RgbaImage::from_raw(width, height, pixels.to_vec())
        .ok_or_else(|| refused(path, "its pixels do not fill it"))?;
    let partial = path.with_extension("partial");
    picture
        .save_with_format(&partial, image::ImageFormat::Png)
        .and_then(|()| std::fs::rename(&partial, path).map_err(image::ImageError::IoError))
        .map_err(|error| {
            let _ = std::fs::remove_file(&partial);
            AbyssError::InvalidImage(format!("{} cannot be written: {error}", path.display()))
        })
}

fn refused(path: &Path, why: &str) -> AbyssError {
    AbyssError::InvalidImage(format!("{} cannot be read as a picture: {why}", path.display()))
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A picture written is read as it was written, its size read alone first; and one that is no
    /// picture, or pixels that do not fill their size, are refused.
    #[test]
    fn a_picture_written_is_read_back_as_it_was() {
        let folder = std::env::temp_dir().join(format!("abyss-pictures-{}", std::process::id()));
        std::fs::create_dir_all(&folder).expect("a folder");
        let path = folder.join("made.png");
        let written: Vec<u8> = (0..3 * 2 * 4).map(|at| (at * 11) as u8).collect();
        write_png(&path, 3, 2, &written).expect("written");
        assert!(!path.with_extension("partial").exists());

        assert_eq!(size(&path).expect("its size"), (3, 2));
        assert_eq!(pixels(&path).expect("its pixels"), (3, 2, written.clone()));

        assert!(matches!(write_png(&path, 3, 3, &written), Err(AbyssError::InvalidImage(_))));
        assert!(matches!(write_png(&path, 0, 2, &[]), Err(AbyssError::InvalidImage(_))));
        let text = folder.join("words.png");
        std::fs::write(&text, b"not a picture").expect("written");
        assert!(matches!(size(&text), Err(AbyssError::InvalidImage(_))));
        assert!(matches!(pixels(&folder.join("none.png")), Err(AbyssError::InvalidImage(_))));
        let _ = std::fs::remove_dir_all(&folder);
    }
}
