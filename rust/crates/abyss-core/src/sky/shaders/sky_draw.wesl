// The sky behind everything the camera drew: the Sky's colors tinted by the air, the stars, the
// moons over them, the glow toward each light and the suns' disks (`crate::sky`).

import bevy_render::maths::powsafe;
import abyss_core::sky::{sky, view, TINT_ROWS, TINT_COLUMNS, PI};
import abyss_core::sky_suns::suns;
import abyss_core::sky_stars::stars;
import abyss_core::sky_moon::{moons, over_sky};
@if(TONEMAP_IN_SHADER)
import bevy_core_pipeline::tonemapping::{tone_mapping, screen_space_dither};

struct VertexOutput {
    @builtin(position) position: vec4<f32>,
}

// One triangle over the whole view, at the far plane: corners at -1 and 3 in x and y.
@vertex
fn vertex(@builtin(vertex_index) index: u32) -> VertexOutput {
    let corner = vec2<f32>(f32(index & 1u), f32((index >> 1u) & 1u)) * 4.0 - vec2<f32>(1.0);
    return VertexOutput(vec4<f32>(corner, 0.0, 1.0));
}

// Which way the pixel at `position` looks, in the world.
fn looking(position: vec2<f32>) -> vec3<f32> {
    let uv = (position - view.viewport.xy) / view.viewport.zw;
    let ndc = uv * vec2<f32>(2.0, -2.0) + vec2<f32>(-1.0, 1.0);
    var seen: vec3<f32>;
    if (view.clip_from_view[3][3] == 1.0) {
        // Orthographic: what a perspective camera of 90 degrees would see there.
        let aspect = view.viewport.z / view.viewport.w;
        seen = vec3<f32>(ndc.x * aspect, ndc.y, -1.0);
    } else {
        let near = view.view_from_clip * vec4<f32>(ndc, 1.0, 1.0);
        seen = near.xyz / near.w;
    }
    return normalize((view.world_from_view * vec4<f32>(seen, 0.0)).xyz);
}

// The three colors blended by how high the pixel looks: the horizon's within its reach, smoothly
// into the top's above it and the bottom's below.
fn gradient(ray: vec3<f32>) -> vec3<f32> {
    let height = asin(clamp(ray.y, -1.0, 1.0));
    let away = smoothstep(0.0, 1.0, min(abs(height) / sky.shape.x, 1.0));
    let beyond = select(sky.bottom.rgb, sky.top.rgb, height >= 0.0);
    return mix(sky.horizon.rgb, beyond, away);
}

// How the air tints the colors the ray looks at, between the tint's rows by how high it looks,
// the square root of its sine spaced evenly, and its columns by how far around from the sun.
fn air_tint(ray: vec3<f32>) -> vec3<f32> {
    if (sky.air.w < 0.5) {
        return vec3<f32>(1.0);
    }
    let rise = clamp(ray.y, -1.0, 1.0);
    let row = (sign(rise) * sqrt(abs(rise)) + 1.0) * 0.5 * f32(TINT_ROWS - 1u);
    // Straight up or down, or the sun straight overhead, every way around is alike.
    let flat = vec2<f32>(ray.x, ray.z);
    let sun = sky.air.xz;
    var around = 0.0;
    if (dot(flat, flat) > 1e-8 && dot(sun, sun) > 1e-8) {
        around = acos(clamp(dot(normalize(flat), normalize(sun)), -1.0, 1.0));
    }
    let column = around / PI * f32(TINT_COLUMNS - 1u);
    let low = min(u32(row), TINT_ROWS - 2u);
    let near = min(u32(column), TINT_COLUMNS - 2u);
    let up = row - f32(low);
    let along = column - f32(near);
    let at = low * TINT_COLUMNS + near;
    let below = mix(sky.tint[at].rgb, sky.tint[at + 1u].rgb, along);
    let above = mix(sky.tint[at + TINT_COLUMNS].rgb, sky.tint[at + TINT_COLUMNS + 1u].rgb, along);
    return mix(below, above, up);
}

// The fog's glow toward each light, its light exposed as the camera exposes it.
fn glow(ray: vec3<f32>) -> vec3<f32> {
    var lit = vec3<f32>(0.0);
    let count = u32(sky.shape.z);
    for (var i = 0u; i < count; i = i + 1u) {
        lit += pow(max(dot(ray, sky.toward[i].xyz), 0.0), sky.shape.y) * sky.light[i].rgb;
    }
    return lit * sky.glow.rgb;
}

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    let ray = looking(in.position.xy);
    let pixel = max(length(dpdx(ray)), length(dpdy(ray)));
    let moon = moons(ray, pixel);
    // The air's tint, never leaving less than the night, the stars behind a moon hidden, and a moon
    // over the sky as far as it is brighter.
    let air = air_tint(ray);
    let under = gradient(ray) * max(air, sky.night.rgb) + stars(ray, pixel, air) * (1.0 - moon.w);
    let sky_color = mix(under, over_sky(under, moon.rgb), moon.w);
    var color = vec4<f32>(sky_color + glow(ray) + suns(ray, pixel), 1.0);
    @if(TONEMAP_IN_SHADER) {
        color = tone_mapping(color, view.color_grading);
        @if(DEBAND_DITHER) {
            var rgb = powsafe(color.rgb, 1.0 / 2.2);
            rgb += screen_space_dither(in.position.xy);
            color = vec4<f32>(powsafe(rgb, 2.2), color.a);
        }
    }
    return color;
}
