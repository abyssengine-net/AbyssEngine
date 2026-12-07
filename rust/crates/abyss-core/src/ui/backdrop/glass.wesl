// A UI element's backdrop filter, drawn under its background from the chain its camera's picture
// was halved into: `crate::ui::backdrop::draw`. Blurred by reading the chain between the two
// pictures its blur falls between, each read through a cubic B-spline so a small picture shows no
// squares when it is drawn large; then made more or less colorful and bright; and, for liquid
// glass, bent at its rim as a rounded slab of glass bends what is under it, and lit.

import bevy_render::view::View;
import bevy_ui_render::ui::sd_rounded_box;

@group(0) @binding(0) var<uniform> view: View;

// The chain: the camera's picture, then each half the size of the one before. Where the camera's
// chain is shorter, its last ones are its first again, never read.
@group(1) @binding(0) var level_0: texture_2d<f32>;
@group(1) @binding(1) var level_1: texture_2d<f32>;
@group(1) @binding(2) var level_2: texture_2d<f32>;
@group(1) @binding(3) var level_3: texture_2d<f32>;
@group(1) @binding(4) var level_4: texture_2d<f32>;
@group(1) @binding(5) var level_5: texture_2d<f32>;
@group(1) @binding(6) var level_6: texture_2d<f32>;
@group(1) @binding(7) var level_7: texture_2d<f32>;
@group(1) @binding(8) var chain_sampler: sampler;

struct Glass {
    @builtin(position) position: vec4<f32>,
    // Where the pixel is on the element, from its middle, in the screen's pixels.
    @location(0) point: vec2<f32>,
    @location(1) @interpolate(flat) size: vec2<f32>,
    @location(2) @interpolate(flat) radius_x: vec4<f32>,
    @location(3) @interpolate(flat) radius_y: vec4<f32>,
    // Which picture of the chain its blur reads, between two; how colorful; how bright; how wide
    // its rim is, in the screen's pixels.
    @location(4) @interpolate(flat) look: vec4<f32>,
    // Where the element's own x and y axes point on the screen.
    @location(5) @interpolate(flat) axes: vec4<f32>,
    // How see-through it is drawn, as its opacity fades it; the last picture its chain has.
    @location(6) @interpolate(flat) extra: vec2<f32>,
}

@vertex
fn glass_vertex(
    @location(0) position: vec3<f32>,
    @location(1) uv: vec2<f32>,
    @location(2) size: vec2<f32>,
    @location(3) radius_x: vec4<f32>,
    @location(4) radius_y: vec4<f32>,
    @location(5) look: vec4<f32>,
    @location(6) axes: vec4<f32>,
    @location(7) extra: vec2<f32>,
) -> Glass {
    var out: Glass;
    out.position = view.clip_from_world * vec4<f32>(position, 1.0);
    out.point = (uv - 0.5) * size;
    out.size = size;
    out.radius_x = radius_x;
    out.radius_y = radius_y;
    out.look = look;
    out.axes = axes;
    out.extra = extra;
    return out;
}

// One picture of the chain, read where `uv` is.
fn read(level: u32, uv: vec2<f32>) -> vec3<f32> {
    switch level {
        case 0u: { return textureSampleLevel(level_0, chain_sampler, uv, 0.0).rgb; }
        case 1u: { return textureSampleLevel(level_1, chain_sampler, uv, 0.0).rgb; }
        case 2u: { return textureSampleLevel(level_2, chain_sampler, uv, 0.0).rgb; }
        case 3u: { return textureSampleLevel(level_3, chain_sampler, uv, 0.0).rgb; }
        case 4u: { return textureSampleLevel(level_4, chain_sampler, uv, 0.0).rgb; }
        case 5u: { return textureSampleLevel(level_5, chain_sampler, uv, 0.0).rgb; }
        case 6u: { return textureSampleLevel(level_6, chain_sampler, uv, 0.0).rgb; }
        default: { return textureSampleLevel(level_7, chain_sampler, uv, 0.0).rgb; }
    }
}

