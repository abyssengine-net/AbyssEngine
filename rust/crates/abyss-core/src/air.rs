//! Sunlight through the air: how much of a sun's light crosses the air to a point, by the point's
//! height and how high the sun stands over it. A directional light that is a [`crate::sun::Sun`]
//! going Through the Air lights the scene by it, glows and shows its disk by it in a camera's sky,
//! lights the clouds by it, and tints the sky's colors and the fog's (see [`crate::sun`]).
//!
//! # The air
//!
//! The Earth's, 60 km deep around the curved world the clouds also stand on ([`WORLD_RADIUS`]):
//! molecules that scatter blue away more than red (Rayleigh), haze that dims every color alike
//! (Mie), and ozone, which takes some orange and green, with the numbers Bevy's Earth atmosphere
//! uses (bevy_light 0.20.1, `src/atmosphere.rs:202-226`) and the ozone layer and top Bruneton's
//! do ("Precomputed Atmospheric Scattering: a New Implementation", 2017, `atmosphere/demo/demo.cc`:
//! rising from 10 km to 25 km, gone by 40 km). Light crossing more of it - a low sun, through its
//! thickest part - turns orange, red, then dark, and none reaches a point the world itself hides
//! the sun from.
//!
//! # The world's edge in front of the disk
//!
//! A sun sets as its disk does: where the world's edge stands in front of part of it, the share of
//! the disk still showing gives its light, in the light of that part's middle, and once its top has
//! gone down, none. A disk is as wide as its Sun's Disk Size, so a sun drawn wide lights the scene
//! as long as any of it shows, and no narrower than the real sun ([`SUN_RADIUS`]), so one drawn
//! small or not at all still sets over a moment rather than at once. A camera's sky shows each
//! point of a disk in its own light, so a wide one reddens from its bottom up and sinks behind the
//! world's edge.
//!
//! # Relative to the sun straight overhead
//!
//! A light's Color and Illuminance are what it gives with the sun straight overhead, at every
//! height: what crosses to a point is divided by what crosses to it from straight up. So a scene
//! lit at noon looks as it was set, and the air changes it only as the sun goes down.
//!
//! # One table
//!
//! What crosses to a point is a table over the point's height and the cosine of the sun's angle
//! from straight up there, laid out as Bruneton lays out his transmittance (`atmosphere/
//! functions.glsl`, `GetTransmittanceTextureUvFromRMu`), finest toward the horizon, where it
//! changes fastest. It is worked out once, the first time anything asks, and given the GPU the
//! first time a sky or clouds are drawn: the clouds read it at each step of their march, and a sky
//! at each point of a disk (`shaders/air.wesl`).
//!
//! # A camera's sky
//!
//! A Sky's colors are what its developer picked with the sun high. As it goes down, each way the
//! camera looks is tinted by how much sunlight reaches the air it looks through, against how much
//! would with the sun straight overhead, each stretch of that air weighed by how much air there is
//! to scatter light and how much of that light then reaches the camera. So the sky darkens from its
//! lowest air up as the world's shadow climbs, stays lit longest toward where the sun went down,
//! where the far air still sees it over the world's curve, and is dark at night. No light is added:
//! a sky glows toward the sun only by its own glow. The tint is a small table over how high the
//! camera looks and how far around from the sun ([`SkyTint`]), worked out on the CPU for each
//! camera whose sun goes through the air, so drawing the sky reads it and nothing more.

// The table is given the GPU only in a game built with 3D (`crate::render`), for a camera's sky
// and clouds; without it, that half of this file is unused, and not linked.
#![cfg_attr(
    not(feature = "3d"),
    allow(dead_code, reason = "only a 3D camera's sky and clouds read the table on the GPU")
)]

use std::sync::OnceLock;

