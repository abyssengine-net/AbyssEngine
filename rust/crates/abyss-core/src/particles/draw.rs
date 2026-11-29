//! Drawing particles: an emitter's particles one mesh, made again each frame they are out, on an
//! entity of the engine's own that stands where the emitter is. See the module above.
//!
//! # Facing whoever looks, in 3D
//!
//! A particle is a square whose middle is where the particle is and whose corners are said apart
//! from it, as how far right and up of the middle each is ([`CORNER`]). The engine's particle shader
//! puts them right and up as the camera drawing it sees right and up, so the same mesh faces the
//! Scene panel's camera and the game's at once; the CPU never needs to know which camera looks.
//!
//! # Drawn out, lying flat, standing upright
//!
//! The shader turns each square as the emitter's [`ParticleRenderMode`] says, read from each corner
//! ([`DRAWING`]) so every material draws it the same. Stretched, it is drawn along the way the
//! particle goes as the camera sees it ([`MOVING`], in the world's space), as wide as it is and as
//! long as its size times the length scale and its speed times the speed scale, about its middle;
//! not turned on its face. Horizontal, it lies in the world's XZ plane facing up; vertical, it stands
//! upright, turned toward the camera about the up axis only. Each is turned on its face as a billboard
//! is, but the stretched. Where each corner goes is one WGSL function, `abyss::particle::place`
//! ([`PLACING_SHADER`]), every particle shader imports; how a textured one blends its color, laid
//! over, added or solid, another, `abyss::particle_blending::blended` ([`BLENDING_SHADER`]).
//!
//! # Or a material file
//!
//! In 3D an emitter's [`EmitterMaterial`] says how its particles look instead of its texture and
//! blending. One of Bevy's own surface is drawn as an [`ExtendedMaterial`] of a copy of it with
//! [`ParticleExtension`], whose vertex stage is the particles' ([`LIT_PARTICLE_SHADER`]): placed as
//! above, facing the camera for its light, and handing Bevy's surface what a mesh does, so it is lit
//! or not, textured and blended as the material says. One running a game's shader is a copy of it
//! marked as a particle's ([`ShaderMaterial::particle`]), the same vertex stage before the game's
//! fragment shader, blended premultiplied unless its material says otherwise (Mask cuts it out). Either copy is made again as the file changes, so editing
//! it shows at once.
//!
//! # Or as a mesh
//!
//! Rendered as a Mesh, each particle is its emitter's mesh, copied into the frame's mesh on the CPU:
//! sized along X, Y and Z as it is, turned about all three - Z, then X, then Y, as a transform's
//! angles are - and placed where it is, its normals turned with it; it has no corners to be said
//! apart, so the shader places each of its points where it is (`abyss::particle::place` with none),
//! and a material lights it by its normals (`VERTEX_NORMALS`, which only a mesh brings).
//!
//! # A texture, or one tile of it
//!
//! Each square shows the emitter's texture, or, with a sheet ([`ParticleSheet`]), the tile its
//! particle is at, by its UVs: the texture is one, the tiles a grid over it.
//!
//! # Flat, among sprites
//!
//! An emitter drawn flat is a 2D mesh a 2D camera draws among sprites: its squares are laid in the XY
//! plane, as a sprite is, and turned there, or drawn out along the way each goes there. The entity
//! its mesh is on carries the emitter's sorting layer and order (`SortingOrder`), so the 2D camera
//! draws it among sprites by them as it draws a sprite ([`crate::sprite`]'s sorting).
//!
//! # Not the scene's
//!
//! The entity a mesh is on is the engine's, with no parent and in no scene, so no scene saves it and
//! no Stop or Duplicate touches it. It stands where its emitter is, which is where the renderer sorts
//! it among what else is see-through, and is shown as the emitter is, and on its layers.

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

/// Where a particle's corner is from its middle: how far right and how far up, as the camera drawing
/// it sees right and up, in units.
pub const CORNER: MeshVertexAttribute =
    MeshVertexAttribute::new("Particle_Corner", 1_946_211_532, VertexFormat::Float32x2);

/// How fast a particle goes and which way, in the world's space, in units a second: what a stretched
/// one is drawn along.
pub const MOVING: MeshVertexAttribute =
    MeshVertexAttribute::new("Particle_Moving", 1_946_211_533, VertexFormat::Float32x3);

/// How a particle is drawn, at each of its corners: its render mode's number in x, its speed scale in
/// y and its length scale in z.
pub const DRAWING: MeshVertexAttribute =
    MeshVertexAttribute::new("Particle_Drawing", 1_946_211_534, VertexFormat::Float32x4);

/// The picture a particle is drawn with: white, opaque at its middle and fading to nothing at its rim.
pub const SOFT_DOT: Handle<Image> =
    bevy_asset::uuid_handle!("6f1c9a3e-2b84-4d57-9e0a-7c3b5d1f8e42");

/// How many pixels across [`SOFT_DOT`] is.
const SOFT_DOT_SIZE: u32 = 64;

/// Where each particle shader puts a square's corner: `abyss_core::particle::place`.
pub const PLACING_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("4b9e2f61-7c3d-4a85-b1e0-9d2c6f3a8e17");

const PLACING_SHADER_SOURCE: &str = "import bevy_pbr::render::mesh_view_bindings::view;

// Where a particle's corner is in the world, and the way its square faces; and whether it is a
// ribbon's point placed at the middle of a corner, across the middle of its texture whatever its own
// place across it says, amid 1.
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
/// `abyss::particle::place`, facing the camera for its light, handing the material's fragment shader
/// what a mesh's vertex stage hands it (`bevy_pbr::forward_io::VertexOutput`).
pub const LIT_PARTICLE_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("9a3c5e7f-2d41-4b68-8c0e-6f1d3b5a7c92");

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

/// A material of Bevy's own surface drawing particles: a copy of the file's, with their vertex stage.
pub type StandardParticleMaterial = ExtendedMaterial<StandardMaterial, ParticleExtension>;

