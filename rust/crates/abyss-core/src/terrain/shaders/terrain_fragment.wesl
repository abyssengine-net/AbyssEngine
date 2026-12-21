// A terrain's fragment stage, in the main pass and in the deferred prepass: its layers' surface,
// lit as every other surface is, as Bevy's own fragment stage lights a standard material's
// (bevy_pbr 0.20.1, `src/render/pbr.wesl`), from a surface made here rather than read from one.

import bevy_pbr::{
    render::{
        mesh_functions,
        pbr_fragment::pbr_input_from_vertex_output,
    },
    decal::clustered::apply_decals,
};
import abyss_core::terrain::{local_of, surface};

@if(PREPASS_PIPELINE)
import bevy_pbr::{
    prepass::io::{VertexOutput, FragmentOutput},
    deferred::functions::deferred_output,
};
@else
import bevy_pbr::render::{
    forward_io::{VertexOutput, FragmentOutput},
    pbr_functions::{apply_pbr_lighting, main_pass_post_lighting_processing},
};

@if(SCREEN_SPACE_AMBIENT_OCCLUSION)
import bevy_pbr::{
    render::{
        mesh_view_bindings::{view, screen_space_ambient_occlusion_texture},
        pbr_lighting::perceptualRoughnessToRoughness,
    },
    ssao::utils::ssao_multibounce,
};

@fragment
fn fragment(
    vertex_output: VertexOutput,
    @builtin(front_facing) is_front: bool,
) -> FragmentOutput {
    var in = vertex_output;
    let ground = surface(local_of(in.world_position.xyz, in.instance_index));

    // The ground's own facing, which shadows are biased along, and the layers' bent one, which is
    // lit.
    in.world_normal = mesh_functions::mesh_normal_local_to_world(ground.ground, in.instance_index);
    var pbr_input = pbr_input_from_vertex_output(in, is_front, false);
    pbr_input.N = mesh_functions::mesh_normal_local_to_world(ground.normal, in.instance_index);
    pbr_input.material.base_color = vec4(ground.color, 1.0);
    pbr_input.material.metallic = ground.metallic;
    pbr_input.material.perceptual_roughness = ground.roughness;

    var diffuse_occlusion = vec3(ground.occlusion);
    var specular_occlusion = 1.0;
    // As Bevy's standard material takes screen-space ambient occlusion (bevy_pbr 0.20.1,
    // `src/render/pbr_fragment.wesl:537-546`).
    @if(SCREEN_SPACE_AMBIENT_OCCLUSION) {
        let ssao_at = vec2<i32>(in.position.xy - view.viewport.xy);
        let ssao = textureLoad(screen_space_ambient_occlusion_texture, ssao_at, 0i).r;
        diffuse_occlusion = min(diffuse_occlusion, ssao_multibounce(ssao, ground.color));
        let n_dot_v = max(dot(pbr_input.N, pbr_input.V), 0.0001);
        let roughness = perceptualRoughnessToRoughness(ground.roughness);
        specular_occlusion = saturate(pow(n_dot_v + ssao, exp2(-16.0 * roughness - 1.0)) - 1.0 + ssao);
    }
    pbr_input.diffuse_occlusion = diffuse_occlusion;
    pbr_input.specular_occlusion = specular_occlusion;

    apply_decals(&pbr_input);

    // Deferred, the lighting pass lights what is written; the normal the prepass keeps is the lit
    // one, as the prepass's own fragment stage writes it.
    @if(PREPASS_PIPELINE)
    in.world_normal = pbr_input.N;
    @if(PREPASS_PIPELINE)
    let out = deferred_output(in, pbr_input);
    @if(!PREPASS_PIPELINE)
    var out: FragmentOutput;
    @if(!PREPASS_PIPELINE)
    out.color = main_pass_post_lighting_processing(pbr_input, apply_pbr_lighting(pbr_input));
    return out;
}
