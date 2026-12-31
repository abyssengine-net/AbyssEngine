//! Drawing particles: an emitter's particles as one mesh, rebuilt each frame they are alive, on an
//! engine-owned entity at the emitter's position. See the parent module.
//!
//! # Facing the camera, in 3D
//!
//! A particle is a square centered on the particle, whose corners are given as offsets right and
//! up from the center ([`CORNER`]). The engine's particle shader applies them along the right and
//! up of the camera drawing it, so the same mesh faces the Scene panel's camera and the game's at
//! once, and the CPU never needs to know which camera looks.
//!
//! # Stretched, horizontal, vertical
//!
//! The shader orients each square as the emitter's [`ParticleRenderMode`] says, read from each
//! corner ([`DRAWING`]) so every material draws it the same. Stretched, it is drawn along the
//! particle's motion as the camera sees it ([`MOVING`], in world space), as wide as its size and
//! as long as its size times the length scale plus its speed times the speed scale, about its
//! center, and not rotated on its face. Horizontal, it lies in the world's XZ plane facing up;
//! vertical, it stands upright, turned toward the camera about the up axis only. All but the
//! stretched one rotate on their face like a billboard. Placing each corner is one WGSL function,
//! `abyss::particle::place` ([`PLACING_SHADER`]), which every particle shader imports; blending a
//! textured one's color (alpha, additive or opaque) is another,
//! `abyss::particle_blending::blended` ([`BLENDING_SHADER`]).
//!
//! # Or a material file
//!
//! In 3D an emitter's [`EmitterMaterial`] sets its particles' look instead of its texture and
//! blending. A Bevy standard material is drawn as an [`ExtendedMaterial`] of a copy of it with
//! [`ParticleExtension`], whose vertex stage is the particles' ([`LIT_PARTICLE_SHADER`]): placed
//! as above, facing the camera for lighting, and giving Bevy's fragment stage what a mesh does, so
//! it is lit or unlit, textured and blended as the material says. A material running a game's
//! shader is a copy marked as a particle's ([`ShaderMaterial::particle`]): the same vertex stage
//! before the game's fragment shader, blended premultiplied unless its material says otherwise
//! (Mask cuts it out). Either copy is rebuilt when the file changes, so an edit shows at once.
//!
//! # Or as a mesh
//!
//! Rendered as a Mesh, each particle is a copy of its emitter's mesh in the frame's mesh, made on
//! the CPU: scaled along X, Y and Z by its size, rotated about all three (Z, then X, then Y, like
//! a transform's angles), and placed at its position, its normals rotated with it. It has no
//! corner offsets, so the shader places each vertex where it is (`abyss::particle::place` with
//! none), and a material lights it by its normals (`VERTEX_NORMALS`, which only a mesh brings).
//!
//! # A texture, or one tile of it
//!
//! Each square shows the emitter's texture or, with a sheet ([`ParticleSheet`]), its particle's
//! current tile, by UVs: the texture is one image, the tiles a grid over it.
//!
//! # Flat, among sprites
//!
//! An emitter drawn flat is a 2D mesh a 2D camera draws among sprites: its squares lie in the XY
//! plane, like a sprite, rotated there or stretched along each particle's motion. Its mesh's
//! entity carries the emitter's sorting layer and order (`SortingOrder`), so the 2D camera sorts
//! it among sprites like a sprite ([`crate::sprite`]'s sorting).
//!
//! # Not the scene's
//!
//! The mesh's entity is the engine's, with no parent and in no scene, so no scene saves it and no
//! Stop or Duplicate touches it. It stands at its emitter's position, which is where the renderer
//! sorts it among other transparent things, and is visible when the emitter is, on its layers.

mod meshes;

use bevy_app::{App, PostUpdate};
use bevy_asset::{Asset, Assets, Handle, RenderAssetUsages};
use bevy_camera::visibility::{InheritedVisibility, NoFrustumCulling, RenderLayers, Visibility};
use bevy_ecs::prelude::*;
use bevy_image::{Image, ImageSampler};
use bevy_light::NotShadowCaster;
use bevy_material::AlphaMode;
use bevy_math::{Affine3A, EulerRot, Quat, Vec2, Vec3, Vec4};
use bevy_mesh::{
    Indices, Mesh, Mesh2d, Mesh3d, MeshVertexAttribute, MeshVertexBufferLayoutRef,
    PrimitiveTopology, VertexFormat,
};
use bevy_pbr::{
    ExtendedMaterial, Material, MaterialExtension, MaterialExtensionKey, MaterialExtensionPipeline,
    MaterialPipeline, MaterialPipelineKey, MeshMaterial3d, StandardMaterial,
};
use bevy_platform::collections::HashMap;
use bevy_reflect::TypePath;
use bevy_render::render_resource::{
    AsBindGroup, BlendState, Extent3d, RenderPipelineDescriptor, SpecializedMeshPipelineError,
    TextureDimension, TextureFormat,
};
use bevy_shader::{Shader, ShaderRef};
use bevy_sprite_render::{
    AlphaMode2d, Material2d, Material2dKey, Material2dPipeline, MeshMaterial2d,
};
use bevy_transform::components::{GlobalTransform, Transform};

use super::simulate::{Particle, ParticleRuns};
use super::{
    EmitterMaterial, ParticleBlending, ParticleEmitter, ParticleRenderMode, ParticleSheet,
    ParticleSpace,
};
use crate::engine::EngineOwned;
use crate::prepare::GamesOrPrepared;
use crate::shading::ShaderMaterial;
use crate::sprite::SortingOrder;
use crate::surface::SurfaceMaterial;
use meshes::{facing_mesh, flat_mesh, mesh_particles};

/// Where a particle's corner is from its middle: how far right and how far up, as the camera
/// drawing it sees right and up, in units.
pub const CORNER: MeshVertexAttribute =
    MeshVertexAttribute::new("Particle_Corner", 1_946_211_532, VertexFormat::Float32x2);

/// How fast a particle goes and which way, in the world's space, in units a second: what a
/// stretched one is drawn along.
pub const MOVING: MeshVertexAttribute =
    MeshVertexAttribute::new("Particle_Moving", 1_946_211_533, VertexFormat::Float32x3);

/// How a particle is drawn, at each of its corners: its render mode's number in x, its speed scale
/// in y and its length scale in z.
pub const DRAWING: MeshVertexAttribute =
    MeshVertexAttribute::new("Particle_Drawing", 1_946_211_534, VertexFormat::Float32x4);

/// The picture a particle is drawn with: white, opaque at its middle and fading to nothing at its
/// rim.
pub const SOFT_DOT: Handle<Image> =
    bevy_asset::uuid_handle!("6f1c9a3e-2b84-4d57-9e0a-7c3b5d1f8e42");

/// How many pixels across [`SOFT_DOT`] is.
const SOFT_DOT_SIZE: u32 = 64;

