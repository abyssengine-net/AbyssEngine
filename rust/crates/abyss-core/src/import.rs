//! What a file says about how it should be read.
//!
//! # A property of the file
//!
//! A glTF file records geometry with +Z forward, which is not the engine's forward. A PNG holds
//! bytes that are either a chosen color or a number a shader reads, and nothing in the file says
//! which. A texture is sampled smoothly or in blocks. Each of these is a property of the file, not
//! of the renderer or the caller, and the answer is the same every time the file is loaded, by a
//! game, an editor, or a scene opened years later. So it is kept beside the file, where every load
//! finds it.
//!
//! # What is here and what is upstream
//!
//! An image's half is upstream's. Bevy's image loader takes settings, `ImageLoaderSettings`
//! (bevy_image 0.20.1, `src/image_loader.rs:134`), and a load can override them without the asset
//! processor the engine does not enable: `asset_server.load_builder().with_settings(..)`
//! (bevy_asset 0.20.1, `src/server/mod.rs:1737`). A model's half is the engine's own importer's
//! ([`crate::model`]), since a model is read from its import and never from its source.
//!
//! What this module adds is a name for each setting that can cross the FFI. Bevy's settings types
//! are `#[repr(Rust)]`, hold `Option`s and strings, and are built for serde; none of that can be a
//! struct C# writes. [`ImportSettings`] is twenty-five numbers, explicit discriminants or plain
//! counts, in the same shape and for the same reason as
//! [`MaterialSpec`](crate::asset::MaterialSpec).
//!
//! # Nothing said is the defaults
//!
//! Every setting has a zero meaning the file did not say. A model's defaults (its axes and scale
//! as the file has them, the index size its vertex count needs, its own normals and tangents, each
//! computed where it has none) are written once, in [`ImportSettings::model`]. An image's defaults
//! are what every unconfigured texture is imported with (mipmaps, a box filter, at most 2048,
//! bilinear and tiling), so a project gets mipmaps without anyone visiting each file; they are
//! written once, in [`ImportSettings::image`].
//!
//! # One answer per file
//!
//! Bevy deduplicates a load by path: a second load of a file already loading returns the first
//! handle, and its settings are never applied (bevy_asset 0.20.1, `src/server/mod.rs:1787`). For
//! settings passed per call that would be a trap: two callers, two answers, and whichever ran
//! first wins silently. Settings that belong to the file have only one answer:
//! `models/x.gltf#Mesh0/Primitive0` and `models/x.gltf#Mesh1/Primitive0` are two loads of one file
//! and read the same sidecar.

use bevy_image::{
    ImageAddressMode, ImageFilterMode, ImageLoaderSettings, ImageSampler, ImageSamplerDescriptor,
};

use crate::error::{AbyssError, AbyssResult};

/// What to do about the axes a model file was authored in.
///
/// glTF is +Z forward; this engine, following Bevy, is -Z forward (bevy_gltf 0.20.1,
/// `src/convert_coordinates.rs:32`). A model exported by somebody else is in the first of those
/// and has to be turned into the second by somebody.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportAxes {
    /// Leave the file's axes alone, which is what this engine has always done.
    #[default]
    AsFile = 0,
    /// Turn the geometry into the engine's convention as it is read.
    Convert = 1,
}

/// What the numbers in an image file mean.
///
/// A base color texture holds colors somebody looked at, encoded for an eye; a normal map, a
/// roughness map or a mask holds numbers a shader does arithmetic on. Reading one as the other is
/// the most common texture mistake there is, and no image format records which it is.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportColor {
    /// Let the format decide, which is Bevy's default of sRGB for everything it cannot tell.
    #[default]
    AsFormat = 0,
    /// Color somebody chose: the bytes are sRGB-encoded and the hardware decodes them.
    Srgb = 1,
    /// Numbers a shader reads: the bytes are the values, untouched.
    Linear = 2,
}

/// How a texture is sampled when a pixel covers more or fewer than one texel.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportFilter {
    /// Nothing said, which is [`Bilinear`](Self::Bilinear).
    #[default]
    Default = 0,
    /// The nearest texel, and the nearest mipmap: what pixel art wants and smoothing destroys.
    Point = 1,
    /// Blended between texels, and the nearest mipmap: a seam where one mipmap meets the next.
    Bilinear = 2,
    /// Blended between texels and between mipmaps.
    Trilinear = 3,
}

/// What a texture does outside its own edges.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportWrap {
    /// Nothing said, which is [`Repeat`](Self::Repeat).
    #[default]
    Default = 0,
    /// The edge texel goes on for ever.
    Clamp = 1,
    /// The texture tiles.
    Repeat = 2,
    /// The texture tiles, flipped every other time.
    Mirror = 3,
}

/// Whether an imported texture has a mipmap chain.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportMipmaps {
    /// Nothing said, which is [`On`](Self::On).
    #[default]
    Default = 0,
    /// Every level down to one texel.
    On = 1,
    /// The texture as it is and nothing smaller: a sprite's or an interface's, drawn at its size.
    Off = 2,
}

/// How each mipmap is made from the one above it.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportMipFilter {
    /// Nothing said, which is [`Box`](Self::Box).
    #[default]
    Default = 0,
    /// The average of each two by two: soft, and what most textures want.
    Box = 1,
    /// A Kaiser-windowed sinc over six texels: sharper as it shrinks, at a little ringing.
    Kaiser = 2,
}

