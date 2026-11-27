//! Assets crossing the boundary, which need a mechanism of their own.
//!
//! # Why
//!
//! Everything else crosses the FFI as **plain data at a byte offset**: a component is a row of
//! bytes, a field an offset into it, a command's payload a span of values copied wholesale.
//!
//! A `Handle<Mesh>` is a reference-counted pointer into the asset server: not `Copy`, with a
//! destructor, and dropping the last one **unloads the asset**. Copied into a row as bytes its
//! count would be wrong both ways, a use-after-free. So `Mesh3d` and `MeshMaterial3d` cannot be
//! engine components, appear in a declared archetype, or be written through a chunk.
//!
//! # The engine owns the handles, C# names them by number
//!
//! [`AssetRegistry`] holds a strong handle per asset and hands back a small integer, plain data
//! that can go anywhere (a command payload, a component, a file), resolved to the handle when the
//! component is inserted.
//!
//! **The registry's handle keeps the asset loaded:** a number holds no count, so without it the
//! asset would be collected while C# still held the id.
//!
//! **Releasing an id is the registry letting go of that handle**; the asset stays while anything
//! else holds it (an entity drawn with it, a material using it). The id goes with the asset and
//! is never given out again. See [`held`] and [`AssetRegistry::release`].
//!
//! # Mesh data itself is still plain data
//!
//! Only the *handle* is special. Positions, normals, UVs and indices cross as spans, one call, no
//! per-vertex FFI; a material's numbers likewise.

mod audio;
pub mod clips;
mod controllers;
pub mod held;
pub mod index;
pub mod localized;
pub mod material_binary;
pub mod material_file;
pub(crate) mod unread;

#[cfg(test)]
mod clip_rename_tests;
#[cfg(test)]
mod lifetime_tests;
#[cfg(test)]
mod localized_tests;
#[cfg(test)]
mod material_binary_tests;
#[cfg(test)]
mod material_file_tests;
#[cfg(test)]
mod rebind_tests;
#[cfg(test)]
mod unread_tests;

use bevy_asset::{AssetServer, Assets, Handle, LoadState, RenderAssetUsages};
use bevy_color::{Color, LinearRgba, Srgba};
use bevy_ecs::world::World;
use bevy_image::{
    CompressedImageFormatSupport, CompressedImageFormats, Image, ImageLoaderSettings,
    ImageSamplerDescriptor,
};
use bevy_material::AlphaMode;
use bevy_math::{Affine2, Vec2};
use bevy_mesh::{Indices, Mesh, PrimitiveTopology};
use bevy_pbr::StandardMaterial;
use bevy_platform::collections::HashMap;
use bevy_render::render_resource::{Extent3d, Face, TextureDimension, TextureFormat};
use bevy_render::renderer::RenderDevice;
use bevy_shader::Shader;
use std::path::PathBuf;
use std::sync::Arc;

pub use held::{AssetKind, named};

use crate::error::{AbyssError, AbyssResult};
use crate::import::{ImportColor, ImportSettings};
use crate::pack::{EntryKind, Pack, Packs};
use crate::shading::variants::{
    CompiledVariants, Compiler, Device, DrawnVariants, Target, Variant,
};
use crate::shading::{ShaderLayout, ShaderMaterial, ShaderVariants};
use held::Held;
use index::AssetIndex;
use material_file::MaterialFile;

/// The vertex data of a mesh, as it arrives from the caller.
///
/// Borrowed rather than owned: the caller's buffers are valid for the duration of the call and
/// nothing here needs them afterwards, because `Mesh` takes its own copy.
#[derive(Debug, Clone, Copy)]
pub struct MeshData<'a> {
    /// One position per vertex. The only attribute that is not optional — a mesh with no
    /// positions has no geometry.
    pub positions: &'a [[f32; 3]],
    /// One normal per vertex, or `None` to leave the attribute off.
    pub normals: Option<&'a [[f32; 3]]>,
    /// One texture coordinate per vertex, or `None`.
    pub uvs: Option<&'a [[f32; 2]]>,
    /// One color per vertex, linear, or `None`; see [`MeshColors`].
    pub colors: Option<MeshColors<'a>>,
    /// Triangle indices, three per triangle.
    pub indices: &'a [u32],
}

/// A mesh's vertex colors as the caller gives them, one per vertex, linear: what a block world's
/// corner shading and light levels are. Every material multiplies its color by them, as Bevy's
/// standard material does with `Mesh::ATTRIBUTE_COLOR`, the attribute they become.
#[derive(Debug, Clone, Copy)]
pub enum MeshColors<'a> {
    /// Red, green, blue and alpha, each from 0 to 1.
    Floats(&'a [[f32; 4]]),
    /// Four bytes a color, red first in memory — `0xAABBGGRR` read as a little-endian `u32` — each
    /// from 0 to 255, made floats here: Bevy's color attribute is four floats
    /// (`Mesh::ATTRIBUTE_COLOR`, `bevy_mesh` 0.19.1, `src/mesh.rs:317-318`), and a mesh refuses any
    /// other format for it.
    Packed(&'a [u32]),
}

impl MeshColors<'_> {
    /// How many colors there are: one a vertex, where they are right.
    fn len(&self) -> usize {
        match self {
            Self::Floats(colors) => colors.len(),
            Self::Packed(colors) => colors.len(),
        }
    }

    /// The colors as the mesh attribute holds them.
    fn floats(&self) -> Vec<[f32; 4]> {
        match self {
            Self::Floats(colors) => colors.to_vec(),
            Self::Packed(colors) => colors
                .iter()
                .map(|&packed| {
                    let [r, g, b, a] = packed.to_le_bytes();
                    [
                        f32::from(r) / 255.0,
                        f32::from(g) / 255.0,
                        f32::from(b) / 255.0,
                        f32::from(a) / 255.0,
                    ]
                })
                .collect(),
        }
    }
}

impl MeshData<'_> {
    /// Checks the shape of the data before it reaches Bevy.
    ///
    /// A mismatched attribute length otherwise surfaces frames later as a panic inside `wgpu` naming
    /// nothing of the caller's, and an index past the vertices as a GPU out-of-bounds read (a garbled
    /// triangle, a device loss). Both are cheap to find here, where the caller is still known.
    fn validate(&self) -> AbyssResult<()> {
        if self.positions.is_empty() {
            return Err(AbyssError::InvalidMesh("a mesh needs at least one vertex".into()));
        }

        let vertices = self.positions.len();

        if let Some(normals) = self.normals
            && normals.len() != vertices
        {
            return Err(AbyssError::InvalidMesh(format!(
                "{} normals for {vertices} vertices",
                normals.len()
            )));
        }

        if let Some(uvs) = self.uvs
            && uvs.len() != vertices
        {
            return Err(AbyssError::InvalidMesh(format!(
                "{} texture coordinates for {vertices} vertices",
                uvs.len()
            )));
        }

        if let Some(colors) = self.colors
            && colors.len() != vertices
        {
            return Err(AbyssError::InvalidMesh(format!(
                "{} colors for {vertices} vertices",
                colors.len()
            )));
        }

        if !self.indices.len().is_multiple_of(3) {
            return Err(AbyssError::InvalidMesh(format!(
                "{} indices is not a whole number of triangles",
                self.indices.len()
            )));
        }

        if let Some(&worst) = self.indices.iter().max()
            && worst as usize >= vertices
        {
            return Err(AbyssError::InvalidMesh(format!(
                "index {worst} names a vertex that does not exist among {vertices}"
            )));
        }

        Ok(())
    }

    /// Builds the Bevy mesh this data describes.
    fn build(&self) -> Mesh {
        // `RenderAssetUsages::default()` keeps the data in the main world as well as uploading it,
        // which is what lets anything later read a mesh back — picking, collision, an inspector.
        // Dropping the main-world copy saves memory and is a decision for whoever has a reason.
        let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());

        mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, self.positions.to_vec());

        if let Some(normals) = self.normals {
            mesh.insert_attribute(Mesh::ATTRIBUTE_NORMAL, normals.to_vec());
        }

        if let Some(uvs) = self.uvs {
            mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, uvs.to_vec());
        }

        if let Some(colors) = self.colors {
            mesh.insert_attribute(Mesh::ATTRIBUTE_COLOR, colors.floats());
        }

        mesh.insert_indices(Indices::U32(self.indices.to_vec()));
        mesh
    }
}

/// Which of Bevy's transparency rules a surface is drawn under.
///
/// The engine's own discriminants, as [`crate::input::Key`] is: Bevy's `AlphaMode` is
/// `#[derive(Reflect)]`, not `#[repr(u32)]`, so its numbers are no promised ABI, and `Mask(f32)`
/// carries a value. The threshold is [`MaterialSpec::alpha_cutoff`], a field of its own.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq, Hash)]
pub enum AlphaKind {
    /// Fully opaque, whatever the alpha channel says.
    #[default]
    Opaque = 0,
    /// Fully opaque or fully invisible, decided against [`MaterialSpec::alpha_cutoff`].
    Mask = 1,
    /// Ordinary alpha blending.
    Blend = 2,
    /// Blending, with the color channels already multiplied by alpha.
    Premultiplied = 3,
    /// Coverage proportional to alpha, which needs multisampling to mean anything.
    AlphaToCoverage = 4,
    /// Added to what is behind it, the way light is.
    Add = 5,
    /// Multiplied into what is behind it, the way a pigment is.
    Multiply = 6,
}

impl AlphaKind {
    /// The rule a number names, or an error rather than a guess.
    ///
    /// **Refused rather than clamped**, because the number came from a caller who chose it: a
    /// value the engine does not name is either a build mismatch or a mistake, and drawing the
    /// surface opaque would hide both.
    pub fn from_u32(value: u32) -> AbyssResult<Self> {
        Ok(match value {
            0 => Self::Opaque,
            1 => Self::Mask,
            2 => Self::Blend,
            3 => Self::Premultiplied,
            4 => Self::AlphaToCoverage,
            5 => Self::Add,
            6 => Self::Multiply,
            _ => {
                return Err(AbyssError::InvalidMaterial(format!(
                    "{value} is not an alpha mode this build names"
                )));
            }
        })
    }

    pub(crate) fn to_bevy(self, cutoff: f32) -> AlphaMode {
        match self {
            Self::Opaque => AlphaMode::Opaque,
            Self::Mask => AlphaMode::Mask(cutoff),
            Self::Blend => AlphaMode::Blend,
            Self::Premultiplied => AlphaMode::Premultiplied,
            Self::AlphaToCoverage => AlphaMode::AlphaToCoverage,
            Self::Add => AlphaMode::Add,
            Self::Multiply => AlphaMode::Multiply,
        }
    }
}

/// Bevy's own masking threshold, which is what a mode carrying no threshold implies.
const DEFAULT_ALPHA_CUTOFF: f32 = 0.5;

/// How a surface should look, in the part of PBR the engine can write down.
///
/// # What is in it, and what is not
///
/// Only numbers and asset ids, so a file holds a material in full; wide enough for what a glTF
/// material says: base and emissive colors, metallic and roughness, reflectance, the transparency
/// rule and threshold, double-sidedness, **five texture slots**, and how often and where those
/// textures are laid on the mesh.
///
/// Clearcoat, transmission, thickness, index of refraction, anisotropy and a turned UV are in
/// `StandardMaterial` but not here: a file's material using them keeps the part described and
/// loses the rest, as a field table says what can be said.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct MaterialSpec {
    /// Linear RGBA in 0..1.
    pub base_color: [f32; 4],
    /// Linear RGBA the surface emits whatever the lighting is. Black for one that does not.
    pub emissive: [f32; 4],
    /// 0 for a dielectric, 1 for a metal.
    pub metallic: f32,
    /// 0 for a mirror, 1 for chalk.
    pub perceptual_roughness: f32,
    /// How much light a non-metal reflects head on. Bevy's default of 0.5 is about 4%.
    pub reflectance: f32,
    /// The threshold [`AlphaKind::Mask`] compares against, ignored by every other rule.
    pub alpha_cutoff: f32,
    /// How many times every texture repeats across the mesh along U and V, in both its UV sets;
    /// 1 and 1 lay each once, where the mesh's UVs put it.
    pub tiling: [f32; 2],
    /// How far every texture is moved along U and V after tiling, in whole textures.
    pub offset: [f32; 2],
    /// Non-zero to ignore lighting entirely, which is how a scene with no light is still visible.
    pub unlit: u32,
    /// Non-zero to draw both faces of every triangle rather than culling the back one.
    pub double_sided: u32,
    /// Non-zero if the normal map's green channel points the other way, as some exporters write it.
    pub flip_normal_map_y: u32,
    /// Which [`AlphaKind`] this surface is drawn under.
    pub alpha_mode: u32,
    /// An image id to tint by, or [`NO_ASSET`].
    ///
    /// **A texture still loading is not an error**, here or in any slot: the material holds the handle
    /// and Bevy draws the fallback until the bytes arrive, so a scene set up on its first frame is
    /// right once the file lands.
    pub base_color_texture: u64,
    /// An image id whose colors are emitted, multiplied by [`MaterialSpec::emissive`].
    pub emissive_texture: u64,
    /// An image id holding roughness in green and metalness in blue, as glTF packs them.
    pub metallic_roughness_texture: u64,
    /// An image id holding tangent-space normals.
    pub normal_map_texture: u64,
    /// An image id whose red channel darkens ambient light, as glTF bakes it.
    pub occlusion_texture: u64,
}

impl Default for MaterialSpec {
    fn default() -> Self {
        // Bevy's own defaults, restated rather than derived: `StandardMaterial::default` is white,
        // dielectric and fairly rough, and a caller who fills none of these should get the same
        // material they would get from Bevy directly.
        Self {
            base_color: [1.0, 1.0, 1.0, 1.0],
            emissive: [0.0, 0.0, 0.0, 1.0],
            metallic: 0.0,
            perceptual_roughness: 0.5,
            reflectance: 0.5,
            alpha_cutoff: DEFAULT_ALPHA_CUTOFF,
            tiling: [1.0, 1.0],
            offset: [0.0, 0.0],
            unlit: 0,
            double_sided: 0,
            flip_normal_map_y: 0,
            alpha_mode: AlphaKind::Opaque as u32,
            base_color_texture: NO_ASSET,
            emissive_texture: NO_ASSET,
            metallic_roughness_texture: NO_ASSET,
            normal_map_texture: NO_ASSET,
            occlusion_texture: NO_ASSET,
        }
    }
}

/// The handles a [`MaterialSpec`]'s five texture slots resolve to.
///
/// Separate from the spec for the reason the whole asset boundary exists: a `Handle<Image>` is
/// reference-counted and has a destructor, so it cannot sit in a `#[repr(C)]` struct that crosses
/// the FFI. The spec carries ids and this carries what they resolve to — which is also what lets a
/// material be built from handles nobody has issued an id for, the case a loaded material is.
#[derive(Debug, Clone, Default)]
pub struct MaterialTextures {
    /// See [`MaterialSpec::base_color_texture`].
    pub base_color: Option<Handle<Image>>,
    /// See [`MaterialSpec::emissive_texture`].
    pub emissive: Option<Handle<Image>>,
    /// See [`MaterialSpec::metallic_roughness_texture`].
    pub metallic_roughness: Option<Handle<Image>>,
    /// See [`MaterialSpec::normal_map_texture`].
    pub normal_map: Option<Handle<Image>>,
    /// See [`MaterialSpec::occlusion_texture`].
    pub occlusion: Option<Handle<Image>>,
}

impl MaterialSpec {
    /// The Bevy material this spec and these textures amount to.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`] if [`MaterialSpec::alpha_mode`] is not a rule this build
    /// names.
    pub fn build(&self, textures: MaterialTextures) -> AbyssResult<StandardMaterial> {
        let [r, g, b, a] = self.base_color;
        let [er, eg, eb, ea] = self.emissive;
        let alpha = AlphaKind::from_u32(self.alpha_mode)?;
        let double_sided = self.double_sided != 0;

        Ok(StandardMaterial {
            base_color: Color::linear_rgba(r, g, b, a),
            emissive: LinearRgba::new(er, eg, eb, ea),
            metallic: self.metallic,
            perceptual_roughness: self.perceptual_roughness,
            reflectance: self.reflectance,
            unlit: self.unlit != 0,
            flip_normal_map_y: self.flip_normal_map_y != 0,
            alpha_mode: alpha.to_bevy(self.alpha_cutoff),
            double_sided,
            // `double_sided` and `cull_mode` are two fields upstream and one idea in a glTF file,
            // and setting only the first lights the back faces as though they faced the other way
            // while still culling them. Bevy's own conversion sets both from the file's one flag
            // (bevy_pbr 0.19.1, `src/gltf.rs:33`), so this does too.
            cull_mode: if double_sided { None } else { Some(Face::Back) },
            // Bevy's surface takes a UV as `uv_transform * (uv, 1)` before any texture is read
            // (bevy_pbr 0.19.1, `src/render/pbr_fragment.wgsl:128`), so a scale and a move are
            // `uv * tiling + offset`.
            uv_transform: Affine2::from_scale_angle_translation(
                Vec2::from(self.tiling),
                0.0,
                Vec2::from(self.offset),
            ),
            base_color_texture: textures.base_color,
            emissive_texture: textures.emissive,
            metallic_roughness_texture: textures.metallic_roughness,
            normal_map_texture: textures.normal_map,
            occlusion_texture: textures.occlusion,
            ..Default::default()
        })
    }
}

/// The id that means "no asset", for a field that may be empty.
///
/// Zero, because every id carries its kind in its top byte and no kind is zero (see [`held`]).
/// Using a number rather than an `Option` keeps a `#[repr(C)]` struct a plain array of numbers,
/// which is what lets C# mirror it exactly — and zero means a zeroed struct names no textures.
pub const NO_ASSET: u64 = 0;

/// What the numbers in an image made from pixels are.
///
/// # Why a caller has to say
///
/// The same bytes are two different pictures. A color somebody looks at is stored the way a
/// screen shows it, sRGB, and the GPU turns it linear as it reads it; a normal map or a mask is
/// numbers, and turning those would bend them. A file says which it is in its format or its
/// sidecar, and pixels made in code come with nobody saying — so the call does.
#[repr(u32)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ImageColor {
    /// Colors somebody sees: a picture, a base color, an emissive color.
    #[default]
    Srgb = 0,
    /// Numbers that are not colors: a normal map, roughness, a mask.
    Linear = 1,
}

impl ImageColor {
    /// The rule a number names, or an error rather than a guess.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImage`] for a number this build does not name.
    pub fn from_u32(value: u32) -> AbyssResult<Self> {
        match value {
            0 => Ok(Self::Srgb),
            1 => Ok(Self::Linear),
            _ => Err(AbyssError::InvalidImage(format!(
                "{value} is not a color rule; they are 0 (sRGB) and 1 (linear)"
            ))),
        }
    }

    fn format(self) -> TextureFormat {
        match self {
            Self::Srgb => TextureFormat::Rgba8UnormSrgb,
            Self::Linear => TextureFormat::Rgba8Unorm,
        }
    }
}

/// The widest and tallest image made from pixels, in pixels.
///
/// WebGPU's guaranteed `maxTextureDimension2D`, which is wgpu's default limit too: a larger one
/// some GPUs would take and others would refuse inside the renderer, frames later, with nothing in
/// the error naming the call that made it.
pub const LARGEST_IMAGE: u32 = 8192;

/// An image of `width` by `height` from 8-bit RGBA pixels, row by row from the top left.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`] for an image with no pixels in it, one wider or taller than
/// [`LARGEST_IMAGE`], or pixels that are not four bytes for each of them.
pub fn image_from_pixels(
    width: u32,
    height: u32,
    pixels: &[u8],
    color: ImageColor,
) -> AbyssResult<Image> {
    if width == 0 || height == 0 {
        return Err(AbyssError::InvalidImage(format!("{width} by {height} has no pixels in it")));
    }

    if width > LARGEST_IMAGE || height > LARGEST_IMAGE {
        return Err(AbyssError::InvalidImage(format!(
            "{width} by {height} is larger than {LARGEST_IMAGE} on a side, which not every GPU draws"
        )));
    }

    // Widened before multiplying: two sides under 8192 make under 2^28 bytes, but the check
    // should not lean on the one above to be correct.
    let needed = u64::from(width) * u64::from(height) * 4;

    if pixels.len() as u64 != needed {
        return Err(AbyssError::InvalidImage(format!(
            "{width} by {height} is {needed} bytes of RGBA, and {} were given",
            pixels.len()
        )));
    }

    Ok(Image::new(
        Extent3d { width, height, depth_or_array_layers: 1 },
        TextureDimension::D2,
        pixels.to_vec(),
        color.format(),
        // Kept in the main world as well as uploaded, so it can be read back and changed in place.
        RenderAssetUsages::default(),
    ))
}

/// How an image made from pixels is drawn: its filter, wrap and anisotropy, numbered as an imported
/// texture's are in [`ImportSettings`], and how many mipmaps it carries — what an atlas of pixel
/// art needs, nearest texels and mipmaps of its own, which a made image has neither of until told.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct ImageSampling {
    /// As [`ImportSettings::filter`]: 0 bilinear, 1 point, 2 bilinear, 3 trilinear.
    pub filter: u32,
    /// As [`ImportSettings::wrap`]: 0 repeat, 1 clamp, 2 repeat, 3 mirror.
    pub wrap: u32,
    /// As [`ImportSettings::aniso`]: 0 or 1 one sample, up to 16.
    pub aniso: u32,
    /// How many levels it has, its own counted: 1 for no mipmaps, 0 for every level down to one
    /// texel; more than the image has is every level.
    pub mip_levels: u32,
}

impl ImageSampling {
    /// `image`, made from pixels and of one level, drawn as this says: mipmaps made of its pixels
    /// below them, and its sampler.
    ///
    /// **Made again whole whenever it changes**, as an imported texture is: Bevy writes a changed
    /// image's top level alone into a texture it can copy into (see [`crate::texture::read`]), which
    /// would leave the mipmaps of the pixels before under new ones.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImportSettings`] for a filter, wrap or anisotropy that is none of
    /// those, and [`AbyssError::InvalidImage`] for an image with no pixels kept.
    fn apply(self, mut image: Image) -> AbyssResult<Image> {
        let drawn = ImportSettings {
            filter: self.filter,
            wrap: self.wrap,
            aniso: self.aniso,
            ..ImportSettings::NOTHING_SAID
        }
        .image()?;

        let (width, height) = (image.width(), image.height());
        let every = 32 - width.max(height).leading_zeros();
        let levels = if self.mip_levels == 0 { every } else { self.mip_levels.min(every) };
        if levels > 1 {
            let srgb = image.texture_descriptor.format.is_srgb();
            let top = image.data.take().ok_or_else(|| {
                AbyssError::InvalidImage(
                    "an image with no pixels kept has no mipmaps to make".into(),
                )
            })?;
            let own = (width as usize) * (height as usize) * 4;
            image.data = Some(mipmapped(width, height, &top[..own.min(top.len())], srgb, levels));
            image.texture_descriptor.mip_level_count = levels;
            image.texture_descriptor.usage =
                bevy_render::render_resource::TextureUsages::TEXTURE_BINDING;
        }

        image.sampler = bevy_image::ImageSampler::Descriptor(drawn.sampler());
        Ok(image)
    }
}

/// `top`'s pixels, `width` by `height`, followed by `levels - 1` mipmaps: each texel of one the
/// average of the two by two above it — the last row or column of an odd side counted twice — in
/// light where the pixels are color, and weighted by alpha, so the clear texels of a cut-out do not
/// darken the edge of what is not clear.
fn mipmapped(width: u32, height: u32, top: &[u8], srgb: bool, levels: u32) -> Vec<u8> {
    let channel = |byte: u8| {
        let value = f32::from(byte) / 255.0;
        if srgb { Srgba::gamma_function(value) } else { value }
    };
    let byte = |value: f32| (value.clamp(0.0, 1.0) * 255.0).round() as u8;
    let encode = |light: f32| if srgb { Srgba::gamma_function_inverse(light) } else { light };

    // Each texel's color times its alpha, and its alpha.
    let mut level: Vec<[f32; 4]> = top
        .as_chunks::<4>()
        .0
        .iter()
        .map(|texel| {
            let alpha = f32::from(texel[3]) / 255.0;
            [channel(texel[0]) * alpha, channel(texel[1]) * alpha, channel(texel[2]) * alpha, alpha]
        })
        .collect();

    let mut data = top.to_vec();
    let (mut w, mut h) = (width as usize, height as usize);
    for _ in 1..levels {
        let (next_w, next_h) = ((w / 2).max(1), (h / 2).max(1));
        let mut next = vec![[0.0f32; 4]; next_w * next_h];
        for y in 0..next_h {
            for x in 0..next_w {
                let mut sum = [0.0f32; 4];
                for (dx, dy) in [(0, 0), (1, 0), (0, 1), (1, 1)] {
                    let texel = level[(y * 2 + dy).min(h - 1) * w + (x * 2 + dx).min(w - 1)];
                    for (total, value) in sum.iter_mut().zip(texel) {
                        *total += value;
                    }
                }
                next[y * next_w + x] = sum.map(|total| total / 4.0);
            }
        }

        data.extend(next.iter().flat_map(|&[r, g, b, alpha]| {
            let color = |weighted: f32| {
                if alpha > 0.0 { byte(encode(weighted / alpha)) } else { 0 }
            };
            [color(r), color(g), color(b), byte(alpha)]
        }));
        (level, w, h) = (next, next_w, next_h);
    }

    data
}

/// How far along a load is.
///
/// **A load is not finished when it is asked for:** `AssetServer::load` returns a handle at once and
/// reads on a task pool. The id is already a real handle a material or an entity can use; this
/// says whether anything is in it yet.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum AssetState {
    /// The engine has never been asked to load this, which for a created asset is normal.
    NotLoaded = 0,
    /// Asked for, not arrived.
    Loading = 1,
    /// The bytes are in the world.
    Loaded = 2,
    /// The file was missing, unreadable, or not what it claimed to be.
    Failed = 3,
    /// Let go of, and nothing held it any more, so it has gone and its id names nothing.
    Unloaded = 4,
    /// Its file is not there — deleted while it was loaded, or gone before it was asked for — and
    /// what stands for it is drawn in its place until the file is back; see
    /// [`AssetRegistry::missing_material`].
    Missing = 5,
}

