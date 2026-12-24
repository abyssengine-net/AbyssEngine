// The clouds' shade on what the camera drew: each pixel's surface, found by its depth, darkened by
// the clouds between it and the sun, read from their shadow where its ray toward the sun leaves
// the band's bottom. Drawn after the opaque pass, over the whole of its light: it cannot tell the
// sun's from the rest, so a shadow dims a surface's light from the sky and other lights as much.
// What is drawn later, water and glass, gets none, and nor does the sky, where nothing was drawn.

import abyss_core::clouds::{clouds, view, FullScreen};

@group(0) @binding(2) var shadow: texture_2d<f32>;
@group(0) @binding(3) var clamped: sampler;
@if(DEPTH_MULTISAMPLED)
@group(0) @binding(4) var depth: texture_depth_multisampled_2d;
// One sample's depth, read as a float texture through a nearest sampler for WebGL2, as the march
// reads it; see its notes.
@if(DEPTH_SINGLE)
@group(0) @binding(4) var depth: texture_2d<f32>;
@if(DEPTH_SINGLE)
@group(0) @binding(5) var nearest: sampler;

// The lowest the sun may stand, as the sine of its height over the horizon, where a surface's ray
// toward it is followed to the band: as the shadow is stepped (`clouds_shadow.wesl`).
const LOWEST_SUN: f32 = 0.05;

// The share of the sun's light the shadow keeps at `uv`, read through a cubic B-spline over its
// texels, so a shadow's edge curves smoothly where a straight read shows the texels' lines and
// corners: four filtered reads, each weighting two texels across and two down (Sigg and Hadwiger,
// "Fast Third-Order Texture Filtering", GPU Gems 2, 2005).
fn shadow_at(uv: vec2<f32>) -> f32 {
    let size = vec2<f32>(textureDimensions(shadow));
    // Texel i's middle is at i here.
    let at = uv * size - 0.5;
    let base = floor(at);
    let f = at - base;
    let f2 = f * f;
    let f3 = f2 * f;
    let w0 = (1.0 - 3.0 * f + 3.0 * f2 - f3) / 6.0;
    let w1 = (4.0 - 6.0 * f2 + 3.0 * f3) / 6.0;
    let w2 = (1.0 + 3.0 * f + 3.0 * f2 - 3.0 * f3) / 6.0;
    let w3 = f3 / 6.0;
    let first = w0 + w1;
    let second = w2 + w3;
    // Between the first two texels and between the last two, where a filtered read weights them
    // as the spline does.
    let lower = (base - 1.0 + w1 / first + 0.5) / size;
    let upper = (base + 1.0 + w3 / second + 0.5) / size;
    let a = textureSampleLevel(shadow, clamped, lower, 0.0).r;
    let b = textureSampleLevel(shadow, clamped, vec2<f32>(upper.x, lower.y), 0.0).r;
    let c = textureSampleLevel(shadow, clamped, vec2<f32>(lower.x, upper.y), 0.0).r;
    let d = textureSampleLevel(shadow, clamped, upper, 0.0).r;
    return first.y * (first.x * a + second.x * b) + second.y * (first.x * c + second.x * d);
}

// How much of a surface's light is kept at `position` on the target, its depth `scene`: 1 where
// the clouds over it hide none of the sun.
fn kept(position: vec2<f32>, scene: f32) -> f32 {
    // Reversed depth: 0 is nothing at all, the sky.
    if (scene <= 0.0) {
        return 1.0;
    }
    let uv = (position - view.viewport.xy) / view.viewport.zw;
    let ndc = vec2<f32>(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0);
    let world = view.world_from_clip * vec4<f32>(ndc, scene, 1.0);
    let at = world.xyz / world.w;

    let bottom = clouds.band.x;
    let top = clouds.band.y;
    if (at.y >= top) {
        return 1.0;
    }
    let toward = clouds.toward.xyz;
    let leaves = at.xz + toward.xz * ((bottom - at.y) / max(toward.y, LOWEST_SUN));
    let on_shadow = (leaves - clouds.shadow.xy) / (2.0 * clouds.shadow.z) + 0.5;
    let edge = max(abs(on_shadow.x - 0.5), abs(on_shadow.y - 0.5)) * 2.0;
    if (edge >= 1.0) {
        return 1.0;
    }
    // A surface up in the band is shaded only by the cloud above it, taken as its share of the
    // band's thickness: the shadow keeps the whole band's.
    let above = 1.0 - saturate((at.y - bottom) / (top - bottom));
    let through = pow(max(shadow_at(on_shadow), 1e-4), above);
    // Faded out toward the shadow's edges, so it ends where none can see a line.
    let strength = clouds.shadow.w * (1.0 - smoothstep(0.8, 1.0, edge));
    return 1.0 - strength * (1.0 - through);
}

@if(DEPTH_MULTISAMPLED)
struct Shaded {
    @location(0) color: vec4<f32>,
    // Which of the pixel's samples are shaded: those a surface was drawn in, so its samples of the
    // sky keep their light at an edge. A mask needs nothing of the device that shading each
    // sample on its own would (naga's MULTISAMPLED_SHADING, which Vulkan gives only with
    // sampleRateShading).
    @builtin(sample_mask) samples: u32,
}

// The pixel's nearest surface stands for all of its samples that show one: the shadow changes
// little over a pixel.
@if(DEPTH_MULTISAMPLED)
@fragment
fn fragment(in: FullScreen) -> Shaded {
    let texel = vec2<i32>(in.position.xy);
    var drawn = 0u;
    var closest = 0.0;
    for (var index = 0u; index < textureNumSamples(depth); index = index + 1u) {
        let scene = textureLoad(depth, texel, i32(index));
        if (scene > 0.0) {
            drawn = drawn | (1u << index);
            // Reversed depth: nearer is larger.
            closest = max(closest, scene);
        }
    }
    return Shaded(vec4<f32>(vec3<f32>(kept(in.position.xy, closest)), 1.0), drawn);
}

@if(DEPTH_SINGLE)
@fragment
fn fragment(in: FullScreen) -> @location(0) vec4<f32> {
    let size = vec2<f32>(textureDimensions(depth));
    let scene = textureSampleLevel(depth, nearest, in.position.xy / size, 0.0).r;
    return vec4<f32>(vec3<f32>(kept(in.position.xy, scene)), 1.0);
}