/// What a texture is for, which decides how its numbers are read and what it is imported as.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportTextureType {
    /// A picture: color as its sRGB setting says.
    #[default]
    Default = 0,
    /// A normal map: numbers, whatever its sRGB setting says.
    NormalMap = 1,
    /// A sprite or an interface's picture: color, drawn at its size.
    Sprite = 2,
    /// One channel, its red, as numbers: a mask, a height, a roughness.
    SingleChannel = 3,
    /// A sky: six faces of a cube texture, made from a panorama, a cross or a strip of faces and
    /// kept as light; see `crate::texture::cube`.
    Cubemap = 4,
}

/// Whether a texture is flat or a volume.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportShape {
    /// A 2D texture.
    #[default]
    Flat = 0,
    /// A 3D texture, its slices laid out in its image in a grid of [`ImportSettings::columns`]
    /// by [`ImportSettings::rows`], left to right and then top to bottom, the first slice at the
    /// top left: a fog volume's density, a cloud's shape. See `crate::texture::volume`.
    Volume = 1,
}

/// Whether an imported texture is block-compressed, and how well.
///
/// A compressed texture is kept on the GPU in blocks of texels, a fixed number of bytes each, which
/// the hardware decodes as it samples: a quarter or an eighth of the memory, at some of its detail.
/// Which format a texture takes follows from its type, whether it has alpha, and the GPUs it is
/// imported for ([`ImportGpu`]); see `crate::texture`.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportCompression {
    /// Nothing said, which is [`NormalQuality`](Self::NormalQuality).
    #[default]
    Default = 0,
    /// Every texel as it was made, four bytes each, or one for a single channel.
    Uncompressed = 1,
    /// The smallest format the platform has. On a desktop GPU that is the format
    /// [`NormalQuality`](Self::NormalQuality) picks: its block formats are all one size. On a
    /// phone's, ASTC 8x8.
    LowQuality = 2,
    /// BC1 for color, BC3 for color with alpha, BC5 for a normal map, BC4 for a single channel. On
    /// a phone's GPU ASTC 6x6, or 4x4 for a normal map, a sprite, and a texture filtered by the
    /// nearest texel, whose sizes are kept.
    NormalQuality = 3,
    /// BC7 for color, with alpha or without: the same memory as BC3, and nearer the picture. On a
    /// phone's GPU ASTC 4x4.
    HighQuality = 4,
}

/// Which GPUs a texture is imported for, which decides the formats it can take.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportGpu {
    /// A desktop's, and a browser's on one: Windows, Linux and macOS, which sample the BC formats.
    #[default]
    Desktop = 0,
    /// A phone's or a tablet's, which samples ASTC and no BC format: Android's.
    Mobile = 1,
}

/// The block a texture imported for a phone takes, where its platform's settings name one: its
/// Format. [`Automatic`](Self::Automatic) is the one its Compression picks.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportFormat {
    /// The block its Compression picks; see [`ImportCompression`].
    #[default]
    Automatic = 0,
    /// ASTC 4x4: eight bits a texel.
    Astc4x4 = 1,
    /// ASTC 5x5: 5.12 bits a texel.
    Astc5x5 = 2,
    /// ASTC 6x6: 3.56 bits a texel.
    Astc6x6 = 3,
    /// ASTC 8x8: two bits a texel.
    Astc8x8 = 4,
}

/// What a texture is imported for, as two numbers, as [`ImportSettings`] is numbers and for the
/// same reason: its platform's GPUs, and the format its platform's settings name. Zero is a
/// desktop's, the format its Compression picks, which every texture the editor draws is imported
/// for.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct ImportTarget {
    /// An [`ImportGpu`].
    pub gpu: u32,
    /// An [`ImportFormat`]; [`ImportGpu::Mobile`] only.
    pub format: u32,
}

/// What an [`ImportTarget`]'s numbers say.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct TextureTarget {
    /// The GPUs it is imported for.
    pub gpu: ImportGpu,
    /// The format its platform's settings name.
    pub format: ImportFormat,
}

impl ImportTarget {
    /// A desktop's, which the editor draws with.
    pub const DESKTOP: Self = Self { gpu: 0, format: 0 };

    /// What its numbers say.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImportSettings`] for a number this build does not name, as
    /// [`ImportSettings::image`] refuses one.
    pub fn target(&self) -> AbyssResult<TextureTarget> {
        Ok(TextureTarget {
            gpu: match self.gpu {
                0 => ImportGpu::Desktop,
                1 => ImportGpu::Mobile,
                other => return Err(unknown("target", other)),
            },
            format: match self.format {
                0 => ImportFormat::Automatic,
                1 => ImportFormat::Astc4x4,
                2 => ImportFormat::Astc5x5,
                3 => ImportFormat::Astc6x6,
                4 => ImportFormat::Astc8x8,
                other => return Err(unknown("format", other)),
            },
        })
    }
}

/// How big each number of an imported mesh's index buffer is: its Index Format.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportIndexFormat {
    /// Two bytes where every vertex can be named in them - 65,535 vertices or fewer - and four
    /// where not, a mesh at a time.
    #[default]
    Auto = 0,
    /// Two bytes, for every mesh they can name every vertex of; four for a mesh they cannot.
    UInt16 = 1,
    /// Four bytes, whatever the mesh.
    UInt32 = 2,
}