// How big one picture of the chain is, in its pixels.
fn size_of(level: u32) -> vec2<f32> {
    switch level {
        case 0u: { return vec2<f32>(textureDimensions(level_0)); }
        case 1u: { return vec2<f32>(textureDimensions(level_1)); }
        case 2u: { return vec2<f32>(textureDimensions(level_2)); }
        case 3u: { return vec2<f32>(textureDimensions(level_3)); }
        case 4u: { return vec2<f32>(textureDimensions(level_4)); }
        case 5u: { return vec2<f32>(textureDimensions(level_5)); }
        case 6u: { return vec2<f32>(textureDimensions(level_6)); }
        default: { return vec2<f32>(textureDimensions(level_7)); }
    }
}

// A cubic B-spline's four weights, times six, for a point `f` past the pixel before it.
fn spline(f: f32) -> vec4<f32> {
    let n = vec4<f32>(1.0, 2.0, 3.0, 4.0) - f;
    let s = n * n * n;
    let x = s.x;
    let y = s.y - 4.0 * s.x;
    let z = s.z - 4.0 * s.y + 6.0 * s.x;
    return vec4<f32>(x, y, z, 6.0 - x - y - z) / 6.0;
}

// One picture of the chain read through a cubic B-spline, as four of the sampler's own blends: a
// small picture drawn large comes out smooth, not in squares. The camera's own picture is read as
// it is.
fn smoothed(level: u32, uv: vec2<f32>) -> vec3<f32> {
    if level == 0u {
        return read(0u, uv);
    }
    let size = size_of(level);
    let texel = uv * size - 0.5;
    let f = fract(texel);
    let corner = texel - f;
    let wx = spline(f.x);
    let wy = spline(f.y);
    let c = corner.xxyy + vec4<f32>(-0.5, 1.5, -0.5, 1.5);
    let s = vec4<f32>(wx.xz + wx.yw, wy.xz + wy.yw);
    let at = (c + vec4<f32>(wx.yw, wy.yw) / s) / size.xxyy;
    let sx = s.x / (s.x + s.y);
    let sy = s.z / (s.z + s.w);
    let low = mix(read(level, at.yz), read(level, at.xz), sx);
    let high = mix(read(level, at.yw), read(level, at.xw), sx);
    return mix(high, low, sy);
}

// What is behind the screen's pixel `at`, blurred as far as `blur` says: between the two pictures
// of the chain it falls between.
fn behind(at: vec2<f32>, blur: f32, last: f32) -> vec3<f32> {
    let uv = at / size_of(0u);
    let level = clamp(blur, 0.0, last);
    let below = floor(level);
    let low = smoothed(u32(below), uv);
    let between = level - below;
    if between <= 0.0 {
        return low;
    }
    return mix(low, smoothed(u32(below) + 1u, uv), between);
}

// The distance from `point`, measured from a box's middle, to the edge of the box `extent` from
// its middle each way, whose corners are circles of `radius` (top left, top right, bottom right,
// bottom left); and which way that edge faces, outward. Exact, and worked out rather than measured
// between two points: the interface's own rounded box reckons a corner's distance by an ellipse's
// approximation, whose way of facing jumped where it meets the straight edges, which liquid glass's
// rim drew as faint lines round each corner.
fn slab(point: vec2<f32>, extent: vec2<f32>, radius: vec4<f32>) -> vec3<f32> {
    let side = select(radius.xw, radius.yz, point.x > 0.0);
    let r = select(side.x, side.y, point.y > 0.0);
    let q = abs(point) - extent + r;
    let distance = min(max(q.x, q.y), 0.0) + length(max(q, vec2<f32>(0.0))) - r;
    var facing = vec2<f32>(0.0, 1.0);
    if q.x > 0.0 && q.y > 0.0 {
        facing = normalize(q);
    } else if q.x > q.y {
        facing = vec2<f32>(1.0, 0.0);
    }
    return vec3<f32>(distance, facing * sign(point));
}

