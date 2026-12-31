// The sample's own shader: lit by the scene's lights as Bevy's surfaces are, with a rim of light
// round its edges that pulses. Pyramid 3 runs it while the game plays (see scripts/Glow.cs); save
// this file with the editor open and it draws with what the file says at once.
//
// What a material running it holds is the struct at binding 0. A script sets each value by the
// key the build writes for it from here, Shaders.Glow.Speed, and each starts as its @default says.
import bevy_pbr::render::{
    forward_io::{VertexOutput, FragmentOutput},
    mesh_view_bindings::{view, globals},
    pbr_functions,
    pbr_types,
};

struct Params {
    @color @default(0.537, 0.701, 0.955, 1) color: vec4<f32>,
    @color @default(1, 0.767, 0.424, 1) glow_color: vec4<f32>,
    @default(2) speed: f32,
    @default(0.4) @range(0.0, 1.0) roughness: f32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

@fragment
fn fragment(in: VertexOutput, @builtin(front_facing) is_front: bool) -> FragmentOutput {
    var surface = pbr_types::pbr_input_new();
    surface.material.base_color = params.color;
    surface.material.perceptual_roughness = params.roughness;
    surface.frag_coord = in.position;
    surface.world_position = in.world_position;
    surface.world_normal = pbr_functions::prepare_world_normal(in.world_normal, false, is_front);
    surface.N = normalize(surface.world_normal);
    surface.is_orthographic = view.clip_from_view[3].w == 1.0;
    surface.V = pbr_functions::calculate_view(in.world_position, surface.is_orthographic);

    var out: FragmentOutput;
    out.color = pbr_functions::apply_pbr_lighting(surface);

    // Brightest where the surface turns away from the camera, and pulsing as time goes by.
    let rim = pow(1.0 - max(dot(surface.N, surface.V), 0.0), 3.0);
    let pulse = 0.5 + 0.5 * sin(globals.time * params.speed);
    out.color = vec4<f32>(out.color.rgb + params.glow_color.rgb * rim * pulse * 3.0, out.color.a);

    out.color = pbr_functions::main_pass_post_lighting_processing(surface, out.color);
    return out;
}
