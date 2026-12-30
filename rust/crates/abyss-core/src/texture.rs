//! A texture imported into the project's cache: scaled to its Max Size, given mipmaps, and written
//! in the GPU's format, beside the project rather than over its source.
//!
//! A PNG is what someone painted, and the editor never writes it. What the GPU gets (at most the
//! texture's Max Size, with every mipmap down to one texel, filtered in linear light) is made from
//! it and kept in the project's `cache` folder, which the editor manages, the Project panel hides,
//! and anyone may delete, since it is regenerated. Bevy's own asset processor writes the same to
//! `imported_assets` (bevy_asset 0.20.1, `src/lib.rs:349`); the engine has its own because the
//! processor would make Bevy's `.meta` files the sidecars, which [`crate::import`] explains the
//! engine does not use.
//!
//! - [`import`]: a source file and its settings in, a KTX2 file out. It depends only on files (no
//!   world, no registry), so the editor runs it on as many threads as it likes, and a built game
//!   never runs it.
//! - [`read`]: an imported file back as an image for the registry to draw with; see
//!   `AssetRegistry::use_imported`.
//! - [`preview`]: one mipmap of an imported file, one channel or all three, small enough for the
//!   Inspector; one slice of a 3D texture's, or [`preview_volume`] for the whole thing seen as a
//!   cube of smoke.
//! - `volume`: a 3D texture's import, its slices cut from a grid in its image.
//! - `noise`: a noise texture's import, its texels generated from its `.noise` file's settings.
//! - `packed`: a packed texture's import, each of its channels read from a channel of an image or
//!   set to a number; see [`import_packed_for`].
//! - `studio`: the light of the room the editor's preview shows a model or a material in.
//!
//! # KTX2
//!
//! Khronos's container, which Bevy's loader reads with its `ktx2` feature (bevy_image 0.20.1,
//! `src/ktx2.rs:30`): a header, the format, and every mipmap. It holds the GPU's compressed formats
//! too, so compressed textures need no format of the engine's own. The header, level index and data
//! format descriptor come from the `ktx2` crate, written as its reader parses them; see
//! [`container`].
//!
//! # Compression
//!
//! An unconfigured texture is block-compressed: four-by-four texel blocks of eight or sixteen
//! bytes, which the GPU keeps as is and decodes while sampling, an eighth of the memory of four
//! bytes per texel for opaque color and a quarter with alpha. [`ImportedFormat`] gives each kind of
//! texture's format. BC1 color uses the engine's own encoder ([`bc1`] says why); Intel's ISPC
//! Texture Compressor encodes the rest through `intel_tex_2`; and `bcdec_rs` decodes them for the
//! preview, which shows what the GPU will draw.
//!
//! Phone GPUs sample none of these: they have ASTC, whose blocks are sixteen bytes whatever their
//! size, from four by four texels up to eight by eight, so the block size sets how much detail is
//! kept. A texture imported for phones ([`ImportGpu::Mobile`], for an Android build) uses the block
//! its Compression or its platform's Format picks ([`ImportedFormat`]), encoded by ARM's astcenc
//! through the engine's `abyss-astcenc`, and decoded by `astc-decode` where its texels are read
//! back, a phone's game included.

#[cfg(feature = "editor")]
mod bc1;
#[cfg(feature = "editor")]
pub(crate) mod container;
#[cfg(feature = "editor")]
pub(crate) mod cube;
#[cfg(feature = "editor")]
pub(crate) mod noise;
#[cfg(feature = "editor")]
pub(crate) mod packed;
#[cfg(feature = "editor")]
mod resample;
#[cfg(feature = "editor")]
pub(crate) mod studio;
#[cfg(feature = "editor")]
pub(crate) mod volume;

#[cfg(feature = "editor")]
pub use volume::preview as preview_volume;

/// The extension of a noise texture's file: settings the editor's import makes the texels of, which
/// nothing reads as an image.
pub const NOISE_EXTENSION: &str = "noise";

/// The extension of a packed texture's file: which images its channels read, which nothing reads
/// as an image.
pub const PACKED_EXTENSION: &str = "texture";

/// Whether the file at `path` is a noise texture's, which only an import makes a texture of.
pub fn is_noise(path: &str) -> bool {
    has_extension(path, NOISE_EXTENSION)
}

/// Whether the file at `path` is a packed texture's, which only an import makes a texture of.
pub fn is_packed(path: &str) -> bool {
    has_extension(path, PACKED_EXTENSION)
}

/// Whether the file at `path` is one only an import makes a texture of, a noise or a packed
/// texture's, which no loader reads.
pub fn is_made(path: &str) -> bool {
    is_noise(path) || is_packed(path)
}

fn has_extension(path: &str, wanted: &str) -> bool {
    Path::new(path)
        .extension()
        .and_then(|extension| extension.to_str())
        .is_some_and(|extension| extension.eq_ignore_ascii_case(wanted))
}

#[cfg(test)]
mod tests;

use std::path::{Path, PathBuf};

use bevy_asset::RenderAssetUsages;
use bevy_image::{CompressedImageFormats, Image, ImageSampler, ImageSamplerDescriptor, ImageType};
use bevy_render::render_resource::{TextureDimension, TextureUsages};

use crate::error::{AbyssError, AbyssResult};
#[cfg(feature = "editor")]
use crate::import::{
    ImageImport, ImportCompression, ImportFilter, ImportFormat, ImportGpu, ImportSettings,
    ImportTarget, ImportTextureType, ImportWrap, TextureTarget,
};

#[cfg(feature = "editor")]
use resample::{Filter, Linear};

// `intel_tex_2`'s ASTC encoder ships as a prebuilt C++ object, which needs C++'s runtime
// (`__gxx_personality_v0`). MSVC and Apple's linkers bring theirs; a Linux link has to be told, or
// an executable with the editor in it - a test's - is not linked, and the editor's library loads
// only where something else brought the runtime, .NET does.
#[cfg(all(feature = "editor", target_os = "linux"))]
#[link(name = "stdc++")]
unsafe extern "C" {}

/// The importer's version: a cache holding a texture imported by any other is imported again.
///
/// Raised whenever what [`import`] makes from the same source and settings changes.
pub const IMPORTER_VERSION: u32 = 1;

/// What the GPU is given of an imported texture.
///
/// The block formats are the ones Direct3D named BC1 to BC7 and Vulkan and wgpu name the same, four
/// by four texels a block, and ASTC's, a phone's, a block of four by four to eight by eight texels
/// in sixteen bytes: the hardware decoding a block as it samples it.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ImportedFormat {
    /// Four bytes a texel, sRGB-encoded color that the hardware decodes.
    Rgba8Srgb = 1,
    /// Four bytes a texel, numbers a shader reads.
    Rgba8 = 2,
    /// One byte a texel, a single channel's numbers.
    R8 = 3,
    /// Eight bytes a block, opaque sRGB color: half a byte a texel.
    Bc1Srgb = 4,
    /// Eight bytes a block, opaque color as numbers.
    Bc1 = 5,
    /// Sixteen bytes a block, sRGB color and its alpha.
    Bc3Srgb = 6,
    /// Sixteen bytes a block, color and alpha as numbers.
    Bc3 = 7,
    /// Eight bytes a block, one channel.
    Bc4 = 8,
    /// Sixteen bytes a block, two channels: a normal map's X and Y, its Z made from them.
    Bc5 = 9,
    /// Sixteen bytes a block, sRGB color and alpha, more of the picture kept than BC3 keeps.
    Bc7Srgb = 10,
    /// Sixteen bytes a block, color and alpha as numbers.
    Bc7 = 11,
    /// Sixteen bytes a block of four by four, sRGB color and alpha: eight bits a texel.
    Astc4x4Srgb = 12,
    /// Sixteen bytes a block of four by four, numbers.
    Astc4x4 = 13,
    /// Sixteen bytes a block of five by five, sRGB color and alpha: 5.12 bits a texel.
    Astc5x5Srgb = 14,
    /// Sixteen bytes a block of five by five, numbers.
    Astc5x5 = 15,
    /// Sixteen bytes a block of six by six, sRGB color and alpha: 3.56 bits a texel.
    Astc6x6Srgb = 16,
    /// Sixteen bytes a block of six by six, numbers.
    Astc6x6 = 17,
    /// Sixteen bytes a block of eight by eight, sRGB color and alpha: two bits a texel.
    Astc8x8Srgb = 18,
    /// Sixteen bytes a block of eight by eight, numbers.
    Astc8x8 = 19,
    /// Four bytes a texel, light as three nine-bit numbers sharing a five-bit exponent, so light
    /// brighter than white is kept: a cubemap's; see `cube`.
    Rgb9e5 = 20,
}

