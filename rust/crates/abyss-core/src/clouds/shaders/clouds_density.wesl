// How dense the band's clouds are at a point: what the march reads along each ray and toward the
// sun, and the shadow reads toward the sun from below the band.

import abyss_core::clouds::clouds;

@group(0) @binding(2) var shape_noise: texture_3d<f32>;
@group(0) @binding(3) var detail_noise: texture_3d<f32>;
@group(0) @binding(4) var weather: texture_2d<f32>;
@group(0) @binding(5) var repeating: sampler;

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
