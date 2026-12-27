// What each of the clouds' passes reads: the camera's clouds, which way a pixel looks, and where
// its ray crosses the band of clouds.
//
// The world is a sphere whose middle lies straight below the camera, `band.z` meters under the
// world's zero, so the band keeps its height above the ground under the camera, and curves down
// to meet the horizon far away.

import bevy_render::view::View;

// The lowest the sun may stand, as the sine of its height over the horizon, where the shadow is
// stepped toward it and a surface's ray toward it is followed to the band: the shadow has faded
// out by then (`LOWEST_SHADOW_SUN` in draw.rs).
const LOWEST_SUN: f32 = 0.05;

struct Clouds {
    // The band's bottom and top above the world's zero, the world's radius, and how far away the
    // clouds have thinned out into the sky, in meters.
    band: vec4<f32>,
    // Coverage from 0 to 1, extinction per meter at full density, cloud type from 0 (flat sheets)
    // to 1 (towering heaps), and erosion from 0 to 1.
    shape: vec4<f32>,
    // One over the shape noise's, the detail noise's and the weather's sizes in meters, and 1
    // where a weather texture of the game's own is bound, 0 where the shape noise stands in.
    scale: vec4<f32>,
    // How far the wind has moved each noise, in its own repeats: shape, detail, then weather in xy.
    shape_offset: vec4<f32>,
    detail_offset: vec4<f32>,
    weather_offset: vec4<f32>,
    // Toward the sun in the world, w 1 where there is a sun.
    toward: vec4<f32>,
    // The sun's color times its illuminance, linear; w 1 where its light goes through the air,
    // which leaves each point it lights only some of it (`abyss_core::air`).
    sun: vec4<f32>,
    // The light around the clouds at their tops and at their bases, linear, as the sky is drawn.
    ambient_top: vec4<f32>,
    ambient_bottom: vec4<f32>,
    // The clouds' color, linear, and how strongly their edges glow toward the sun, 0 to 1.
    color: vec4<f32>,
    // Steps along a ray, steps toward the sun, and the texels across and down the clouds are
    // gathered in, of which the march works out one of each block `turn.z` across and down.
    march: vec4<f32>,
    // How far along its first step every pixel's march starts this frame, before its own spread;
    // 1 where last frame's clouds may be gathered; the most a distance may be, in meters, where a
    // pixel sees no cloud; and how far the camera moved since last frame, in march texels as seen
    // from a meter away.
    frame: vec4<f32>,
    // The middle of the ground the clouds' shadow covers, along the world's X and Z, how far it
    // reaches from there each way, in meters, and how dark it is, 0 where none is drawn.
    shadow: vec4<f32>,
    // Steps toward the sun from each texel of the shadow, and its texels across and down.
    shadow_march: vec4<f32>,
    // Which texel of each block the march works out this frame, across and down from the block's
    // corner, and how many texels across and down a block is: 1 where every texel is marched each
    // frame.
    turn: vec4<f32>,
    // What clip space was last frame, where gathering looks for last frame's clouds: through the
    // projection they are drawn with, a perspective one of 90 degrees for an orthographic camera
    // (`looking`).
    previous_clip_from_world: mat4x4<f32>,
}

@group(0) @binding(0) var<uniform> view: View;
@group(0) @binding(1) var<uniform> clouds: Clouds;

struct FullScreen {
    @builtin(position) position: vec4<f32>,
}

// One triangle over the whole target: corners at -1 and 3 in x and y.
@vertex
fn vertex(@builtin(vertex_index) index: u32) -> FullScreen {
    let corner = vec2<f32>(f32(index & 1u), f32((index >> 1u) & 1u)) * 4.0 - vec2<f32>(1.0);
    return FullScreen(vec4<f32>(corner, 0.0, 1.0));
}

// The texel of the gathered clouds the march's texel `marching` works out this frame.
fn marched_texel(marching: vec2<i32>) -> vec2<i32> {
    return marching * i32(clouds.turn.z) + vec2<i32>(clouds.turn.xy);
}

// The march's texel that works out the block the gathered clouds' texel `texel` is in.
fn marching_texel(texel: vec2<i32>) -> vec2<i32> {
    return texel / i32(clouds.turn.z);
}

// Whether the march worked out the gathered clouds' texel `texel` this frame.
fn is_marched(texel: vec2<i32>) -> bool {
    return all(texel % i32(clouds.turn.z) == vec2<i32>(clouds.turn.xy));
}