/// Where an imported mesh's normals come from: its Normals.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportNormals {
    /// Nothing said, which is [`Import`](Self::Import).
    #[default]
    Default = 0,
    /// The file's, or calculated as [`Calculate`](Self::Calculate) calculates them for a mesh
    /// that has none.
    Import = 1,
    /// Calculated, whatever the file has: smooth across an edge whose faces meet flatter than the
    /// smoothing angle, sharp across one that does not.
    Calculate = 2,
    /// None: a mesh drawn unlit needs none.
    None = 3,
}

/// Where an imported mesh's blend shapes' turns of its normals come from: its Blend Shape Normals.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportShapeNormals {
    /// Nothing said, which is [`Import`](Self::Import).
    #[default]
    Default = 0,
    /// The file's, or calculated as [`Calculate`](Self::Calculate) calculates them for a shape the
    /// file gives none, or where the mesh's own normals are calculated.
    Import = 1,
    /// Calculated from where each shape moves the vertices, whatever the file has.
    Calculate = 2,
    /// None: a shape moves the vertices and is lit as the mesh is.
    None = 3,
}

/// Where an imported mesh's tangents come from: its Tangents.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImportTangents {
    /// Nothing said, which is [`Import`](Self::Import).
    #[default]
    Default = 0,
    /// The file's, or calculated by MikkTSpace for a mesh that has none.
    Import = 1,
    /// Calculated by MikkTSpace, whatever the file has.
    Calculate = 2,
    /// None: sixteen bytes a vertex fewer, for a mesh nothing normal-mapped is drawn on.
    None = 3,
}

/// How one file should be read, as twenty-five numbers.
///
/// Numbers for the same reason as [`MaterialSpec`](crate::asset::MaterialSpec): this is a value
/// C# writes and the FFI copies, and Bevy's own settings types are `#[repr(Rust)]` with `Option`s
/// and strings. Each field is a `u32` behind an enum of explicit discriminants or a plain count,
/// so what crosses is a contract the engine wrote down, not a layout a Bevy upgrade could
/// renumber.
///
/// [`ImportSettings::default`] is all zeros, the value for an unconfigured file, and
/// [`says_nothing`](Self::says_nothing) is true of it. For a model that means the defaults
/// [`model`](Self::model) fills in; for an image, the defaults every unconfigured texture gets (a
/// mipmap chain made with a box filter, at most 2048, bilinear, tiling and compressed at normal
/// quality), which [`image`](Self::image) fills in.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct ImportSettings {
    /// An [`ImportAxes`]; models only.
    pub axes: u32,
    /// An [`ImportColor`]; images only.
    pub color: u32,
    /// An [`ImportFilter`]; images only.
    pub filter: u32,
    /// An [`ImportWrap`] across, past its left and right edges, and through a 3D texture's slices;
    /// images only.
    pub wrap: u32,
    /// An [`ImportMipmaps`]; images only.
    pub mipmaps: u32,
    /// An [`ImportMipFilter`]; images only.
    pub mip_filter: u32,
    /// The longest side an imported image may have, a power of two from 32 to 8192, or zero for
    /// 2048; images only.
    pub max_size: u32,
    /// How many samples a slanted surface may take of it, 1 to 16, or zero for 1; images only.
    pub aniso: u32,
    /// An [`ImportTextureType`]; images only.
    pub texture_type: u32,
    /// An [`ImportCompression`]; images only.
    pub compression: u32,
    /// The Scale Factor a model's positions are multiplied by, the bits of an `f32` greater than
    /// zero, or zero for 1; models only.
    pub scale: u32,
    /// An [`ImportIndexFormat`]; models only.
    pub index_format: u32,
    /// An [`ImportNormals`]; models only.
    pub normals: u32,
    /// The Smoothing Angle normals are calculated with, in whole degrees and one more than the
    /// angle - 1 for 0 degrees, 181 for 180 degrees - so that zero can mean nothing said, which is
    /// 60 degrees; models only.
    pub smoothing_angle: u32,
    /// An [`ImportTangents`]; models only.
    pub tangents: u32,
    /// Whether a model's prefab keeps a root of its own, named after its file, above the one node
    /// at the top of the file - 1 - or makes that node its root - 0; models only, and read by the
    /// editor's prefab of the model rather than by its import.
    pub preserve_hierarchy: u32,
    /// Whether a model's meshes' blend shapes are imported - 0 or 1 - or left out - 2; models only.
    pub blend_shapes: u32,
    /// An [`ImportShapeNormals`]; models only.
    pub blend_shape_normals: u32,
    /// Whether a model's meshes cast shadows - 0 or 1 - or not - 2; models only, and read by the
    /// editor's prefab of the model rather than by its import.
    pub cast_shadows: u32,
    /// Whether shadows fall on a model's meshes - 0 or 1 - or not - 2; models only, and read by
    /// the editor's prefab of the model rather than by its import.
    pub receive_shadows: u32,
    /// Whether a model's cameras are imported - 0 or 1 - or left out - 2; models only.
    pub import_cameras: u32,
    /// An [`ImportShape`]; images only.
    pub shape: u32,
    /// How many slices across a 3D texture's image holds, from 1 to
    /// [`MOST_SLICES_ACROSS`](Self::MOST_SLICES_ACROSS), or zero for 1; images only.
    pub columns: u32,
    /// How many rows of slices a 3D texture's image holds, from 1 to
    /// [`MOST_SLICES_ACROSS`](Self::MOST_SLICES_ACROSS), or zero for 1; images only.
    pub rows: u32,
    /// An [`ImportWrap`] down, past its top and bottom edges, or zero for what
    /// [`wrap`](Self::wrap) says; images only.
    pub wrap_v: u32,
}