/// Where a material's description came from, which decides how it can be described again.
///
/// A mesh is geometry either way; a material must eventually **say what it is** (an inspector, a
/// scene file), and the answer depends on who decided:
///
/// - A **created** material keeps the description the caller gave: the intent, so a system that
///   tinted it at runtime does not become part of the scene.
/// - A **loaded** material keeps which model and which of its materials, and what the import says
///   once it lands; the id exists before the import does, as with every load here.
#[derive(Debug, Clone)]
enum MaterialSource {
    /// What the caller asked for.
    Created(MaterialSpec),
    /// A model's material, `models/x.gltf#Material0`: the model, by its path, and the material,
    /// by its label.
    Imported { model: String, label: String, arrival: Arrival },
}

/// What has come of a model's material.
#[derive(Debug, Clone, Copy)]
enum Arrival {
    /// Nothing yet: the model's import has not landed.
    Waiting,
    /// What the import says, its textures asked for.
    Described(MaterialSpec),
    /// Nothing ever: the import has no material of its label, or cannot be read, or the model is
    /// not under the asset root.
    Failed,
}

/// Every asset the engine created on a caller's behalf, and the number each is known by.
///
/// See the module docs for why this exists at all. The short version: a handle cannot cross the
/// boundary, an integer can, and something has to hold the handle for the integer to keep meaning
/// anything.
#[derive(Debug)]
pub struct AssetRegistry {
    /// Each kind's handles by id, with the reverse map that reports a component's handle as the
    /// id C# knows — which an inspector, and a test, needs to ask what an entity is drawn with.
    meshes: Held<Mesh>,
    materials: Held<StandardMaterial>,
    images: Held<Image>,
    /// How each image made from pixels was told to be drawn, by its id: what its new pixels are
    /// drawn as again. See [`AssetRegistry::set_image_sampling`].
    image_samplings: HashMap<u64, ImageSampling>,
    /// What each loaded asset came from, by the id it is known by.
    ///
    /// Only ids that came from a file appear. A mesh built from vertex data a caller supplied has
    /// no entry, because there is no file to name — which is the difference a scene file has to
    /// be able to tell.
    paths: HashMap<u64, String>,
    /// Paths already loaded, so asking twice for the same file is one load and one id.
    ///
    /// **Per kind, not one map.** `models/thing.gltf#Mesh0/Primitive0` is a mesh,
    /// `models/thing.gltf#Material0` is a material and `textures/checker.png` is an image, and
    /// nothing stops a caller from asking for any of them as any other — a single table would
    /// hand back an id of the wrong kind rather than a load.
    loaded_meshes: HashMap<String, u64>,
    loaded_materials: HashMap<String, u64>,
    loaded_images: HashMap<String, u64>,
    /// The cubemaps a path was imported as, each an image of its own beside the flat image the same
    /// path is; see [`load_cubemap`](Self::load_cubemap).
    loaded_cubemaps: HashMap<String, u64>,
    /// The 3D textures a path was imported as, each an image of its own beside the flat image the
    /// same path is; see [`load_volume`](Self::load_volume).
    loaded_volumes: HashMap<String, u64>,
    /// The light each cubemap's sky gives, by the cubemap's id: its diffuse cube and its specular
    /// one, filled with it; see [`crate::skybox::SkyLights`].
    sky_lights: HashMap<u64, [Handle<Image>; 2]>,
    /// Each material a material file's was before a reload made the file's another — switched
    /// between Bevy's own surface and a shader — by its id and its asset, with the id of the one
    /// the file's is now: a snapshot taken before, Play's or an undo's, still holds the old one,
    /// and what it puts back is drawn with the file's as it is now; see
    /// [`follow_replaced`](Self::follow_replaced).
    replaced_materials: Vec<(u64, ReplacedMaterial, u64)>,
    /// The materials standing for a material file that is not there — deleted while it was loaded,
    /// or gone before a scene named it — each drawn magenta and known by the file's path, so a
    /// scene saves it and the file put back is read into it; see
    /// [`missing_material`](Self::missing_material).
    missing_materials: std::collections::HashSet<u64>,
    /// Where each material's description comes from, by id.
    ///
    /// See [`MaterialSource`]. The two cases are not "created" and "loaded" for their own sake:
    /// they are the two answers to *who said what this surface is*, and only one of them can be
    /// answered without reading an asset.
    material_sources: HashMap<u64, MaterialSource>,
    /// How many times each mesh made by code has had its data replaced, by id: what a collider of it
    /// asks to know whether it is still the mesh it was made of. See [`AssetRegistry::update_mesh`].
    mesh_revisions: HashMap<u64, u32>,
    /// Names for meshes. See [`AssetRegistry::name_mesh`].
    mesh_names: HashMap<String, u64>,
    named_meshes: HashMap<u64, String>,
    /// Names for images, which only the engine's shapes have; see [`AssetRegistry::shape_image`].
    image_names: HashMap<String, u64>,
    named_images: HashMap<u64, String>,
    /// A game's shaders, and the materials that run them; see [`crate::shading`].
    shaders: Held<Shader>,
    shaded: Held<ShaderMaterial>,
    /// What each shader takes, by its id, read out of its file.
    layouts: HashMap<u64, ShaderLayout>,
    /// Which shader each material running one runs, by the material's id.
    runs: HashMap<u64, u64>,
    loaded_shaders: HashMap<String, u64>,
    /// The files of the game's each shader imports, by the shader's id: held while it is, so an
    /// import goes only once nothing importing it is left. See [`fetch_imports`](Self::fetch_imports).
    shader_imports: HashMap<u64, Vec<Handle<Shader>>>,
    /// Every variant of each shader drawing has asked for, by the shader's path; see
    /// [`crate::shading::variants`]. Kept as long as the world, so a shader let go of and read again
    /// does not write down again what was drawn of it before.
    drawn: HashMap<String, Arc<DrawnVariants>>,
    /// The compiled variants of each shader, by its path, while shaders are drawn from compiled
    /// variants; `None` while they are drawn from their text. See [`AssetRegistry::use_compiled_shaders`].
    compiled: Option<HashMap<String, Arc<CompiledVariants>>>,
    /// Variants taken from [`drawn`](Self::drawn) that the caller has not yet read; see
    /// [`AssetRegistry::drawn_variants`].
    drawn_unread: String,
    /// What each material read out of a material file said, by the id it is known by: what the
    /// file says that its shader does not take is written back from here. See [`material_file`].
    material_files: HashMap<u64, MaterialFile>,
    /// Where files are read from: the asset root, the `shaders` folder beside it, and each
    /// package's; see [`crate::packages`].
    roots: crate::packages::Roots,
    /// Every file's identity and where it is now, which a material file's references by identity
    /// are found through; see [`index`].
    index: AssetIndex,
    /// Images imported into the project's cache, by the path of their source: every load of the
    /// path reads the import instead. See [`AssetRegistry::use_imported`] and [`crate::texture`].
    imports: HashMap<String, Imported>,
    /// How each of the project's images says it is read, by path, where it says anything: what a
    /// load of it from its source is read with, whoever asks. See
    /// [`AssetRegistry::use_image_settings`].
    image_settings: HashMap<String, ImportSettings>,
    /// What each image was asked to read its numbers as, by its id: what it is read as again when
    /// its import lands.
    asked_colors: HashMap<u64, ImportColor>,
    /// The images whose pixels are an import's, read the moment they were asked for.
    from_imports: bevy_platform::collections::HashSet<u64>,
    /// Images whose import landed while their source was still being read, with the import read
    /// already, swapped in once the source has landed: its load would otherwise land on top.
    waiting_imports: HashMap<u64, Image>,
    /// Images inside a model — a model's `#Texture0` — asked for before its import has landed: a
    /// handle each, filled in as [`AssetRegistry::use_imported`] lands it. A model is never read
    /// from its source.
    awaiting_images: bevy_platform::collections::HashSet<u64>,
    /// Models imported into the project's cache, by the path of their source, `models/x.gltf`:
    /// the file every mesh of the path is read out of instead. See
    /// [`AssetRegistry::use_imported_model`] and [`crate::model`].
    model_imports: HashMap<String, PathBuf>,
    /// What each imported model's import says of it, by the path of its source, read the first
    /// time one of its materials is asked for after the import landed.
    model_descriptions: HashMap<String, Arc<crate::model::scene::Description>>,
    /// Models whose import landed since the last tick, whose materials are made what it says then.
    described_models: Vec<String>,
    /// Meshes to read out of each imported model's file, and the read on its way, if one is.
    mesh_reads: HashMap<MeshFile, MeshReads>,
    /// Meshes asked for of a model whose import has not landed or been read yet, which have
    /// nothing to draw meanwhile: a model is never read from its source.
    reading_meshes: bevy_platform::collections::HashSet<u64>,
    /// Meshes asked for from an import that could not be read, which have nothing to draw.
    failed_meshes: bevy_platform::collections::HashSet<u64>,
    /// The packs a built game reads from, which a load looks in before the project's folder; see
    /// [`mount_pack`](Self::mount_pack).
    packs: Packs,
    /// Clips, by id; see [`clips`].
    clips: Held<bevy_animation::AnimationClip>,
    /// Clips asked for, by path: `models/fox.gltf#Walk`.
    loaded_clips: HashMap<String, u64>,
    /// Each clip played from code on a layer that adds, by its id, and the id of the clip relative
    /// to its first frame that the layer plays in its place; let go of with the clip.
    relatives: HashMap<u64, u64>,
    /// Whether each clip that has landed loops when nothing says otherwise, by its id.
    clip_loops: HashMap<u64, bool>,
    /// The events on each clip that has landed, by its id.
    clip_events: HashMap<u64, Vec<crate::model::animation::ClipEvent>>,
    /// Clips whose model's file has not been read yet.
    reading_clips: bevy_platform::collections::HashSet<u64>,
    /// Clips whose model's file could not be read, or has no clip of their name.
    failed_clips: bevy_platform::collections::HashSet<u64>,
    /// The images each clip file's frames show, by the clip's id: held with it, let go of with it.
    clip_images: HashMap<u64, Vec<u64>>,
    /// The asset of each clip file, by its id: what its frames are kept by.
    frame_clips: HashMap<u64, bevy_asset::AssetId<bevy_animation::AnimationClip>>,
    /// The assets of clip files let go of since the last tick, whose frames are forgotten then.
    retired_frames: Vec<bevy_asset::AssetId<bevy_animation::AnimationClip>>,
    /// Each model's skins and clips, by the path of its source, `models/x.gltf`.
    animations: HashMap<String, clips::ModelAnimation>,
    /// The skin each mesh is drawn with, by the mesh's id, once its model's file has been read.
    mesh_skins: HashMap<u64, Arc<crate::animation::SkinBinding>>,
    /// Sound clips, by id; see [`audio`].
    audio: Held<crate::audio::AudioClip>,
    /// Sound clips asked for, by path.
    loaded_audio: HashMap<String, u64>,
    /// What the editor said each of the project's clips is played with, by path, where it said
    /// anything but the default.
    audio_settings: HashMap<String, crate::audio::AudioSettings>,
    /// The import each of the project's clips is read from in place of its file, by path, where
    /// the editor said it has one; see [`audio`].
    audio_imports: HashMap<String, std::path::PathBuf>,
    /// The file each localized image and sound shows, by its id; see [`localized`].
    localized: HashMap<u64, String>,
    /// The source each localized image shows, being read by Bevy's loader, by the image's id:
    /// copied into it once read.
    localized_sources: HashMap<u64, Handle<Image>>,
    /// The reads of clips on their way, by id.
    reading_audio: HashMap<u64, bevy_tasks::Task<AbyssResult<crate::audio::AudioClip>>>,
    /// Clips that could not be read.
    failed_audio: bevy_platform::collections::HashSet<u64>,
    /// The paths of clips let go of since the last tick, for a sound asked for by one to load it
    /// again.
    retired_audio: Vec<String>,
}

/// Where a model's meshes are read from: its import in the project's cache, or a pack, by the
/// model's path.
#[derive(Debug, Clone, PartialEq, Eq, Hash)]
enum MeshFile {
    Imported(PathBuf),
    Packed(String),
}

/// The meshes to read out of one imported model's file: what has been asked for since the last
/// read set off, and the read on its way, with what it was asked for.
#[derive(Debug, Default)]
struct MeshReads {
    wanted: Vec<(u64, String)>,
    reading: Option<(Vec<(u64, String)>, MeshRead)>,
}

/// A read of meshes out of an imported model's file, on Bevy's IO threads: each mesh asked for, by
/// its label, or why it could not be read.
type MeshRead = bevy_tasks::Task<AbyssResult<Vec<(String, AbyssResult<Mesh>)>>>;

/// An image's import into the project's cache: the file, and the settings it was imported with,
/// which say how it is sampled too.
#[derive(Debug, Clone)]
struct Imported {
    artifact: PathBuf,
    settings: ImportSettings,
}

impl Default for AssetRegistry {
    fn default() -> Self {
        Self {
            meshes: Held::new(AssetKind::Mesh),
            materials: Held::new(AssetKind::Material),
            images: Held::new(AssetKind::Image),
            image_samplings: HashMap::default(),
            paths: HashMap::default(),
            loaded_meshes: HashMap::default(),
            loaded_materials: HashMap::default(),
            loaded_images: HashMap::default(),
            loaded_cubemaps: HashMap::default(),
            loaded_volumes: HashMap::default(),
            sky_lights: HashMap::default(),
            replaced_materials: Vec::new(),
            missing_materials: std::collections::HashSet::default(),
            material_sources: HashMap::default(),
            mesh_revisions: HashMap::default(),
            mesh_names: HashMap::default(),
            named_meshes: HashMap::default(),
            image_names: HashMap::default(),
            named_images: HashMap::default(),
            shaders: Held::new(AssetKind::Shader),
            shaded: Held::new(AssetKind::ShaderMaterial),
            layouts: HashMap::default(),
            runs: HashMap::default(),
            loaded_shaders: HashMap::default(),
            shader_imports: HashMap::default(),
            drawn: HashMap::default(),
            compiled: None,
            drawn_unread: String::new(),
            material_files: HashMap::default(),
            roots: crate::packages::Roots {
                assets: folder(None),
                shaders: crate::shading::folder(None),
                packages: crate::packages::Packages::default(),
            },
            index: AssetIndex::default(),
            imports: HashMap::default(),
            image_settings: HashMap::default(),
            asked_colors: HashMap::default(),
            from_imports: Default::default(),
            waiting_imports: HashMap::default(),
            awaiting_images: Default::default(),
            model_imports: HashMap::default(),
            model_descriptions: HashMap::default(),
            described_models: Vec::new(),
            mesh_reads: HashMap::default(),
            reading_meshes: Default::default(),
            failed_meshes: Default::default(),
            packs: Packs::default(),
            clips: Held::new(AssetKind::Clip),
            loaded_clips: HashMap::default(),
            relatives: HashMap::default(),
            clip_loops: HashMap::default(),
            clip_events: HashMap::default(),
            reading_clips: Default::default(),
            failed_clips: Default::default(),
            clip_images: HashMap::default(),
            frame_clips: HashMap::default(),
            retired_frames: Vec::new(),
            animations: HashMap::default(),
            mesh_skins: HashMap::default(),
            audio: Held::new(AssetKind::Audio),
            loaded_audio: HashMap::default(),
            audio_settings: HashMap::default(),
            audio_imports: HashMap::default(),
            localized: HashMap::default(),
            localized_sources: HashMap::default(),
            reading_audio: HashMap::default(),
            failed_audio: Default::default(),
            retired_audio: Vec::new(),
        }
    }
}

/// Which ids a world kept at one moment, with a handle to each so none can go meanwhile.
///
/// What Play takes and Stop puts back, beside the entities: an asset a game made while it played
/// and still kept is let go of, and one it let go of is kept again. See
/// [`AssetRegistry::holds`].
#[derive(Debug)]
pub struct AssetHolds {
    meshes: Vec<(u64, Handle<Mesh>, u32)>,
    materials: Vec<(u64, Handle<StandardMaterial>, u32)>,
    images: Vec<(u64, Handle<Image>, u32)>,
    shaders: Vec<(u64, Handle<Shader>, u32)>,
    shaded: Vec<(u64, Handle<ShaderMaterial>, u32)>,
    clips: Vec<(u64, Handle<bevy_animation::AnimationClip>, u32)>,
    audio: Vec<(u64, Handle<crate::audio::AudioClip>, u32)>,
}

/// What a material id names: one of the two types a material can be.
///
/// Bevy's own surface, described by a [`MaterialSpec`], or one running a game's shader. An entity
/// is drawn with one or the other, and giving it either takes the other away.
#[derive(Debug, Clone)]
pub enum AnyMaterial {
    /// A `StandardMaterial`, a material id of [`AssetKind::Material`].
    Standard(Handle<StandardMaterial>),
    /// A [`ShaderMaterial`], a material id of [`AssetKind::ShaderMaterial`].
    Shaded(Handle<ShaderMaterial>),
}

/// A game's shaders and the materials that run them; see [`crate::shading`].
impl AssetRegistry {
    /// Where shader files are read from from now on: the world's `shaders` folder.
    pub fn set_shader_folder(&mut self, folder: PathBuf) {
        self.roots.shaders = folder;
    }

    /// Reads a shader file out of the `shaders` folder and returns the id it is known by.
    ///
    /// **At once, not on the asset server's time**, unlike an image or a model: a shader is a few
    /// kilobytes of text, and reading it here is what lets what it takes be known the moment it is
    /// asked for — a script sets a material's values on the next line. The file is compiled by
    /// the renderer when something is first drawn with it, and a mistake in it is said in the log
    /// then. Asking for one file twice gives one id.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path leaving the folder; [`AbyssError::InvalidShader`]
    /// for a file that cannot be read, or whose values cannot be (see [`crate::shading::layout`]);
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn load_shader(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        if let Some(&found) = self.loaded_shaders.get(path) {
            self.shaders.hold(found);
            return Ok(found);
        }

        self.fetch_shader(world, path)
    }

    /// A shader as something the registry loads for itself asks for it — a material file's — which
    /// adds no hold to one loaded already: the material holds it with a handle of its own.
    fn fetch_shader(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        if let Some(&found) = self.loaded_shaders.get(path) {
            return Ok(found);
        }

        if let Some(id) = self.load_packed_shader(world, path)? {
            return Ok(id);
        }

        let source = crate::shading::read(&self.roots, path)?;
        let layout = crate::shading::layout::read(&source)?;

        let shader = crate::shading::game_shader(source, path);
        let imports = shader.imports.clone();
        let mut shaders =
            world.get_resource_mut::<Assets<Shader>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let id = self.shaders.insert(shaders.add(shader));

        self.layouts.insert(id, layout);
        self.paths.insert(id, path.to_owned());
        self.loaded_shaders.insert(path.to_owned(), id);
        let imports = self.fetch_imports(world, &imports)?;
        self.shader_imports.insert(id, imports);
        Ok(id)
    }

    /// Reads every file of the game's that a shader imports, by the module its path names it
    /// ([`crate::shading::game_shader`]), and every one those import: Bevy composes a shader only once
    /// it holds every module it imports, and waits silently for a missing one. An import Bevy holds
    /// already (its library, a file read before) is left, and one no file is, left to Bevy to say.
    ///
    /// Gives back every game file the shader imports, read now or before, for the shader to hold
    /// ([`shader_imports`](Self::shader_imports)): Bevy keeps a shader its pipelines were made with, and
    /// Stop letting go of what the game read would otherwise take its imports from under it.
    fn fetch_imports(
        &mut self,
        world: &mut World,
        imports: &[bevy_shader::ShaderImport],
    ) -> AbyssResult<Vec<Handle<Shader>>> {
        let shaders = world.get_resource::<Assets<Shader>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let held: Vec<&bevy_shader::ShaderImport> =
            shaders.iter().map(|(_, shader)| &shader.import_path).collect();
        let mut kept: Vec<Handle<Shader>> = self
            .loaded_shaders
            .values()
            .filter_map(|&id| self.shaders.handle(id).ok())
            .filter(|handle| {
                shaders.get(handle).is_some_and(|shader| imports.contains(&shader.import_path))
            })
            .collect();
        let wanted: Vec<&bevy_shader::ShaderImport> =
            imports.iter().filter(|import| !held.contains(import)).collect();
        if wanted.is_empty() {
            return Ok(kept);
        }

        for (prefix, folder) in self.roots.shader_folders() {
            for under in crate::shading::variants::shader_files_under(&folder) {
                let path = format!("{prefix}{under}");
                if wanted.contains(&&crate::shading::game_module(&path))
                    && !self.loaded_shaders.contains_key(&path)
                {
                    let id = self.fetch_shader(world, &path)?;
                    kept.push(self.shaders.handle(id)?);
                }
            }
        }

        Ok(kept)
    }

    /// A game's shader out of a pack a built game reads, if one holds it: its layout, and its
    /// compiled variants, which every draw of it is given — there is no text to draw from.
    fn load_packed_shader(&mut self, world: &mut World, path: &str) -> AbyssResult<Option<u64>> {
        let name = crate::packages::shader_named(path);
        let Some((pack, entry)) =
            self.packs.named(&name).map(|(pack, entry)| (pack.clone(), entry.clone()))
        else {
            return Ok(None);
        };
        if entry.kind != EntryKind::Shader || entry.part != 0 {
            return Ok(None);
        }

        let layout = crate::pack::layout_of(&name, &pack.read(&entry)?)?;

        let mut variants = std::collections::HashMap::new();
        let mut shaders =
            world.get_resource_mut::<Assets<Shader>>().ok_or(AbyssError::AssetsNotEnabled)?;
        for (holder, part) in self.packs.parts_after(entry.id) {
            let bytes = holder.read(&part)?;
            let (switches, spirv) = crate::pack::variant_of(&part.name, &bytes)?;
            let shader = crate::shading::variants::compiled_shader(
                spirv.to_vec(),
                format!("{path}#compiled/{}", part.part),
            );
            variants.insert(Variant::parse(switches)?, shaders.add(shader));
        }

        // Its own handle the placeholder: what a pipeline draws is always a compiled variant.
        let id = self.shaders.insert(crate::shading::PLACEHOLDER);
        self.compiled
            .get_or_insert_with(HashMap::default)
            .insert(path.to_owned(), Arc::new(CompiledVariants::new(path, variants)));

        self.layouts.insert(id, layout);
        self.paths.insert(id, path.to_owned());
        self.loaded_shaders.insert(path.to_owned(), id);
        Ok(Some(id))
    }

    /// Mounts the pack at `path` over any mounted already, so every load looks in it before the
    /// project's folder, and says how many entries it holds.
    ///
    /// # What a mounted pack changes
    ///
    /// **Its entries' identities are known**, each asset's part 0 by its path, as an index the
    /// editor gives says where each file is; see [`use_asset_index`](Self::use_asset_index). **A
    /// game's shaders are drawn from their compiled variants**, as a built game's are: a pack holds
    /// no WGSL. And what it holds is found by path — an image, a model's meshes, a material, a
    /// shader — read from it in place of the folder.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPack`] for a file that is not a pack this build reads.
    pub fn mount_pack(&mut self, world: &mut World, path: &std::path::Path) -> AbyssResult<usize> {
        let pack = Pack::open(path)?;
        let entries = pack.entries().len();

        // Each asset's identity, by its path: not what a model carries, named by a label, nor the
        // build's settings, which are no asset and carry the identity of none, nor its catalog.
        for entry in pack.entries() {
            if entry.part == 0
                && !entry.name.contains('#')
                && !matches!(entry.kind, EntryKind::Settings | EntryKind::Catalog)
            {
                self.index.insert(entry.id, &entry.name);
            }
        }

        self.packs.mount(pack);
        if let Some(shared) = world.get_resource::<crate::pack::reader::SharedPacks>() {
            shared.set(&self.packs);
        }
        self.use_compiled_shaders(world, true)?;
        Ok(entries)
    }

    /// Takes away the pack mounted from `path`, and says whether one was: what a game does with a pack
    /// it no longer needs, a level it has left. What was loaded from it stays loaded; what is loaded
    /// after is found in the packs left, and the folder. The identities it gave stay known, so one
    /// loaded by its identity after is looked for by its path, and not found if nothing else has it.
    pub fn unmount_pack(&mut self, path: &std::path::Path) -> bool {
        self.packs.unmount(path).is_some()
    }

    /// The packs mounted, the first mounted first; see [`mount_pack`](Self::mount_pack).
    pub fn packs(&self) -> &Packs {
        &self.packs
    }

    /// Reads a shader file again, if it has been read, and says whether it had.
    ///
    /// The shader is replaced in place, so everything running it is drawn with what the file says
    /// now — Bevy compiles it again when its asset changes. Every material running it keeps each
    /// value whose name, kind and size are the same; see [`ShaderMaterial::carried`].
    ///
    /// # Errors
    ///
    /// As [`load_shader`](Self::load_shader). **A file whose values cannot be read leaves the
    /// shader as it was**: a half-typed struct is a moment in somebody's editing, not a reason for
    /// every material running it to lose its values.
    pub fn reload_shader(&mut self, world: &mut World, path: &str) -> AbyssResult<bool> {
        let Some(&id) = self.loaded_shaders.get(path) else {
            return Ok(false);
        };

        let source = crate::shading::read(&self.roots, path)?;
        let now = crate::shading::layout::read(&source)?;
        let handle = self.shaders.handle(id)?;

        let read = crate::shading::game_shader(source, path);
        let imports = read.imports.clone();
        if let Some(mut shaders) = world.get_resource_mut::<Assets<Shader>>()
            && let Some(mut shader) = shaders.get_mut(&handle)
        {
            *shader = read;
        }
        let imports = self.fetch_imports(world, &imports)?;
        self.shader_imports.insert(id, imports);

        let was = self.layouts.insert(id, now.clone()).unwrap_or_default();

        if let Some(mut materials) = world.get_resource_mut::<Assets<ShaderMaterial>>() {
            for (&material, _) in self.runs.iter().filter(|&(_, &shader)| shader == id) {
                if let Ok(handle) = self.shaded.handle(material)
                    && let Some(mut running) = materials.get_mut(&handle)
                {
                    let carried = running.carried(&was, &now);
                    *running = carried;
                }
            }
        }

        Ok(true)
    }