use bevy_ecs::resource::Resource;
use bevy_math::{DVec3, Vec3};
use bevy_render::render_resource::{
    Extent3d, TextureDataOrder, TextureDescriptor, TextureDimension, TextureFormat, TextureUsages,
    TextureView, TextureViewDescriptor,
};
use bevy_render::renderer::{RenderDevice, RenderQueue};
use bevy_shader::Shader;

/// The world's radius, in meters: the Earth's, so the air and the clouds meet the horizon as a real
/// sky's do.
pub const WORLD_RADIUS: f32 = 6_360_000.0;

/// How far from the world's middle the air ends, in meters: 60 km above the ground, where too
/// little of it is left to matter.
pub const AIR_TOP: f32 = 6_420_000.0;

/// How much light a meter of air at the ground scatters away, per color, red, green and blue: the
/// molecules', which scatter blue most.
const RAYLEIGH: DVec3 = DVec3::new(5.802e-6, 13.558e-6, 33.1e-6);
/// How high the molecules' air thins by e, in meters.
const RAYLEIGH_HEIGHT: f64 = 8_000.0;
/// How much light a meter of haze at the ground takes away, scattered and absorbed, every color
/// alike.
const MIE: f64 = 3.996e-6 + 0.444e-6;
/// How high the haze thins by e, in meters.
const MIE_HEIGHT: f64 = 1_200.0;
/// How much light a meter of ozone at its thickest absorbs, per color.
const OZONE: DVec3 = DVec3::new(0.650e-6, 1.881e-6, 0.085e-6);
/// Where the ozone is thickest, in meters above the ground, and how far above and below that it
/// thins to none.
const OZONE_MIDDLE: f64 = 25_000.0;
const OZONE_REACH: f64 = 15_000.0;

/// How many cosines of the sun's angle from straight up the table has, across.
pub const TABLE_WIDTH: u32 = 128;
/// How many heights the table has, down.
pub const TABLE_HEIGHT: u32 = 32;
/// How many steps the table's light is worked out over, along each ray toward the sun.
const TABLE_STEPS: u32 = 96;

/// Half the real sun's width across, in radians: the narrowest a sun's disk is taken to be as the
/// world's edge comes in front of it, where it is drawn narrower or not at all.
pub const SUN_RADIUS: f32 = 0.004_625;

/// How many heights a camera's sky tint has, from straight down to straight up; an odd number, so
/// one is the horizon.
pub const TINT_ROWS: usize = 13;
/// How many angles around from the sun a camera's sky tint has, from toward it to away from it.
pub const TINT_COLUMNS: usize = 6;
/// How many steps each of a sky tint's rays is weighed over.
const TINT_STEPS: u32 = 16;

/// How much light each meter of air at height `h` above the ground takes away, per color.
fn extinction(h: f64) -> DVec3 {
    let rayleigh = (-h / RAYLEIGH_HEIGHT).exp();
    let mie = (-h / MIE_HEIGHT).exp();
    let ozone = (1.0 - (h - OZONE_MIDDLE).abs() / OZONE_REACH).max(0.0);
    RAYLEIGH * rayleigh + DVec3::splat(MIE * mie) + OZONE * ozone
}

/// How far up the ground a ray tangent to the world stays inside the air: the most a ray from the
/// ground travels to the top, in meters.
fn reach() -> f64 {
    let (top, ground) = (f64::from(AIR_TOP), f64::from(WORLD_RADIUS));
    (top * top - ground * ground).sqrt()
}

/// How far a ray from `r` meters from the world's middle, rising `mu` per meter, goes before it
/// leaves the air.
fn to_top(r: f64, mu: f64) -> f64 {
    let top = f64::from(AIR_TOP);
    (-r * mu + (r * r * (mu * mu - 1.0) + top * top).max(0.0).sqrt()).max(0.0)
}