/// How particles drawn flat look: as [`ParticleMaterial`], through a 2D camera, which reads only how
/// they are blended; their squares are turned and stretched as their mesh is made.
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
        source: bevy_asset::AssetId<StandardMaterial>,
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
    if !app.is_plugin_added::<bevy_pbr::MaterialPlugin<ParticleMaterial>>() {
        app.add_plugins(bevy_pbr::MaterialPlugin::<ParticleMaterial>::default());
    }
    if !app.is_plugin_added::<bevy_pbr::MaterialPlugin<StandardParticleMaterial>>() {
        app.add_plugins(bevy_pbr::MaterialPlugin::<StandardParticleMaterial>::default());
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
            shaders
                .insert(
                    LIT_PARTICLE_SHADER.id(),
                    Shader::from_wesl(
                        LIT_PARTICLE_SHADER_SOURCE,
                        "embedded://abyss_core/lit_particle.wesl",
                    ),
                )
                .ok();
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

/// [`SOFT_DOT`]'s pixels: white, its opacity falling from its middle to its rim along a smooth curve.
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

/// What drawing an emitter reads of it: what it says, where it is, whether it is shown, and on which
/// layers.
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

/// What drawing a Line reads of it: what it says, where it is, whether it is shown, and on which
/// layers, each told apart as it changes.
type Lined = (
    Entity,
    Ref<'static, crate::line::Line>,
    Ref<'static, GlobalTransform>,
    Option<&'static InheritedVisibility>,
    Option<&'static RenderLayers>,
);

/// Makes each emitter's mesh again from its particles where it stands, and with a Trails module its
/// trails' on a mesh of their own, shown as it is; makes what draws an emitter that has none, and
/// takes away what drew one that is gone. And each Trail's ribbon, on a mesh of its own, the same way;
/// and each Line's, made again only as the Line or its entity changes.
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
    mut places: Places,
) {
    let ParticleSurfaces { surfaces, trails, alone, lines } = &mut *surfaces;
    let changed = files.changed();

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

    // What drew an emitter with no run any more, or one now drawn the other way, goes; and what drew
    // its trails, as it has none.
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

    // Each Line's ribbon, made again only as it or its entity changes.
    for (entity, line, transform, visible, layers) in &lined {
        let at = transform.translation();
        let world_from_local = transform.affine();
        let visible = visible.is_none_or(|visible| visible.get());
        let changed = line.is_changed() || transform.is_changed() || !lines.contains_key(&entity);
        let ribbon = |_: &Assets<Mesh>| crate::line::mesh_of(&line, entity, &world_from_local, at);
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
/// ribbon - among `surfaces`, by its `entity`: made with the first mesh `build` makes, never before;
/// drawn with `look`, its picture and its material file, and blended and sorted as `drawn` says and on
/// the layers it is on, each as it changes; and shown this frame with the mesh `build` makes now,
/// where it stands at `seen.0` and is shown, `seen.1`, on its layers, `seen.2` - or hidden where it
/// makes none. Made only as `making` says: every frame, or as what it draws changes, the mesh it has
/// kept meanwhile, and handed over hidden too, as nothing makes it again to show.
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
    // it, which it would not make room for and copy into all the same, saying "Use-after-free"
    // (bevy_render 0.19.1, `src/mesh/allocator.rs:375` and `:442`).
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
    standard: ResMut<'w, Assets<StandardMaterial>>,
    standard_drawn: ResMut<'w, Assets<StandardParticleMaterial>>,
    shaded: ResMut<'w, Assets<ShaderMaterial>>,
    standard_changes: MessageReader<'w, 's, bevy_asset::AssetEvent<StandardMaterial>>,
    shaded_changes: MessageReader<'w, 's, bevy_asset::AssetEvent<ShaderMaterial>>,
}

/// The files that changed since the last frame, by their materials.
#[derive(Default)]
struct Changed {
    standard: Vec<bevy_asset::AssetId<StandardMaterial>>,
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

    /// Draws `surface` with what `material` names: its texture's material for none, else a copy of the
    /// file's, made where it names another and made again where the file changed.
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
                if let (Some(base), Some(mut copy)) =
                    (self.standard.get(file).cloned(), self.standard_drawn.get_mut(drawn))
                {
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
            EmitterMaterial::Standard(file) => match self.standard.get(file).cloned() {
                Some(base) => {
                    let drawn = self
                        .standard_drawn
                        .add(ExtendedMaterial { base, extension: ParticleExtension {} });
                    entity.insert(MeshMaterial3d(drawn.clone()));
                    Look::Standard { source: file.id(), drawn }
                }
                None => Look::Texture,
            },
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
/// trails', a Trail's ribbon, as `drawn` says - at `at`, where `of` is: the mesh, `first`, made
/// of its first particles or ribbons, and its material with `picture`, drawn flat or in 3D; hidden for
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

/// Where a particle is in the world.
fn world_place(particle: &Particle, space: ParticleSpace, world_from_local: &Affine3A) -> Vec3 {
    match space {
        ParticleSpace::World => particle.position,
        ParticleSpace::Local => world_from_local.transform_point3(particle.position),
    }
}

/// The corners of a square `size.x` wide and `size.y` tall, turned `rotation`, from its middle: as
/// right and up of it.
fn corners(size: Vec2, rotation: f32) -> [Vec2; 4] {
    let half = size / 2.0;
    let (sin, cos) = rotation.sin_cos();
    [
        Vec2::new(-half.x, -half.y),
        Vec2::new(half.x, -half.y),
        Vec2::new(half.x, half.y),
        Vec2::new(-half.x, half.y),
    ]
    .map(|corner| {
        Vec2::new((corner.x * cos) - (corner.y * sin), (corner.x * sin) + (corner.y * cos))
    })
}

/// How fast a particle goes in the world, and which way, from how it goes in `space`.
fn world_way(particle: &Particle, space: ParticleSpace, world_from_local: &Affine3A) -> Vec3 {
    match space {
        ParticleSpace::World => particle.moving,
        ParticleSpace::Local => world_from_local.transform_vector3(particle.moving),
    }
}

/// The corners of a square `size.x` wide and `size.y` tall, unturned: what the shader draws a
/// stretched one along its way from.
fn upright(size: Vec2) -> [Vec2; 4] {
    corners(size, 0.0)
}

/// Where a particle mesh is kept: in the render world alone, its data moved there as it is drawn,
/// never copied, as the next frame's mesh takes its place. Moved once, so made before Bevy says it
/// changed; see `drawing`.
pub(crate) const MOVED_TO_RENDERER: RenderAssetUsages = RenderAssetUsages::RENDER_WORLD;

/// Where each corner's picture is: its bottom left first, round as the corners go.
const UVS: [[f32; 2]; 4] = [[0.0, 1.0], [1.0, 1.0], [1.0, 0.0], [0.0, 0.0]];

/// Where each corner's picture is for a particle: the whole texture, or with a sheet the tile it is
/// at, its life so far and its roll saying which.
fn uvs_of(particle: &Particle, sheet: Option<&ParticleSheet>) -> [[f32; 2]; 4] {
    let Some(sheet) = sheet else {
        return UVS;
    };

    let life = (particle.age / particle.lifetime.max(f32::EPSILON)).clamp(0.0, 1.0);
    let (column, row) = sheet.tile(life, particle.age, particle.roll);
    let (across, down) = (sheet.tiles_x.max(1) as f32, sheet.tiles_y.max(1) as f32);
    UVS.map(|[u, v]| [(column as f32 + u) / across, (row as f32 + v) / down])
}

/// Two triangles for each square, its four corners from `first`.
fn squares(count: usize) -> Indices {
    let mut indices = Vec::with_capacity(count * 6);
    for square in 0..count as u32 {
        let first = square * 4;
        indices.extend_from_slice(&[first, first + 1, first + 2, first, first + 2, first + 3]);
    }
    Indices::U32(indices)
}

/// The mesh of particles drawn in 3D: each square's middle where the particle is, from where the
/// mesh stands, its corners said apart for the shader to turn as the render mode says - unturned,
/// stretched - and the way it goes, in the world's space.
fn facing_mesh(
    particles: &[Particle],
    emitter: &ParticleEmitter,
    world_from_local: &Affine3A,
    at: Vec3,
) -> Mesh {
    let space = emitter.simulation_space;
    let stretched = emitter.render_mode == ParticleRenderMode::Stretched;
    let sheet = emitter.texture_sheet.as_ref();
    let mut positions = Vec::with_capacity(particles.len() * 4);
    let mut corner_offsets = Vec::with_capacity(particles.len() * 4);
    let mut uvs = Vec::with_capacity(particles.len() * 4);
    let mut colors = Vec::with_capacity(particles.len() * 4);
    let mut ways = Vec::with_capacity(particles.len() * 4);
    let drawing = drawing_of(emitter);
    for particle in particles {
        let middle = (world_place(particle, space, world_from_local) - at).to_array();
        let way = world_way(particle, space, world_from_local).to_array();
        let square = if stretched {
            upright(particle.size.truncate())
        } else {
            corners(particle.size.truncate(), particle.rotation.z)
        };
        for (corner, uv) in square.into_iter().zip(uvs_of(particle, sheet)) {
            positions.push(middle);
            corner_offsets.push(corner.to_array());
            uvs.push(uv);
            colors.push(particle.color.to_array());
            ways.push(way);
        }
    }
    let drawn = vec![drawing; positions.len()];

    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, MOVED_TO_RENDERER);
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, positions);
    mesh.insert_attribute(CORNER, corner_offsets);
    mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, uvs);
    mesh.insert_attribute(Mesh::ATTRIBUTE_COLOR, colors);
    mesh.insert_attribute(MOVING, ways);
    mesh.insert_attribute(DRAWING, drawn);
    mesh.insert_indices(squares(particles.len()));
    mesh
}

