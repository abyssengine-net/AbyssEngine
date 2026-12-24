// Sunlight through the air on the GPU: how much of a sun's light reaches a point, by its height
// and how high the sun stands over it, against what would with the sun straight overhead, read
// from the table `crate::air` works out once. As `crate::air::sunlight` reads it on the CPU, and
// with its numbers: `air/tests.rs` holds the two equal.

// The world's radius, and how far from its middle the air ends, in meters.
const WORLD_RADIUS: f32 = 6360000.0;
const AIR_TOP: f32 = 6420000.0;
// The table's texels across and down.
const TABLE_SIZE: vec2<f32> = vec2<f32>(128.0, 32.0);
// Half the sun's width across, in radians: how far past the world's edge its disk still shows.
const SUN_RADIUS: f32 = 0.004625;

@group(0) @binding(9) var air_table: texture_2d<f32>;
@group(0) @binding(10) var air_sampler: sampler;

// How much of a sun's light reaches a point `altitude` meters above the ground with the sun `mu`
// up from straight overhead there, per color: 1 overhead, orange and dimmer low, none once the
// world stands in front of the sun's disk.
fn sunlight(altitude: f32, mu: f32) -> vec3<f32> {
    let r = clamp(WORLD_RADIUS + altitude, WORLD_RADIUS, AIR_TOP);
    let ratio = WORLD_RADIUS / r;
    let edge = -sqrt(max(1.0 - ratio * ratio, 0.0));
    let spread = SUN_RADIUS * sqrt(1.0 - edge * edge);
    let shown = smoothstep(edge - spread, edge + spread, mu);
    let m = max(mu, edge);
    let reach = sqrt(AIR_TOP * AIR_TOP - WORLD_RADIUS * WORLD_RADIUS);
    // How far above the ground's tangent plane the point is, along it: as sqrt(r^2 - R^2), but
    // without subtracting two numbers of millions, which f32 keeps only to the meter.
    let h = r - WORLD_RADIUS;
    let rho = sqrt(h * (2.0 * WORLD_RADIUS + h));
    // How far its ray toward the sun goes to the air's top, the square under the root grouped so
    // no two squares of millions are subtracted.
    let d = max(-r * m + sqrt(max((AIR_TOP - r) * (AIR_TOP + r) + r * m * r * m, 0.0)), 0.0);
    let nearest = AIR_TOP - r;
    let farthest = rho + reach;
    let across = clamp((d - nearest) / max(farthest - nearest, 1e-3), 0.0, 1.0);
    let down = clamp(rho / reach, 0.0, 1.0);
    let uv = (vec2<f32>(across, down) * (TABLE_SIZE - 1.0) + 0.5) / TABLE_SIZE;
    return textureSampleLevel(air_table, air_sampler, uv, 0.0).rgb * shown;
}