/// Where each particle shader puts a square's corner: `abyss_core::particle::place`.
pub const PLACING_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("4b9e2f61-7c3d-4a85-b1e0-9d2c6f3a8e17");

#[cfg(feature = "3d")]
const PLACING_SHADER_SOURCE: &str = "import bevy_pbr::render::mesh_view_bindings::view;

// Where a particle's corner is in the world, and the way its square faces; and whether it is a
// ribbon's point placed at the middle of a corner, across the middle of its texture whatever its
// own place across it says, amid 1.
struct Placed {
    position: vec3<f32>,
    facing: vec3<f32>,
    amid: f32,
}

// Places the corner said apart from a particle's middle as its drawing says: x its render mode's
// number, y its speed scale, z its length scale; moving is the way it goes in the world.
fn place(middle: vec3<f32>, corner_in: vec2<f32>, moving: vec3<f32>, drawing: vec4<f32>) -> Placed {
    var right = view.world_from_view[0].xyz;
    var up = view.world_from_view[1].xyz;
    var corner = corner_in;
    var amid = 0.0;
    let mode = u32(drawing.x + 0.5);
    if mode == 1u {
        // Stretched: along the way it goes as the camera sees it, as long as its size times the
        // length scale and its speed times the speed scale.
        let to_camera = normalize(view.world_position - middle);
        let across = moving - to_camera * dot(moving, to_camera);
        if length(across) > 1e-5 {
            up = normalize(across);
            right = normalize(cross(up, to_camera));
            let drawn = abs(corner.y) * 2.0 * drawing.z + length(moving) * drawing.y;
            corner = vec2<f32>(corner.x, sign(corner.y) * drawn * 0.5);
        }
    } else if mode == 2u {
        // Horizontal: lying in the XZ plane, facing up.
        right = vec3<f32>(1.0, 0.0, 0.0);
        up = vec3<f32>(0.0, 0.0, -1.0);
    } else if mode == 3u {
        // Vertical: upright, turned toward the camera about the up axis only.
        let level = vec3<f32>(right.x, 0.0, right.z);
        if length(level) > 1e-5 {
            right = normalize(level);
        }
        up = vec3<f32>(0.0, 1.0, 0.0);
    } else if mode == 5u {
        // A ribbon: its sides across the way it goes as the camera sees it, facing it; a rounded
        // end's points along that way too.
        let to_camera = normalize(view.world_position - middle);
        let side = cross(moving, to_camera);
        if length(side) > 1e-6 {
            right = normalize(side);
            up = normalize(cross(to_camera, right));
        }
    } else if mode == 6u {
        // A ribbon lying in a plane: its sides across the way it goes in the plane whose up the
        // drawing's other three numbers are, facing that way however it is looked at; a rounded
        // end's points along that way too.
        let lying = drawing.yzw;
        let side = cross(moving, lying);
        if length(side) > 1e-6 {
            right = normalize(side);
            up = normalize(cross(lying, right));
        }
    } else if mode == 7u {
        // A point of a ribbon's rounded corner: its outer side turned, in the plane facing the
        // camera, from across the way of the piece before it — its way — toward across the way of
        // the piece after — the drawing's other three numbers — as far round as the corner's y
        // says, the short way. Its inner side, at its first and last, on that piece's inner edge
        // where the two edges meet, or no further along than the length of that piece's way says,
        // as the camera sees it; between them at the corner itself: `inner_corner` on the CPU.
        let to_camera = normalize(view.world_position - middle);
        let reach_before = length(moving);
        let reach_after = length(drawing.yzw);
        let said_before = moving / max(reach_before, 1e-6);
        let said_after = drawing.yzw / max(reach_after, 1e-6);
        var lying_before = said_before - to_camera * dot(said_before, to_camera);
        var lying_after = said_after - to_camera * dot(said_after, to_camera);
        let reach = vec2<f32>(reach_before * length(lying_before), reach_after * length(lying_after));
        if length(lying_before) <= 1e-6 {
            lying_before = lying_after;
        }
        if length(lying_after) <= 1e-6 {
            lying_after = lying_before;
        }
        let round_by = corner.y;
        corner = vec2<f32>(corner.x, 0.0);
        if length(lying_before) > 1e-6 {
            let way_before = normalize(lying_before);
            let way_after = normalize(lying_after);
            var inward = 1.0;
            if dot(cross(way_before, way_after), to_camera) < 0.0 {
                inward = -1.0;
            }
            let side_before = cross(way_before, to_camera);
            let side_after = cross(way_after, to_camera);
            let turned = clamp(dot(side_before, side_after), -1.0, 1.0);
            let turn = inward * acos(turned) * round_by;
            right = side_before * cos(turn) + cross(to_camera, side_before) * sin(turn);
            up = cross(to_camera, right);
            if corner.x * inward > 0.0 {
                // How far back along each piece its inner edge meets the other's: without end
                // for one folded straight back.
                let half = abs(corner.x);
                var meet = 1e30;
                if 1.0 + turned > 1e-9 {
                    meet = half * sqrt(max((1.0 - turned) / (1.0 + turned), 0.0));
                }
                // As far along each, so what one leaves of the corner the other covers.
                let along = min(meet, min(reach.x, reach.y));
                var inside = vec3<f32>(0.0);
                if round_by <= 0.0 {
                    inside = side_before * inward * half + way_before * along;
                } else if round_by >= 1.0 {
                    inside = side_after * inward * half - way_after * along;
                } else {
                    amid = 1.0;
                }
                corner = vec2<f32>(dot(inside, right), dot(inside, up));
            }
        }
    }
    var placed: Placed;
    placed.position = middle + right * corner.x + up * corner.y;
    placed.facing = normalize(cross(right, up));
    placed.amid = amid;
    return placed;
}
";

/// How each particle shader drawing with a texture blends a particle's color:
/// `abyss::particle_blending::blended`.
pub const BLENDING_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("3f8a1c6e-9b2d-4e75-a0c4-7d1e5b9f2a68");

const BLENDING_SHADER_SOURCE: &str = "// A particle's color as it is drawn, premultiplied, as its material's blending says: x 1 added to
// what is behind it, 0 laid over it; y 1 solid, cut away where it is less than half opaque.
fn blended(color: vec4<f32>, blending: vec4<f32>) -> vec4<f32> {
    if blending.y > 0.5 {
        if color.a < 0.5 {
            discard;
        }
        return vec4<f32>(color.rgb, 1.0);
    }
    return vec4<f32>(color.rgb * color.a, color.a * (1.0 - blending.x));
}
";

/// The engine's particle shader, for particles drawn in 3D with their texture: each square placed
/// by `abyss::particle::place`, the texture tinted by its color, blended premultiplied or solid
/// (`abyss::particle_blending::blended`).
pub const PARTICLE_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("c2d4e6f8-1a3b-4c5d-8e9f-0a1b2c3d4e5f");

