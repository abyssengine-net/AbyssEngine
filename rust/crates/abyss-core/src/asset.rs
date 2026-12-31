//! Assets crossing the boundary, which need a mechanism of their own.
//!
//! Everything else crosses the FFI as plain data at a byte offset: a component is a row of
//! bytes, a field an offset into it, a command's payload a span of values copied wholesale. A
//! `Handle<Mesh>` is a reference-counted pointer into the asset server, not `Copy`, with a
//! destructor, and dropping the last one unloads the asset; copied into a row as bytes, its
//! count would be wrong both ways. So `Mesh3d` and `MeshMaterial3d` cannot be engine
//! components, appear in a declared archetype, or be written through a chunk.
//!
//! Instead [`AssetRegistry`] holds a strong handle per asset and hands back a small integer,
//! plain data that can go anywhere (a command payload, a component, a file), resolved to the
//! handle when the component is inserted. The registry's handle keeps the asset loaded, since a
//! number holds no count. Releasing an id drops that handle; the asset stays while anything
//! else holds it (an entity drawn with it, a material using it). The id goes with the asset
//! and is never reused. See [`held`] and [`AssetRegistry::release`].
//!
//! Only the handle is special: positions, normals, UVs and indices cross as spans in one call,
//! with no per-vertex FFI, and a material's numbers likewise.

mod attach;
mod audio;
pub mod clips;
mod controllers;
mod files;
pub mod held;
#[cfg(feature = "editor")]
pub mod image_font;
mod images;
pub mod index;
mod lifetime;
pub mod localized;
pub mod material_binary;
pub mod material_file;
mod meshes;
mod models;
#[cfg(feature = "editor")]
pub mod pictures;
mod played;
mod rebind;
mod render_textures;
mod shaders;
mod terrains;
pub(crate) mod unread;
#[cfg(feature = "video")]
mod videos;

pub use attach::{attach_material, attach_mesh, attach_meshes};
pub use played::MaterialCopies;
pub(crate) use rebind::rebind_users;
use rebind::{repoint, repoint_from};
use shaders::default_prepass;

#[cfg(test)]
mod clip_rename_tests;
#[cfg(all(test, feature = "editor"))]
mod imported_tests;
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
use bevy_mesh::{
    Indices, Mesh, MeshVertexAttribute, PrimitiveTopology, UvChannel, VertexAttributeValues,
    VertexFormat,
};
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
use crate::surface::{SurfaceMaterial, surface};
use held::Held;
use index::AssetIndex;
use material_file::MaterialFile;

/// The vertex data of a mesh, as it arrives from the caller.
///
/// Borrowed rather than owned: the caller's buffers are valid for the duration of the call and
/// nothing here needs them afterwards, because `Mesh` takes its own copy.
#[derive(Debug, Clone, Copy)]
pub struct MeshData<'a> {
    /// One position per vertex. The only attribute that is not optional - a mesh with no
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
/// corner shading and light levels are. They become `Mesh::ATTRIBUTE_COLOR`, which a material
/// that asks ([`MaterialSpec::vertex_colors`]) multiplies its color by, and a game's shader
/// reads as it likes.
#[derive(Debug, Clone, Copy)]
pub enum MeshColors<'a> {
    /// Red, green, blue and alpha, each from 0 to 1.
    Floats(&'a [[f32; 4]]),
    /// Four bytes a color, red first in memory - `0xAABBGGRR` read as a little-endian `u32` - each
    /// from 0 to 255, kept as bytes: [`MESH_COLOR_BYTES`].
    Packed(&'a [u32]),
}

/// Bevy's color attribute holding four bytes a color rather than four floats, as
/// `Mesh::quantize_colors` leaves it (bevy_mesh 0.20.1, `src/mesh.rs:1226-1233`): a quarter of the
/// size on the GPU, which reads each byte as a fraction of 255, so a shader sees four floats all the
/// same. Every pipeline finds the attribute by its id and takes its format from the mesh
/// (`src/vertex.rs:126-150`).
pub const MESH_COLOR_BYTES: MeshVertexAttribute =
    MeshVertexAttribute { format: VertexFormat::Unorm8x4, ..Mesh::ATTRIBUTE_COLOR };

impl MeshColors<'_> {
    /// How many colors there are: one a vertex, where they are right.
    fn len(&self) -> usize {
        match self {
            Self::Floats(colors) => colors.len(),
            Self::Packed(colors) => colors.len(),
        }
    }
}

