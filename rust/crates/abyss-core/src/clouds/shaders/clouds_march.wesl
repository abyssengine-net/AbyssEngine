// The clouds' first pass: a ray for each texel of a smaller target, stepped through the band of
// clouds as far as the scene's depth, writing the light the clouds send toward the camera with
// how much of what is behind them still shows, how far away they are, and how far it went.
//
// The light follows Hillaire's energy-conserving integration and his approximation of light
// scattered many times (SIGGRAPH 2016 course "Physically Based Shading in Theory and Practice"),
// after Wrenninge's octaves ("Oz: The Great and Volumetric", SIGGRAPH 2013); the
// shapes are Schneider's, a Perlin-Worley noise eroded by a Worley one ("The Real-Time Volumetric
// Cloudscapes of Horizon Zero Dawn", SIGGRAPH 2015).

import abyss_core::clouds::{clouds, view, FullScreen, looking, band_along, altitude_along, jitter};

@group(0) @binding(2) var shape_noise: texture_3d<f32>;
@group(0) @binding(3) var detail_noise: texture_3d<f32>;
@group(0) @binding(4) var weather: texture_2d<f32>;
@group(0) @binding(5) var repeating: sampler;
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
// A Skybox's own light, the diffuse cube it lights its scene with; a black cube where it has none.
@group(0) @binding(7) var sky_light: texture_cube<f32>;

const PI: f32 = 3.14159265;

// How many octaves of light scattered more than once are added, each half as strong, half as
// absorbed and half as forward as the last.
const OCTAVES: u32 = 3u;

// How far toward the sun the light steps reach, as a share of the band's thickness.
const LIGHT_REACH: f32 = 0.5;

struct Marched {
    // The light the clouds send toward the camera, and the share of what is behind them that
    // still shows.
    @location(0) color: vec4<f32>,
    // How far away the clouds are, weighted by how much each step hides, in meters, the most a
    // distance may be where they hide nothing; and how far the ray went, to the scene or out of
    // the band, which gathering compares with last frame's to find what stands in front changed.
    @location(1) distance: vec4<f32>,
}

fn remap(value: f32, from_low: f32, from_high: f32, to_low: f32, to_high: f32) -> f32 {
    return to_low + (value - from_low) * (to_high - to_low) / (from_high - from_low);
}

// How much of the band's height at `h` (0 at its bottom, 1 at its top) a cloud of `kind` fills:
// round bottoms, and tops that are low and flat for sheets and high for heaps.
fn profile(h: f32, kind: f32) -> f32 {
    let top = mix(0.3, 1.0, kind);
    let rise = saturate(h / mix(0.08, 0.14, kind));
    let fall = saturate((top - h) / (top * mix(0.7, 0.45, kind)));
    return rise * fall;
}

// How much of the sky over `p` is cloud: the weather texture's red times Coverage, or, without
// one, Coverage moved up and down by a broad slice of the shape noise.
fn coverage_at(p: vec3<f32>) -> f32 {
    let coverage = clouds.shape.x;
    let at = p.xz * clouds.scale.z + clouds.weather_offset.xy;
    if (clouds.scale.w > 0.5) {
        return coverage * textureSampleLevel(weather, repeating, at, 0.0).r;
    }
    let broad = textureSampleLevel(shape_noise, repeating, vec3<f32>(at, 0.37), 0.0).r;
    return saturate(coverage * (0.35 + 1.3 * broad));
}