#[cfg(feature = "3d")]
const PARTICLE_SHADER_SOURCE: &str = "import bevy_pbr::render::{
    mesh_functions,
    view_transformations::position_world_to_clip,
};
import abyss_core::particle::place;
import abyss_core::particle_blending::blended;

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var picture: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(1) var picture_sampler: sampler;
@group(constants::MATERIAL_BIND_GROUP) @binding(2) var<uniform> blending: vec4<f32>;

struct Vertex {
    @builtin(instance_index) instance_index: u32,
    @location(0) position: vec3<f32>,
    @location(1) corner: vec2<f32>,
    @location(2) uv: vec2<f32>,
    @location(3) color: vec4<f32>,
    @location(4) moving: vec3<f32>,
    @location(5) drawing: vec4<f32>,
};

struct VertexOutput {
    @builtin(position) position: vec4<f32>,
    @location(0) uv: vec2<f32>,
    @location(1) color: vec4<f32>,
};

@vertex
fn vertex(vertex: Vertex) -> VertexOutput {
    let world_from_local = mesh_functions::get_world_from_local(vertex.instance_index);
    let middle = (world_from_local * vec4<f32>(vertex.position, 1.0)).xyz;
    let placed = place(middle, vertex.corner, vertex.moving, vertex.drawing);
    var out: VertexOutput;
    out.position = position_world_to_clip(placed.position);
    out.uv = vertex.uv;
    if placed.amid > 0.5 {
        out.uv.y = 0.5;
    }
    out.color = vertex.color;
    return out;
}

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return blended(textureSample(picture, picture_sampler, in.uv) * in.color, blending);
}
";

/// The vertex stage of particles drawn with a material file: each square placed by
/// `abyss::particle::place`, facing the camera for its light, handing the material's fragment
/// shader what a mesh's vertex stage hands it (`bevy_pbr::forward_io::VertexOutput`).
pub const LIT_PARTICLE_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("9a3c5e7f-2d41-4b68-8c0e-6f1d3b5a7c92");

#[cfg(feature = "3d")]
const LIT_PARTICLE_SHADER_SOURCE: &str = "import bevy_pbr::render::{
    mesh_functions,
    forward_io::VertexOutput,
    view_transformations::position_world_to_clip,
};
import abyss_core::particle::place;

struct Vertex {
    @builtin(instance_index) instance_index: u32,
    @location(0) position: vec3<f32>,
    @location(1) corner: vec2<f32>,
    @location(2) uv: vec2<f32>,
    @location(3) color: vec4<f32>,
    @location(4) moving: vec3<f32>,
    @location(5) drawing: vec4<f32>,
    @if(VERTEX_NORMALS)
    @location(6) normal: vec3<f32>,
};

@vertex
fn vertex(vertex: Vertex) -> VertexOutput {
    let world_from_local = mesh_functions::get_world_from_local(vertex.instance_index);
    let middle = (world_from_local * vec4<f32>(vertex.position, 1.0)).xyz;
    let placed = place(middle, vertex.corner, vertex.moving, vertex.drawing);
    var out: VertexOutput;
    out.world_position = vec4<f32>(placed.position, 1.0);
    out.position = position_world_to_clip(placed.position);
    // A mesh's own normals, already turned into the world's; a square faces the camera.
    @if(VERTEX_NORMALS) {
        out.world_normal = normalize(vertex.normal);
    } @else {
        out.world_normal = placed.facing;
    }
    @if(VERTEX_UVS_A) {
        out.uv = vertex.uv;
        if placed.amid > 0.5 {
            out.uv.y = 0.5;
        }
    }
    @if(VERTEX_UVS_B)
    out.uv_b = vertex.uv;
    @if(VERTEX_COLORS)
    out.color = vertex.color;
    @if(VERTEX_OUTPUT_INSTANCE_INDEX)
    out.instance_index = vertex.instance_index;
    @if(VISIBILITY_RANGE_DITHER)
    out.visibility_range_dither = mesh_functions::get_visibility_range_dither_level(
        vertex.instance_index, world_from_local[3]);
    return out;
}
";

/// Has a pipeline draw particles with a material file: its vertex stage the particles'
/// ([`LIT_PARTICLE_SHADER`]), reading their mesh as it is made. What a particle's material
/// specializes with, of Bevy's own surface and of a game's shader alike.
///
/// # Errors
///
/// What Bevy refuses of a mesh that lacks a particle's attributes.
pub(crate) fn place_particles(
    descriptor: &mut RenderPipelineDescriptor,
    layout: &MeshVertexBufferLayoutRef,
) -> Result<(), SpecializedMeshPipelineError> {
    descriptor.vertex.shader = LIT_PARTICLE_SHADER;
    descriptor.vertex.buffers = vec![particle_vertices(layout)?];
    Ok(())
}

/// How a particle mesh's corners are read: where the particle is, its corner, its UV and color, the
/// way it goes, and how it is drawn.
fn particle_vertices(
    layout: &MeshVertexBufferLayoutRef,
) -> Result<bevy_mesh::VertexBufferLayout, SpecializedMeshPipelineError> {
    let mut read = vec![
        Mesh::ATTRIBUTE_POSITION.at_shader_location(0),
        CORNER.at_shader_location(1),
        Mesh::ATTRIBUTE_UV_0.at_shader_location(2),
        Mesh::ATTRIBUTE_COLOR.at_shader_location(3),
        MOVING.at_shader_location(4),
        DRAWING.at_shader_location(5),
    ];
    // Particles drawn as a mesh bring its normals, which Bevy's mesh pipeline says by
    // `VERTEX_NORMALS`, and the particles' vertex stage reads where it does.
    if layout.0.contains(Mesh::ATTRIBUTE_NORMAL) {
        read.push(Mesh::ATTRIBUTE_NORMAL.at_shader_location(6));
    }
    Ok(layout.0.get_layout(&read)?)
}

/// The engine's shader for particles drawn flat, among sprites.
pub const FLAT_PARTICLE_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("8e7d6c5b-4a39-4281-b0f9-e8d7c6b5a493");

const FLAT_PARTICLE_SHADER_SOURCE: &str =
    "import bevy_sprite_render::mesh2d::vertex_output::VertexOutput;
import abyss_core::particle_blending::blended;

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var picture: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(1) var picture_sampler: sampler;
@group(constants::MATERIAL_BIND_GROUP) @binding(2) var<uniform> blending: vec4<f32>;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    var color = textureSample(picture, picture_sampler, in.uv);
    @if(VERTEX_COLORS)
    color = color * in.color;
    return blended(color, blending);
}
";

/// How particles drawn in 3D with their texture look: the texture, and how they are blended -
/// `blending.x` 1 adds them to what is behind, 0 lays them over it, premultiplied either way;
/// `blending.y` 1 draws them solid instead, the nearest drawn, cut away where less than half opaque
/// (Bevy's alpha mask).
#[derive(Asset, AsBindGroup, TypePath, Clone, Debug)]
pub struct ParticleMaterial {
    /// The picture each particle is.
    #[texture(0)]
    #[sampler(1)]
    pub picture: Handle<Image>,
    /// How they are blended; see [`blending_of`].
    #[uniform(2)]
    pub blending: Vec4,
}

