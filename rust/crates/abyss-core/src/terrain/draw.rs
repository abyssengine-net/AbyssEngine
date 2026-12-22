//! A terrain drawn: its material and shaders, the patches it is drawn as, and the textures they
//! read.
//!
//! # Lifted by the GPU
//!
//! Every patch of every terrain draws the same small grid ([`GRID`], [`lod::PATCH`] squares a
//! side), its entity's [`MeshTag`] saying which patch it is ([`lod::Patch::tag`]); the vertex
//! stage places each point of it on the ground, reading the heights from a texture
//! (`shaders/terrain.wesl`, `placed`). Nothing is made again on the CPU as the camera moves but
//! which patches are drawn ([`lod::select`]), and an edit changes a texture, not meshes.
//!
//! # Its material
//!
//! [`TerrainMaterial`] is the engine's own, not an extension of Bevy's standard one: a terrain
//! reads none of a standard material's textures, and binding them as well as its own would pass
//! the 16 textures a shader stage may read on WebGL2. Its fragment stage makes the surface from
//! the layers and lights it with Bevy's own functions, so it is lit, shadowed, fogged and
//! deferred as every other surface (`shaders/terrain_fragment.wesl`). The prepass, the shadow
//! passes and the deferred prepass place the grid as the main pass does
//! (`shaders/terrain_prepass.wesl`), so their depth is of what is seen.
//!
//! # Its textures
//!
//! A terrain's heights ([`heights_image`]), slopes ([`slopes_image`]) and weights
//! ([`weights_image`]) are made from its file's terrain as the world holds it, again each time
//! the world holds a newer one. Its layers' maps are three texture arrays, a layer each
//! ([`layer_array`]); a kind of map no layer has is not read at all, the shader made without it
//! ([`TerrainKey`]), and a layer without one is drawn with its numbers.
//!
//! # Changed in place
//!
//! A brush's step changes a rectangle of the terrain the world holds ([`super::Edit`]), and only
//! that rectangle of its textures is made again and written to the GPU, every mipmap of it
//! ([`TerrainUploads`]): the smaller mipmaps of its slopes and weights averaged up from the ones
//! below, kept once a terrain is first changed so ([`Chains`]), summed as a whole texture's are,
//! so they hold the same numbers. A texture made whole again at the same size has its smaller
//! mipmaps written so too, as Bevy writes only an image's largest when it keeps its texture
//! (bevy_render 0.20.1, `src/texture/gpu_image.rs:84`).

use bevy_app::{App, Plugin, PostUpdate};
use bevy_asset::{Asset, AssetEvent, AssetId, AssetServer, Assets, Handle, RenderAssetUsages};
use bevy_camera::primitives::Aabb;
use bevy_camera::visibility::{NoAutoAabb, RenderLayers, Visibility, VisibilitySystems};
use bevy_camera::{Camera, Camera3d};
use bevy_color::{ColorToComponents, LinearRgba, Srgba};
use bevy_ecs::prelude::*;
use bevy_ecs::system::SystemParam;
use bevy_image::{Image, ImageAddressMode, ImageFilterMode, ImageSampler, ImageSamplerDescriptor};
use bevy_light::{NotShadowCaster, NotShadowReceiver};
use bevy_material::OpaqueRendererMethod;
use bevy_math::{UVec2, UVec4, Vec2, Vec3, Vec4};
use bevy_mesh::{Indices, Mesh, Mesh3d, MeshTag, MeshVertexBufferLayoutRef, PrimitiveTopology};
use bevy_pbr::wireframe::NoWireframe;
use bevy_pbr::{Material, MaterialPipeline, MaterialPipelineKey, MeshMaterial3d};
use bevy_platform::collections::{HashMap, HashSet};
use bevy_reflect::TypePath;
use bevy_render::render_asset::RenderAssets;
use bevy_render::render_resource::{
    AsBindGroup, Extent3d, Origin3d, RenderPipelineDescriptor, ShaderType,
    SpecializedMeshPipelineError, TexelCopyBufferLayout, TextureDataOrder, TextureDimension,
    TextureFormat, TextureViewDescriptor, TextureViewDimension,
};
use bevy_render::renderer::RenderQueue;
use bevy_render::texture::GpuImage;
use bevy_render::{ExtractSchedule, Render, RenderApp, RenderSystems};
use bevy_shader::{Shader, ShaderDefVal, ShaderRef};
use bevy_transform::components::{GlobalTransform, Transform};

use super::data::{MAX_LAYERS, Region, TerrainData};
use super::lod::{self, Ground};
use super::{Changed, Held, Terrain, TerrainFiles, TerrainLayer, TerrainPatch};
use crate::engine::EngineOwned;
use crate::render::{Showing, Shown, seen_now};

/// The module every terrain shader imports, `abyss_core::terrain`: the material's bindings, where
/// a point of a patch lies, and the surface the layers make.
pub const TERRAIN_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("7c4e2a91-3b5d-4f86-a0e1-9d2c6b8f4a17");

/// A patch's vertex stage in the main pass.
const VERTEX_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("2e8b5f13-6a4c-4d97-b1f0-8c3e7a2d5b64");

/// A patch's vertex stage in the prepass, the shadow passes and the deferred prepass, and the
/// prepass's fragment stage.
const PREPASS_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("9f1d3c75-8b2e-4a60-93c4-5e7a1b9d2f38");

/// The fragment stage, in the main pass and the deferred prepass.
const FRAGMENT_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("4a6c8e20-1d3f-4b57-8e9a-0c2b4d6f8a13");

pub(crate) const TERRAIN_SOURCE: &str = include_str!("shaders/terrain.wesl");
pub(crate) const VERTEX_SOURCE: &str = include_str!("shaders/terrain_vertex.wesl");
pub(crate) const PREPASS_SOURCE: &str = include_str!("shaders/terrain_prepass.wesl");
pub(crate) const FRAGMENT_SOURCE: &str = include_str!("shaders/terrain_fragment.wesl");

/// Each shader, its source, and where Bevy finds it: an embedded path, which names the module the
/// others import it by (bevy_shader 0.20.1, `src/shader_cache.rs`, `wesl_module_path`).
const SHADERS: [(Handle<Shader>, &str, &str); 4] = [
    (TERRAIN_SHADER, TERRAIN_SOURCE, "embedded://abyss_core/terrain.wesl"),
    (VERTEX_SHADER, VERTEX_SOURCE, "embedded://abyss_core/terrain_vertex.wesl"),
    (PREPASS_SHADER, PREPASS_SOURCE, "embedded://abyss_core/terrain_prepass.wesl"),
    (FRAGMENT_SHADER, FRAGMENT_SOURCE, "embedded://abyss_core/terrain_fragment.wesl"),
];

/// The grid every patch draws: [`lod::PATCH`] squares a side, each point at `(x, 0, z)` in
/// squares. Only the GPU holds it, so nothing that reads meshes on the CPU - picking, the
/// navigation bake, the editor's outline - takes it for something to read.
pub const GRID: Handle<Mesh> = bevy_asset::uuid_handle!("d3a5c7e9-2b4d-4f61-8a3c-5e7b9d1f3a52");

/// What a terrain whose layers have no map of a kind binds for that kind: two layers of a texel,
/// never read. Two, as WebGL2 binds a texture of one layer as no array (wgpu-hal 30.0.2,
/// `src/gles/mod.rs:514-526`), and Bevy's own fallback for an array has one.
pub const NO_MAPS: Handle<Image> = bevy_asset::uuid_handle!("5b7d9f1a-3c5e-4a72-9b4d-6f8a0c2e4b73");

