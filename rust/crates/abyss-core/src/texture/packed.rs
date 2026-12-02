//! A packed texture: four channels, red, green, blue and alpha, each read from a channel of an
//! image or set to a number, made one image by its import. Bevy's standard material reads a
//! metallic-roughness texture's roughness from its green channel and its metallic from its blue
//! (bevy_pbr 0.20.1, `src/render/pbr_fragment.wesl:363-365`), which tools export as two gray maps.
//!
//! # Numbers as stored
//!
//! A channel takes the number its image holds as it is stored, a byte read as a fraction of 255,
//! never made linear: a map of roughness or occlusion is numbers, and so is what it is packed into.
//! A gray channel of a color image is its luma by Rec. 709's weights, of the numbers stored. An
//! image without alpha reads one for it, and a number outside 0 to 1, as a high dynamic range image
//! holds, is clamped to it before it is inverted.
//!
//! # Size
//!
//! As wide and as tall as the widest and the tallest of its images, a smaller one stretched to it.
//! One of numbers alone is four texels square, one compressed block.
//!
//! # Editor only
//!
//! A channel names its image as a material does, by identity and by path, which only the editor
//! resolves: this reads the files it is given. A built game carries the import, never the file.

#[cfg(test)]
mod tests;

use std::collections::HashMap;
use std::path::{Path, PathBuf};

use image::{ImageEncoder as _, Rgba32FImage};
use serde::Deserialize;

use super::refused;
use crate::error::AbyssResult;

/// How many channels a packed texture has: red, green, blue and alpha.
pub const CHANNELS: usize = 4;

/// The side of a packed texture of numbers alone: one block of the GPU's compressed formats.
pub const NUMBERS_SIDE: u32 = 4;

/// Which channel of its image a packed texture's channel reads.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq, Deserialize)]
#[serde(rename_all = "camelCase")]
pub enum ChannelSource {
    /// Its luma: red, green and blue weighed as Rec. 709 weighs them, which a gray image's are each.
    #[default]
    Gray,
    /// Its red.
    Red,
    /// Its green.
    Green,
    /// Its blue.
    Blue,
    /// Its alpha, one where it has none.
    Alpha,
}

/// One channel of a packed texture, as the editor resolves it.
#[derive(Debug, Clone, PartialEq, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct PackedChannel {
    /// The image it is read from, its whole path; none where it holds its value.
    #[serde(default)]
    pub file: Option<PathBuf>,
    /// Which of the image's channels it reads.
    #[serde(default)]
    pub from: ChannelSource,
    /// Whether what it reads is turned over, one less it: a smoothness map read as roughness.
    #[serde(default)]
    pub invert: bool,
    /// What it holds where it reads no image, from 0 to 1.
    #[serde(default = "one")]
    pub value: f32,
}

fn one() -> f32 {
    1.0
}

/// The channels `json` lists: four, red, green, blue and alpha, in that order.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`](crate::error::AbyssError::InvalidImage) for text that is no list of
/// four channels, or a value outside 0 to 1, naming `name` and why.
pub fn channels(json: &str, name: &Path) -> AbyssResult<Vec<PackedChannel>> {
    let channels: Vec<PackedChannel> = serde_json::from_str(json)
        .map_err(|error| refused(name, &format!("its channels are not said right: {error}")))?;
    if channels.len() != CHANNELS {
        return Err(refused(
            name,
            &format!("a packed texture has {CHANNELS} channels, not {}", channels.len()),
        ));
    }
    if let Some(odd) = channels.iter().find(|channel| !(0.0..=1.0).contains(&channel.value)) {
        return Err(refused(name, &format!("a channel's value is from 0 to 1, not {}", odd.value)));
    }
    Ok(channels)
}

/// The image `channels` make, named `name` in what an error says.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`](crate::error::AbyssError::InvalidImage) for an image that cannot
/// be read or decoded, naming it.
pub fn image(channels: &[PackedChannel], name: &Path) -> AbyssResult<Rgba32FImage> {
    // Each file decoded once, where two channels read it: a map with metallic in its red and
    // smoothness in its alpha.
    let mut decoded: HashMap<&Path, Rgba32FImage> = HashMap::new();
    for file in channels.iter().filter_map(|channel| channel.file.as_deref()) {
        if decoded.contains_key(file) {
            continue;
        }
        let read = decode_file(file).map_err(|why| source_refused(name, file, &why))?;
        decoded.insert(file, read);
    }

    let fills: Vec<Fill<'_>> = channels
        .iter()
        .take(CHANNELS)
        .map(|channel| match channel.file.as_deref().and_then(|file| decoded.get(file)) {
            Some(image) => Fill::Read { image, from: channel.from, invert: channel.invert },
            None => Fill::Value(channel.value),
        })
        .collect();
    Ok(pack(&fills))
}