impl Material for ParticleMaterial {
    fn vertex_shader() -> ShaderRef {
        ShaderRef::Handle(PARTICLE_SHADER)
    }

    fn fragment_shader() -> ShaderRef {
        ShaderRef::Handle(PARTICLE_SHADER)
    }

    fn alpha_mode(&self) -> AlphaMode {
        if self.blending.y > 0.5 { AlphaMode::Mask(0.5) } else { AlphaMode::Premultiplied }
    }

    fn enable_prepass() -> bool {
        false
    }

    fn enable_shadows() -> bool {
        false
    }

    fn specialize(
        _: &MaterialPipeline,
        descriptor: &mut RenderPipelineDescriptor,
        layout: &MeshVertexBufferLayoutRef,
        _: MaterialPipelineKey<Self>,
    ) -> Result<(), SpecializedMeshPipelineError> {
        descriptor.vertex.buffers = vec![particle_vertices(layout)?];
        Ok(())
    }
}

/// What a material of Bevy's own surface is given to draw particles: their vertex stage in place of
/// a mesh's, no prepass and no shadows; nothing of its own to bind.
#[derive(Asset, AsBindGroup, TypePath, Clone, Debug, Default)]
pub struct ParticleExtension {}

impl MaterialExtension for ParticleExtension {
    fn vertex_shader() -> ShaderRef {
        ShaderRef::Handle(LIT_PARTICLE_SHADER)
    }

    fn enable_prepass() -> bool {
        false
    }

    fn enable_shadows() -> bool {
        false
    }

    fn specialize(
        _: &MaterialExtensionPipeline,
        descriptor: &mut RenderPipelineDescriptor,
        layout: &MeshVertexBufferLayoutRef,
        _: MaterialExtensionKey<Self>,
    ) -> Result<(), SpecializedMeshPipelineError> {
        place_particles(descriptor, layout)
    }
}

/// A material of Bevy's own surface drawing particles: a copy of the file's, with their vertex
/// stage.
pub type StandardParticleMaterial = ExtendedMaterial<StandardMaterial, ParticleExtension>;

/// How particles drawn flat look: as [`ParticleMaterial`], through a 2D camera, which reads only
/// how they are blended; their squares are turned and stretched as their mesh is made.
#[derive(Asset, AsBindGroup, TypePath, Clone, Debug)]
pub struct FlatParticleMaterial {
    /// The picture each particle is.
    #[texture(0)]
    #[sampler(1)]
    pub picture: Handle<Image>,
    /// How they are blended; see [`blending_of`].
    #[uniform(2)]
    pub blending: Vec4,
}

impl Material2d for FlatParticleMaterial {
    fn fragment_shader() -> ShaderRef {
        ShaderRef::Handle(FLAT_PARTICLE_SHADER)
    }

    fn alpha_mode(&self) -> AlphaMode2d {
        AlphaMode2d::Blend
    }

    fn specialize(
        _: &Material2dPipeline,
        descriptor: &mut RenderPipelineDescriptor,
        _: &MeshVertexBufferLayoutRef,
        _: Material2dKey<Self>,
    ) -> Result<(), SpecializedMeshPipelineError> {
        if let Some(fragment) = descriptor.fragment.as_mut() {
            for target in fragment.targets.iter_mut().flatten() {
                target.blend = Some(BlendState::PREMULTIPLIED_ALPHA_BLENDING);
            }
        }
        Ok(())
    }
}

/// Marks the engine's entity an emitter's particles are drawn on, or its trails: drawn flat, the
/// trails just under the particles they tie with (`crate::sprite`'s sorting).
#[derive(Component, Debug, Clone, Copy)]
pub struct ParticleSurface {
    /// Whether it is the trails'.
    pub trails: bool,
    /// The entity whose mesh it draws: an emitter, a Trail or a Line.
    pub of: Entity,
}

/// What draws one emitter's particles.
struct Surface {
    /// The entity its mesh is on.
    entity: Entity,
    /// Its mesh, made again each frame its particles are out.
    mesh: Handle<Mesh>,
    /// Whether it is drawn flat.
    flat: bool,
    /// Its texture's material, drawn in 3D.
    material: Option<Handle<ParticleMaterial>>,
    /// What it is drawn with in 3D now: its texture's material, or a copy of a material file's.
    look: Look,
    /// Its material, drawn flat.
    flat_material: Option<Handle<FlatParticleMaterial>>,
    /// The texture it was last given.
    texture: bevy_asset::AssetId<Image>,
    /// How it was last blended.
    blending: Vec4,
    /// The sorting layer and order it was last given, drawn flat.
    sorting: SortingOrder,
    /// Whether it was last shown.
    shown: bool,
    /// Whether its mesh holds what it draws: none where its last was made of nothing.
    filled: bool,
    /// The layers it was last put on.
    layers: Option<RenderLayers>,
}

/// When a surface's mesh is made: every frame, as an emitter's particles and trails and a Trail's
/// ribbon move; or only as what it draws changes, as a Line's, `true` this frame where it has.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Making {
    EveryFrame,
    AsItChanges(bool),
}

/// What a surface drawn in 3D is drawn with.
#[derive(Debug, Clone, PartialEq)]
enum Look {
    /// Its emitter's texture, by its own material.
    Texture,
    /// A copy, with the particles' vertex stage, of a material file of Bevy's own surface.
    Standard {
        /// The file's material, which the copy is made again from as it changes.
        source: bevy_asset::AssetId<SurfaceMaterial>,
        /// The copy.
        drawn: Handle<StandardParticleMaterial>,
    },
    /// A copy, marked as a particle's, of a material file running a game's shader.
    Shaded {
        /// The file's material.
        source: bevy_asset::AssetId<ShaderMaterial>,
        /// The copy.
        drawn: Handle<ShaderMaterial>,
    },
}

/// What draws each emitter's particles, and its trails, and each Trail's and each Line's ribbon, by
/// its entity.
#[derive(Resource, Default)]
struct ParticleSurfaces {
    surfaces: HashMap<Entity, Surface>,
    trails: HashMap<Entity, Surface>,
    alone: HashMap<Entity, Surface>,
    lines: HashMap<Entity, Surface>,
}