/// A terrain as its shaders read it (`Terrain` in `shaders/terrain.wesl`).
#[derive(Clone, Copy, Debug, Default, PartialEq, ShaderType)]
pub struct TerrainUniform {
    /// Its width along X, its full height, its length along Z, and how many cells a side it has.
    pub size: Vec4,
    /// How many layers it has, places it is drawn finely around, and levels of detail.
    pub counts: UVec4,
    /// Which of its layers have a color map, a normal map and a mask, a bit each.
    pub maps: UVec4,
    /// The places, in its own space.
    pub centers: [Vec4; lod::CENTERS],
    /// How far each level is drawn, in its own lengths, four levels a vector.
    pub ranges: [Vec4; lod::MAX_LEVELS / 4],
    /// Each layer's 1 / its tile's width and 1 / its length, its metallic and its roughness.
    pub layers: [Vec4; MAX_LAYERS],
    /// Each layer's tint, linear.
    pub tints: [Vec4; MAX_LAYERS],
}

/// How a terrain is drawn: what its shaders read. See the module's notes.
#[derive(Asset, AsBindGroup, TypePath, Clone, Debug)]
#[bind_group_data(TerrainKey)]
pub struct TerrainMaterial {
    /// The terrain's size, its layers' numbers, and where it is drawn finely around.
    #[uniform(0)]
    pub ground: TerrainUniform,
    /// Each sample's height, 0 to 65535.
    #[texture(1, sample_type = "u_int")]
    pub heights: Handle<Image>,
    /// Each sample's slope along X and along Z.
    #[texture(2)]
    #[sampler(3)]
    pub slopes: Handle<Image>,
    /// Layers 1 to 4's weights at each sample.
    #[texture(4)]
    pub weights: Handle<Image>,
    /// Layers 5 to 8's weights at each sample, or [`weights`](Self::weights) again where none of
    /// them has any.
    #[texture(5)]
    pub more_weights: Handle<Image>,
    /// The layers' color maps, a layer each, or [`NO_MAPS`].
    #[texture(6, dimension = "2d_array")]
    #[sampler(7)]
    pub color_maps: Handle<Image>,
    /// The layers' normal maps, or [`NO_MAPS`].
    #[texture(8, dimension = "2d_array")]
    pub normal_maps: Handle<Image>,
    /// The layers' masks, or [`NO_MAPS`].
    #[texture(9, dimension = "2d_array")]
    pub mask_maps: Handle<Image>,
}

/// Which shader a terrain's material is drawn with: without a kind of map none of its layers has,
/// and without the second weights where none of layers 5 to 8 has weight.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Hash)]
pub struct TerrainKey {
    /// Some layer has a color map.
    pub color_maps: bool,
    /// Some layer has a normal map.
    pub normal_maps: bool,
    /// Some layer has a mask.
    pub mask_maps: bool,
    /// Some of layers 5 to 8 has weight somewhere.
    pub second_weights: bool,
}

impl From<&TerrainMaterial> for TerrainKey {
    fn from(material: &TerrainMaterial) -> Self {
        Self {
            color_maps: material.color_maps.id() != NO_MAPS.id(),
            normal_maps: material.normal_maps.id() != NO_MAPS.id(),
            mask_maps: material.mask_maps.id() != NO_MAPS.id(),
            second_weights: material.more_weights.id() != material.weights.id(),
        }
    }
}

impl TerrainKey {
    /// The shader's switches it turns on.
    pub fn defs(self) -> Vec<ShaderDefVal> {
        [
            (self.color_maps, "TERRAIN_COLOR_MAPS"),
            (self.normal_maps, "TERRAIN_NORMAL_MAPS"),
            (self.mask_maps, "TERRAIN_MASK_MAPS"),
            (self.second_weights, "TERRAIN_SECOND_WEIGHTS"),
        ]
        .into_iter()
        .filter(|(on, _)| *on)
        .map(|(_, name)| name.into())
        .collect()
    }
}

impl Material for TerrainMaterial {
    fn vertex_shader() -> ShaderRef {
        ShaderRef::Handle(VERTEX_SHADER)
    }

    fn fragment_shader() -> ShaderRef {
        ShaderRef::Handle(FRAGMENT_SHADER)
    }

    fn prepass_vertex_shader() -> ShaderRef {
        ShaderRef::Handle(PREPASS_SHADER)
    }

    fn prepass_fragment_shader() -> ShaderRef {
        ShaderRef::Handle(PREPASS_SHADER)
    }

    fn deferred_vertex_shader() -> ShaderRef {
        ShaderRef::Handle(PREPASS_SHADER)
    }

    fn deferred_fragment_shader() -> ShaderRef {
        ShaderRef::Handle(FRAGMENT_SHADER)
    }

    /// As a camera draws its opaque surfaces, forward or deferred.
    fn opaque_render_method(&self) -> OpaqueRendererMethod {
        OpaqueRendererMethod::Auto
    }

    fn specialize(
        _: &MaterialPipeline,
        descriptor: &mut RenderPipelineDescriptor,
        _: &MeshVertexBufferLayoutRef,
        key: MaterialPipelineKey<Self>,
    ) -> Result<(), SpecializedMeshPipelineError> {
        let defs = key.bind_group_data.defs();
        descriptor.vertex.shader_defs.extend(defs.iter().cloned());
        if let Some(fragment) = descriptor.fragment.as_mut() {
            fragment.shader_defs.extend(defs);
        }
        Ok(())
    }
}

/// Gives a drawn world what draws Terrains: their material, its shaders, the grid and the
/// patches.
pub(super) fn install(app: &mut App) {
    if !app.is_plugin_added::<bevy_pbr::MaterialPlugin<TerrainMaterial>>() {
        app.add_plugins(bevy_pbr::MaterialPlugin::<TerrainMaterial>::default());
    }
    app.add_plugins(TerrainAssets);
    // And the editor's grid on their ground; see `super::grid`.
    #[cfg(feature = "editor")]
    super::grid::install(app);
    drawing(app);
}

/// What keeps each terrain's textures, material and patches, among what reads Terrains
/// (`super::TerrainsRead`): after Bevy has placed every entity, so the patches are where their
/// terrain and the cameras are this frame, after the files wanted are asked for, and before Bevy
/// says which images and materials changed, so the renderer takes each the frame it is made (as
/// `crate::particles::draw` says).
///
/// And before Bevy carries each entity's visibility to what it culls by, so a patch shown or
/// spawned this frame is seen this frame: the two would otherwise run in either order, and in a
/// frame the patches chosen outnumber the last frame's, those shown again would be culled as still
/// hidden, a hole in the ground for that frame.
pub(crate) fn drawing(app: &mut App) {
    app.init_resource::<DrawnTerrains>();
    #[cfg(not(feature = "editor"))]
    let kept = (forget_terrains, draw_terrains).chain();
    // And in the editor the Scene panel's grid on their ground, once their patches are kept, so a
    // twin of one shown or made this frame is seen this frame too; see `super::grid`.
    #[cfg(feature = "editor")]
    let kept = {
        app.init_resource::<super::grid::TerrainGrids>();
        (forget_terrains, draw_terrains, super::grid::draw_grids).chain()
    };
    app.add_systems(
        PostUpdate,
        kept.after(super::want_files)
            .before(VisibilitySystems::VisibilityPropagate)
            .in_set(super::TerrainsRead),
    );
}

/// Puts the terrain shaders, the grid and [`NO_MAPS`] where the material finds them, last, after
/// every plugin that might have made the collections again; as the particles' are put.
struct TerrainAssets;

impl Plugin for TerrainAssets {
    fn build(&self, _: &mut App) {}

    fn finish(&self, app: &mut App) {
        let world = app.world_mut();
        if let Some(mut shaders) = world.get_resource_mut::<Assets<Shader>>() {
            for (handle, source, path) in SHADERS {
                shaders.insert(handle.id(), Shader::from_wesl(source, path)).ok();
            }
        }
        if let Some(mut meshes) = world.get_resource_mut::<Assets<Mesh>>() {
            meshes.insert(GRID.id(), grid()).ok();
        }
        if let Some(mut images) = world.get_resource_mut::<Assets<Image>>() {
            images.insert(NO_MAPS.id(), no_maps()).ok();
        }
        if let Some(render) = app.get_sub_app_mut(RenderApp) {
            render
                .init_resource::<UploadsTaken>()
                .add_systems(ExtractSchedule, take_uploads)
                .add_systems(Render, write_uploads.in_set(RenderSystems::PrepareResources));
            app.init_resource::<TerrainUploads>();
        }
    }
}