/// A flat particle's corners from its middle in the XY plane: turned on its face, or, stretched and
/// going, drawn out along its way there, as wide as it is and as long as its height times
/// `length_scale` and its speed times `speed_scale`.
fn flat_corners(particle: &Particle, way: Vec2, emitter: &ParticleEmitter) -> [Vec2; 4] {
    let speed = way.length();
    if emitter.render_mode != ParticleRenderMode::Stretched || speed <= 1e-5 {
        return corners(particle.size.truncate(), particle.rotation.z);
    }

    let along = way / speed;
    let side = Vec2::new(along.y, -along.x);
    let half = particle.size.x / 2.0;
    let drawn = (particle.size.y * emitter.length_scale) + (speed * emitter.speed_scale);
    upright(Vec2::ONE)
        .map(|corner| (side * corner.x.signum() * half) + (along * corner.y.signum() * drawn / 2.0))
}

/// The mesh of particles drawn flat: each square laid in the XY plane where the particle is, from
/// where the mesh stands, turned there or drawn out along its way.
fn flat_mesh(
    particles: &[Particle],
    emitter: &ParticleEmitter,
    world_from_local: &Affine3A,
    at: Vec3,
) -> Mesh {
    let space = emitter.simulation_space;
    let sheet = emitter.texture_sheet.as_ref();
    let mut positions = Vec::with_capacity(particles.len() * 4);
    let mut uvs = Vec::with_capacity(particles.len() * 4);
    let mut colors = Vec::with_capacity(particles.len() * 4);
    for particle in particles {
        let middle = world_place(particle, space, world_from_local) - at;
        let way = world_way(particle, space, world_from_local).truncate();
        for (corner, uv) in
            flat_corners(particle, way, emitter).into_iter().zip(uvs_of(particle, sheet))
        {
            positions.push((middle + corner.extend(0.0)).to_array());
            uvs.push(uv);
            colors.push(particle.color.to_array());
        }
    }

    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, MOVED_TO_RENDERER);
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, positions);
    mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, uvs);
    mesh.insert_attribute(Mesh::ATTRIBUTE_COLOR, colors);
    mesh.insert_indices(squares(particles.len()));
    mesh
}

/// How a particle drawn as a mesh is turned in the world: its own rotation - about Z, then X, then
/// Y, as a transform's angles are - and in the emitter's space the emitter's turn too.
fn world_turn(particle: &Particle, space: ParticleSpace, world_from_local: &Affine3A) -> Quat {
    let own = Quat::from_euler(
        EulerRot::YXZ,
        particle.rotation.y,
        particle.rotation.x,
        particle.rotation.z,
    );
    match space {
        ParticleSpace::World => own,
        ParticleSpace::Local => {
            let (_, turn, _) = world_from_local.to_scale_rotation_translation();
            turn * own
        }
    }
}

/// The mesh of particles drawn as `source`: a copy of it for each particle, sized, turned and placed
/// where the particle is, from where the mesh stands, its normals turned with it, its UVs those of
/// the particle's tile where there is a sheet, and the particle's color at every point; or none
/// for a source with no points read yet.
fn mesh_particles(
    particles: &[Particle],
    emitter: &ParticleEmitter,
    source: &Mesh,
    world_from_local: &Affine3A,
    at: Vec3,
) -> Option<Mesh> {
    let Some(bevy_mesh::VertexAttributeValues::Float32x3(points)) =
        source.try_attribute(Mesh::ATTRIBUTE_POSITION).ok()
    else {
        return None;
    };
    let normals = match source.try_attribute(Mesh::ATTRIBUTE_NORMAL).ok() {
        Some(bevy_mesh::VertexAttributeValues::Float32x3(normals)) => Some(normals),
        _ => None,
    };
    let pictured = match source.try_attribute(Mesh::ATTRIBUTE_UV_0).ok() {
        Some(bevy_mesh::VertexAttributeValues::Float32x2(uvs)) => Some(uvs),
        _ => None,
    };
    let order: Vec<u32> = match source.try_indices().ok() {
        Some(indices) => indices.iter().map(|index| index as u32).collect(),
        None => (0..points.len() as u32).collect(),
    };

    let space = emitter.simulation_space;
    let sheet = emitter.texture_sheet.as_ref();
    let count = particles.len() * points.len();
    let mut positions = Vec::with_capacity(count);
    let mut turned = Vec::with_capacity(count);
    let mut uvs = Vec::with_capacity(count);
    let mut colors = Vec::with_capacity(count);
    let mut ways = Vec::with_capacity(count);
    let mut indices = Vec::with_capacity(particles.len() * order.len());
    let drawing = drawing_of(emitter);
    for particle in particles {
        let middle = world_place(particle, space, world_from_local) - at;
        let way = world_way(particle, space, world_from_local).to_array();
        let turn = world_turn(particle, space, world_from_local);
        let size = particle.size.max(Vec3::splat(1e-6));
        let tile = uvs_of(particle, sheet);
        let (low, high) = (Vec2::from(tile[3]), Vec2::from(tile[1]));
        let first = positions.len() as u32;
        for (index, point) in points.iter().enumerate() {
            positions.push((middle + (turn * (Vec3::from_array(*point) * size))).to_array());
            let normal = normals.map_or(Vec3::Z, |normals| Vec3::from_array(normals[index]));
            turned.push((turn * (normal / size)).normalize_or_zero().to_array());
            let uv = pictured.map_or(Vec2::ZERO, |uvs| Vec2::from(uvs[index]));
            uvs.push((low + ((high - low) * uv)).to_array());
            colors.push(particle.color.to_array());
            ways.push(way);
        }
        indices.extend(order.iter().map(|index| first + index));
    }
    let drawn = vec![drawing; positions.len()];
    let unplaced = vec![[0.0f32; 2]; positions.len()];

    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, MOVED_TO_RENDERER);
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, positions);
    mesh.insert_attribute(Mesh::ATTRIBUTE_NORMAL, turned);
    mesh.insert_attribute(CORNER, unplaced);
    mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, uvs);
    mesh.insert_attribute(Mesh::ATTRIBUTE_COLOR, colors);
    mesh.insert_attribute(MOVING, ways);
    mesh.insert_attribute(DRAWING, drawn);
    mesh.insert_indices(Indices::U32(indices));
    Some(mesh)
}

