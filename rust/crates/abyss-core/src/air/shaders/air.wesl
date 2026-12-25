// Sunlight through the air on the GPU: how much of a sun's light reaches a point, by its height
// and how high the sun stands over it, against what would with the sun straight overhead, read
// from the table `crate::air` works out once. As `crate::air::sunlight` reads it on the CPU, and
// with its numbers: `air/tests.rs` holds the two equal.

// The world's radius, and how far from its middle the air ends, in meters.
const WORLD_RADIUS: f32 = 6360000.0;
const AIR_TOP: f32 = 6420000.0;
// The table's texels across and down.
const TABLE_SIZE: vec2<f32> = vec2<f32>(128.0, 32.0);
// Half the real sun's width across, in radians: the narrowest a disk is taken to be.
const SUN_RADIUS: f32 = 0.004625;
const PI: f32 = 3.14159265;

@group(0) @binding(9) var air_table: texture_2d<f32>;
@group(0) @binding(10) var air_sampler: sampler;

// How far a point `altitude` meters up is from the world's middle, kept within the air.
fn within_air(altitude: f32) -> f32 {
    return clamp(WORLD_RADIUS + altitude, WORLD_RADIUS, AIR_TOP);
}

// How far above the ground's tangent plane a point `r` meters from the world's middle is, along
// it: as sqrt(r^2 - R^2), but without subtracting two numbers of millions, which f32 keeps only to
// the meter.
fn above_tangent(r: f32) -> f32 {
    let h = r - WORLD_RADIUS;
    return sqrt(h * (2.0 * WORLD_RADIUS + h));
}

// Where the world's edge stands seen from `r` meters from its middle, as the cosine of its angle
// from straight up.
fn edge_of(r: f32) -> f32 {
    return -above_tangent(r) / r;
}

// What crosses the air to a point `r` meters from the world's middle from `m` up, no lower than
// the world's edge, against what would from straight up: the table between its texels.
fn crossing(r: f32, m: f32) -> vec3<f32> {
    let reach = sqrt(AIR_TOP * AIR_TOP - WORLD_RADIUS * WORLD_RADIUS);
    let rho = above_tangent(r);
    // How far its ray toward the sun goes to the air's top, the square under the root grouped so
    // no two squares of millions are subtracted.
    let d = max(-r * m + sqrt(max((AIR_TOP - r) * (AIR_TOP + r) + r * m * r * m, 0.0)), 0.0);
    let nearest = AIR_TOP - r;
    let farthest = rho + reach;
    let across = clamp((d - nearest) / max(farthest - nearest, 1e-3), 0.0, 1.0);
    let down = clamp(rho / reach, 0.0, 1.0);
    let uv = (vec2<f32>(across, down) * (TABLE_SIZE - 1.0) + 0.5) / TABLE_SIZE;
    return textureSampleLevel(air_table, air_sampler, uv, 0.0).rgb;
}

// How much of a sun's light reaches a point `altitude` meters above the ground with its disk's
// middle `mu` up from straight overhead there, the disk `radius` radians from its middle to its
// rim, per color: 1 overhead, orange and dimmer low, the share of the disk the world's edge leaves
// showing as it comes in front, none once all of it is behind.
fn sunlight(altitude: f32, mu: f32, radius: f32) -> vec3<f32> {
    let r = within_air(altitude);
    let edge = edge_of(r);
    let wide = max(radius, SUN_RADIUS);
    let m = clamp(mu, -1.0, 1.0);
    let middle = acos(m);
    let edge_angle = acos(edge);
    // How far above the world's edge the disk's middle stands, in radii.
    let above = clamp((edge_angle - middle) / wide, -1.0, 1.0);
    // All but the circle's segment under the world's edge.
    let shown = 1.0 - (acos(above) - above * sqrt(1.0 - above * above)) / PI;
    // What shows is lit as its middle is, halfway from the world's edge up to the disk's top.
    let seen = select(cos((edge_angle + middle - wide) * 0.5), m, above >= 1.0);
    return crossing(r, max(seen, edge)) * shown;
}

// How much of the light of one point of a sun's disk, `mu` up from straight overhead, reaches a
// point `altitude` meters above the ground, per color: none below the world's edge, which is
// smoothed over `soft`, how far apart neighboring pixels look there, in radians.
fn point_sunlight(altitude: f32, mu: f32, soft: f32) -> vec3<f32> {
    let r = within_air(altitude);
    let edge = edge_of(r);
    let shown = smoothstep(edge - soft * 0.5, edge + soft * 0.5, mu);
    return crossing(r, max(mu, edge)) * shown;
}