    /// What a material running the shader `shader` draws its variants with now: where they are
    /// written down, and, while compiled ones are used, the shader's compiled variants — none yet,
    /// for a shader nobody has given any, so that it draws magenta as a built game would.
    fn variants_of(&mut self, shader: u64) -> ShaderVariants {
        let Some(path) = self.paths.get(&shader).cloned() else {
            return ShaderVariants::default();
        };

        let drawn = self.drawn.entry(path.clone()).or_default().clone();
        let compiled = self.compiled.as_mut().map(|compiled| {
            compiled
                .entry(path.clone())
                .or_insert_with(|| Arc::new(CompiledVariants::new(&path, Default::default())))
                .clone()
        });

        ShaderVariants::new(Some(drawn), compiled)
    }

    /// Every variant drawing has asked a shader for since the caller last read them, a line each:
    /// the shader's path, a tab, and the variant as [`Variant`] writes it. What the editor compiles.
    ///
    /// They stay until [`drawn_variants_read`](Self::drawn_variants_read) says they were read, so a
    /// caller that asks how long they are first loses none.
    pub fn drawn_variants(&mut self) -> &str {
        let mut paths: Vec<&String> = self.drawn.keys().collect();
        paths.sort();

        for path in paths {
            for variant in self.drawn[path].take() {
                self.drawn_unread.push_str(&format!("{path}\t{variant}\n"));
            }
        }

        &self.drawn_unread
    }

    /// Says the variants [`drawn_variants`](Self::drawn_variants) gave were read.
    pub fn drawn_variants_read(&mut self) {
        self.drawn_unread.clear();
    }

    /// Forgets which variants of the shader at `path` drawing has asked for, so the next draw of
    /// each is written down again: what the editor does when somebody clears them.
    pub fn forget_variants(&mut self, path: &str) {
        if let Some(drawn) = self.drawn.get(path) {
            drawn.forget();
        }
    }

    /// The compiled variants the shader at `path` is drawn from, while compiled ones are used.
    pub fn compiled_variants(&self, path: &str) -> Option<&Arc<CompiledVariants>> {
        self.compiled.as_ref().and_then(|compiled| compiled.get(path))
    }

    /// Whether a game's shaders are drawn from their compiled variants.
    pub fn uses_compiled_shaders(&self) -> bool {
        self.compiled.is_some()
    }

    /// Draws every game shader from its compiled variants from now on — none, until
    /// [`use_compiled_variants`](Self::use_compiled_variants) gives a shader some, so magenta — or,
    /// with `on` false, from its text again.
    ///
    /// **As a built game draws them**, which is what it is for: a variant nobody compiled draws
    /// magenta and is said in the log. Every material running a shader is given what it draws its
    /// variants with now, so its pipelines are made again.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn use_compiled_shaders(&mut self, world: &mut World, on: bool) -> AbyssResult<()> {
        if on == self.compiled.is_some() {
            return Ok(());
        }

        self.compiled = on.then(HashMap::default);
        self.rekey(world, None)
    }

    /// The compiled variants of the shader at `path`, each a SPIR-V file read now, in place of any
    /// it had: what it is drawn from while compiled ones are used. Says whether they are; while
    /// shaders are drawn from their text the files are not read, and nothing is kept.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidShader`] for a file that cannot be read, and
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn use_compiled_variants(
        &mut self,
        world: &mut World,
        path: &str,
        variants: &[(Variant, PathBuf)],
    ) -> AbyssResult<bool> {
        if self.compiled.is_none() {
            return Ok(false);
        }

        let mut shaders =
            world.get_resource_mut::<Assets<Shader>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let mut compiled = std::collections::HashMap::new();

        for (at, (variant, artifact)) in variants.iter().enumerate() {
            let bytes = std::fs::read(artifact).map_err(|error| {
                AbyssError::InvalidShader(format!(
                    "`{}`, a compiled variant of {path}, cannot be read: {error}",
                    artifact.display()
                ))
            })?;

            // A path of its own, not the text's: Bevy's shader cache knows a shader by its path as
            // well as by its id, for whatever imports it by path.
            let shader =
                crate::shading::variants::compiled_shader(bytes, format!("{path}#compiled/{at}"));
            compiled.insert(variant.clone(), shaders.add(shader));
        }

        if let Some(kept) = self.compiled.as_mut() {
            kept.insert(path.to_owned(), Arc::new(CompiledVariants::new(path, compiled)));
        }

        self.rekey(world, Some(path))?;
        Ok(true)
    }

    /// Gives every material running a game shader — or, with `only`, the shader at that path —
    /// what it draws its variants with now. One given the same as it had is left alone.
    fn rekey(&mut self, world: &mut World, only: Option<&str>) -> AbyssResult<()> {
        let running: Vec<(u64, u64)> =
            self.runs.iter().map(|(&material, &shader)| (material, shader)).collect();
        let mut given = Vec::new();

        for (material, shader) in running {
            if only.is_some_and(|only| self.paths.get(&shader).map(String::as_str) != Some(only)) {
                continue;
            }

            if let Ok(handle) = self.shaded.handle(material) {
                given.push((handle, self.variants_of(shader)));
            }
        }

        let mut materials = world
            .get_resource_mut::<Assets<ShaderMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        for (handle, variants) in given {
            if let Some(mut running) = materials.get_mut(&handle)
                && running.variants != variants
            {
                running.variants = variants;
            }
        }

        Ok(())
    }

    /// A compiler of the game's shaders as their files are now, against Bevy's shader library as
    /// this world holds it, for `target`: its GPU, or WebGL2; see [`Compiler`].
    ///
    /// The library is every WGSL shader the world holds that names an import path — what a game's
    /// shader can `#import` — but the game's own, which the compiler reads from their files.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world, and
    /// [`AbyssError::InvalidShader`] for a file in the `shaders` folder that cannot be read.
    pub fn shader_compiler(&self, world: &World, target: Target) -> AbyssResult<Compiler> {
        let shaders = world.get_resource::<Assets<Shader>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let game: Vec<bevy_asset::AssetId<Shader>> = self
            .loaded_shaders
            .values()
            .filter_map(|&id| self.shaders.handle(id).ok())
            .map(|handle| handle.id())
            .collect();

        let library = shaders
            .iter()
            .filter(|(id, shader)| {
                !game.contains(id)
                    && matches!(
                        shader.source,
                        bevy_shader::Source::Wesl(_) | bevy_shader::Source::Wgsl(_)
                    )
                    && matches!(shader.import_path, bevy_shader::ShaderImport::Custom(_))
            })
            .map(|(_, shader)| shader.clone());

        Compiler::new(library, Device::for_target(target), &self.roots.shader_folders())
    }

    /// What a shader takes; for a material running one, what its shader takes.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no shader
    /// and no material running one.
    pub fn shader_layout(&self, id: u64) -> AbyssResult<&ShaderLayout> {
        let shader = self.shader_of_any(id)?;
        self.layouts.get(&shader).ok_or(AbyssError::AssetNotFound(id))
    }

    /// The shader an id is, or the one a material runs.
    fn shader_of_any(&self, id: u64) -> AbyssResult<u64> {
        match AssetKind::of(id) {
            Some(AssetKind::Shader) if self.shaders.contains(id) => Ok(id),
            Some(AssetKind::Shader) => Err(self.shaders.missing(id)),
            Some(AssetKind::ShaderMaterial) => {
                self.runs.get(&id).copied().ok_or_else(|| self.shaded.missing(id))
            }
            _ => Err(AbyssError::AssetNotFound(id)),
        }
    }

    /// The shader a material runs, or `None` for one that runs Bevy's own.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no material.
    pub fn shader_of(&self, material: u64) -> AbyssResult<Option<u64>> {
        match AssetKind::of(material) {
            Some(AssetKind::ShaderMaterial) => self.shader_of_any(material).map(Some),
            Some(AssetKind::Material) => self.materials.handle(material).map(|_| None),
            _ => Err(AbyssError::AssetNotFound(material)),
        }
    }

    /// Makes a material that runs a shader, its values what the shader says they start as.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no shader,
    /// and [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn create_shader_material(&mut self, world: &mut World, shader: u64) -> AbyssResult<u64> {
        if AssetKind::of(shader) != Some(AssetKind::Shader) {
            return Err(AbyssError::AssetNotFound(shader));
        }

        let handle = self.shaders.handle(shader)?;
        let variants = self.variants_of(shader);
        let layout = self.layouts.get(&shader).ok_or(AbyssError::AssetNotFound(shader))?;
        let mut built = ShaderMaterial::new(handle, layout);
        built.variants = variants;
        built.default_prepass = default_prepass(world);

        let mut materials = world
            .get_resource_mut::<Assets<ShaderMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        let id = self.shaded.insert(materials.add(built));

        self.runs.insert(id, shader);
        Ok(id)
    }

    /// Gives one of a material's values new words: one for each of its numbers.
    ///
    /// For everything drawn with the material, as a change to Bevy's own surface is.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`] for a material that does not run a shader, a name its shader
    /// does not take, or words of the wrong count; [`AbyssError::AssetNotFound`] or
    /// [`AbyssError::AssetReleased`] for an id naming no material.
    pub fn set_value(
        &mut self,
        world: &mut World,
        material: u64,
        name: &str,
        words: &[u32],
    ) -> AbyssResult<()> {
        let (handle, param) = self.value(material, name)?;

        if words.len() != param.count as usize {
            return Err(AbyssError::InvalidMaterial(format!(
                "`{name}` holds {} numbers, and {} were given",
                param.count,
                words.len()
            )));
        }

        let mut materials = world
            .get_resource_mut::<Assets<ShaderMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        let mut running = materials.get_mut(&handle).ok_or(AbyssError::AssetNotFound(material))?;
        running.write(&param, words);
        Ok(())
    }

    /// The words one of a material's values holds now, one for each of its numbers.
    ///
    /// # Errors
    ///
    /// As [`set_value`](Self::set_value).
    pub fn get_value(&self, world: &World, material: u64, name: &str) -> AbyssResult<Vec<u32>> {
        let (handle, param) = self.value(material, name)?;

        let materials =
            world.get_resource::<Assets<ShaderMaterial>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let running = materials.get(&handle).ok_or(AbyssError::AssetNotFound(material))?;
        Ok(running.read(&param))
    }

    /// Says how a material running a shader is drawn over what is behind it, for everything drawn
    /// with it; see [`crate::shading`]. A UI element's is blended by its pipeline whatever it says.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`] for a material that does not run a shader;
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no material.
    pub fn set_shader_alpha(
        &mut self,
        world: &mut World,
        material: u64,
        alpha: AlphaKind,
    ) -> AbyssResult<()> {
        let handle = self.shaded_handle(material)?;
        let mut materials = world
            .get_resource_mut::<Assets<ShaderMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        let current = materials.get(&handle).ok_or(AbyssError::AssetNotFound(material))?.alpha;

        // Changed only where it differs, as every change of a material is a new bind group.
        if current != alpha {
            materials.get_mut(&handle).ok_or(AbyssError::AssetNotFound(material))?.alpha = alpha;
        }

        Ok(())
    }

    /// How a material running a shader is drawn over what is behind it.
    ///
    /// # Errors
    ///
    /// As [`set_shader_alpha`](Self::set_shader_alpha).
    pub fn shader_alpha(&self, world: &World, material: u64) -> AbyssResult<AlphaKind> {
        let handle = self.shaded_handle(material)?;
        let materials =
            world.get_resource::<Assets<ShaderMaterial>>().ok_or(AbyssError::AssetsNotEnabled)?;
        Ok(materials.get(&handle).ok_or(AbyssError::AssetNotFound(material))?.alpha)
    }

    /// Says whether a material running a shader is drawn from both sides: its back faces drawn too,
    /// in every pass, where one drawn from one side has them culled.
    ///
    /// # Errors
    ///
    /// As [`set_shader_alpha`](Self::set_shader_alpha).
    pub fn set_shader_double_sided(
        &mut self,
        world: &mut World,
        material: u64,
        on: bool,
    ) -> AbyssResult<()> {
        let handle = self.shaded_handle(material)?;
        let mut materials = world
            .get_resource_mut::<Assets<ShaderMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        let current =
            materials.get(&handle).ok_or(AbyssError::AssetNotFound(material))?.double_sided;

        // Changed only where it differs, as the alpha mode is.
        if current != on {
            materials.get_mut(&handle).ok_or(AbyssError::AssetNotFound(material))?.double_sided =
                on;
        }

        Ok(())
    }

    /// Whether a material running a shader is drawn from both sides.
    ///
    /// # Errors
    ///
    /// As [`set_shader_alpha`](Self::set_shader_alpha).
    pub fn shader_double_sided(&self, world: &World, material: u64) -> AbyssResult<bool> {
        let handle = self.shaded_handle(material)?;
        let materials =
            world.get_resource::<Assets<ShaderMaterial>>().ok_or(AbyssError::AssetsNotEnabled)?;
        Ok(materials.get(&handle).ok_or(AbyssError::AssetNotFound(material))?.double_sided)
    }

    /// The material's handle and the value called `name` its shader takes.
    fn value(
        &self,
        material: u64,
        name: &str,
    ) -> AbyssResult<(Handle<ShaderMaterial>, crate::shading::ShaderParam)> {
        let handle = self.shaded_handle(material)?;
        let layout = self.shader_layout(material)?;

        let param = layout.param(name).cloned().ok_or_else(|| {
            AbyssError::InvalidMaterial(format!(
                "{} takes no value called `{name}`; it takes {}",
                self.shader_name(material),
                listed(layout.params.iter().map(|param| param.name.as_str()))
            ))
        })?;

        Ok((handle, param))
    }

    /// Gives a material's texture slot called `name` an image, or empties it with [`NO_ASSET`].
    ///
    /// # Errors
    ///
    /// As [`set_value`](Self::set_value) for the material and the name, and
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no image.
    pub fn set_texture(
        &mut self,
        world: &mut World,
        material: u64,
        name: &str,
        image: u64,
    ) -> AbyssResult<()> {
        let handle = self.shaded_handle(material)?;
        let layout = self.shader_layout(material)?;

        let slot = layout.texture(name).ok_or_else(|| {
            AbyssError::InvalidMaterial(format!(
                "{} takes no texture called `{name}`; it takes {}",
                self.shader_name(material),
                listed(layout.textures.iter().flatten().map(String::as_str))
            ))
        })?;

        let texture = match image {
            NO_ASSET => None,
            image => Some(self.image(image)?),
        };

        let mut materials = world
            .get_resource_mut::<Assets<ShaderMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        let mut running = materials.get_mut(&handle).ok_or(AbyssError::AssetNotFound(material))?;

        if let Some(slot) = running.texture_mut(slot) {
            *slot = texture;
        }

        Ok(())
    }

    /// The handle a material running a shader is known by.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`] for Bevy's own surface, and [`AbyssError::AssetNotFound`]
    /// or [`AbyssError::AssetReleased`] for an id naming no material.
    pub fn shaded_handle(&self, material: u64) -> AbyssResult<Handle<ShaderMaterial>> {
        match AssetKind::of(material) {
            Some(AssetKind::ShaderMaterial) => self.shaded.handle(material),
            Some(AssetKind::Material) => Err(AbyssError::InvalidMaterial(format!(
                "{} is Bevy's own surface, described by numbers rather than run by a shader",
                named(material)
            ))),
            _ => Err(AbyssError::AssetNotFound(material)),
        }
    }

    /// The shader file a material runs, for a message.
    fn shader_name(&self, material: u64) -> String {
        self.shader_of_any(material)
            .ok()
            .and_then(|shader| self.paths.get(&shader))
            .map_or_else(|| named(material), |path| format!("`{path}`"))
    }

    /// The material an id names, of whichever type.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no material.
    pub fn any_material(&self, id: u64) -> AbyssResult<AnyMaterial> {
        match AssetKind::of(id) {
            Some(AssetKind::Material) => self.materials.handle(id).map(AnyMaterial::Standard),
            Some(AssetKind::ShaderMaterial) => self.shaded.handle(id).map(AnyMaterial::Shaded),
            _ => Err(AbyssError::AssetNotFound(id)),
        }
    }

    /// The id a handle to a material running a shader is known by.
    pub fn shaded_id(&self, handle: &Handle<ShaderMaterial>) -> Option<u64> {
        self.shaded.id_of(handle.id())
    }

    /// The handle a shader id names.
    pub fn shader_handle(&self, id: u64) -> AbyssResult<Handle<Shader>> {
        self.shaders.handle(id)
    }
}

/// Materials as files of their own, `.mat` files in the assets; see [`material_file`].
impl AssetRegistry {
    /// Where material files are read from from now on: the world's asset root on disk.
    pub fn set_asset_folder(&mut self, folder: PathBuf) {
        self.roots.assets = folder;
    }

    /// Reads the packages from `packages` from now on: the table the world's asset server reads
    /// them through as well. See [`crate::packages`].
    pub fn set_packages(&mut self, packages: crate::packages::Packages) {
        self.roots.packages = packages;
    }

    /// The world's packages.
    pub fn packages(&self) -> &crate::packages::Packages {
        &self.roots.packages
    }

    /// Where files are read from: the asset root, the `shaders` folder and each package's.
    pub fn roots(&self) -> &crate::packages::Roots {
        &self.roots
    }

    /// Whether the file the asset path `path` names is on disk — the project's, or its package's
    /// — or there is no asset root to look in, as for a world made without one.
    fn on_disk(&self, path: &str) -> bool {
        self.roots.assets.as_os_str().is_empty()
            || self.roots.asset_file(path).is_ok_and(|file| file.is_file())
    }

    /// Reads a material file and makes the material it says, known by the file's path from then
    /// on, so a scene writes the path and asking for the file again gives the same id.
    ///
    /// **At once**, as a shader is read: a material file is a few lines of text, and what it says
    /// — a shader, values, the paths of images — is known before anything is drawn with it. The
    /// images it names are loaded as any image is, and drawn when they arrive.
    fn load_material_file(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        let file = self.read_material_file(path)?;
        let id = self.make_from_file(world, path, &file)?;

        self.loaded_materials.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        self.material_files.insert(id, file);
        Ok(id)
    }

    /// What the material file at `path` under the asset root says.
    fn read_material_file(&self, path: &str) -> AbyssResult<MaterialFile> {
        validate_path(path)?;

        let file = self.roots.asset_file(path)?;
        let text = std::fs::read_to_string(&file).map_err(|error| {
            AbyssError::InvalidMaterial(format!(
                "`{path}` cannot be read from {}: {error}",
                file.display()
            ))
        })?;

        MaterialFile::parse(path, &text)
    }

    /// Makes the material a file says, under a new id with no path; the caller gives it one.
    fn make_from_file(
        &mut self,
        world: &mut World,
        path: &str,
        file: &MaterialFile,
    ) -> AbyssResult<u64> {
        match file.shader_in(&self.index) {
            None => {
                let spec = self.standard_from_file(world, path, file)?;
                self.create_material(world, &spec)
            }
            Some(shader) => {
                let (built, shader) = self.shaded_from_file(world, path, file, &shader)?;
                let mut materials = world
                    .get_resource_mut::<Assets<ShaderMaterial>>()
                    .ok_or(AbyssError::AssetsNotEnabled)?;
                let id = self.shaded.insert(materials.add(built));

                self.runs.insert(id, shader);
                Ok(id)
            }
        }
    }

    /// Bevy's own surface as a file says it, the images it names loaded: the colors as their
    /// format says, and the rest — numbers a shader reads, not colors — as they are.
    fn standard_from_file(
        &mut self,
        world: &mut World,
        path: &str,
        file: &MaterialFile,
    ) -> AbyssResult<MaterialSpec> {
        let (mut spec, [base, emissive, metallic_roughness, normal_map, occlusion]) =
            file.standard(path, &self.index)?;

        spec.base_color_texture = self.file_image(world, base, ImportColor::AsFormat)?;
        spec.emissive_texture = self.file_image(world, emissive, ImportColor::AsFormat)?;
        spec.metallic_roughness_texture =
            self.file_image(world, metallic_roughness, ImportColor::Linear)?;
        spec.normal_map_texture = self.file_image(world, normal_map, ImportColor::Linear)?;
        spec.occlusion_texture = self.file_image(world, occlusion, ImportColor::Linear)?;
        Ok(spec)
    }

    /// The image a material file names for a slot, loaded, or [`NO_ASSET`] for none.
    fn file_image(
        &mut self,
        world: &mut World,
        path: Option<String>,
        color: ImportColor,
    ) -> AbyssResult<u64> {
        match path {
            None => Ok(NO_ASSET),
            Some(path) => self.fetch_image(
                world,
                &path,
                ImportSettings { color: color as u32, ..ImportSettings::NOTHING_SAID },
            ),
        }
    }

    /// A material running `shader` as a file says it, and the shader's id: the values the file
    /// gives, the rest as the shader says they start, and the images it names loaded.
    fn shaded_from_file(
        &mut self,
        world: &mut World,
        path: &str,
        file: &MaterialFile,
        shader: &str,
    ) -> AbyssResult<(ShaderMaterial, u64)> {
        let shader = self.fetch_shader(world, shader)?;
        let layout = self.layouts.get(&shader).cloned().ok_or(AbyssError::AssetNotFound(shader))?;
        let given = file.shader_values(path, &layout.params)?;

        let mut built = ShaderMaterial::new(self.shaders.handle(shader)?, &layout);
        built.variants = self.variants_of(shader);
        built.alpha = file.shader_alpha(path)?;
        built.double_sided = file.shader_double_sided(path)?;
        built.default_prepass = default_prepass(world);

        for param in &layout.params {
            if let Some(words) = given.get(&param.name) {
                built.write(param, words);
            }
        }

        for (slot, name) in layout.textures.iter().enumerate() {
            if let Some(image) = name.as_deref().and_then(|name| file.texture_in(name, &self.index))
            {
                let image = self.fetch_image(world, &image, ImportSettings::NOTHING_SAID)?;
                let handle = self.image(image)?;

                if let Some(texture) = built.texture_mut(slot) {
                    *texture = Some(handle);
                }
            }
        }

        Ok((built, shader))
    }

    /// Reads a material file again, if it has been read, and returns the id its material is known
    /// by now; `None` for a file not read, which is left to be read when something asks for it.
    ///
    /// **In place**, as a shader is read again: everything drawn with the material is drawn with
    /// what the file says now. What the file does not give starts as its shader says.
    ///
    /// **A file that changes between Bevy's own surface and a game's shader is a new id.** The two
    /// are two asset types, and an id says which it is; so a new material is made, everything
    /// drawn with the old one is drawn with the new one, and the world lets go of the old one —
    /// which goes once nothing else holds it. A file that changes from one shader to another keeps
    /// its id.
    ///
    /// # Errors
    ///
    /// As [`load_material`](Self::load_material) for a material file. **A file that cannot be read
    /// leaves the material as it was**: a half-typed file is a moment in somebody's editing.
    pub fn reload_material(&mut self, world: &mut World, path: &str) -> AbyssResult<Option<u64>> {
        if !material_file::is_material_file(path) {
            return Ok(None);
        }

        let Some(&id) = self.loaded_materials.get(path) else {
            return Ok(None);
        };

        let file = self.read_material_file(path)?;

        let now = match (file.shader_in(&self.index), AssetKind::of(id)) {
            (None, Some(AssetKind::Material)) => {
                let spec = self.standard_from_file(world, path, &file)?;
                self.update_material(world, id, &spec)?;
                id
            }
            (Some(shader), Some(AssetKind::ShaderMaterial)) => {
                let (built, shader) = self.shaded_from_file(world, path, &file, &shader)?;
                let handle = self.shaded.handle(id)?;

                // `get_mut`, so the handle every entity holds keeps naming it.
                let mut materials = world
                    .get_resource_mut::<Assets<ShaderMaterial>>()
                    .ok_or(AbyssError::AssetsNotEnabled)?;
                if let Some(mut running) = materials.get_mut(&handle) {
                    *running = built;
                }

                self.runs.insert(id, shader);
                id
            }
            _ => {
                let was = self.any_material(id)?;
                let made = self.make_from_file(world, path, &file)?;
                repoint(world, &was, &self.any_material(made)?);

                // What a snapshot holds of the old one is drawn with this one when put back.
                for (_, _, now) in &mut self.replaced_materials {
                    if *now == id {
                        *now = made;
                    }
                }
                self.replaced_materials.push((id, ReplacedMaterial::of(&was), made));

                self.forget_path(id);
                self.material_files.remove(&id);
                // The world's hold, if it still has one; whatever else holds it still does.
                let _ = self.release(id);

                self.loaded_materials.insert(path.to_owned(), made);
                self.paths.insert(made, path.to_owned());
                made
            }
        };

        self.material_files.insert(now, file);
        // A file back where one was missing is the material again.
        self.missing_materials.remove(&id);
        self.missing_materials.remove(&now);
        Ok(Some(now))
    }

    /// A material as a material file says it: its shader, every value it has now, and the images
    /// its slots hold by their paths.
    ///
    /// For a material read out of a file, what that file said that the shader does not take is
    /// kept; for any other — a glTF's, or one made in code — the text is what a new file for it
    /// would say. An image made from pixels has no path, and its slot is written empty.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no
    /// material, and [`AbyssError::AssetNotReady`] for a glTF's whose file has not arrived.
    pub fn material_file_text(&mut self, world: &World, id: u64) -> AbyssResult<String> {
        let mut file = self.material_files.get(&id).cloned().unwrap_or_default();

        if AssetKind::of(id) == Some(AssetKind::ShaderMaterial) {
            let handle = self.shaded.handle(id)?;
            let shader = self.shader_of_any(id)?;
            let layout = self.layouts.get(&shader).ok_or(AbyssError::AssetNotFound(shader))?;
            let materials = world
                .get_resource::<Assets<ShaderMaterial>>()
                .ok_or(AbyssError::AssetsNotEnabled)?;
            let running = materials.get(&handle).ok_or(AbyssError::AssetNotFound(id))?;

            file.set_shader(self.paths.get(&shader).map(String::as_str));
            file.set_shader_alpha(running.alpha);
            file.set_shader_double_sided(running.double_sided);

            for param in &layout.params {
                file.set_value(&param.name, material_file::value_of(param, &running.read(param)));
            }

            for (slot, name) in layout.textures.iter().enumerate() {
                if let Some(name) = name {
                    let image = running
                        .texture(slot)
                        .and_then(|texture| self.images.id_of(texture.id()))
                        .and_then(|image| self.paths.get(&image));
                    file.set_texture(name, image.map(String::as_str));
                }
            }
        } else {
            let spec = self.material_spec(world, id)?;
            let path = |image: u64| self.paths.get(&image).cloned();

            file.write_standard(
                &spec,
                [
                    path(spec.base_color_texture),
                    path(spec.emissive_texture),
                    path(spec.metallic_roughness_texture),
                    path(spec.normal_map_texture),
                    path(spec.occlusion_texture),
                ],
            );
        }

        file.name_by_id(&self.index);
        Ok(file.to_text())
    }