/// Where in the table, 0 to 1 across and down, a point `r` meters from the world's middle looking
/// up `mu` falls: Bruneton's `GetTransmittanceTextureUvFromRMu`, before its half texels.
fn table_place(r: f64, mu: f64) -> (f64, f64) {
    let ground = f64::from(WORLD_RADIUS);
    let reach = reach();
    let rho = (r * r - ground * ground).max(0.0).sqrt();
    let d = to_top(r, mu);
    let (nearest, farthest) = (f64::from(AIR_TOP) - r, rho + reach);
    let across = if farthest > nearest { (d - nearest) / (farthest - nearest) } else { 0.0 };
    (across.clamp(0.0, 1.0), (rho / reach).clamp(0.0, 1.0))
}

/// The point and the way it looks that the table's place `(across, down)` stands for, as
/// [`table_place`] finds it: `r` meters from the world's middle, and the cosine of its angle from
/// straight up.
fn place_of(across: f64, down: f64) -> (f64, f64) {
    let ground = f64::from(WORLD_RADIUS);
    let reach = reach();
    let rho = reach * down;
    let r = (rho * rho + ground * ground).sqrt();
    let (nearest, farthest) = (f64::from(AIR_TOP) - r, rho + reach);
    let d = nearest + across * (farthest - nearest);
    let mu = if d <= 0.0 { 1.0 } else { (reach * reach - rho * rho - d * d) / (2.0 * r * d) };
    (r, mu.clamp(-1.0, 1.0))
}

/// How much light crosses the air from its top to a point `r` meters from the world's middle,
/// coming from `mu` up, per color, by the light it loses on the way.
fn crossing(r: f64, mu: f64) -> DVec3 {
    let ground = f64::from(WORLD_RADIUS);
    let length = to_top(r, mu);
    let step = length / f64::from(TABLE_STEPS);
    let mut depth = DVec3::ZERO;
    for i in 0..TABLE_STEPS {
        let t = (f64::from(i) + 0.5) * step;
        let h = (r * r + t * t + 2.0 * r * mu * t).sqrt() - ground;
        depth += extinction(h) * step;
    }
    (-depth).exp()
}

/// The table: what crosses to each of its places, divided by what crosses to the same height from
/// straight up, row by row from the ground, red, green and blue.
pub struct AirTable {
    texels: Vec<[f32; 3]>,
}

impl AirTable {
    fn work_out() -> Self {
        let (width, height) = (TABLE_WIDTH as usize, TABLE_HEIGHT as usize);
        let mut texels = Vec::with_capacity(width * height);
        for row in 0..height {
            let down = row as f64 / (height - 1) as f64;
            let overhead = crossing(place_of(0.0, down).0, 1.0);
            for column in 0..width {
                let (r, mu) = place_of(column as f64 / (width - 1) as f64, down);
                let relative = crossing(r, mu) / overhead.max(DVec3::splat(1e-30));
                texels.push(relative.as_vec3().min(Vec3::ONE).to_array());
            }
        }
        Self { texels }
    }

    /// The table's texels, row by row from the ground.
    pub fn texels(&self) -> &[[f32; 3]] {
        &self.texels
    }

    /// What crosses to a point `r` meters from the world's middle from `mu` up, against what would
    /// from straight up, read from the table between its texels; `mu` no lower than the world's edge.
    fn read(&self, r: f64, mu: f64) -> Vec3 {
        let (across, down) = table_place(r, mu);
        let x = across * f64::from(TABLE_WIDTH - 1);
        let y = down * f64::from(TABLE_HEIGHT - 1);
        let (x0, y0) = (x.floor() as usize, y.floor() as usize);
        let (x1, y1) =
            ((x0 + 1).min(TABLE_WIDTH as usize - 1), (y0 + 1).min(TABLE_HEIGHT as usize - 1));
        let (fx, fy) = ((x - x0 as f64) as f32, (y - y0 as f64) as f32);
        let at = |x: usize, y: usize| Vec3::from(self.texels[y * TABLE_WIDTH as usize + x]);
        let near = at(x0, y0).lerp(at(x1, y0), fx);
        let far = at(x0, y1).lerp(at(x1, y1), fx);
        near.lerp(far, fy)
    }
}