/// What a model's settings say, with what was not said filled in: how its meshes are imported.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct ModelImport {
    /// Whether its axes are turned into the engine's.
    pub axes: ImportAxes,
    /// What its positions are multiplied by.
    pub scale: f32,
    /// How big each number of its index buffers is.
    pub index_format: ImportIndexFormat,
    /// [`ImportNormals::Import`], [`ImportNormals::Calculate`] or [`ImportNormals::None`].
    pub normals: ImportNormals,
    /// The angle, in degrees, up to which two faces meeting at an edge are smoothed across it.
    pub smoothing_angle: u32,
    /// [`ImportTangents::Import`], [`ImportTangents::Calculate`] or [`ImportTangents::None`].
    pub tangents: ImportTangents,
    /// Whether its prefab keeps a root of its own above the one node at the top of its file.
    pub preserve_hierarchy: bool,
    /// Whether its meshes' blend shapes, glTF's morph targets, are imported.
    pub blend_shapes: bool,
    /// [`ImportShapeNormals::Import`], [`ImportShapeNormals::Calculate`] or
    /// [`ImportShapeNormals::None`].
    pub shape_normals: ImportShapeNormals,
    /// Whether its meshes cast shadows, which its prefab says.
    pub cast_shadows: bool,
    /// Whether shadows fall on its meshes, which its prefab says.
    pub receive_shadows: bool,
    /// Whether its cameras are imported.
    pub cameras: bool,
}

/// What an image's settings say, with what was not said filled in: how it is imported and how it
/// is sampled.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct ImageImport {
    /// What its numbers mean.
    pub color: ImportColor,
    /// [`ImportFilter::Point`], [`ImportFilter::Bilinear`] or [`ImportFilter::Trilinear`].
    pub filter: ImportFilter,
    /// [`ImportWrap::Clamp`], [`ImportWrap::Repeat`] or [`ImportWrap::Mirror`]: what it does past
    /// its left and right edges, and a 3D texture past its first and last slices.
    pub wrap: ImportWrap,
    /// The same, past its top and bottom edges.
    pub wrap_v: ImportWrap,
    /// Whether it has a mipmap chain.
    pub mipmaps: bool,
    /// [`ImportMipFilter::Box`] or [`ImportMipFilter::Kaiser`].
    pub mip_filter: ImportMipFilter,
    /// The longest side it may have.
    pub max_size: u32,
    /// How many samples a slanted surface may take of it.
    pub aniso: u32,
    /// What it is for.
    pub texture_type: ImportTextureType,
    /// [`ImportCompression::Uncompressed`], [`ImportCompression::LowQuality`],
    /// [`ImportCompression::NormalQuality`] or [`ImportCompression::HighQuality`].
    pub compression: ImportCompression,
    /// Whether it is flat or a volume.
    pub shape: ImportShape,
    /// How many slices across its image holds: one for a flat texture.
    pub columns: u32,
    /// How many rows of slices its image holds: one for a flat texture.
    pub rows: u32,
}

impl ImageImport {
    /// Whether its colors are sRGB-encoded, which [`ImportColor::AsFormat`] takes them to be: what
    /// Bevy's loader takes a PNG to be (bevy_image 0.20.1, `src/image_loader.rs:176`).
    ///
    /// A normal map and a single channel are numbers whatever their color setting says.
    pub fn srgb(&self) -> bool {
        self.color != ImportColor::Linear
            && !matches!(
                self.texture_type,
                ImportTextureType::NormalMap | ImportTextureType::SingleChannel
            )
    }

    /// The sampler it is drawn with.
    ///
    /// **More than one sample needs every filter linear**, which wgpu refuses a sampler without
    /// (wgpu-types 29, `SamplerDescriptor::anisotropy_clamp`): a bilinear texture asked for more
    /// is blended between its mipmaps too, and a point-filtered one takes one sample, its
    /// anisotropy unused.
    pub fn sampler(&self) -> ImageSamplerDescriptor {
        let address = |wrap| match wrap {
            ImportWrap::Clamp => ImageAddressMode::ClampToEdge,
            ImportWrap::Mirror => ImageAddressMode::MirrorRepeat,
            ImportWrap::Repeat | ImportWrap::Default => ImageAddressMode::Repeat,
        };

        let mut sampler = ImageSamplerDescriptor {
            address_mode_u: address(self.wrap),
            address_mode_v: address(self.wrap_v),
            address_mode_w: address(self.wrap),
            ..ImageSamplerDescriptor::default()
        };

        match self.filter {
            ImportFilter::Point => {
                sampler.set_filter(ImageFilterMode::Nearest);
            }
            ImportFilter::Trilinear => {
                sampler.set_filter(ImageFilterMode::Linear);
            }
            ImportFilter::Bilinear | ImportFilter::Default => {
                sampler.mag_filter = ImageFilterMode::Linear;
                sampler.min_filter = ImageFilterMode::Linear;
                sampler.mipmap_filter = ImageFilterMode::Nearest;
            }
        }

        if self.aniso > 1 && self.filter != ImportFilter::Point {
            sampler.mipmap_filter = ImageFilterMode::Linear;
            sampler.anisotropy_clamp = self.aniso as u16;
        }

        sampler
    }
}

