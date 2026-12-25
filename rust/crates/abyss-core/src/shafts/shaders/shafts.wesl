// A camera's light shafts (`crate::shafts`): how brightly the sky shines around the sun, worked out
// over a smaller target from the picture the camera drew; its average along each texel's line
// toward the sun's place on the picture, in three passes; how bright that is over the picture,
// eased over time; and the sun's color times it, as far as it has eased, over the picture.
//
// A camera that is not in HDR maps its materials as each is drawn, so its picture is read as it
// shows, and the shafts' light is mapped as the sky's is (`crate::sky`) and screened over it. One
// in HDR maps after, so its picture is mapped here first, to be read as it will show.

import bevy_render::view::View;
@if(TONEMAP_IN_SHADER || MAP_PICTURE)
import bevy_core_pipeline::tonemapping::tone_mapping;

struct Shafts {
    // Where the sun is on the picture, 0 to 1 across and down from its top left corner.
    sun: vec4<f32>,
    // Toward the sun, in the world.
    toward: vec4<f32>,
    // What the shafts add where every read along their line shines as brightly as white, linear,
    // as the camera's exposure sees it.
    light: vec4<f32>,
    // The shafts' texels across and down, and one over each.
    size: vec4<f32>,
    // How their brightness eases this frame (`crate::shafts::easing`): what is left of what it had
    // eased to after the frames between, what is left of that after this frame, and 1 for a first
    // frame, which takes them as they are.
    easing: vec4<f32>,
}

@group(0) @binding(0) var<uniform> view: View;
@group(0) @binding(1) var<uniform> shafts: Shafts;
@group(0) @binding(3) var clamped: sampler;
@if(DEPTH_MULTISAMPLED)
@group(0) @binding(4) var depth: texture_depth_multisampled_2d;
// One sample's depth is read as a float texture through a nearest sampler, as the clouds read it
// for WebGL2 (`clouds_blend.wesl`).
@if(DEPTH_SINGLE)
@group(0) @binding(4) var depth: texture_2d<f32>;
@if(DEPTH_SINGLE)
@group(0) @binding(5) var nearest: sampler;
// What the pass before worked out: how brightly the sky shines, or its average over part of the
// way toward the sun.
@group(0) @binding(6) var before: texture_2d<f32>;
// The average over the whole way.
@group(0) @binding(7) var averaged: texture_2d<f32>;
// How bright the shafts are over the picture, and what that has eased to: the frame before's as
// this frame's is worked out, this frame's over the picture.
@group(0) @binding(10) var eased: texture_2d<f32>;
// The picture the camera drew, before the effects after its passes: bound apart, as which of its
// two textures holds it is known only as the shafts are drawn.
@group(1) @binding(0) var picture: texture_2d<f32>;

// How many reads each pass toward the sun takes: `crate::shafts::READS`.
const READS: u32 = 16u;
// The share of what is left of the way toward the sun each read of a pass moves on by: each pass
// averages over what `READS` of the pass before's shares cover, so the three together average
// over 98% of the way with no gap between reads. As `crate::shafts::shares` works them out.
const FINE: f32 = 0.0009765625;
const MIDDLE: f32 = 0.0155110955;
const COARSE: f32 = 0.22129452;
// How many reads across and down the shafts' brightness over the picture is measured from:
// `crate::shafts::MEASURED`.
const MEASURED: u32 = 16u;
// How the sky shines toward the sun by how bright it shows: its luminance as it shows, to this
// power, so the white around the sun and the sunlit edges of clouds shine most, a blue sky a fifth
// as much, and the grey middle of a cloud little.
const SHINE: f32 = 2.0;
// How closely what shines gathers around the sun: the cosine of how far from the sun a point looks,
// to this power, half some 23 degrees away, so a bright sky far from the sun casts no shafts.
const FOCUS: f32 = 8.0;
// How much of the sun's light the air sends toward the camera by how far from the sun a pixel
// looks, most toward it: the cosine of that, to this power, half some 33 degrees away, so shafts
// reach across much of the picture.
const SCATTERING: f32 = 4.0;