impl ImportedFormat {
    /// The format a texture is imported as: its type and its compression decide it, and whether
    /// any of it is see-through. Each kind takes the format made for the channels it uses: BC1
    /// for color, BC3 with alpha, BC4 for one channel, BC5 for two, which a normal map is once its
    /// Z is made from its X and Y; and BC7 at high quality. CREDITS.md cites where the choice
    /// comes from. **For a phone** ([`ImportGpu::Mobile`]), ASTC, whose block keeps alpha and any
    /// channels alike, with the block [`astc_side`](Self::astc_side) picks; uncompressed as for a
    /// desktop.
    #[cfg(feature = "editor")]
    fn chosen(wanted: &ImageImport, opaque: bool, target: TextureTarget) -> Self {
        let srgb = wanted.srgb();
        let color = |numbers: Self, encoded: Self| if srgb { encoded } else { numbers };

        if target.gpu == ImportGpu::Mobile && wanted.compression != ImportCompression::Uncompressed
        {
            return match Self::astc_side(wanted, target.format) {
                4 => color(Self::Astc4x4, Self::Astc4x4Srgb),
                5 => color(Self::Astc5x5, Self::Astc5x5Srgb),
                6 => color(Self::Astc6x6, Self::Astc6x6Srgb),
                _ => color(Self::Astc8x8, Self::Astc8x8Srgb),
            };
        }

        match (wanted.compression, wanted.texture_type) {
            (ImportCompression::Uncompressed, ImportTextureType::SingleChannel) => Self::R8,
            (ImportCompression::Uncompressed, _) => color(Self::Rgba8, Self::Rgba8Srgb),
            (_, ImportTextureType::SingleChannel) => Self::Bc4,
            (_, ImportTextureType::NormalMap) => Self::Bc5,
            (ImportCompression::HighQuality, _) => color(Self::Bc7, Self::Bc7Srgb),
            _ if opaque => color(Self::Bc1, Self::Bc1Srgb),
            _ => color(Self::Bc3, Self::Bc3Srgb),
        }
    }

    /// The side of the ASTC block a texture imported for a phone takes: the one its Format names,
    /// or else its Compression's - eight at low quality, four at high, and at normal quality six,
    /// or four for a normal map, a sprite and a texture drawn by its nearest texel. A side of six
    /// divides no power of two, so a texture of 1024 is made 1026 for it (see [`whole`]), which a
    /// surface in a scene never shows; a sprite's, a pixel's art and a normal map's sizes are kept,
    /// four dividing them as it divides every size a BC import already rounds to.
    #[cfg(feature = "editor")]
    fn astc_side(wanted: &ImageImport, format: ImportFormat) -> u32 {
        match format {
            ImportFormat::Astc4x4 => 4,
            ImportFormat::Astc5x5 => 5,
            ImportFormat::Astc6x6 => 6,
            ImportFormat::Astc8x8 => 8,
            ImportFormat::Automatic => match wanted.compression {
                ImportCompression::LowQuality => 8,
                ImportCompression::HighQuality => 4,
                _ if matches!(
                    wanted.texture_type,
                    ImportTextureType::NormalMap | ImportTextureType::Sprite
                ) || wanted.filter == ImportFilter::Point =>
                {
                    4
                }
                _ => 6,
            },
        }
    }

    /// The side of the blocks an import's sides are made whole multiples of: none for a texture
    /// kept uncompressed, four for a desktop's BC, the ASTC block's for a phone's.
    #[cfg(feature = "editor")]
    fn side_for(wanted: &ImageImport, target: TextureTarget) -> u32 {
        match (wanted.compression, target.gpu) {
            (ImportCompression::Uncompressed, _) => 1,
            (_, ImportGpu::Mobile) => Self::astc_side(wanted, target.format),
            (_, ImportGpu::Desktop) => 4,
        }
    }

    #[cfg(feature = "editor")]
    fn ktx2(self) -> ktx2::Format {
        match self {
            Self::Rgba8Srgb => ktx2::Format::R8G8B8A8_SRGB,
            Self::Rgba8 => ktx2::Format::R8G8B8A8_UNORM,
            Self::R8 => ktx2::Format::R8_UNORM,
            Self::Bc1Srgb => ktx2::Format::BC1_RGBA_SRGB_BLOCK,
            Self::Bc1 => ktx2::Format::BC1_RGBA_UNORM_BLOCK,
            Self::Bc3Srgb => ktx2::Format::BC3_SRGB_BLOCK,
            Self::Bc3 => ktx2::Format::BC3_UNORM_BLOCK,
            Self::Bc4 => ktx2::Format::BC4_UNORM_BLOCK,
            Self::Bc5 => ktx2::Format::BC5_UNORM_BLOCK,
            Self::Bc7Srgb => ktx2::Format::BC7_SRGB_BLOCK,
            Self::Bc7 => ktx2::Format::BC7_UNORM_BLOCK,
            Self::Astc4x4Srgb => ktx2::Format::ASTC_4x4_SRGB_BLOCK,
            Self::Astc4x4 => ktx2::Format::ASTC_4x4_UNORM_BLOCK,
            Self::Astc5x5Srgb => ktx2::Format::ASTC_5x5_SRGB_BLOCK,
            Self::Astc5x5 => ktx2::Format::ASTC_5x5_UNORM_BLOCK,
            Self::Astc6x6Srgb => ktx2::Format::ASTC_6x6_SRGB_BLOCK,
            Self::Astc6x6 => ktx2::Format::ASTC_6x6_UNORM_BLOCK,
            Self::Astc8x8Srgb => ktx2::Format::ASTC_8x8_SRGB_BLOCK,
            Self::Astc8x8 => ktx2::Format::ASTC_8x8_UNORM_BLOCK,
            Self::Rgb9e5 => ktx2::Format::E5B9G9R9_UFLOAT_PACK32,
        }
    }

    #[cfg(feature = "editor")]
    fn of(format: ktx2::Format) -> Option<Self> {
        [
            Self::Rgba8Srgb,
            Self::Rgba8,
            Self::R8,
            Self::Bc1Srgb,
            Self::Bc1,
            Self::Bc3Srgb,
            Self::Bc3,
            Self::Bc4,
            Self::Bc5,
            Self::Bc7Srgb,
            Self::Bc7,
            Self::Astc4x4Srgb,
            Self::Astc4x4,
            Self::Astc5x5Srgb,
            Self::Astc5x5,
            Self::Astc6x6Srgb,
            Self::Astc6x6,
            Self::Astc8x8Srgb,
            Self::Astc8x8,
            Self::Rgb9e5,
        ]
        .into_iter()
        .find(|known| known.ktx2() == format)
    }

    /// The format an image the GPU is given is held in, or none for one no import makes.
    fn held_as(format: bevy_render::render_resource::TextureFormat) -> Option<Self> {
        use bevy_render::render_resource::{AstcBlock, AstcChannel, TextureFormat};

        Some(match format {
            TextureFormat::Rgba8UnormSrgb => Self::Rgba8Srgb,
            TextureFormat::Rgba8Unorm => Self::Rgba8,
            TextureFormat::R8Unorm => Self::R8,
            TextureFormat::Bc1RgbaUnormSrgb => Self::Bc1Srgb,
            TextureFormat::Bc1RgbaUnorm => Self::Bc1,
            TextureFormat::Bc3RgbaUnormSrgb => Self::Bc3Srgb,
            TextureFormat::Bc3RgbaUnorm => Self::Bc3,
            TextureFormat::Bc4RUnorm => Self::Bc4,
            TextureFormat::Bc5RgUnorm => Self::Bc5,
            TextureFormat::Bc7RgbaUnormSrgb => Self::Bc7Srgb,
            TextureFormat::Bc7RgbaUnorm => Self::Bc7,
            TextureFormat::Astc { block, channel } => {
                let srgb = match channel {
                    AstcChannel::UnormSrgb => true,
                    AstcChannel::Unorm => false,
                    AstcChannel::Hdr => return None,
                };
                let pick = |numbers, encoded| if srgb { encoded } else { numbers };
                match block {
                    AstcBlock::B4x4 => pick(Self::Astc4x4, Self::Astc4x4Srgb),
                    AstcBlock::B5x5 => pick(Self::Astc5x5, Self::Astc5x5Srgb),
                    AstcBlock::B6x6 => pick(Self::Astc6x6, Self::Astc6x6Srgb),
                    AstcBlock::B8x8 => pick(Self::Astc8x8, Self::Astc8x8Srgb),
                    _ => return None,
                }
            }
            _ => return None,
        })
    }

    /// The block it is kept in, as its width and its height in texels and its bytes, or none for a
    /// format of texels.
    fn block(self) -> Option<(u32, u32, usize)> {
        match self {
            Self::Rgba8Srgb | Self::Rgba8 | Self::R8 | Self::Rgb9e5 => None,
            Self::Bc1Srgb | Self::Bc1 | Self::Bc4 => Some((4, 4, 8)),
            Self::Bc3Srgb | Self::Bc3 | Self::Bc5 | Self::Bc7Srgb | Self::Bc7 => Some((4, 4, 16)),
            Self::Astc4x4Srgb | Self::Astc4x4 => Some((4, 4, 16)),
            Self::Astc5x5Srgb | Self::Astc5x5 => Some((5, 5, 16)),
            Self::Astc6x6Srgb | Self::Astc6x6 => Some((6, 6, 16)),
            Self::Astc8x8Srgb | Self::Astc8x8 => Some((8, 8, 16)),
        }
    }