    /// Says where every file the engine may be asked for by its identity is now; see
    /// [`index`]. Replaces what it was told before.
    pub fn use_asset_index(&mut self, index: AssetIndex) {
        self.index = index;
    }

    /// The `.abymat` the material file at `path` packs into, every file it names by its identity;
    /// a game's shader's values laid out as the shader file says now. See [`material_binary`].
    ///
    /// # Errors
    ///
    /// As [`material_binary::pack`], and [`AbyssError::InvalidMaterial`] or
    /// [`AbyssError::InvalidShader`] for a material file or a shader file that cannot be read.
    pub fn pack_material(&self, path: &str) -> AbyssResult<Vec<u8>> {
        let file = self.read_material_file(path)?;
        let layout = match file.shader_in(&self.index) {
            None => None,
            Some(shader) => {
                let source = crate::shading::read(&self.roots, &shader)?;
                Some(crate::shading::layout::read(&source)?)
            }
        };
        material_binary::pack(&file, path, &self.index, layout.as_ref())
    }

    /// Makes the material a packed `.abymat` says, under a new id with no path: each file it names
    /// found by its identity, its images loaded as a material file's are, and a game's shader's
    /// values its block as packed — or carried by name into the shader as it is, if it has changed
    /// since. See [`material_binary`].
    ///
    /// # Errors
    ///
    /// As [`material_binary::read`], and [`AbyssError::InvalidMaterial`] for an identity the index
    /// does not know.
    pub fn load_packed_material(&mut self, world: &mut World, bytes: &[u8]) -> AbyssResult<u64> {
        let packed = material_binary::read(bytes)?;

        match &packed {
            material_binary::PackedMaterial::Standard { spec, textures } => {
                let paths = textures
                    .iter()
                    .map(|id| id.map(|id| known_path(&self.index, id)).transpose())
                    .collect::<AbyssResult<Vec<_>>>()?;
                let [base, emissive, metallic_roughness, normal_map, occlusion] =
                    <[Option<String>; 5]>::try_from(paths).expect("five slots");

                let mut spec = *spec;
                spec.base_color_texture = self.file_image(world, base, ImportColor::AsFormat)?;
                spec.emissive_texture = self.file_image(world, emissive, ImportColor::AsFormat)?;
                spec.metallic_roughness_texture =
                    self.file_image(world, metallic_roughness, ImportColor::Linear)?;
                spec.normal_map_texture =
                    self.file_image(world, normal_map, ImportColor::Linear)?;
                spec.occlusion_texture = self.file_image(world, occlusion, ImportColor::Linear)?;
                self.create_material(world, &spec)
            }
            material_binary::PackedMaterial::Shaded {
                shader,
                alpha,
                double_sided,
                textures,
                ..
            } => {
                let shader_path = known_path(&self.index, *shader)?;
                let in_folder =
                    crate::packages::shader_in(&shader_path).unwrap_or_else(|| shader_path.clone());
                let shader = self.fetch_shader(world, &in_folder)?;
                let layout =
                    self.layouts.get(&shader).cloned().ok_or(AbyssError::AssetNotFound(shader))?;

                let mut built = ShaderMaterial::new(self.shaders.handle(shader)?, &layout);
                built.variants = self.variants_of(shader);
                built.alpha = *alpha;
                built.double_sided = *double_sided;
                built.default_prepass = default_prepass(world);
                let words = packed.values_for(&layout).expect("a game's shader's values");
                for (vector, four) in built.values.iter_mut().zip(words.chunks(4)) {
                    *vector = bevy_math::UVec4::new(four[0], four[1], four[2], four[3]);
                }

                for (name, id) in textures {
                    if let Some(slot) = layout.texture(name) {
                        let path = known_path(&self.index, *id)?;
                        let image = self.fetch_image(world, &path, ImportSettings::NOTHING_SAID)?;
                        let handle = self.image(image)?;
                        if let Some(texture) = built.texture_mut(slot) {
                            *texture = Some(handle);
                        }
                    }
                }

                let mut materials = world
                    .get_resource_mut::<Assets<ShaderMaterial>>()
                    .ok_or(AbyssError::AssetsNotEnabled)?;
                let id = self.shaded.insert(materials.add(built));
                self.runs.insert(id, shader);
                Ok(id)
            }
        }
    }

    /// Where each file it has been told of is; see [`use_asset_index`](Self::use_asset_index).
    pub fn asset_index(&self) -> &AssetIndex {
        &self.index
    }
}

/// Where the file `id` is, or why a packed material cannot name it.
fn known_path(index: &AssetIndex, id: index::FileId) -> AbyssResult<String> {
    index.path_of(id).map(str::to_owned).ok_or_else(|| {
        AbyssError::InvalidMaterial(format!(
            "a packed material names the file {}, which nothing is known by",
            id.text()
        ))
    })
}

/// Whether an asset's source is still being read by the asset server: never, for one it was
/// never asked for.
fn source_loading<A: bevy_asset::Asset>(world: &World, handle: &Handle<A>) -> bool {
    world.get_resource::<AssetServer>().is_some_and(|server| {
        matches!(server.get_load_state(handle.id()), Some(LoadState::Loading))
    })
}

/// Bevy's own prepass shader, which a material running a shader draws its prepass with unless it
/// is cut out; none in a world with no renderer. See [`crate::shading::DefaultPrepass`].
fn default_prepass(world: &World) -> Option<Handle<bevy_shader::Shader>> {
    world.get_resource::<crate::shading::DefaultPrepass>().map(|bevy| bevy.0.clone())
}

/// Marks every material drawn with `image` changed, so each is bound again to the texture the
/// image is now; see [`AssetRegistry::use_imported`]. A sliced or tiled sprite is drawn with a
/// material of Bevy's own made from it (bevy_sprite_render 0.20.1,
/// `src/sprite_mesh/sprite_mesh_material.rs`), and a 2D mesh with a color material, each holding
/// the texture it was bound to as the 3D ones do.
fn rebind_users(world: &mut World, image: bevy_asset::AssetId<Image>) {
    let uses = |texture: Option<&Handle<Image>>| texture.is_some_and(|held| held.id() == image);

    if let Some(mut materials) =
        world.get_resource_mut::<Assets<bevy_sprite_render::SpriteMeshMaterial>>()
    {
        let using: Vec<_> = materials
            .iter()
            .filter(|(_, material)| material.image.id() == image)
            .map(|(id, _)| id)
            .collect();

        for id in using {
            if let Some(mut touched) = materials.get_mut(id) {
                let _: &mut bevy_sprite_render::SpriteMeshMaterial = &mut touched;
            }
        }
    }

    if let Some(mut materials) =
        world.get_resource_mut::<Assets<bevy_sprite_render::ColorMaterial>>()
    {
        let using: Vec<_> = materials
            .iter()
            .filter(|(_, material)| uses(material.texture.as_ref()))
            .map(|(id, _)| id)
            .collect();

        for id in using {
            if let Some(mut touched) = materials.get_mut(id) {
                let _: &mut bevy_sprite_render::ColorMaterial = &mut touched;
            }
        }
    }

    if let Some(mut materials) = world.get_resource_mut::<Assets<StandardMaterial>>() {
        let using: Vec<_> = materials
            .iter()
            .filter(|(_, material)| {
                [
                    &material.base_color_texture,
                    &material.emissive_texture,
                    &material.metallic_roughness_texture,
                    &material.normal_map_texture,
                    &material.occlusion_texture,
                ]
                .into_iter()
                .any(|texture| uses(texture.as_ref()))
            })
            .map(|(id, _)| id)
            .collect();

        for id in using {
            if let Some(mut touched) = materials.get_mut(id) {
                // Written through, which is what marks it: only a mutable borrow says it changed.
                let _: &mut StandardMaterial = &mut touched;
            }
        }
    }

    if let Some(mut materials) = world.get_resource_mut::<Assets<ShaderMaterial>>() {
        let using: Vec<_> = materials
            .iter()
            .filter(|(_, material)| {
                (0..crate::shading::TEXTURES).any(|slot| uses(material.texture(slot)))
            })
            .map(|(id, _)| id)
            .collect();

        for id in using {
            if let Some(mut touched) = materials.get_mut(id) {
                let _: &mut ShaderMaterial = &mut touched;
            }
        }
    }
}

/// Draws everything drawn with one material with another, switched off or not: a UI element too,
/// which a material running Bevy's own surface draws nothing of.
fn repoint(world: &mut World, from: &AnyMaterial, to: &AnyMaterial) {
    repoint_from(world, ReplacedMaterial::of(from), to);
}

/// A material by its asset alone, which a handle need not be kept to name: what
/// [`AssetRegistry::follow_replaced`] looks for on entities.
#[derive(Clone, Copy, Debug, PartialEq)]
enum ReplacedMaterial {
    Standard(bevy_asset::AssetId<StandardMaterial>),
    Shaded(bevy_asset::AssetId<ShaderMaterial>),
}

impl ReplacedMaterial {
    fn of(material: &AnyMaterial) -> Self {
        match material {
            AnyMaterial::Standard(handle) => Self::Standard(handle.id()),
            AnyMaterial::Shaded(handle) => Self::Shaded(handle.id()),
        }
    }
}

/// [`repoint`], by the old material's asset.
fn repoint_from(world: &mut World, from: ReplacedMaterial, to: &AnyMaterial) {
    if let ReplacedMaterial::Shaded(was) = from {
        let elements: Vec<bevy_ecs::entity::Entity> = world
            .iter_entities()
            .filter(|entity| {
                entity
                    .get::<bevy_ui_render::ui_material::MaterialNode<ShaderMaterial>>()
                    .is_some_and(|material| material.0.id() == was)
            })
            .map(|entity| entity.id())
            .collect();
        let now = match to {
            AnyMaterial::Shaded(now) => now.clone(),
            AnyMaterial::Standard(_) => Handle::default(),
        };
        for element in elements {
            if let Some(mut node) =
                world.get_mut::<bevy_ui_render::ui_material::MaterialNode<ShaderMaterial>>(element)
            {
                node.0 = now.clone();
            }
        }
    }

    let drawn: Vec<bevy_ecs::entity::Entity> = world
        .iter_entities()
        .filter(|entity| match from {
            ReplacedMaterial::Standard(was) => entity
                .get::<bevy_pbr::MeshMaterial3d<StandardMaterial>>()
                .is_some_and(|material| material.0.id() == was),
            ReplacedMaterial::Shaded(was) => entity
                .get::<bevy_pbr::MeshMaterial3d<ShaderMaterial>>()
                .is_some_and(|material| material.0.id() == was),
        })
        .map(|entity| entity.id())
        .collect();

    for entity in drawn {
        if let Ok(mut entity) = world.get_entity_mut(entity) {
            give(&mut entity, to.clone());
        }
    }
}

/// Names for a message, `a`, `b` and `c`, or `nothing` for none.
pub(crate) fn listed<'a>(names: impl Iterator<Item = &'a str>) -> String {
    let names: Vec<String> = names.map(|name| format!("`{name}`")).collect();

    match names.as_slice() {
        [] => "nothing".to_owned(),
        [one] => one.clone(),
        [rest @ .., last] => format!("{} and {last}", rest.join(", ")),
    }
}

impl AssetRegistry {
    /// Creates a mesh from vertex data and returns the id it is known by.
    pub fn create_mesh(&mut self, world: &mut World, data: &MeshData) -> AbyssResult<u64> {
        data.validate()?;
        self.add_mesh(world, data.build())
    }

    /// Replaces a mesh made by code with other vertex data, whole — as many corners and triangles as
    /// it now has — under the same id: every entity drawing it draws the new data from the next frame,
    /// and Bevy works out its bounds again, as it does for any mesh asset changed.
    ///
    /// A mesh read from a file is the file's, and one of the engine's own shapes is every cube's or
    /// plane's: neither is replaced, and saying so is an error rather than a change a scene would not
    /// keep or every cube would show.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMesh`] for data that cannot describe a mesh, a file's mesh or one of the
    /// engine's own; the id's own error for an id that names no mesh;
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn update_mesh(&mut self, world: &mut World, id: u64, data: &MeshData) -> AbyssResult<()> {
        data.validate()?;
        let handle = self.meshes.handle(id)?;
        if let Some(path) = self.paths.get(&id) {
            return Err(AbyssError::InvalidMesh(format!(
                "mesh {id} is read from `{path}`, and only a mesh made by code is replaced; make one of its data instead"
            )));
        }

        if let Some(name) = self.named_meshes.get(&id)
            && crate::primitive::Primitive::named(name).is_some()
        {
            return Err(AbyssError::InvalidMesh(format!(
                "mesh {id} is the engine's own `{name}`, which every one of them draws; make a mesh of your own instead"
            )));
        }

        let mut meshes =
            world.get_resource_mut::<Assets<Mesh>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let Some(mut mesh) = meshes.get_mut(&handle) else {
            return Err(self.meshes.missing(id));
        };

        *mesh = data.build();
        let revision = self.mesh_revisions.entry(id).or_default();
        *revision = revision.wrapping_add(1);
        Ok(())
    }

    /// How many times a mesh's data has been replaced since it was made: 0 for one never replaced,
    /// and for an id that names no mesh. A collider of it made at one revision is of another mesh at
    /// the next.
    pub fn mesh_revision(&self, id: u64) -> u32 {
        self.mesh_revisions.get(&id).copied().unwrap_or(0)
    }

    /// Keeps a mesh already built and returns the id it is known by.
    fn add_mesh(&mut self, world: &mut World, mesh: Mesh) -> AbyssResult<u64> {
        let mut meshes =
            world.get_resource_mut::<Assets<Mesh>>().ok_or(AbyssError::AssetsNotEnabled)?;

        Ok(self.meshes.insert(meshes.add(mesh)))
    }