// How dense the cloud is at `p`, `h` up the band, from 0 to 1; the shape alone where `rough`,
// for the light's steps, which need no edges.
fn density(p: vec3<f32>, h: f32, rough: bool) -> f32 {
    if (h < 0.0 || h > 1.0) {
        return 0.0;
    }
    let coverage = coverage_at(p);
    if (coverage <= 0.0) {
        return 0.0;
    }
    let base = textureSampleLevel(
        shape_noise, repeating, p * clouds.scale.x + clouds.shape_offset.xyz, 0.0
    ).r;
    var cloud = saturate(remap(base * profile(h, clouds.shape.z), 1.0 - coverage, 1.0, 0.0, 1.0));
    if (cloud <= 0.0 || rough) {
        return cloud;
    }
    let detail = textureSampleLevel(
        detail_noise, repeating, p * clouds.scale.y + clouds.detail_offset.xyz, 0.0
    ).r;
    // Wisps at the bottom, billows above.
    let erode = mix(detail, 1.0 - detail, saturate(h * 4.0)) * clouds.shape.w;
    return saturate(remap(cloud, erode, 1.0, 0.0, 1.0));
}

// Henyey-Greenstein's phase function: how much light turned by an angle of cosine `cosine` goes
// on, for an asymmetry `g`.
fn henyey_greenstein(cosine: f32, g: f32) -> f32 {
    let g2 = g * g;
    return (1.0 - g2) / (4.0 * PI * pow(max(1.0 + g2 - 2.0 * g * cosine, 1e-4), 1.5));
}

// Two lobes: a strong one forward, toward the sun, as bright as the silver lining, and a weak one
// back, so clouds away from the sun are not dark.
fn phase(cosine: f32, softened: f32) -> f32 {
    let silver = clouds.color.w;
    let forward = henyey_greenstein(cosine, mix(0.3, 0.85, silver) * softened);
    let back = henyey_greenstein(cosine, -0.2 * softened);
    return mix(back, forward, mix(0.5, 0.8, silver));
}

// How much cloud lies between `p` and the sun, as optical depth: steps growing longer away from
// `p`, the far ones reading the shape alone.
fn toward_sun(p: vec3<f32>, steps: u32) -> f32 {
    let thickness = clouds.band.y - clouds.band.x;
    let reach = thickness * LIGHT_REACH;
    let toward = clouds.toward.xyz;
    let weight = 2.0 / f32(steps * (steps + 1u));
    var depth = 0.0;
    var along = 0.0;
    for (var i = 0u; i < steps; i = i + 1u) {
        let step = reach * f32(i + 1u) * weight;
        along += step * 0.5;
        let at = p + toward * along;
        let h = (at.y + (dot(at.xz - view.world_position.xz, at.xz - view.world_position.xz))
            / (2.0 * clouds.band.z) - clouds.band.x) / thickness;
        depth += density(at, h, i > 1u) * clouds.shape.y * step;
        along += step * 0.5;
    }
    return depth;
}

// The light around the clouds over their tops and under their bases: a Skybox's own, straight up
// and round the horizon, as bright as it lights the scene at the camera's exposure, or the
// colors the camera's sky is drawn in.
fn around() -> array<vec3<f32>, 2> {
    if (clouds.ambient_top.w > 0.5) {
        let strength = clouds.ambient_bottom.w * view.exposure;
        let up = textureSampleLevel(sky_light, repeating, vec3<f32>(0.0, 1.0, 0.0), 0.0).rgb;
        let side = (textureSampleLevel(sky_light, repeating, vec3<f32>(1.0, 0.0, 0.0), 0.0).rgb
            + textureSampleLevel(sky_light, repeating, vec3<f32>(-1.0, 0.0, 0.0), 0.0).rgb
            + textureSampleLevel(sky_light, repeating, vec3<f32>(0.0, 0.0, 1.0), 0.0).rgb
            + textureSampleLevel(sky_light, repeating, vec3<f32>(0.0, 0.0, -1.0), 0.0).rgb) * 0.25;
        return array<vec3<f32>, 2>(up * strength, side * strength);
    }
    return array<vec3<f32>, 2>(clouds.ambient_top.rgb, clouds.ambient_bottom.rgb);
}