    /// Whether it is one of ASTC's, a phone's.
    fn astc(self) -> bool {
        matches!(
            self,
            Self::Astc4x4Srgb
                | Self::Astc4x4
                | Self::Astc5x5Srgb
                | Self::Astc5x5
                | Self::Astc6x6Srgb
                | Self::Astc6x6
                | Self::Astc8x8Srgb
                | Self::Astc8x8
        )
    }

    /// How many bytes a level `width` by `height` takes: every texel, or every block, a block
    /// counted whole where the level has fewer texels than it holds.
    fn level_bytes(self, width: u32, height: u32) -> usize {
        match self.block() {
            Some((wide, tall, bytes)) => {
                width.div_ceil(wide) as usize * height.div_ceil(tall) as usize * bytes
            }
            None if self == Self::R8 => width as usize * height as usize,
            None => width as usize * height as usize * 4,
        }
    }

    /// The encoder every level of a texture imported as ASTC is made with, one for all of them:
    /// searching as long as its Compression asks - astcenc's fast preset at low quality, its medium
    /// at normal, its thorough at high - and weighing color by alpha for color some of which shows
    /// through, so a block spends its precision where it shows. None for any other format.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImage`] where astcenc refuses its block, which no format here has.
    #[cfg(feature = "editor")]
    fn astc_encoder(
        self,
        wanted: &ImageImport,
        opaque: bool,
    ) -> AbyssResult<Option<abyss_astcenc::Encoder>> {
        let Some((side, _, _)) = self.block().filter(|_| self.astc()) else {
            return Ok(None);
        };
        let quality = match wanted.compression {
            ImportCompression::LowQuality => abyss_astcenc::Quality::Fast,
            ImportCompression::HighQuality => abyss_astcenc::Quality::Thorough,
            _ => abyss_astcenc::Quality::Medium,
        };
        let srgb = wanted.srgb();
        abyss_astcenc::Encoder::new(side, side, srgb, quality, srgb && !opaque).map(Some).map_err(
            |why| AbyssError::InvalidImage(format!("ASTC {side}x{side} cannot be encoded: {why}")),
        )
    }

    /// Whether it holds one channel, which a preview shows as gray.
    #[cfg(feature = "editor")]
    fn single_channel(self) -> bool {
        matches!(self, Self::R8 | Self::Bc4)
    }

    /// One level, `width` by `height` and four bytes a texel, in this format.
    ///
    /// **BC1, and BC3's color, by the engine's own encoder** ([`bc1`], which says why). BC3 is
    /// that beside a block of its alpha, laid out as a BC4 block is. **BC's others by Intel's ISPC
    /// Texture Compressor**, through `intel_tex_2`: BC4, BC5, BC3's alpha, and BC7 with its "basic"
    /// profile, the middle of the five it has, opaque or with alpha as the texture is. **ASTC by
    /// `astc`**, the texture's encoder ([`astc_encoder`](Self::astc_encoder)), which holds every
    /// channel: a single channel's red is put in its green and blue too, and a normal map is made
    /// opaque, so no precision is spent on what is never read.
    ///
    /// # Errors
    ///
    /// What went wrong, where astcenc fails or an ASTC level is given no encoder.
    #[cfg(feature = "editor")]
    fn encode(
        self,
        rgba: &[u8],
        width: u32,
        height: u32,
        opaque: bool,
        texture_type: ImportTextureType,
        astc: Option<&mut abyss_astcenc::Encoder>,
    ) -> Result<Vec<u8>, String> {
        if self.astc() {
            let encoder = astc.ok_or("an ASTC level was given no encoder")?;
            let texels: std::borrow::Cow<'_, [u8]> = match texture_type {
                ImportTextureType::SingleChannel => std::borrow::Cow::Owned(
                    rgba.iter().step_by(4).flat_map(|&red| [red, red, red, u8::MAX]).collect(),
                ),
                ImportTextureType::NormalMap => std::borrow::Cow::Owned(
                    rgba.as_chunks::<4>()
                        .0
                        .iter()
                        .flat_map(|&[x, y, z, _]| [x, y, z, u8::MAX])
                        .collect(),
                ),
                _ => std::borrow::Cow::Borrowed(rgba),
            };
            return encoder
                .encode(&texels, width, height)
                .map_err(|why| format!("astcenc could not encode it: {why}"));
        }

        let (blocks, wide, tall) = whole_blocks(rgba, width, height);
        let surface =
            intel_tex_2::RgbaSurface { data: &blocks, width: wide, height: tall, stride: wide * 4 };

        Ok(match self {
            Self::Astc4x4Srgb
            | Self::Astc4x4
            | Self::Astc5x5Srgb
            | Self::Astc5x5
            | Self::Astc6x6Srgb
            | Self::Astc6x6
            | Self::Astc8x8Srgb
            | Self::Astc8x8
            | Self::Rgba8Srgb
            | Self::Rgba8 => rgba.to_vec(),
            // Light, not bytes: a cubemap's faces are encoded from their floats (`cube::encoded`).
            Self::Rgb9e5 => return Err("RGB9E5 is made from light, not from bytes".into()),
            Self::R8 => rgba.iter().step_by(4).copied().collect(),
            Self::Bc1Srgb | Self::Bc1 => bc1::encode_level(&blocks, wide, tall),
            Self::Bc3Srgb | Self::Bc3 => {
                let alpha: Vec<u8> = blocks.iter().skip(3).step_by(4).copied().collect();
                let alphas = intel_tex_2::bc4::compress_blocks(&intel_tex_2::RSurface {
                    data: &alpha,
                    width: wide,
                    height: tall,
                    stride: wide,
                });
                let colors = bc1::encode_level(&blocks, wide, tall);
                alphas
                    .as_chunks::<8>()
                    .0
                    .iter()
                    .zip(colors.as_chunks::<8>().0)
                    .flat_map(|(alpha, color)| alpha.iter().chain(color))
                    .copied()
                    .collect()
            }
            Self::Bc7Srgb | Self::Bc7 => {
                let profile = if opaque {
                    intel_tex_2::bc7::opaque_basic_settings()
                } else {
                    intel_tex_2::bc7::alpha_basic_settings()
                };
                intel_tex_2::bc7::compress_blocks(&profile, &surface)
            }
            Self::Bc4 => {
                let red: Vec<u8> = blocks.iter().step_by(4).copied().collect();
                intel_tex_2::bc4::compress_blocks(&intel_tex_2::RSurface {
                    data: &red,
                    width: wide,
                    height: tall,
                    stride: wide,
                })
            }
            Self::Bc5 => {
                let red_green: Vec<u8> = blocks
                    .as_chunks::<4>()
                    .0
                    .iter()
                    .flat_map(|texel| [texel[0], texel[1]])
                    .collect();
                intel_tex_2::bc5::compress_blocks(&intel_tex_2::RgSurface {
                    data: &red_green,
                    width: wide,
                    height: tall,
                    stride: wide * 2,
                })
            }
        })
    }

    /// Rows `rows` of a level `width` by `height` held in `data`, four bytes a texel: a single
    /// channel as its red, opaque, and a two-channel normal map with its Z made from its X and Y
    /// as Bevy's shader makes it (bevy_pbr 0.20.1, `src/render/pbr_functions.wesl:189-192`), so
    /// the preview shows what is drawn. `data` holds the whole level.
    fn decode_rows(self, data: &[u8], width: u32, rows: std::ops::Range<u32>) -> Vec<[u8; 4]> {
        if self.astc() {
            return self.decode_astc_rows(data, width, rows);
        }

        let width = width as usize;
        let Some((_, _, block)) = self.block() else {
            let texels = rows.map(|y| y as usize * width).flat_map(|row| row..row + width);
            return match self {
                Self::R8 => texels.map(|at| [data[at], 0, 0, 255]).collect(),
                Self::Rgb9e5 => texels
                    .map(|at| {
                        let texel =
                            u32::from_le_bytes(data[at * 4..at * 4 + 4].try_into().unwrap());
                        let [r, g, b] = from_rgb9e5(texel).map(shown);
                        [r, g, b, 255]
                    })
                    .collect(),
                _ => texels.map(|at| data[at * 4..at * 4 + 4].try_into().unwrap()).collect(),
            };
        };

        let across = width.div_ceil(4);
        let mut band = vec![[0u8; 4]; across * 16];
        let mut decoded = None;
        let mut texels = Vec::with_capacity(rows.len() * width);

        for y in rows {
            let row_of_blocks = y as usize / 4;
            if decoded != Some(row_of_blocks) {
                for column in 0..across {
                    let at = (row_of_blocks * across + column) * block;
                    let sixteen = self.decode_block(&data[at..at + block]);
                    for (row, four) in sixteen.as_chunks::<4>().0.iter().enumerate() {
                        let start = row * across * 4 + column * 4;
                        band[start..start + 4].copy_from_slice(four);
                    }
                }
                decoded = Some(row_of_blocks);
            }

            let start = (y as usize % 4) * across * 4;
            texels.extend_from_slice(&band[start..start + width]);
        }

        texels
    }

    /// Rows `rows` of an ASTC level `width` texels wide held in `data`, decoded by `astc-decode`,
    /// the rows of blocks that hold them alone, so a preview decoding a band at a time never
    /// decodes the level whole for each. A block that does not decode is magenta, as a GPU shows
    /// one. `astc-decode` decodes as ASTC's LDR profile does, which an sRGB format's GPU decode
    /// differs from by a step at most.
    fn decode_astc_rows(self, data: &[u8], width: u32, rows: std::ops::Range<u32>) -> Vec<[u8; 4]> {
        let Some((wide, tall, bytes)) = self.block() else {
            return Vec::new();
        };
        let across = width.div_ceil(wide) as usize;
        let (first, last) = (rows.start / tall, rows.end.div_ceil(tall));
        let start = (first as usize * across * bytes).min(data.len());
        let end = (last as usize * across * bytes).min(data.len());
        let band_height = (last - first) * tall;

        let mut band = vec![[0u8; 4]; width as usize * band_height as usize];
        let footprint = astc_decode::Footprint::new(wide, tall);
        let decoded = astc_decode::astc_decode(
            &data[start..end],
            width,
            band_height,
            footprint,
            |x, y, color| band[(y * width + x) as usize] = color,
        );
        debug_assert!(decoded.is_ok(), "a level as long as its size says");

        let skip = (rows.start - first * tall) as usize * width as usize;
        band.drain(..skip);
        band.truncate(rows.len() * width as usize);
        band
    }

    /// One block's sixteen texels, a row of four at a time; one of BC's, ASTC's being decoded a
    /// band at a time.
    fn decode_block(self, block: &[u8]) -> [[u8; 4]; 16] {
        let mut texels = [[0u8; 4]; 16];
        let mut bytes = [0u8; 64];

        match self {
            Self::Rgba8Srgb
            | Self::Rgba8
            | Self::R8
            | Self::Rgb9e5
            | Self::Astc4x4Srgb
            | Self::Astc4x4
            | Self::Astc5x5Srgb
            | Self::Astc5x5
            | Self::Astc6x6Srgb
            | Self::Astc6x6
            | Self::Astc8x8Srgb
            | Self::Astc8x8 => {}
            Self::Bc1Srgb | Self::Bc1 => bcdec_rs::bc1(block, &mut bytes, 16),
            Self::Bc3Srgb | Self::Bc3 => bcdec_rs::bc3(block, &mut bytes, 16),
            Self::Bc7Srgb | Self::Bc7 => bcdec_rs::bc7(block, &mut bytes, 16),
            Self::Bc4 => {
                bcdec_rs::bc4(block, &mut bytes[..16], 4, false);
                for (texel, &red) in texels.iter_mut().zip(&bytes[..16]) {
                    *texel = [red, 0, 0, 255];
                }
                return texels;
            }
            Self::Bc5 => {
                bcdec_rs::bc5(block, &mut bytes[..32], 8, false);
                for (texel, pair) in texels.iter_mut().zip(bytes[..32].as_chunks::<2>().0) {
                    let (x, y) =
                        (f32::from(pair[0]) / 127.5 - 1.0, f32::from(pair[1]) / 127.5 - 1.0);
                    let z = (1.0 - x * x - y * y).max(0.0).sqrt();
                    *texel = [pair[0], pair[1], ((z * 0.5 + 0.5) * 255.0).round() as u8, 255];
                }
                return texels;
            }
        }

        for (texel, four) in texels.iter_mut().zip(bytes.as_chunks::<4>().0) {
            *texel = *four;
        }
        texels
    }
}