impl ImportSettings {
    /// The settings of a file nobody has configured.
    pub const NOTHING_SAID: Self = Self {
        axes: 0,
        color: 0,
        filter: 0,
        wrap: 0,
        mipmaps: 0,
        mip_filter: 0,
        max_size: 0,
        aniso: 0,
        texture_type: 0,
        compression: 0,
        scale: 0,
        index_format: 0,
        normals: 0,
        smoothing_angle: 0,
        tangents: 0,
        preserve_hierarchy: 0,
        blend_shapes: 0,
        blend_shape_normals: 0,
        cast_shadows: 0,
        receive_shadows: 0,
        import_cameras: 0,
        shape: 0,
        columns: 0,
        rows: 0,
        wrap_v: 0,
    };

    /// The longest side an image is imported at when nothing was said.
    pub const DEFAULT_MAX_SIZE: u32 = 2048;

    /// The most columns, or rows, of slices a 3D texture's image may hold.
    pub const MOST_SLICES_ACROSS: u32 = 256;

    /// The angle normals are smoothed up to when nothing was said.
    pub const DEFAULT_SMOOTHING_ANGLE: u32 = 60;

    /// Whether these settings say anything at all.
    pub fn says_nothing(&self) -> bool {
        *self == Self::NOTHING_SAID
    }

