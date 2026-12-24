// Where a ray of the clouds stops: out of the band, or at the farthest of what the camera drew
// over the pixels its texel covers. The march stops its rays there, and the gather works out
// where the rays the march left for other frames would have, to see what stands in front of the
// clouds change (`turn` in `clouds.wesl`).

import abyss_core::clouds::{clouds, view, band_along};

@if(DEPTH_MULTISAMPLED)
@group(0) @binding(6) var depth: texture_depth_multisampled_2d;
// One sample's depth is read as a float texture, through a nearest sampler at the texel's middle,
// for WebGL2: GLSL ES cannot load from a depth texture (naga's back/glsl refuses `textureLoad` on
// one), and a depth texture read with no sampler keeps GL's linear filter (wgpu-hal sets nearest
// only for unfilterable float, uint and sint formats, src/gles/device.rs:927-942), with which it
// is incomplete and reads 0 (GLSL ES 3.0, 3.8.13). Every backend takes a depth texture bound as an
// unfilterable float one.
@if(DEPTH_SINGLE)
@group(0) @binding(6) var depth: texture_2d<f32>;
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

// The stretch of the ray `ray`, through the point `uv` of the view, inside the band: from x to y
// meters along it. It ends at the farthest of the scene the camera drew over the pixels the
// gathered clouds' texel at `uv` covers, so clouds behind an edge are marched, and the blend keeps
// them off what stands in front of them.
fn span_of(uv: vec2<f32>, ray: vec3<f32>) -> vec2<f32> {
    var span = band_along(view.world_position.y, ray.y);
    @if(DEPTH_MULTISAMPLED || DEPTH_SINGLE) {
        let size = clouds.march.zw;
        let full = view.viewport.zw;
        let first = vec2<i32>(view.viewport.xy + floor(uv * full - 0.5 * full / size));
        let across = max(vec2<i32>(ceil(full / size)), vec2<i32>(1));
        var farthest = 1.0;
        for (var dy = 0; dy < across.y; dy = dy + 1) {
            for (var dx = 0; dx < across.x; dx = dx + 1) {
                let texel = clamp(first + vec2<i32>(dx, dy), vec2<i32>(view.viewport.xy),
                    vec2<i32>(view.viewport.xy + full) - vec2<i32>(1));
                farthest = min(farthest, depth_at(texel));
            }
        }
        // Reversed depth: 0 is nothing at all, as far as the sky.
        if (farthest > 0.0) {
            let ndc = vec2<f32>(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0);
            let seen = view.view_from_clip * vec4<f32>(ndc, farthest, 1.0);
            span.y = min(span.y, length(seen.xyz / seen.w));
        }
    }
    return span;
}