#[cfg(test)]
mod tests {
    use super::*;

    use crate::particles::{ParticleNumber, ParticleSheetAnimation};

    /// A particle still, at the origin, half way through its life, its roll a quarter.
    fn still(moving: Vec3) -> Particle {
        Particle {
            position: Vec3::ZERO,
            velocity: moving,
            age: 0.5,
            lifetime: 1.0,
            size: Vec3::ONE,
            rotation: Vec3::ZERO,
            color: Vec4::ONE,
            gravity: 0.0,
            start_size: Vec3::ONE,
            start_color: Vec4::ONE,
            roll: 0.25,
            moving,
            id: 0,
        }
    }

    /// The particle shaders' own modules - where each puts a corner, every way of drawing one, and
    /// how each blends a color - compose and are WGSL naga takes, given the view the first reads in
    /// place of Bevy's.
    #[test]
    fn the_particle_shaders_own_modules_are_valid() {
        use crate::shading::composed::{composed, module, valid};
        // What a module alone is, every function of it kept: as its own main module.
        let kept = "fn kept() {}\n";
        let placing_module = module("abyss_core", &["particle"]);
        let placing = composed(
            &placing_module,
            &[
                (placing_module.clone(), &format!("{PLACING_SHADER_SOURCE}{kept}")),
                (
                    module("bevy_pbr", &["render", "mesh_view_bindings"]),
                    "struct View { world_from_view: mat4x4<f32>, world_position: vec3<f32> }\n\
                     @group(0) @binding(0) var<uniform> view: View;",
                ),
            ],
            &[],
            "",
        );
        valid(&placing, "the placing module");
        for mode in ["1u", "2u", "3u", "5u", "6u", "7u"] {
            assert!(PLACING_SHADER_SOURCE.contains(&format!("mode == {mode}")), "mode {mode}");
        }
        let blending_module = module("abyss_core", &["particle_blending"]);
        valid(
            &composed(
                &blending_module,
                &[(blending_module.clone(), BLENDING_SHADER_SOURCE)],
                &[],
                "",
            ),
            "the blending module",
        );
        for shader in [PARTICLE_SHADER_SOURCE, FLAT_PARTICLE_SHADER_SOURCE] {
            assert!(shader.contains("return blended("), "{shader}");
        }
    }

    /// Opaque, a texture's material draws solid, the nearest drawn and cut away where less than
    /// half opaque - Bevy's alpha mask - where laid over or added it blends premultiplied.
    #[test]
    fn opaque_is_drawn_solid_and_the_rest_blended() {
        let drawn = |blending| ParticleMaterial {
            picture: Handle::default(),
            blending: blending_for(blending),
        };
        assert_eq!(blending_for(ParticleBlending::Opaque), Vec4::new(0.0, 1.0, 0.0, 0.0));
        assert_eq!(drawn(ParticleBlending::Opaque).alpha_mode(), AlphaMode::Mask(0.5));
        assert_eq!(drawn(ParticleBlending::Alpha).alpha_mode(), AlphaMode::Premultiplied);
        assert_eq!(drawn(ParticleBlending::Additive).alpha_mode(), AlphaMode::Premultiplied);
    }

    /// A sheet's tiles are gone through over a particle's life: a whole sheet a row at a time from
    /// the top left; a single row its own row; a random row one picked by the particle's roll; from the
    /// tile it starts on, as many times as its cycles say. A particle's square shows its tile.
    #[test]
    fn a_sheets_tiles_are_gone_through_over_a_life() {
        let whole = ParticleSheet::default();
        let tiles: Vec<(u32, u32)> =
            [0.0, 0.3, 0.6, 0.9].iter().map(|&life| whole.tile(life, 0.0, 0.0)).collect();
        assert_eq!(tiles, [(0, 0), (1, 0), (0, 1), (1, 1)]);

        let twice = ParticleSheet { cycles: 2.0, ..ParticleSheet::default() };
        assert_eq!((twice.tile(0.3, 0.0, 0.0), twice.tile(0.6, 0.0, 0.0)), ((0, 1), (0, 0)));
        let later = ParticleSheet {
            start_frame: ParticleNumber::Constant(3.0),
            ..ParticleSheet::default()
        };
        assert_eq!((later.tile(0.0, 0.0, 0.0), later.tile(0.3, 0.0, 0.0)), ((1, 1), (0, 0)));

        let row = ParticleSheet {
            tiles_x: 4,
            tiles_y: 3,
            animation: ParticleSheetAnimation::SingleRow,
            row: 1,
            ..ParticleSheet::default()
        };
        assert_eq!((row.tile(0.0, 0.0, 0.0), row.tile(0.6, 0.0, 0.0)), ((0, 1), (2, 1)));
        assert_eq!(
            ParticleSheet { row: 9, ..row.clone() }.tile(0.0, 0.0, 0.0),
            (0, 2),
            "the last row there is"
        );

        let random = ParticleSheet { animation: ParticleSheetAnimation::RandomRow, ..row };
        let rows: std::collections::HashSet<u32> =
            (0..50).map(|step| random.tile(0.0, 0.0, step as f32 / 50.0).1).collect();
        assert_eq!(rows.len(), 3, "every row, picked by the roll: {rows:?}");

        // At so many frames a second, by its age whatever its life, round and round.
        let fps = ParticleSheet {
            time_mode: crate::particles::ParticleSheetTime::Fps,
            fps: 10.0,
            ..ParticleSheet::default()
        };
        assert_eq!(
            [0.05, 0.15, 0.25, 0.35, 0.45].map(|age| fps.tile(0.9, age, 0.0)),
            [(0, 0), (1, 0), (0, 1), (1, 1), (0, 0)]
        );
        assert_eq!(fps.tile(0.0, 0.15, 0.0), fps.tile(0.99, 0.15, 0.0), "its life says nothing");

        let sheet = ParticleSheet::default();
        let uvs = uvs_of(&still(Vec3::ZERO), Some(&sheet));
        assert_eq!(
            uvs,
            [[0.0, 1.0], [0.5, 1.0], [0.5, 0.5], [0.0, 0.5]],
            "the bottom left tile, half way"
        );
        assert_eq!(uvs_of(&still(Vec3::ZERO), None), UVS, "the whole texture");
    }

