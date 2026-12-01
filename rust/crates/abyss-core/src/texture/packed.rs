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

use image::Rgba32FImage;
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
        let read = image::ImageReader::open(file)
            .and_then(|reader| reader.with_guessed_format())
            .map_err(|error| source_refused(name, file, &error.to_string()))?
            .decode()
            .map_err(|error| source_refused(name, file, &error.to_string()))?;
        decoded.insert(file, read.to_rgba32f());
    }

    let width = decoded.values().map(Rgba32FImage::width).max().unwrap_or(NUMBERS_SIDE);
    let height = decoded.values().map(Rgba32FImage::height).max().unwrap_or(NUMBERS_SIDE);
    for held in decoded.values_mut() {
        if held.dimensions() != (width, height) {
            *held =
                image::imageops::resize(held, width, height, image::imageops::FilterType::Triangle);
        }
    }

    let mut packed = Rgba32FImage::new(width, height);
    for (index, channel) in channels.iter().take(CHANNELS).enumerate() {
        let Some(source) = channel.file.as_deref().and_then(|file| decoded.get(file)) else {
            for texel in packed.pixels_mut() {
                texel.0[index] = channel.value;
            }
            continue;
        };
        for (texel, read) in packed.pixels_mut().zip(source.pixels()) {
            let value = read_channel(read.0, channel.from).clamp(0.0, 1.0);
            texel.0[index] = if channel.invert { 1.0 - value } else { value };
        }
    }
    Ok(packed)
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
