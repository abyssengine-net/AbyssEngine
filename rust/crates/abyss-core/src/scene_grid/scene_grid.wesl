// The Scene panel's grid: its lines, a `LineList` whose colors fade toward its ends
// (`crate::scene_grid::grid_mesh`), drawn over what is behind them (`grid_lines.wesl`).

import bevy_pbr::render::{mesh_functions, view_transformations::position_world_to_clip};
import abyss_core::grid_lines::line;

struct Vertex {
    @builtin(instance_index) instance_index: u32,
    @location(0) position: vec3<f32>,
    // The lines' gray, in each of red, green and blue, and how much of it shows.
    @location(1) color: vec4<f32>,
};

struct OnLine {
    @builtin(position) position: vec4<f32>,
    @location(0) world: vec3<f32>,
    @location(1) color: vec4<f32>,
};

@vertex
fn vertex(vertex: Vertex) -> OnLine {
    let world_from_local = mesh_functions::get_world_from_local(vertex.instance_index);
    let world = mesh_functions::mesh_position_local_to_world(world_from_local, vec4(vertex.position, 1.0));
    var out: OnLine;
    out.position = position_world_to_clip(world.xyz);
    out.world = world.xyz;
    out.color = vertex.color;
    return out;
}

@fragment
fn fragment(in: OnLine) -> @location(0) vec4<f32> {
    return line(in.position, in.world, in.color.r, in.color.a);
}