/// Gives a drawn world what draws particles: their materials, their shaders and picture, and the
/// frame's making of their meshes.
pub(crate) fn install(app: &mut App) {
    // In 3D, on Bevy's renderer of meshes, which a game built without 3D has none of; flat, its
    // particles among sprites are drawn as ever.
    #[cfg(feature = "3d")]
    if !app.is_plugin_added::<bevy_pbr::MaterialPlugin<ParticleMaterial>>() {
        app.add_plugins(bevy_pbr::MaterialPlugin::<ParticleMaterial>::default());
    }
    #[cfg(feature = "3d")]
    if !app.is_plugin_added::<bevy_pbr::MaterialPlugin<StandardParticleMaterial>>() {
        app.add_plugins(bevy_pbr::MaterialPlugin::<StandardParticleMaterial>::default());
    }
    // Without 3D their materials are kept, as ever, by what makes an emitter's mesh ([`draw`]), and
    // nothing draws them: an emitter not drawn flat is only in a game built with 3D.
    #[cfg(not(feature = "3d"))]
    {
        use bevy_asset::AssetApp;
        app.init_asset::<ParticleMaterial>();
        app.init_asset::<StandardParticleMaterial>();
    }
    if !app.is_plugin_added::<bevy_sprite_render::Material2dPlugin<FlatParticleMaterial>>() {
        app.add_plugins(bevy_sprite_render::Material2dPlugin::<FlatParticleMaterial>::default());
    }
    app.add_plugins(ParticleShaders);
    drawing(app);
}

/// What makes each emitter's mesh, once its particles have moved, and before Bevy says which
/// meshes changed this frame: so the renderer takes each mesh the frame it is made. Told a frame
/// late, it would take the mesh made since in its place, and be told again of one it had already
/// taken as the emitter stopped making them - at Stop, and as Flat was switched - saying "has
/// already been extracted" (bevy_asset 0.20.1, `src/lib.rs:677-683`, where `AssetEventSystems`
/// tells of a frame's changes in `PostUpdate` too, in no order with this; bevy_render 0.20.1,
/// `src/render_asset.rs:346-362`, which takes each mesh it is told of).
fn drawing(app: &mut App) {
    app.init_resource::<ParticleSurfaces>();
    app.add_systems(
        PostUpdate,
        draw.after(super::simulate::simulate)
            .after(crate::trail::follow)
            .before(bevy_asset::AssetEventSystems),
    );
}

/// Puts the particle shaders and picture where their materials find them, last, after every plugin
/// that might have made the collections again; as the UI panel's shaders are put.
struct ParticleShaders;

impl bevy_app::Plugin for ParticleShaders {
    fn build(&self, _: &mut App) {}

    fn finish(&self, app: &mut App) {
        let world = app.world_mut();
        if let Some(mut shaders) = world.get_resource_mut::<Assets<Shader>>() {
            // The 3D ones import Bevy's renderer of meshes, there only with 3D.
            #[cfg(feature = "3d")]
            shaders
                .insert(
                    PLACING_SHADER.id(),
                    Shader::from_wesl(PLACING_SHADER_SOURCE, "embedded://abyss_core/particle.wesl"),
                )
                .ok();
            shaders
                .insert(
                    BLENDING_SHADER.id(),
                    Shader::from_wesl(
                        BLENDING_SHADER_SOURCE,
                        "embedded://abyss_core/particle_blending.wesl",
                    ),
                )
                .ok();
            #[cfg(feature = "3d")]
            shaders
                .insert(
                    LIT_PARTICLE_SHADER.id(),
                    Shader::from_wesl(
                        LIT_PARTICLE_SHADER_SOURCE,
                        "embedded://abyss_core/lit_particle.wesl",
                    ),
                )
                .ok();
            #[cfg(feature = "3d")]
            shaders
                .insert(
                    PARTICLE_SHADER.id(),
                    Shader::from_wesl(
                        PARTICLE_SHADER_SOURCE,
                        "embedded://abyss_core/particle_drawn.wesl",
                    ),
                )
                .ok();
            shaders
                .insert(
                    FLAT_PARTICLE_SHADER.id(),
                    Shader::from_wesl(
                        FLAT_PARTICLE_SHADER_SOURCE,
                        "embedded://abyss_core/flat_particle.wesl",
                    ),
                )
                .ok();
        }
        if let Some(mut images) = world.get_resource_mut::<Assets<Image>>() {
            images.insert(SOFT_DOT.id(), soft_dot()).ok();
            images.insert(super::trails::SOFT_STREAK.id(), super::trails::soft_streak()).ok();
        }
    }
}

/// [`SOFT_DOT`]'s pixels: white, its opacity falling from its middle to its rim along a smooth
/// curve.
fn soft_dot() -> Image {
    let size = SOFT_DOT_SIZE;
    let middle = (size as f32 - 1.0) / 2.0;
    let mut pixels = Vec::with_capacity((size * size * 4) as usize);
    for y in 0..size {
        for x in 0..size {
            let out = Vec2::new(x as f32 - middle, y as f32 - middle).length() / (middle + 0.5);
            let near = (1.0 - out).clamp(0.0, 1.0);
            let alpha = near * near * (3.0 - 2.0 * near);
            pixels.extend_from_slice(&[255, 255, 255, (alpha * 255.0).round() as u8]);
        }
    }

    let mut image = Image::new(
        Extent3d { width: size, height: size, depth_or_array_layers: 1 },
        TextureDimension::D2,
        pixels,
        TextureFormat::Rgba8UnormSrgb,
        RenderAssetUsages::RENDER_WORLD,
    );
    image.sampler = ImageSampler::linear();
    image
}

/// What drawing an emitter reads of it: what it says, where it is, whether it is shown, and on
/// which layers.
type Emitted = (
    &'static ParticleEmitter,
    &'static GlobalTransform,
    Option<&'static InheritedVisibility>,
    Option<&'static RenderLayers>,
);

/// Where the meshes are put, as their surfaces are kept.
type Places<'w, 's> = Query<
    'w,
    's,
    (&'static mut Transform, &'static mut GlobalTransform, &'static mut Visibility),
    With<ParticleSurface>,
>;

/// What the frame's surfaces are made and kept with.
struct Keeping<'a, 'w, 's, 'fw, 'fs> {
    commands: &'a mut Commands<'w, 's>,
    meshes: &'a mut Assets<Mesh>,
    materials: &'a mut Assets<ParticleMaterial>,
    flat_materials: &'a mut Assets<FlatParticleMaterial>,
    files: &'a mut MaterialFiles<'fw, 'fs>,
    changed: &'a Changed,
}

/// What drawing a Trail reads of it: what it says, where it is, whether it is shown, and on which
/// layers.
type Trailed = (
    &'static crate::trail::Trail,
    &'static GlobalTransform,
    Option<&'static InheritedVisibility>,
    Option<&'static RenderLayers>,
);

/// What drawing a Line reads of it: what it says, the Spline beside it it may be drawn along, where
/// it is, whether it is shown, and on which layers, each told apart as it changes.
type Lined = (
    Entity,
    Ref<'static, crate::line::Line>,
    Option<Ref<'static, crate::spline::Spline>>,
    Ref<'static, GlobalTransform>,
    Option<&'static InheritedVisibility>,
    Option<&'static RenderLayers>,
);

