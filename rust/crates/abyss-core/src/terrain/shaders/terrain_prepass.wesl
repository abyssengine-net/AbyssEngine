// A terrain patch in the prepass, the shadow passes and the deferred prepass: its vertex stage, its
// grid point placed on the ground as the main pass places it, so its depth and shadows are of
// what is seen; and the prepass's fragment stage, writing the surface's normal and how far it
// moved, as Bevy's own prepass does (bevy_pbr 0.20.1, `src/prepass/prepass.wesl`).

import bevy_pbr::{
    prepass::io::{VertexOutput, FragmentOutput},
    render::{mesh_functions, view_transformations::position_world_to_clip},
};
import abyss_core::terrain::{placed, up_at_vertex, local_of, surface};

@if(MOTION_VECTOR_PREPASS)
import bevy_pbr::render::pbr_prepass_functions::calculate_motion_vector;

struct Vertex {
    @builtin(instance_index) instance_index: u32,
    // The point of the patch's grid, in its squares: (x, 0, z).
    @location(0) position: vec3<f32>,
};

@vertex
fn vertex(vertex: Vertex) -> VertexOutput {
    let world_from_local = mesh_functions::get_world_from_local(vertex.instance_index);
    let point = placed(vertex.position.xz, mesh_functions::get_tag(vertex.instance_index));
    var out: VertexOutput;
    out.world_position = mesh_functions::mesh_position_local_to_world(
        world_from_local,
        vec4(point.local, 1.0),
    );
    out.position = position_world_to_clip(out.world_position.xyz);
    // A directional light's shadow keeps what is behind its near plane where the GPU cannot, as
    // Bevy's prepass does.
    @if(UNCLIPPED_DEPTH_ORTHO_EMULATION) {
        out.unclipped_depth = out.position.z;
        out.position.z = min(out.position.z, 1.0);
    }
    @if(NORMAL_PREPASS_OR_DEFERRED_PREPASS)
    out.world_normal = mesh_functions::mesh_normal_local_to_world(
        up_at_vertex(point.across),
        vertex.instance_index,
    );
    // The same point, where the terrain was last frame.
    @if(MOTION_VECTOR_PREPASS)
    out.previous_world_position = mesh_functions::mesh_position_local_to_world(
        mesh_functions::get_previous_world_from_local(vertex.instance_index),
        vec4(point.local, 1.0),
    );
    @if(VERTEX_OUTPUT_INSTANCE_INDEX)
    out.instance_index = vertex.instance_index;
    @if(VISIBILITY_RANGE_DITHER)
    out.visibility_range_dither = mesh_functions::get_visibility_range_dither_level(
        vertex.instance_index,
        world_from_local[3],
    );
    return out;
}

@if(PREPASS_FRAGMENT)
@fragment
fn fragment(in: VertexOutput) -> FragmentOutput {
    var out: FragmentOutput;
    // Which way the surface faces as its layers' normal maps bend it, as the main pass lights it.
    @if(NORMAL_PREPASS) {
        let ground = surface(local_of(in.world_position.xyz, in.instance_index));
        let normal = mesh_functions::mesh_normal_local_to_world(ground.normal, in.instance_index);
        out.normal = vec4(normal * 0.5 + vec3(0.5), 1.0);
    }
    @if(MOTION_VECTOR_PREPASS)
    out.motion_vector = calculate_motion_vector(in.world_position, in.previous_world_position);
    @if(UNCLIPPED_DEPTH_ORTHO_EMULATION)
    out.frag_depth = in.unclipped_depth;
    return out;
}