impl MeshData<'_> {
    /// Checks the shape of the data before it reaches Bevy.
    ///
    /// A mismatched attribute length otherwise surfaces frames later as a panic inside `wgpu`
    /// naming nothing of the caller's, and an index past the vertices as a GPU out-of-bounds read
    /// (a garbled triangle, a device loss). Both are cheap to find here, where the caller is still
    /// known.
    pub(crate) fn validate(&self) -> AbyssResult<()> {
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
    pub(crate) fn build(&self) -> Mesh {
        // `RenderAssetUsages::default()` keeps the data in the main world as well as uploading it,
        // which is what lets anything later read a mesh back - picking, collision, an inspector.
        // Dropping the main-world copy saves memory and is a decision for whoever has a reason.
        let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());

        mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, self.positions.to_vec());

        if let Some(normals) = self.normals {
            mesh.insert_attribute(Mesh::ATTRIBUTE_NORMAL, normals.to_vec());
        }

        if let Some(uvs) = self.uvs {
            mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, uvs.to_vec());
        }

        match self.colors {
            Some(MeshColors::Floats(colors)) => {
                mesh.insert_attribute(Mesh::ATTRIBUTE_COLOR, colors.to_vec());
            }
            Some(MeshColors::Packed(colors)) => mesh.insert_attribute(
                MESH_COLOR_BYTES,
                VertexAttributeValues::Unorm8x4(
                    colors.iter().map(|packed| packed.to_le_bytes()).collect(),
                ),
            ),
            None => {}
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
/// Only numbers, switches and asset ids, so a file holds a material in full; wide enough for what a glTF
/// material says: base and emissive colors, metallic and roughness, reflectance, the transparency
/// rule and threshold, double-sidedness, **five texture slots**, how often and where those
/// textures are laid on the mesh, and which of its two UV sets each is laid by.
///
/// Clearcoat, transmission, thickness, index of refraction, anisotropy and a turned UV are in
/// `StandardMaterial` but not here: a file's material using them keeps the part described and
/// loses the rest, as a field table says what can be said.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct MaterialSpec {
    /// Its color in sRGB, as a screen shows it, alpha last.
    pub base_color: [f32; 4],
    /// The light the surface gives whatever the lighting is, in sRGB, past 1 for light brighter than
    /// white; black for one that gives none. Its alpha is kept and not used.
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
    /// Whether to ignore lighting entirely, which is how a scene with no light is still visible.
    pub unlit: bool,
    /// Whether to draw both faces of every triangle rather than culling the back one.
    pub double_sided: bool,
    /// Whether the normal map's green channel points the other way, as some exporters write it.
    pub flip_normal_map_y: bool,
    /// Whether to multiply its color by the vertex colors of a mesh drawn with it, where the mesh
    /// has them: a block world's corner shading, a model painted per corner.
    pub vertex_colors: bool,
    /// Which [`AlphaKind`] this surface is drawn under, as a number: C# can pass any, and
    /// [`MaterialSpec::build`] refuses one that names no rule rather than reading it as one.
    pub alpha_mode: u32,
    /// An image id to tint by, or [`NO_ASSET`].
    ///
    /// **A texture still loading is not an error**, here or in any slot: the material holds the
    /// handle and Bevy draws the fallback until the bytes arrive, so a scene set up on its first
    /// frame is right once the file lands.
    pub base_color_texture: u64,
    /// An image id whose colors are emitted, multiplied by [`MaterialSpec::emissive`].
    pub emissive_texture: u64,
    /// An image id holding roughness in green and metalness in blue, as glTF packs them.
    pub metallic_roughness_texture: u64,
    /// An image id holding tangent-space normals.
    pub normal_map_texture: u64,
    /// An image id whose red channel darkens ambient light, as glTF bakes it.
    pub occlusion_texture: u64,
    /// The texture slots laid by the mesh's second UV set rather than its first, a bit each in
    /// [`STANDARD_TEXTURES`](material_file::STANDARD_TEXTURES)' order: base color 1, emissive 2,
    /// metallic-roughness 4, normal map 8, occlusion 16. A mesh with no second set lays them by its
    /// first (bevy_pbr 0.20.1, `src/render/pbr_fragment.wesl:134`).
    ///
    /// Last, and followed by four bytes of padding, which a copy need not keep: C# compares two
    /// specs up to the end of this field.
    pub uv1_textures: u32,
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
            unlit: false,
            double_sided: false,
            flip_normal_map_y: false,
            vertex_colors: false,
            alpha_mode: AlphaKind::Opaque as u32,
            base_color_texture: NO_ASSET,
            emissive_texture: NO_ASSET,
            metallic_roughness_texture: NO_ASSET,
            normal_map_texture: NO_ASSET,
            occlusion_texture: NO_ASSET,
            uv1_textures: 0,
        }
    }
}