/// Makes each emitter's mesh again from its particles where it stands, and with a Trails module its
/// trails' on a mesh of their own, shown as it is; makes what draws an emitter that has none, and
/// takes away what drew one that is gone. And each Trail's ribbon, on a mesh of its own, the same
/// way; and each Line's, made again only as the Line, its entity or the Spline it is drawn along
/// changes.
#[allow(clippy::too_many_arguments)]
fn draw(
    mut commands: Commands,
    runs: Res<ParticleRuns>,
    ribbons: Res<crate::trail::TrailRuns>,
    mut surfaces: ResMut<ParticleSurfaces>,
    mut meshes: ResMut<Assets<Mesh>>,
    mut materials: ResMut<Assets<ParticleMaterial>>,
    mut flat_materials: ResMut<Assets<FlatParticleMaterial>>,
    mut files: MaterialFiles,
    emitters: Query<Emitted, (GamesOrPrepared, Without<ParticleSurface>)>,
    trailing: Query<Trailed, (GamesOrPrepared, Without<ParticleSurface>)>,
    lined: Query<Lined, (GamesOrPrepared, Without<ParticleSurface>)>,
    mut unsplined: RemovedComponents<crate::spline::Spline>,
    mut places: Places,
) {
    let ParticleSurfaces { surfaces, trails, alone, lines } = &mut *surfaces;
    let changed = files.changed();
    let unsplined: bevy_ecs::entity::EntityHashSet = unsplined.read().collect();

    // What drew a Line that is gone, or one now drawn the other way, goes.
    lines.retain(|entity, surface| {
        let keep = lined.get(*entity).is_ok_and(|(_, line, ..)| line.flat == surface.flat);
        if !keep {
            commands.entity(surface.entity).despawn();
        }
        keep
    });

    // What drew a Trail with nothing left behind it any more, or one now drawn the other way, goes.
    alone.retain(|entity, surface| {
        let keep = ribbons.get(*entity).is_some()
            && trailing.get(*entity).is_ok_and(|(trail, ..)| trail.flat == surface.flat);
        if !keep {
            commands.entity(surface.entity).despawn();
        }
        keep
    });

    // What drew an emitter with no run any more, or one now drawn the other way, goes; and what
    // drew its trails, as it has none.
    surfaces.retain(|emitter, surface| {
        let keep = runs.get(*emitter).is_some()
            && emitters.get(*emitter).is_ok_and(|(drawn, ..)| drawn.flat == surface.flat);
        if !keep {
            commands.entity(surface.entity).despawn();
        }
        keep
    });
    trails.retain(|emitter, surface| {
        let keep = runs.get(*emitter).is_some()
            && emitters
                .get(*emitter)
                .is_ok_and(|(drawn, ..)| drawn.flat == surface.flat && drawn.trails.is_some());
        if !keep {
            commands.entity(surface.entity).despawn();
        }
        keep
    });

    let mut keeping = Keeping {
        commands: &mut commands,
        meshes: &mut meshes,
        materials: &mut materials,
        flat_materials: &mut flat_materials,
        files: &mut files,
        changed: &changed,
    };
    for (entity, run) in runs.iter() {
        let Ok((emitter, transform, visible, layers)) = emitters.get(entity) else {
            continue;
        };

        let at = transform.translation();
        let world_from_local = transform.affine();
        let visible = visible.is_none_or(|visible| visible.get());

        // Drawn as a mesh, nothing until it has one whose points are read.
        let particles = |meshes: &Assets<Mesh>| {
            if run.particles.is_empty() {
                None
            } else if emitter.render_mode == ParticleRenderMode::Mesh {
                let source = meshes.get(&emitter.mesh)?;
                mesh_particles(&run.particles, emitter, source, &world_from_local, at)
            } else if emitter.flat {
                Some(flat_mesh(&run.particles, emitter, &world_from_local, at))
            } else {
                Some(facing_mesh(&run.particles, emitter, &world_from_local, at))
            }
        };
        keep(
            &mut keeping,
            surfaces,
            &mut places,
            entity,
            Drawn::of(emitter, Surfaced::Particles),
            (&emitter.texture, &emitter.material),
            (at, visible, layers),
            &particles,
            Making::EveryFrame,
        );

        // Its trails, with their own texture and material, where it has some.
        if let Some(settings) = &emitter.trails {
            let ribbons = |_: &Assets<Mesh>| {
                let ribbons = super::trails::ribbons(
                    settings,
                    &run.particles,
                    run.trails(),
                    emitter.simulation_space,
                    &world_from_local,
                );
                (!ribbons.is_empty()).then(|| {
                    let facing = if emitter.flat {
                        super::trails::RibbonFacing::Flat
                    } else {
                        super::trails::RibbonFacing::Camera
                    };
                    super::trails::ribbon_mesh(
                        &ribbons,
                        at,
                        facing,
                        settings.into(),
                        super::trails::RibbonShape::default(),
                    )
                })
            };
            let picture = super::trails::texture_of(emitter);
            let material = super::trails::TrailMaterial::of(emitter);
            keep(
                &mut keeping,
                trails,
                &mut places,
                entity,
                Drawn::of(emitter, Surfaced::Trails),
                (&picture, &material),
                (at, visible, layers),
                &ribbons,
                Making::EveryFrame,
            );
        }
    }

    // Each Trail's ribbon: what its entity left behind it, and where it is now.
    for (entity, run) in ribbons.iter() {
        let Ok((trail, transform, visible, layers)) = trailing.get(entity) else {
            continue;
        };
        let at = transform.translation();
        let visible = visible.is_none_or(|visible| visible.get());
        let ribbon = |_: &Assets<Mesh>| crate::trail::mesh_of(trail, run, entity, at);
        let drawn = Drawn {
            flat: trail.flat,
            blending: blending_for(trail.blending),
            sorting: SortingOrder { layer: trail.sorting_layer, order: trail.order_in_layer },
            surfaced: Surfaced::Trail,
        };
        keep(
            &mut keeping,
            alone,
            &mut places,
            entity,
            drawn,
            (&trail.texture, &trail.material),
            (at, visible, layers),
            &ribbon,
            Making::EveryFrame,
        );
    }

    // Each Line's ribbon, made again only as it, its entity or the Spline it is drawn along changes,
    // that Spline taken away too.
    for (entity, line, spline, transform, visible, layers) in &lined {
        let at = transform.translation();
        let world_from_local = transform.affine();
        let visible = visible.is_none_or(|visible| visible.get());
        let resplined = line.along_spline
            && (spline.as_ref().is_some_and(|spline| spline.is_changed())
                || unsplined.contains(&entity));
        let changed = line.is_changed()
            || transform.is_changed()
            || resplined
            || !lines.contains_key(&entity);
        let spline = spline.as_deref();
        let ribbon =
            |_: &Assets<Mesh>| crate::line::mesh_of(&line, spline, entity, &world_from_local, at);
        let drawn = Drawn {
            flat: line.flat,
            blending: blending_for(line.blending),
            sorting: SortingOrder { layer: line.sorting_layer, order: line.order_in_layer },
            surfaced: Surfaced::Line,
        };
        keep(
            &mut keeping,
            lines,
            &mut places,
            entity,
            drawn,
            (&line.texture, &line.material),
            (at, visible, layers),
            &ribbon,
            Making::AsItChanges(changed),
        );
    }
}