/// The table, worked out the first time it is asked for.
pub fn table() -> &'static AirTable {
    static TABLE: OnceLock<AirTable> = OnceLock::new();
    TABLE.get_or_init(AirTable::work_out)
}

/// How far from the world's middle a point `altitude` meters above the ground is, kept within the
/// air: what the table covers.
fn within_air(altitude: f32) -> f64 {
    let (ground, top) = (f64::from(WORLD_RADIUS), f64::from(AIR_TOP));
    (ground + f64::from(altitude)).clamp(ground, top)
}

/// Where the world's edge stands seen from `r` meters from its middle, as the cosine of its angle
/// from straight up: at the horizon from the ground, lower from higher up.
fn edge_of(r: f64) -> f64 {
    let ground = f64::from(WORLD_RADIUS);
    -(r * r - ground * ground).max(0.0).sqrt() / r
}

/// How much of a sun's light reaches a point `altitude` meters above the ground with its disk's
/// middle `mu` up from straight overhead there (the cosine of its angle from straight up), the disk
/// `radius` radians from its middle to its rim, per color, against what reaches it with the sun
/// straight overhead: 1 overhead, orange and dimmer low, the share of the disk the world's edge
/// leaves showing as it comes in front, and none once all of it is behind. A disk narrower than
/// the real sun is taken as the real sun ([`SUN_RADIUS`]); see the module's notes.
pub fn sunlight(altitude: f32, mu: f32, radius: f32) -> Vec3 {
    let r = within_air(altitude);
    let edge = edge_of(r);
    let radius = f64::from(radius.max(SUN_RADIUS));
    let mu = f64::from(mu).clamp(-1.0, 1.0);
    // Angles from straight up, of the disk's middle and of the world's edge.
    let (middle, edge_angle) = (mu.acos(), edge.acos());
    // How far above the world's edge the disk's middle stands, in radii: -1 or less all behind it,
    // 1 or more all clear of it.
    let above = ((edge_angle - middle) / radius).clamp(-1.0, 1.0);
    if above <= -1.0 {
        return Vec3::ZERO;
    }
    // The share of a disk showing over a line `above` radii below its middle: all but the circle's
    // segment under the line.
    let shown = 1.0 - (above.acos() - above * (1.0 - above * above).sqrt()) / std::f64::consts::PI;
    // What shows is lit as its middle is, halfway from the world's edge up to the disk's top.
    let seen = if above >= 1.0 { mu } else { ((edge_angle + middle - radius) * 0.5).cos() };
    table().read(r, seen.max(edge)) * shown as f32
}

/// How a camera's sky is tinted, its sun going through the air: for each of [`TINT_ROWS`] heights
/// the camera looks, from straight down to straight up, finest at the horizon, and each of
/// [`TINT_COLUMNS`] angles around from the sun, from toward it to away from it, the sunlight
/// reaching the air it looks through against the sun straight overhead's; and what the clouds'
/// light around them and the fog take from it.
#[derive(Debug, Clone, PartialEq)]
pub struct SkyTint {
    /// Row by row from straight down, each row from toward the sun to away from it.
    pub cells: [Vec3; TINT_ROWS * TINT_COLUMNS],
    /// Straight up.
    pub zenith: Vec3,
    /// At the horizon, all the way around.
    pub horizon: Vec3,
}

impl SkyTint {
    /// No tint: the sky as its colors say.
    pub const NONE: Self = Self {
        cells: [Vec3::ONE; TINT_ROWS * TINT_COLUMNS],
        zenith: Vec3::ONE,
        horizon: Vec3::ONE,
    };
}

