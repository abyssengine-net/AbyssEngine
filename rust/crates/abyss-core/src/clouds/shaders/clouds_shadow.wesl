// The clouds' shadow: a square of the ground around the camera, as the sun sees it through the
// band, each texel the share of the sun's light that comes through the clouds over it, stepped
// from the band's bottom up toward the sun. The clouds' shade reads it for each pixel the camera
// drew.

import abyss_core::clouds::{clouds, view, FullScreen, up_band};
import abyss_core::clouds_density::density;

// The lowest the sun may stand, as the sine of its height over the horizon, for the steps' length:
// the shadow has faded out by then (`shadow_strength` in draw.rs).
const LOWEST_SUN: f32 = 0.05;

@fragment
fn fragment(in: FullScreen) -> @location(0) vec4<f32> {
    let uv = in.position.xy / clouds.shadow_march.y;
    let ground = clouds.shadow.xy + (uv - 0.5) * 2.0 * clouds.shadow.z;
    let toward = clouds.toward.xyz;
    let bottom = clouds.band.x;
    let thickness = clouds.band.y - bottom;
    // Up from the band's bottom over this texel, where it has curved down with the world.
    let away = ground - view.world_position.xz;
    let start = vec3<f32>(ground.x, bottom - dot(away, away) / (2.0 * clouds.band.z), ground.y);
    let steps = u32(clouds.shadow_march.x);
    let stride = thickness / max(toward.y, LOWEST_SUN) / f32(steps);
    let fade = clouds.band.w;

    var depth = 0.0;
    for (var i = 0u; i < steps; i = i + 1u) {
        let at = start + toward * ((f32(i) + 0.5) * stride);
        // Clouds that have thinned out into the sky, as the march thins them, cast none.
        let thinned = 1.0 - smoothstep(0.5 * fade, fade, distance(at, view.world_position));
        depth += density(at, up_band(at), false) * thinned * clouds.shape.y * stride;
    }
    return vec4<f32>(exp(-depth), 0.0, 0.0, 1.0);
}
