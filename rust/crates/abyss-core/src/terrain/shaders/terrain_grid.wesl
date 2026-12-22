// The Scene panel's grid on a terrain's ground: a patch's points placed on the ground as its main
// pass places them (`terrain_vertex.wesl`), drawn as nothing but the editor's lines where they
// cross it, as the editor's grid draws them (`crate::scene_grid`). How and why:
// `crate::terrain::grid`.

import bevy_pbr::render::{
    mesh_functions,
    pbr_functions::main_pass_post_lighting_processing,
    pbr_types::pbr_input_new,
    view_transformations::position_world_to_clip,
};
import abyss_core::terrain::placed;

// The editor's grid as a terrain's grid draws it (`GridUniform`).
struct Grid {
    // Its middle, lifted off its plane as its lines are, and how far apart its lines are.
    middle: vec4<f32>,
    // Its lines' gray, how much of it shows of a line and of every tenth, and how far from its
    // middle they reach.
    shade: vec4<f32>,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(10) var<uniform> grid: Grid;

struct Vertex {
    @builtin(instance_index) instance_index: u32,
    // The point of the patch's grid, in its squares: (x, 0, z).
    @location(0) position: vec3<f32>,
};

struct OnGround {
    @builtin(position) position: vec4<f32>,
    @location(0) world: vec3<f32>,
};

@vertex
fn vertex(vertex: Vertex) -> OnGround {
    let world_from_local = mesh_functions::get_world_from_local(vertex.instance_index);
    let point = placed(vertex.position.xz, mesh_functions::get_tag(vertex.instance_index));
    let world = mesh_functions::mesh_position_local_to_world(world_from_local, vec4(point.local, 1.0));
    var out: OnGround;
    out.position = position_world_to_clip(world.xyz);
    out.world = world.xyz;
    return out;
}

// How much of a line `at`, in spacings, is on, along X and along Z at once: whole on one, none a
// pixel or more from it. Lines under a few pixels apart would blur into a gray haze, so they fade
// out first.
fn on_line(at: vec2<f32>) -> f32 {
    let pixel = max(fwidth(at), vec2(1.0e-6));
    let off = abs(fract(at + 0.5) - 0.5) / pixel;
    let each = saturate(1.0 - off) * (1.0 - smoothstep(vec2(0.25), vec2(0.5), pixel));
    return max(each.x, each.y);
}

@fragment
fn fragment(in: OnGround) -> @location(0) vec4<f32> {
    let step = grid.middle.w;
    let faint = on_line(in.world.xz / step) * grid.shade.y;
    let strong = on_line(in.world.xz / (10.0 * step)) * grid.shade.z;
    // Fading out toward the editor's lines' ends, as it fades them.
    let out_of = min(distance(in.world.xz, grid.middle.xz) / grid.shade.w, 1.0);
    let fade = (1.0 - out_of) * (1.0 - out_of);
    // Where the ground lies on the plane, within the editor's lines' lift, they are seen over it.
    let theirs = abs(in.world.y) <= abs(grid.middle.y);
    let alpha = select(max(faint, strong) * fade, 0.0, theirs);

    var pbr_input = pbr_input_new();
    pbr_input.frag_coord = in.position;
    pbr_input.world_position = vec4(in.world, 1.0);
    return main_pass_post_lighting_processing(pbr_input, vec4(vec3(grid.shade.x), alpha));
}