/// The sine of the height a sky tint's row `row` looks at: from -1 straight down to 1 straight up,
/// its square root spaced evenly, so the rows are closest at the horizon.
pub fn tint_row_sine(row: usize) -> f32 {
    let s = 2.0 * row as f32 / (TINT_ROWS - 1) as f32 - 1.0;
    s * s.abs()
}

/// How far around from the sun a sky tint's column `column` looks, in radians: 0 toward it, pi away.
pub fn tint_column_angle(column: usize) -> f32 {
    std::f32::consts::PI * column as f32 / (TINT_COLUMNS - 1) as f32
}

/// How a camera `altitude` meters above the ground sees its sky tinted, its sun `toward` the sun,
/// its disk `radius` radians from its middle to its rim.
pub fn sky_tint(toward: Vec3, altitude: f32, radius: f32) -> SkyTint {
    let toward = toward.normalize_or(Vec3::Y);
    // The sun, turned to stand toward +X: what matters is how far around from it a ray looks.
    let sun = DVec3::new(f64::from(toward.x.hypot(toward.z)), f64::from(toward.y), 0.0);
    let mut cells = [Vec3::ONE; TINT_ROWS * TINT_COLUMNS];
    for row in 0..TINT_ROWS {
        let sine = f64::from(tint_row_sine(row));
        let cosine = (1.0 - sine * sine).max(0.0).sqrt();
        for column in 0..TINT_COLUMNS {
            let around = f64::from(tint_column_angle(column));
            let ray = DVec3::new(cosine * around.cos(), sine, cosine * around.sin());
            cells[row * TINT_COLUMNS + column] = ray_tint(ray, sun, altitude, radius);
        }
    }
    let middle = TINT_ROWS / 2;
    let horizon = (0..TINT_COLUMNS)
        .map(|column| {
            // Each column stands for the angles halfway to its neighbors, the two ends half that.
            let share = if column == 0 || column == TINT_COLUMNS - 1 { 0.5 } else { 1.0 };
            cells[middle * TINT_COLUMNS + column] * share
        })
        .sum::<Vec3>()
        / (TINT_COLUMNS - 1) as f32;
    SkyTint { cells, zenith: cells[(TINT_ROWS - 1) * TINT_COLUMNS], horizon }
}

/// The tint of the sky a camera `altitude` meters up sees along `ray`, its sun `sun` with a disk
/// `radius` radians wide each side: the sunlight reaching each stretch of the air along it,
/// weighed by the air there and how much of its light reaches the camera, against the sun straight
/// overhead's, which is all of it. Where the ray meets the ground, the ground counts as much as a
/// whole column of air above it.
fn ray_tint(ray: DVec3, sun: DVec3, altitude: f32, radius: f32) -> Vec3 {
    let (ground, top) = (f64::from(WORLD_RADIUS), f64::from(AIR_TOP));
    let r = (ground + f64::from(altitude).max(0.0)).min(top - 1.0);
    let mu = ray.y;
    let meets_ground = mu < 0.0 && r * r * (mu * mu - 1.0) + ground * ground >= 0.0;
    let length = if meets_ground {
        -r * mu - (r * r * (mu * mu - 1.0) + ground * ground).max(0.0).sqrt()
    } else {
        to_top(r, mu)
    };
    let origin = DVec3::new(0.0, r, 0.0);
    let steps = f64::from(TINT_STEPS);
    let mut depth = DVec3::ZERO;
    let mut lit = DVec3::ZERO;
    let mut weight = DVec3::ZERO;
    for i in 0..TINT_STEPS {
        // Steps lengthening as squares do: most of a long ray's air is close to the camera.
        let (from, to) = ((f64::from(i) / steps).powi(2), (f64::from(i + 1) / steps).powi(2));
        let stride = (to - from) * length;
        let at = origin + ray * ((from + to) * 0.5 * length);
        let distance = at.length();
        let h = distance - ground;
        let through = extinction(h) * stride;
        let seen = (-(depth + through * 0.5)).exp();
        let here = seen * (-h / RAYLEIGH_HEIGHT).exp() * stride;
        let sunlit = sunlight(h as f32, (at / distance).dot(sun) as f32, radius).as_dvec3();
        lit += here * sunlit;
        weight += here;
        depth += through;
    }
    if meets_ground {
        let at = origin + ray * length;
        let here = (-depth).exp() * RAYLEIGH_HEIGHT;
        let sunlit = sunlight(0.0, (at / at.length()).dot(sun) as f32, radius).as_dvec3();
        lit += here * sunlit;
        weight += here;
    }
    (lit / weight.max(DVec3::splat(1e-30))).as_vec3()
}