/// The handles a [`MaterialSpec`]'s five texture slots resolve to.
///
/// Separate from the spec for the reason the whole asset boundary exists: a `Handle<Image>` is
/// reference-counted and has a destructor, so it cannot sit in a `#[repr(C)]` struct that crosses
/// the FFI. The spec carries ids and this carries what they resolve to - which is also what lets a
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
    /// The material this spec and these textures amount to.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`] if [`MaterialSpec::alpha_mode`] is not a rule this build
    /// names.
    pub fn build(&self, textures: MaterialTextures) -> AbyssResult<SurfaceMaterial> {
        let [r, g, b, a] = self.base_color;
        let [er, eg, eb, ea] = self.emissive;
        let linear = crate::material_values::srgb_to_linear;
        let alpha = AlphaKind::from_u32(self.alpha_mode)?;
        let double_sided = self.double_sided;
        let channel = |slot: usize| {
            if self.uv1_textures & (1 << slot) != 0 { UvChannel::Uv1 } else { UvChannel::Uv0 }
        };

        let base = StandardMaterial {
            base_color: Color::linear_rgba(linear(r), linear(g), linear(b), a),
            emissive: LinearRgba::new(linear(er), linear(eg), linear(eb), ea),
            metallic: self.metallic,
            perceptual_roughness: self.perceptual_roughness,
            reflectance: self.reflectance,
            unlit: self.unlit,
            flip_normal_map_y: self.flip_normal_map_y,
            alpha_mode: alpha.to_bevy(self.alpha_cutoff),
            double_sided,
            // `double_sided` and `cull_mode` are two fields upstream and one idea in a glTF file,
            // and setting only the first lights the back faces as though they faced the other way
            // while still culling them. Bevy's own conversion sets both from the file's one flag
            // (bevy_pbr 0.20.1, `src/gltf.rs:33`), so this does too.
            cull_mode: if double_sided { None } else { Some(Face::Back) },
            // Bevy's surface takes a UV as `uv_transform * (uv, 1)` before any texture is read
            // (bevy_pbr 0.20.1, `src/render/pbr_fragment.wesl:131`), so a scale and a move are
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
            base_color_channel: channel(0),
            emissive_channel: channel(1),
            metallic_roughness_channel: channel(2),
            normal_map_channel: channel(3),
            occlusion_channel: channel(4),
            ..Default::default()
        };
        Ok(surface(base, self.vertex_colors))
    }
}

/// The id that means "no asset", for a field that may be empty.
///
/// Zero, because every id carries its kind in its top byte and no kind is zero (see [`held`]).
/// Using a number rather than an `Option` keeps a `#[repr(C)]` struct a plain array of numbers,
/// which is what lets C# mirror it exactly - and zero means a zeroed struct names no textures.
pub const NO_ASSET: u64 = 0;