    /// The mesh of one of the engine's primitives, made and named the first time it is asked for
    /// and the same one after that; see [`crate::primitive`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn primitive_mesh(
        &mut self,
        world: &mut World,
        primitive: crate::primitive::Primitive,
    ) -> AbyssResult<u64> {
        if let Some(made) = self.mesh_by_name(primitive.name()) {
            // Made before and let go of since — Stop does that to one first asked for while a game
            // played — and still drawn somewhere: the engine's own mesh is kept for good again.
            self.meshes.keep(made);
            return Ok(made);
        }

        let id = self.add_mesh(world, primitive.mesh())?;
        self.mesh_names.insert(primitive.name().to_owned(), id);
        self.named_meshes.insert(id, primitive.name().to_owned());
        Ok(id)
    }

    /// Creates a material and returns the id it is known by.
    pub fn create_material(&mut self, world: &mut World, spec: &MaterialSpec) -> AbyssResult<u64> {
        // Resolved before the collection is borrowed, and refused loudly if any id names nothing:
        // a texture silently dropped would look exactly like a texture that had not finished
        // loading, and the caller would wait for a file that was never asked for.
        let textures = self.resolve(spec)?;
        let built = spec.build(textures)?;

        let mut materials = world
            .get_resource_mut::<Assets<StandardMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;

        let id = self.materials.insert(materials.add(built));
        self.material_sources.insert(id, MaterialSource::Created(*spec));
        Ok(id)
    }

    /// Makes a material that starts as another is, and returns the id it is known by.
    ///
    /// Every entity drawn with a material shares it, so a copy is how one gets a surface of its own:
    /// copy, put it on that entity, change it. **What is copied is the material now**, the same image
    /// handles, so a copy costs a material and not a texture.
    ///
    /// **A copy of a file's material is that file's material too** until changed: described by the same
    /// model's import with the same path, written by a scene as the original is, and waiting for an
    /// import not landed yet. Changing it makes it the caller's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id that names no
    /// material, and [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn copy_material(&mut self, world: &mut World, id: u64) -> AbyssResult<u64> {
        // A material running a shader is copied whole: its values, its textures and its shader.
        if AssetKind::of(id) == Some(AssetKind::ShaderMaterial) {
            let original = self.shaded.handle(id)?;
            let shader = self.shader_of_any(id)?;

            let mut materials = world
                .get_resource_mut::<Assets<ShaderMaterial>>()
                .ok_or(AbyssError::AssetsNotEnabled)?;
            let now = materials.get(&original).cloned().ok_or(AbyssError::AssetNotFound(id))?;
            let copy = self.shaded.insert(materials.add(now));

            self.runs.insert(copy, shader);
            return Ok(copy);
        }

        let original = self.material(id)?;
        let source =
            self.material_sources.get(&id).cloned().ok_or(AbyssError::AssetNotFound(id))?;

        let mut materials = world
            .get_resource_mut::<Assets<StandardMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;

        let now = materials.get(&original).cloned().ok_or(AbyssError::AssetNotFound(id))?;
        let copy = self.materials.insert(materials.add(now));

        // Made what the import says as the original is, whenever its import lands.
        if matches!(source, MaterialSource::Imported { .. })
            && let Some(path) = self.paths.get(&id).cloned()
        {
            self.paths.insert(copy, path);
        }

        self.material_sources.insert(copy, source);
        Ok(copy)
    }

    /// Changes a material that already exists, in place, for everything drawn with it.
    ///
    /// **An edit reaches every entity at once**, as they share the handle. That is upstream's doing:
    /// `Assets::get_mut` queues an `AssetEvent::Modified` when the borrow drops (bevy_asset 0.19.1,
    /// `src/assets.rs:668` and `:683`), and the render world re-extracts what that event names
    /// (bevy_render 0.19.1, `src/render_asset.rs:314`).
    ///
    /// # A material stops being the file's once changed
    ///
    /// A model's surface is [described](MaterialSource::Imported) by its import; an edit makes that
    /// false, so together:
    ///
    /// - the source becomes [`Created`](MaterialSource::Created), holding what was just asked for;
    /// - the **path is dropped**, so [`asset_path`](Self::asset_path) answers `""` and a scene writes the
    ///   numbers, where writing the path would lose the edit on the next open;
    /// - it is **no longer the import's**, so an import landing later, or a reimport, cannot overwrite
    ///   the edit, which would otherwise depend on how fast a disk is.
    ///
    /// The path released, loading that file again gives a *new* id and a fresh load.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] if no material has that id, or if one of the spec's texture
    /// ids names nothing; [`AbyssError::InvalidMaterial`] for an alpha mode this build does not
    /// name; [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn update_material(
        &mut self,
        world: &mut World,
        id: u64,
        spec: &MaterialSpec,
    ) -> AbyssResult<()> {
        let handle = self.material(id)?;

        // Both fallible steps happen before anything is changed, so a spec naming a texture that
        // does not exist leaves the material exactly as it was rather than half rebuilt.
        let textures = self.resolve(spec)?;
        let built = spec.build(textures)?;

        {
            let mut materials = world
                .get_resource_mut::<Assets<StandardMaterial>>()
                .ok_or(AbyssError::AssetsNotEnabled)?;

            // `get_mut` rather than `insert`: the handle has to keep naming the same asset,
            // because every entity in the world already holds a copy of it.
            let mut slot = materials.get_mut(&handle).ok_or(AbyssError::AssetNotFound(id))?;
            *slot = built;
        }

        let imported =
            matches!(self.material_sources.get(&id), Some(MaterialSource::Imported { .. }));

        self.material_sources.insert(id, MaterialSource::Created(*spec));

        if imported {
            self.forget_path(id);
        }

        Ok(())
    }

    /// Drops what file an id came from, and the file's claim on the id if it has one.
    ///
    /// **Only if the file maps to this id.** A copy of a file's material carries the file's path
    /// without being what a load of that file gives back, and changing the copy must not make the
    /// next load of the file miss the original.
    fn forget_path(&mut self, id: u64) {
        let Some(path) = self.paths.remove(&id) else {
            return;
        };

        let loaded = match AssetKind::of(id) {
            Some(AssetKind::Mesh) => &mut self.loaded_meshes,
            // A material file running a shader is a material read from a file too.
            Some(AssetKind::Material | AssetKind::ShaderMaterial) => &mut self.loaded_materials,
            Some(AssetKind::Image) => &mut self.loaded_images,
            Some(AssetKind::Shader) => &mut self.loaded_shaders,
            Some(AssetKind::Clip) => &mut self.loaded_clips,
            Some(AssetKind::Audio) => &mut self.loaded_audio,
            None => return,
        };

        if loaded.get(&path) == Some(&id) {
            loaded.remove(&path);
        }
    }

    /// The handle a mesh id names.
    pub fn mesh(&self, id: u64) -> AbyssResult<Handle<Mesh>> {
        self.meshes.handle(id)
    }

    /// The handle a material id names.
    pub fn material(&self, id: u64) -> AbyssResult<Handle<StandardMaterial>> {
        self.not_shaded(id)?;
        self.materials.handle(id)
    }

    /// Refuses a material that runs a shader where Bevy's own surface is meant: it has values a
    /// shader names, and no [`MaterialSpec`].
    fn not_shaded(&self, id: u64) -> AbyssResult<()> {
        if AssetKind::of(id) == Some(AssetKind::ShaderMaterial) && self.shaded.contains(id) {
            return Err(AbyssError::InvalidMaterial(format!(
                "{} runs {}, so it has no spec: its values are set by the names its shader gives them",
                named(id),
                self.shader_name(id)
            )));
        }

        Ok(())
    }

    /// The id a mesh handle is known by, if the engine created it.
    pub fn mesh_id(&self, handle: &Handle<Mesh>) -> Option<u64> {
        self.meshes.id_of(handle.id())
    }

    /// The id a material handle is known by, if the engine created it.
    pub fn material_id(&self, handle: &Handle<StandardMaterial>) -> Option<u64> {
        self.materials.id_of(handle.id())
    }

    /// How many meshes have ids now.
    pub fn mesh_count(&self) -> u32 {
        self.meshes.len() as u32
    }

    /// How many materials have ids now.
    pub fn material_count(&self) -> u32 {
        self.materials.len() as u32
    }

    /// What a material is, in the terms the engine can write down.
    ///
    /// For a **created** material, the caller's own description, kept: what was asked for, which a
    /// file wants, not the `StandardMaterial` as a system may have changed it since.
    ///
    /// For a **model's** material, what the model's import says ([`crate::model::scene`]), its textures
    /// the images the model's prefab names (one it carries, `models/x.gltf#Texture0`, or the file
    /// beside it), as image ids a caller can hold.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] if no material has that id, and
    /// [`AbyssError::AssetNotReady`] for a model's material whose import has not landed, or never
    /// will; [`state`](Self::state) is how to wait for it.
    pub fn material_spec(&mut self, _world: &World, id: u64) -> AbyssResult<MaterialSpec> {
        self.not_shaded(id)?;
        let source =
            self.material_sources.get(&id).cloned().ok_or_else(|| self.materials.missing(id))?;

        match source {
            MaterialSource::Created(spec)
            | MaterialSource::Imported { arrival: Arrival::Described(spec), .. } => Ok(spec),
            MaterialSource::Imported { .. } => Err(AbyssError::AssetNotReady(id)),
        }
    }

    /// The handles a spec's five texture ids name, refusing any that names nothing.
    fn resolve(&self, spec: &MaterialSpec) -> AbyssResult<MaterialTextures> {
        let slot = |id: u64| -> AbyssResult<Option<Handle<Image>>> {
            match id {
                NO_ASSET => Ok(None),
                id => Ok(Some(self.image(id)?)),
            }
        };

        Ok(MaterialTextures {
            base_color: slot(spec.base_color_texture)?,
            emissive: slot(spec.emissive_texture)?,
            metallic_roughness: slot(spec.metallic_roughness_texture)?,
            normal_map: slot(spec.normal_map_texture)?,
            occlusion: slot(spec.occlusion_texture)?,
        })
    }

    /// Gives a mesh a name, so something outside this process can refer to it.
    ///
    /// Only meshes: an image has a path and a material can be written down in full, but a generated
    /// mesh's id means nothing in another process, so a scene refers to it by a name whoever
    /// assembles the world supplies. The six names of the engine's primitives ([`crate::primitive`])
    /// are refused, so a scene naming one always means the engine's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] if no mesh has that id, and
    /// [`AbyssError::InvalidAssetName`] for an empty one or one of the engine's.
    pub fn name_mesh(&mut self, name: &str, id: u64) -> AbyssResult<()> {
        if name.is_empty() {
            return Err(AbyssError::InvalidAssetName("a mesh name cannot be empty".into()));
        }

        if crate::primitive::Primitive::named(name).is_some() {
            return Err(AbyssError::InvalidAssetName(format!(
                "'{name}' is the name of the engine's own mesh, which a scene finds it by"
            )));
        }

        if !self.meshes.contains(id) {
            return Err(self.meshes.missing(id));
        }

        // Renaming is allowed and the name it replaces stops meaning anything, which is the only
        // behavior that keeps the two maps agreeing with each other.
        if let Some(previous) = self.named_meshes.insert(id, name.to_owned()) {
            self.mesh_names.remove(&previous);
        }

        if let Some(displaced) = self.mesh_names.insert(name.to_owned(), id)
            && displaced != id
        {
            self.named_meshes.remove(&displaced);
        }

        Ok(())
    }

    /// The mesh a name refers to, if anything named one.
    pub fn mesh_by_name(&self, name: &str) -> Option<u64> {
        self.mesh_names.get(name).copied()
    }

    /// What a mesh is called, if anything named it.
    pub fn mesh_name(&self, id: u64) -> Option<&str> {
        self.named_meshes.get(&id).map(String::as_str)
    }

    /// The image of one of the engine's shapes, made and named the first time it is asked for and
    /// the same one after that; see [`crate::sprite::Shape`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn shape_image(
        &mut self,
        world: &mut World,
        shape: crate::sprite::Shape,
    ) -> AbyssResult<u64> {
        if let Some(made) = self.image_by_name(shape.name()) {
            // Let go of since, as a primitive's mesh can be, and still drawn: kept for good again.
            self.images.keep(made);
            return Ok(made);
        }

        let mut images =
            world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let handle = images.add(shape.image());

        // One unit across, as the engine's cube and quad are.
        if let Some(mut sheets) = world.get_resource_mut::<crate::sprite::sheet::SpriteSheets>() {
            sheets.name_made(handle.id(), shape.size().0 as f32);
        }

        let id = self.images.insert(handle);
        self.image_names.insert(shape.name().to_owned(), id);
        self.named_images.insert(id, shape.name().to_owned());
        Ok(id)
    }

    /// The image a name refers to, if one of the engine's shapes was made with it.
    pub fn image_by_name(&self, name: &str) -> Option<u64> {
        self.image_names.get(name).copied()
    }

    /// What an image is called: the name of the engine's shape it is, if it is one.
    pub fn image_name(&self, id: u64) -> Option<&str> {
        self.named_images.get(&id).map(String::as_str)
    }

    /// The id a caller holds for an image's handle, if the engine made or loaded it.
    pub fn image_id(&self, handle: &Handle<Image>) -> Option<u64> {
        self.images.id_of(handle.id())
    }

    /// Starts loading an image from a file and returns the id it will be known by.
    ///
    /// **It returns before the file is read:** `AssetServer::load` hands back a handle at once and
    /// reads on a task pool, so the id is usable at once (a material can reference it, an entity be
    /// spawned with it) while [`AssetRegistry::state`] says whether anything is in it. Blocking would
    /// stall a frame on a disk.
    ///
    /// The same path twice is the same id and one load, or there would be two of everything
    /// downstream: panel entries, GPU textures, and a thing unequal to itself.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset server, and
    /// [`AbyssError::InvalidAssetPath`] for a path that tries to leave the asset root.
    pub fn load_image(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        self.load_image_with(world, path, ImportSettings::NOTHING_SAID)
    }

    /// An image as something the registry loads for itself asks for it — a material file's — which
    /// adds no hold to one loaded already: the material holds it with a handle of its own.
    fn fetch_image(
        &mut self,
        world: &mut World,
        path: &str,
        settings: ImportSettings,
    ) -> AbyssResult<u64> {
        match self.loaded_images.get(path) {
            Some(&found) => Ok(found),
            None => self.load_image_with(world, path, settings),
        }
    }

    /// Starts loading an image, reading it the way the file says it should be read.
    ///
    /// Everything [`load_image`](Self::load_image) says holds, and the settings are the file's own
    /// rather than this caller's — see [`crate::import`] for why that distinction is what makes
    /// per-load settings safe here at all. Where the project has said how the file is read
    /// ([`use_image_settings`](Self::use_image_settings)), its source is read so whatever the
    /// caller gave, but for what its numbers are read as where the caller asked: a material's
    /// normal map is numbers whatever its file says.
    ///
    /// # Errors
    ///
    /// As [`load_image`](Self::load_image), plus [`AbyssError::InvalidImportSettings`] for a
    /// setting this build does not name.
    pub fn load_image_with(
        &mut self,
        world: &mut World,
        path: &str,
        settings: ImportSettings,
    ) -> AbyssResult<u64> {
        validate_path(path)?;

        // A 3D texture is never a flat image, here as in a built game, whose pack refuses it (see
        // `texture::read_bytes`): its source, a grid of slices, would be drawn as one picture.
        if self.imports.get(path).is_some_and(|imported| is_volume(&imported.settings)) {
            return Err(AbyssError::InvalidImage(format!(
                "{path} is imported as a 3D texture, which a Fog Volume draws; a material, a sprite \
                 or an interface draws a 2D one"
            )));
        }

        if let Some(&found) = self.loaded_images.get(path) {
            self.images.hold(found);
            return Ok(found);
        }

        // Read before anything is inserted, so a setting this build does not name costs the caller
        // an error rather than an id that names a load nobody asked for.
        settings.read()?;
        let color = settings.image()?.color;

        // A localized image, showing the file it is shown in now; see [`localized`].
        if let Some(file) = self.localized_file(world, path)? {
            return self.load_localized_image(world, path, &file, color);
        }

        // Imported into the project's cache: read at once, as it is, rather than the source. A
        // cubemap's import is a sky's, never drawn flat, and kept for its sky; see `flat_import`.
        if let Some(imported) = self.flat_import(path) {
            match self.read_import(world, &imported, color) {
                Ok(image) => {
                    let mut images = world
                        .get_resource_mut::<Assets<Image>>()
                        .ok_or(AbyssError::AssetsNotEnabled)?;
                    let handle = images.add(image);
                    let id = self.images.insert(handle);

                    self.loaded_images.insert(path.to_owned(), id);
                    self.paths.insert(id, path.to_owned());
                    self.asked_colors.insert(id, color);
                    self.from_imports.insert(id);
                    return Ok(id);
                }
                // The cache lost it, or something in it cannot be read: the source still can be,
                // and the editor imports it again when it sees the cache say otherwise.
                Err(_) => {
                    self.imports.remove(path);
                    crate::ui::sheet_image::imported(world, path, None);
                }
            }
        }

        // In a pack a built game reads, as its import: read at once, as an import is.
        if let Some(image) = self.packed_image(world, path, color)? {
            let mut images =
                world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
            let id = self.images.insert(images.add(image));

            self.loaded_images.insert(path.to_owned(), id);
            self.paths.insert(id, path.to_owned());
            self.asked_colors.insert(id, color);
            self.from_imports.insert(id);

            // Its slices beside it, cut as the project cut them.
            let named = format!("{path}{}", crate::sprite::sheet::PACKED);
            if let Some(slices) = self.packs.read(&named, EntryKind::SpriteSheet)?
                && world.contains_resource::<crate::sprite::sheet::SpriteSheets>()
            {
                let json = std::str::from_utf8(&slices).map_err(|_| {
                    AbyssError::InvalidPack(format!("the slices of {path} in a pack are not text"))
                })?;
                crate::sprite::sheet::use_sheet(world, path, Some(json))?;
            }
            return Ok(id);
        }

        // An image inside a model — its `#Texture0` — is its model's import's, which nothing has
        // landed yet: a handle to fill in as it lands, and nothing drawn until then. A model is
        // never read from its source, so Bevy's glTF loader is not asked; nor is a noise texture,
        // whose file is settings no loader reads.
        if path.contains('#') || crate::texture::is_noise(path) {
            let handle = world
                .get_resource::<Assets<Image>>()
                .ok_or(AbyssError::AssetsNotEnabled)?
                .reserve_handle();
            let id = self.images.insert(handle);

            self.loaded_images.insert(path.to_owned(), id);
            self.paths.insert(id, path.to_owned());
            self.asked_colors.insert(id, color);
            self.awaiting_images.insert(id);
            return Ok(id);
        }

        let server =
            world.get_resource::<AssetServer>().ok_or(AbyssError::AssetsNotEnabled)?.clone();

        let settings = match self.image_settings.get(path) {
            Some(&own) if color == ImportColor::AsFormat => own,
            Some(&own) => ImportSettings { color: color as u32, ..own },
            None => settings,
        };
        let handle: Handle<Image> = server
            .load_builder()
            .with_settings(move |loading: &mut ImageLoaderSettings| {
                // Infallible by now: `read` refused anything this build cannot name, here and as
                // the project said how the file is read, and the settings are `Copy`, so what the
                // closure holds is that same value.
                let _ = settings.apply_to_image(loading);
            })
            .load(crate::packages::to_bevy(path));

        let id = self.images.insert(handle);

        self.loaded_images.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        self.asked_colors.insert(id, color);
        Ok(id)
    }

    /// Says how the project's image at `path` is read, as its import settings say: every load of it
    /// from its source from now on reads it so, whoever asks — a sprite a scene names, a frame of
    /// a clip, a material file's slot — drawn with its own filter and wrap and its colors read as
    /// it says, where it has no import to read. What a game played from its folders tells its
    /// world of each image, before anything is loaded: an image read from its source already
    /// keeps how it was read. Nothing said forgets what was.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root, and
    /// [`AbyssError::InvalidImportSettings`] for settings this build does not name.
    pub fn use_image_settings(&mut self, path: &str, settings: ImportSettings) -> AbyssResult<()> {
        validate_path(path)?;
        settings.read()?;

        if settings.says_nothing() {
            self.image_settings.remove(path);
        } else {
            self.image_settings.insert(path.to_owned(), settings);
        }
        Ok(())
    }

    /// Says that the image at `path` has been imported into `artifact` with `settings`, so every
    /// load of the path reads the import — and the image already loaded from it, if one is, is the
    /// import from now on, under the id it has.
    ///
    /// # In place
    ///
    /// The image's handle is kept, so every material drawn with it draws the import without being
    /// told which. Each one using it is marked changed as well, because a material keeps the
    /// texture it was bound to until it is (see [`crate::paint::set_view_texture`] for the same
    /// thing found with a camera's texture), and an import is always a texture of its own; see
    /// [`crate::texture::read`].
    ///
    /// **A source still on its way is waited for.** Its load would land on top of the import, so
    /// an image still loading from its source is swapped at the first tick after it has landed.
    ///
    /// Called again for the same path with new settings, it reads the same import again: a change
    /// of filter or aniso is a change of sampler and needs no import.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root,
    /// [`AbyssError::InvalidImportSettings`] for settings this build does not name, and
    /// [`AbyssError::InvalidImage`] for an import that cannot be read, which leaves the path
    /// reading its source.
    pub fn use_imported(
        &mut self,
        world: &mut World,
        path: &str,
        artifact: &std::path::Path,
        settings: ImportSettings,
    ) -> AbyssResult<()> {
        validate_path(path)?;
        settings.read()?;

        let imported = Imported { artifact: artifact.to_owned(), settings };
        self.imports.insert(path.to_owned(), imported);

        // Its sky and its volume, first: neither import is ever a flat image's (see
        // `flat_import`), and one of another kind takes the sky or the volume drawn from the path
        // away.
        if let Some(&id) = self.loaded_cubemaps.get(path) {
            self.fill_cubemap(world, path, id);
        }
        if let Some(&id) = self.loaded_volumes.get(path) {
            self.fill_volume(world, path, id);
        }
        if self.flat_import(path).is_none() {
            if let Some(&id) = self.loaded_images.get(path) {
                let volume = is_volume(&settings);
                let kind = if volume {
                    "a 3D texture, which only a Fog Volume draws"
                } else {
                    "a Cubemap, which only a sky draws"
                };
                bevy_log::warn!(
                    "{path} is imported as {kind}: a material, a sprite or an interface drawing it \
                     is never given it"
                );

                // Its flat image emptied, as a built game never has one: its source, a grid of
                // slices, is no picture. Imported flat again, it is the import once more.
                if volume
                    && let Ok(handle) = self.image(id)
                    && let Some(mut images) = world.get_resource_mut::<Assets<Image>>()
                {
                    images.remove(handle.id());
                }
            }
            return Ok(());
        }

        if let Some(id) = self.loaded_images.get(path).copied()
            && let Err(why) = self.swap_import(world, id)
        {
            self.imports.remove(path);
            crate::ui::sheet_image::imported(world, path, None);
            return Err(why);
        }
        // And each localized image showing it, as it is now, and each image a sheet names that
        // could show it.
        self.show_localized_again(world, path);
        crate::ui::sheet_image::imported(world, path, Some((artifact, settings)));
        Ok(())
    }

    /// Says that the model at `path` has been imported into `artifact`, so every mesh of it is read
    /// out of the import from now on — each one already asked for too, in place, under the id it
    /// has — and every material of it is what the import says, at the next tick.
    ///
    /// # Off the main thread, and in place
    ///
    /// The meshes are read on Bevy's IO threads, all asked for of one file in a frame in one read,
    /// and each is put into the asset its id already names: every entity drawn with it draws the
    /// import without being told, and Bevy works out its bounds again as the asset changes
    /// (bevy_camera 0.19.1, `src/visibility/mod.rs:568-591`). One asked for before draws nothing
    /// until then: a model is never read from its source. Called again for the same path, as when
    /// the model is imported again with other settings, its meshes are read again, and its
    /// materials made what the new import says, but for one somebody has changed.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root or one naming a mesh
    /// in a file rather than the file, and [`AbyssError::InvalidMesh`] for an import whose tables
    /// cannot be read, which leaves the path as it was.
    pub fn use_imported_model(
        &mut self,
        path: &str,
        artifact: &std::path::Path,
    ) -> AbyssResult<()> {
        validate_path(path)?;
        if path.contains('#') {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` names a part of a file; an import is of the whole file"
            )));
        }

        crate::model::contents(artifact)?;
        self.model_imports.insert(path.to_owned(), artifact.to_owned());
        // Its materials made what the import says, at the next tick, which has the world.
        self.model_descriptions.remove(path);
        self.described_models.push(path.to_owned());
        // Its skins and clips read again, and every clip of it loaded changed in place.
        self.want_animation(path);

        let file = format!("{path}#");
        let loaded: Vec<(u64, String)> = self
            .loaded_meshes
            .iter()
            .filter_map(|(loaded, &id)| {
                loaded.strip_prefix(&file).map(|label| (id, label.to_owned()))
            })
            .collect();
        self.mesh_reads
            .entry(MeshFile::Imported(artifact.to_owned()))
            .or_default()
            .wanted
            .extend(loaded);
        Ok(())
    }

    /// Lands what has been read of imported models and sets off the reads asked for since; see
    /// [`use_imported_model`](Self::use_imported_model). Called at each tick.
    fn settle_meshes(&mut self, world: &mut World) {
        let mut read = Vec::new();
        for reads in self.mesh_reads.values_mut() {
            let done =
                reads.reading.as_mut().and_then(|(_, task)| bevy_tasks::futures::check_ready(task));
            if let Some(result) = done
                && let Some((asked, _)) = reads.reading.take()
            {
                read.push((asked, result));
            }
        }

        for (asked, result) in read {
            match result {
                Ok(meshes) => {
                    let mut meshes: HashMap<String, AbyssResult<Mesh>> =
                        meshes.into_iter().collect();
                    for (id, label) in asked {
                        match meshes.remove(&label) {
                            Some(Ok(mesh)) => self.land_mesh(world, id, mesh),
                            Some(Err(why)) => self.mesh_unread(id, &why),
                            None => self.mesh_unread(id, &AbyssError::InvalidMesh(label)),
                        }
                    }
                }
                Err(why) => {
                    for (id, _) in asked {
                        self.mesh_unread(id, &why);
                    }
                }
            }
        }

        // A read for each file with something asked of it and none on its way already: what is
        // asked meanwhile waits for the next, so a file imported again is read again whole.
        let Some(pool) = bevy_tasks::IoTaskPool::try_get() else {
            return;
        };
        for (file, reads) in &mut self.mesh_reads {
            if reads.reading.is_some() || reads.wanted.is_empty() {
                continue;
            }

            // Each mesh once, however many times it was asked for before the read set off.
            let mut asked = std::mem::take(&mut reads.wanted);
            asked.sort_by_key(|(id, _)| *id);
            asked.dedup_by_key(|(id, _)| *id);
            let labels: Vec<String> = asked.iter().map(|(_, label)| label.clone()).collect();
            let task = match file {
                MeshFile::Imported(artifact) => {
                    let artifact = artifact.clone();
                    pool.spawn(async move { crate::model::read_meshes(&artifact, &labels) })
                }
                // The pack's entry read on the IO thread too, made whole there, and its meshes
                // read out of it as out of a file.
                MeshFile::Packed(name) => {
                    let found =
                        self.packs.named(name).map(|(pack, entry)| (pack.clone(), entry.clone()));
                    let name = name.clone();
                    pool.spawn(async move {
                        let (pack, entry) = found.ok_or_else(|| {
                            AbyssError::InvalidMesh(format!("{name} is in no pack mounted now"))
                        })?;
                        let bytes = pack.read(&entry)?;
                        crate::model::read_meshes_from(std::path::Path::new(&name), bytes, &labels)
                    })
                }
            };
            reads.reading = Some((asked, task));
        }
    }

    /// Puts mesh `id`'s import in place.
    fn land_mesh(&mut self, world: &mut World, id: u64, mesh: Mesh) {
        let Ok(handle) = self.mesh(id) else {
            return;
        };
        let Some(mut meshes) = world.get_resource_mut::<Assets<Mesh>>() else {
            return;
        };

        match meshes.insert(handle.id(), mesh) {
            Ok(_) => {
                self.reading_meshes.remove(&id);
                self.failed_meshes.remove(&id);
                self.from_imports.insert(id);
            }
            Err(why) => self.mesh_unread(id, &AbyssError::InvalidMesh(why.to_string())),
        }
    }

    /// Says a mesh's import could not be read: one with nothing read yet has failed, and one read
    /// from an import before keeps what it was.
    fn mesh_unread(&mut self, id: u64, why: &AbyssError) {
        let path = self.paths.get(&id).map_or("a mesh", String::as_str);
        bevy_log::warn!(
            "{path} could not be read from its import, so {}: {why}",
            if self.reading_meshes.contains(&id) {
                "it is not drawn"
            } else {
                "it is drawn as it was"
            }
        );

        if self.reading_meshes.remove(&id) {
            self.failed_meshes.insert(id);
        }
    }

    /// Swaps any image whose import landed while its source was still being read, now that the
    /// source has, and lands what has been read of imported models. Called at each tick.
    pub fn settle_imports(&mut self, world: &mut World) {
        self.settle_meshes(world);
        self.settle_animations(world);
        self.settle_frames(world);
        self.settle_audio(world);
        self.settle_controllers(world);
        self.settle_localized(world);

        for model in std::mem::take(&mut self.described_models) {
            self.describe_materials(world, &model);
        }

        let waiting: Vec<u64> = self.waiting_imports.keys().copied().collect();

        for id in waiting {
            let Ok(handle) = self.image(id) else {
                self.waiting_imports.remove(&id);
                continue;
            };

            if source_loading(world, &handle) {
                continue;
            }

            if let Some(image) = self.waiting_imports.remove(&id) {
                // Read already, when it landed: what is left cannot fail but for a world with no
                // images, which has nothing to draw it with either.
                let _ = self.land_import(world, id, &handle, image);
            }
        }
    }

    /// An import read as an image, its numbers read as `color` asks or as it was imported.
    ///
    /// Its compressed formats are the ones the GPU says it samples, which Bevy's renderer records
    /// beside its device as it starts (bevy_render 0.19.1, `src/settings.rs:192-200`). A world with
    /// no renderer has no GPU to refuse one, and reads them all: the `NONE` it records for Bevy's
    /// loader is only for want of a device to ask (see `crate::render`).
    fn read_import(
        &self,
        world: &World,
        imported: &Imported,
        color: ImportColor,
    ) -> AbyssResult<Image> {
        let (srgb, sampler, formats) = Self::import_reading(world, imported.settings, color)?;
        crate::texture::read(&imported.artifact, srgb, sampler, formats)
    }

    /// How an import made with `settings` is read when `color` is asked for: whether its colors
    /// are sRGB, how it is sampled, and which compressed formats the GPU takes.
    fn import_reading(
        world: &World,
        settings: ImportSettings,
        color: ImportColor,
    ) -> AbyssResult<(bool, bevy_image::ImageSamplerDescriptor, CompressedImageFormats)> {
        let wanted = settings.image()?;
        let srgb = match color {
            ImportColor::AsFormat => wanted.srgb(),
            ImportColor::Srgb => true,
            ImportColor::Linear => false,
        };
        let formats = if world.contains_resource::<RenderDevice>() {
            world
                .get_resource::<CompressedImageFormatSupport>()
                .map_or(CompressedImageFormats::NONE, |support| support.0)
        } else {
            CompressedImageFormats::all()
        };

        Ok((srgb, wanted.sampler(), formats))
    }

    /// What `path` is imported as in the project's cache, for what draws it as a flat image: none
    /// for a cubemap's import, which is a sky's six faces, or a 3D texture's. It stays in
    /// [`imports`](Self) for the sky or the volume; a flat image's load of the path reads its
    /// source instead.
    fn flat_import(&self, path: &str) -> Option<Imported> {
        self.imports
            .get(path)
            .filter(|imported| {
                imported.settings.image().map(|wanted| wanted.texture_type)
                    != Ok(crate::import::ImportTextureType::Cubemap)
                    && !is_volume(&imported.settings)
            })
            .cloned()
    }

    /// Starts loading the cubemap the image at `path` is imported as, a sky's six faces, and
    /// returns the id it is known by: its own, apart from the flat image the same path is, so a
    /// material drawing the file and a sky drawing its cubemap never take each other's texture.
    ///
    /// **Only an import is read**: the one in the project's cache, or a pack's, at once; one made
    /// later, or made again, as it lands ([`use_imported`](Self::use_imported)). A source is a flat
    /// image, never read for it, so until a cubemap is in hand, or where the import is of another
    /// Texture Type, the id names nothing in the world and nothing is drawn with it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world, and
    /// [`AbyssError::InvalidAssetPath`] for a path that tries to leave the asset root.
    pub fn load_cubemap(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        validate_path(path)?;
        if let Some(&found) = self.loaded_cubemaps.get(path) {
            self.images.hold(found);
            return Ok(found);
        }

        let images = world.get_resource::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let handle = images.reserve_handle();
        let lights = [images.reserve_handle(), images.reserve_handle()];
        if let Some(mut kept) = world.get_resource_mut::<crate::skybox::SkyLights>() {
            kept.keep(&handle, lights.clone());
        }
        let id = self.images.insert(handle);
        self.loaded_cubemaps.insert(path.to_owned(), id);
        self.sky_lights.insert(id, lights);
        self.paths.insert(id, path.to_owned());
        self.fill_cubemap(world, path, id);
        Ok(id)
    }

    /// Whether image `id` is a cubemap [`load_cubemap`](Self::load_cubemap) gave.
    pub fn is_cubemap(&self, id: u64) -> bool {
        self.loaded_cubemaps.values().any(|&found| found == id)
    }

    /// Starts loading the 3D texture the image at `path` is imported as, and returns the id it is
    /// known by: its own, apart from the flat image the same path is, as a cubemap's is
    /// ([`load_cubemap`](Self::load_cubemap)), so a material drawing the file and a fog volume
    /// drawing its slices never take each other's texture.
    ///
    /// **Only an import is read**, the project cache's or a pack's, as for a cubemap: a source is a
    /// flat picture of a grid of slices, never read for it, so until a 3D texture is in hand, or
    /// where the import is a flat one, the id names nothing in the world and nothing is drawn with
    /// it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world, and
    /// [`AbyssError::InvalidAssetPath`] for a path that tries to leave the asset root.
    pub fn load_volume(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        validate_path(path)?;
        if let Some(&found) = self.loaded_volumes.get(path) {
            self.images.hold(found);
            return Ok(found);
        }

        let images = world.get_resource::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let handle = images.reserve_handle();
        let id = self.images.insert(handle);
        self.loaded_volumes.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        self.fill_volume(world, path, id);
        Ok(id)
    }

    /// Whether image `id` is a 3D texture [`load_volume`](Self::load_volume) gave.
    pub fn is_volume(&self, id: u64) -> bool {
        self.loaded_volumes.values().any(|&found| found == id)
    }

    /// Puts what `path` is imported as into 3D texture `id` where it is one, and empties it where
    /// there is no import or the import is flat, which the log says.
    fn fill_volume(&mut self, world: &mut World, path: &str, id: u64) {
        let Ok(handle) = self.image(id) else {
            return;
        };
        let read = match self.imports.get(path) {
            Some(imported) => Self::import_reading(world, imported.settings, ImportColor::AsFormat)
                .and_then(|(srgb, sampler, formats)| {
                    crate::texture::read_volume(&imported.artifact, srgb, sampler, formats)
                })
                .map(Some),
            None => self.packed_volume(world, path),
        };

        let Some(mut images) = world.get_resource_mut::<Assets<Image>>() else {
            return;
        };
        match read {
            Ok(Some(image)) => {
                let _ = images.insert(handle.id(), image);
            }
            Ok(None) => {
                images.remove(handle.id());
            }
            Err(why) => {
                images.remove(handle.id());
                bevy_log::warn!("{path} fills no volume: {why}");
            }
        }
    }

    /// The 3D texture a pack mounted holds at `path`; `None` where no pack holds the path.
    fn packed_volume(&self, world: &World, path: &str) -> AbyssResult<Option<Image>> {
        let Some(bytes) = self.packs.read(path, EntryKind::Image)? else {
            return Ok(None);
        };
        let (imported, ktx2) = crate::pack::image_of(path, &bytes)?;
        let (srgb, sampler, formats) =
            Self::import_reading(world, imported, ImportColor::AsFormat)?;
        crate::texture::read_volume_bytes(std::path::Path::new(path), ktx2, srgb, sampler, formats)
            .map(Some)
    }

    /// Puts what `path` is imported as into cubemap `id` where it is a cube, and the light its sky
    /// gives into that light's two cubes; and empties them where there is no import, or the import
    /// is of another Texture Type, which the log says.
    fn fill_cubemap(&mut self, world: &mut World, path: &str, id: u64) {
        let Ok(handle) = self.image(id) else {
            return;
        };
        let (read, lit) = match self.imports.get(path) {
            Some(imported) => {
                let reading = Self::import_reading(world, imported.settings, ImportColor::AsFormat);
                let read = reading.clone().and_then(|(_, sampler, formats)| {
                    crate::texture::read_cube(&imported.artifact, sampler, formats)
                });
                let lit = reading.and_then(|(_, _, formats)| {
                    let [diffuse, specular] = crate::texture::light_maps_of(&imported.artifact);
                    let light = |at: &std::path::Path| {
                        crate::texture::read_cube(at, ImageSamplerDescriptor::linear(), formats)
                    };
                    Ok([light(&diffuse)?, light(&specular)?])
                });
                (read.map(Some), lit.map(Some))
            }
            None => (self.packed_cube(world, path), self.packed_light(world, path)),
        };

        let lights = self.sky_lights.get(&id).cloned();
        let sky = matches!(read, Ok(Some(_)));
        let Some(mut images) = world.get_resource_mut::<Assets<Image>>() else {
            return;
        };
        match read {
            Ok(Some(image)) => {
                let _ = images.insert(handle.id(), image);
            }
            Ok(None) => {
                images.remove(handle.id());
            }
            Err(why) => {
                images.remove(handle.id());
                bevy_log::warn!("{path} draws no sky: {why}");
            }
        }

        let Some(lights) = lights else {
            return;
        };
        match lit {
            Ok(Some(maps)) => {
                for (light, map) in lights.iter().zip(maps) {
                    let _ = images.insert(light.id(), map);
                }
            }
            failed => {
                for light in &lights {
                    images.remove(light.id());
                }
                // Where the sky was read, the light beside it was not: why the sky's own log says.
                if let (true, Err(why)) = (sky, failed) {
                    bevy_log::warn!("{path} lights nothing: {why}");
                }
            }
        }
    }

    /// The cubemap a pack mounted holds at `path`; `None` where no pack holds the path.
    fn packed_cube(&self, world: &World, path: &str) -> AbyssResult<Option<Image>> {
        let Some(bytes) = self.packs.read(path, EntryKind::Image)? else {
            return Ok(None);
        };
        let (imported, ktx2) = crate::pack::image_of(path, &bytes)?;
        let (_, sampler, formats) = Self::import_reading(world, imported, ImportColor::AsFormat)?;
        crate::texture::read_cube_bytes(std::path::Path::new(path), ktx2, sampler, formats)
            .map(Some)
    }

    /// The light a pack mounted holds beside the cubemap at `path`, its diffuse cube and its
    /// specular one; `None` where no pack holds the path's light.
    fn packed_light(&self, world: &World, path: &str) -> AbyssResult<Option<[Image; 2]>> {
        let mut maps = Vec::with_capacity(2);
        for suffix in crate::texture::LIGHT_SUFFIXES {
            let entry = format!("{path}{suffix}");
            let Some(bytes) = self.packs.read(&entry, EntryKind::Image)? else {
                return Ok(None);
            };
            let (imported, ktx2) = crate::pack::image_of(&entry, &bytes)?;
            let (_, _, formats) = Self::import_reading(world, imported, ImportColor::AsFormat)?;
            maps.push(crate::texture::read_cube_bytes(
                std::path::Path::new(&entry),
                ktx2,
                ImageSamplerDescriptor::linear(),
                formats,
            )?);
        }
        Ok(maps.try_into().ok())
    }

    /// The image a pack mounted holds at `path`, read as its import is, its numbers read as `color`
    /// asks; `None` where no pack holds one.
    fn packed_image(
        &self,
        world: &World,
        path: &str,
        color: ImportColor,
    ) -> AbyssResult<Option<Image>> {
        let Some(bytes) = self.packs.read(path, EntryKind::Image)? else {
            return Ok(None);
        };
        let (imported, ktx2) = crate::pack::image_of(path, &bytes)?;
        let (srgb, sampler, formats) = Self::import_reading(world, imported, color)?;
        crate::texture::read_bytes(std::path::Path::new(path), ktx2, srgb, sampler, formats)
            .map(Some)
    }

    /// Makes image `id` its import, in place; or, its source still being read, reads the import
    /// now — so one that cannot be read is refused now — and keeps it until the source has landed.
    fn swap_import(&mut self, world: &mut World, id: u64) -> AbyssResult<()> {
        self.waiting_imports.remove(&id);

        let Some(path) = self.paths.get(&id).cloned() else {
            return Ok(());
        };
        let Some(imported) = self.flat_import(&path) else {
            return Ok(());
        };
        let handle = self.image(id)?;

        let color = self.asked_colors.get(&id).copied().unwrap_or_default();
        let image = self.read_import(world, &imported, color)?;

        if source_loading(world, &handle) {
            self.waiting_imports.insert(id, image);
            return Ok(());
        }

        self.land_import(world, id, &handle, image)
    }

    /// Puts an import's image in place of image `id`'s, and has everything drawn with it bound
    /// to it again.
    fn land_import(
        &mut self,
        world: &mut World,
        id: u64,
        handle: &Handle<Image>,
        image: Image,
    ) -> AbyssResult<()> {
        world
            .get_resource_mut::<Assets<Image>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .insert(handle.id(), image)
            .map_err(|error| AbyssError::InvalidImage(format!("image {id}: {error}")))?;
        self.from_imports.insert(id);
        self.awaiting_images.remove(&id);

        rebind_users(world, handle.id());
        Ok(())
    }

    /// Starts loading a mesh from a file and returns the id it will be known by.
    ///
    /// A loaded mesh is an ordinary mesh: the same list, id range and attach command as one built
    /// from vertex data.
    ///
    /// # The path names a primitive, not a file
    ///
    /// A glTF holds scenes, nodes, meshes, materials and textures, so the path has a label naming the
    /// piece, `models/pyramid.gltf#Mesh0/Primitive0`: Bevy's sub-asset syntax (bevy_gltf 0.19.1,
    /// `src/label.rs:75`). **A Bevy primitive is what this engine calls a mesh:** a glTF mesh may have a
    /// primitive per material, and a `Mesh3d` draws one.
    ///
    /// # It returns before the mesh is read
    ///
    /// As [`load_image`](Self::load_image): the id is usable at once, and Bevy draws nothing for it
    /// until it is read out of its model's import. **A model is never read from its source**, so one
    /// asked for before its import is told of ([`use_imported_model`](Self::use_imported_model))
    /// waits, and one whose file is not under the asset root has failed; [`state`](Self::state) says
    /// which.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset server, and
    /// [`AbyssError::InvalidAssetPath`] for a path that tries to leave the asset root.
    pub fn load_mesh(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        self.load_mesh_with(world, path, ImportSettings::NOTHING_SAID)
    }

    /// Starts loading a mesh, reading the file the way the file says it should be read.
    ///
    /// Everything [`load_mesh`](Self::load_mesh) says holds. A model's settings are its import's,
    /// which was made as they say ([`crate::model::import`]), so they change nothing here and are
    /// only read.
    ///
    /// # Errors
    ///
    /// As [`load_mesh`](Self::load_mesh), plus [`AbyssError::InvalidImportSettings`] for a setting
    /// this build does not name.
    pub fn load_mesh_with(
        &mut self,
        world: &mut World,
        path: &str,
        settings: ImportSettings,
    ) -> AbyssResult<u64> {
        validate_path(path)?;

        if let Some(&found) = self.loaded_meshes.get(path) {
            self.meshes.hold(found);
            return Ok(found);
        }

        settings.read()?;

        // Imported into the project's cache: a handle to fill in, and its mesh read out of the
        // import on Bevy's IO threads, with whatever else is asked for of the same file this frame.
        let (file, label) = path.split_once('#').unwrap_or((path, ""));
        if let Some(artifact) = self.model_imports.get(file).cloned() {
            let handle = world
                .get_resource::<Assets<Mesh>>()
                .ok_or(AbyssError::AssetsNotEnabled)?
                .reserve_handle();
            let id = self.meshes.insert(handle);

            self.loaded_meshes.insert(path.to_owned(), id);
            self.paths.insert(id, path.to_owned());
            self.reading_meshes.insert(id);
            self.mesh_reads
                .entry(MeshFile::Imported(artifact))
                .or_default()
                .wanted
                .push((id, label.to_owned()));
            self.want_skins(file);
            return Ok(id);
        }

        // In a pack a built game reads, as its import: read on Bevy's IO threads, as an import is.
        if matches!(self.packs.named(file), Some((_, entry)) if entry.kind == EntryKind::Mesh) {
            let handle = world
                .get_resource::<Assets<Mesh>>()
                .ok_or(AbyssError::AssetsNotEnabled)?
                .reserve_handle();
            let id = self.meshes.insert(handle);

            self.loaded_meshes.insert(path.to_owned(), id);
            self.paths.insert(id, path.to_owned());
            self.reading_meshes.insert(id);
            self.mesh_reads
                .entry(MeshFile::Packed(file.to_owned()))
                .or_default()
                .wanted
                .push((id, label.to_owned()));
            self.want_skins(file);
            return Ok(id);
        }

        // Not imported yet: a handle to fill in as its model's import lands
        // ([`use_imported_model`](Self::use_imported_model) reads every mesh asked for of the file),
        // and nothing drawn until then. A model is never read from its source, so Bevy's glTF
        // loader is not asked. One whose file is not under the asset root has failed.
        let handle = world
            .get_resource::<Assets<Mesh>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .reserve_handle();
        let id = self.meshes.insert(handle);

        self.loaded_meshes.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        if self.on_disk(file) {
            self.reading_meshes.insert(id);
        } else {
            bevy_log::warn!("{path} is not drawn: {file} is not under the asset root");
            self.failed_meshes.insert(id);
        }
        Ok(id)
    }

    /// Starts loading a material from a file and returns the id it will be known by.
    ///
    /// A loaded material is an ordinary material: the same list, id range and attach command as one
    /// created from a [`MaterialSpec`].
    ///
    /// **The engine describes what the file says and builds the material from that**, not from
    /// Bevy's own conversion, so what the engine says of a surface and what it draws are one value
    /// that a scene file, an inspector and the renderer cannot disagree on; what the spec cannot hold
    /// is lost (see [`MaterialSpec`]).
    ///
    /// # The path names a material inside a model
    ///
    /// `models/pyramid.gltf#Material0`, the same upstream syntax as a mesh's (bevy_gltf 0.19.1,
    /// `src/label.rs:80`): what the model's import in the project's cache says of it
    /// ([`crate::model::scene`]), as the model's prefab draws it. **A model is never read from its
    /// source.**
    ///
    /// # It returns before the import has landed
    ///
    /// The id is usable at once; until the import lands the surface is Bevy's default white, and it
    /// becomes what the import says at the next tick, and again at each reimport. [`state`](Self::state)
    /// says which, and [`material_spec`](Self::material_spec) refuses to describe the placeholder.
    ///
    /// # Or a material file of the game's own
    ///
    /// `materials/red.mat`, naming the shader it runs (Bevy's own surface or one in the game's
    /// `shaders` folder) and its values; see [`material_file`]. Read at once, as a shader is; one
    /// running a shader is of [`AssetKind::ShaderMaterial`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset server, and
    /// [`AbyssError::InvalidAssetPath`] for a path that tries to leave the asset root, or that names
    /// neither a material file nor a model's material; for a material file,
    /// [`AbyssError::InvalidMaterial`] for one that cannot be read or says what cannot be, and the
    /// errors of loading the shader it names.
    pub fn load_material(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        self.load_material_with(world, path, ImportSettings::NOTHING_SAID)
    }

    /// Starts loading a material, reading the file the way the file says it should be read.
    ///
    /// Everything [`load_material`](Self::load_material) says holds. **No setting a material
    /// carries changes a material**, and the settings are passed anyway, as a mesh of the same
    /// model is asked for; they are only read.
    ///
    /// # Errors
    ///
    /// As [`load_material`](Self::load_material), plus [`AbyssError::InvalidImportSettings`] for a
    /// setting this build does not name.
    pub fn load_material_with(
        &mut self,
        world: &mut World,
        path: &str,
        settings: ImportSettings,
    ) -> AbyssResult<u64> {
        validate_path(path)?;

        if let Some(&found) = self.loaded_materials.get(path) {
            // One standing for a file that was not there is the file's once it is back, and
            // otherwise the file is missing, as a load of it would say.
            if self.missing_materials.contains(&found) {
                let back = self.reload_material(world, path)?.unwrap_or(found);
                if self.missing_materials.contains(&back) {
                    return Err(AbyssError::InvalidMaterial(format!("`{path}` is not there")));
                }
                self.hold_material(back);
                return Ok(back);
            }
            self.materials.hold(found);
            return Ok(found);
        }

        // A material file of the game's own, which the engine reads itself, and no setting
        // touches; see `material_file`. In a pack a built game reads, it is packed.
        if material_file::is_material_file(path) {
            if let Some(bytes) = self.packs.read(path, EntryKind::Material)? {
                let id = self.load_packed_material(world, &bytes)?;
                self.loaded_materials.insert(path.to_owned(), id);
                self.paths.insert(id, path.to_owned());
                return Ok(id);
            }

            return self.load_material_file(world, path);
        }

        settings.read()?;

        let Some((model, label)) = path.split_once('#') else {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` is neither a material file nor a model's material, `models/x.gltf#Material0`"
            )));
        };

        // A model's material its Materials section draws as a material file of the project's,
        // packed in its place by the build, as the model's prefab draws it.
        if let Some(bytes) = self.packs.read(path, EntryKind::Material)? {
            let id = self.load_packed_material(world, &bytes)?;
            self.loaded_materials.insert(path.to_owned(), id);
            self.paths.insert(id, path.to_owned());
            return Ok(id);
        }

        // The placeholder is Bevy's default material rather than anything of the engine's, so a
        // surface that is still loading looks like an unset surface rather than like a mistake.
        let handle = world
            .get_resource_mut::<Assets<StandardMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .add(StandardMaterial::default());
        let id = self.materials.insert(handle);

        self.loaded_materials.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        let packed = self.packed_description(model).is_some();
        let arrival = if packed || self.on_disk(model) {
            Arrival::Waiting
        } else {
            bevy_log::warn!("{path} is drawn white: {model} is not under the asset root");
            Arrival::Failed
        };
        self.material_sources.insert(
            id,
            MaterialSource::Imported { model: model.to_owned(), label: label.to_owned(), arrival },
        );

        // Its import landed already, or its description is packed: what it says, at once.
        if packed || self.model_imports.contains_key(model) {
            self.describe_material(world, id);
        }
        Ok(id)
    }

    /// Makes every material of `model` that is still the import's what its import says now.
    fn describe_materials(&mut self, world: &mut World, model: &str) {
        let ids: Vec<u64> = self
            .material_sources
            .iter()
            .filter(|(_, source)| {
                matches!(source, MaterialSource::Imported { model: of, .. } if of == model)
            })
            .map(|(&id, _)| id)
            .collect();

        for id in ids {
            self.describe_material(world, id);
        }
    }

    /// Makes material `id` what its model's import says, its textures asked for as the model's
    /// prefab names them; or failed, for an import with no material of its label or one that cannot
    /// be read, which leaves the surface as it was.
    fn describe_material(&mut self, world: &mut World, id: u64) {
        let Some(MaterialSource::Imported { model, label, .. }) =
            self.material_sources.get(&id).cloned()
        else {
            return;
        };

        let spec = self.model_description(&model).and_then(|described| {
            // What a primitive the file gives no material is drawn with, as the prefab draws it.
            if label == "DefaultMaterial" {
                return Some(MaterialSpec::default());
            }
            let material = described.materials.iter().find(|material| material.label == label)?;
            Some(self.imported_spec(world, &model, &described, material))
        });

        let arrival = match spec.map(|spec| (spec, self.resolve(&spec))) {
            Some((spec, Ok(textures))) => {
                if let Ok(built) = spec.build(textures)
                    && let Ok(handle) = self.material(id)
                    && let Some(mut materials) =
                        world.get_resource_mut::<Assets<StandardMaterial>>()
                    && let Some(mut slot) = materials.get_mut(&handle)
                {
                    *slot = built;
                }
                Arrival::Described(spec)
            }
            _ => {
                bevy_log::warn!("{model}#{label} is not in its import, so it is drawn white");
                Arrival::Failed
            }
        };

        self.material_sources.insert(id, MaterialSource::Imported { model, label, arrival });
    }

    /// What an imported model's import says of it, read once each time it lands; none for an
    /// import that cannot be read.
    fn model_description(&mut self, model: &str) -> Option<Arc<crate::model::scene::Description>> {
        if let Some(found) = self.model_descriptions.get(model) {
            return Some(found.clone());
        }

        // A built game's, which no import is told of: as the build packed it.
        if !self.model_imports.contains_key(model) {
            let json = self.packed_description(model)?;
            let Some(described) = crate::model::scene::Description::from_json(&json) else {
                bevy_log::warn!("{model}'s packed description cannot be read");
                return None;
            };
            let described = Arc::new(described);
            self.model_descriptions.insert(model.to_owned(), described.clone());
            return Some(described);
        }

        let artifact = crate::model::description_of(self.model_imports.get(model)?);
        let read = std::fs::read_to_string(&artifact)
            .ok()
            .and_then(|json| crate::model::scene::Description::from_json(&json));
        let Some(described) = read else {
            bevy_log::warn!(
                "{model}'s import says nothing that can be read: {}",
                artifact.display()
            );
            return None;
        };

        let described = Arc::new(described);
        self.model_descriptions.insert(model.to_owned(), described.clone());
        Some(described)
    }

    /// A model's description as a mounted pack holds it, JSON; none where no pack does.
    fn packed_description(&self, model: &str) -> Option<String> {
        let name = format!("{model}{}", crate::pack::MODEL_DESCRIPTION);
        let bytes = self.packs.read(&name, EntryKind::ModelDescription).ok()??;
        String::from_utf8(bytes).ok()
    }

    /// One of a model's materials as the engine says a surface: its numbers as the import has
    /// them, and each texture it names asked for.
    fn imported_spec(
        &mut self,
        world: &mut World,
        model: &str,
        described: &crate::model::scene::Description,
        material: &crate::model::scene::Material,
    ) -> MaterialSpec {
        use crate::model::scene::Alpha;

        let [red, green, blue] = material.emissive;
        let mut texture = |index: Option<usize>| {
            index
                .and_then(|index| described.textures.get(index))
                .and_then(|texture| self.model_texture(world, model, texture))
                .unwrap_or(NO_ASSET)
        };

        MaterialSpec {
            base_color: material.base_color,
            emissive: [red, green, blue, 1.0],
            metallic: material.metallic,
            perceptual_roughness: material.roughness,
            alpha_cutoff: material.alpha_cutoff,
            tiling: material.tiling,
            offset: material.offset,
            unlit: u32::from(material.unlit),
            double_sided: u32::from(material.double_sided),
            alpha_mode: match material.alpha {
                Alpha::Opaque => AlphaKind::Opaque,
                Alpha::Mask => AlphaKind::Mask,
                Alpha::Blend => AlphaKind::Blend,
            } as u32,
            base_color_texture: texture(material.base_color_texture),
            emissive_texture: texture(material.emissive_texture),
            metallic_roughness_texture: texture(material.metallic_roughness_texture),
            normal_map_texture: texture(material.normal_texture),
            occlusion_texture: texture(material.occlusion_texture),
            ..MaterialSpec::default()
        }
    }

    /// The image one of a model's textures is, asked for as the model's prefab names it: one the
    /// model carries by the model's path and its label, `models/x.gltf#Texture0`, and one beside
    /// the model by its own path; none for one the import could not make or outside the asset root.
    fn model_texture(
        &mut self,
        world: &mut World,
        model: &str,
        texture: &crate::model::scene::Texture,
    ) -> Option<u64> {
        let path = match &texture.file {
            None if texture.problem.is_none() => format!("{model}#{}", texture.label),
            None => return None,
            Some(file) => beside(model, file)?,
        };
        self.fetch_image(world, &path, ImportSettings::NOTHING_SAID).ok()
    }

    /// The handle an image id names.
    pub fn image(&self, id: u64) -> AbyssResult<Handle<Image>> {
        self.images.handle(id)
    }

    /// Makes an image from 8-bit RGBA pixels and returns the id it is known by.
    ///
    /// A picture a game draws itself — a minimap, a noise texture, a color ramp — rather than one
    /// it reads off a disk. It is an ordinary image: a material's texture slot takes its id, and
    /// [`update_image`](Self::update_image) changes it in place for everything using it.
    ///
    /// # Errors
    ///
    /// As [`image_from_pixels`], and [`AbyssError::AssetsNotEnabled`] with no asset collections in
    /// the world.
    pub fn create_image(
        &mut self,
        world: &mut World,
        width: u32,
        height: u32,
        pixels: &[u8],
        color: ImageColor,
    ) -> AbyssResult<u64> {
        let image = image_from_pixels(width, height, pixels, color)?;
        let mut images =
            world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;

        Ok(self.images.insert(images.add(image)))
    }

    /// Gives an image new pixels, in place, for every material using it.
    ///
    /// The size may change. **What the pixels are stays what the image was**: sRGB stays sRGB and
    /// linear stays linear, because the materials using it already treat it as one or the other.
    ///
    /// **An image read out of a file stops being that file's**, as a material does when it is
    /// changed: its path is dropped, so a scene does not name a file that no longer says what the
    /// image is, and loading the file again gives a fresh image.
    ///
    /// # Errors
    ///
    /// As [`image_from_pixels`]; [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`]
    /// for an id that names no image; and [`AbyssError::AssetNotReady`] for one still being read
    /// off a disk, whose bytes would land on top of the new ones a frame later.
    pub fn update_image(
        &mut self,
        world: &mut World,
        id: u64,
        width: u32,
        height: u32,
        pixels: &[u8],
    ) -> AbyssResult<()> {
        let handle = self.image(id)?;
        let mut images =
            world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;

        let (color, sampler) = match images.get(&handle) {
            Some(image) if image.texture_descriptor.format.is_srgb() => {
                (ImageColor::Srgb, image.sampler.clone())
            }
            Some(image) => (ImageColor::Linear, image.sampler.clone()),
            None => return Err(AbyssError::AssetNotReady(id)),
        };

        // Built before anything is changed, so pixels of the wrong length leave the image as it was.
        // Drawn as it was: as it was told to be, mipmaps made of the new pixels, or with the sampler
        // it had, a file's point filter kept.
        let mut image = image_from_pixels(width, height, pixels, color)?;
        match self.image_samplings.get(&id) {
            Some(sampling) => image = sampling.apply(image)?,
            None => image.sampler = sampler,
        }

        // `get_mut` rather than `insert`, for the reason a material is changed that way: every
        // material using the image holds this handle, and it has to keep naming the same asset.
        if let Some(mut slot) = images.get_mut(&handle) {
            *slot = image;
        }

        // And each of those marked changed, as for an import: a material keeps the texture it was
        // bound to until it is, so the new pixels would otherwise never be drawn.
        rebind_users(world, handle.id());
        self.forget_path(id);
        Ok(())
    }

    /// Tells an image made from pixels how to be drawn: its filter, wrap and anisotropy, and
    /// mipmaps made of its pixels — kept for every pixels [`update_image`](Self::update_image)
    /// gives it after.
    ///
    /// # Errors
    ///
    /// As [`ImageSampling`] says; [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`]
    /// for an id that names no image; [`AbyssError::AssetNotReady`] for one still being read off a
    /// disk; and [`AbyssError::InvalidImage`] for one not made from pixels, a file's, whose sampler
    /// and mipmaps its import settings say.
    pub fn set_image_sampling(
        &mut self,
        world: &mut World,
        id: u64,
        sampling: ImageSampling,
    ) -> AbyssResult<()> {
        let handle = self.image(id)?;
        let mut images =
            world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let Some(image) = images.get(&handle) else {
            return Err(AbyssError::AssetNotReady(id));
        };

        let format = image.texture_descriptor.format;
        if !matches!(format, TextureFormat::Rgba8UnormSrgb | TextureFormat::Rgba8Unorm)
            || self.paths.contains_key(&id)
        {
            return Err(AbyssError::InvalidImage(format!(
                "image {id} was read from a file, whose import settings say how it is drawn; only an image made from pixels is told"
            )));
        }

        // Made again from its own pixels, the top level of what it holds.
        let (width, height) = (image.width(), image.height());
        let own = (width as usize) * (height as usize) * 4;
        let pixels = image
            .data
            .as_deref()
            .and_then(|data| data.get(..own))
            .ok_or_else(|| AbyssError::InvalidImage(format!("image {id} has no pixels kept")))?
            .to_vec();
        let color = if format.is_srgb() { ImageColor::Srgb } else { ImageColor::Linear };
        let made = sampling.apply(image_from_pixels(width, height, &pixels, color)?)?;

        if let Some(mut slot) = images.get_mut(&handle) {
            *slot = made;
        }
        rebind_users(world, handle.id());
        self.image_samplings.insert(id, sampling);
        Ok(())
    }

    /// An image's pixels: its width, its height and four bytes a texel, row by row from the top
    /// left, of its first level — decoded from blocks for a compressed import, so what a texture
    /// was imported as is what is read, here and in a built game alike; see
    /// [`crate::texture::pixels_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id that names no
    /// image; [`AbyssError::AssetNotReady`] for one still being read off a disk; and
    /// [`AbyssError::InvalidImage`] for one whose pixels are not kept in the main world.
    pub fn image_pixels(&self, world: &World, id: u64) -> AbyssResult<(u32, u32, Vec<u8>)> {
        let handle = self.image(id)?;
        let images = world.get_resource::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let image = images.get(&handle).ok_or(AbyssError::AssetNotReady(id))?;

        crate::texture::pixels_of(image).ok_or_else(|| {
            AbyssError::InvalidImage(format!("image {id} keeps no pixels it can be read from"))
        })
    }

    /// Lets go of an asset: it stays while anything else holds it, and its id with it.
    ///
    /// The world stops keeping it, and **whatever else holds it still does** (an entity drawn with a
    /// mesh or a material, a material using an image). When the last goes, the asset goes at the next
    /// frame's edge and the id is refused from then on; see [`held`]. So a script can copy a material,
    /// put it on an entity and let go at once, and it lasts as long as the entity.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetReleased`] for an id already let go of, and
    /// [`AbyssError::AssetNotFound`] for one this world never gave out.
    pub fn release(&mut self, id: u64) -> AbyssResult<()> {
        match AssetKind::of(id) {
            Some(AssetKind::Mesh) => self.meshes.release(id),
            Some(AssetKind::Material) => self.materials.release(id),
            Some(AssetKind::Image) => self.images.release(id),
            Some(AssetKind::ShaderMaterial) => self.shaded.release(id),
            Some(AssetKind::Shader) => self.shaders.release(id),
            Some(AssetKind::Clip) => self.clips.release(id),
            Some(AssetKind::Audio) => self.audio.release(id),
            None => Err(AbyssError::AssetNotFound(id)),
        }
    }

    /// One more hold of a material, of either kind.
    fn hold_material(&mut self, id: u64) {
        match AssetKind::of(id) {
            Some(AssetKind::Material) => self.materials.hold(id),
            Some(AssetKind::ShaderMaterial) => self.shaded.hold(id),
            _ => {}
        }
    }

    /// The material standing for the material file at `path`, which is not there: drawn magenta
    /// and unlit, whatever the light, so what is drawn with it is seen to miss its material rather
    /// than not drawn at all; and known by the file's path, so a scene saves it as it named it, and
    /// the file put back is read into it ([`reload_material`](Self::reload_material)). One for
    /// each path, held again by each who asks.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path that is no material file's, and
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn missing_material(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        validate_path(path)?;
        if !material_file::is_material_file(path) {
            return Err(AbyssError::InvalidAssetPath(format!("`{path}` is no material file")));
        }
        if let Some(&found) = self.loaded_materials.get(path)
            && self.missing_materials.contains(&found)
        {
            self.hold_material(found);
            return Ok(found);
        }

        let spec =
            MaterialSpec { base_color: [1.0, 0.0, 1.0, 1.0], unlit: 1, ..MaterialSpec::default() };
        let id = self.create_material(world, &spec)?;
        self.paths.insert(id, path.to_owned());
        self.loaded_materials.insert(path.to_owned(), id);
        self.missing_materials.insert(id);
        Ok(id)
    }

    /// Has each material read from a material file at `path`, or in a folder there, stand for a
    /// file that is not there any more, as the editor deleted it: what was drawn with it is drawn
    /// with the [`missing_material`](Self::missing_material) of its path, which the world holds in
    /// its place; one a snapshot put back later follows it there too. Says how many.
    pub fn mark_missing(&mut self, world: &mut World, path: &str) -> u32 {
        let inside = |file: &str| {
            file.strip_prefix(path).is_some_and(|rest| rest.is_empty() || rest.starts_with('/'))
        };
        let gone: Vec<(String, u64)> = self
            .loaded_materials
            .iter()
            .filter(|(file, id)| {
                material_file::is_material_file(file)
                    && inside(file)
                    && !self.missing_materials.contains(id)
            })
            .map(|(file, &id)| (file.clone(), id))
            .collect();

        let mut count = 0;
        for (file, id) in gone {
            let Ok(was) = self.any_material(id) else {
                continue;
            };
            self.forget_path(id);
            self.material_files.remove(&id);
            let Ok(made) = self.missing_material(world, &file) else {
                continue;
            };
            let Ok(now) = self.any_material(made) else {
                continue;
            };
            repoint(world, &was, &now);

            for (_, _, to) in &mut self.replaced_materials {
                if *to == id {
                    *to = made;
                }
            }
            self.replaced_materials.push((id, ReplacedMaterial::of(&was), made));
            while self.is_held(id) && self.release(id).is_ok() {}
            count += 1;
        }
        count
    }

    /// Moves what the world loaded from `from` to `to`, as the editor renamed or moved it: a file,
    /// or a folder and everything in it, and a model's parts with the model (`models/a.gltf#Mesh0`);
    /// or a model's clip renamed (`models/a.gltf#Take 001` to `models/a.gltf#Walk`), its copy for
    /// an additive layer with it. Each keeps its id, and is named, written and changed by the path it is at now, so an entity
    /// drawn with a material renamed says its new name, a scene saves it, and an edit of it is
    /// written into the file where it is. A game's shaders, named under their own folder, move
    /// with `shaders`, and nothing else does then. Says how many moved.
    pub fn move_paths(&mut self, from: &str, to: &str, shaders: bool) -> u32 {
        let moved = |path: &str| -> Option<String> {
            let rest = path.strip_prefix(from)?;
            (rest.is_empty()
                || rest.starts_with('/')
                || rest.starts_with('#')
                || rest.starts_with('\0'))
            .then(|| format!("{to}{rest}"))
        };
        let ours = |id: u64| (AssetKind::of(id) == Some(AssetKind::Shader)) == shaders;

        let mut count = 0;
        for (&id, path) in &mut self.paths {
            if ours(id)
                && let Some(now) = moved(path)
            {
                *path = now;
                count += 1;
            }
        }

        let tables = if shaders {
            vec![&mut self.loaded_shaders]
        } else {
            vec![
                &mut self.loaded_meshes,
                &mut self.loaded_materials,
                &mut self.loaded_images,
                &mut self.loaded_clips,
                &mut self.loaded_audio,
            ]
        };
        for table in tables {
            let went: Vec<(String, String)> = table
                .keys()
                .filter_map(|path| moved(path).map(|now| (path.clone(), now)))
                .collect();
            for (was, now) in went {
                if let Some(id) = table.remove(&was) {
                    table.insert(now, id);
                }
            }
        }
        count
    }

    /// Moves whatever is drawn with a material a material file's was, before a reload made the file's
    /// another, onto the file's as it is now, the world's hold of the old one with it: for what a
    /// snapshot put back (Stop's, an undo's) that kept the old one, which would otherwise draw on with
    /// its path forgotten, as a material created in the world.
    pub fn follow_replaced(&mut self, world: &mut World) {
        for (was, from, now) in self.replaced_materials.clone() {
            let Ok(to) = self.any_material(now) else {
                continue;
            };
            repoint_from(world, from, &to);

            while self.is_held(was) && self.release(was).is_ok() {
                match AssetKind::of(now) {
                    Some(AssetKind::Material) => self.materials.hold(now),
                    Some(AssetKind::ShaderMaterial) => self.shaded.hold(now),
                    _ => {}
                }
            }
        }
    }

    /// Drops every asset let go of that nothing holds any more, and forgets what was kept about it.
    ///
    /// Called as a frame is ticked over, after every command buffer has been applied: see
    /// [`held`] for why not at the release itself.
    pub fn retire(&mut self) {
        let gone: Vec<u64> = self
            .meshes
            .retire()
            .into_iter()
            .chain(self.materials.retire())
            .chain(self.images.retire())
            .chain(self.shaded.retire())
            .chain(self.shaders.retire())
            .chain(self.clips.retire())
            .chain(self.audio.retire())
            .collect();

        for id in gone {
            if let Some(relative) = self.relatives.remove(&id) {
                let _ = self.clips.release(relative);
            }
            for image in self.clip_images.remove(&id).unwrap_or_default() {
                let _ = self.images.release(image);
            }
            if let Some(clip) = self.frame_clips.remove(&id) {
                self.retired_frames.push(clip);
            }
            if AssetKind::of(id) == Some(AssetKind::Audio)
                && let Some(path) = self.paths.get(&id)
            {
                self.retired_audio.push(path.clone());
            }
            self.forget_path(id);
            self.material_sources.remove(&id);
            self.material_files.remove(&id);
            self.runs.remove(&id);
            self.shader_imports.remove(&id);
            self.layouts.remove(&id);
            self.asked_colors.remove(&id);
            self.image_samplings.remove(&id);
            self.from_imports.remove(&id);
            self.waiting_imports.remove(&id);
            self.reading_meshes.remove(&id);
            self.failed_meshes.remove(&id);
            self.awaiting_images.remove(&id);
            self.clip_loops.remove(&id);
            self.clip_events.remove(&id);
            self.reading_clips.remove(&id);
            self.failed_clips.remove(&id);
            self.mesh_skins.remove(&id);
            self.reading_audio.remove(&id);
            self.failed_audio.remove(&id);
            self.forget_localized(id);

            if let Some(name) = self.named_meshes.remove(&id) {
                self.mesh_names.remove(&name);
            }
        }
    }

    /// Which ids the world keeps now, with a handle to each so none can go before
    /// [`restore_holds`](Self::restore_holds) puts them back.
    pub fn holds(&self) -> AssetHolds {
        AssetHolds {
            meshes: self.meshes.holds(),
            materials: self.materials.holds(),
            images: self.images.holds(),
            shaders: self.shaders.holds(),
            shaded: self.shaded.holds(),
            clips: self.clips.holds(),
            audio: self.audio.holds(),
        }
    }

    /// Keeps exactly what [`holds`](Self::holds) listed: what was let go of since is kept again,
    /// and what was asked for since is let go of — and goes, once nothing holds it.
    pub fn restore_holds(&mut self, holds: &AssetHolds) {
        self.meshes.restore(&holds.meshes);
        self.materials.restore(&holds.materials);
        self.images.restore(&holds.images);
        self.shaders.restore(&holds.shaders);
        self.shaded.restore(&holds.shaded);
        self.clips.restore(&holds.clips);
        self.audio.restore(&holds.audio);
    }

    /// Whether an id is one the world keeps, rather than one let go of that is still in use.
    pub fn is_held(&self, id: u64) -> bool {
        match AssetKind::of(id) {
            Some(AssetKind::Mesh) => self.meshes.is_held(id),
            Some(AssetKind::Material) => self.materials.is_held(id),
            Some(AssetKind::Image) => self.images.is_held(id),
            Some(AssetKind::ShaderMaterial) => self.shaded.is_held(id),
            Some(AssetKind::Shader) => self.shaders.is_held(id),
            Some(AssetKind::Clip) => self.clips.is_held(id),
            Some(AssetKind::Audio) => self.audio.is_held(id),
            None => false,
        }
    }

    /// How many loads the world keeps an id for: one for each not given back; none for one let
    /// go of, or never given out.
    pub fn holds_of(&self, id: u64) -> u32 {
        match AssetKind::of(id) {
            Some(AssetKind::Mesh) => self.meshes.holds_of(id),
            Some(AssetKind::Material) => self.materials.holds_of(id),
            Some(AssetKind::Image) => self.images.holds_of(id),
            Some(AssetKind::ShaderMaterial) => self.shaded.holds_of(id),
            Some(AssetKind::Shader) => self.shaders.holds_of(id),
            Some(AssetKind::Clip) => self.clips.holds_of(id),
            Some(AssetKind::Audio) => self.audio.holds_of(id),
            None => 0,
        }
    }

    /// What file an asset was loaded from, or `""` for one that was created rather than loaded.
    ///
    /// The empty string is a fact and not a failure: a mesh built from vertex data a caller
    /// supplied came from no file, and saying so is what lets a scene decide between writing a
    /// path and writing a name. An id naming nothing at all is still an error.
    pub fn asset_path(&self, id: u64) -> AbyssResult<&str> {
        self.exists(id)?;
        // A clip's relative version was loaded from the clip's own path.
        let path = self.paths.get(&id).map(String::as_str).unwrap_or_default();
        Ok(path.strip_suffix(clips::RELATIVE).unwrap_or(path))
    }

    /// Checks that an id names something this registry holds.
    fn exists(&self, id: u64) -> AbyssResult<()> {
        let (found, missing) = match AssetKind::of(id) {
            Some(AssetKind::Mesh) => (self.meshes.contains(id), self.meshes.missing(id)),
            Some(AssetKind::Material) => (self.materials.contains(id), self.materials.missing(id)),
            Some(AssetKind::Image) => (self.images.contains(id), self.images.missing(id)),
            Some(AssetKind::ShaderMaterial) => (self.shaded.contains(id), self.shaded.missing(id)),
            Some(AssetKind::Shader) => (self.shaders.contains(id), self.shaders.missing(id)),
            Some(AssetKind::Clip) => (self.clips.contains(id), self.clips.missing(id)),
            Some(AssetKind::Audio) => (self.audio.contains(id), self.audio.missing(id)),
            None => (false, AbyssError::AssetNotFound(id)),
        };

        if found { Ok(()) } else { Err(missing) }
    }

    /// Whether an id was given out and has since gone.
    fn gone(&self, id: u64) -> bool {
        match AssetKind::of(id) {
            Some(AssetKind::Mesh) => self.meshes.gone(id),
            Some(AssetKind::Material) => self.materials.gone(id),
            Some(AssetKind::Image) => self.images.gone(id),
            Some(AssetKind::ShaderMaterial) => self.shaded.gone(id),
            Some(AssetKind::Shader) => self.shaders.gone(id),
            Some(AssetKind::Clip) => self.clips.gone(id),
            Some(AssetKind::Audio) => self.audio.gone(id),
            None => false,
        }
    }

    /// How many images have ids now.
    pub fn image_count(&self) -> u32 {
        self.images.len() as u32
    }

    /// How far along an asset's load is.
    ///
    /// An id the engine created rather than loaded (a material, a mesh from vertex data) is
    /// [`AssetState::NotLoaded`]: nothing is on its way.
    ///
    /// **Which list an id belongs to is read off the id**, by its range, so a mesh and a material never
    /// answer for each other.
    pub fn state(&self, world: &World, id: u64) -> AbyssResult<AssetState> {
        let Some(server) = world.get_resource::<AssetServer>() else {
            return Err(AbyssError::AssetsNotEnabled);
        };

        // Gone is a state rather than an error here, because this is the call that answers "is it
        // still there": a game streaming a level out polls it and should not have to catch.
        if self.gone(id) {
            return Ok(AssetState::Unloaded);
        }

        if self.missing_materials.contains(&id) {
            return Ok(AssetState::Missing);
        }

        // `get_load_state` answers `None` for a handle the server has never been asked about,
        // which is every created asset — and a missing answer is "nothing is coming" either way,
        // so inventing a busier state than the truth would leave a caller waiting.
        let found = match AssetKind::of(id) {
            // An import is read the moment it is asked for, or swapped in once its source landed.
            Some(AssetKind::Image) if self.from_imports.contains(&id) => {
                self.image(id)?;
                Some(LoadState::Loaded)
            }
            // One inside a model, waiting for its model's import to land.
            Some(AssetKind::Image) if self.awaiting_images.contains(&id) => {
                self.image(id)?;
                Some(LoadState::Loading)
            }
            // A cubemap or a 3D texture is put in its handle from its import or a pack once either
            // is in hand, and never asked of the server, which has not heard of the handle (see
            // `load_cubemap` and `load_volume`).
            Some(AssetKind::Image) if self.is_cubemap(id) || self.is_volume(id) => {
                let handle = self.image(id)?;
                world
                    .get_resource::<Assets<Image>>()
                    .is_some_and(|images| images.contains(handle.id()))
                    .then_some(LoadState::Loaded)
            }
            Some(AssetKind::Image) => server.get_load_state(self.image(id)?.id()),
            // A material is one of two things, and the id alone cannot tell them apart — so this
            // asks what the material was made from rather than what kind its number says. One was
            // built in memory from values the caller gave and has never been in flight; the other
            // is a model's, and what is in flight is the model's **import**, not the material,
            // because the material itself exists from the moment it was asked for.
            // One read out of a material file was read the moment it was asked for.
            Some(AssetKind::Material) => match self.material_sources.get(&id) {
                Some(MaterialSource::Imported { arrival, .. }) => match arrival {
                    Arrival::Waiting => Some(LoadState::Loading),
                    Arrival::Described(_) => Some(LoadState::Loaded),
                    Arrival::Failed => return Ok(AssetState::Failed),
                },
                Some(MaterialSource::Created(_)) if self.material_files.contains_key(&id) => {
                    Some(LoadState::Loaded)
                }
                Some(MaterialSource::Created(_)) => None,
                None => return Err(AbyssError::AssetNotFound(id)),
            },
            // One asked for from an import is on its way until it is read, and has failed if it
            // could not be; one whose import landed is the import, whatever its source did.
            Some(AssetKind::Mesh) if self.reading_meshes.contains(&id) => {
                self.mesh(id)?;
                Some(LoadState::Loading)
            }
            Some(AssetKind::Mesh) if self.failed_meshes.contains(&id) => {
                self.mesh(id)?;
                return Ok(AssetState::Failed);
            }
            Some(AssetKind::Mesh) if self.from_imports.contains(&id) => {
                self.mesh(id)?;
                Some(LoadState::Loaded)
            }
            Some(AssetKind::Mesh) => server.get_load_state(self.mesh(id)?.id()),
            // A shader is read the moment it is asked for, so it is never on its way; a material
            // running one is made from it, never read, unless a material file said it, at once.
            Some(AssetKind::Shader) => {
                self.shaders.handle(id)?;
                Some(LoadState::Loaded)
            }
            Some(AssetKind::ShaderMaterial) => {
                self.shaded.handle(id)?;
                self.material_files.contains_key(&id).then_some(LoadState::Loaded)
            }
            // Read with its model's skins and clips; see `clips`.
            Some(AssetKind::Clip) => return self.clip_state(id),
            // Read on Bevy's IO threads; see `audio`.
            Some(AssetKind::Audio) => return self.audio_state(id),
            None => return Err(AbyssError::AssetNotFound(id)),
        };

        Ok(match found {
            Some(LoadState::Loaded) => AssetState::Loaded,
            Some(LoadState::Loading) => AssetState::Loading,
            Some(LoadState::Failed(_)) => AssetState::Failed,
            Some(LoadState::NotLoaded) | None => AssetState::NotLoaded,
        })
    }
}

