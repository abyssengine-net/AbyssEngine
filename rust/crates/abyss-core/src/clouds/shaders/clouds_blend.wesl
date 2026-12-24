// The clouds' last pass: what was gathered, widened to the camera's full size and blended over
// what it drew, after its sky and before its water and glass. Each pixel keeps what is behind it
// times the share that still shows, plus the clouds' light. A pixel whose scene stands nearer than
// the clouds there gets none, so an edge drawn over the sky stays sharp.
//
// A camera that is not in HDR maps its materials as each is drawn, so the clouds' color is mapped
// as theirs are (as the sky's is, `crate::sky`), and blended by how much of the pixel they cover.
//
// Where SHADED, the clouds' shadow darkens what is behind them too (`clouds_shading.wesl`), in
// the same pass: a camera of one sample whose clouds cast a shadow.

import abyss_core::clouds::{clouds, view, FullScreen};
import bevy_render::maths::powsafe;
@if(TONEMAP_IN_SHADER)
import bevy_core_pipeline::tonemapping::{tone_mapping, screen_space_dither};
@if(SHADED)
import abyss_core::clouds_shading::kept;

@group(0) @binding(2) var gathered: texture_2d<f32>;
@group(0) @binding(3) var gathered_distance: texture_2d<f32>;
@group(0) @binding(4) var clamped: sampler;
@if(DEPTH_MULTISAMPLED)
@group(0) @binding(7) var depth: texture_depth_multisampled_2d;
// One sample's depth is read as a float texture, through a nearest sampler at the texel's middle,
// for WebGL2: GLSL ES cannot load from a depth texture (naga's back/glsl refuses `textureLoad` on
// one), and a depth texture read with no sampler keeps GL's linear filter (wgpu-hal sets nearest
// only for unfilterable float, uint and sint formats, src/gles/device.rs:927-942), with which it
// is incomplete and reads 0 (GLSL ES 3.0, 3.8.13). Every backend takes a depth texture bound as an
// unfilterable float one.
@if(DEPTH_SINGLE)
@group(0) @binding(7) var depth: texture_2d<f32>;
@if(DEPTH_SINGLE)
@group(0) @binding(8) var nearest: sampler;

@if(DEPTH_MULTISAMPLED)
fn depth_at(texel: vec2<i32>) -> f32 {
    return textureLoad(depth, texel, 0);
}
@if(DEPTH_SINGLE)
fn depth_at(texel: vec2<i32>) -> f32 {
    let size = vec2<f32>(textureDimensions(depth));
    return textureSampleLevel(depth, nearest, (vec2<f32>(texel) + 0.5) / size, 0.0).r;
}

@fragment
fn fragment(in: FullScreen) -> @location(0) vec4<f32> {
    let uv = (in.position.xy - view.viewport.xy) / view.viewport.zw;
    var cloud = textureSampleLevel(gathered, clamped, uv, 0.0);
    // The share of what is behind the clouds that their shadow keeps, their light not shaded.
    var shaded = 1.0;

    @if(DEPTH_MULTISAMPLED || DEPTH_SINGLE) {
        let scene = depth_at(vec2<i32>(in.position.xy));
        // Reversed depth: 0 is nothing at all, as far as the sky.
        if (scene > 0.0) {
            let ndc = vec2<f32>(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0);
            let seen = view.view_from_clip * vec4<f32>(ndc, scene, 1.0);
            let size = clouds.march.zw;
            let texel = vec2<i32>(clamp(uv * size, vec2<f32>(0.0), size - vec2<f32>(1.0)));
            // How far away the clouds are, gathered over the frames as their light is. Where none
            // were found, as on what stands in front of them, whatever was drawn hides them: the
            // light widened from the texels beside would otherwise fringe it.
            let far = textureLoad(gathered_distance, texel, 0);
            let distance = select(clouds.frame.z, far.r / far.b, far.b > 1e-4);
            if (length(seen.xyz / seen.w) < distance) {
                cloud = vec4<f32>(0.0, 0.0, 0.0, 1.0);
            }
        }
        @if(SHADED) {
            shaded = kept(in.position.xy, scene);
        }
    }

    var light = cloud.rgb;
    let through = cloud.a;
    @if(TONEMAP_IN_SHADER) {
        let covered = 1.0 - through;
        if (covered > 1e-4) {
            var color = tone_mapping(vec4<f32>(light / covered, 1.0), view.color_grading);
            @if(DEBAND_DITHER) {
                var rgb = powsafe(color.rgb, 1.0 / 2.2);
                rgb += screen_space_dither(in.position.xy);
                color = vec4<f32>(powsafe(rgb, 2.2), color.a);
            }
            light = color.rgb * covered;
        }
    }
    return vec4<f32>(light, through * shaded);
}