/// An RGB9E5 texel's light, in the OpenGL and Vulkan shared-exponent encoding: three nine-bit
/// numbers, red lowest, under a five-bit exponent biased by fifteen.
pub(crate) fn from_rgb9e5(texel: u32) -> [f32; 3] {
    let scale = 2f32.powi((texel >> 27) as i32 - 15 - 9);
    [texel & 0x1FF, (texel >> 9) & 0x1FF, (texel >> 18) & 0x1FF].map(|value| value as f32 * scale)
}

/// Light as a screen shows it: sRGB-encoded, what is brighter than white shown white.
pub(crate) fn shown(linear: f32) -> u8 {
    let value = linear.clamp(0.0, 1.0);
    let encoded =
        if value <= 0.003_130_8 { value * 12.92 } else { 1.055 * value.powf(1.0 / 2.4) - 0.055 };
    (encoded * 255.0).round() as u8
}

/// A side of `size` texels made whole blocks of `side`, which wgpu refuses a compressed texture's
/// own size not to be (wgpu-core 30.0.2, `src/device/resource.rs:1441-1458`): grown to the next
/// whole block, or where that would pass `largest`, its Max Size, cut to the one before, so an
/// import is never larger than its Max Size says; never less than one block. Of BC's four, whose
/// every Max Size is a multiple, it is always the next.
#[cfg(feature = "editor")]
fn whole(size: u32, side: u32, largest: u32) -> u32 {
    let grown = size.next_multiple_of(side);
    if grown <= largest { grown } else { (size / side * side).max(side) }
}

/// A level grown to whole blocks of four by four, its last column and row repeated into the
/// texels it gains: what a block holding fewer of the level's texels than sixteen is encoded from,
/// the hardware sampling only the ones the level has. Borrowed as it is when it is whole already.
#[cfg(feature = "editor")]
fn whole_blocks(rgba: &[u8], width: u32, height: u32) -> (std::borrow::Cow<'_, [u8]>, u32, u32) {
    let (wide, tall) = (width.next_multiple_of(4), height.next_multiple_of(4));
    if (wide, tall) == (width, height) {
        return (std::borrow::Cow::Borrowed(rgba), wide, tall);
    }

    let mut grown = Vec::with_capacity(wide as usize * tall as usize * 4);
    for y in 0..tall {
        let row = y.min(height - 1) as usize * width as usize;
        for x in 0..wide {
            let at = (row + x.min(width - 1) as usize) * 4;
            grown.extend_from_slice(&rgba[at..at + 4]);
        }
    }
    (std::borrow::Cow::Owned(grown), wide, tall)
}

/// What an import made, as the cache records it and the inspector says it.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct ImportedTexture {
    /// Its width, after its Max Size.
    pub width: u32,
    /// Its height, after its Max Size.
    pub height: u32,
    /// How many mipmaps it has, its own size counted: one with none.
    pub levels: u32,
    /// An [`ImportedFormat`].
    pub format: u32,
    /// How many bytes all its mipmaps take on the GPU.
    pub bytes: u64,
    /// The source's width.
    pub source_width: u32,
    /// The source's height.
    pub source_height: u32,
    /// How many slices deep it is: one for a flat texture or a cube.
    pub depth: u32,
}

/// Imports `source` with `settings` into `artifact`.
///
/// 1. Decoded as Bevy's loader decodes it, by the `image` crate, every channel a 32-bit float, and
///    converted to linear if it is color, since a mipmap averages light and an average of sRGB
///    values is darker than the light they represent. A cut-out (color partly transparent) has
///    its transparent texels given the color of the visible ones beside them, which filtering
///    blends into its edges, instead of the white or black they were saved with, and each
///    smaller level weights color by coverage.
/// 2. Scaled to at most its Max Size, its longest side brought down with its aspect kept, with a
///    Mitchell-Netravali filter. Compressed textures have each side rounded to a multiple of the
///    block size (four for BC, ASTC's own for phones), since wgpu rejects other sizes for
///    compressed textures; see [`whole`].
/// 3. Its mipmaps, each made from the one above with the box or Kaiser filter its settings name,
///    wrapping at the edges as the texture does when drawn, so a tiling texture's smaller levels
///    still tile.
/// 4. Encoded in the format [`ImportedFormat`] picks for its type, compression and target GPUs,
///    each mipmap compressed separately, with a level smaller than a block padded to one.
/// 5. Written as KTX2 to a file beside `artifact` that then replaces it, so a reader never finds
///    half of one.
///
/// # Errors
///
/// [`AbyssError::InvalidImportSettings`] for settings this build does not know, and
/// [`AbyssError::InvalidImage`] for a source that cannot be read or decoded, or an artifact that
/// cannot be written, with the file and the reason.
#[cfg(feature = "editor")]
pub fn import(
    source: &Path,
    settings: &ImportSettings,
    artifact: &Path,
) -> AbyssResult<ImportedTexture> {
    import_for(source, settings, &ImportTarget::DESKTOP, artifact)
}

/// [`import`], for the GPUs `target` names: a desktop's, as the editor draws with, or a phone's,
/// which a game built for Android ships.
///
/// # Errors
///
/// As [`import`], and [`AbyssError::InvalidImportSettings`] for a target this build does not name.
#[cfg(feature = "editor")]
pub fn import_for(
    source: &Path,
    settings: &ImportSettings,
    target: &ImportTarget,
    artifact: &Path,
) -> AbyssResult<ImportedTexture> {
    let wanted = settings.image()?;
    let target = target.target()?;

    if source.to_str().is_some_and(is_noise) {
        return noise::made(source, &wanted, target, artifact);
    }
    if source.to_str().is_some_and(is_packed) {
        return Err(refused(source, PACKED_ALONE));
    }

    let decoded = image::ImageReader::open(source)
        .and_then(|reader| reader.with_guessed_format())
        .map_err(|error| refused(source, &error.to_string()))?
        .decode()
        .map_err(|error| refused(source, &error.to_string()))?;

    made(decoded, &wanted, target, artifact)
}