/// A part of a texture to write: which texture, which of its mipmaps, from which texel, how many
/// texels each way, and the texels, row by row.
#[derive(Clone, Debug, PartialEq)]
pub(crate) struct Upload {
    pub image: AssetId<Image>,
    pub level: u32,
    pub from: UVec2,
    pub size: UVec2,
    pub bytes: Vec<u8>,
}

/// The parts of textures drawing terrains wrote this frame, which the renderer takes. There only
/// with a renderer, so none pile up without one.
#[derive(Resource, Default)]
pub(crate) struct TerrainUploads(pub Vec<Upload>);

/// The parts of textures the render world took this frame.
#[derive(Resource, Default)]
struct UploadsTaken(Vec<Upload>);

/// Takes the parts of textures the main world wrote this frame.
fn take_uploads(mut main: ResMut<bevy_render::MainWorld>, mut taken: ResMut<UploadsTaken>) {
    if let Some(mut uploads) = main.get_resource_mut::<TerrainUploads>() {
        taken.0.append(&mut uploads.0);
    }
}

/// Writes each part of a texture taken, after Bevy has made this frame's images, so a part of one
/// made whole again this frame is written over it. A texture not made is left out: one made
/// whole again later is made from its image.
fn write_uploads(
    mut taken: ResMut<UploadsTaken>,
    images: Res<RenderAssets<GpuImage>>,
    queue: Res<RenderQueue>,
) {
    for upload in taken.0.drain(..) {
        let Some(image) = images.get(upload.image) else {
            continue;
        };
        let texel = image.texture_descriptor.format.block_copy_size(None).unwrap_or(1);
        let mut target = image.texture.as_image_copy();
        target.mip_level = upload.level;
        target.origin = Origin3d { x: upload.from.x, y: upload.from.y, z: 0 };
        queue.write_texture(
            target,
            &upload.bytes,
            TexelCopyBufferLayout {
                offset: 0,
                bytes_per_row: Some(upload.size.x * texel),
                rows_per_image: Some(upload.size.y),
            },
            Extent3d { width: upload.size.x, height: upload.size.y, depth_or_array_layers: 1 },
        );
    }
}

/// [`GRID`]: points `(x, 0, z)` for each `x` and `z` from 0 to [`lod::PATCH`], row by row along Z,
/// each square two triangles parted by the diagonal from its `(x, z)` corner to its
/// `(x + 1, z + 1)` one, as the ground's own cells are (`super::data`), facing up.
pub fn grid() -> Mesh {
    let side = lod::PATCH + 1;
    let positions: Vec<[f32; 3]> =
        (0..side).flat_map(|z| (0..side).map(move |x| [x as f32, 0.0, z as f32])).collect();
    let mut indices = Vec::with_capacity((lod::PATCH * lod::PATCH * 6) as usize);
    for z in 0..lod::PATCH {
        for x in 0..lod::PATCH {
            let corner = z * side + x;
            let (along, across, far) = (corner + 1, corner + side, corner + side + 1);
            indices.extend_from_slice(&[corner, far, along, corner, across, far]);
        }
    }
    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::RENDER_WORLD);
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, positions);
    mesh.insert_indices(Indices::U32(indices));
    mesh
}

/// [`NO_MAPS`]'s texels: two layers of one, sampled as the layers' maps are.
fn no_maps() -> Image {
    array_image(1, 1, 2, 1, TextureFormat::Rgba8Unorm, vec![0; 8])
}

/// How a terrain's layers' maps are sampled: repeated over the ground, blended between texels and
/// their mipmaps, and sharp at a grazing angle.
fn layer_sampler() -> ImageSamplerDescriptor {
    let mut sampler = ImageSamplerDescriptor {
        address_mode_u: ImageAddressMode::Repeat,
        address_mode_v: ImageAddressMode::Repeat,
        address_mode_w: ImageAddressMode::Repeat,
        ..ImageSamplerDescriptor::default()
    };
    sampler.set_filter(ImageFilterMode::Linear);
    sampler.anisotropy_clamp = 4;
    sampler
}

/// How the textures holding a value a sample are sampled: blended between samples and their
/// mipmaps, and kept to the terrain's edge.
fn ground_sampler() -> ImageSamplerDescriptor {
    let mut sampler = ImageSamplerDescriptor {
        address_mode_u: ImageAddressMode::ClampToEdge,
        address_mode_v: ImageAddressMode::ClampToEdge,
        address_mode_w: ImageAddressMode::ClampToEdge,
        ..ImageSamplerDescriptor::default()
    };
    sampler.set_filter(ImageFilterMode::Linear);
    sampler
}

/// A texture array of `layers` layers `width` by `height` texels in `format`, `levels` mipmaps
/// each, its `data` layer by layer, each layer's mipmaps after it; only the GPU keeps it.
fn array_image(
    width: u32,
    height: u32,
    layers: u32,
    levels: u32,
    format: TextureFormat,
    data: Vec<u8>,
) -> Image {
    let size = Extent3d { width, height, depth_or_array_layers: layers };
    let mut image =
        Image::new_uninit(size, TextureDimension::D2, format, RenderAssetUsages::RENDER_WORLD);
    image.data = Some(data);
    image.data_order = TextureDataOrder::LayerMajor;
    image.texture_descriptor.mip_level_count = levels;
    image.texture_view_descriptor = Some(TextureViewDescriptor {
        dimension: Some(TextureViewDimension::D2Array),
        ..TextureViewDescriptor::default()
    });
    image.sampler = ImageSampler::Descriptor(layer_sampler());
    image
}

/// A texture `width` by `height` texels in `format`, `levels` mipmaps, its `data` the largest
/// first; only the GPU keeps it.
fn flat_image(width: u32, height: u32, levels: u32, format: TextureFormat, data: Vec<u8>) -> Image {
    let size = Extent3d { width, height, depth_or_array_layers: 1 };
    let mut image =
        Image::new_uninit(size, TextureDimension::D2, format, RenderAssetUsages::RENDER_WORLD);
    image.data = Some(data);
    image.texture_descriptor.mip_level_count = levels;
    image.sampler = ImageSampler::Descriptor(ground_sampler());
    image
}

/// How many mipmaps a texture `width` by `height` has, down to a texel.
fn levels_of(width: u32, height: u32) -> u32 {
    32 - width.max(height).leading_zeros()
}

/// The heights of `data` as the vertex stage reads them: a texel a sample, each its height as a
/// whole number, which every GPU reads whole from the vertex stage.
pub fn heights_image(data: &TerrainData) -> Image {
    let side = data.resolution();
    let bytes = data.heights().iter().flat_map(|height| height.to_le_bytes()).collect();
    flat_image(side, side, 1, TextureFormat::R16Uint, bytes)
}

/// The slopes of `data`: at each sample, how much its height rises a sample along X and along Z,
/// from its neighbors on each side, in heights from 0 to 1, as half floats, which keep the slight
/// slope of gentle ground as finely as a steep one; and mipmaps of their averages, so distant
/// ground is lit by its slope there rather than a sample's. The fragment stage turns them into
/// which way is up for the terrain's size, so a terrain made larger or higher needs none made
/// again.
pub fn slopes_image(data: &TerrainData) -> Image {
    let side = data.resolution();
    let levels = levels_of(side, side);
    let bytes = half_bytes(&with_mips(slope_values(data), side, side, 2, levels));
    flat_image(side, side, levels, TextureFormat::Rg16Float, bytes)
}