    /// A material's settings say how particles are blended, which render mode turns them, and the
    /// stretched's speed and length scales.
    #[test]
    fn settings_say_how_particles_are_blended_turned_and_stretched() {
        let emitter = ParticleEmitter {
            blending: ParticleBlending::Additive,
            render_mode: ParticleRenderMode::Stretched,
            speed_scale: 0.5,
            length_scale: 3.0,
            ..ParticleEmitter::default()
        };
        assert_eq!(blending_of(&emitter), Vec4::new(1.0, 0.0, 0.0, 0.0));
        assert_eq!(drawing_of(&emitter), [1.0, 0.5, 3.0, 0.0]);
        let vertical = ParticleEmitter {
            render_mode: ParticleRenderMode::VerticalBillboard,
            ..ParticleEmitter::default()
        };
        assert_eq!(blending_of(&vertical), Vec4::ZERO);
        assert_eq!(drawing_of(&vertical), [3.0, 0.0, 2.0, 0.0]);

        // Every corner of the mesh says it, so a material file draws it as the texture does.
        let mesh = facing_mesh(&[still(Vec3::X)], &emitter, &Affine3A::IDENTITY, Vec3::ZERO);
        let Some(bevy_mesh::VertexAttributeValues::Float32x4(drawn)) = mesh.attribute(DRAWING)
        else {
            panic!("drawing");
        };
        assert_eq!(drawn.as_slice(), [[1.0, 0.5, 3.0, 0.0]; 4]);
    }

    /// Drawn flat and stretched, a particle that goes is as wide as its size across its way and as
    /// long as its size times the length scale and its speed times the speed scale along it; one that
    /// stands still, or a billboard, is its square turned on its face. In 3D its square is left
    /// unturned for the shader to stretch, and its way given in the world's space.
    #[test]
    fn a_stretched_particle_is_drawn_along_its_way() {
        let emitter = ParticleEmitter {
            render_mode: ParticleRenderMode::Stretched,
            speed_scale: 0.5,
            length_scale: 2.0,
            ..ParticleEmitter::default()
        };
        let going = still(Vec3::new(2.0, 0.0, 0.0));
        let drawn = flat_corners(&going, Vec2::new(2.0, 0.0), &emitter);
        let (low, high) = drawn.iter().fold((Vec2::MAX, Vec2::MIN), |(low, high), corner| {
            (low.min(*corner), high.max(*corner))
        });
        assert!((high - low).abs_diff_eq(Vec2::new(3.0, 1.0), 1e-5), "{low} to {high}");

        let turned = Particle { rotation: Vec3::new(0.0, 0.0, 0.5), ..still(Vec3::ZERO) };
        assert_eq!(
            flat_corners(&turned, Vec2::ZERO, &emitter),
            corners(Vec2::ONE, 0.5),
            "standing still"
        );
        assert_eq!(
            flat_corners(
                &Particle { rotation: Vec3::new(0.0, 0.0, 0.5), ..going },
                Vec2::new(2.0, 0.0),
                &ParticleEmitter::default()
            ),
            corners(Vec2::ONE, 0.5),
            "a billboard"
        );

        let local = ParticleEmitter { simulation_space: ParticleSpace::Local, ..emitter };
        let turning = Affine3A::from_rotation_z(std::f32::consts::FRAC_PI_2);
        let mesh = facing_mesh(
            &[Particle { rotation: Vec3::new(0.0, 0.0, 0.5), ..going }],
            &local,
            &turning,
            Vec3::ZERO,
        );
        let Some(bevy_mesh::VertexAttributeValues::Float32x3(ways)) = mesh.attribute(MOVING) else {
            panic!("ways");
        };
        assert!(
            Vec3::from_array(ways[0]).abs_diff_eq(Vec3::new(0.0, 2.0, 0.0), 1e-5),
            "{:?}",
            ways[0]
        );
        let Some(bevy_mesh::VertexAttributeValues::Float32x2(offsets)) = mesh.attribute(CORNER)
        else {
            panic!("corners");
        };
        assert_eq!(offsets[0], [-0.5, -0.5], "unturned");
    }

    /// A square's corners are half its size each way from its middle, turned with it.
    #[test]
    fn a_squares_corners_are_half_its_size_out_turned_with_it() {
        let [first, second, third, fourth] = corners(Vec2::splat(2.0), 0.0);
        assert_eq!(
            [first, second, third, fourth],
            [
                Vec2::new(-1.0, -1.0),
                Vec2::new(1.0, -1.0),
                Vec2::new(1.0, 1.0),
                Vec2::new(-1.0, 1.0)
            ]
        );

        let turned = corners(Vec2::splat(2.0), std::f32::consts::FRAC_PI_2);
        assert!(turned[0].abs_diff_eq(Vec2::new(1.0, -1.0), 1e-5), "{:?}", turned[0]);
    }

    /// Particles in the emitter's space are drawn where it puts them, from where the mesh stands, and
    /// in the world's where they are; four corners and six indices each.
    #[test]
    fn a_mesh_has_a_square_for_each_particle_where_it_is() {
        let particle = Particle {
            position: Vec3::new(1.0, 0.0, 0.0),
            velocity: Vec3::ZERO,
            age: 0.0,
            lifetime: 1.0,
            size: Vec3::ONE,
            rotation: Vec3::ZERO,
            color: Vec4::ONE,
            gravity: 0.0,
            start_size: Vec3::ONE,
            start_color: Vec4::ONE,
            roll: 0.0,
            moving: Vec3::ZERO,
            id: 0,
        };
        let world_from_local = Affine3A::from_translation(Vec3::new(10.0, 0.0, 0.0));
        let at = Vec3::new(10.0, 0.0, 0.0);
        let local_emitter = ParticleEmitter {
            simulation_space: ParticleSpace::Local,
            ..ParticleEmitter::default()
        };
        let world_emitter = ParticleEmitter {
            simulation_space: ParticleSpace::World,
            ..ParticleEmitter::default()
        };

        let local = facing_mesh(&[particle], &local_emitter, &world_from_local, at);
        let Some(bevy_mesh::VertexAttributeValues::Float32x3(positions)) =
            local.attribute(Mesh::ATTRIBUTE_POSITION)
        else {
            panic!("positions");
        };
        assert_eq!(positions.len(), 4);
        assert_eq!(
            positions[0],
            [1.0, 0.0, 0.0],
            "from where the mesh stands, which is the emitter"
        );
        assert_eq!(local.indices().map(Indices::len), Some(6));

        let world = flat_mesh(&[particle], &world_emitter, &world_from_local, at);
        let Some(bevy_mesh::VertexAttributeValues::Float32x3(flat)) =
            world.attribute(Mesh::ATTRIBUTE_POSITION)
        else {
            panic!("positions");
        };
        assert_eq!(
            flat[0],
            [-9.5, -0.5, 0.0],
            "where it is in the world, from where the mesh stands, a corner"
        );
    }

    /// A square is as wide as its size along X and as tall as along Y, and a stretched one as long
    /// as its height times the length scale and its speed times the speed scale.
    #[test]
    fn a_square_is_as_wide_and_tall_as_its_size() {
        let [low, _, high, _] = corners(Vec2::new(2.0, 4.0), 0.0);
        assert_eq!((low, high), (Vec2::new(-1.0, -2.0), Vec2::new(1.0, 2.0)));

        let emitter = ParticleEmitter {
            render_mode: ParticleRenderMode::Stretched,
            speed_scale: 0.5,
            length_scale: 2.0,
            ..ParticleEmitter::default()
        };
        let tall = Particle { size: Vec3::new(1.0, 2.0, 1.0), ..still(Vec3::new(2.0, 0.0, 0.0)) };
        let drawn = flat_corners(&tall, Vec2::new(2.0, 0.0), &emitter);
        let (low, high) = drawn.iter().fold((Vec2::MAX, Vec2::MIN), |(low, high), corner| {
            (low.min(*corner), high.max(*corner))
        });
        assert!((high - low).abs_diff_eq(Vec2::new(5.0, 1.0), 1e-5), "{low} to {high}");
    }