struct FullScreen {
    @builtin(position) position: vec4<f32>,
}

// One triangle over the whole target: corners at -1 and 3 in x and y.
@vertex
fn vertex(@builtin(vertex_index) index: u32) -> FullScreen {
    let corner = vec2<f32>(f32(index & 1u), f32((index >> 1u) & 1u)) * 4.0 - vec2<f32>(1.0);
    return FullScreen(vec4<f32>(corner, 0.0, 1.0));
}

@if(DEPTH_MULTISAMPLED)
fn depth_at(pixel: vec2<i32>) -> f32 {
    return textureLoad(depth, pixel, 0);
}
@if(DEPTH_SINGLE)
fn depth_at(pixel: vec2<i32>) -> f32 {
    let size = vec2<f32>(textureDimensions(depth));
    return textureSampleLevel(depth, nearest, (vec2<f32>(pixel) + 0.5) / size, 0.0).r;
}

// Which way the point `uv` of the picture looks, in the world: a perspective camera's, as no
// shafts are drawn for an orthographic one.
fn looking(uv: vec2<f32>) -> vec3<f32> {
    let ndc = uv * vec2<f32>(2.0, -2.0) + vec2<f32>(-1.0, 1.0);
    let near = view.view_from_clip * vec4<f32>(ndc, 1.0, 1.0);
    return normalize((view.world_from_view * vec4<f32>(near.xyz / near.w, 0.0)).xyz);
}

// How bright the picture shows at `pixel`, 0 to 1: as drawn, mapped first for a camera in HDR.
fn shown_at(pixel: vec2<i32>) -> f32 {
    var color = textureLoad(picture, pixel, 0).rgb;
    @if(MAP_PICTURE) {
        color = tone_mapping(vec4<f32>(color, 1.0), view.color_grading).rgb;
    }
    return clamp(dot(color, vec3<f32>(0.2126, 0.7152, 0.0722)), 0.0, 1.0);
}

// How brightly the sky shines toward the sun at each texel: over four of the camera's pixels spread
// over it, how bright each shows where it is sky, nothing having been drawn there, and nothing
// where it is not; times how near the sun it looks.
@if(DEPTH_MULTISAMPLED || DEPTH_SINGLE)
@fragment
fn shining(in: FullScreen) -> @location(0) vec4<f32> {
    let uv = in.position.xy * shafts.size.zw;
    let first = view.viewport.xy;
    let last = view.viewport.xy + view.viewport.zw - vec2<f32>(1.0);
    var shine = 0.0;
    for (var i = 0u; i < 4u; i = i + 1u) {
        let spread = vec2<f32>(f32(i & 1u), f32(i >> 1u)) - vec2<f32>(0.5);
        let at = uv + spread * 0.5 * shafts.size.zw;
        let pixel = vec2<i32>(clamp(first + at * view.viewport.zw, first, last));
        // Reversed depth: 0 is nothing at all, as far as the sky.
        if (depth_at(pixel) <= 0.0) {
            shine += pow(shown_at(pixel), SHINE) * 0.25;
        }
    }
    let near_sun = pow(max(dot(looking(uv), shafts.toward.xyz), 0.0), FOCUS);
    return vec4<f32>(shine * near_sun, 0.0, 0.0, 1.0);
}

// The pass before at `at`, and nothing outside the picture, where what shines is not known. Read
// clamped there, the texels at the picture's edge would stand for the whole way out to a sun beyond
// it, so a strip of sky coming into view at that edge would light every shaft at once.
fn before_at(at: vec2<f32>) -> f32 {
    let inside = all(at >= vec2<f32>(0.0)) && all(at <= vec2<f32>(1.0));
    return select(0.0, textureSampleLevel(before, clamped, at, 0.0).r, inside);
}

