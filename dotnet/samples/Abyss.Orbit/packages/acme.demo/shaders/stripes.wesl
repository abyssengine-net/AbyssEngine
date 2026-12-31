// Acme Demo's shader: lit as Bevy's surfaces are, in bands of two colours that slide along as time
// goes by. A file of a package's, so a material names it acme.demo://shaders/stripes.wesl.
import bevy_pbr::render::{
    forward_io::{VertexOutput, FragmentOutput},
    mesh_view_bindings::{view, globals},
    pbr_functions,
    pbr_types,
};

struct Params {
    @color @default(0.978, 0.881, 0.485, 1) color: vec4<f32>,
    @color @default(0.381, 0.381, 0.461, 1) band_color: vec4<f32>,
    @default(8) bands: f32,
    @default(0.5) speed: f32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

@fragment
fn fragment(in: VertexOutput, @builtin(front_facing) is_front: bool) -> FragmentOutput {
    let along = in.world_position.x + in.world_position.y + globals.time * params.speed;
    let band = step(0.5, fract(along * params.bands * 0.25));

    var surface = pbr_types::pbr_input_new();
    surface.material.base_color = mix(params.color, params.band_color, band);
    surface.material.perceptual_roughness = 0.5;
    surface.frag_coord = in.position;
    surface.world_position = in.world_position;
    surface.world_normal = pbr_functions::prepare_world_normal(in.world_normal, false, is_front);
    surface.N = normalize(surface.world_normal);
    surface.is_orthographic = view.clip_from_view[3].w == 1.0;
    surface.V = pbr_functions::calculate_view(in.world_position, surface.is_orthographic);

    var out: FragmentOutput;
    out.color = pbr_functions::apply_pbr_lighting(surface);
    out.color = pbr_functions::main_pass_post_lighting_processing(surface, out.color);
    return out;
}
