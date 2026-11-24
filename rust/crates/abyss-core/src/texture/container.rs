//! A KTX2 file, written: Khronos's container for a texture as the GPU takes it.
//!
//! **The parts are the `ktx2` crate's**, the same crate Bevy's loader reads with (Apache-2.0;
//! 0.5.0): its `Header` and `LevelIndex` serialize themselves, and `dfd::Basic::from_format`
//! builds the data format descriptor a format has, so a format added later — a compressed one —
//! is described correctly with nothing written here. What this module adds is the layout the KTX
//! 2.0 specification gives them: the header, the level index, the descriptor, the key/value data,
//! then each mipmap from the smallest up, each starting at a multiple of its alignment.

use ktx2::dfd::{Basic, Block};
use ktx2::{Format, Header, Index, LevelIndex};

use crate::error::{AbyssError, AbyssResult};

/// What wrote the file, which the specification asks a writer to say.
const WRITER: &str = "Abyss Engine";

/// A KTX2 file holding a 2D texture `width` by `height` in `format`, a 3D texture of `depth`
/// slices that size where `depth` is more than one, or a cube texture of six faces that size where
/// `faces` is six, its mipmaps `levels` from its own size down, each as many bytes as that level
/// of that format takes for every slice or face: one after another in a level, a cube's +X, −X,
/// +Y, −Y, +Z, −Z, as the specification lays them out.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`] for a format the `ktx2` crate cannot describe, or no levels.
pub(crate) fn write(
    width: u32,
    height: u32,
    depth: u32,
    faces: u32,
    format: Format,
    levels: &[Vec<u8>],
) -> AbyssResult<Vec<u8>> {
    if levels.is_empty() {
        return Err(AbyssError::InvalidImage("a texture with no mipmaps has no texels".into()));
    }

    let (descriptor, type_size) = Basic::from_format(format).map_err(|error| {
        AbyssError::InvalidImage(format!("{format:?} has no data format descriptor: {error}"))
    })?;
    let block = Block::Basic(descriptor).to_vec();

    let index_start = Header::LENGTH;
    let descriptor_start = index_start + LevelIndex::LENGTH * levels.len();
    let descriptor_length = 4 + block.len();
    let values = key_value("KTXwriter", WRITER);
    let values_start = descriptor_start + descriptor_length;

    // Each level starts at a multiple of the format's alignment: the least common multiple of its
    // block's bytes and four. Stored smallest first, so a reader streaming the file gets a whole
    // small texture before the large one.
    let alignment = alignment(format);
    let mut at = values_start + values.len();
    let mut placed = vec![(0usize, 0usize); levels.len()];
    for (level, data) in levels.iter().enumerate().rev() {
        at = at.next_multiple_of(alignment);
        placed[level] = (at, data.len());
        at += data.len();
    }

    let header = Header {
        format: Some(format),
        type_size,
        pixel_width: width,
        pixel_height: height,
        // Zero for a flat texture, as the specification asks, which Bevy's loader reads as one.
        pixel_depth: if depth > 1 { depth } else { 0 },
        layer_count: 0,
        face_count: faces,
        level_count: levels.len() as u32,
        supercompression_scheme: None,
        index: Index {
            dfd_byte_offset: descriptor_start as u32,
            dfd_byte_length: descriptor_length as u32,
            kvd_byte_offset: values_start as u32,
            kvd_byte_length: values.len() as u32,
            sgd_byte_offset: 0,
            sgd_byte_length: 0,
        },
    };

    let mut file = Vec::with_capacity(at);
    file.extend_from_slice(&header.as_bytes());
    for &(offset, length) in &placed {
        let entry = LevelIndex {
            byte_offset: offset as u64,
            byte_length: length as u64,
            uncompressed_byte_length: length as u64,
        };
        file.extend_from_slice(&entry.as_bytes());
    }

    file.extend_from_slice(&(descriptor_length as u32).to_le_bytes());
    file.extend_from_slice(&block);
    file.extend_from_slice(&values);

    for (level, data) in levels.iter().enumerate().rev() {
        file.resize(placed[level].0, 0);
        file.extend_from_slice(data);
    }

    Ok(file)
}

/// One key/value entry: its length, the key and the value each ended by a zero byte, padded to a
/// multiple of four.
fn key_value(key: &str, value: &str) -> Vec<u8> {
    let length = key.len() + 1 + value.len() + 1;
    let mut entry = Vec::with_capacity((4 + length).next_multiple_of(4));

    entry.extend_from_slice(&(length as u32).to_le_bytes());
    entry.extend_from_slice(key.as_bytes());
    entry.push(0);
    entry.extend_from_slice(value.as_bytes());
    entry.push(0);
    entry.resize(entry.len().next_multiple_of(4), 0);
    entry
}

/// The alignment a level of `format` starts at: the least common multiple of its block's size in
/// bytes and four.
fn alignment(format: Format) -> usize {
    match format {
        Format::R8G8B8A8_SRGB
        | Format::R8G8B8A8_UNORM
        | Format::R8_UNORM
        | Format::E5B9G9R9_UFLOAT_PACK32 => 4,
        Format::BC1_RGB_SRGB_BLOCK
        | Format::BC1_RGB_UNORM_BLOCK
        | Format::BC1_RGBA_SRGB_BLOCK
        | Format::BC1_RGBA_UNORM_BLOCK
        | Format::BC4_UNORM_BLOCK
        | Format::BC4_SNORM_BLOCK => 8,
        _ => 16,
    }
}