    /// What a model's axes are to be, or an error naming a number this build does not know.
    ///
    /// **Refused rather than clamped**, for the reason [`AlphaKind::from_u32`] is: a number the
    /// engine does not name came from a caller who chose it, and reading the file the old way
    /// would hide either a build mismatch or a mistake.
    ///
    /// [`AlphaKind::from_u32`]: crate::asset::AlphaKind::from_u32
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImportSettings`], with the field and the number in the message.
    pub fn axes(&self) -> AbyssResult<ImportAxes> {
        match self.axes {
            0 => Ok(ImportAxes::AsFile),
            1 => Ok(ImportAxes::Convert),
            other => Err(unknown("axes", other)),
        }
    }

    /// What an image's settings say, with what was not said filled in.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImportSettings`] naming the first field holding a number this build
    /// does not name, or a size or a count out of its range; and for a 3D texture of a type other
    /// than Default or Single Channel.
    pub fn image(&self) -> AbyssResult<ImageImport> {
        let across = |field: &str, count: u32| match count {
            0 => Ok(1),
            count @ 1..=Self::MOST_SLICES_ACROSS => Ok(count),
            other => Err(AbyssError::InvalidImportSettings(format!(
                "{other} is not a number of {field}: it is from 1 to {}",
                Self::MOST_SLICES_ACROSS
            ))),
        };

        let wrap = match self.wrap {
            0 | 2 => ImportWrap::Repeat,
            1 => ImportWrap::Clamp,
            3 => ImportWrap::Mirror,
            other => return Err(unknown("wrap", other)),
        };

        let image = ImageImport {
            color: match self.color {
                0 => ImportColor::AsFormat,
                1 => ImportColor::Srgb,
                2 => ImportColor::Linear,
                other => return Err(unknown("color", other)),
            },
            filter: match self.filter {
                0 | 2 => ImportFilter::Bilinear,
                1 => ImportFilter::Point,
                3 => ImportFilter::Trilinear,
                other => return Err(unknown("filter", other)),
            },
            wrap,
            wrap_v: match self.wrap_v {
                0 => wrap,
                1 => ImportWrap::Clamp,
                2 => ImportWrap::Repeat,
                3 => ImportWrap::Mirror,
                other => return Err(unknown("wrap V", other)),
            },
            mipmaps: match self.mipmaps {
                0 | 1 => true,
                2 => false,
                other => return Err(unknown("mipmaps", other)),
            },
            mip_filter: match self.mip_filter {
                0 | 1 => ImportMipFilter::Box,
                2 => ImportMipFilter::Kaiser,
                other => return Err(unknown("mip filter", other)),
            },
            max_size: match self.max_size {
                0 => Self::DEFAULT_MAX_SIZE,
                size if size.is_power_of_two() && (32..=8192).contains(&size) => size,
                other => {
                    return Err(AbyssError::InvalidImportSettings(format!(
                        "{other} is not a max size: it is a power of two from 32 to 8192"
                    )));
                }
            },
            aniso: match self.aniso {
                0 => 1,
                count @ 1..=16 => count,
                other => {
                    return Err(AbyssError::InvalidImportSettings(format!(
                        "{other} is not an aniso level: it is from 1 to 16"
                    )));
                }
            },
            texture_type: match self.texture_type {
                0 => ImportTextureType::Default,
                1 => ImportTextureType::NormalMap,
                2 => ImportTextureType::Sprite,
                3 => ImportTextureType::SingleChannel,
                4 => ImportTextureType::Cubemap,
                other => return Err(unknown("texture type", other)),
            },
            compression: match self.compression {
                0 | 3 => ImportCompression::NormalQuality,
                1 => ImportCompression::Uncompressed,
                2 => ImportCompression::LowQuality,
                4 => ImportCompression::HighQuality,
                other => return Err(unknown("compression", other)),
            },
            shape: match self.shape {
                0 => ImportShape::Flat,
                1 => ImportShape::Volume,
                other => return Err(unknown("shape", other)),
            },
            columns: across("columns", self.columns)?,
            rows: across("rows", self.rows)?,
        };

        // A volume's texels are its color or its one channel as they are: a normal map's Z made
        // from X and Y, a sprite's shape, a sky's faces are all a flat texture's. How many slices
        // its grid holds is its image's to say, a noise texture's being made as deep as it says.
        if image.shape == ImportShape::Volume
            && !matches!(
                image.texture_type,
                ImportTextureType::Default | ImportTextureType::SingleChannel
            )
        {
            return Err(AbyssError::InvalidImportSettings(
                "a 3D texture's Texture Type is Default or Single Channel".into(),
            ));
        }

        Ok(image)
    }

    /// What a model's settings say, with what was not said filled in.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImportSettings`] naming the first field holding a number this build
    /// does not name, a scale that is not a number greater than zero, or an angle past 180 degrees.
    pub fn model(&self) -> AbyssResult<ModelImport> {
        Ok(ModelImport {
            axes: self.axes()?,
            scale: match self.scale {
                0 => 1.0,
                bits => match f32::from_bits(bits) {
                    scale if scale.is_finite() && scale > 0.0 => scale,
                    other => {
                        return Err(AbyssError::InvalidImportSettings(format!(
                            "{other} is not a scale factor: it is a number greater than zero"
                        )));
                    }
                },
            },
            index_format: match self.index_format {
                0 => ImportIndexFormat::Auto,
                1 => ImportIndexFormat::UInt16,
                2 => ImportIndexFormat::UInt32,
                other => return Err(unknown("index format", other)),
            },
            normals: match self.normals {
                0 | 1 => ImportNormals::Import,
                2 => ImportNormals::Calculate,
                3 => ImportNormals::None,
                other => return Err(unknown("normals", other)),
            },
            smoothing_angle: match self.smoothing_angle {
                0 => Self::DEFAULT_SMOOTHING_ANGLE,
                above @ 1..=181 => above - 1,
                other => {
                    return Err(AbyssError::InvalidImportSettings(format!(
                        "{other} is not a smoothing angle: it is one more than 0° to 180°, 1 to 181"
                    )));
                }
            },
            tangents: match self.tangents {
                0 | 1 => ImportTangents::Import,
                2 => ImportTangents::Calculate,
                3 => ImportTangents::None,
                other => return Err(unknown("tangents", other)),
            },
            preserve_hierarchy: match self.preserve_hierarchy {
                0 => false,
                1 => true,
                other => return Err(unknown("preserve hierarchy", other)),
            },
            blend_shapes: match self.blend_shapes {
                0 | 1 => true,
                2 => false,
                other => return Err(unknown("blend shapes", other)),
            },
            shape_normals: match self.blend_shape_normals {
                0 | 1 => ImportShapeNormals::Import,
                2 => ImportShapeNormals::Calculate,
                3 => ImportShapeNormals::None,
                other => return Err(unknown("blend shape normals", other)),
            },
            cast_shadows: on_or_off(self.cast_shadows, "cast shadows")?,
            receive_shadows: on_or_off(self.receive_shadows, "receive shadows")?,
            cameras: on_or_off(self.import_cameras, "import cameras")?,
        })
    }

    /// Every setting read, or an error naming the first this build cannot.
    ///
    /// # Errors
    ///
    /// As [`image`](Self::image) and [`model`](Self::model).
    pub fn read(&self) -> AbyssResult<()> {
        self.image()?;
        self.model()?;
        Ok(())
    }

    /// Writes what these settings say into a load of an image's source file, the PNG itself.
    ///
    /// What a texture is drawn with before its import into the project's cache has landed, or in
    /// a world with no cache: its own sampler, the same one the import is drawn with, and its
    /// colors read as the file says - but one level, at the file's size. See
    /// [`crate::texture`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImportSettings`] for a number this build does not name.
    pub(crate) fn apply_to_image(&self, settings: &mut ImageLoaderSettings) -> AbyssResult<()> {
        let image = self.image()?;

        match image.color {
            ImportColor::AsFormat => {}
            ImportColor::Srgb => settings.is_srgb = true,
            ImportColor::Linear => settings.is_srgb = false,
        }

        settings.sampler = ImageSampler::Descriptor(image.sampler());
        Ok(())
    }
}

fn unknown(field: &str, value: u32) -> AbyssError {
    AbyssError::InvalidImportSettings(format!("{value} is not an import {field} this build names"))
}