/// The slope at sample `(i, j)` of `data`, along X and along Z, as [`slopes_image`] holds it.
fn slope_at(data: &TerrainData, i: u32, j: u32, slope: &mut [f32]) {
    let side = i64::from(data.resolution());
    let (i, j) = (i64::from(i), i64::from(j));
    let height = |i: i64, j: i64| f32::from(data.height(i, j)) / f32::from(u16::MAX);
    let (left, right) = ((i - 1).max(0), (i + 1).min(side - 1));
    let (near, far) = ((j - 1).max(0), (j + 1).min(side - 1));
    slope[0] = (height(right, j) - height(left, j)) / (right - left).max(1) as f32;
    slope[1] = (height(i, far) - height(i, near)) / (far - near).max(1) as f32;
}

/// The weights of layers `4 * map + 1` to `4 * map + 4` at sample `(i, j)` of `data`, 0 to 255.
fn weights_at(data: &TerrainData, map: usize, i: u32, j: u32, weights: &mut [f32]) {
    let held = &data.weights()[j as usize * data.resolution() as usize + i as usize];
    for (weight, held) in weights.iter_mut().zip(&held[map * 4..map * 4 + 4]) {
        *weight = f32::from(*held);
    }
}

/// Every sample's slope of `data`, two numbers each, row by row.
fn slope_values(data: &TerrainData) -> Vec<f32> {
    texels(Region::whole(data.resolution()), 2, |i, j, slope| slope_at(data, i, j, slope))
}

/// Every sample's weights of map `map` of `data`, four numbers each, row by row.
fn weight_values(data: &TerrainData, map: usize) -> Vec<f32> {
    texels(Region::whole(data.resolution()), 4, |i, j, weights| {
        weights_at(data, map, i, j, weights)
    })
}

/// `value` at each sample of `region`, `channels` numbers each, row by row.
fn texels(region: Region, channels: usize, value: impl Fn(u32, u32, &mut [f32])) -> Vec<f32> {
    let mut all = vec![0.0; (region.width() * region.length()) as usize * channels];
    let mut at = 0;
    for j in region.from.y..=region.to.y {
        for i in region.from.x..=region.to.x {
            value(i, j, &mut all[at..at + channels]);
            at += channels;
        }
    }
    all
}

/// Numbers as half floats, little-endian.
fn half_bytes(values: &[f32]) -> Vec<u8> {
    values.iter().flat_map(|value| half_bits(*value).to_le_bytes()).collect()
}

/// Numbers from 0 to 255 as bytes, rounded.
fn byte_values(values: &[f32]) -> Vec<u8> {
    values.iter().map(|value| value.round() as u8).collect()
}

/// The weights of layers `4 * map + 1` to `4 * map + 4` of `data` at each sample, 0 to 1, and
/// mipmaps of their averages, so distant ground blends what is there rather than flickering
/// between samples.
pub fn weights_image(data: &TerrainData, map: usize) -> Image {
    let side = data.resolution();
    let levels = levels_of(side, side);
    let bytes = byte_values(&with_mips(weight_values(data, map), side, side, 4, levels));
    flat_image(side, side, levels, TextureFormat::Rgba8Unorm, bytes)
}

/// `top`, `width` by `height` texels of `channels` numbers each, followed by `levels - 1`
/// mipmaps: each texel of one the average of the two by two above it, the last row or column of
/// an odd side counted twice.
pub fn with_mips(top: Vec<f32>, width: u32, height: u32, channels: usize, levels: u32) -> Vec<f32> {
    mip_levels(top, width, height, channels, levels).concat()
}

/// `top` and its `levels - 1` mipmaps, each its own list, as [`with_mips`] lays them one after
/// another.
fn mip_levels(
    top: Vec<f32>,
    width: u32,
    height: u32,
    channels: usize,
    levels: u32,
) -> Vec<Vec<f32>> {
    let mut all = vec![top];
    let (mut w, mut h) = (width as usize, height as usize);
    for _ in 1..levels {
        let level = all.last().expect("the largest is there");
        let (next_w, next_h) = ((w / 2).max(1), (h / 2).max(1));
        let mut next = vec![0.0; next_w * next_h * channels];
        for y in 0..next_h {
            for x in 0..next_w {
                for (dx, dy) in [(0, 0), (1, 0), (0, 1), (1, 1)] {
                    let from = ((y * 2 + dy).min(h - 1) * w + (x * 2 + dx).min(w - 1)) * channels;
                    let to = (y * next_w + x) * channels;
                    for channel in 0..channels {
                        next[to + channel] += level[from + channel] / 4.0;
                    }
                }
            }
        }
        all.push(next);
        (w, h) = (next_w, next_h);
    }
    all
}

/// `value` as a half float's bits, rounded to the nearest, ties to even; too large for one,
/// infinite.
pub fn half_bits(value: f32) -> u16 {
    let bits = value.to_bits();
    let sign = ((bits >> 16) & 0x8000) as u16;
    let exponent = ((bits >> 23) & 0xFF) as i32;
    let mantissa = bits & 0x007F_FFFF;
    if exponent == 0xFF {
        return sign | 0x7C00 | if mantissa != 0 { 0x0200 } else { 0 };
    }
    let rounded = |kept: u32, dropped: u32, half: u32| {
        kept + u32::from(dropped > half || (dropped == half && kept & 1 == 1))
    };
    let biased = exponent - 127 + 15;
    if biased >= 0x1F {
        return sign | 0x7C00;
    }
    if biased <= 0 {
        // Too small for a normal half: as a fraction of its smallest step, or nothing.
        if biased < -10 {
            return sign;
        }
        let whole = mantissa | 0x0080_0000;
        let shift = (14 - biased) as u32;
        let kept = whole >> shift;
        let dropped = whole & ((1 << shift) - 1);
        return sign | rounded(kept, dropped, 1 << (shift - 1)) as u16;
    }
    let kept = ((biased as u32) << 10) | (mantissa >> 13);
    // A carry out of the mantissa raises the exponent, as it should.
    sign | rounded(kept, mantissa & 0x1FFF, 0x1000) as u16
}

/// Which kind of a layer's maps.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum LayerMaps {
    /// Its color maps.
    Color,
    /// Its normal maps.
    Normal,
    /// Its masks.
    Mask,
}

impl LayerMaps {
    /// Every kind.
    pub const ALL: [Self; 3] = [Self::Color, Self::Normal, Self::Mask];

    /// `layer`'s map of this kind.
    pub fn of(self, layer: &TerrainLayer) -> &Handle<Image> {
        match self {
            Self::Color => &layer.color_map,
            Self::Normal => &layer.normal_map,
            Self::Mask => &layer.mask_map,
        }
    }

    /// Whether this kind holds colors, sampled from sRGB; the others hold numbers.
    pub fn srgb(self) -> bool {
        self == Self::Color
    }

    /// What this kind is called, in a message.
    fn named(self) -> &'static str {
        match self {
            Self::Color => "color maps",
            Self::Normal => "normal maps",
            Self::Mask => "masks",
        }
    }
}

/// A kind of a terrain's layers' maps as one texture array, a layer each.
pub struct LayerArray {
    /// The array.
    pub image: Image,
    /// Which layers have a map, a bit each, the first lowest.
    pub present: u32,
    /// Whether the maps differed in their format, size or mipmaps, and were decoded into texels of
    /// a size to make the array.
    pub decoded: bool,
}