    /// A particle drawn as a mesh is a copy of it, sized along each axis, turned about Z, then X,
    /// then Y, and placed where it is from where the mesh stands, its normals turned with it, its
    /// UVs in its tile, each copy's triangles its own; turned with the emitter in its space; and
    /// nothing for a mesh with no points.
    #[test]
    fn a_mesh_particle_is_a_copy_of_its_mesh_sized_turned_and_placed() {
        let mut source = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::all());
        let points = vec![[1.0f32, 0.0, 0.0], [0.0, 1.0, 0.0], [0.0, 0.0, 1.0]];
        source.insert_attribute(Mesh::ATTRIBUTE_POSITION, points.clone());
        source.insert_attribute(Mesh::ATTRIBUTE_NORMAL, points);
        source.insert_attribute(Mesh::ATTRIBUTE_UV_0, vec![[0.0f32, 0.0], [1.0, 0.0], [1.0, 1.0]]);
        source.insert_indices(Indices::U32(vec![0, 1, 2]));

        let emitter = ParticleEmitter {
            render_mode: ParticleRenderMode::Mesh,
            texture_sheet: Some(ParticleSheet::default()),
            ..ParticleEmitter::default()
        };
        let quarter = std::f32::consts::FRAC_PI_2;
        let first = Particle {
            position: Vec3::new(1.0, 2.0, 3.0),
            size: Vec3::new(2.0, 3.0, 4.0),
            rotation: Vec3::new(0.0, 0.0, quarter),
            color: Vec4::new(1.0, 0.5, 0.25, 1.0),
            ..still(Vec3::new(0.0, 0.0, 2.0))
        };
        let second = Particle { rotation: Vec3::new(quarter, quarter, 0.0), ..still(Vec3::ZERO) };
        let at = Vec3::new(1.0, 0.0, 0.0);
        let mesh =
            mesh_particles(&[first, second], &emitter, &source, &Affine3A::IDENTITY, at).unwrap();

        let read = |attribute| match mesh.attribute(attribute) {
            Some(bevy_mesh::VertexAttributeValues::Float32x3(values)) => {
                values.iter().map(|value| Vec3::from_array(*value)).collect::<Vec<_>>()
            }
            _ => panic!("{attribute:?}"),
        };
        let near = |got: &[Vec3], want: &[Vec3]| {
            got.len() == want.len()
                && got.iter().zip(want).all(|(got, want)| got.abs_diff_eq(*want, 1e-5))
        };
        let positions = read(Mesh::ATTRIBUTE_POSITION);
        let want = [
            Vec3::new(0.0, 4.0, 3.0),
            Vec3::new(-3.0, 2.0, 3.0),
            Vec3::new(0.0, 2.0, 7.0),
            // About X, then Y: X stays as Y turns it to -Z; Y goes to Z, which Y turns to X.
            Vec3::new(-1.0, 0.0, -1.0),
            Vec3::new(0.0, 0.0, 0.0),
            Vec3::new(-1.0, -1.0, 0.0),
        ];
        assert!(near(&positions, &want), "{positions:?}");
        let normals = read(Mesh::ATTRIBUTE_NORMAL);
        let want = [Vec3::Y, Vec3::NEG_X, Vec3::Z, Vec3::NEG_Z, Vec3::X, Vec3::NEG_Y];
        assert!(near(&normals, &want), "{normals:?}");
        assert_eq!(read(MOVING)[0], Vec3::new(0.0, 0.0, 2.0));

        let Some(bevy_mesh::VertexAttributeValues::Float32x2(uvs)) =
            mesh.attribute(Mesh::ATTRIBUTE_UV_0)
        else {
            panic!("uvs");
        };
        assert_eq!(&uvs[..3], &[[0.0, 0.5], [0.5, 0.5], [0.5, 1.0]], "its tile, the third");
        let Some(bevy_mesh::VertexAttributeValues::Float32x4(colors)) =
            mesh.attribute(Mesh::ATTRIBUTE_COLOR)
        else {
            panic!("colors");
        };
        assert_eq!((colors[2], colors[3]), ([1.0, 0.5, 0.25, 1.0], [1.0; 4]));
        let Some(bevy_mesh::VertexAttributeValues::Float32x4(drawn)) = mesh.attribute(DRAWING)
        else {
            panic!("drawing");
        };
        assert_eq!(drawn[0][0], 4.0, "a mesh, placed where it is");
        let Some(bevy_mesh::VertexAttributeValues::Float32x2(offsets)) = mesh.attribute(CORNER)
        else {
            panic!("corners");
        };
        assert!(offsets.iter().all(|offset| *offset == [0.0, 0.0]));
        let indices: Vec<usize> = mesh.indices().unwrap().iter().collect();
        assert_eq!(indices, [0, 1, 2, 3, 4, 5]);

        let local = ParticleEmitter { simulation_space: ParticleSpace::Local, ..emitter.clone() };
        let turning = Affine3A::from_rotation_z(quarter);
        let mesh =
            mesh_particles(&[still(Vec3::ZERO)], &local, &source, &turning, Vec3::ZERO).unwrap();
        let Some(bevy_mesh::VertexAttributeValues::Float32x3(points)) =
            mesh.attribute(Mesh::ATTRIBUTE_POSITION)
        else {
            panic!("points");
        };
        assert!(Vec3::from_array(points[0]).abs_diff_eq(Vec3::Y, 1e-5), "{:?}", points[0]);

