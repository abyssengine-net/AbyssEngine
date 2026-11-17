// The interface's box shadows, as Bevy draws them: bevy_ui_render 0.20.1's `src/box_shadow.wesl`
// (MIT OR Apache-2.0), put in place of Bevy's embedded one by `crate::ui::shaders`, with the
// engine's changes marked ENGINE. Bevy works out each pixel of a shadow as a sum of SAMPLES rows of
// the box, each an error function, an exponential and a square root; two kinds of shadow have a
// form with none of that sum:
//
// - A hard one, of no blur, is the rounded box itself.
// - A soft one whose corners are within three quarters of its blur is the blurred box with sharp
//   corners, which has a closed form: its rounding is lost in the blur. An elliptical corner lies
//   within the circle of its longer radius, so its longer radius is what is measured.
//
// Others are drawn as Bevy draws them. On a phone's GPU a large card's soft shadow took twice what
// the closed form takes, the same to an 8-bit step.

import bevy_render::view::View;
import bevy_render::globals::Globals;
import package::ui::{
    sd_rounded_box,
    select_corner_radius
};

const PI: f32 = 3.14159265358979323846;
const SAMPLES: u32 = constants::SHADOW_SAMPLES;

@group(0) @binding(0) var<uniform> view: View;

struct BoxShadowVertexOutput {
    @builtin(position) position: vec4<f32>,
    @location(0) point: vec2<f32>,
    @location(1) color: vec4<f32>,
    @location(2) @interpolate(flat) size: vec2<f32>,
    @location(3) @interpolate(flat) radius_x: vec4<f32>,
    @location(4) @interpolate(flat) radius_y: vec4<f32>,
    @location(5) @interpolate(flat) blur: f32,
}

fn gaussian(x: f32, sigma: f32) -> f32 {
    return exp(-(x * x) / (2. * sigma * sigma)) / (sqrt(2. * PI) * sigma);
}

/// Approximates the Gauss error function: https://en.wikipedia.org/wiki/Error_function
fn erf(p: vec2<f32>) -> vec2<f32> {
    let s = sign(p);
    let a = abs(p);
    // fourth degree polynomial approximation for erf
    var result = 1.0 + (0.278393 + (0.230389 + 0.078108 * (a * a)) * a) * a;
    result = result * result;
    return s - s / (result * result);
}

fn horizontalRoundedBoxShadow(x: f32, y: f32, blur: f32, radius: vec2<f32>, half_size: vec2<f32>) -> f32 {
    var c = half_size.x;
    if 0.0 < min(radius.x, radius.y) {
        let d = min(half_size.y - radius.y - abs(y), 0.);
        c = half_size.x - radius.x + radius.x * sqrt(max(0., 1. - d * d / (radius.y * radius.y)));
    }
    let integral = 0.5 + 0.5 * erf((x + vec2(-c, c)) * (sqrt(0.5) / blur));
    return integral.y - integral.x;
}

fn roundedBoxShadow(
    lower: vec2<f32>,
    upper: vec2<f32>,
    point: vec2<f32>,
    blur: f32,
    corners_x: vec4<f32>,
    corners_y: vec4<f32>,
) -> f32 {
    let center = (lower + upper) * 0.5;
    let half_size = (upper - lower) * 0.5;
    let p = point - center;
    let low = p.y - half_size.y;
    let high = p.y + half_size.y;
    let start = clamp(-3. * blur, low, high);
    let end = clamp(3. * blur, low, high);
    let step = (end - start) / f32(SAMPLES);
    var y = start + step * 0.5;
    var value: f32 = 0.0;
    for (var i: u32 = 0; i < SAMPLES; i++) {
        let corner = select_corner_radius(p, corners_x, corners_y);
        value += horizontalRoundedBoxShadow(p.x, p.y - y, blur, corner, half_size) * gaussian(y, blur) * step;
        y += step;
    }
    return value;
}

// ENGINE: the error function of four values at once, approximated as erf is above.
fn erf4(p: vec4<f32>) -> vec4<f32> {
    let s = sign(p);
    let a = abs(p);
    var result = 1.0 + (0.278393 + (0.230389 + 0.078108 * (a * a)) * a) * a;
    result = result * result;
    return s - s / (result * result);
}

// ENGINE: a box with sharp corners blurred by a Gaussian of deviation `blur`: its blurred edges
// across and down multiplied, which is exact for such a box.
fn sharpBoxShadow(lower: vec2<f32>, upper: vec2<f32>, point: vec2<f32>, blur: f32) -> f32 {
    let integral = 0.5 + 0.5 * erf4(vec4(point - lower, point - upper) * (sqrt(0.5) / blur));
    return (integral.x - integral.z) * (integral.y - integral.w);
}

@vertex
fn vertex(
    @location(0) vertex_position: vec3<f32>,
    @location(1) uv: vec2<f32>,
    @location(2) vertex_color: vec4<f32>,
    @location(3) size: vec2<f32>,
    @location(4) radius_x: vec4<f32>,
    @location(5) radius_y: vec4<f32>,
    @location(6) blur: f32,
    @location(7) bounds: vec2<f32>,
) -> BoxShadowVertexOutput {
    var out: BoxShadowVertexOutput;
    out.position = view.clip_from_world * vec4(vertex_position, 1.0);
    out.point = (uv.xy - 0.5) * bounds;
    out.color = vertex_color;
    out.size = size;
    out.radius_x = radius_x;
    out.radius_y = radius_y;
    out.blur = blur;
    return out;
}

@fragment
fn fragment(
    in: BoxShadowVertexOutput,
) -> @location(0) vec4<f32> {
    // ENGINE: a hard shadow is the rounded box itself, its edge smoothed over a pixel; a soft one
    // whose corners are within three quarters of its blur is the blurred box's closed form, a
    // corner's rounding being lost in the blur (at a corner, within 2% of the shadow's strength);
    // others as Bevy draws them, each pixel the sum of SAMPLES rows.
    let blur = max(in.blur, 0.01);
    let longest = max(in.radius_x, in.radius_y);
    let corner = max(max(longest.x, longest.y), max(longest.z, longest.w));
    var g: f32;
    if blur < 0.5 {
        g = in.color.a * saturate(0.5 - sd_rounded_box(in.point, in.size, in.radius_x, in.radius_y));
    } else if corner <= 0.75 * blur {
        g = in.color.a * sharpBoxShadow(-0.5 * in.size, 0.5 * in.size, in.point, blur);
    } else {
        g = in.color.a * roundedBoxShadow(-0.5 * in.size, 0.5 * in.size, in.point, blur, in.radius_x, in.radius_y);
    }
    return vec4(in.color.rgb, g);
}