/// Why a packed texture's file alone is no image: its channels name their images by identity,
/// which only the editor resolves, so the editor hands them to [`import_packed_for`].
#[cfg(feature = "editor")]
const PACKED_ALONE: &str = "a packed texture is imported with the images its channels read";

/// Imports the packed texture `name` - four channels, red, green, blue and alpha, each read from a
/// channel of an image or set to a number, as the JSON list `channels` says - with `settings` for
/// `target` into `artifact`; steps 2 to 5 of [`import`] from there. See [`packed`].
///
/// # Errors
///
/// As [`import`], and [`AbyssError::InvalidImage`] for channels not said right or an image of
/// theirs that cannot be read, naming `name`.
#[cfg(feature = "editor")]
pub fn import_packed_for(
    channels: &str,
    name: &Path,
    settings: &ImportSettings,
    target: &ImportTarget,
    artifact: &Path,
) -> AbyssResult<ImportedTexture> {
    let wanted = settings.image()?;
    let target = target.target()?;
    let channels = packed::channels(channels, name)?;
    let texels = packed::image(&channels, name)?;
    made(image::DynamicImage::ImageRgba32F(texels), &wanted, target, artifact)
}

/// [`import`], of an image held in memory rather than a file of its own - one a model carries
/// inside it - named `source` in what an error says.
///
/// # Errors
///
/// As [`import`].
#[cfg(feature = "editor")]
pub fn import_bytes(
    bytes: &[u8],
    source: &str,
    settings: &ImportSettings,
    artifact: &Path,
) -> AbyssResult<ImportedTexture> {
    import_bytes_for(bytes, source, settings, &ImportTarget::DESKTOP, artifact)
}

/// [`import_bytes`], for the GPUs `target` names, as [`import_for`].
///
/// # Errors
///
/// As [`import_for`].
#[cfg(feature = "editor")]
pub fn import_bytes_for(
    bytes: &[u8],
    source: &str,
    settings: &ImportSettings,
    target: &ImportTarget,
    artifact: &Path,
) -> AbyssResult<ImportedTexture> {
    let wanted = settings.image()?;
    let target = target.target()?;
    let failed =
        |why: String| AbyssError::InvalidImage(format!("{source} could not be imported: {why}"));

    let decoded = image::ImageReader::new(std::io::Cursor::new(bytes))
        .with_guessed_format()
        .map_err(|error| failed(error.to_string()))?
        .decode()
        .map_err(|error| failed(error.to_string()))?;

    made(decoded, &wanted, target, artifact)
}

/// Steps 2 to 5 of [`import`], for an image decoded.
#[cfg(feature = "editor")]
fn made(
    decoded: image::DynamicImage,
    wanted: &crate::import::ImageImport,
    target: TextureTarget,
    artifact: &Path,
) -> AbyssResult<ImportedTexture> {
    if wanted.shape == crate::import::ImportShape::Volume {
        return volume::made(decoded, wanted, artifact);
    }
    if wanted.texture_type == ImportTextureType::Cubemap {
        return made_cube(decoded, wanted, artifact);
    }

    let (source_width, source_height) = (decoded.width(), decoded.height());
    let srgb = wanted.srgb();
    let mut level = Linear::from_rgba32f(source_width, source_height, decoded.into_rgba32f(), srgb);
    let edges = resample::Sides::of(wanted);

    // Color that shows through is a cut-out: its clear texels given the color beside them, and
    // each smaller copy of it weighed by how much of each texel shows. Numbers are left as they
    // are, their alpha being any number.
    let cut_out = srgb && level.shows_through();
    if cut_out {
        level.fill_clear();
    }
    let resized = |level: &Linear, width, height, filter, edges| {
        if cut_out {
            level.resize_cut_out(width, height, filter, edges)
        } else {
            level.resize(width, height, filter, edges)
        }
    };

    let (mut width, mut height) = fit(source_width, source_height, wanted.max_size);
    let side = ImportedFormat::side_for(wanted, target);
    if side > 1 {
        (width, height) =
            (whole(width, side, wanted.max_size), whole(height, side, wanted.max_size));
    }
    if (width, height) != (source_width, source_height) {
        level = resized(
            &level,
            width,
            height,
            Filter::Mitchell,
            resample::Sides::all(resample::Edges::Clamp),
        );
    }

    let count = if wanted.mipmaps { mip_count(width, height) } else { 1 };
    let mip_filter = match wanted.mip_filter {
        crate::import::ImportMipFilter::Kaiser => Filter::Kaiser,
        _ => Filter::Box,
    };

    let mut levels = Vec::with_capacity(count as usize);
    levels.push(level.to_rgba8(srgb));
    for _ in 1..count {
        let (w, h) = ((level.width / 2).max(1), (level.height / 2).max(1));
        level = resized(&level, w, h, mip_filter, edges);
        levels.push(level.to_rgba8(srgb));
    }

    // Opaque if every texel of its own size is: a mipmap is an average of them.
    let opaque = levels[0].as_chunks::<4>().0.iter().all(|texel| texel[3] == u8::MAX);
    let format = ImportedFormat::chosen(wanted, opaque, target);
    let mut astc = format.astc_encoder(wanted, opaque)?;
    let levels: Vec<Vec<u8>> = levels
        .iter()
        .zip(0u32..)
        .map(|(level, index)| {
            let (w, h) = ((width >> index).max(1), (height >> index).max(1));
            format.encode(level, w, h, opaque, wanted.texture_type, astc.as_mut())
        })
        .collect::<Result<_, String>>()
        .map_err(|why| refused(artifact, &why))?;
    let bytes = levels.iter().map(|level| level.len() as u64).sum();
    let file = container::write(width, height, 1, 1, format.ktx2(), &levels)?;
    write_whole(artifact, &file).map_err(|error| refused(artifact, &error.to_string()))?;

    Ok(ImportedTexture {
        width,
        height,
        levels: count,
        format: format as u32,
        bytes,
        source_width,
        source_height,
        depth: 1,
    })
}

/// Steps 2 to 5 of [`import`] for a cubemap: the six faces cut from the image as its shape lays
/// them out ([`cube::CubeLayout::of`]), each as large as the image holds one, no larger than its
/// Max Size, a power of two; each mipmap the one above it boxed down a face at a time; every level
/// RGB9E5, whatever the GPU, and its width and height a face's. **Light as the file holds it**: an
/// HDR file's numbers are light already, and an 8-bit one's are made linear as its color setting
/// says. The sampler's wrap is never read: a cube texture is sampled across its faces' edges.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`] for an image of no cubemap's shape, naming its size, or an artifact
/// that cannot be written.
#[cfg(feature = "editor")]
fn made_cube(
    decoded: image::DynamicImage,
    wanted: &crate::import::ImageImport,
    artifact: &Path,
) -> AbyssResult<ImportedTexture> {
    let (source_width, source_height) = (decoded.width(), decoded.height());
    let layout = cube::CubeLayout::of(source_width, source_height)
        .map_err(|why| AbyssError::InvalidImage(format!("{why}.")))?;
    let light = matches!(
        decoded,
        image::DynamicImage::ImageRgb32F(_) | image::DynamicImage::ImageRgba32F(_)
    );
    let image = Linear::from_rgba32f(
        source_width,
        source_height,
        decoded.into_rgba32f(),
        wanted.srgb() && !light,
    );

    let size = cube::face_size(layout, source_width, source_height, wanted.max_size);
    let count = if wanted.mipmaps { mip_count(size, size) } else { 1 };
    let mut faces = cube::faces(&image, layout, size);

    // The light it gives, beside it and before it, so an import whose sky is there has its light.
    let (diffuse, specular) = cube::light::maps(&faces);
    let [diffuse_at, specular_at] = light_maps_of(artifact);
    for (at, levels) in [(diffuse_at, std::slice::from_ref(&diffuse)), (specular_at, &specular[..])]
    {
        let encoded: Vec<Vec<u8>> = levels.iter().map(cube::encoded_level).collect();
        let file = container::write(
            levels[0].size,
            levels[0].size,
            1,
            6,
            ImportedFormat::Rgb9e5.ktx2(),
            &encoded,
        )?;
        write_whole(&at, &file).map_err(|error| refused(&at, &error.to_string()))?;
    }

    let mut levels = Vec::with_capacity(count as usize);
    for index in 0..count {
        if index > 0 {
            let side = (size >> index).max(1);
            faces = faces.map(|face| {
                face.resize(side, side, Filter::Box, resample::Sides::all(resample::Edges::Clamp))
            });
        }
        levels.push(faces.iter().flat_map(cube::encoded).collect::<Vec<u8>>());
    }

    let bytes = levels.iter().map(|level| level.len() as u64).sum();
    let file = container::write(size, size, 1, 6, ImportedFormat::Rgb9e5.ktx2(), &levels)?;
    write_whole(artifact, &file).map_err(|error| refused(artifact, &error.to_string()))?;

    Ok(ImportedTexture {
        width: size,
        height: size,
        levels: count,
        format: ImportedFormat::Rgb9e5 as u32,
        bytes,
        source_width,
        source_height,
        depth: 1,
    })
}