// How far, on the screen, what is under the glass is seen moved where its surface faces `normal`:
// a ray from the eye refracted into glass of the index `index` and carried down through `depth`.
fn bent(normal: vec3<f32>, index: f32, depth: f32) -> vec2<f32> {
    let ray = refract(vec3<f32>(0.0, 0.0, -1.0), normal, 1.0 / index);
    return ray.xy / max(-ray.z, 0.12) * depth;
}

@fragment
fn glass_fragment(in: Glass) -> @location(0) vec4<f32> {
    let distance = sd_rounded_box(in.point, in.size, in.radius_x, in.radius_y);
    let cover = clamp(0.5 - distance, 0.0, 1.0) * in.extra.x;
    if cover <= 0.0 {
        discard;
    }
    let blur = in.look.x;
    let rim = in.look.w;
    let last = in.extra.y;
    let at = in.position.xy;

    var color: vec3<f32>;
    if rim > 0.0 {
        // The slab the rim is shaped on: the element's box with its corners rounded at least as
        // wide as the rim. Inside a box, the distance to its nearest edge folds along the line
        // from each corner inward, where that edge changes from one side to the other; on the
        // element's own corners, smaller than its rim, the rim's slope flipped across that fold
        // and drew a crease in from each corner. Rounded as wide as the rim, the slab has no fold
        // within it.
        let extent = 0.5 * in.size;
        let width = min(rim, min(extent.x, extent.y));
        let most = vec4<f32>(min(extent.x, extent.y));
        let round = min(max(max(in.radius_x, in.radius_y), vec4<f32>(width)), most);
        let edge_of = slab(in.point, extent, round);
        let slab_distance = edge_of.x;

        // Which way the rim faces, outward, on the screen, as the element is turned and scaled
        // there.
        let facing = in.axes.xy * edge_of.y + in.axes.zw * edge_of.z;
        let outward = select(vec2<f32>(0.0), normalize(facing), dot(facing, facing) > 1e-8);

        // The slab's top is flat in the middle and rounds down to its edge as a quarter circle,
        // over the rim's width: steeper toward the edge. Past the slab's edge, in the element's
        // own sharper corner, it is at its steepest.
        let t = clamp(1.0 + slab_distance / width, 0.0, 1.0);
        let slope = t / sqrt(max(1.0 - t * t, 0.03));
        let normal = normalize(vec3<f32>(outward * slope, 1.0));

        // The middle magnifies a touch; the rim bends hard, blue more than red, so its edge splits
        // into colors as glass does.
        let depth = rim * 1.5;
        let toward = in.axes.xy * in.point.x + in.axes.zw * in.point.y;
        let middle = at - toward * 0.015;
        color.r = behind(middle + bent(normal, 1.45, depth), blur, last).r;
        color.g = behind(middle + bent(normal, 1.50, depth), blur, last).g;
        color.b = behind(middle + bent(normal, 1.56, depth), blur, last).b;

        // Lit from the top left, a fainter light from the bottom right; brighter toward the edge,
        // and a hairline at it.
        let lit = smoothstep(0.35, 1.0, t);
        let key = pow(max(dot(normal, normalize(vec3<f32>(-0.55, -0.75, 0.42))), 0.0), 9.0);
        let fill = pow(max(dot(normal, normalize(vec3<f32>(0.6, 0.72, 0.38))), 0.0), 9.0);
        let line = max(1.0, rim * 0.06);
        let hairline = (1.0 - smoothstep(0.0, line, -distance)) * 0.35;
        let edge = pow(t, 3.0) * 0.1;
        color = color * 1.05 + vec3<f32>(0.02 + (key * 0.85 + fill * 0.3) * lit + hairline + edge);
    } else {
        color = behind(at, blur, last);
    }

    let gray = dot(color, vec3<f32>(0.2126, 0.7152, 0.0722));
    color = mix(vec3<f32>(gray), color, in.look.y) * in.look.z;
    return vec4<f32>(color, cover);
}
