// The clouds' first pass: a ray for each texel of a smaller target, stepped through the band of
// clouds as far as the scene's depth, writing the light the clouds send toward the camera with
// how much of what is behind them still shows, how far away they are, and how far it went. Where
// the march works out a block of texels in turn, each of its texels marches one of its block's,
// this frame's (`turn` in `clouds.wesl`), as the gather reads them.
//
// The light follows Hillaire's energy-conserving integration and his approximation of light
// scattered many times (SIGGRAPH 2016 course "Physically Based Shading in Theory and Practice"),
// after Wrenninge's octaves ("Oz: The Great and Volumetric", SIGGRAPH 2013); the
// shapes are Schneider's, a Perlin-Worley noise eroded by a Worley one ("The Real-Time Volumetric
// Cloudscapes of Horizon Zero Dawn", SIGGRAPH 2015).

import abyss_core::clouds::{
    clouds, view, FullScreen, looking, altitude_along, up_band, jitter, marched_texel
};
import abyss_core::clouds_density::{density, repeating};
import abyss_core::clouds_scene::span_of;
import abyss_core::air::sunlight;
// A Skybox's own light, the diffuse cube it lights its scene with; a black cube where it has none.
@group(0) @binding(7) var sky_light: texture_cube<f32>;

const PI: f32 = 3.14159265;

// How many octaves of light scattered more than once are added, each half as strong, half as
// absorbed and half as forward as the last: one for each of a ray's `phases`.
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
        depth += density(at, up_band(at), i > 1u) * clouds.shape.y * step;
        along += step * 0.5;
    }
    return depth;
}

// The light around the clouds over their tops and under their bases: a Skybox's own, straight up
// and round the horizon, as bright as it lights the scene at the camera's exposure, or the
// colors the camera's sky is drawn in.
fn around() -> array<vec3<f32>, 2> {
    if (clouds.ambient_top.w > 0.5) {
        let strength = clouds.ambient_bottom.w;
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
// the cloud toward it, scattered many times as each octave's phase `phases` turns it, and the
// light around it, `over` the tops and `under` the bases.
fn lit(
    p: vec3<f32>,
    h: f32,
    cosine: f32,
    local: f32,
    light_steps: u32,
    phases: vec3<f32>,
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
        var scattered = 0.0;
        for (var octave = 0u; octave < OCTAVES; octave = octave + 1u) {
            scattered += strength * phases[octave] * exp(-depth * absorbed);
            strength *= 0.5;
            absorbed *= 0.5;
        }
        var sun = clouds.sun.rgb;
        if (clouds.sun.w > 0.0) {
            // Up and the height there on the world whose middle is straight below the camera
            // (`clouds.wesl`), the air seen from where the light scatters.
            let from_middle = vec3<f32>(
                p.x - view.world_position.x,
                p.y + clouds.band.z,
                p.z - view.world_position.z,
            );
            let distance = length(from_middle);
            let up = dot(from_middle / distance, clouds.toward.xyz);
            sun *= sunlight(distance - clouds.band.z, up, clouds.sun.w);
        }
        sunlit = sun * scattered * powder;
    }
    let surrounding = mix(under, over, saturate(h));
    return (sunlit + surrounding * mix(0.5, 1.0, saturate(h))) * clouds.color.rgb;
}

@fragment
fn fragment(in: FullScreen) -> Marched {
    // The middle of the gathered clouds' texel this one marches.
    let texel = vec2<f32>(marched_texel(vec2<i32>(in.position.xy))) + 0.5;
    let uv = texel / clouds.march.zw;
    let ray = looking(uv);
    let y = view.world_position.y;
    let span = span_of(uv, ray);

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
    // Each octave's phase, half as forward as the last: the same at every step of a ray.
    let phases = vec3<f32>(phase(cosine, 1.0), phase(cosine, 0.5), phase(cosine, 0.25));
    let fade = clouds.band.w;
    let start = jitter(texel);
    let light_around = around();

    var light = vec3<f32>(0.0);
    var through = 1.0;
    var weighted = 0.0;
    var hidden = 0.0;
    // Where each step leaves is where the next enters.
    var leaves = 0.0;
    for (var i = 0u; i < steps; i = i + 1u) {
        let enters = leaves;
        leaves = pow(f32(i + 1u) / f32(steps), power);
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
        light += through * lit(p, h, cosine, local, light_steps, phases, light_around[0], light_around[1]) * (1.0 - kept);
        weighted += t * through * (1.0 - kept);
        hidden += through * (1.0 - kept);
        through *= kept;
        // So little shows through that the rest of the cloud hides it: nothing behind shows, as a
        // moon's disk, far brighter than a cloud it lights, would through what was left.
        if (through < 0.01) {
            through = 0.0;
            break;
        }
    }

    let distance = select(most, weighted / max(hidden, 1e-6), hidden > 1e-4);
    return Marched(vec4<f32>(light, through), vec4<f32>(distance, span.y, 0.0, 0.0));
}
