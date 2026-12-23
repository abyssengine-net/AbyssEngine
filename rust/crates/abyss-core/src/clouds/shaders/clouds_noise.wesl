// The engine's own noise for clouds, made on the GPU once: one slice of a 3D texture a pass. The
// shape noise is Perlin-Worley, Perlin noise lifted to Worley's billows; the detail noise is Worley
// alone. Both are made on a wrapping lattice, each axis a whole number of cells and each octave
// twice the last, so the texture tiles with no seam, as the editor's noise textures do
// (`crate::texture::noise`).

struct Slice {
    // How deep the slice is, from 0 to 1 at its middle; how many texels the texture has a side.
    at: vec4<f32>,
}

@group(0) @binding(0) var<uniform> slice: Slice;

struct FullScreen {
    @builtin(position) position: vec4<f32>,
}

@vertex
fn vertex(@builtin(vertex_index) index: u32) -> FullScreen {
    let corner = vec2<f32>(f32(index & 1u), f32((index >> 1u) & 1u)) * 4.0 - vec2<f32>(1.0);
    return FullScreen(vec4<f32>(corner, 0.0, 1.0));
}

// A number for a lattice point, the same every time for the same point and seed and scattered for
// the next: each coordinate mixed in, then the bits stirred.
fn hash(point: vec3<u32>, seed: u32) -> u32 {
    var mixed = (seed * 0x9E3779B1u) ^ (point.x * 0x85EBCA6Bu) ^ (point.y * 0xC2B2AE35u)
        ^ (point.z * 0x27D4EB2Fu);
    mixed = mixed ^ (mixed >> 15u);
    mixed = mixed * 0x2C1B3C6Du;
    mixed = mixed ^ (mixed >> 12u);
    mixed = mixed * 0x297A2D39u;
    return mixed ^ (mixed >> 15u);
}

// The lattice point `cell` names, wrapped round `cells` a side.
fn wrapped(cell: vec3<i32>, cells: i32) -> vec3<u32> {
    return vec3<u32>(((cell % cells) + vec3<i32>(cells)) % cells);
}

// How far along a gradient of Perlin's twelve `away` is: the gradient picked by the hash's low
// bits as Perlin's improved noise picks it ("Improving Noise", 2002), with no table to index.
fn along_gradient(hashed: u32, away: vec3<f32>) -> f32 {
    let k = hashed & 15u;
    let u = select(away.y, away.x, k < 8u);
    let v = select(select(away.z, away.x, k == 12u || k == 14u), away.y, k < 4u);
    return select(-u, u, (k & 1u) == 0u) + select(-v, v, (k & 2u) == 0u);
}

fn fade(t: vec3<f32>) -> vec3<f32> {
    return t * t * t * (t * (t * 6.0 - 15.0) + 10.0);
}

// Perlin noise at `point`, in cells, on a lattice of `cells` a side: from 0 to 1.
fn perlin(point: vec3<f32>, cells: i32, seed: u32) -> f32 {
    let base = vec3<i32>(floor(point));
    let inside = point - floor(point);
    let eased = fade(inside);
    var corners: array<f32, 8>;
    for (var corner = 0; corner < 8; corner = corner + 1) {
        let offset = vec3<i32>(corner & 1, (corner >> 1u) & 1, (corner >> 2u) & 1);
        let hashed = hash(wrapped(base + offset, cells), seed);
        corners[corner] = along_gradient(hashed, inside - vec3<f32>(offset));
    }
    let x0 = mix(corners[0], corners[1], eased.x);
    let x1 = mix(corners[2], corners[3], eased.x);
    let x2 = mix(corners[4], corners[5], eased.x);
    let x3 = mix(corners[6], corners[7], eased.x);
    let noise = mix(mix(x0, x1, eased.y), mix(x2, x3, eased.y), eased.z);
    return saturate(noise * 0.5 + 0.5);
}

// Worley's billows at `point`, in cells, on a lattice of `cells` a side: 1 at a cell's point,
// falling to 0 a cell away from every point.
fn worley(point: vec3<f32>, cells: i32, seed: u32) -> f32 {
    let base = vec3<i32>(floor(point));
    var nearest = 1.0;
    for (var dz = -1; dz <= 1; dz = dz + 1) {
        for (var dy = -1; dy <= 1; dy = dy + 1) {
            for (var dx = -1; dx <= 1; dx = dx + 1) {
                let cell = base + vec3<i32>(dx, dy, dz);
                let hashed = hash(wrapped(cell, cells), seed);
                let jitter = vec3<f32>(
                    f32(hashed & 1023u),
                    f32((hashed >> 10u) & 1023u),
                    f32((hashed >> 20u) & 1023u),
                ) / 1023.0;
                nearest = min(nearest, distance(point, vec3<f32>(cell) + jitter));
            }
        }
    }
    return 1.0 - saturate(nearest);
}

// Three octaves of Perlin noise at `at`, 0 to 1 across the texture, the first `cells` a side:
// each twice as fine and half as strong as the last.
fn perlin_octaves(at: vec3<f32>, cells: i32, seed: u32) -> f32 {
    var sum = 0.0;
    var weight = 0.0;
    var strength = 1.0;
    var size = cells;
    for (var octave = 0u; octave < 3u; octave = octave + 1u) {
        sum += strength * perlin(at * f32(size), size, seed + octave * 0x9E3779B9u);
        weight += strength;
        strength *= 0.5;
        size *= 2;
    }
    return sum / weight;
}

// Three octaves of Worley's billows, as `perlin_octaves`, each a little stronger than half the
// last, so the fine ones fray the edges.
fn worley_octaves(at: vec3<f32>, cells: i32, seed: u32) -> f32 {
    var sum = 0.0;
    var weight = 0.0;
    var strength = 1.0;
    var size = cells;
    for (var octave = 0u; octave < 3u; octave = octave + 1u) {
        sum += strength * worley(at * f32(size), size, seed + octave * 0x9E3779B9u);
        weight += strength;
        strength *= 0.625;
        size *= 2;
    }
    return sum / weight;
}

@fragment
fn fragment(in: FullScreen) -> @location(0) vec4<f32> {
    let side = slice.at.y;
    let at = vec3<f32>(in.position.xy / side, slice.at.x);
    // Each noise's values bunch up - nine in ten of the shape noise's between 0.61 and 0.85, of the
    // detail noise's between 0.31 and 0.65 - so each is stretched over 0 to 1, for Coverage and
    // Erosion to cut gaps into the whole of it.
    var value = 0.0;
    @if(SHAPE) {
        // Perlin's hills lifted to Worley's billows: from the billows' value up to white.
        let billows = worley_octaves(at, 4, 0x5BD1E995u);
        let hills = perlin_octaves(at, 4, 1u);
        value = saturate((billows + hills * (1.0 - billows) - 0.58) / 0.32);
    }
    @if(!SHAPE) {
        value = saturate((worley_octaves(at, 4, 7u) - 0.27) / 0.43);
    }
    return vec4<f32>(value, 0.0, 0.0, 1.0);
}