/// A file a model names relative to itself, by its path under the asset root, as the model's
/// prefab names it — in the model's package, for a package's model — none for one outside it.
fn beside(model: &str, file: &str) -> Option<String> {
    if let Some((package, model)) = crate::packages::split(model) {
        return beside(model, file).map(|path| crate::packages::join(Some(package), &path));
    }
    let model = model.replace('\\', "/");
    let folder = model.rsplit_once('/').map_or("", |(folder, _)| folder);
    let joined = format!("{folder}/{}", file.replace('\\', "/"));

    let mut parts = Vec::new();
    for part in joined.split('/') {
        match part {
            "" | "." => {}
            ".." => {
                parts.pop()?;
            }
            part => parts.push(part),
        }
    }

    (!parts.is_empty()).then(|| parts.join("/"))
}

/// The asset root on disk: the one given, or Bevy's own default, `assets` beside the executable;
/// in a browser, `assets` at the root of the page's disk (see [`crate::web`]), as Bevy has no
/// reader of files there.
pub fn folder(asset_root: Option<&str>) -> PathBuf {
    match asset_root {
        Some(root) => PathBuf::from(root),
        #[cfg(not(target_arch = "wasm32"))]
        None => bevy_asset::io::file::FileAssetReader::get_base_path().join("assets"),
        #[cfg(target_arch = "wasm32")]
        None => PathBuf::from("/assets"),
    }
}

