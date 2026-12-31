// A particle shader: an ember. A hot core in the middle of each particle fades out through the
// particle's own color to nothing at its rim, and flickers as embers do. Give a Particle Emitter the
// material assets/effects/ember.mat (Renderer > Material), and its Start Color and Color over
// Lifetime tint it as they tint the soft dot.
//
// Particles drawn with a material running a shader are blended premultiplied: what this returns is
// its color already multiplied by how opaque it is, and in alpha how much it covers what is behind.
// Return no alpha and the color is added to what is behind instead, glowing where particles overlap.
// So `additive` 1 makes embers that glow, and 0 ones laid over what is behind as smoke is.
//
// Each value starts as its @default says; the material file and the Inspector set them.
import bevy_pbr::render::{
    forward_io::VertexOutput,
    mesh_view_bindings::globals,
};

struct Params {
    @color @default(1, 0.964, 0.881, 1) core_color: vec4<f32>,
    @default(2) intensity: f32,
    @default(0.3) core_size: f32,
    @default(2.5) softness: f32,
    @default(14) flicker_speed: f32,
    @default(1) @range(0.0, 1.0) additive: f32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    // The particle's color: its Start Color times its Color over Lifetime.
    var tint = vec4<f32>(1.0);
    @if(VERTEX_COLORS)
    tint = in.color;

    // How far from the square's middle: 0 there, 1 at the middle of its edges.
    let from_middle = length(in.uv - vec2<f32>(0.5)) * 2.0;
    let halo = pow(clamp(1.0 - from_middle, 0.0, 1.0), params.softness);
    let core = 1.0 - smoothstep(0.0, max(params.core_size, 0.001), from_middle);

    // A flicker in time, out of step from one particle to the next as they are in different places.
    let phase = dot(in.world_position.xyz, vec3<f32>(1.7, 2.3, 1.1));
    let flicker = 0.8 + 0.2 * sin(globals.time * params.flicker_speed + phase);

    let heat = mix(tint.rgb, params.core_color.rgb, core) * params.intensity * flicker;
    let alpha = clamp(halo * tint.a, 0.0, 1.0);
    return vec4<f32>(heat * alpha, alpha * (1.0 - params.additive));
}