/// Which of the meshes the engine draws effects on a surface is.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Surfaced {
    /// An emitter's particles.
    Particles,
    /// An emitter's trails.
    Trails,
    /// A Trail's ribbon.
    Trail,
    /// A Line's ribbon.
    Line,
}

impl Surfaced {
    /// The name its entity is given.
    fn name(self) -> &'static str {
        match self {
            Self::Particles => "Particles",
            Self::Trails => "Particle Trails",
            Self::Trail => "Trail",
            Self::Line => "Line",
        }
    }
}

/// How a surface's mesh is drawn: flat or in 3D, blended how, and where among sprites drawn flat.
#[derive(Debug, Clone, Copy, PartialEq)]
struct Drawn {
    /// Whether it is drawn flat, among sprites.
    flat: bool,
    /// How it is blended; see [`blending_of`].
    blending: Vec4,
    /// Its sorting layer and order, drawn flat.
    sorting: SortingOrder,
    /// Which mesh it is.
    surfaced: Surfaced,
}

impl Drawn {
    /// How `emitter`'s particles, or its trails, are drawn.
    fn of(emitter: &ParticleEmitter, surfaced: Surfaced) -> Self {
        Self {
            flat: emitter.flat,
            blending: blending_of(emitter),
            sorting: sorting_of(emitter),
            surfaced,
        }
    }
}

/// Keeps what draws one of an entity's meshes - an emitter's particles' or its trails', a Trail's
/// ribbon - among `surfaces`, by its `entity`: made with the first mesh `build` makes, never
/// before; drawn with `look`, its picture and its material file, and blended and sorted as `drawn`
/// says and on the layers it is on, each as it changes; and shown this frame with the mesh `build`
/// makes now, where it stands at `seen.0` and is shown, `seen.1`, on its layers, `seen.2` - or
/// hidden where it makes none. Made only as `making` says: every frame, or as what it draws
/// changes, the mesh it has kept meanwhile, and handed over hidden too, as nothing makes it again
/// to show.
#[allow(clippy::too_many_arguments)]
fn keep(
    keeping: &mut Keeping,
    surfaces: &mut HashMap<Entity, Surface>,
    places: &mut Places,
    entity: Entity,
    drawn: Drawn,
    look: (&Handle<Image>, &EmitterMaterial),
    seen: (Vec3, bool, Option<&RenderLayers>),
    build: &dyn Fn(&Assets<Mesh>) -> Option<Mesh>,
    making: Making,
) {
    let (picture, material) = look;
    let (at, visible, layers) = seen;

    // Made with its first mesh, never before: the renderer is never handed a mesh with nothing in
    // it, which it skips with a warning every frame, "contains no vertices" (bevy_render 0.20.1,
    // `src/mesh/allocator.rs:433-436` and `:502-504`).
    if !surfaces.contains_key(&entity) {
        let Some(first) = build(keeping.meshes) else {
            return;
        };
        let made = make(keeping, entity, drawn, picture, at, first);
        surfaces.insert(entity, made);
    }
    let Some(surface) = surfaces.get_mut(&entity) else {
        return;
    };

    // Its texture, blended as it says now.
    let blending = drawn.blending;
    if surface.blending != blending || surface.texture != picture.id() {
        surface.blending = blending;
        surface.texture = picture.id();
        if let Some(mut drawn) =
            surface.material.as_ref().and_then(|handle| keeping.materials.get_mut(handle))
        {
            drawn.blending = blending;
            drawn.picture = picture.clone();
        }
        if let Some(mut drawn) =
            surface.flat_material.as_ref().and_then(|handle| keeping.flat_materials.get_mut(handle))
        {
            drawn.blending = blending;
            drawn.picture = picture.clone();
        }
    }

    // In 3D, its material file in place of its texture, the copy made again as the file changes.
    if !surface.flat {
        keeping.files.look(keeping.commands, surface, material, keeping.changed);
    }

    // Drawn flat, among sprites by its layer and order.
    let sorting = drawn.sorting;
    if surface.flat && surface.sorting != sorting {
        surface.sorting = sorting;
        keeping.commands.entity(surface.entity).insert(sorting);
    }

    if surface.layers.as_ref() != layers {
        surface.layers = layers.cloned();
        match layers {
            Some(layers) => keeping.commands.entity(surface.entity).insert(layers.clone()),
            None => keeping.commands.entity(surface.entity).remove::<RenderLayers>(),
        };
    }

    let kept = matches!(making, Making::AsItChanges(_));
    let frame = (making != Making::AsItChanges(false)).then(|| build(keeping.meshes));
    if let Some(made) = &frame {
        surface.filled = made.is_some();
    }
    let shown = surface.filled && visible;

    // Not there until the frame after it was made, which it is made hidden for.
    if let Ok((mut place, mut global, mut visibility)) = places.get_mut(surface.entity) {
        if shown != surface.shown {
            *visibility = if shown { Visibility::Visible } else { Visibility::Hidden };
            surface.shown = shown;
        }
        // Where its entity is, and its global transform with it, so the mesh made for this frame
        // is drawn this frame rather than where the transform said at the last.
        if place.translation != at {
            place.translation = at;
            *global = GlobalTransform::from_translation(at);
        }
    }

    if (shown || kept)
        && let Some(Some(frame)) = frame
    {
        keeping.meshes.insert(surface.mesh.id(), frame).ok();
    }
}

/// What a texture's material's `blending` is for `emitter`: in x 1 where its particles are added,
/// 0 where they are laid over; in y 1 where they are solid.
pub fn blending_of(emitter: &ParticleEmitter) -> Vec4 {
    blending_for(emitter.blending)
}

/// What a texture's material's `blending` is for `blending`, an emitter's, a Trail's or a Line's.
pub fn blending_for(blending: ParticleBlending) -> Vec4 {
    match blending {
        ParticleBlending::Alpha => Vec4::ZERO,
        ParticleBlending::Additive => Vec4::new(1.0, 0.0, 0.0, 0.0),
        ParticleBlending::Opaque => Vec4::new(0.0, 1.0, 0.0, 0.0),
    }
}

/// How `emitter`'s particles are drawn, as each corner says it ([`DRAWING`]): its render mode's
/// number, its speed scale and its length scale.
pub fn drawing_of(emitter: &ParticleEmitter) -> [f32; 4] {
    [emitter.render_mode as u32 as f32, emitter.speed_scale, emitter.length_scale, 0.0]
}