/// `maps`, a layer's each or none, as one texture array of `srgb` colors or of numbers: `None`
/// where no layer has one. Where every map is held alike - its format, its size and its
/// mipmaps - its texels are the maps' own, compressed as they are; where not, each is decoded
/// ([`crate::texture::pixels_of`]), made the size of the largest and given mipmaps again. A layer
/// without one holds nothing that is read. At least two layers, and never a multiple of six of a
/// square, which WebGL2 would bind as a cube (wgpu-hal 30.0.2, `src/gles/mod.rs:514-526`).
pub fn layer_array(maps: &[Option<&Image>], srgb: bool) -> Option<LayerArray> {
    let present: Vec<(usize, &Image)> =
        maps.iter().enumerate().filter_map(|(layer, map)| map.map(|map| (layer, map))).collect();
    let (_, first) = *present.first()?;
    let bits = present.iter().fold(0, |bits, (layer, _)| bits | (1 << layer));
    let descriptor = &first.texture_descriptor;
    let (width, height) = (descriptor.size.width, descriptor.size.height);
    let alike = present.iter().all(|(_, map)| {
        let held = &map.texture_descriptor;
        held.format == descriptor.format
            && held.size == descriptor.size
            && held.size.depth_or_array_layers == 1
            && held.dimension == TextureDimension::D2
            && held.mip_level_count == descriptor.mip_level_count
            && map.data.as_ref().map(Vec::len) == first.data.as_ref().map(Vec::len)
    });
    let layers = padded(maps.len() as u32, width, height);

    if alike && let Some(each) = first.data.as_ref().map(Vec::len) {
        let mut data = Vec::with_capacity(each * layers as usize);
        for layer in 0..layers as usize {
            match maps.get(layer).copied().flatten().and_then(|map| map.data.as_ref()) {
                Some(texels) => data.extend_from_slice(texels),
                None => data.resize(data.len() + each, 0),
            }
        }
        let image =
            array_image(width, height, layers, descriptor.mip_level_count, descriptor.format, data);
        return Some(LayerArray { image, present: bits, decoded: false });
    }

    // Decoded, each the size of the largest.
    let width = present.iter().map(|(_, map)| map.width()).max().unwrap_or(1);
    let height = present.iter().map(|(_, map)| map.height()).max().unwrap_or(1);
    let layers = padded(maps.len() as u32, width, height);
    let levels = levels_of(width, height);
    let mut tops: Vec<Option<Vec<u8>>> = vec![None; layers as usize];
    let mut decodable = 0;
    for (layer, map) in &present {
        if let Some(texels) = texels_of(map, srgb, width, height) {
            tops[*layer] = Some(texels);
            decodable |= 1 << layer;
        }
    }
    let chains: Vec<Option<Vec<u8>>> = tops
        .iter()
        .map(|top| {
            top.as_ref().map(|top| crate::asset::mipmapped(width, height, top, srgb, levels))
        })
        .collect();
    let each = chains.iter().flatten().next().map(Vec::len)?;
    let mut data = Vec::with_capacity(each * layers as usize);
    for chain in chains {
        match chain {
            Some(chain) => data.extend_from_slice(&chain),
            None => data.resize(data.len() + each, 0),
        }
    }
    let format = if srgb { TextureFormat::Rgba8UnormSrgb } else { TextureFormat::Rgba8Unorm };
    let image = array_image(width, height, layers, levels, format, data);
    Some(LayerArray { image, present: decodable, decoded: true })
}

/// How many layers an array of `layers` maps `width` by `height` is made of: as [`layer_array`]
/// says.
pub fn padded(layers: u32, width: u32, height: u32) -> u32 {
    let layers = layers.max(2);
    if width == height && layers.is_multiple_of(6) { layers + 1 } else { layers }
}

/// `map`'s first level as `srgb` colors or as numbers, four bytes a texel, `width` by `height`,
/// opaque: its colors turned between sRGB and linear where it is held the other way, so it looks
/// as it would have, and stretched where it is smaller. `None` for an image in a format nothing
/// decodes.
fn texels_of(map: &Image, srgb: bool, width: u32, height: u32) -> Option<Vec<u8>> {
    let (w, h, mut texels) = crate::texture::pixels_of(map)?;
    let held_srgb = map.texture_descriptor.format.is_srgb();
    let byte = |value: f32| (value.clamp(0.0, 1.0) * 255.0).round() as u8;
    for texel in texels.as_chunks_mut::<4>().0 {
        if held_srgb != srgb {
            for channel in &mut texel[..3] {
                let value = f32::from(*channel) / 255.0;
                *channel = byte(if srgb {
                    Srgba::gamma_function_inverse(value)
                } else {
                    Srgba::gamma_function(value)
                });
            }
        }
        texel[3] = u8::MAX;
    }
    Some(if (w, h) == (width, height) { texels } else { stretched(&texels, w, h, width, height) })
}

/// `texels`, `width` by `height`, four bytes each, stretched to `to_width` by `to_height`, each
/// texel blended from the four nearest where it falls.
pub fn stretched(texels: &[u8], width: u32, height: u32, to_width: u32, to_height: u32) -> Vec<u8> {
    let at = |x: usize, y: usize| &texels[(y * width as usize + x) * 4..][..4];
    let mut out = Vec::with_capacity((to_width * to_height * 4) as usize);
    for y in 0..to_height {
        let fy = ((y as f32 + 0.5) * height as f32 / to_height as f32 - 0.5).max(0.0);
        let y0 = (fy as usize).min(height as usize - 1);
        let y1 = (y0 + 1).min(height as usize - 1);
        let ty = fy - y0 as f32;
        for x in 0..to_width {
            let fx = ((x as f32 + 0.5) * width as f32 / to_width as f32 - 0.5).max(0.0);
            let x0 = (fx as usize).min(width as usize - 1);
            let x1 = (x0 + 1).min(width as usize - 1);
            let tx = fx - x0 as f32;
            for channel in 0..4 {
                let near = f32::from(at(x0, y0)[channel]) * (1.0 - tx)
                    + f32::from(at(x1, y0)[channel]) * tx;
                let far = f32::from(at(x0, y1)[channel]) * (1.0 - tx)
                    + f32::from(at(x1, y1)[channel]) * tx;
                out.push((near * (1.0 - ty) + far * ty).round() as u8);
            }
        }
    }
    out
}

/// What the engine keeps of each terrain it draws, by its entity.
#[derive(Resource, Default)]
pub(crate) struct DrawnTerrains(HashMap<Entity, TerrainDrawn>);

#[cfg(feature = "editor")]
impl DrawnTerrains {
    /// Each terrain drawn: its entity, its material, and its patches, the first drawing the patches
    /// chosen and the rest hidden.
    pub(super) fn each(
        &self,
    ) -> impl Iterator<Item = (Entity, &Handle<TerrainMaterial>, &[Entity])> {
        self.0.iter().map(|(entity, kept)| (*entity, &kept.material, kept.patches.as_slice()))
    }
}

/// What the engine keeps of a terrain it draws: its material, its textures and what they were made
/// of, and its patches.
struct TerrainDrawn {
    material: Handle<TerrainMaterial>,
    /// The file and version of the terrain its heights, slopes and weights were made of.
    made_of: ([u64; 2], u64),
    heights: Handle<Image>,
    slopes: Handle<Image>,
    weights: Handle<Image>,
    /// Layers 5 to 8's weights, where any has some.
    more_weights: Option<Handle<Image>>,
    /// How many samples a side the terrain its heights, slopes and weights were made of has.
    side: u32,
    /// Its slopes' and weights' smaller mipmaps, kept once it is first changed in place.
    chains: Option<Chains>,
    /// The layers its maps were made of, none before they first are, and the images they named.
    layers: Option<Vec<TerrainLayer>>,
    named: HashSet<AssetId<Image>>,
    /// Each kind of map, made, and which layers have one.
    arrays: [Option<Handle<Image>>; 3],
    present: [u32; 3],
    /// Its patches, the first drawing the patches chosen and the rest hidden until needed.
    patches: Vec<Entity>,
}

/// Lets go of what the engine kept of each terrain it no longer finds, and of its patches, and of
/// any patch of a terrain it does not draw.
fn forget_terrains(
    mut commands: Commands,
    terrains: Query<(), With<Terrain>>,
    patches: Query<(Entity, &TerrainPatch)>,
    mut drawn: ResMut<DrawnTerrains>,
) {
    drawn.0.retain(|entity, kept| {
        let found = terrains.contains(*entity);
        if !found {
            for patch in &kept.patches {
                commands.entity(*patch).try_despawn();
            }
        }
        found
    });
    for (entity, patch) in &patches {
        if !drawn.0.contains_key(&patch.terrain) {
            commands.entity(entity).try_despawn();
        }
    }
}

