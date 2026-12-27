// The moons' disks and their surface (`crate::moon`).

import abyss_core::sky::{sky, view, LUMINANCE, pcg4d};
import abyss_core::air::point_sunlight;

// How much of the highlands' light the seas send back.
const MOON_SEAS: f32 = 0.45;

// The sky `under` with a moon's `light` over it: the light added as far as it is brighter than the
// sky, as a whole, so it keeps its own hue over the sky's, and none of it where it is darker.
fn over_sky(under: vec3<f32>, light: vec3<f32>) -> vec3<f32> {
    let ahead = 1.0 - dot(under, LUMINANCE) / max(dot(light, LUMINANCE), 1e-6);
    return under + light * max(ahead, 0.0);
}

// `way` turned by the quaternion `turn`.
fn turned(turn: vec4<f32>, way: vec3<f32>) -> vec3<f32> {
    let twice = 2.0 * cross(turn.xyz, way);
    return way + turn.w * twice + cross(turn.xyz, twice);
}

// Four numbers 0 to 1 from lattice point `point`, `seed` keeping each use's apart.
fn lattice(point: vec3<i32>, seed: u32) -> vec4<f32> {
    return vec4<f32>(pcg4d(vec4<u32>(bitcast<vec3<u32>>(point), seed)) >> vec4<u32>(8u))
        / 16777216.0;
}

// One corner `corner` of the unit cell at `low`, for `at` the fraction `inside` of the way across
// the cell: the corner's slope, a way from its hash, times the way from it.
fn corner_slope(low: vec3<i32>, corner: vec3<i32>, inside: vec3<f32>) -> f32 {
    let slope = normalize(lattice(low + corner, 2u).xyz * 2.0 - 1.0 + 1e-4);
    return dot(slope, inside - vec3<f32>(corner));
}

// Gradient noise at `at`, about -0.5 to 0.5 and nothing on the whole: the slopes at each unit cell's
// corners blended by the quintic of improved Perlin noise, so it has no creases at the cells' edges.
fn gradient_noise(at: vec3<f32>) -> f32 {
    let low = vec3<i32>(floor(at));
    let f = fract(at);
    let s = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    let near = mix(
        mix(corner_slope(low, vec3<i32>(0, 0, 0), f), corner_slope(low, vec3<i32>(1, 0, 0), f), s.x),
        mix(corner_slope(low, vec3<i32>(0, 1, 0), f), corner_slope(low, vec3<i32>(1, 1, 0), f), s.x),
        s.y,
    );
    let far = mix(
        mix(corner_slope(low, vec3<i32>(0, 0, 1), f), corner_slope(low, vec3<i32>(1, 0, 1), f), s.x),
        mix(corner_slope(low, vec3<i32>(0, 1, 1), f), corner_slope(low, vec3<i32>(1, 1, 1), f), s.x),
        s.y,
    );
    return mix(near, far, s.z);
}

// Five octaves of gradient noise from `start`, whose first has `cycles` cycles across a moon's
// radius, each finer octave half as strong. One fades out as a pixel, `pixel` of the radius, spans
// a quarter to half of its cycle, the half past which it would only flicker, and the finer ones
// after it are not worked out.
fn octaves(start: vec3<f32>, cycles: f32, pixel: f32) -> f32 {
    var point = start;
    var sum = 0.0;
    var weight = 0.5;
    var fine = cycles;
    for (var octave = 0u; octave < 5u; octave = octave + 1u) {
        let shown = 1.0 - smoothstep(0.25, 0.5, pixel * fine);
        if (shown <= 0.0) {
            break;
        }
        sum += weight * shown * gradient_noise(point);
        point = point * 2.03 + vec3<f32>(1.7, 9.2, 3.3);
        fine *= 2.03;
        weight *= 0.5;
    }
    return sum;
}

// How much of a moon at `at`, a point on the ball in its own frame, is sea: the broad shapes of a
// noise warped by three more, so the shores wander, widened by as much as the noise changes across
// a pixel `pixel` of the radius so they do not flicker.
fn moon_seas(at: vec3<f32>, pixel: f32) -> f32 {
    let start = at * 1.25 + vec3<f32>(2.0, 5.0, 1.0);
    let warp = vec3<f32>(
        octaves(start, 1.25, pixel),
        octaves(start + vec3<f32>(5.2, 1.3, 2.8), 1.25, pixel),
        octaves(start + vec3<f32>(1.7, 9.2, 4.1), 1.25, pixel),
    );
    let broad = octaves(start + 0.9 * warp, 1.25, pixel);
    let blur = pixel * 1.25;
    return smoothstep(-0.06 - blur, 0.1 + blur, broad);
}