// Which way the point `uv` of the camera's view looks, in the world: 0 to 1 across and down.
// An orthographic camera looks as a perspective one of 90 degrees would, as its sky does.
fn looking(uv: vec2<f32>) -> vec3<f32> {
    let ndc = uv * vec2<f32>(2.0, -2.0) + vec2<f32>(-1.0, 1.0);
    var seen: vec3<f32>;
    if (view.clip_from_view[3][3] == 1.0) {
        let aspect = view.viewport.z / view.viewport.w;
        seen = vec3<f32>(ndc.x * aspect, ndc.y, -1.0);
    } else {
        let near = view.view_from_clip * vec4<f32>(ndc, 1.0, 1.0);
        seen = near.xyz / near.w;
    }
    return normalize((view.world_from_view * vec4<f32>(seen, 0.0)).xyz);
}

// Where a ray from `y` meters above the world's zero, rising `mu` per meter it goes, crosses the
// sphere `a` meters above it: the two distances, nearer first, or x past y where it misses.
// (R + y)^2 - (R + a)^2 is written as a product and the nearer root as c / q, as both squares are
// about 4e13 and f32 would keep no meters of their difference.
fn crossings(y: f32, mu: f32, a: f32) -> vec2<f32> {
    let radius = clouds.band.z;
    let b = (radius + y) * mu;
    let c = (y - a) * (2.0 * radius + y + a);
    let disc = b * b - c;
    if (disc < 0.0) {
        return vec2<f32>(1.0, -1.0);
    }
    let q = -(b + select(-1.0, 1.0, b >= 0.0) * sqrt(disc));
    if (q == 0.0) {
        return vec2<f32>(0.0, 0.0);
    }
    let first = q;
    let second = c / q;
    return vec2<f32>(min(first, second), max(first, second));
}

// The stretch of a ray from `y` above the world's zero, rising `mu` per meter, inside the band:
// from x to y meters along it, none where x is not less than y. It ends at the ground, and no
// farther than the clouds can be seen.
fn band_along(y: f32, mu: f32) -> vec2<f32> {
    let bottom = clouds.band.x;
    let top = clouds.band.y;
    let lower = crossings(y, mu, bottom);
    let upper = crossings(y, mu, top);
    var enter = 0.0;
    var leave = 0.0;
    if (y < bottom) {
        // Inside both spheres: out through the bottom, then the top.
        enter = lower.y;
        leave = upper.y;
    } else if (y <= top) {
        // Inside the top sphere, outside the bottom one: out through the top, or down into the
        // bottom first where the ray reaches it.
        leave = upper.y;
        if (lower.x <= lower.y && lower.x > 0.0) {
            leave = min(leave, lower.x);
        }
    } else {
        // Above the band: in through the top where the ray reaches it, out through the bottom
        // or the top's far side.
        if (upper.x > upper.y || upper.x <= 0.0) {
            return vec2<f32>(1.0, 0.0);
        }
        enter = upper.x;
        leave = upper.y;
        if (lower.x <= lower.y && lower.x > 0.0) {
            leave = min(leave, lower.x);
        }
    }
    // Under the ground, where the ray goes down into it first.
    if (y > 0.0) {
        let ground = crossings(y, mu, 0.0);
        if (ground.x <= ground.y && ground.x > 0.0) {
            leave = min(leave, ground.x);
        }
    }
    return vec2<f32>(max(enter, 0.0), min(leave, clouds.band.w));
}

// How high above the world's zero a point `t` meters along a ray from `y`, rising `mu` per meter,
// is. Written so f32 keeps its meters: the point's distance from the middle less the radius is
// its rise over the sum of the two.
fn altitude_along(y: f32, mu: f32, t: f32) -> f32 {
    let from_middle = clouds.band.z + y;
    let rise = t * (2.0 * from_middle * mu + t);
    let now = sqrt(from_middle * from_middle + rise);
    return y + rise / (now + from_middle);
}

// How far up the band the point `at` is, 0 at its bottom and 1 at its top, where the band curves
// down with the world away from the camera: lower by the square of the distance over twice the
// radius, as a sphere is near where it touches its tangent.
fn up_band(at: vec3<f32>) -> f32 {
    let away = at.xz - view.world_position.xz;
    let curved = at.y + dot(away, away) / (2.0 * clouds.band.z);
    return (curved - clouds.band.x) / (clouds.band.y - clouds.band.x);
}

// How far along its first step a pixel's march starts, from 0 to 1. Interleaved gradient noise
// (Jimenez, "Next Generation Post Processing in Call of Duty: Advanced Warfare", SIGGRAPH 2014)
// spreads neighbors apart, and all of it moves on by the golden ratio's fraction each frame
// (`frame.x`), so the frames in a row a pixel is gathered from start spread evenly over its step
// and their average settles in a few frames: a number drawn afresh each frame leaves gaps that
// the frames gathered show as flicker.
fn jitter(pixel: vec2<f32>) -> f32 {
    let spread = fract(52.9829189 * fract(dot(pixel, vec2<f32>(0.06711056, 0.00583715))));
    return fract(spread + clouds.frame.x);
}