/// What drawing terrains reads and changes besides them and their patches.
#[derive(SystemParam)]
struct Drawing<'w, 's> {
    commands: Commands<'w, 's>,
    images: ResMut<'w, Assets<Image>>,
    materials: ResMut<'w, Assets<TerrainMaterial>>,
    files: Option<ResMut<'w, TerrainFiles>>,
    server: Option<Res<'w, AssetServer>>,
    image_events: MessageReader<'w, 's, AssetEvent<Image>>,
    drawn: ResMut<'w, DrawnTerrains>,
    uploads: Option<ResMut<'w, TerrainUploads>>,
}

/// A terrain as it is drawn: where it is, its render layers, and whether it casts and takes
/// shadows.
type Followed = (
    Entity,
    &'static Terrain,
    &'static GlobalTransform,
    Option<&'static RenderLayers>,
    Has<NotShadowCaster>,
    Has<NotShadowReceiver>,
);

/// A camera a terrain is drawn finely around: where it is, and whether and in which order it draws.
type Eye = (&'static Camera, &'static GlobalTransform);

/// The cameras drawing 3D, none of them a patch: what keeps the patches' places apart from theirs.
type Seeing = (With<Camera3d>, Without<TerrainPatch>);

/// A patch as it follows its terrain.
type Following = (
    &'static mut MeshTag,
    &'static mut Aabb,
    &'static mut Transform,
    &'static mut GlobalTransform,
    &'static mut Visibility,
    Option<&'static RenderLayers>,
    Has<NotShadowCaster>,
    Has<NotShadowReceiver>,
);

/// Keeps each terrain's material, textures and patches as it says: its textures made again as the
/// world holds a newer terrain in its file or as its layers or their images change, its material's
/// numbers and places as they change, and its patches the ones [`lod::select`] chooses around the
/// cameras drawing 3D, where it is, seen as it is, in its layers and casting and taking shadows as
/// it does.
fn draw_terrains(
    mut drawing: Drawing,
    terrains: Query<Followed>,
    cameras: Query<Eye, Seeing>,
    shown: Query<Shown, Showing<TerrainPatch>>,
    mut patches: Query<Following, (With<TerrainPatch>, Without<Terrain>)>,
) {
    let changed: HashSet<AssetId<Image>> = drawing
        .image_events
        .read()
        .filter_map(|event| match event {
            AssetEvent::Added { id }
            | AssetEvent::Modified { id }
            | AssetEvent::LoadedWithDependencies { id }
            | AssetEvent::Removed { id } => Some(*id),
            AssetEvent::Unused { .. } => None,
        })
        .collect();
    let eyes = eyes(&cameras);

    for (entity, terrain, global, layers, no_cast, no_receive) in &terrains {
        let held = drawing.files.as_mut().and_then(|files| files.get(terrain.data).cloned());
        let drawable = terrain.size.cmpgt(Vec3::ZERO).all() && terrain.size.is_finite();
        let Some(held) = held.filter(|_| drawable) else {
            // Not read yet, or of no size: nothing of it is drawn meanwhile.
            if let Some(kept) = drawing.drawn.0.get(&entity) {
                for patch in &kept.patches {
                    if let Ok((.., mut visibility, _, _, _)) = patches.get_mut(*patch) {
                        visibility.set_if_neq(Visibility::Hidden);
                    }
                }
            }
            continue;
        };

        let Drawing { commands, images, materials, server, drawn, uploads, .. } = &mut drawing;
        let kept = drawn.0.entry(entity).or_insert_with(|| made(images, materials, terrain, &held));
        let mut touched = keep_ground(kept, images, uploads.as_deref_mut(), terrain, &held);
        touched |= keep_maps(kept, images, server.as_deref(), terrain, &changed);
        let Some(mut material) = materials.get_mut(&kept.material) else {
            continue;
        };
        let levels = held.bounds.level_count();
        let inverse = global.affine().inverse();
        let centers: Vec<Vec3> = eyes.iter().map(|eye| inverse.transform_point3(*eye)).collect();
        let ground = Ground { size: terrain.size, cells: held.data.cells() };
        let uniform = uniform_of(terrain, ground, levels, &centers, kept.present);
        let images_now = images_of(kept);
        if touched || material.ground != uniform || !same_images(&material, &images_now) {
            material.ground = uniform;
            set_images(&mut material, images_now);
        }

        // Its patches: the ones chosen, then the rest hidden.
        let chosen = lod::select(ground, &held.bounds, &centers);
        let seen =
            if seen_now(entity, &shown) { Visibility::Inherited } else { Visibility::Hidden };
        let place = global.compute_transform();
        for (index, patch) in chosen.iter().enumerate() {
            let tag = MeshTag::new(patch.tag());
            let (min, max) = ground.patch_box(*patch, &held.bounds);
            let bounds = Aabb::from_min_max(min, max);
            let Some(&entity_of_patch) = kept.patches.get(index) else {
                let mut spawned = commands.spawn((
                    TerrainPatch { terrain: entity },
                    Mesh3d(GRID),
                    MeshMaterial3d(kept.material.clone()),
                    tag,
                    bounds,
                    place,
                    *global,
                    seen,
                    EngineOwned,
                    NoAutoAabb,
                    NoWireframe,
                    Name::new("Terrain Patch"),
                ));
                if let Some(layers) = layers {
                    spawned.insert(layers.clone());
                }
                if no_cast {
                    spawned.insert(NotShadowCaster);
                }
                if no_receive {
                    spawned.insert(NotShadowReceiver);
                }
                kept.patches.push(spawned.id());
                continue;
            };
            let Ok((
                mut kept_tag,
                mut kept_bounds,
                mut transform,
                mut kept_global,
                mut visibility,
                kept_layers,
                kept_no_cast,
                kept_no_receive,
            )) = patches.get_mut(entity_of_patch)
            else {
                continue;
            };
            kept_tag.set_if_neq(tag);
            kept_bounds.set_if_neq(bounds);
            if *kept_global != *global {
                *transform = place;
                *kept_global = *global;
            }
            visibility.set_if_neq(seen);
            let mut patch_commands = commands.entity(entity_of_patch);
            if kept_layers != layers {
                match layers {
                    Some(layers) => patch_commands.try_insert(layers.clone()),
                    None => patch_commands.try_remove::<RenderLayers>(),
                };
            }
            if kept_no_cast != no_cast {
                if no_cast {
                    patch_commands.try_insert(NotShadowCaster);
                } else {
                    patch_commands.try_remove::<NotShadowCaster>();
                }
            }
            if kept_no_receive != no_receive {
                if no_receive {
                    patch_commands.try_insert(NotShadowReceiver);
                } else {
                    patch_commands.try_remove::<NotShadowReceiver>();
                }
            }
        }
        for patch in kept.patches.iter().skip(chosen.len()) {
            if let Ok((.., mut visibility, _, _, _)) = patches.get_mut(*patch) {
                visibility.set_if_neq(Visibility::Hidden);
            }
        }
    }
}

/// Where the cameras drawing 3D are, the first in the order they draw in, up to
/// [`lod::CENTERS`]: what each terrain is drawn finely around.
fn eyes(cameras: &Query<Eye, Seeing>) -> Vec<Vec3> {
    let mut seeing: Vec<(isize, Vec3)> = cameras
        .iter()
        .filter(|(camera, _)| camera.is_active)
        .map(|(camera, global)| (camera.order, global.translation()))
        .collect();
    seeing.sort_by_key(|(order, _)| *order);
    seeing.into_iter().take(lod::CENTERS).map(|(_, at)| at).collect()
}