// The craters of one size at `at`, a point on a moon's ball in its own frame, `scale` cells across
// its radius, each cell holding one by `chance`, `seed` keeping the sizes apart: in xyz the slope
// of their ground, a bowl inside and a lip at the rim, in w how much they change the light the
// surface sends back, darker floors, brighter rims and a fainter ring of what they threw out. One
// fades out as a pixel, `pixel` of the radius, grows from a third to near the whole of its radius.
fn craters(at: vec3<f32>, scale: f32, chance: f32, seed: u32, pixel: f32) -> vec4<f32> {
    // A crater is 0.22 to 0.64 of a cell; none shows once the largest has faded.
    if (pixel * scale >= 0.9 * 0.64) {
        return vec4<f32>(0.0);
    }
    let x = at * scale;
    let home = vec3<i32>(floor(x));
    var slope = vec3<f32>(0.0);
    var shade = 0.0;
    // A crater reaches at most 1.9 of its radius from its middle, inside its cell or the next.
    for (var i = 0; i < 27; i = i + 1) {
        let cell = home + vec3<i32>(i % 3, i / 3 % 3, i / 9) - 1;
        let first = lattice(cell, seed);
        if (first.x > chance) {
            continue;
        }
        let second = lattice(cell, seed + 1u);
        let radius = 0.22 + 0.42 * second.x * second.x;
        let off = x - (vec3<f32>(cell) + 0.15 + 0.7 * first.yzw);
        let reach = length(off) / radius;
        if (reach > 1.9) {
            continue;
        }
        let weight = (1.0 - smoothstep(0.35, 0.9, pixel * scale / radius)) * (0.6 + 0.4 * second.y);
        let rim = (reach - 0.97) / 0.12;
        let ring = (reach - 1.35) / 0.3;
        shade += weight * (-0.1 * (1.0 - smoothstep(0.5, 0.9, reach)) + 0.1 * exp(-rim * rim)
            + 0.05 * exp(-ring * ring));
        // The ground's rise outward: a bowl, half the square of `reach` inside, and a lip at the rim.
        let lip = (reach - 1.0) / 0.14;
        let rise = select(0.0, reach, reach < 1.0) - 0.35 * exp(-lip * lip) * 2.0 * lip / 0.14;
        slope += weight * rise * off / (max(reach, 1e-3) * radius * radius) * scale;
    }
    return vec4<f32>(slope, shade);
}

// A moon's surface at `at`, a point on the ball in its own frame, a sun toward `sun` in that frame
// lighting it, the line between light and dark `edge` soft: in x how much light it sends back of
// what its highlands do, mottled highlands with darker seas and craters over them, fewer in the
// seas, plains of lava that flooded most of theirs; in y how much of the sun lights it, the
// craters' slopes lit toward the sun and shaded away from it, most along the line between light
// and dark. Each part fades to what it is on the whole where a pixel spans `pixel` of the moon's
// radius, too much of it to show it.
fn moon_surface(at: vec3<f32>, sun: vec3<f32>, edge: f32, pixel: f32) -> vec2<f32> {
    let seas = moon_seas(at, pixel);
    let mottle = octaves(at * 5.0 + vec3<f32>(7.0), 5.0, pixel);
    let grain = octaves(at * 22.0, 22.0, pixel);
    let flooded = mix(1.0, 0.35, seas);
    let big = craters(at, 3.2, 0.55, 3u, pixel) * flooded;
    let small = craters(at, 9.0, 0.6, 5u, pixel) * flooded;
    let albedo = mix(1.0, MOON_SEAS, seas) * (1.0 + 0.22 * mottle) * (1.0 + 0.25 * grain)
        * max(1.0 + big.w + 0.8 * small.w, 0.0);
    let slope = big.xyz * 0.007 + small.xyz * 0.0035;
    let ground = normalize(at - (slope - at * dot(slope, at)));
    let facing = dot(at, sun);
    let relief = clamp(dot(ground, sun) / max(facing, 0.1), 0.0, 1.5);
    return vec2<f32>(albedo, smoothstep(-edge, edge, facing) * mix(1.0, relief, 0.85));
}

// The moons the ray looks at, `pixel` radians across a pixel: in rgb the light the one it looks at
// shows, lit as the sun toward `moon_sun` lights a ball there, or full with none, and none from its
// dark part, which shows the sky behind it as dark as it is; in w how much of the pixel moons
// cover, which hides the stars behind them. Each point of a moon going through the air shows what
// the air leaves of its light along its own way, as a sun's does; see `crate::moon`.
fn moons(ray: vec3<f32>, pixel: f32) -> vec4<f32> {
    var shown = vec4<f32>(0.0);
    let count = u32(sky.shape.z);
    let soft = max(pixel, 1e-6);
    for (var i = 0u; i < count; i = i + 1u) {
        let moon = sky.moon[i];
        if (moon.w < 0.5) {
            continue;
        }
        let disk = sky.disk[i];
        let toward = sky.toward[i].xyz;
        let away = atan2(length(cross(ray, toward)), dot(ray, toward));
        let inside = 1.0 - smoothstep(disk.x - soft * 0.5, disk.x + soft * 0.5, away);
        if (inside <= 0.0) {
            continue;
        }
        // The ball's face toward the camera where the ray meets it: across the disk, and out of
        // it toward the camera.
        let radius = max(disk.x, 1e-6);
        let across = (ray - toward * dot(ray, toward)) / sin(radius);
        let normal = across - toward * sqrt(1.0 - min(dot(across, across), 1.0));
        let sun = select(-toward, sky.moon_sun.xyz, sky.moon_sun.w > 0.5);
        let edge = max(0.04, soft / radius);
        let turn = sky.moon_turn[i];
        let surface = moon_surface(turned(turn, normal), turned(turn, sun), edge, soft / radius);
        var light = moon.rgb * surface.x * surface.y;
        if (disk.w > 0.5) {
            light *= point_sunlight(view.world_position.y, ray.y, soft);
        }
        shown = vec4<f32>(max(shown.rgb, light), max(shown.w, inside));
    }
    return shown;
}