/// What one channel of a packed texture holds: a channel of an image already decoded, turned over
/// or not, or a number from 0 to 1.
pub(crate) enum Fill<'a> {
    /// What `from` reads of `image`, one less it where `invert`.
    Read {
        /// The image, its numbers as stored.
        image: &'a Rgba32FImage,
        /// Which of its channels.
        from: ChannelSource,
        /// Whether what it reads is turned over.
        invert: bool,
    },
    /// The same number everywhere.
    Value(f32),
}

/// The image `fills` make, red first: as wide and as tall as the widest and the tallest image they
/// read, a smaller one stretched to it, or [`NUMBERS_SIDE`] square where they read none.
pub(crate) fn pack(fills: &[Fill<'_>]) -> Rgba32FImage {
    let read = || {
        fills.iter().filter_map(|fill| match fill {
            Fill::Read { image, .. } => Some(*image),
            Fill::Value(_) => None,
        })
    };
    let width = read().map(Rgba32FImage::width).max().unwrap_or(NUMBERS_SIDE);
    let height = read().map(Rgba32FImage::height).max().unwrap_or(NUMBERS_SIDE);

    let mut packed = Rgba32FImage::new(width, height);
    for (index, fill) in fills.iter().take(CHANNELS).enumerate() {
        match *fill {
            Fill::Value(value) => {
                for texel in packed.pixels_mut() {
                    texel.0[index] = value;
                }
            }
            Fill::Read { image, from, invert } => {
                let stretched;
                let source = if image.dimensions() == (width, height) {
                    image
                } else {
                    stretched = image::imageops::resize(
                        image,
                        width,
                        height,
                        image::imageops::FilterType::Triangle,
                    );
                    &stretched
                };
                for (texel, read) in packed.pixels_mut().zip(source.pixels()) {
                    let value = read_channel(read.0, from).clamp(0.0, 1.0);
                    texel.0[index] = if invert { 1.0 - value } else { value };
                }
            }
        }
    }
    packed
}

/// The image in `file`, its numbers as stored, or why it cannot be read.
pub(crate) fn decode_file(file: &Path) -> Result<Rgba32FImage, String> {
    let read = image::ImageReader::open(file)
        .and_then(|reader| reader.with_guessed_format())
        .map_err(|error| error.to_string())?
        .decode()
        .map_err(|error| error.to_string())?;
    Ok(read.to_rgba32f())
}

/// The image `bytes` hold, its numbers as stored, or why it cannot be read.
pub(crate) fn decode_bytes(bytes: &[u8]) -> Result<Rgba32FImage, String> {
    image::load_from_memory(bytes).map(|read| read.to_rgba32f()).map_err(|error| error.to_string())
}

/// `packed` as the bytes of a PNG of a byte a channel, quickly compressed: what a model carries
/// once its maps are packed, for its import and Extract Materials to read as an image it carried.
pub(crate) fn png(packed: &Rgba32FImage) -> Result<Vec<u8>, String> {
    let bytes: Vec<u8> =
        packed.as_raw().iter().map(|value| (value * 255.0).round() as u8).collect();
    let mut written = Vec::new();
    image::codecs::png::PngEncoder::new_with_quality(
        &mut written,
        image::codecs::png::CompressionType::Fast,
        image::codecs::png::FilterType::Adaptive,
    )
    .write_image(&bytes, packed.width(), packed.height(), image::ExtendedColorType::Rgba8)
    .map_err(|error| error.to_string())?;
    Ok(written)
}

/// What `from` reads of a texel.
fn read_channel([red, green, blue, alpha]: [f32; 4], from: ChannelSource) -> f32 {
    match from {
        ChannelSource::Gray => 0.2126 * red + 0.7152 * green + 0.0722 * blue,
        ChannelSource::Red => red,
        ChannelSource::Green => green,
        ChannelSource::Blue => blue,
        ChannelSource::Alpha => alpha,
    }
}

/// A packed texture refused for an image of its own that cannot be read.
fn source_refused(name: &Path, file: &Path, why: &str) -> crate::error::AbyssError {
    refused(name, &format!("`{}` could not be read: {why}", file.display()))
}