/// What the engine keeps of `terrain`, first drawn: its ground's textures made of `held`, no maps,
/// and a material reading them.
fn made(
    images: &mut Assets<Image>,
    materials: &mut Assets<TerrainMaterial>,
    terrain: &Terrain,
    held: &Held,
) -> TerrainDrawn {
    let heights = images.add(heights_image(&held.data));
    let slopes = images.add(slopes_image(&held.data));
    let weights = images.add(weights_image(&held.data, 0));
    let more_weights =
        held.data.uses_second_map().then(|| images.add(weights_image(&held.data, 1)));
    let mut kept = TerrainDrawn {
        material: Handle::default(),
        made_of: (terrain.data, held.version),
        heights,
        slopes,
        weights,
        more_weights,
        side: held.data.resolution(),
        chains: None,
        layers: None,
        named: HashSet::default(),
        arrays: [None, None, None],
        present: [0; 3],
        patches: Vec::new(),
    };
    let images_now = images_of(&kept);
    let mut material = TerrainMaterial {
        ground: TerrainUniform::default(),
        heights: Handle::default(),
        slopes: Handle::default(),
        weights: Handle::default(),
        more_weights: Handle::default(),
        color_maps: Handle::default(),
        normal_maps: Handle::default(),
        mask_maps: Handle::default(),
    };
    set_images(&mut material, images_now);
    kept.material = materials.add(material);
    kept
}

/// Makes `kept`'s heights, slopes and weights again where the world holds a newer terrain in its
/// file than they were made of: only where its edits since changed, written to the GPU through
/// `uploads`, where they can be; otherwise whole, in place, so its material reads them. Whether
/// they were made whole, which its material is to read again.
fn keep_ground(
    kept: &mut TerrainDrawn,
    images: &mut Assets<Image>,
    mut uploads: Option<&mut TerrainUploads>,
    terrain: &Terrain,
    held: &Held,
) -> bool {
    let now = (terrain.data, held.version);
    if kept.made_of == now {
        return false;
    }
    let changed =
        if kept.made_of.0 == terrain.data { held.changed_since(kept.made_of.1) } else { None };
    kept.made_of = now;
    if let Some(changed) = changed
        && let Some(uploads) = uploads.as_deref_mut()
        && remake_part(kept, uploads, &held.data, changed)
    {
        return false;
    }
    remake_whole(kept, images, uploads, &held.data);
    true
}

/// Makes `kept`'s heights, slopes and weights whole again from `data`, in place. At the same
/// size, Bevy keeps each texture and writes only its largest mipmap, so the smaller ones are
/// written through `uploads` too (the module's notes).
fn remake_whole(
    kept: &mut TerrainDrawn,
    images: &mut Assets<Image>,
    uploads: Option<&mut TerrainUploads>,
    data: &TerrainData,
) {
    let mut uploads = uploads.filter(|_| kept.side == data.resolution());
    kept.side = data.resolution();
    kept.chains = None;
    let mut put = |handle: &Handle<Image>, image: Image| {
        if let Some(uploads) = uploads.as_deref_mut() {
            uploads.0.extend(smaller_mipmaps(handle.id(), &image));
        }
        images.insert(handle.id(), image).ok();
    };
    put(&kept.heights, heights_image(data));
    put(&kept.slopes, slopes_image(data));
    put(&kept.weights, weights_image(data, 0));
    kept.more_weights = match (data.uses_second_map(), kept.more_weights.take()) {
        (false, _) => None,
        (true, Some(handle)) => {
            put(&handle, weights_image(data, 1));
            Some(handle)
        }
        (true, None) => Some(images.add(weights_image(data, 1))),
    };
}

/// The mipmaps of `image` below its largest, each a part to write whole to the texture
/// `handle` names.
fn smaller_mipmaps(handle: AssetId<Image>, image: &Image) -> Vec<Upload> {
    let Some(data) = &image.data else {
        return Vec::new();
    };
    let texel = image.texture_descriptor.format.block_copy_size(None).unwrap_or(1) as usize;
    let size = image.texture_descriptor.size;
    let mut parts = Vec::new();
    let mut at = 0;
    for level in 0..image.texture_descriptor.mip_level_count {
        let (width, height) = ((size.width >> level).max(1), (size.height >> level).max(1));
        let length = width as usize * height as usize * texel;
        if level > 0 && at + length <= data.len() {
            parts.push(Upload {
                image: handle,
                level,
                from: UVec2::ZERO,
                size: UVec2::new(width, height),
                bytes: data[at..at + length].to_vec(),
            });
        }
        at += length;
    }
    parts
}

/// A terrain's slopes and weights below their largest mipmap, as made: what a change in place
/// averages up from (the module's notes). Two numbers a texel for the slopes and four for each map
/// of weights, level by level, the largest of them first.
struct Chains {
    slopes: Vec<Vec<f32>>,
    weights: Vec<Vec<Vec<f32>>>,
}

impl Chains {
    /// The smaller mipmaps of `data`'s slopes and of its first `maps` maps of weights.
    fn of(data: &TerrainData, maps: usize) -> Self {
        let side = data.resolution();
        let levels = levels_of(side, side);
        let smaller = |top: Vec<f32>, channels: usize| {
            let mut all = mip_levels(top, side, side, channels, levels);
            all.remove(0);
            all
        };
        Self {
            slopes: smaller(slope_values(data), 2),
            weights: (0..maps).map(|map| smaller(weight_values(data, map), 4)).collect(),
        }
    }
}

/// Makes what `changed` of `kept`'s heights, slopes and weights again from `data`, written
/// through `uploads`: false, making nothing, where only a whole remaking does, as for a terrain
/// of another size, or one whose layers 5 to 8 first take weight.
fn remake_part(
    kept: &mut TerrainDrawn,
    uploads: &mut TerrainUploads,
    data: &TerrainData,
    changed: Changed,
) -> bool {
    let side = data.resolution();
    let first_more =
        changed.weights && kept.more_weights.is_none() && data.uses_second_map_in(changed.region);
    if side != kept.side || first_more {
        return false;
    }
    let maps = 1 + usize::from(kept.more_weights.is_some());
    let chains = kept.chains.get_or_insert_with(|| Chains::of(data, maps));
    if chains.weights.len() != maps {
        *chains = Chains::of(data, maps);
    }
    let region = changed.region;
    if changed.heights {
        let mut bytes = Vec::with_capacity((region.width() * region.length()) as usize * 2);
        for at in region.indices(side) {
            bytes.extend_from_slice(&data.heights()[at].to_le_bytes());
        }
        uploads.0.push(part(kept.heights.id(), 0, region, bytes));
        // A slope reads the samples on each side of it.
        write_part(
            uploads,
            kept.slopes.id(),
            &mut chains.slopes,
            region.grown(1, side),
            side,
            2,
            |i, j, slope| slope_at(data, i, j, slope),
            half_bytes,
        );
    }
    if changed.weights {
        let images = [Some(&kept.weights), kept.more_weights.as_ref()];
        for (map, (chain, image)) in chains.weights.iter_mut().zip(images).enumerate() {
            let Some(image) = image else {
                continue;
            };
            write_part(
                uploads,
                image.id(),
                chain,
                region,
                side,
                4,
                |i, j, weights| weights_at(data, map, i, j, weights),
                byte_values,
            );
        }
    }
    true
}

/// A part of the texture `image`: `region` of mipmap `level`, its texels `bytes`.
fn part(image: AssetId<Image>, level: u32, region: Region, bytes: Vec<u8>) -> Upload {
    Upload {
        image,
        level,
        from: region.from,
        size: UVec2::new(region.width(), region.length()),
        bytes,
    }
}