/// Where a cubemap's import keeps the light its sky gives, beside `artifact`: the diffuse cube,
/// then the specular one (see `cube::light`). The editor names them so too, to know an import is
/// whole.
pub fn light_maps_of(artifact: &Path) -> [PathBuf; 2] {
    [artifact.with_extension("diffuse.ktx2"), artifact.with_extension("specular.ktx2")]
}

/// What a pack names the light a cubemap's sky gives after the cubemap's own path: its diffuse
/// cube, then its specular one. The editor's packs name them so too.
pub const LIGHT_SUFFIXES: [&str; 2] = ["#diffuse", "#specular"];

/// An imported file as an image, its colors read as `srgb` says and drawn with `sampler`; a
/// compressed one whose blocks `formats`, the GPU's, does not hold decoded into texels it can
/// sample, in more memory ([`decode_blocks`]).
///
/// **Uploaded afresh whenever it changes.** Bevy writes a changed image into the texture it
/// already made when the two describe the same texture (bevy_render 0.20.1,
/// `src/texture/gpu_image.rs:70-100`) - and writes only the top mipmap when it does, so a texture
/// imported again at the same size would keep the old mipmaps under the new one. An image whose
/// texture cannot be copied into is made again whole instead, so this one's cannot be: the upload
/// itself adds the usage it needs (wgpu 29.0.4, `src/util/device.rs:87-89`).
///
/// # Errors
///
/// [`AbyssError::InvalidImage`] for a file that cannot be read, or is not one this build wrote.
pub fn read(
    artifact: &Path,
    srgb: bool,
    sampler: ImageSamplerDescriptor,
    formats: CompressedImageFormats,
) -> AbyssResult<Image> {
    let bytes =
        std::fs::read(artifact).map_err(|error| unreadable(artifact, &error.to_string()))?;
    read_bytes(artifact, &bytes, srgb, sampler, formats)
}

/// How much of each texel of an image shows: its width, its height and its alpha, row by row from
/// the top left, of its first level - decoded from the blocks of an imported one, which Bevy cannot
/// read a color out of (bevy_image 0.20.1, `src/image.rs`, `get_color_at`). An image with no
/// alpha, one channel or a normal map's two, shows all of itself. `None` for an image with no
/// pixels in the main world, or in a format no import or decoded file makes.
pub fn alpha_of(image: &Image) -> Option<(u32, u32, Vec<u8>)> {
    let (format, width, height, data) = first_level(image)?;
    if matches!(format, ImportedFormat::R8 | ImportedFormat::Bc4 | ImportedFormat::Bc5) {
        return Some((width, height, vec![u8::MAX; (width * height) as usize]));
    }

    let texels = format.decode_rows(data, width, 0..height);
    Some((width, height, texels.iter().map(|texel| texel[3]).collect()))
}

/// An image's pixels: its width, its height and four bytes a texel, row by row from the top left,
/// of its first level - decoded from the blocks of an imported one, as [`alpha_of`] decodes them.
/// One channel is its red, and a normal map's Z is made from its X and Y, as a preview shows them.
/// `None` as [`alpha_of`] says.
pub fn pixels_of(image: &Image) -> Option<(u32, u32, Vec<u8>)> {
    let (format, width, height, data) = first_level(image)?;
    let texels = format.decode_rows(data, width, 0..height);
    Some((width, height, texels.into_flattened()))
}

/// What an image's first level is held as, its width and height, and its bytes, which hold all of
/// that level; `None` for an image with no pixels in the main world, too few of them for its size,
/// or in a format no import or decoded file makes.
fn first_level(image: &Image) -> Option<(ImportedFormat, u32, u32, &[u8])> {
    let (width, height) = (image.width(), image.height());
    let data = image.data.as_ref()?;
    let format = ImportedFormat::held_as(image.texture_descriptor.format)?;

    // As many bytes as the first level holds, or it is no image of this size.
    Some((format, width, height, data.get(..format.level_bytes(width, height))?))
}

/// An image whose blocks the GPU cannot sample, decoded into texels it can, every level of every
/// layer or slice: a single channel into R8, a normal map's two into RG8, the rest into RGBA8,
/// sRGB kept, so it is drawn as it would have been. A phone's browser samples no BC, and a phone
/// now and then no ASTC; the texture then takes two to eight times the memory its blocks did,
/// which the first one a run decodes says.
fn decode_blocks(image: &mut Image) -> Result<(), &'static str> {
    use bevy_render::render_resource::TextureFormat;
    use std::sync::atomic::{AtomicBool, Ordering};

    static SAID: AtomicBool = AtomicBool::new(false);

    let held = image.texture_descriptor.format;
    let Some(format) = ImportedFormat::held_as(held).filter(|format| format.block().is_some())
    else {
        return Err("it is in a format this GPU cannot sample and this build cannot decode");
    };
    let (decoded, channels) = match format {
        ImportedFormat::Bc4 => (TextureFormat::R8Unorm, 1),
        ImportedFormat::Bc5 => (TextureFormat::Rg8Unorm, 2),
        _ if held.is_srgb() => (TextureFormat::Rgba8UnormSrgb, 4),
        _ => (TextureFormat::Rgba8Unorm, 4),
    };

    let size = image.texture_descriptor.size;
    let volume = image.texture_descriptor.dimension == TextureDimension::D3;
    let Some(data) = image.data.as_ref() else {
        return Err("it has no texels to decode");
    };

    // Each level whole, its layers one after another, as a KTX2 file is read (bevy_image 0.20.1,
    // `src/ktx2.rs:264`, mip-major); a 3D texture's slices halving with its levels as its sides do.
    let mut read = 0;
    let mut texels = Vec::new();
    for level in 0..image.texture_descriptor.mip_level_count {
        let (width, height) = ((size.width >> level).max(1), (size.height >> level).max(1));
        let layers = if volume {
            (size.depth_or_array_layers >> level).max(1)
        } else {
            size.depth_or_array_layers
        };
        let bytes = format.level_bytes(width, height);
        for _ in 0..layers {
            let Some(blocks) = data.get(read..read + bytes) else {
                return Err("it holds fewer blocks than its size says");
            };
            read += bytes;
            for texel in format.decode_rows(blocks, width, 0..height) {
                texels.extend_from_slice(&texel[..channels]);
            }
        }
    }

    if !SAID.swap(true, Ordering::Relaxed) {
        let family = if format.astc() { "ASTC" } else { "BC" };
        bevy_log::warn!(
            "This GPU cannot sample {family} blocks, so each texture imported as them is decoded \
             as it loads: drawn as it would have been, in up to eight times the memory."
        );
    }
    image.texture_descriptor.format = decoded;
    if let Some(view) = image.texture_view_descriptor.as_mut()
        && view.format.is_some()
    {
        view.format = Some(decoded);
    }
    image.data = Some(texels);
    Ok(())
}

/// [`read`], of an import's bytes already in hand - an image a pack holds - `artifact` naming it in
/// what is said of it.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`] for bytes that are not an import this build wrote, or are a
/// cubemap's or a 3D texture's.
pub fn read_bytes(
    artifact: &Path,
    bytes: &[u8],
    srgb: bool,
    sampler: ImageSamplerDescriptor,
    formats: CompressedImageFormats,
) -> AbyssResult<Image> {
    let image = read_any(artifact, bytes, srgb, sampler, formats)?;

    // A cube's six faces bound where a flat texture is asked for are refused by wgpu, which stops
    // the renderer: an image set to Cubemap that a material or a sprite still draws.
    if is_cube(&image) {
        return Err(unreadable(
            artifact,
            "it is imported as a Cubemap, which a sky draws; a material, a sprite or an interface \
             draws an image of another Texture Type",
        ));
    }

    // A 3D texture bound where a 2D one is asked for stops the renderer as a cube does.
    if is_volume(&image) {
        return Err(unreadable(
            artifact,
            "it is imported as a 3D texture, which a Fog Volume draws; a material, a sprite or an \
             interface draws a 2D one",
        ));
    }
    Ok(image)
}

/// A cubemap's import as an image: a cube texture's six faces, which a sky draws.
///
/// # Errors
///
/// As [`read`], and [`AbyssError::InvalidImage`] for an import that is no cubemap's.
pub fn read_cube(
    artifact: &Path,
    sampler: ImageSamplerDescriptor,
    formats: CompressedImageFormats,
) -> AbyssResult<Image> {
    let bytes =
        std::fs::read(artifact).map_err(|error| unreadable(artifact, &error.to_string()))?;
    read_cube_bytes(artifact, &bytes, sampler, formats)
}

/// [`read_cube`], of an import's bytes already in hand: a pack's.
///
/// # Errors
///
/// As [`read_cube`].
pub fn read_cube_bytes(
    artifact: &Path,
    bytes: &[u8],
    sampler: ImageSamplerDescriptor,
    formats: CompressedImageFormats,
) -> AbyssResult<Image> {
    let image = read_any(artifact, bytes, false, sampler, formats)?;
    if !is_cube(&image) {
        return Err(unreadable(
            artifact,
            "it is not imported as a Cubemap, which a sky is drawn from: set its Texture Type to \
             Cubemap",
        ));
    }
    Ok(image)
}