/// The material files emitters name, and the copies of them that draw their particles, kept as the
/// files change.
#[derive(bevy_ecs::system::SystemParam)]
struct MaterialFiles<'w, 's> {
    standard: ResMut<'w, Assets<SurfaceMaterial>>,
    standard_drawn: ResMut<'w, Assets<StandardParticleMaterial>>,
    shaded: ResMut<'w, Assets<ShaderMaterial>>,
    standard_changes: MessageReader<'w, 's, bevy_asset::AssetEvent<SurfaceMaterial>>,
    shaded_changes: MessageReader<'w, 's, bevy_asset::AssetEvent<ShaderMaterial>>,
}

/// The files that changed since the last frame, by their materials.
#[derive(Default)]
struct Changed {
    standard: Vec<bevy_asset::AssetId<SurfaceMaterial>>,
    shaded: Vec<bevy_asset::AssetId<ShaderMaterial>>,
}

impl MaterialFiles<'_, '_> {
    /// Which files' materials changed since the last frame.
    fn changed(&mut self) -> Changed {
        fn modified<A: Asset>(event: &bevy_asset::AssetEvent<A>) -> Option<bevy_asset::AssetId<A>> {
            match event {
                bevy_asset::AssetEvent::Modified { id } => Some(*id),
                _ => None,
            }
        }
        Changed {
            standard: self.standard_changes.read().filter_map(modified).collect(),
            shaded: self.shaded_changes.read().filter_map(modified).collect(),
        }
    }

    /// Draws `surface` with what `material` names: its texture's material for none, else a copy of
    /// the file's, made where it names another and made again where the file changed.
    fn look(
        &mut self,
        commands: &mut Commands,
        surface: &mut Surface,
        material: &EmitterMaterial,
        changed: &Changed,
    ) {
        let stale = match (&surface.look, material) {
            (Look::Texture, EmitterMaterial::None) => false,
            (Look::Standard { source, .. }, EmitterMaterial::Standard(file)) => {
                *source != file.id() || changed.standard.contains(source)
            }
            (Look::Shaded { source, .. }, EmitterMaterial::Shaded(file)) => {
                *source != file.id() || changed.shaded.contains(source)
            }
            _ => true,
        };
        if !stale {
            return;
        }

        // The file changed: its copy made again in place, drawn as before.
        match (&surface.look, material) {
            (Look::Standard { source, drawn }, EmitterMaterial::Standard(file))
                if *source == file.id() =>
            {
                if let (Some(base), Some(mut copy)) = (
                    self.standard.get(file).map(|file| file.base.clone()),
                    self.standard_drawn.get_mut(drawn),
                ) {
                    copy.base = base;
                }
                return;
            }
            (Look::Shaded { source, drawn }, EmitterMaterial::Shaded(file))
                if *source == file.id() =>
            {
                if let (Some(read), Some(mut copy)) =
                    (self.shaded.get(file).cloned(), self.shaded.get_mut(drawn))
                {
                    *copy = ShaderMaterial { particle: true, ..read };
                }
                return;
            }
            _ => {}
        }

        // Another material: drawn with it, or with its texture's where the file is not read yet.
        let mut entity = commands.entity(surface.entity);
        entity.remove::<(
            MeshMaterial3d<ParticleMaterial>,
            MeshMaterial3d<StandardParticleMaterial>,
            MeshMaterial3d<ShaderMaterial>,
        )>();
        surface.look = match material {
            EmitterMaterial::Standard(file) => {
                match self.standard.get(file).map(|file| file.base.clone()) {
                    Some(base) => {
                        let drawn = self
                            .standard_drawn
                            .add(ExtendedMaterial { base, extension: ParticleExtension {} });
                        entity.insert(MeshMaterial3d(drawn.clone()));
                        Look::Standard { source: file.id(), drawn }
                    }
                    None => Look::Texture,
                }
            }
            EmitterMaterial::Shaded(file) => match self.shaded.get(file).cloned() {
                Some(read) => {
                    let drawn = self.shaded.add(ShaderMaterial { particle: true, ..read });
                    entity.insert(MeshMaterial3d(drawn.clone()));
                    Look::Shaded { source: file.id(), drawn }
                }
                None => Look::Texture,
            },
            EmitterMaterial::None => Look::Texture,
        };
        if surface.look == Look::Texture
            && let Some(material) = &surface.material
        {
            entity.insert(MeshMaterial3d(material.clone()));
        }
    }
}

/// Where `emitter`, drawn flat, is drawn among sprites.
fn sorting_of(emitter: &ParticleEmitter) -> SortingOrder {
    SortingOrder { layer: emitter.sorting_layer, order: emitter.order_in_layer }
}

/// Makes the engine's entity one of `of`'s meshes is drawn on - an emitter's particles' or its
/// trails', a Trail's ribbon, as `drawn` says - at `at`, where `of` is: the mesh, `first`, made of
/// its first particles or ribbons, and its material with `picture`, drawn flat or in 3D; hidden for
/// the frame it is made in. A ribbon is a trail's among sprites, under the particles it ties with.
fn make(
    keeping: &mut Keeping,
    of: Entity,
    drawn: Drawn,
    picture: &Handle<Image>,
    at: Vec3,
    first: Mesh,
) -> Surface {
    let mesh = keeping.meshes.add(first);
    let blending = drawn.blending;
    let mut spawned = keeping.commands.spawn((
        ParticleSurface { trails: drawn.surfaced != Surfaced::Particles, of },
        Transform::from_translation(at),
        Visibility::Hidden,
        NoFrustumCulling,
        NotShadowCaster,
        EngineOwned,
        bevy_ecs::name::Name::new(drawn.surfaced.name()),
    ));

    let texture = picture.id();
    let picture = picture.clone();
    let (material, flat_material) = if drawn.flat {
        let material = keeping.flat_materials.add(FlatParticleMaterial { picture, blending });
        spawned.insert((Mesh2d(mesh.clone()), MeshMaterial2d(material.clone()), drawn.sorting));
        (None, Some(material))
    } else {
        let material = keeping.materials.add(ParticleMaterial { picture, blending });
        spawned.insert((Mesh3d(mesh.clone()), MeshMaterial3d(material.clone())));
        (Some(material), None)
    };

    Surface {
        entity: spawned.id(),
        mesh,
        flat: drawn.flat,
        material,
        flat_material,
        look: Look::Texture,
        texture,
        blending,
        sorting: drawn.sorting,
        shown: false,
        filled: true,
        layers: None,
    }
}

/// Where a particle mesh is kept: in the render world alone, its data moved there as it is drawn,
/// never copied, as the next frame's mesh takes its place. Moved once, so made before Bevy says it
/// changed; see `drawing`.
pub(crate) const MOVED_TO_RENDERER: RenderAssetUsages = RenderAssetUsages::RENDER_WORLD;

/// Where each corner's picture is: its bottom left first, round as the corners go.
const UVS: [[f32; 2]; 4] = [[0.0, 1.0], [1.0, 1.0], [1.0, 0.0], [0.0, 0.0]];

#[cfg(test)]
mod tests;