/// A half float's bits for `value`, for the table the GPU reads: a value from 0 to 1, rounded to
/// the nearest, those too small for a half float's normal numbers kept as its subnormal ones.
pub fn half_bits(value: f32) -> u16 {
    let value = value.clamp(0.0, 65504.0);
    let bits = value.to_bits();
    let exponent = ((bits >> 23) & 0xff) as i32 - 127 + 15;
    let mantissa = bits & 0x7f_ffff;
    if exponent <= 0 {
        // Subnormal: the mantissa with its leading one, shifted down to where the half keeps it.
        if exponent < -10 {
            return 0;
        }
        let full = mantissa | 0x80_0000;
        let shift = (14 - exponent) as u32;
        let rounded = (full + (1 << (shift - 1))) >> shift;
        return rounded as u16;
    }
    let rounded = (mantissa + 0x1000) >> 13;
    // A mantissa rounded up past its top carries into the exponent, as the bits are laid out.
    (((exponent as u32) << 10) + rounded) as u16
}

/// The module that reads the table on the GPU, `abyss_core::air`: its `sunlight` is
/// [`sunlight`], and its `point_sunlight` the light of one point of a disk, from the table bound
/// at 9 and a sampler clamped to its edges at 10.
pub(crate) const SHADER: bevy_asset::Handle<Shader> =
    bevy_asset::uuid_handle!("ec59d5ba-1871-4f8c-9c90-de551f1b1b09");
pub(crate) const SHADER_SOURCE: &str = include_str!("air/shaders/air.wesl");
pub(crate) const SHADER_PATH: &str = "embedded://abyss_core/air.wesl";

/// The table on the GPU, in the render world, made the first time a sky or clouds are bound: as
/// `shaders/air.wesl` reads it.
#[derive(Resource, Default)]
pub(crate) struct AirTableTexture(Option<TextureView>);

impl AirTableTexture {
    /// The table, made now if it was not yet.
    pub(crate) fn view(&mut self, device: &RenderDevice, queue: &RenderQueue) -> &TextureView {
        self.0.get_or_insert_with(|| table_texture(device, queue))
    }
}

/// The table on the GPU, as `shaders/air.wesl` reads it: half floats, red, green and blue, and an
/// alpha of 1 it does not read.
fn table_texture(device: &RenderDevice, queue: &RenderQueue) -> TextureView {
    let data: Vec<u8> = table()
        .texels()
        .iter()
        .flat_map(|&[red, green, blue]| [red, green, blue, 1.0])
        .flat_map(|value| half_bits(value).to_le_bytes())
        .collect();
    let texture = device.create_texture_with_data(
        queue,
        &TextureDescriptor {
            label: Some("abyss_air_table"),
            size: Extent3d { width: TABLE_WIDTH, height: TABLE_HEIGHT, depth_or_array_layers: 1 },
            mip_level_count: 1,
            sample_count: 1,
            dimension: TextureDimension::D2,
            format: TextureFormat::Rgba16Float,
            usage: TextureUsages::TEXTURE_BINDING | TextureUsages::COPY_DST,
            view_formats: &[],
        },
        TextureDataOrder::LayerMajor,
        &data,
    );
    texture.create_view(&TextureViewDescriptor::default())
}

#[cfg(test)]
mod tests;