/// A 3D texture's import as an image: its slices, which a Fog Volume draws.
///
/// # Errors
///
/// As [`read`], and [`AbyssError::InvalidImage`] for an import that is no 3D texture's.
pub fn read_volume(
    artifact: &Path,
    srgb: bool,
    sampler: ImageSamplerDescriptor,
    formats: CompressedImageFormats,
) -> AbyssResult<Image> {
    let bytes =
        std::fs::read(artifact).map_err(|error| unreadable(artifact, &error.to_string()))?;
    read_volume_bytes(artifact, &bytes, srgb, sampler, formats)
}

/// [`read_volume`], of an import's bytes already in hand: a pack's.
///
/// # Errors
///
/// As [`read_volume`].
pub fn read_volume_bytes(
    artifact: &Path,
    bytes: &[u8],
    srgb: bool,
    sampler: ImageSamplerDescriptor,
    formats: CompressedImageFormats,
) -> AbyssResult<Image> {
    let image = read_any(artifact, bytes, srgb, sampler, formats)?;
    if !is_volume(&image) {
        return Err(unreadable(
            artifact,
            "it is not imported as a 3D texture, which a Fog Volume is drawn from: set its Texture \
             Shape to 3D",
        ));
    }
    Ok(image)
}

/// Whether an image is a 3D texture's slices, as the KTX2 file of a 3D texture is read: one more
/// than a slice deep (bevy_image 0.20.1, `src/ktx2.rs:279-280`).
pub fn is_volume(image: &Image) -> bool {
    image.texture_descriptor.dimension == TextureDimension::D3
}

/// Whether an image is a cube texture's six faces, as the KTX2 file of a cubemap is read
/// (bevy_image 0.20.1, `src/ktx2.rs:286-293`).
pub fn is_cube(image: &Image) -> bool {
    use bevy_render::render_resource::TextureViewDimension;
    image
        .texture_view_descriptor
        .as_ref()
        .is_some_and(|view| view.dimension == Some(TextureViewDimension::Cube))
}

/// An import's bytes as an image, flat or a cube, as [`read_bytes`] reads them: its blocks
/// decoded where `formats`, the GPU's, does not hold them ([`decode_blocks`]).
fn read_any(
    artifact: &Path,
    bytes: &[u8],
    srgb: bool,
    sampler: ImageSamplerDescriptor,
    formats: CompressedImageFormats,
) -> AbyssResult<Image> {
    let mut image = Image::from_buffer(
        bytes,
        ImageType::Extension("ktx2"),
        CompressedImageFormats::all(),
        srgb,
        ImageSampler::Descriptor(sampler),
        RenderAssetUsages::default(),
    )
    .map_err(|error| unreadable(artifact, &error.to_string()))?;

    if !formats.supports(image.texture_descriptor.format) {
        decode_blocks(&mut image).map_err(|why| unreadable(artifact, why))?;
    }

    // A KTX2 file one texel tall is read as a 1D texture (bevy_image 0.20.1,
    // `src/ktx2.rs:280-286`), which nothing that draws an image binds: a sprite drawn with one
    // stopped the renderer.
    if image.texture_descriptor.dimension == TextureDimension::D1 {
        image.texture_descriptor.dimension = TextureDimension::D2;
    }

    image.texture_descriptor.usage = TextureUsages::TEXTURE_BINDING;
    Ok(image)
}

/// Which of an imported texture's channels a preview shows.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
#[cfg(feature = "editor")]
pub enum PreviewChannel {
    /// Its color, opaque.
    Rgb = 0,
    /// Its red, as gray.
    Red = 1,
    /// Its green, as gray.
    Green = 2,
    /// Its blue, as gray.
    Blue = 3,
    /// Its alpha, as gray.
    Alpha = 4,
}

#[cfg(feature = "editor")]
impl PreviewChannel {
    /// The channel a number names, or an error for one this build does not.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImage`] naming the number.
    pub fn from_u32(value: u32) -> AbyssResult<Self> {
        Ok(match value {
            0 => Self::Rgb,
            1 => Self::Red,
            2 => Self::Green,
            3 => Self::Blue,
            4 => Self::Alpha,
            other => {
                return Err(AbyssError::InvalidImage(format!(
                    "{other} is not a channel a preview shows: it is 0 to 4, RGB, R, G, B and A"
                )));
            }
        })
    }
}

/// One mipmap of an imported texture, as the inspector shows it.
#[derive(Debug, Clone, PartialEq, Eq)]
#[cfg(feature = "editor")]
pub struct Preview {
    /// How wide the pixels are.
    pub width: u32,
    /// How tall.
    pub height: u32,
    /// Four bytes a pixel, opaque, as they are stored: an sRGB texture's as it is seen, and a
    /// linear one's numbers as they are.
    pub pixels: Vec<u8>,
}

/// Mipmap `level` of an imported file, shown as `channel`, no wider or taller than `largest`:
/// a larger level is averaged down to fit, a smaller one is left at its size for the panel to
/// draw its texels large. Of a 3D texture, its slice `slice`; of any other, slice 0 alone.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`] for a file that cannot be read, is not one this build wrote, or
/// has no such level or slice, and for a `largest` of zero.
#[cfg(feature = "editor")]
pub fn preview(
    artifact: &Path,
    level: u32,
    slice: u32,
    channel: PreviewChannel,
    largest: u32,
) -> AbyssResult<Preview> {
    if largest == 0 {
        return Err(AbyssError::InvalidImage("a preview has to be at least one pixel".into()));
    }

    let bytes =
        std::fs::read(artifact).map_err(|error| unreadable(artifact, &error.to_string()))?;
    let reader = ktx2::Reader::new(&bytes[..])
        .map_err(|error| unreadable(artifact, &format!("not a KTX2 file: {error:?}")))?;
    let header = reader.header();

    let Some(format) = header.format.and_then(ImportedFormat::of) else {
        return Err(unreadable(artifact, "a format this build does not preview"));
    };

    let Some(data) = reader.levels().nth(level as usize).map(|found| found.data) else {
        return Err(unreadable(
            artifact,
            &format!("there is no mipmap {level}: it has {}", header.level_count.max(1)),
        ));
    };

    let (width, height) =
        ((header.pixel_width >> level).max(1), (header.pixel_height.max(1) >> level).max(1));
    let faces = header.face_count.max(1) as usize;
    let depth = (header.pixel_depth.max(1) >> level).max(1);
    if slice >= depth {
        return Err(unreadable(artifact, &format!("there is no slice {slice}: it has {depth}")));
    }
    let size = format.level_bytes(width, height);
    if data.len() < size * faces * depth as usize {
        return Err(unreadable(artifact, &format!("mipmap {level} is shorter than its size says")));
    }
    let data = &data[slice as usize * size..];

    if faces == 6 {
        return Ok(cube_preview(data, format, width, channel, largest));
    }

    // Averaged down by a whole number to fit, so each preview pixel is a square of the level's; or,
    // a level smaller than that, each of its texels drawn as a square of pixels, by a whole number
    // too, so a small mipmap is seen texel by texel rather than smoothed as it is drawn larger.
    let step = width.max(height).div_ceil(largest).max(1);
    let grow = if step == 1 { (largest / width.max(height)).max(1) } else { 1 };
    let (fitted_width, fitted_height) = (width.div_ceil(step), height.div_ceil(step));
    let (shown_width, shown_height) = (fitted_width * grow, fitted_height * grow);
    let mut pixels = Vec::with_capacity(shown_width as usize * shown_height as usize * 4);
    let gray = |value: u8| [value, value, value, 255];

    // A band of the level's rows decoded at a time, the ones one row of the preview averages: an
    // 8192 level is never held whole.
    for fy in 0..fitted_height {
        let rows = (fy * step)..((fy + 1) * step).min(height);
        let band = format.decode_rows(data, width, rows.clone());
        let mut row = Vec::with_capacity(shown_width as usize * 4);

        for fx in 0..fitted_width {
            let mut sum = [0u32; 4];
            let mut count = 0u32;

            for sy in 0..rows.len() {
                for sx in (fx * step)..((fx + 1) * step).min(width) {
                    for (total, value) in
                        sum.iter_mut().zip(band[sy * width as usize + sx as usize])
                    {
                        *total += u32::from(value);
                    }
                    count += 1;
                }
            }

            let texel = sum.map(|total| (total / count.max(1)) as u8);
            let shown = match (channel, format.single_channel()) {
                (PreviewChannel::Rgb, true) => gray(texel[0]),
                (PreviewChannel::Rgb, false) => [texel[0], texel[1], texel[2], 255],
                (PreviewChannel::Red, _) => gray(texel[0]),
                (PreviewChannel::Green, _) => gray(texel[1]),
                (PreviewChannel::Blue, _) => gray(texel[2]),
                (PreviewChannel::Alpha, _) => gray(texel[3]),
            };
            for _ in 0..grow {
                row.extend_from_slice(&shown);
            }
        }

        for _ in 0..grow {
            pixels.extend_from_slice(&row);
        }
    }

    Ok(Preview { width: shown_width, height: shown_height, pixels })
}