/// Makes `region` of the largest mipmap of a texture `side` texels a side again from `value`,
/// `channels` numbers a texel, and the texels over it in each smaller one from `chain`, its
/// smaller mipmaps, kept as they now are; each part written through `uploads` as `encode`
/// makes its bytes. Each texel of a smaller mipmap is the average of the two by two under it,
/// summed in [`mip_levels`]'s order, so it holds what a whole remaking would.
#[expect(clippy::too_many_arguments, reason = "a texture's part, said whole")]
fn write_part(
    uploads: &mut TerrainUploads,
    image: AssetId<Image>,
    chain: &mut [Vec<f32>],
    region: Region,
    side: u32,
    channels: usize,
    value: impl Fn(u32, u32, &mut [f32]),
    encode: fn(&[f32]) -> Vec<u8>,
) {
    uploads.0.push(part(image, 0, region, encode(&texels(region, channels, &value))));
    let mut below_side = side;
    let mut below = region;
    let mut child = vec![0.0; channels];
    for level in 1..=chain.len() {
        let level_side = (below_side / 2).max(1);
        let last = UVec2::splat(level_side - 1);
        let over = Region { from: (below.from / 2).min(last), to: (below.to / 2).min(last) };
        let mut values = Vec::with_capacity((over.width() * over.length()) as usize * channels);
        for y in over.from.y..=over.to.y {
            for x in over.from.x..=over.to.x {
                let mut sum = vec![0.0f32; channels];
                for (dx, dy) in [(0, 0), (1, 0), (0, 1), (1, 1)] {
                    let (cx, cy) =
                        ((x * 2 + dx).min(below_side - 1), (y * 2 + dy).min(below_side - 1));
                    if level == 1 {
                        value(cx, cy, &mut child);
                    } else {
                        let from = (cy * below_side + cx) as usize * channels;
                        child.copy_from_slice(&chain[level - 2][from..from + channels]);
                    }
                    for (total, part) in sum.iter_mut().zip(&child) {
                        *total += part / 4.0;
                    }
                }
                let to = (y * level_side + x) as usize * channels;
                chain[level - 1][to..to + channels].copy_from_slice(&sum);
                values.extend_from_slice(&sum);
            }
        }
        uploads.0.push(part(image, level as u32, over, encode(&values)));
        below_side = level_side;
        below = over;
    }
}

/// Makes `kept`'s maps again where `terrain`'s layers changed, or an image they name did. A map
/// not loaded yet is left out, and put in as it arrives; one only the GPU holds cannot be read
/// into an array, and is left out and said. Whether it did.
fn keep_maps(
    kept: &mut TerrainDrawn,
    images: &mut Assets<Image>,
    server: Option<&AssetServer>,
    terrain: &Terrain,
    changed: &HashSet<AssetId<Image>>,
) -> bool {
    if kept.layers.as_ref() == Some(&terrain.layers) && kept.named.is_disjoint(changed) {
        return false;
    }

    kept.layers = Some(terrain.layers.clone());
    kept.named = terrain
        .layers
        .iter()
        .flat_map(|layer| LayerMaps::ALL.map(|kind| kind.of(layer).id()))
        .filter(|id| *id != Handle::<Image>::default().id())
        .collect();
    for (index, kind) in LayerMaps::ALL.into_iter().enumerate() {
        let maps: Vec<Option<&Image>> = terrain
            .layers
            .iter()
            .map(|layer| readable(images, server, kind.of(layer), kind))
            .collect();
        let array = layer_array(&maps, kind.srgb());
        let Some(array) = array else {
            kept.arrays[index] = None;
            kept.present[index] = 0;
            continue;
        };
        if array.decoded {
            bevy_log::warn!(
                "A Terrain's layers' {} differ in format, size or mipmaps, so they are drawn \
                 decoded, uncompressed and of one size: imported alike, they keep their \
                 compression.",
                kind.named()
            );
        }
        kept.present[index] = array.present;
        // A new image each time, never the old one's handle given new texels: Bevy writes an
        // image put in place of one alike as its largest mipmap of every layer, one after another,
        // and none of the smaller (bevy_render 0.20.1, src/texture/gpu_image.rs:70-99). The
        // array's texels are layer by layer, each layer's mipmaps after it, so every layer but
        // the first would be drawn from the ones before it. A new texture is written whole, in
        // the image's own order.
        kept.arrays[index] = Some(images.add(array.image));
    }
    true
}

/// `handle`'s image, where it can be read into an array: loaded, its texels kept. One whose texels
/// only the GPU holds is said.
fn readable<'a>(
    images: &'a Assets<Image>,
    server: Option<&AssetServer>,
    handle: &Handle<Image>,
    kind: LayerMaps,
) -> Option<&'a Image> {
    if *handle == Handle::default() {
        return None;
    }
    let image = images.get(handle)?;
    if image.data.is_none() {
        let path = server
            .and_then(|server| server.get_path(handle.id()))
            .map_or_else(|| "an image".to_owned(), |path| path.to_string());
        bevy_log::warn!(
            "A Terrain's layer names {path} among its {}, whose texels only the GPU holds, so it \
             is drawn without it.",
            kind.named()
        );
        return None;
    }
    Some(image)
}

/// The images `kept`'s material reads, in its fields' order.
fn images_of(kept: &TerrainDrawn) -> [Handle<Image>; 7] {
    let array = |index: usize| kept.arrays[index].clone().unwrap_or(NO_MAPS);
    [
        kept.heights.clone(),
        kept.slopes.clone(),
        kept.weights.clone(),
        kept.more_weights.clone().unwrap_or_else(|| kept.weights.clone()),
        array(0),
        array(1),
        array(2),
    ]
}

/// Whether `material` reads `images`.
fn same_images(material: &TerrainMaterial, images: &[Handle<Image>; 7]) -> bool {
    [
        &material.heights,
        &material.slopes,
        &material.weights,
        &material.more_weights,
        &material.color_maps,
        &material.normal_maps,
        &material.mask_maps,
    ]
    .into_iter()
    .zip(images)
    .all(|(kept, now)| kept == now)
}

/// Has `material` read `images`.
fn set_images(material: &mut TerrainMaterial, images: [Handle<Image>; 7]) {
    let [heights, slopes, weights, more_weights, color_maps, normal_maps, mask_maps] = images;
    material.heights = heights;
    material.slopes = slopes;
    material.weights = weights;
    material.more_weights = more_weights;
    material.color_maps = color_maps;
    material.normal_maps = normal_maps;
    material.mask_maps = mask_maps;
}

/// `terrain` as its shaders read it: `ground`, with `levels` levels, drawn finely around
/// `centers` in its own space, its layers' maps `present`.
pub fn uniform_of(
    terrain: &Terrain,
    ground: Ground,
    levels: u32,
    centers: &[Vec3],
    present: [u32; 3],
) -> TerrainUniform {
    let ranges = ground.ranges(levels);
    let count = terrain.layers.len().min(MAX_LAYERS);
    TerrainUniform {
        size: terrain.size.extend(ground.cells as f32),
        counts: UVec4::new(count as u32, centers.len().min(lod::CENTERS) as u32, levels, 0),
        maps: UVec4::new(present[0], present[1], present[2], 0),
        centers: std::array::from_fn(|index| {
            centers.get(index).map_or(Vec4::ZERO, |center| center.extend(0.0))
        }),
        ranges: std::array::from_fn(|index| Vec4::from_slice(&ranges[index * 4..index * 4 + 4])),
        layers: std::array::from_fn(|index| {
            terrain.layers.get(index).map_or(Vec4::ZERO, |layer| {
                // A tile of no size would lay its texture infinitely often.
                let tile = layer.tile_size.abs().max(Vec2::splat(0.001)) * layer.tile_size.signum();
                Vec4::new(1.0 / tile.x, 1.0 / tile.y, layer.metallic, layer.roughness)
            })
        }),
        tints: std::array::from_fn(|index| {
            terrain.layers.get(index).map_or(Vec4::ZERO, |layer| {
                Vec4::from_array(LinearRgba::from(layer.tint).to_f32_array())
            })
        }),
    }
}