// The light a point sends toward the camera, per unit of light it scatters: the sun's through
// the cloud toward it, scattered many times, and the light around it, `over` the tops and
// `under` the bases.
fn lit(
    p: vec3<f32>,
    h: f32,
    cosine: f32,
    local: f32,
    light_steps: u32,
    over: vec3<f32>,
    under: vec3<f32>,
) -> vec3<f32> {
    var sunlit = vec3<f32>(0.0);
    if (clouds.toward.w > 0.5) {
        let depth = toward_sun(p, light_steps);
        // Dark insides of sunlit edges, where little light has yet scattered: Schneider's powder,
        // weaker looking toward the sun, where the edges glow instead.
        let powder = mix(1.0 - exp(-local * 120.0), 1.0, saturate(cosine * 0.5 + 0.5));
        var strength = 1.0;
        var absorbed = 1.0;
        var softened = 1.0;
        var scattered = 0.0;
        for (var octave = 0u; octave < OCTAVES; octave = octave + 1u) {
            scattered += strength * phase(cosine, softened) * exp(-depth * absorbed);
            strength *= 0.5;
            absorbed *= 0.5;
            softened *= 0.5;
        }
        sunlit = clouds.sun.rgb * view.exposure * scattered * powder;
    }
    let surrounding = mix(under, over, saturate(h));
    return (sunlit + surrounding * mix(0.5, 1.0, saturate(h))) * clouds.color.rgb;
}

@fragment
fn fragment(in: FullScreen) -> Marched {
    let size = clouds.march.zw;
    let uv = in.position.xy / size;
    let ray = looking(uv);
    let y = view.world_position.y;
    var span = band_along(y, ray.y);

    // The scene's depth: the farthest of the texels this one covers, so clouds behind an edge are
    // marched, and the blend keeps them off what stands in front of them.
    @if(DEPTH_MULTISAMPLED || DEPTH_SINGLE) {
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

    let most = clouds.frame.z;
    if (span.x >= span.y) {
        return Marched(vec4<f32>(0.0, 0.0, 0.0, 1.0), vec4<f32>(most, span.y, 0.0, 0.0));
    }

    let steps = u32(clouds.march.x);
    let light_steps = u32(clouds.march.y);
    let length_along = span.y - span.x;
    // Even steps through a band crossed once; on a long ray, inside the band or along it, steps
    // that start short near the camera and lengthen as squares do, so a cloud close by is not
    // stepped through hundreds of meters at a time. Raised smoothly with the ray's length, so
    // neighboring pixels' steps differ little.
    let thickness = clouds.band.y - clouds.band.x;
    let power = 1.0 + saturate((length_along / thickness - 2.0) / 4.0);
    let cosine = dot(ray, clouds.toward.xyz);
    let fade = clouds.band.w;
    let start = jitter(in.position.xy);
    let light_around = around();

    var light = vec3<f32>(0.0);
    var through = 1.0;
    var weighted = 0.0;
    var hidden = 0.0;
    for (var i = 0u; i < steps; i = i + 1u) {
        let enters = pow(f32(i) / f32(steps), power);
        let leaves = pow(f32(i + 1u) / f32(steps), power);
        let stride = (leaves - enters) * length_along;
        let t = span.x + mix(enters, leaves, start) * length_along;
        let p = view.world_position + ray * t;
        let h = (altitude_along(y, ray.y, t) - clouds.band.x) / (clouds.band.y - clouds.band.x);
        // Thinning out into the sky toward the farthest they are seen.
        let thinned = 1.0 - smoothstep(0.5 * fade, fade, t);
        let local = density(p, h, false) * thinned;
        if (local <= 0.0) {
            continue;
        }
        let extinction = local * clouds.shape.y;
        let kept = exp(-extinction * stride);
        // Energy-conserving: what the step scatters, integrated over its length, as Hillaire does.
        light += through * lit(p, h, cosine, local, light_steps, light_around[0], light_around[1]) * (1.0 - kept);
        weighted += t * through * (1.0 - kept);
        hidden += through * (1.0 - kept);
        through *= kept;
        if (through < 0.01) {
            break;
        }
    }

    let distance = select(most, weighted / max(hidden, 1e-6), hidden > 1e-4);
    return Marched(vec4<f32>(light, through), vec4<f32>(distance, span.y, 0.0, 0.0));
}
