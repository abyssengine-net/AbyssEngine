// The stars (`crate::sky::Sky::stars`).

import abyss_core::sky::{sky, LUMINANCE, pcg4d};

// The way on cube face `face` (+x, -x, +y, -y, +z, -z) at `at`, -1 to 1 across it each way.
fn on_face(face: u32, at: vec2<f32>) -> vec3<f32> {
    let side = select(-1.0, 1.0, (face & 1u) == 0u);
    switch (face >> 1u) {
        case 0u: { return vec3<f32>(side, at.x, at.y); }
        case 1u: { return vec3<f32>(at.x, side, at.y); }
        default: { return vec3<f32>(at.x, at.y, side); }
    }
}

// The peak of a spot whose light, summed over the pixels it covers, is one: a gaussian 0.6 pixels
// wide sums to 2 pi 0.6^2 times its peak.
const STAR_SPOT: f32 = 0.6;
const STAR_PEAK: f32 = 0.44210;
// The hottest stars' color and the coolest's, linear, before they are mixed toward white.
const STAR_BLUE: vec3<f32> = vec3<f32>(0.72, 0.82, 1.0);
const STAR_WARM: vec3<f32> = vec3<f32>(1.0, 0.82, 0.62);

// The stars of one layer near `star`, a way among them: each cell of `cells` along each cube face's
// edge holds one with `chance` at a face's middle, less often where cells look smaller, at least
// a fifth of a cell from the cell's edges so only the 2x2 cells nearest can reach the way. Each
// is `least` bright and up to `more` brighter, most of them near `least` by `power`, `spot`
// radians wide. A cell's star by its hash: x whether, y and z where, w how bright, the low bits of
// x its color.
fn star_layer(
    star: vec3<f32>,
    spot: f32,
    cells: f32,
    chance: f32,
    layer: u32,
    least: f32,
    more: f32,
    power: f32,
) -> vec3<f32> {
    let along = abs(star);
    var face = 0u;
    var toward = star.x;
    var at = vec2<f32>(0.0);
    if (along.x >= along.y && along.x >= along.z) {
        at = star.yz / along.x;
    } else if (along.y >= along.z) {
        face = 2u;
        toward = star.y;
        at = star.xz / along.y;
    } else {
        face = 4u;
        toward = star.z;
        at = star.xy / along.z;
    }
    face += select(1u, 0u, toward >= 0.0);

    let cell_at = (at * 0.5 + 0.5) * cells;
    let first = floor(cell_at - 0.5);
    var lit = vec3<f32>(0.0);
    for (var corner = 0u; corner < 4u; corner = corner + 1u) {
        let cell = first + vec2<f32>(f32(corner & 1u), f32(corner >> 1u));
        if (any(cell < vec2<f32>(0.0)) || any(cell >= vec2<f32>(cells))) {
            continue;
        }
        let words = pcg4d(vec4<u32>(vec2<u32>(cell), face, layer));
        let random = vec4<f32>(words >> vec4<u32>(8u)) / 16777216.0;
        // A cell's solid angle falls as the cube of the distance to it, (1 + u^2 + v^2)^(3/2).
        let middle = (cell + 0.5) / cells * 2.0 - 1.0;
        let near = 1.0 + dot(middle, middle);
        if (random.x >= chance / (near * sqrt(near))) {
            continue;
        }
        let place = (cell + 0.2 + 0.6 * random.yz) / cells * 2.0 - 1.0;
        let off = star - normalize(on_face(face, place));
        let bright = least + more * pow(random.w, power);
        let hue = mix(STAR_BLUE, STAR_WARM, f32(words.x & 255u) / 255.0);
        let color = mix(vec3<f32>(1.0), hue, 0.6);
        lit += color * bright * STAR_PEAK * exp(-dot(off, off) / (2.0 * spot * spot));
    }
    return lit;
}

// The stars the ray looks at, `pixel` radians across a pixel, where the air's tint `air` leaves
// little of the colors, as they are drawn; see the module's notes. None under the horizon.
fn stars(ray: vec3<f32>, pixel: f32, air: vec3<f32>) -> vec3<f32> {
    let dark = (1.0 - smoothstep(0.001, 0.03, dot(air, LUMINANCE)))
        * smoothstep(0.0, 0.12, ray.y) * sky.stars.x;
    if (dark <= 0.0) {
        return vec3<f32>(0.0);
    }
    let turn = mat3x3<f32>(sky.star_turn[0].xyz, sky.star_turn[1].xyz, sky.star_turn[2].xyz);
    let star = normalize(turn * ray);
    let spot = STAR_SPOT * max(pixel, 1e-6);
    let bright = star_layer(star, spot, 48.0, 0.11, 0u, 0.5, 3.5, 6.0);
    let faint = star_layer(star, spot, 160.0, 0.047, 1u, 0.12, 0.6, 3.0);
    return dark * (bright + faint);
}
