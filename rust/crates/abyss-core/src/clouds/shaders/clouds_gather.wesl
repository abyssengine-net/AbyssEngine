// The clouds' second pass: each texel blended with what the same clouds looked like over the last
// frames, found where they were by last frame's clip space, so the few steps each frame marches
// add up to many. How far away they are is kept with them, gathered as their light is, which the
// blend keeps them off what stands in front by: each frame's distance alone flips, where a faint
// edge hides a little in some frames and nothing in others, between the edge and the farthest a
// distance may be, and the clouds over something between the two with it.
//
// What was there is kept as it is where it can be trusted to be the same clouds. Where it cannot -
// the camera moved far enough for them to seem to shift in a way the clip space does not follow,
// or what stands in front of them changed - the nine texels marched this frame around it stand in
// for it, averaged: their marches start spread over their steps as the frames' do (`jitter`), so
// their average is about as settled, if a little softer.
//
// Where the march works out a block of texels in turn (`turn` in `clouds.wesl`), a texel it left
// for another frame keeps what was there, and works out how far its ray would have gone, so that
// what stands in front changing is seen there as soon as where it marched.
//
// What was there is not held within the range this frame's texels span, as temporal
// antialiasing holds its past: each frame's march is noisy, and its texels' range often leaves out
// what they average to - every one of them misses a wisp narrower than a texel in some frames -
// so what was held within it would jump to that frame's noise and flicker, and where the clouds
// changed it would lean to one side of them, leaving the shape of what moved for a few frames.

import abyss_core::clouds::{clouds, view, FullScreen, looking, marching_texel, is_marched};
import abyss_core::clouds_scene::span_of;

@group(0) @binding(2) var marched: texture_2d<f32>;
@group(0) @binding(3) var marched_distance: texture_2d<f32>;
@group(0) @binding(4) var gathered: texture_2d<f32>;
@group(0) @binding(5) var clamped: sampler;
// Last frame's distances: how far away what was gathered was, as `Gathered` writes it, and how far
// each ray went.
@group(0) @binding(7) var gathered_distance: texture_2d<f32>;

// How much of each frame's march goes into what is kept: about the last twelve frames show.
const NEW: f32 = 0.08;

// How much farther or nearer the scene in front of the clouds may come between frames, as a share
// of its distance, before what was gathered behind it is doubted, and by how much more it is
// doubted wholly: a camera walking toward a wall comes a few hundredths nearer, an edge passing
// over the texel takes it from meters to kilometers.
const MOVED_IN_FRONT: f32 = 0.02;
const MOVED_IN_FRONT_WHOLLY: f32 = 0.1;

struct Gathered {
    // The clouds' light and the share of what is behind them that still shows, as marched.
    @location(0) color: vec4<f32>,
    // How far away they are times the share of what is behind that they hide, in meters; how far
    // the ray went; and that share: the blend divides the first by the last.
    @location(1) distance: vec4<f32>,
}

// What was found of a texel: its light, and how far away its clouds are times the share they
// hide, with that share, which add up over frames and neighbors as the light does.
struct Found {
    light: vec4<f32>,
    far: vec2<f32>,
}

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

// What the march's texel `marching` found this frame.
fn marched_at(marching: vec2<i32>) -> Found {
    let light = textureLoad(marched, marching, 0);
    let hides = 1.0 - light.a;
    return Found(light, vec2<f32>(textureLoad(marched_distance, marching, 0).r * hides, hides));
}

// The texels marched this frame around the march's texel `marching`, averaged.
fn marched_around(marching: vec2<i32>) -> Found {
    let last = vec2<i32>(textureDimensions(marched)) - vec2<i32>(1);
    var light = vec4<f32>(0.0);
    var far = vec2<f32>(0.0);
    for (var dy = -1; dy <= 1; dy = dy + 1) {
        for (var dx = -1; dx <= 1; dx = dx + 1) {
            let each = marched_at(clamp(marching + vec2<i32>(dx, dy), vec2<i32>(0), last));
            light += each.light;
            far += each.far;
        }
    }
    return Found(light / 9.0, far / 9.0);
}

// What this frame found of a texel with nothing gathered before it: its march, or where the march
// works out a block in turn, the texels it marched around it, for every texel of the block alike.
// There one texel's own march among three neighbors' averages stands out of them, noisier, as a
// grid of dots over clouds coming into view, which the gather takes a dozen frames to soften.
fn found(marching: vec2<i32>, own: bool) -> Found {
    if (own && clouds.turn.z < 1.5) {
        return marched_at(marching);
    }
    return marched_around(marching);
}

// What the gather writes of `what`, with how far this frame's ray went.
fn gathered_of(what: Found, went: f32) -> Gathered {
    return Gathered(what.light, vec4<f32>(what.far.x, went, what.far.y, 0.0));
}

// `kept` moved toward `other` by `share`, its light and its distance alike.
fn toward(kept: Found, other: Found, share: f32) -> Found {
    return Found(mix(kept.light, other.light, share), mix(kept.far, other.far, share));
}

@fragment
fn fragment(in: FullScreen) -> Gathered {
    let texel = vec2<i32>(in.position.xy);
    let marching = marching_texel(texel);
    let own = is_marched(texel);
    let size = clouds.march.zw;
    let uv = in.position.xy / size;
    let ray = looking(uv);
    // How far away the clouds are, as the march found them in the texel's block, and how far the
    // texel's own ray went.
    let marched_now = textureLoad(marched_distance, marching, 0);
    let distance = marched_now.r;
    var went = marched_now.g;
    if (!own) {
        went = span_of(uv, ray).y;
    }
    if (clouds.frame.y < 0.5) {
        return gathered_of(found(marching, own), went);
    }

    let seen = clouds.previous_clip_from_world * vec4<f32>(view.world_position + ray * distance, 1.0);
    if (seen.w <= 0.0) {
        return gathered_of(found(marching, own), went);
    }
    let was = seen.xy / seen.w * vec2<f32>(0.5, -0.5) + vec2<f32>(0.5);
    if (any(was < vec2<f32>(0.0)) || any(was > vec2<f32>(1.0))) {
        return gathered_of(found(marching, own), went);
    }

    let last = vec2<i32>(size) - vec2<i32>(1);

    // How many texels the clouds may seem to have shifted since last frame that the clip space
    // does not follow: it looks for them at their weighted distance, which misses a part of them
    // up to half as far away by no more than a point that far shifts as the camera moves.
    let shifted = clouds.frame.w / max(distance, 1.0);
    // How much nearer or farther the ray stopped than last frame's at the same place.
    let was_texel = clamp(vec2<i32>(was * size), vec2<i32>(0), last);
    let before = textureLoad(gathered_distance, was_texel, 0);
    let changed = abs(went - before.g) / max(max(went, before.g), 1.0);
    let in_front = (changed - MOVED_IN_FRONT) / (MOVED_IN_FRONT_WHOLLY - MOVED_IN_FRONT);
    let doubted = saturate(max(shifted, in_front));

    var past = Found(gathered_at(was * size, size), before.rb);
    if (doubted > 0.0) {
        past = toward(past, marched_around(marching), doubted);
    }
    if (own) {
        past = toward(past, marched_at(marching), NEW);
    }
    return gathered_of(past, went);
}
