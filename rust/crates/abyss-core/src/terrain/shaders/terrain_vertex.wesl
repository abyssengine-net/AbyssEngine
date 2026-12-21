// A terrain patch's vertex stage in the main pass: its grid point placed on the ground, handing
// the fragment stage what a mesh's hands it (`bevy_pbr::forward_io::VertexOutput`).

import bevy_pbr::render::{
    mesh_functions,
    forward_io::VertexOutput,
    view_transformations::position_world_to_clip,
};
import abyss_core::terrain::{placed, up_at_vertex};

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
    out.world_normal = mesh_functions::mesh_normal_local_to_world(
        up_at_vertex(point.across),
        vertex.instance_index,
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