/// A level of a cube texture held in `data`, its faces `size` texels across one after another, as
/// a preview shows it: a cross four faces wide and three tall ([`cube::preview_cell`]), the cells
/// no face takes dark, each face as it is seen from inside the cube. Averaged down by a whole
/// number to fit `largest`, in light before it is shown, or each texel drawn large, as a flat
/// level is. Its faces are RGB9E5, the one format a cubemap is imported as; brighter than white
/// is shown white.
#[cfg(feature = "editor")]
fn cube_preview(
    data: &[u8],
    format: ImportedFormat,
    size: u32,
    channel: PreviewChannel,
    largest: u32,
) -> Preview {
    const DARK: [u8; 4] = [24, 24, 28, 255];

    let (width, height) = (size * 4, size * 3);
    let step = width.div_ceil(largest).max(1);
    let grow = if step == 1 { (largest / width).max(1) } else { 1 };
    let (fitted_width, fitted_height) = (width.div_ceil(step), height.div_ceil(step));
    let face_bytes = format.level_bytes(size, size);
    let mut pixels = Vec::with_capacity((fitted_width * grow * fitted_height * grow * 4) as usize);

    for fy in 0..fitted_height {
        let mut row = Vec::with_capacity((fitted_width * grow * 4) as usize);
        for fx in 0..fitted_width {
            let (x0, y0) = (fx * step, fy * step);
            let cell = (x0 / size, y0 / size);
            let texel = match (0..6).find(|&face| cube::preview_cell(face) == cell) {
                Some(face) if format == ImportedFormat::Rgb9e5 => {
                    let (left, top) = (cell.0 * size, cell.1 * size);
                    let mut sum = [0.0f32; 3];
                    let mut count = 0u32;
                    for y in y0..(y0 + step).min(top + size) {
                        for x in x0..(x0 + step).min(left + size) {
                            let at =
                                face * face_bytes + ((y - top) * size + (x - left)) as usize * 4;
                            let packed = u32::from_le_bytes(data[at..at + 4].try_into().unwrap());
                            for (total, value) in sum.iter_mut().zip(from_rgb9e5(packed)) {
                                *total += value;
                            }
                            count += 1;
                        }
                    }
                    let [r, g, b] = sum.map(|total| shown(total / count.max(1) as f32));
                    match channel {
                        PreviewChannel::Rgb => [r, g, b, 255],
                        PreviewChannel::Red => [r, r, r, 255],
                        PreviewChannel::Green => [g, g, g, 255],
                        PreviewChannel::Blue => [b, b, b, 255],
                        PreviewChannel::Alpha => [255, 255, 255, 255],
                    }
                }
                _ => DARK,
            };
            for _ in 0..grow {
                row.extend_from_slice(&texel);
            }
        }

        for _ in 0..grow {
            pixels.extend_from_slice(&row);
        }
    }

    Preview { width: fitted_width * grow, height: fitted_height * grow, pixels }
}

/// A source image as it is, for an editor to draw it in its own pixels: four bytes a pixel, a row
/// at a time from the top, its alpha not multiplied in.
#[cfg(feature = "editor")]
pub struct Source {
    /// How wide what is drawn is.
    pub width: u32,
    /// How tall.
    pub height: u32,
    /// How wide the source is.
    pub source_width: u32,
    /// How tall.
    pub source_height: u32,
    /// The pixels.
    pub pixels: Vec<u8>,
}

/// The image file at `source` as it is - not its import - no wider or taller than `largest`, made
/// smaller evenly where it is larger, and its own size: what the editor cuts it into slices over.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`] for a file that cannot be read or decoded, and for a `largest` of
/// nothing.
#[cfg(feature = "editor")]
pub fn source(source: &Path, largest: u32) -> AbyssResult<Source> {
    if largest == 0 {
        return Err(AbyssError::InvalidImage("a picture has to be at least one pixel".into()));
    }

    // A noise texture's picture is its noise, flat, made at the size shown: a lattice is as many
    // cells across at any size; Curl noise's, its ways as colors.
    if source.to_str().is_some_and(is_noise) {
        let made = noise::Noise::read(source)?;
        let (width, height) = fit(made.width, made.height, largest);
        let pixels = if made.kind == noise::NoiseKind::Curl {
            made.ways(width, height, 1)
        } else {
            made.texels(width, height, 1)
                .iter()
                .flat_map(|&value| [value, value, value, u8::MAX])
                .collect()
        };
        return Ok(Source {
            width,
            height,
            source_width: made.width,
            source_height: made.height,
            pixels,
        });
    }

    if source.to_str().is_some_and(is_packed) {
        return Err(refused(source, PACKED_ALONE));
    }

    let decoded = image::ImageReader::open(source)
        .and_then(|reader| reader.with_guessed_format())
        .map_err(|error| refused(source, &error.to_string()))?
        .decode()
        .map_err(|error| refused(source, &error.to_string()))?
        .into_rgba8();
    Ok(fitted(decoded, largest))
}

/// The image the packed texture `name`'s `channels` make - what [`import_packed_for`] imports -
/// as [`source`] gives an image file: no wider or taller than `largest`, made smaller evenly where
/// it is larger, and its own size. Its numbers as stored, a byte each.
///
/// # Errors
///
/// As [`import_packed_for`]'s reading of its channels and images, and
/// [`AbyssError::InvalidImage`] for a `largest` of nothing.
#[cfg(feature = "editor")]
pub fn packed_source(channels: &str, name: &Path, largest: u32) -> AbyssResult<Source> {
    if largest == 0 {
        return Err(AbyssError::InvalidImage("a picture has to be at least one pixel".into()));
    }
    let channels = packed::channels(channels, name)?;
    let texels = packed::image(&channels, name)?;
    Ok(fitted(image::DynamicImage::ImageRgba32F(texels).into_rgba8(), largest))
}

/// `decoded` no wider or taller than `largest`, made smaller evenly where it is larger, with its
/// own size.
#[cfg(feature = "editor")]
fn fitted(decoded: image::RgbaImage, largest: u32) -> Source {
    let (source_width, source_height) = decoded.dimensions();
    let (width, height) = fit(source_width, source_height, largest);
    let shown = if (width, height) == (source_width, source_height) {
        decoded
    } else {
        image::imageops::resize(&decoded, width, height, image::imageops::FilterType::Triangle)
    };

    Source { width, height, source_width, source_height, pixels: shown.into_raw() }
}

/// The size a texture is imported at: its longest side brought down to `largest`, its shape kept
/// and neither side less than one.
#[cfg(feature = "editor")]
pub(crate) fn fit(width: u32, height: u32, largest: u32) -> (u32, u32) {
    let longest = width.max(height);
    if longest <= largest {
        return (width, height);
    }

    let scale = |side: u32| {
        ((u64::from(side) * u64::from(largest) + u64::from(longest) / 2) / u64::from(longest))
            .max(1) as u32
    };
    (scale(width), scale(height))
}

/// How many mipmaps a texture of this size has, down to one texel: its own level counted.
#[cfg(feature = "editor")]
pub(crate) fn mip_count(width: u32, height: u32) -> u32 {
    32 - width.max(height).max(1).leading_zeros()
}

/// Writes `bytes` to a file beside `path` and moves it over `path`, so nothing reading `path`
/// ever finds part of it. A model's import writes its file the same way.
#[cfg(feature = "editor")]
pub(crate) fn write_whole(path: &Path, bytes: &[u8]) -> std::io::Result<()> {
    if let Some(folder) = path.parent() {
        std::fs::create_dir_all(folder)?;
    }

    let mut partial = path.as_os_str().to_owned();
    partial.push(".partial");
    let partial = std::path::PathBuf::from(partial);

    std::fs::write(&partial, bytes)?;
    std::fs::rename(&partial, path).inspect_err(|_| {
        let _ = std::fs::remove_file(&partial);
    })
}

#[cfg(feature = "editor")]
fn refused(path: &Path, why: &str) -> AbyssError {
    AbyssError::InvalidImage(format!("`{}` could not be imported: {why}", path.display()))
}

fn unreadable(path: &Path, why: &str) -> AbyssError {
    AbyssError::InvalidImage(format!(
        "`{}` could not be read as an imported texture: {why}",
        path.display()
    ))
}

/// The edge rule a wrap gives an import's mipmaps.
#[cfg(feature = "editor")]
impl resample::Edges {
    fn of(wrap: ImportWrap) -> Self {
        match wrap {
            ImportWrap::Clamp => Self::Clamp,
            ImportWrap::Mirror => Self::Mirror,
            ImportWrap::Repeat | ImportWrap::Default => Self::Repeat,
        }
    }
}

/// The edge rules an image's wraps give its mipmaps, across and down.
#[cfg(feature = "editor")]
impl resample::Sides {
    fn of(wanted: &crate::import::ImageImport) -> Self {
        Self { across: resample::Edges::of(wanted.wrap), down: resample::Edges::of(wanted.wrap_v) }
    }
}