/// What the numbers in an image made from pixels are.
///
/// # Why a caller has to say
///
/// The same bytes are two different pictures. A color somebody looks at is stored the way a
/// screen shows it, sRGB, and the GPU turns it linear as it reads it; a normal map or a mask is
/// numbers, and turning those would bend them. A file says which it is in its format or its
/// sidecar, and pixels made in code come with nobody saying - so the call does.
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
/// texture's are in [`ImportSettings`], and how many mipmaps it carries - what an atlas of pixel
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
    /// image's top level alone into a texture it can copy into (see [`crate::texture::read`]),
    /// which would leave the mipmaps of the pixels before under new ones.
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
/// average of the two by two above it - the last row or column of an odd side counted twice - in
/// light where the pixels are color, and weighted by alpha, so the clear texels of a cut-out do not
/// darken the edge of what is not clear.
pub(crate) fn mipmapped(width: u32, height: u32, top: &[u8], srgb: bool, levels: u32) -> Vec<u8> {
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
/// **A load is not finished when it is asked for:** `AssetServer::load` returns a handle at once
/// and reads on a task pool. The id is already a real handle a material or an entity can use; this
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
    /// Its file is not there - deleted while it was loaded, or gone before it was asked for - and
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
    /// id C# knows - which an inspector, and a test, needs to ask what an entity is drawn with.
    meshes: Held<Mesh>,
    materials: Held<SurfaceMaterial>,
    images: Held<Image>,
    /// How each image made from pixels was told to be drawn, by its id: what its new pixels are
    /// drawn as again. See [`AssetRegistry::set_image_sampling`].
    image_samplings: HashMap<u64, ImageSampling>,
    /// What each loaded asset came from, by the id it is known by.
    ///
    /// Only ids that came from a file appear. A mesh built from vertex data a caller supplied has
    /// no entry, because there is no file to name - which is the difference a scene file has to
    /// be able to tell.
    paths: HashMap<u64, String>,
    /// Paths already loaded, so asking twice for the same file is one load and one id.
    ///
    /// **Per kind, not one map.** `models/thing.gltf#Mesh0/Primitive0` is a mesh,
    /// `models/thing.gltf#Material0` is a material and `textures/checker.png` is an image, and
    /// nothing stops a caller from asking for any of them as any other - a single table would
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
    /// Each material a material file's was before a reload made the file's another - switched
    /// between Bevy's own surface and a shader - by its id and its asset, with the id of the one
    /// the file's is now: a snapshot taken before, Play's or an undo's, still holds the old one,
    /// and what it puts back is drawn with the file's as it is now; see
    /// [`follow_replaced`](Self::follow_replaced).
    replaced_materials: Vec<(u64, ReplacedMaterial, u64)>,
    /// The materials standing for a material file that is not there - deleted while it was loaded,
    /// or gone before a scene named it - each drawn magenta and known by the file's path, so a
    /// scene saves it and the file put back is read into it; see
    /// [`missing_material`](Self::missing_material).
    missing_materials: std::collections::HashSet<u64>,
    /// Where each material's description comes from, by id.
    ///
    /// See [`MaterialSource`]. The two cases are not "created" and "loaded" for their own sake:
    /// they are the two answers to *who said what this surface is*, and only one of them can be
    /// answered without reading an asset.
    material_sources: HashMap<u64, MaterialSource>,
    /// How many times each mesh made by code has had its data replaced, by id: what a collider of
    /// it asks to know whether it is still the mesh it was made of. See
    /// [`AssetRegistry::update_mesh`].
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
    /// import goes only once nothing importing it is left. See
    /// [`fetch_imports`](Self::fetch_imports).
    shader_imports: HashMap<u64, Vec<Handle<Shader>>>,
    /// Every variant of each shader drawing has asked for, by the shader's path; see
    /// [`crate::shading::variants`]. Kept as long as the world, so a shader let go of and read
    /// again does not write down again what was drawn of it before.
    drawn: HashMap<String, Arc<DrawnVariants>>,
    /// The compiled variants of each shader, by its path, while shaders are drawn from compiled
    /// variants; `None` while they are drawn from their text. See
    /// [`AssetRegistry::use_compiled_shaders`].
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
    /// Images inside a model - a model's `#Texture0` - asked for before its import has landed: a
    /// handle each, filled in as [`AssetRegistry::use_imported`] lands it. A model is never read
    /// from its source.
    awaiting_images: bevy_platform::collections::HashSet<u64>,
    /// Models imported into the project's cache, by the path of their source, `models/x.gltf`:
    /// the file every mesh of the path is read out of instead. See
    /// [`AssetRegistry::use_imported_model`] and [`crate::model`].
    model_imports: HashMap<String, PathBuf>,
    /// Meshes a package's or the game's importer made, by the path they are loaded by -
    /// `rocks.vox#Rock`, or the file's own path for its first - in the editor: the file each is
    /// kept in, and its label there. See [`AssetRegistry::use_imported_mesh`].
    mesh_imports: HashMap<String, (PathBuf, String)>,
    /// Materials a package's or the game's importer made, by the path they are loaded by, in the
    /// editor: the material file each is kept as. See [`AssetRegistry::use_imported_material`].
    material_imports: HashMap<String, PathBuf>,
    /// Clips a package's or the game's importer made, by the path they are loaded by -
    /// `hero.ase#Walk`, or the file's own path for its first - in the editor: the clip file each is
    /// kept as. See [`AssetRegistry::use_imported_clip`].
    clip_imports: HashMap<String, PathBuf>,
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
    /// What each render texture's file says, by the id of its picture; see [`render_textures`].
    render_textures: HashMap<u64, crate::render_texture::RenderTextureFile>,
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
            mesh_imports: HashMap::default(),
            material_imports: HashMap::default(),
            clip_imports: HashMap::default(),
            model_descriptions: HashMap::default(),
            described_models: Vec::new(),
            mesh_reads: HashMap::default(),
            reading_meshes: Default::default(),
            failed_meshes: Default::default(),
            packs: Packs::default(),
            render_textures: HashMap::default(),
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
    materials: Vec<(u64, Handle<SurfaceMaterial>, u32)>,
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
    /// A [`SurfaceMaterial`], a material id of [`AssetKind::Material`].
    Standard(Handle<SurfaceMaterial>),
    /// A [`ShaderMaterial`], a material id of [`AssetKind::ShaderMaterial`].
    Shaded(Handle<ShaderMaterial>),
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

/// The piece `label` of the file at `path` an importer made, `rocks.vox#Atlas`, as a packed
/// material names it beside its file's identity; the file itself for none.
fn piece_of(path: String, label: Option<&str>) -> String {
    match label {
        Some(label) => format!("{path}#{label}"),
        None => path,
    }
}

/// Whether an asset's source is still being read by the asset server: never, for one it was
/// never asked for.
fn source_loading<A: bevy_asset::Asset>(world: &World, handle: &Handle<A>) -> bool {
    world.get_resource::<AssetServer>().is_some_and(|server| {
        matches!(server.get_load_state(handle.id()), Some(LoadState::Loading))
    })
}

/// A material by its asset alone, which a handle need not be kept to name: what
/// [`AssetRegistry::follow_replaced`] looks for on entities.
#[derive(Clone, Copy, Debug, PartialEq)]
enum ReplacedMaterial {
    Standard(bevy_asset::AssetId<SurfaceMaterial>),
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

/// Names for a message, `a`, `b` and `c`, or `nothing` for none.
pub(crate) fn listed<'a>(names: impl Iterator<Item = &'a str>) -> String {
    let names: Vec<String> = names.map(|name| format!("`{name}`")).collect();

    match names.as_slice() {
        [] => "nothing".to_owned(),
        [one] => one.clone(),
        [rest @ .., last] => format!("{} and {last}", rest.join(", ")),
    }
}

/// A file a model names relative to itself, by its path under the asset root, as the model's
/// prefab names it - in the model's package, for a package's model - none for one outside it.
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
/// in a browser, `assets` at the root of the page's disk (see `crate::web`), as Bevy has no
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
/// joining, so `../../etc/passwd` is a file read, and a game that loads a path a player typed -
/// a mod name, a save slot, a level from a server - would be handing out the disk. Rejecting the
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

/// Puts a material on an entity and takes away one of the other type, which would be drawn too.
fn give(entity: &mut bevy_ecs::world::EntityWorldMut, material: AnyMaterial) {
    match material {
        AnyMaterial::Standard(material) => {
            entity.remove::<bevy_pbr::MeshMaterial3d<ShaderMaterial>>();
            entity.insert(bevy_pbr::MeshMaterial3d(material));
        }
        AnyMaterial::Shaded(material) => {
            entity.remove::<bevy_pbr::MeshMaterial3d<SurfaceMaterial>>();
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
/// for one the engine did not create, or none - a `Mesh3d` added from Add Component holds none.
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

/// A mesh's geometry: its corners, and the indices of each triangle's - every three corners in turn
/// for a list without indices. `None` for a mesh not drawn as a list of triangles, whose positions
/// are not three floats, whose data went to the renderer alone, or whose indices name no corner.
pub fn geometry(mesh: &Mesh) -> Option<Geometry> {
    if mesh.primitive_topology() != PrimitiveTopology::TriangleList {
        return None;
    }

    // Asked by the fallible accessors: the others panic on a mesh whose data went to the renderer
    // alone.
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
/// did not make or load, or none - a `Sprite` added from Add Component draws Bevy's default image.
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

/// Has an entity's sprite draw an image, by the id the caller holds - [`NO_ASSET`] for none, which
/// draws Bevy's default - giving it a `Sprite` drawing it if it carries none. False where the
/// entity is gone.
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

/// The id of the material an entity carries, of whichever type: a mesh's, a UI element's or a
/// sprite's.
fn drawn_with(entity: &bevy_ecs::world::EntityRef, registry: &AssetRegistry) -> Option<u64> {
    if let Some(material) = entity.get::<bevy_pbr::MeshMaterial3d<SurfaceMaterial>>() {
        return registry.material_id(&material.0);
    }
    #[cfg(feature = "ui")]
    if let Some(material) =
        entity.get::<bevy_ui_render::ui_material::MaterialNode<ShaderMaterial>>()
    {
        return registry.shaded_id(&material.0);
    }
    if let Some(shading) = entity.get::<crate::sprite::material::SpriteShading>()
        && shading.material != Handle::default()
    {
        return registry.shaded_id(&shading.material);
    }

    registry.shaded_id(&entity.get::<bevy_pbr::MeshMaterial3d<ShaderMaterial>>()?.0)
}

#[cfg(test)]
mod tests;
