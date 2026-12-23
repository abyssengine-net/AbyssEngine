// The clouds' second pass: each texel blended with what the same clouds looked like over the last
// frames, found where they were by last frame's clip space, so the few steps each frame marches
// add up to many.
//
// What was there is kept as it is where it can be trusted to be the same clouds. Where it cannot -
// the camera moved far enough for them to seem to shift in a way the clip space does not follow,
// or what stands in front of them changed - this frame's texel and its eight neighbors stand in
// for it, averaged: their marches start spread over their steps as the frames' do (`jitter`), so
// their average is about as settled, if a little softer.
//
// What was there is not held within the range this frame's texels span, as temporal
// antialiasing holds its past: each frame's march is noisy, and its texels' range often leaves out
// what they average to - every one of them misses a wisp narrower than a texel in some frames -
// so what was held within it would jump to that frame's noise and flicker, and where the clouds
// changed it would lean to one side of them, leaving the shape of what moved for a few frames.

import abyss_core::clouds::{clouds, view, FullScreen, looking};

@group(0) @binding(2) var marched: texture_2d<f32>;
@group(0) @binding(3) var marched_distance: texture_2d<f32>;
@group(0) @binding(4) var gathered: texture_2d<f32>;
@group(0) @binding(5) var clamped: sampler;
// Last frame's distances: where the clouds were, and how far each ray went.
@group(0) @binding(6) var marched_before: texture_2d<f32>;

// How much of each frame's march goes into what is kept: about the last twelve frames show.
const NEW: f32 = 0.08;

// How much farther or nearer the scene in front of the clouds may come between frames, as a share
// of its distance, before what was gathered behind it is doubted, and by how much more it is
// doubted wholly: a camera walking toward a wall comes a few hundredths nearer, an edge passing
// over the texel takes it from meters to kilometers.
const MOVED_IN_FRONT: f32 = 0.02;
const MOVED_IN_FRONT_WHOLLY: f32 = 0.1;

// Last frame's gathered clouds at `at`, in texels, through a Catmull-Rom spline: as sharp as they
// were, where a bilinear lookup would blur them a little more each frame the camera turns. Five
// bilinear lookups weigh the sixteen texels around `at`, the four corners left out, and the
// spline's overshoot is kept within what the light and the share behind may be.
fn gathered_at(at: vec2<f32>, size: vec2<f32>) -> vec4<f32> {
    let middle = floor(at - 0.5) + 0.5;
    let f = at - middle;
    let w0 = f * (-0.5 + f * (1.0 - 0.5 * f));
    let w1 = 1.0 + f * f * (-2.5 + 1.5 * f);
    let w2 = f * (0.5 + f * (2.0 - 1.5 * f));
    let w3 = f * f * (-0.5 + 0.5 * f);
    let w12 = w1 + w2;
    let inner = (middle + w2 / w12) / size;
    let before = (middle - 1.0) / size;
    let after = (middle + 2.0) / size;
    let sum = textureSampleLevel(gathered, clamped, vec2<f32>(inner.x, before.y), 0.0) * (w12.x * w0.y)
        + textureSampleLevel(gathered, clamped, vec2<f32>(before.x, inner.y), 0.0) * (w0.x * w12.y)
        + textureSampleLevel(gathered, clamped, inner, 0.0) * (w12.x * w12.y)
        + textureSampleLevel(gathered, clamped, vec2<f32>(after.x, inner.y), 0.0) * (w3.x * w12.y)
        + textureSampleLevel(gathered, clamped, vec2<f32>(inner.x, after.y), 0.0) * (w12.x * w3.y);
    let weight = w12.x * w0.y + w0.x * w12.y + w12.x * w12.y + w3.x * w12.y + w12.x * w3.y;
    let spline = sum / weight;
    return vec4<f32>(max(spline.rgb, vec3<f32>(0.0)), saturate(spline.a));
}

@fragment
fn fragment(in: FullScreen) -> @location(0) vec4<f32> {
    let texel = vec2<i32>(in.position.xy);
    let now = textureLoad(marched, texel, 0);
    if (clouds.frame.y < 0.5) {
        return now;
    }

    let size = clouds.march.zw;
    let uv = in.position.xy / size;
    let ray = looking(uv);
    let marched_now = textureLoad(marched_distance, texel, 0);
    let distance = marched_now.r;
    let seen = clouds.previous_clip_from_world * vec4<f32>(view.world_position + ray * distance, 1.0);
    if (seen.w <= 0.0) {
        return now;
    }
    let was = seen.xy / seen.w * vec2<f32>(0.5, -0.5) + vec2<f32>(0.5);
    if (any(was < vec2<f32>(0.0)) || any(was > vec2<f32>(1.0))) {
        return now;
    }

    let last = vec2<i32>(size) - vec2<i32>(1);

    // How many texels the clouds may seem to have shifted since last frame that the clip space
    // does not follow: it looks for them at their weighted distance, which misses a part of them
    // up to half as far away by no more than a point that far shifts as the camera moves.
    let shifted = clouds.frame.w / max(distance, 1.0);
    // How much nearer or farther the ray stopped than last frame's at the same place.
    let went = marched_now.g;
    let before = clamp(vec2<i32>(was * size), vec2<i32>(0), last);
    let went_before = textureLoad(marched_before, before, 0).g;
    let changed = abs(went - went_before) / max(max(went, went_before), 1.0);
    let in_front = (changed - MOVED_IN_FRONT) / (MOVED_IN_FRONT_WHOLLY - MOVED_IN_FRONT);
    let doubted = saturate(max(shifted, in_front));

    var past = gathered_at(was * size, size);
    if (doubted > 0.0) {
        var around = vec4<f32>(0.0);
        for (var dy = -1; dy <= 1; dy = dy + 1) {
            for (var dx = -1; dx <= 1; dx = dx + 1) {
                around += textureLoad(marched, clamp(texel + vec2<i32>(dx, dy), vec2<i32>(0), last), 0);
            }
        }
        past = mix(past, around / 9.0, doubted);
    }
    return mix(past, now, NEW);
}