/// A switch a setting word holds: on for 0, nothing said, or 1; off for 2.
fn on_or_off(value: u32, field: &str) -> AbyssResult<bool> {
    match value {
        0 | 1 => Ok(true),
        2 => Ok(false),
        other => Err(unknown(field, other)),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The value a file nobody configured has: no model setting, and the import's defaults for an
    /// image.
    #[test]
    fn nothing_said_is_the_import_s_defaults_for_an_image() {
        let settings = ImportSettings::default();

        assert!(settings.says_nothing());
        assert_eq!(settings, ImportSettings::NOTHING_SAID);

        let image = settings.image().unwrap();
        assert_eq!(image.color, ImportColor::AsFormat);
        assert!(image.srgb(), "a PNG is color unless it says otherwise");
        assert_eq!(image.filter, ImportFilter::Bilinear);
        assert_eq!(image.wrap, ImportWrap::Repeat);
        assert_eq!(image.wrap_v, ImportWrap::Repeat);
        assert!(image.mipmaps);
        assert_eq!(image.mip_filter, ImportMipFilter::Box);
        assert_eq!(image.max_size, 2048);
        assert_eq!(image.aniso, 1);
        assert_eq!(image.texture_type, ImportTextureType::Default);
        assert_eq!(image.compression, ImportCompression::NormalQuality);
    }

    /// A model nobody configured is imported with the defaults: the file's scale and axes, the
    /// index size each mesh needs, its own normals and tangents, and 60 degrees where normals are
    /// calculated.
    #[test]
    fn nothing_said_is_the_defaults_for_a_model() {
        let model = ImportSettings::default().model().unwrap();

        assert_eq!(model.axes, ImportAxes::AsFile);
        assert_eq!(model.scale, 1.0);
        assert_eq!(model.index_format, ImportIndexFormat::Auto);
        assert_eq!(model.normals, ImportNormals::Import);
        assert_eq!(model.smoothing_angle, 60);
        assert_eq!(model.tangents, ImportTangents::Import);
        assert!(!model.preserve_hierarchy);
    }

    /// A model's settings as they are said: the scale as the float its bits are, and the angle
    /// one less than the number, so that 0 degrees can be said at all.
    #[test]
    fn a_model_s_settings_are_read_as_they_are_said() {
        let model = ImportSettings {
            axes: ImportAxes::Convert as u32,
            scale: 0.01f32.to_bits(),
            index_format: ImportIndexFormat::UInt32 as u32,
            normals: ImportNormals::Calculate as u32,
            smoothing_angle: 1,
            tangents: ImportTangents::None as u32,
            preserve_hierarchy: 1,
            ..Default::default()
        }
        .model()
        .unwrap();

        assert_eq!(model.axes, ImportAxes::Convert);
        assert_eq!(model.scale, 0.01);
        assert_eq!(model.index_format, ImportIndexFormat::UInt32);
        assert_eq!(model.normals, ImportNormals::Calculate);
        assert_eq!(model.smoothing_angle, 0, "1 is 0°");
        assert_eq!(model.tangents, ImportTangents::None);
        assert!(model.preserve_hierarchy);

        let flattest = ImportSettings { smoothing_angle: 181, ..Default::default() };
        assert_eq!(flattest.model().unwrap().smoothing_angle, 180);
    }

    /// The struct the ABI names is the struct this crate has.
    #[test]
    fn import_settings_are_the_size_the_abi_names() {
        assert_eq!(core::mem::size_of::<ImportSettings>(), 100);
        assert_eq!(core::mem::align_of::<ImportSettings>(), 4);
    }

    /// A number this build does not name is refused, and the message says which field.
    #[test]
    fn a_setting_the_build_does_not_name_is_refused() {
        for (settings, field, number) in [
            (ImportSettings { wrap: 9, ..Default::default() }, "wrap", "9"),
            (ImportSettings { wrap_v: 4, ..Default::default() }, "wrap V", "4"),
            (ImportSettings { filter: 4, ..Default::default() }, "filter", "4"),
            (ImportSettings { mipmaps: 3, ..Default::default() }, "mipmaps", "3"),
            (ImportSettings { mip_filter: 3, ..Default::default() }, "mip filter", "3"),
            (ImportSettings { max_size: 1000, ..Default::default() }, "max size", "1000"),
            (ImportSettings { max_size: 16384, ..Default::default() }, "max size", "16384"),
            (ImportSettings { aniso: 17, ..Default::default() }, "aniso", "17"),
            (ImportSettings { texture_type: 5, ..Default::default() }, "texture type", "5"),
            (ImportSettings { compression: 5, ..Default::default() }, "compression", "5"),
            (ImportSettings { axes: 2, ..Default::default() }, "axes", "2"),
            (ImportSettings { index_format: 3, ..Default::default() }, "index format", "3"),
            (ImportSettings { normals: 4, ..Default::default() }, "normals", "4"),
            (ImportSettings { tangents: 4, ..Default::default() }, "tangents", "4"),
            (
                ImportSettings { preserve_hierarchy: 2, ..Default::default() },
                "preserve hierarchy",
                "2",
            ),
            (
                ImportSettings { smoothing_angle: 182, ..Default::default() },
                "smoothing angle",
                "182",
            ),
            (ImportSettings { scale: (-2f32).to_bits(), ..Default::default() }, "scale", "-2"),
            (ImportSettings { scale: f32::NAN.to_bits(), ..Default::default() }, "scale", "NaN"),
        ] {
            match settings.read() {
                Err(AbyssError::InvalidImportSettings(why)) => {
                    assert!(why.contains(field), "the message names the {field}: {why}");
                    assert!(why.contains(number), "the message names the number: {why}");
                }
                other => panic!("{settings:?} should be refused, not {other:?}"),
            }
        }

        let ends = ImportSettings { max_size: 32, aniso: 16, ..Default::default() };
        assert_eq!(ends.image().unwrap().max_size, 32);
        assert_eq!(ImportSettings { max_size: 8192, ..ends }.image().unwrap().max_size, 8192);
    }

    /// Each filter as it is named: point, bilinear between texels and not mipmaps, trilinear
    /// between both; and the wraps.
    #[test]
    fn the_filters_and_wraps_are_as_named() {
        let sampler = |filter: ImportFilter, wrap: ImportWrap| {
            ImportSettings { filter: filter as u32, wrap: wrap as u32, ..Default::default() }
                .image()
                .unwrap()
                .sampler()
        };

        let point = sampler(ImportFilter::Point, ImportWrap::Clamp);
        assert_eq!(
            (point.mag_filter, point.min_filter, point.mipmap_filter),
            (ImageFilterMode::Nearest, ImageFilterMode::Nearest, ImageFilterMode::Nearest)
        );
        assert_eq!(point.address_mode_u, ImageAddressMode::ClampToEdge);

        let bilinear = sampler(ImportFilter::Default, ImportWrap::Default);
        assert_eq!(
            (bilinear.mag_filter, bilinear.min_filter, bilinear.mipmap_filter),
            (ImageFilterMode::Linear, ImageFilterMode::Linear, ImageFilterMode::Nearest)
        );
        assert_eq!(bilinear.address_mode_u, ImageAddressMode::Repeat);
        assert_eq!(bilinear.address_mode_v, ImageAddressMode::Repeat);
        assert_eq!(bilinear.anisotropy_clamp, 1);

        let trilinear = sampler(ImportFilter::Trilinear, ImportWrap::Mirror);
        assert_eq!(trilinear.mipmap_filter, ImageFilterMode::Linear);
        assert_eq!(trilinear.address_mode_w, ImageAddressMode::MirrorRepeat);
    }

    /// Down wraps as across does where nothing is said of it, and as it says where it does;
    /// through a 3D texture's slices is across's.
    #[test]
    fn each_direction_wraps_as_it_says() {
        let sampler = |wrap: ImportWrap, wrap_v: ImportWrap| {
            ImportSettings { wrap: wrap as u32, wrap_v: wrap_v as u32, ..Default::default() }
                .image()
                .unwrap()
                .sampler()
        };
        let modes = |sampler: ImageSamplerDescriptor| {
            (sampler.address_mode_u, sampler.address_mode_v, sampler.address_mode_w)
        };

        assert_eq!(
            modes(sampler(ImportWrap::Clamp, ImportWrap::Default)),
            (
                ImageAddressMode::ClampToEdge,
                ImageAddressMode::ClampToEdge,
                ImageAddressMode::ClampToEdge
            )
        );
        assert_eq!(
            modes(sampler(ImportWrap::Clamp, ImportWrap::Repeat)),
            (
                ImageAddressMode::ClampToEdge,
                ImageAddressMode::Repeat,
                ImageAddressMode::ClampToEdge
            )
        );
        assert_eq!(
            modes(sampler(ImportWrap::Default, ImportWrap::Mirror)),
            (ImageAddressMode::Repeat, ImageAddressMode::MirrorRepeat, ImageAddressMode::Repeat)
        );
    }

    /// More samples than one blends between mipmaps, which wgpu asks of an anisotropic sampler;
    /// a point-filtered texture takes one whatever it says.
    #[test]
    fn anisotropy_needs_every_filter_linear() {
        let aniso = |filter: ImportFilter| {
            ImportSettings { filter: filter as u32, aniso: 8, ..Default::default() }
                .image()
                .unwrap()
                .sampler()
        };

        let bilinear = aniso(ImportFilter::Bilinear);
        assert_eq!(bilinear.anisotropy_clamp, 8);
        assert_eq!(bilinear.mipmap_filter, ImageFilterMode::Linear);

        let point = aniso(ImportFilter::Point);
        assert_eq!(point.anisotropy_clamp, 1);
        assert_eq!(point.mag_filter, ImageFilterMode::Nearest);
    }

    /// A source file read before its import lands is drawn with the same sampler the import is,
    /// and its colors read as the file says.
    #[test]
    fn a_source_is_read_with_the_import_s_sampler() {
        let mut settings = ImageLoaderSettings::default();
        ImportSettings::default().apply_to_image(&mut settings).unwrap();

        let ImageSampler::Descriptor(sampler) = &settings.sampler else {
            panic!("the defaults write a descriptor");
        };
        assert_eq!(*sampler, ImportSettings::default().image().unwrap().sampler());
        assert!(settings.is_srgb, "and keeps the color rule upstream's default chose");

        let linear = ImportSettings { color: ImportColor::Linear as u32, ..Default::default() };
        let mut settings = ImageLoaderSettings::default();
        linear.apply_to_image(&mut settings).unwrap();
        assert!(!settings.is_srgb);
    }
}