        // A slope stretched along X is less steep in Y: its normal sized back, not as it was.
        let mut sloped = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::all());
        sloped.insert_attribute(Mesh::ATTRIBUTE_POSITION, vec![[0.0f32, 0.0, 0.0]; 3]);
        let slope = std::f32::consts::FRAC_1_SQRT_2;
        sloped.insert_attribute(Mesh::ATTRIBUTE_NORMAL, vec![[slope, slope, 0.0]; 3]);
        let wide = Particle { size: Vec3::new(2.0, 1.0, 1.0), ..still(Vec3::ZERO) };
        let mesh =
            mesh_particles(&[wide], &emitter, &sloped, &Affine3A::IDENTITY, Vec3::ZERO).unwrap();
        let Some(bevy_mesh::VertexAttributeValues::Float32x3(normals)) =
            mesh.attribute(Mesh::ATTRIBUTE_NORMAL)
        else {
            panic!("normals");
        };
        let want = Vec3::new(0.5, 1.0, 0.0).normalize();
        assert!(Vec3::from_array(normals[0]).abs_diff_eq(want, 1e-5), "{:?}", normals[0]);

        let empty = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::all());
        assert!(mesh_particles(&[still(Vec3::ZERO)], &emitter, &empty, &turning, at).is_none());
    }

    /// Each particle mesh is made before Bevy says which meshes changed, so the renderer takes each
    /// one in the frame it is made, and never one it has taken: told of one a frame late, it would be
    /// handed the one it had already taken - its data gone to the render world - as the emitter
    /// stopped making them, at Stop and as Flat was switched, and say "has already been extracted"
    /// (bevy_asset 0.19.1, `src/lib.rs:660-666`; bevy_render 0.20.1, `src/render_asset.rs:346-362`).
    /// The renderer is played here as it takes meshes, from Bevy's own events.
    #[test]
    fn the_renderer_takes_each_particle_mesh_once_as_it_is_made() {
        use bevy_asset::{AssetApp, AssetEvent};
        use bevy_ecs::message::{MessageCursor, Messages};

        let mut world =
            crate::world::AbyssWorld::with(&crate::world::WorldSetup::assets(None)).unwrap();
        {
            let app = world.app_mut().unwrap();
            fn start<A: bevy_asset::Asset>(app: &mut App) {
                if !app.world().contains_resource::<Assets<A>>() {
                    app.init_asset::<A>();
                }
            }
            start::<Mesh>(app);
            start::<Image>(app);
            start::<ParticleMaterial>(app);
            start::<FlatParticleMaterial>(app);
            start::<StandardMaterial>(app);
            start::<StandardParticleMaterial>(app);
            start::<ShaderMaterial>(app);
            drawing(app);
        }
        world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(
            core::time::Duration::from_millis(100),
        ));
        let emitter = world
            .bevy_world_mut()
            .spawn((
                ParticleEmitter::default(),
                Transform::default(),
                GlobalTransform::default(),
                // Shown, as no system here works out what is.
                InheritedVisibility::VISIBLE,
            ))
            .id();

        // The renderer: each mesh an event says was added or changed taken, once, as Bevy takes one
        // kept in the render world alone.
        let mut cursor = MessageCursor::<AssetEvent<Mesh>>::default();
        let (mut taken, mut refused) = (0, 0);
        let mut frame = |world: &mut crate::world::AbyssWorld| {
            let (mut took, mut not) = (0, 0);
            world.update_bevy().unwrap();
            world.tick();
            let bevy = world.bevy_world_mut();
            let mut due = Vec::new();
            for event in cursor.read(bevy.resource::<Messages<AssetEvent<Mesh>>>()) {
                match event {
                    AssetEvent::Added { id } | AssetEvent::Modified { id } => due.push(*id),
                    AssetEvent::Unused { id } => due.retain(|each| each != id),
                    _ => {}
                }
            }
            due.sort();
            due.dedup();
            let mut meshes = bevy.resource_mut::<Assets<Mesh>>();
            for id in due {
                if let Some(mesh) = meshes.get_mut_untracked(id)
                    && mesh.asset_usage == RenderAssetUsages::RENDER_WORLD
                {
                    match mesh.take_gpu_data() {
                        Ok(_) => took += 1,
                        Err(_) => not += 1,
                    }
                }
            }
            (took, not)
        };
        let mut frames = |world: &mut crate::world::AbyssWorld, count: usize| {
            for _ in 0..count {
                let (took, not) = frame(world);
                taken += took;
                refused += not;
            }
            (taken, refused)
        };

        let (taken, _) = frames(&mut world, 10);
        assert!(taken >= 5, "the meshes the particles were drawn as, taken: {taken}");

        // Flat switched while it plays, and stopped, its particles gone.
        world.bevy_world_mut().get_mut::<ParticleEmitter>(emitter).unwrap().flat = true;
        frames(&mut world, 5);
        world
            .bevy_world()
            .resource::<super::super::ParticleRequests>()
            .ask(emitter, super::super::ParticleRequest::Stop { clear: true });
        let (_, refused) = frames(&mut world, 5);
        assert_eq!(refused, 0, "a mesh already taken handed to the renderer again");
    }

    /// A world whose particles are drawn, with none of the renderer: the assets the drawing makes,
    /// and its frames a tenth of a second each.
    fn drawing_world() -> crate::world::AbyssWorld {
        use bevy_asset::AssetApp;

        let mut world =
            crate::world::AbyssWorld::with(&crate::world::WorldSetup::assets(None)).unwrap();
        {
            let app = world.app_mut().unwrap();
            fn start<A: bevy_asset::Asset>(app: &mut App) {
                if !app.world().contains_resource::<Assets<A>>() {
                    app.init_asset::<A>();
                }
            }
            start::<Mesh>(app);
            start::<Image>(app);
            start::<ParticleMaterial>(app);
            start::<FlatParticleMaterial>(app);
            start::<StandardMaterial>(app);
            start::<StandardParticleMaterial>(app);
            start::<ShaderMaterial>(app);
            drawing(app);
        }
        world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(
            core::time::Duration::from_millis(100),
        ));
        world
    }

    /// An emitter with Trails has them drawn on a mesh of their own, beside its particles', with
    /// their own texture - the soft streak, or the particles' where it is the same - and it goes as
    /// the module is taken away.
    #[test]
    fn trails_are_drawn_on_a_mesh_of_their_own_with_their_own_texture() {
        use crate::particles::trails::{ParticleTrails, SAME_AS_PARTICLES, SOFT_STREAK};

        let mut world = drawing_world();
        let emitter = world
            .bevy_world_mut()
            .spawn((
                ParticleEmitter {
                    start_speed: crate::particles::ParticleNumber::Constant(5.0),
                    trails: Some(ParticleTrails {
                        minimum_vertex_distance: 0.1,
                        ..ParticleTrails::default()
                    }),
                    ..ParticleEmitter::default()
                },
                Transform::default(),
                GlobalTransform::default(),
                InheritedVisibility::VISIBLE,
            ))
            .id();
        let frames = |world: &mut crate::world::AbyssWorld, count: usize| {
            for _ in 0..count {
                world.update_bevy().unwrap();
                world.tick();
            }
        };
        let pictures = |world: &mut crate::world::AbyssWorld| {
            let bevy = world.bevy_world_mut();
            let mut drawn: Vec<(String, Handle<ParticleMaterial>)> = bevy
                .query_filtered::<(&bevy_ecs::name::Name, &MeshMaterial3d<ParticleMaterial>), With<ParticleSurface>>()
                .iter(bevy)
                .map(|(name, material)| (name.as_str().to_owned(), material.0.clone()))
                .collect();
            drawn.sort_by(|a, b| a.0.cmp(&b.0));
            let materials = bevy.resource::<Assets<ParticleMaterial>>();
            drawn
                .into_iter()
                .map(|(name, material)| (name, materials.get(&material).unwrap().picture.clone()))
                .collect::<Vec<_>>()
        };

        frames(&mut world, 10);
        assert_eq!(
            pictures(&mut world),
            vec![("Particle Trails".to_owned(), SOFT_STREAK), ("Particles".to_owned(), SOFT_DOT)]
        );

        let bevy = world.bevy_world_mut();
        let mut kinds: Vec<(String, bool)> = bevy
            .query::<(&bevy_ecs::name::Name, &ParticleSurface)>()
            .iter(bevy)
            .map(|(name, surface)| (name.as_str().to_owned(), surface.trails))
            .collect();
        kinds.sort();
        assert_eq!(
            kinds,
            vec![("Particle Trails".to_owned(), true), ("Particles".to_owned(), false)],
            "sorted flat as what each is"
        );

        world.bevy_world_mut().get_mut::<ParticleEmitter>(emitter).unwrap().trail_texture =
            SAME_AS_PARTICLES;
        frames(&mut world, 1);
        assert_eq!(pictures(&mut world)[0], ("Particle Trails".to_owned(), SOFT_DOT));

        world.bevy_world_mut().get_mut::<ParticleEmitter>(emitter).unwrap().trails = None;
        frames(&mut world, 2);
        assert_eq!(pictures(&mut world).len(), 1, "the particles' alone");
    }

    /// A Trail's ribbon is drawn on a mesh of its own once its entity has moved, with its soft streak,
    /// blended as it says; drawn flat, among sprites by its layer and order as a trail is; and it goes
    /// with its Trail.
    #[test]
    fn a_trail_is_drawn_on_a_mesh_of_its_own_as_its_entity_moves() {
        use crate::particles::trails::SOFT_STREAK;
        use crate::trail::Trail;

        let mut world = drawing_world();
        let entity = world
            .bevy_world_mut()
            .spawn((
                Trail { blending: ParticleBlending::Additive, ..Trail::default() },
                Transform::default(),
                GlobalTransform::default(),
                InheritedVisibility::VISIBLE,
            ))
            .id();
        let frames = |world: &mut crate::world::AbyssWorld, count: usize| {
            for _ in 0..count {
                world.update_bevy().unwrap();
                world.tick();
            }
        };
        let surfaces = |world: &mut crate::world::AbyssWorld| {
            let bevy = world.bevy_world_mut();
            bevy.query::<(&bevy_ecs::name::Name, &ParticleSurface)>()
                .iter(bevy)
                .map(|(name, surface)| (name.as_str().to_owned(), surface.trails))
                .collect::<Vec<_>>()
        };

        frames(&mut world, 3);
        assert!(surfaces(&mut world).is_empty(), "nothing left behind a still entity");

        for step in 1..=5 {
            world.bevy_world_mut().get_mut::<Transform>(entity).unwrap().translation.x =
                step as f32;
            frames(&mut world, 1);
        }
        assert_eq!(surfaces(&mut world), vec![("Trail".to_owned(), true)]);
        let bevy = world.bevy_world_mut();
        let material =
            bevy.query::<&MeshMaterial3d<ParticleMaterial>>().single(bevy).unwrap().0.clone();
        let drawn = bevy.resource::<Assets<ParticleMaterial>>().get(&material).unwrap();
        assert_eq!(
            (drawn.picture.clone(), drawn.blending),
            (SOFT_STREAK, blending_for(ParticleBlending::Additive))
        );

        let mut trail = world.bevy_world_mut().get_mut::<Trail>(entity).unwrap();
        trail.flat = true;
        trail.order_in_layer = 3;
        frames(&mut world, 2);
        let bevy = world.bevy_world_mut();
        let sorting =
            bevy.query_filtered::<&SortingOrder, With<ParticleSurface>>().single(bevy).unwrap();
        assert_eq!(sorting.order, 3, "drawn flat among sprites by its order");

        world.bevy_world_mut().entity_mut(entity).remove::<Trail>();
        frames(&mut world, 2);
        assert!(surfaces(&mut world).is_empty(), "gone with its Trail");
    }

    /// A Line is drawn on a mesh of its own, solid white, made as it first is and again only as its
    /// points or its entity change, never while both are still; drawn flat by its order; and it goes
    /// with its Line.
    #[test]
    fn a_line_is_drawn_on_a_mesh_of_its_own_made_again_only_as_it_changes() {
        use crate::line::Line;

        let mut world = drawing_world();
        let entity = world
            .bevy_world_mut()
            .spawn((
                Line::default(),
                Transform::default(),
                GlobalTransform::default(),
                InheritedVisibility::VISIBLE,
            ))
            .id();
        // How many times the frame just run changed the Line's mesh.
        let made = |world: &mut crate::world::AbyssWorld| {
            world.update_bevy().unwrap();
            world.tick();
            let bevy = world.bevy_world_mut();
            let Ok(mesh) = bevy
                .query_filtered::<&Mesh3d, With<ParticleSurface>>()
                .single(bevy)
                .map(|mesh| mesh.0.id())
            else {
                return usize::MAX;
            };
            bevy.resource::<bevy_ecs::message::Messages<bevy_asset::AssetEvent<Mesh>>>()
                .iter_current_update_messages()
                .filter(|event| event.is_modified(mesh))
                .count()
        };

        made(&mut world);
        made(&mut world);
        let bevy = world.bevy_world_mut();
        let (name, material) = bevy
            .query_filtered::<(&bevy_ecs::name::Name, &MeshMaterial3d<ParticleMaterial>), With<ParticleSurface>>()
            .single(bevy)
            .map(|(name, material)| (name.as_str().to_owned(), material.0.clone()))
            .unwrap();
        let picture =
            bevy.resource::<Assets<ParticleMaterial>>().get(&material).unwrap().picture.clone();
        assert_eq!((name.as_str(), picture), ("Line", Handle::default()));
        assert_eq!((made(&mut world), made(&mut world)), (0, 0), "still, never made again");

        world.bevy_world_mut().get_mut::<Line>(entity).unwrap().points.push(Vec3::Y);
        assert!(made(&mut world) >= 1, "its points changed");
        assert_eq!(made(&mut world), 0);
        world.bevy_world_mut().get_mut::<Transform>(entity).unwrap().translation.x = 3.0;
        assert!(made(&mut world) >= 1, "its entity moved");
        assert_eq!(made(&mut world), 0);

        // Hidden, its points changed: made again all the same, as nothing would make it to show.
        world.bevy_world_mut().entity_mut(entity).insert(InheritedVisibility::HIDDEN);
        made(&mut world);
        world.bevy_world_mut().get_mut::<Line>(entity).unwrap().points.push(Vec3::Z);
        assert!(made(&mut world) >= 1, "hidden, its points changed");
        world.bevy_world_mut().entity_mut(entity).insert(InheritedVisibility::VISIBLE);

        // Opaque, drawn solid, the nearest drawn, its own crossings too.
        world.bevy_world_mut().get_mut::<Line>(entity).unwrap().blending = ParticleBlending::Opaque;
        made(&mut world);
        let bevy = world.bevy_world_mut();
        let drawn = bevy.resource::<Assets<ParticleMaterial>>().get(&material).unwrap();
        assert_eq!(drawn.alpha_mode(), AlphaMode::Mask(0.5));

        let mut line = world.bevy_world_mut().get_mut::<Line>(entity).unwrap();
        line.flat = true;
        line.order_in_layer = 4;
        made(&mut world);
        made(&mut world);
        let bevy = world.bevy_world_mut();
        let sorting =
            bevy.query_filtered::<&SortingOrder, With<ParticleSurface>>().single(bevy).unwrap();
        assert_eq!(sorting.order, 4, "drawn flat among sprites by its order");

        world.bevy_world_mut().entity_mut(entity).remove::<Line>();
        made(&mut world);
        let bevy = world.bevy_world_mut();
        assert_eq!(bevy.query::<&ParticleSurface>().iter(bevy).count(), 0, "gone with its Line");
    }
}