/// Whether `settings` import a 3D texture, which only [`AssetRegistry::load_volume`] reads.
fn is_volume(settings: &ImportSettings) -> bool {
    settings.image().map(|wanted| wanted.shape) == Ok(crate::import::ImportShape::Volume)
}

/// Refuses a path that would resolve outside the asset root.
///
/// **The root is the only boundary there is.** Bevy resolves a load against it with ordinary path
/// joining, so `../../etc/passwd` is a file read, and a game that loads a path a player typed —
/// a mod name, a save slot, a level from a server — would be handing out the disk. Rejecting the
/// escape here costs nothing and means the root means what it says.
///
/// A path in a package, `acme.physics://models/rock.glb`, is checked the same way after its id,
/// which must be one (see [`crate::packages::is_id`]); its root is the package's folder.
pub(crate) fn validate_path(path: &str) -> AbyssResult<()> {
    if let Some((package, rest)) = crate::packages::split(path) {
        if !crate::packages::is_id(package) {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` names `{package}` as its package, which is no package's id"
            )));
        }
        if crate::packages::split(rest).is_some() {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` names a package inside a package's path"
            )));
        }
        return validate_path(rest);
    }

    if path.is_empty() {
        return Err(AbyssError::InvalidAssetPath("the path is empty".into()));
    }

    // Both separators, because a path written on Windows reaches a reader that splits on `/`.
    let escapes = path.split(['/', '\\']).any(|segment| segment == "..");

    if escapes {
        return Err(AbyssError::InvalidAssetPath(format!(
            "`{path}` leaves the asset root, which is the only thing keeping a load inside it"
        )));
    }

    let absolute =
        path.starts_with('/') || path.starts_with('\\') || path.as_bytes().get(1) == Some(&b':');

    if absolute {
        return Err(AbyssError::InvalidAssetPath(format!(
            "`{path}` is absolute; every load is relative to the asset root"
        )));
    }

    Ok(())
}

/// Gives `entity` a mesh and a material, by the ids the caller holds.
///
/// # Why this is not an ordinary component insert
///
/// The components being inserted carry handles, so they cannot be built from bytes the caller
/// supplied — the engine has to resolve the ids and construct them itself. That is the whole
/// reason there is a command kind for this rather than the generic add-components one.
///
/// Inserting `Mesh3d` brings `Transform` and `GlobalTransform` with it through Bevy's required
/// components, so an entity that had neither is still positioned and still propagated.
pub fn attach_mesh(
    world: &mut World,
    registry: &AssetRegistry,
    entity: bevy_ecs::entity::Entity,
    mesh: u64,
    material: u64,
) -> AbyssResult<bool> {
    attach_meshes(world, registry, &[entity], &[mesh], &[material]).map(|given| given == 1)
}

/// Gives each of `entities` the mesh and the material at its place in `meshes` and `materials`,
/// as [`attach_mesh`] gives one, and says how many were there to give them to.
///
/// # Together, where they share them
///
/// Entities given one mesh and one material get them in one insert, which Bevy makes one move a
/// table, not one an entity (`World::insert_batch`, bevy_ecs 0.19.1, `src/world/mod.rs:2647-2650`,
/// "faster than doing equivalent operations one-by-one"), the mesh and material together. An
/// entity named twice gets what it is named with last.
///
/// # Every id first
///
/// Each mesh and material is found before anything is given, so an id that names nothing is an
/// error and nothing is given — the caller chose the id, where an entity that died since is
/// skipped, as every command skips one.
///
/// # A visibility it has is kept
///
/// Rendering asks whether an entity is visible, and nothing else in this engine inserts the
/// component that answers: without it the mesh is in the world, correctly positioned, and never
/// drawn. One the entity has already is its own — a scene that saved it hidden set it before its
/// mesh came — and stays as it is.
///
/// # A mesh or a material of none
///
/// A material of [`NO_ASSET`] keeps the material the entity has, or none: the mesh alone changes,
/// as the inspector's Mesh slot changes it. A mesh of [`NO_ASSET`] gives it a `Mesh3d` holding no
/// mesh, as one added from Add Component holds, which is what an undo puts back.
pub fn attach_meshes(
    world: &mut World,
    registry: &AssetRegistry,
    entities: &[bevy_ecs::entity::Entity],
    meshes: &[u64],
    materials: &[u64],
) -> AbyssResult<u32> {
    let mut found: HashMap<(u64, u64), (Handle<Mesh>, AnyMaterial)> = HashMap::default();
    let mut lone_meshes: HashMap<u64, Handle<Mesh>> = HashMap::default();
    let mut lone_materials: HashMap<u64, AnyMaterial> = HashMap::default();
    for (&mesh, &material) in meshes.iter().zip(materials).take(entities.len()) {
        if mesh == NO_ASSET || material == NO_ASSET {
            if mesh != NO_ASSET && !lone_meshes.contains_key(&mesh) {
                lone_meshes.insert(mesh, registry.mesh(mesh)?);
            }
            if material != NO_ASSET && !lone_materials.contains_key(&material) {
                lone_materials.insert(material, registry.any_material(material)?);
            }
        } else if !found.contains_key(&(mesh, material)) {
            found
                .insert((mesh, material), (registry.mesh(mesh)?, registry.any_material(material)?));
        }
    }

    // What each entity is given last, in the order it was first named.
    let mut last: HashMap<bevy_ecs::entity::Entity, usize> = HashMap::default();
    for (at, &entity) in entities.iter().enumerate() {
        last.insert(entity, at);
    }

    // Grouped by what they are given and whether they are seen already, in the order first met.
    let mut groups: Vec<((u64, u64), bool, Vec<bevy_ecs::entity::Entity>)> = Vec::new();
    let mut lone: Vec<(bevy_ecs::entity::Entity, (u64, u64))> = Vec::new();
    let mut given: u32 = 0;

    for (at, &entity) in entities.iter().enumerate() {
        if last.get(&entity) != Some(&at) {
            continue;
        }

        let Ok(mut held) = world.get_entity_mut(entity) else {
            // The same rule every non-spawn command follows: the caller did not choose when this
            // entity died, and another system may legitimately have removed it earlier in the frame.
            continue;
        };

        let pair = (meshes[at], materials[at]);
        if pair.0 == NO_ASSET || pair.1 == NO_ASSET {
            lone.push((entity, pair));
            given += 1;
            continue;
        }

        // A material of the other type would be drawn too.
        match found[&pair].1 {
            AnyMaterial::Standard(_) => {
                if held.contains::<bevy_pbr::MeshMaterial3d<ShaderMaterial>>() {
                    held.remove::<bevy_pbr::MeshMaterial3d<ShaderMaterial>>();
                }
            }
            AnyMaterial::Shaded(_) => {
                if held.contains::<bevy_pbr::MeshMaterial3d<StandardMaterial>>() {
                    held.remove::<bevy_pbr::MeshMaterial3d<StandardMaterial>>();
                }
            }
        }

        let seen = held.contains::<bevy_camera::visibility::Visibility>();
        match groups.iter_mut().find(|group| group.0 == pair && group.1 == seen) {
            Some(group) => group.2.push(entity),
            None => groups.push((pair, seen, vec![entity])),
        }

        given += 1;
    }

    // Each skinned mesh's entities marked for their animator to bind; see `clips`.
    let skinned: Vec<(bevy_ecs::entity::Entity, u64)> = groups
        .iter()
        .flat_map(|(pair, _, members)| members.iter().map(move |&entity| (entity, pair.0)))
        .chain(
            lone.iter()
                .filter(|(_, pair)| pair.0 != NO_ASSET)
                .map(|&(entity, pair)| (entity, pair.0)),
        )
        .collect();

    // A mesh or a material of none, one entity at a time: the other kept, or the mesh emptied.
    for (entity, (mesh, material)) in lone {
        let Ok(mut held) = world.get_entity_mut(entity) else {
            continue;
        };
        if let Some(material) = lone_materials.get(&material) {
            give(&mut held, material.clone());
        }
        let mesh = bevy_mesh::Mesh3d(lone_meshes.get(&mesh).cloned().unwrap_or_default());
        if held.contains::<bevy_camera::visibility::Visibility>() {
            held.insert(mesh);
        } else {
            held.insert((mesh, bevy_camera::visibility::Visibility::default()));
        }
    }

    for (pair, seen, members) in groups {
        let (mesh, material) = &found[&pair];
        match material {
            AnyMaterial::Standard(material) => put(world, members, mesh, material, seen),
            AnyMaterial::Shaded(material) => put(world, members, mesh, material, seen),
        }
    }

    registry.skin_entities(world, &skinned);
    Ok(given)
}