// The average of the pass before along the line from `uv` toward the sun: `READS` reads, each
// `share` of what is left of the way on from the one before, weighed by how much of the way each
// covers, so every part of it counts alike, the part outside the picture as nothing.
fn toward_sun(uv: vec2<f32>, share: f32) -> f32 {
    let way = shafts.sun.xy - uv;
    var sum = 0.0;
    var weights = 0.0;
    var left = 1.0;
    for (var k = 0u; k < READS; k = k + 1u) {
        sum += before_at(uv + way * (1.0 - left)) * left;
        weights += left;
        left *= 1.0 - share;
    }
    return sum / weights;
}

@fragment
fn fine(in: FullScreen) -> @location(0) vec4<f32> {
    return vec4<f32>(toward_sun(in.position.xy * shafts.size.zw, FINE), 0.0, 0.0, 1.0);
}

@fragment
fn middle(in: FullScreen) -> @location(0) vec4<f32> {
    return vec4<f32>(toward_sun(in.position.xy * shafts.size.zw, MIDDLE), 0.0, 0.0, 1.0);
}

@fragment
fn coarse(in: FullScreen) -> @location(0) vec4<f32> {
    return vec4<f32>(toward_sun(in.position.xy * shafts.size.zw, COARSE), 0.0, 0.0, 1.0);
}

// How bright the shafts are over the whole picture, the average of their average toward the sun at
// `MEASURED` by `MEASURED` places, and what that has eased to: the frame before's, less what it lost
// over the frames they were not drawn in, eased toward it by this frame's share; or it, for a first
// frame.
@fragment
fn ease(in: FullScreen) -> @location(0) vec4<f32> {
    var sum = 0.0;
    for (var y = 0u; y < MEASURED; y = y + 1u) {
        for (var x = 0u; x < MEASURED; x = x + 1u) {
            let at = (vec2<f32>(f32(x), f32(y)) + vec2<f32>(0.5)) / f32(MEASURED);
            sum += textureSampleLevel(averaged, clamped, at, 0.0).r;
        }
    }
    let now = sum / f32(MEASURED * MEASURED);
    let before = textureLoad(eased, vec2<i32>(0), 0).g * shafts.easing.x;
    let to = select(mix(now, before, shafts.easing.y), now, shafts.easing.z > 0.5);
    return vec4<f32>(now, to, 0.0, 1.0);
}

// The sun's color times the average, widened to the camera's size, and times how much of its light
// the air sends toward the camera there: added as light in HDR, mapped and screened over colors
// already mapped, the alpha kept (`crate::shafts::ShaftsKey::Over`).
@fragment
fn over(in: FullScreen) -> @location(0) vec4<f32> {
    let uv = (in.position.xy - view.viewport.xy) / view.viewport.zw;
    let scattered = pow(max(dot(looking(uv), shafts.toward.xyz), 0.0), SCATTERING);
    // As bright as their brightness has eased to, and no brighter than they are: brightening, they
    // are taken in over time; dimming, they show as they are.
    let measured = textureLoad(eased, vec2<i32>(0), 0).rg;
    let taken_in = select(1.0, clamp(measured.g / measured.r, 0.0, 1.0), measured.r > 1e-4);
    let share = textureSampleLevel(averaged, clamped, uv, 0.0).r * scattered * taken_in;
    var light = shafts.light.rgb * share;
    @if(TONEMAP_IN_SHADER) {
        // What the mapping makes of the light, less what it makes of none, so where the shafts add
        // nothing the picture is left as it was.
        let mapped = tone_mapping(vec4<f32>(light, 1.0), view.color_grading).rgb;
        let none = tone_mapping(vec4<f32>(0.0, 0.0, 0.0, 1.0), view.color_grading).rgb;
        light = clamp(mapped - none, vec3<f32>(0.0), vec3<f32>(1.0));
    }
    return vec4<f32>(light, 0.0);
}