/// Gives every one of `members` a mesh and a material in one insert, and a visibility where it has none.
fn put<M: bevy_pbr::Material>(
    world: &mut World,
    members: Vec<bevy_ecs::entity::Entity>,
    mesh: &Handle<Mesh>,
    material: &Handle<M>,
    seen: bool,
) {
    if seen {
        world.insert_batch(members.into_iter().map(|entity| {
            (entity, (bevy_pbr::MeshMaterial3d(material.clone()), bevy_mesh::Mesh3d(mesh.clone())))
        }));
    } else {
        world.insert_batch(members.into_iter().map(|entity| {
            (
                entity,
                (
                    bevy_pbr::MeshMaterial3d(material.clone()),
                    bevy_mesh::Mesh3d(mesh.clone()),
                    bevy_camera::visibility::Visibility::default(),
                ),
            )
        }));
    }
}

/// Gives `entity` a material, by the id the caller holds, leaving its mesh as it is.
///
/// What a copy is for: one entity of many drawn with a surface gets one of its own, and keeps the
/// geometry it had. Same rules as [`attach_mesh`] — an entity that has died is skipped, and an id
/// that names no material is an error.
///
/// A UI element is drawn with a material by its `MaterialNode`, and only by one running a game's
/// shader: one running Bevy's own surface is refused. A material whose shader draws the other kind
/// of thing is given all the same, and said in the log: it draws magenta (see [`crate::shading`]).
pub fn attach_material(
    world: &mut World,
    registry: &AssetRegistry,
    entity: bevy_ecs::entity::Entity,
    material: u64,
) -> AbyssResult<bool> {
    let id = material;
    let material = registry.any_material(id)?;
    let Ok(found) = world.get_entity(entity) else {
        return Ok(false);
    };
    let element = found.contains::<bevy_ui::Node>();
    let named = |registry: &AssetRegistry| {
        registry
            .asset_path(id)
            .ok()
            .filter(|path| !path.is_empty())
            .map_or_else(|| "a material the game made".to_owned(), |path| path.to_owned())
    };
    if let AnyMaterial::Shaded(handle) = &material {
        let kind = world
            .get_resource::<Assets<ShaderMaterial>>()
            .and_then(|materials| materials.get(handle))
            .map(|material| material.kind);
        let what = found
            .get::<bevy_ecs::name::Name>()
            .map_or_else(|| format!("the entity {entity}"), |name| format!("'{}'", name.as_str()));
        match (element, kind) {
            (true, Some(crate::shading::ShaderKind::Mesh)) => crate::log::write(
                crate::log::Severity::Warning,
                "material",
                &format!(
                    "{} runs a mesh's shader, so {what} draws it magenta: a UI element is drawn by a material running a UI shader",
                    named(registry)
                ),
            ),
            (false, Some(crate::shading::ShaderKind::Ui)) => crate::log::write(
                crate::log::Severity::Warning,
                "material",
                &format!(
                    "{} runs a UI shader, so {what} draws it magenta: a mesh is drawn by a material running a mesh's shader",
                    named(registry)
                ),
            ),
            _ => {}
        }
    }

    let mut entity = world.get_entity_mut(entity).expect("found above");
    if element {
        let AnyMaterial::Shaded(handle) = material else {
            return Err(crate::ui::material::drawn_by_surface(&named(registry)));
        };
        entity.remove::<(
            bevy_pbr::MeshMaterial3d<StandardMaterial>,
            bevy_pbr::MeshMaterial3d<ShaderMaterial>,
        )>();
        entity.insert(bevy_ui_render::ui_material::MaterialNode(handle));
        return Ok(true);
    }

    give(&mut entity, material);
    Ok(true)
}

/// Puts a material on an entity and takes away one of the other type, which would be drawn too.
fn give(entity: &mut bevy_ecs::world::EntityWorldMut, material: AnyMaterial) {
    match material {
        AnyMaterial::Standard(material) => {
            entity.remove::<bevy_pbr::MeshMaterial3d<ShaderMaterial>>();
            entity.insert(bevy_pbr::MeshMaterial3d(material));
        }
        AnyMaterial::Shaded(material) => {
            entity.remove::<bevy_pbr::MeshMaterial3d<StandardMaterial>>();
            entity.insert(bevy_pbr::MeshMaterial3d(material));
        }
    }
}

/// What mesh and material an entity is drawn with, as the ids the caller holds.
///
/// `None` when the entity has no mesh, or has one the engine did not create.
pub fn mesh_of(
    world: &World,
    registry: &AssetRegistry,
    entity: bevy_ecs::entity::Entity,
) -> Option<(u64, u64)> {
    let entity = world.get_entity(entity).ok()?;

    let mesh = registry.mesh_id(&entity.get::<bevy_mesh::Mesh3d>()?.0)?;
    Some((mesh, drawn_with(&entity, registry)?))
}

/// What mesh an entity carries, as the id the caller holds, material or no material: [`NO_ASSET`]
/// for one the engine did not create, or none — a `Mesh3d` added from Add Component holds none.
///
/// `None` when it carries no `Mesh3d`.
pub fn mesh_carried(
    world: &World,
    registry: &AssetRegistry,
    entity: bevy_ecs::entity::Entity,
) -> Option<u64> {
    let mesh = world.get_entity(entity).ok()?.get::<bevy_mesh::Mesh3d>()?.0.clone();
    Some(registry.mesh_id(&mesh).unwrap_or(NO_ASSET))
}

/// A mesh's corners and the triangles between them: what a collider of it is made of.
#[derive(Debug, Clone, PartialEq)]
pub struct Geometry {
    /// Each corner, where it is in the mesh's own space.
    pub positions: Vec<[f32; 3]>,

    /// Each triangle's three corners, as indices into [`Geometry::positions`], three a triangle.
    pub indices: Vec<u32>,
}

/// A mesh's geometry: its corners, and the indices of each triangle's — every three corners in turn
/// for a list without indices. `None` for a mesh not drawn as a list of triangles, whose positions are
/// not three floats, whose data went to the renderer alone, or whose indices name no corner.
pub fn geometry(mesh: &Mesh) -> Option<Geometry> {
    if mesh.primitive_topology() != PrimitiveTopology::TriangleList {
        return None;
    }

    // Asked by the fallible accessors: the others panic on a mesh whose data went to the renderer alone.
    let positions = mesh.try_attribute(Mesh::ATTRIBUTE_POSITION).ok()?.as_float3()?.to_vec();
    let indices: Vec<u32> = match mesh.try_indices() {
        Ok(indices) => indices.iter().map(u32::try_from).collect::<Result<_, _>>().ok()?,
        Err(bevy_mesh::MeshAccessError::NotFound) => {
            (0..u32::try_from(positions.len()).ok()?).collect()
        }
        Err(_) => return None,
    };

    if !indices.len().is_multiple_of(3)
        || indices.iter().any(|&index| index as usize >= positions.len())
    {
        return None;
    }

    Some(Geometry { positions, indices })
}

/// What image an entity's sprite draws, as the id the caller holds: [`NO_ASSET`] for one the engine
/// did not make or load, or none — a `Sprite` added from Add Component draws Bevy's default image.
///
/// `None` when it carries no `Sprite`.
pub fn sprite_image(
    world: &World,
    registry: &AssetRegistry,
    entity: bevy_ecs::entity::Entity,
) -> Option<u64> {
    let sprite = world.get_entity(entity).ok()?.get::<bevy_sprite::Sprite>()?;
    Some(registry.image_id(&sprite.image).unwrap_or(NO_ASSET))
}

/// Has an entity's sprite draw an image, by the id the caller holds — [`NO_ASSET`] for none, which
/// draws Bevy's default — giving it a `Sprite` drawing it if it carries none. False where the entity
/// is gone.
///
/// # Why this is not a component write
///
/// The image is a handle, which bytes from the caller cannot make, as a mesh's cannot (see
/// [`attach_mesh`]); a `Sprite`'s other fields are written as any component's are, and this changes
/// its image alone.
///
/// # Errors
///
/// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id that names no image.
pub fn set_sprite_image(
    world: &mut World,
    registry: &AssetRegistry,
    entity: bevy_ecs::entity::Entity,
    image: u64,
) -> AbyssResult<bool> {
    let handle = if image == NO_ASSET { Handle::default() } else { registry.image(image)? };

    let Ok(mut found) = world.get_entity_mut(entity) else {
        return Ok(false);
    };

    match found.get_mut::<bevy_sprite::Sprite>() {
        Some(mut sprite) if sprite.image != handle => sprite.image = handle,
        Some(_) => {}
        None => {
            found.insert(bevy_sprite::Sprite::from_image(handle));
        }
    }

    Ok(true)
}

/// What material an entity is drawn with, as the id the caller holds, mesh or no mesh.
///
/// `None` when it has none, or one the engine did not create.
pub fn material_of(
    world: &World,
    registry: &AssetRegistry,
    entity: bevy_ecs::entity::Entity,
) -> Option<u64> {
    drawn_with(&world.get_entity(entity).ok()?, registry)
}

/// The id of the material an entity carries, of whichever type: a mesh's, or a UI element's.
fn drawn_with(entity: &bevy_ecs::world::EntityRef, registry: &AssetRegistry) -> Option<u64> {
    if let Some(material) = entity.get::<bevy_pbr::MeshMaterial3d<StandardMaterial>>() {
        return registry.material_id(&material.0);
    }
    if let Some(material) =
        entity.get::<bevy_ui_render::ui_material::MaterialNode<ShaderMaterial>>()
    {
        return registry.shaded_id(&material.0);
    }

    registry.shaded_id(&entity.get::<bevy_pbr::MeshMaterial3d<ShaderMaterial>>()?.0)
}

#[cfg(test)]
mod tests {
    use super::*;
    use bevy_mesh::VertexAttributeValues;

    const TRIANGLE: [[f32; 3]; 3] = [[0.0, 0.0, 0.0], [1.0, 0.0, 0.0], [0.0, 1.0, 0.0]];

    fn data(indices: &[u32]) -> MeshData<'_> {
        MeshData { positions: &TRIANGLE, normals: None, uvs: None, colors: None, indices }
    }

    #[test]
    fn a_well_formed_triangle_is_accepted() {
        assert!(data(&[0, 1, 2]).validate().is_ok());
    }

    #[test]
    fn a_mesh_with_no_vertices_is_rejected() {
        let empty =
            MeshData { positions: &[], normals: None, uvs: None, colors: None, indices: &[] };

        assert!(matches!(empty.validate(), Err(AbyssError::InvalidMesh(_))));
    }

    /// The check that stops a GPU-side out-of-bounds read, which has no error attached to it.
    #[test]
    fn an_index_past_the_end_is_rejected_with_the_number_in_it() {
        let Err(AbyssError::InvalidMesh(message)) = data(&[0, 1, 7]).validate() else {
            panic!("an index past the end must be rejected");
        };

        assert!(message.contains('7'), "the message has to name the index: {message}");
    }

    #[test]
    fn a_part_triangle_is_rejected() {
        assert!(matches!(data(&[0, 1]).validate(), Err(AbyssError::InvalidMesh(_))));
    }

    #[test]
    fn an_attribute_of_the_wrong_length_is_rejected() {
        let normals = [[0.0, 0.0, 1.0]];
        let mismatched = MeshData {
            positions: &TRIANGLE,
            normals: Some(&normals),
            uvs: None,
            colors: None,
            indices: &[0, 1, 2],
        };

        assert!(matches!(mismatched.validate(), Err(AbyssError::InvalidMesh(_))));
    }

    /// A mesh's colors become Bevy's color attribute, as given in floats, and made floats from four
    /// bytes each, red first in memory; a count that is not the vertices' is refused, saying so.
    #[test]
    fn a_mesh_carries_its_colors_as_floats_or_bytes() {
        let floats = [[1.0, 0.5, 0.25, 1.0], [0.0, 0.0, 0.0, 0.5], [0.2, 0.4, 0.6, 0.8]];
        let mesh = MeshData { colors: Some(MeshColors::Floats(&floats)), ..data(&[0, 1, 2]) };
        assert!(mesh.validate().is_ok());
        let Some(VertexAttributeValues::Float32x4(made)) =
            mesh.build().attribute(Mesh::ATTRIBUTE_COLOR).cloned()
        else {
            panic!("the colors are the mesh's color attribute");
        };
        assert_eq!(made, floats);

        let packed = [0xFF00_FF80_u32, 0x0000_0000, 0x8040_20FF];
        let mesh = MeshData { colors: Some(MeshColors::Packed(&packed)), ..data(&[0, 1, 2]) };
        let Some(VertexAttributeValues::Float32x4(made)) =
            mesh.build().attribute(Mesh::ATTRIBUTE_COLOR).cloned()
        else {
            panic!("the bytes are made the mesh's color attribute");
        };
        assert_eq!(made[0], [128.0 / 255.0, 1.0, 0.0, 1.0], "red is the first byte in memory");
        assert_eq!(made[1], [0.0; 4]);
        assert_eq!(made[2], [1.0, 32.0 / 255.0, 64.0 / 255.0, 128.0 / 255.0]);

        let short = MeshData { colors: Some(MeshColors::Packed(&packed[..2])), ..data(&[0, 1, 2]) };
        let Err(AbyssError::InvalidMesh(message)) = short.validate() else {
            panic!("two colors for three vertices must be refused");
        };
        assert_eq!(message, "2 colors for 3 vertices");

        assert!(
            data(&[0, 1, 2]).build().attribute(Mesh::ATTRIBUTE_COLOR).is_none(),
            "none given, none made"
        );
    }

    /// The default material is Bevy's, not zeroed — a zeroed one is black and invisible.
    #[test]
    fn the_default_material_is_white_and_not_transparent() {
        let spec = MaterialSpec::default();

        assert_eq!(spec.base_color, [1.0, 1.0, 1.0, 1.0]);
        assert_eq!(spec.emissive, [0.0, 0.0, 0.0, 1.0], "a surface does not glow by default");
        assert_eq!(spec.unlit, 0);
        assert_eq!(spec.double_sided, 0);
        assert_eq!(spec.reflectance, 0.5, "Bevy's own default, which is about four per cent");
        assert_eq!(spec.alpha_mode, AlphaKind::Opaque as u32);

        // Every slot empty, and named one at a time rather than in a loop: a slot silently left
        // out of the default would be a texture nobody could clear.
        assert_eq!(spec.base_color_texture, NO_ASSET, "a material has no texture by default");
        assert_eq!(spec.emissive_texture, NO_ASSET);
        assert_eq!(spec.metallic_roughness_texture, NO_ASSET);
        assert_eq!(spec.normal_map_texture, NO_ASSET);
        assert_eq!(spec.occlusion_texture, NO_ASSET);
    }

    /// An alpha mode this build does not name is refused rather than drawn as something else.
    #[test]
    fn an_alpha_mode_the_engine_does_not_name_is_refused() {
        assert_eq!(AlphaKind::from_u32(0).unwrap(), AlphaKind::Opaque);
        assert_eq!(AlphaKind::from_u32(6).unwrap(), AlphaKind::Multiply);
        assert!(matches!(AlphaKind::from_u32(7), Err(AbyssError::InvalidMaterial(_))));

        let spec = MaterialSpec { alpha_mode: 99, ..Default::default() };

        assert!(matches!(
            spec.build(MaterialTextures::default()),
            Err(AbyssError::InvalidMaterial(_))
        ));
    }

    /// A file a model names beside it is found as the model's prefab finds it: relative to the
    /// model's folder, either separator, `..` going up, and none above the asset root.
    #[test]
    fn a_file_beside_a_model_is_found_relative_to_it() {
        assert_eq!(beside("models/fox/fox.gltf", "fox.png").as_deref(), Some("models/fox/fox.png"));
        assert_eq!(
            beside(r"models\fox\fox.gltf", r"./maps\fox.png").as_deref(),
            Some("models/fox/maps/fox.png")
        );
        assert_eq!(
            beside("models/fox/fox.gltf", "../../textures/a.png").as_deref(),
            Some("textures/a.png")
        );
        assert_eq!(beside("fox.gltf", "a.png").as_deref(), Some("a.png"));
        assert_eq!(beside("models/fox.gltf", "../../a.png"), None);
        assert_eq!(beside("models/fox.gltf", ".."), None);

        // In a package, in the model's package; never out of it.
        assert_eq!(
            beside("acme.demo://models/fox/fox.gltf", "../textures/a.png").as_deref(),
            Some("acme.demo://models/textures/a.png")
        );
        assert_eq!(beside("acme.demo://fox.gltf", "../a.png"), None);
    }

    /// A double-sided surface stops culling, which is one idea and two fields upstream.
    ///
    /// Setting only `double_sided` lights the back faces as though they faced the other way and
    /// then culls them anyway, so the flag would appear to do nothing.
    #[test]
    fn a_double_sided_material_culls_nothing() {
        let spec = MaterialSpec { double_sided: 1, ..Default::default() };

        let built = spec.build(MaterialTextures::default()).unwrap();

        assert!(built.double_sided);
        assert!(built.cull_mode.is_none());
        assert_eq!(
            MaterialSpec::default().build(MaterialTextures::default()).unwrap().cull_mode,
            Some(Face::Back),
        );
    }

    /// A tiling and an offset are where a texture is read: a UV times the tiling, plus the
    /// offset; Bevy's own default lays each texture once, where the mesh's UVs put it.
    #[test]
    fn a_tiling_and_an_offset_move_where_a_texture_is_read() {
        let spec = MaterialSpec { tiling: [4.0, 2.0], offset: [0.5, 0.25], ..Default::default() };

        let built = spec.build(MaterialTextures::default()).unwrap();

        let read = |u: f32, v: f32| built.uv_transform.transform_point2(Vec2::new(u, v));
        assert_eq!(read(0.0, 0.0), Vec2::new(0.5, 0.25));
        assert_eq!(read(1.0, 1.0), Vec2::new(4.5, 2.25));
        assert_eq!(
            MaterialSpec::default().build(MaterialTextures::default()).unwrap().uv_transform,
            StandardMaterial::default().uv_transform,
        );
    }

    /// A path leaving the asset root is refused, whichever separator it is written with.
    ///
    /// The root is the only boundary between a load and the disk, and a game that loads a path a
    /// player typed — a mod name, a save slot, a level from a server — would otherwise be handing
    /// out the filesystem.
    #[test]
    fn a_path_that_leaves_the_root_is_refused() {
        for escape in ["../secrets", "textures/../../secrets", r"..\secrets", "a/../../b"] {
            assert!(
                matches!(validate_path(escape), Err(AbyssError::InvalidAssetPath(_))),
                "`{escape}` must be refused",
            );
        }
    }

    /// An absolute path is refused too, on both spellings of absolute.
    #[test]
    fn an_absolute_path_is_refused() {
        for absolute in ["/etc/passwd", r"C:\Windows\system32", r"\\server\share"] {
            assert!(
                matches!(validate_path(absolute), Err(AbyssError::InvalidAssetPath(_))),
                "`{absolute}` must be refused",
            );
        }
    }

    /// An ordinary path is accepted, including one with dots that are not `..`.
    #[test]
    fn an_ordinary_path_is_accepted() {
        assert!(validate_path("textures/checker.png").is_ok());
        assert!(validate_path("a.b/c..d/e.png").is_ok(), "`..` inside a name is not a traversal");
        assert!(matches!(validate_path(""), Err(AbyssError::InvalidAssetPath(_))));
    }

    /// A path in a package is checked as the game's are after its id, which must be one: it may
    /// not leave the package, be absolute or empty, or name a package inside it.
    #[test]
    fn a_package_s_path_is_checked_after_its_id() {
        assert!(validate_path("acme.demo://textures/checker.png").is_ok());
        for refused in [
            "acme.demo://../secrets",
            "acme.demo:///etc/passwd",
            "acme.demo://",
            "Acme://textures/a.png",
            "acme://textures/a.png",
            "acme.demo://acme.other://a.png",
        ] {
            assert!(
                matches!(validate_path(refused), Err(AbyssError::InvalidAssetPath(_))),
                "`{refused}` must be refused",
            );
        }
    }

    /// An id says what kind of asset it is, and no kind is zero.
    ///
    /// Every kind numbers from zero, so without the kind in the id a caller holding a number could
    /// pass a mesh where a texture goes and have it quietly work — and zero, an empty slot, would
    /// name the first mesh anybody made.
    #[test]
    fn an_id_says_its_kind_and_zero_names_nothing() {
        assert_eq!(AssetKind::of(AssetKind::Mesh.first()), Some(AssetKind::Mesh));
        assert_eq!(AssetKind::of(AssetKind::Material.first() + 3), Some(AssetKind::Material));
        assert_eq!(AssetKind::of(AssetKind::Image.first() + 7), Some(AssetKind::Image));
        assert_eq!(AssetKind::of(NO_ASSET), None, "an empty slot is no kind of asset");
        assert_eq!(AssetKind::of(u64::MAX), None);

        assert_eq!(named(AssetKind::Material.first() + 3), "material 3");
    }

    /// A spec is the size the other side of the boundary believes it is.
    ///
    /// A hundred and twenty bytes, aligned to eight: two colors, four scalars, a tiling, an offset
    /// and four flags in eighty bytes, then five 64-bit texture ids, with no padding anywhere
    /// because the ids start on an eight-byte boundary. C# asserts the same number against its
    /// `Sequential` mirror, so a field added on one side and not the other is a failing test
    /// rather than a material read out of the wrong bytes — which is the failure this struct would
    /// otherwise have, since it crosses by pointer and nothing checks it per call.
    #[test]
    fn a_material_spec_is_the_size_the_abi_names() {
        assert_eq!(core::mem::size_of::<MaterialSpec>(), 120);
        assert_eq!(core::mem::align_of::<MaterialSpec>(), 8);
    }

    /// Pixels are refused before they reach the GPU unless they are a whole image.
    #[test]
    fn pixels_that_are_not_a_whole_image_are_refused() {
        let four = [255u8; 2 * 2 * 4];

        assert!(image_from_pixels(2, 2, &four, ImageColor::Srgb).is_ok());

        for (width, height, pixels) in
            [(0, 2, &four[..]), (2, 0, &four[..]), (2, 3, &four[..]), (2, 2, &four[..15])]
        {
            assert!(
                matches!(
                    image_from_pixels(width, height, pixels, ImageColor::Srgb),
                    Err(AbyssError::InvalidImage(_))
                ),
                "{width} by {height} from {} bytes must be refused",
                pixels.len(),
            );
        }

        // A whole image of the size asked for, refused only because a side is too long: either.
        let long = vec![0u8; (LARGEST_IMAGE as usize + 1) * 4];
        for (width, height) in [(LARGEST_IMAGE + 1, 1), (1, LARGEST_IMAGE + 1)] {
            assert!(
                matches!(
                    image_from_pixels(width, height, &long, ImageColor::Srgb),
                    Err(AbyssError::InvalidImage(_))
                ),
                "{width} by {height} must be refused"
            );
        }

        assert!(image_from_pixels(LARGEST_IMAGE, 1, &long[4..], ImageColor::Srgb).is_ok());
    }

    /// The color rule decides the format, which is what decides whether the GPU bends the numbers.
    #[test]
    fn pixels_are_srgb_or_linear_as_asked() {
        let one = [10u8, 20, 30, 255];

        let seen = image_from_pixels(1, 1, &one, ImageColor::Srgb).unwrap();
        let data = image_from_pixels(1, 1, &one, ImageColor::Linear).unwrap();

        assert_eq!(seen.texture_descriptor.format, TextureFormat::Rgba8UnormSrgb);
        assert_eq!(data.texture_descriptor.format, TextureFormat::Rgba8Unorm);
        assert_eq!(seen.data.as_deref(), Some(&one[..]), "the bytes are kept as they were given");

        assert_eq!(ImageColor::from_u32(1).unwrap(), ImageColor::Linear);
        assert!(matches!(ImageColor::from_u32(2), Err(AbyssError::InvalidImage(_))));
    }

    /// A mesh's geometry is its corners and its triangles: as its indices say, or every three corners in
    /// turn where it has none; none for one not a list of triangles, or whose indices name no corner or
    /// leave a triangle short.
    #[test]
    fn a_meshs_geometry_is_its_corners_and_triangles() {
        let square = vec![[0.0, 0.0, 0.0], [1.0, 0.0, 0.0], [1.0, 1.0, 0.0], [0.0, 1.0, 0.0]];
        let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());
        mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, square.clone());
        mesh.insert_indices(Indices::U16(vec![0, 1, 2, 0, 2, 3]));
        let read = geometry(&mesh).unwrap();
        assert_eq!(read.positions, square);
        assert_eq!(read.indices, vec![0, 1, 2, 0, 2, 3]);

        let mut listed = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());
        let six: Vec<[f32; 3]> = (0..6).map(|at| [at as f32, 0.0, 0.0]).collect();
        listed.insert_attribute(Mesh::ATTRIBUTE_POSITION, six);
        assert_eq!(geometry(&listed).unwrap().indices, vec![0, 1, 2, 3, 4, 5]);

        mesh.insert_indices(Indices::U32(vec![0, 1, 4]));
        assert!(geometry(&mesh).is_none(), "an index past the corners");
        mesh.insert_indices(Indices::U32(vec![0, 1, 2, 3]));
        assert!(geometry(&mesh).is_none(), "a triangle short");

        let mut lines = Mesh::new(PrimitiveTopology::LineList, RenderAssetUsages::default());
        lines.insert_attribute(Mesh::ATTRIBUTE_POSITION, square);
        assert!(geometry(&lines).is_none(), "lines");
    }
}
