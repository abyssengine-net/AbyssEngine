//! Sunlight through the air: all of it with the sun overhead, orange and dimmer as it goes down,
//! none once the world hides it, later for air higher up; a camera's sky as its colors say with the
//! sun high, darkening from its lowest air as the sun sets, lit longest toward it, dark at night;
//! and the table the GPU reads as half floats.

use bevy_math::Vec3;

use super::{
    AIR_TOP, SkyTint, TABLE_HEIGHT, TABLE_WIDTH, TINT_COLUMNS, TINT_ROWS, WORLD_RADIUS, half_bits,
    sky_tint, sunlight, table, tint_column_angle, tint_row_sine,
};

/// The cosine of the sun's angle from straight up, standing `degrees` above the horizon.
fn up(degrees: f32) -> f32 {
    degrees.to_radians().sin()
}

fn close(a: Vec3, b: Vec3, within: f32) -> bool {
    (a - b).abs().max_element() <= within
}

/// With the sun straight overhead all of its light reaches the ground, and every height above it.
#[test]
fn the_sun_overhead_gives_all_its_light() {
    for altitude in [0.0, 1_500.0, 4_000.0, 20_000.0, 70_000.0] {
        assert!(close(sunlight(altitude, 1.0), Vec3::ONE, 1e-4), "{altitude} m");
    }
    assert_eq!(table().texels().len(), (TABLE_WIDTH * TABLE_HEIGHT) as usize);
}

/// As the sun goes down its light dims and turns orange - blue goes first, red last - and at the
/// horizon little is left but red; a little high it is nearly white.
#[test]
fn a_low_sun_is_orange_and_dim() {
    let high = sunlight(0.0, up(60.0));
    assert!(high.min_element() > 0.85 && high.x > high.z, "{high}");

    let mut last = high;
    for degrees in [30.0, 10.0, 5.0, 2.0, 0.5] {
        let now = sunlight(0.0, up(degrees));
        assert!(
            now.x > now.y && now.y > now.z,
            "{degrees} degrees up: {now}, red over green over blue"
        );
        assert!(now.x < last.x && now.z < last.z, "{degrees} degrees up: dimmer than {last}");
        last = now;
    }
    let five = sunlight(0.0, up(5.0));
    assert!(five.x > 0.4 && five.z < 0.25, "five degrees up, orange: {five}");
    let setting = sunlight(0.0, up(0.5));
    assert!(setting.x < 0.35 && setting.z < 0.01, "setting, red and dim: {setting}");
}

/// Once the world's edge stands in front of the sun's disk no light reaches the ground; across
/// the disk's width, a share of it; and air high up still sees the sun after the ground does not,
/// the higher the longer, as high clouds stay lit after sunset.
#[test]
fn the_world_hides_a_sun_below_its_edge() {
    assert_eq!(sunlight(0.0, up(-0.5)), Vec3::ZERO);
    assert_eq!(sunlight(0.0, up(-30.0)), Vec3::ZERO);
    let half = sunlight(0.0, 0.0).x;
    let above = sunlight(0.0, up(0.3)).x;
    assert!(half > 0.0 && half < above, "half the disk shows: {half} under {above}");

    let at = |altitude: f32| sunlight(altitude, up(-1.5)).x;
    assert_eq!(at(1_000.0), 0.0, "the world's edge from 1 km is only 1 degree down");
    assert!(at(4_000.0) > 0.0, "from 4 km it is 2 degrees down");
    assert!(at(8_000.0) > at(4_000.0), "and higher air crosses less of it");
    assert_eq!(sunlight(4_000.0, up(-4.0)), Vec3::ZERO, "until the sun is further down");
}

/// Above the air nothing is lost; below the ground, what the ground is given.
#[test]
fn heights_beyond_the_air_are_kept_inside_it() {
    assert_eq!(
        sunlight(AIR_TOP - WORLD_RADIUS + 10_000.0, up(-2.0)),
        sunlight(AIR_TOP - WORLD_RADIUS, up(-2.0))
    );
    assert_eq!(sunlight(-50.0, up(20.0)), sunlight(0.0, up(20.0)));
}

/// With the sun straight overhead the sky is as its colors say everywhere, and so the clouds'
/// light around them and the fog.
#[test]
fn a_sky_under_the_sun_overhead_is_as_its_colors_say() {
    let tint = sky_tint(Vec3::Y, 1.0);
    for (at, cell) in tint.cells.iter().enumerate() {
        assert!(close(*cell, Vec3::ONE, 1e-3), "cell {at}: {cell}");
    }
    assert!(close(tint.zenith, Vec3::ONE, 1e-3) && close(tint.horizon, Vec3::ONE, 1e-3));
    assert_eq!(SkyTint::NONE.cells, [Vec3::ONE; TINT_ROWS * TINT_COLUMNS]);
}

/// The rows run from straight down to straight up, closest at the horizon, which one of them is;
/// the columns from toward the sun to away from it.
#[test]
fn a_tints_rows_and_columns_are_where_they_say() {
    assert_eq!(
        (tint_row_sine(0), tint_row_sine(TINT_ROWS / 2), tint_row_sine(TINT_ROWS - 1)),
        (-1.0, 0.0, 1.0)
    );
    let near = tint_row_sine(TINT_ROWS / 2 + 1);
    let far = tint_row_sine(TINT_ROWS - 1) - tint_row_sine(TINT_ROWS - 2);
    assert!(near < far, "{near} from the horizon, {far} from the top");
    assert_eq!(tint_column_angle(0), 0.0);
    assert!((tint_column_angle(TINT_COLUMNS - 1) - std::f32::consts::PI).abs() < 1e-6);
}

/// As the sun goes down the sky darkens and warms; once it has set, the sky over where it went
/// down stays lit longer than the sky opposite, where the world's shadow rises first; and at night
/// it is dark.
#[test]
fn a_sky_darkens_as_its_sun_sets() {
    let toward =
        |degrees: f32| Vec3::new(degrees.to_radians().cos(), degrees.to_radians().sin(), 0.0);
    let cell = |tint: &SkyTint, row: usize, column: usize| tint.cells[row * TINT_COLUMNS + column];
    let horizon = TINT_ROWS / 2;

    let day = sky_tint(toward(45.0), 1.0);
    assert!(
        day.zenith.min_element() > 0.8,
        "a high sun leaves the sky much as it is: {}",
        day.zenith
    );

    let low = sky_tint(toward(3.0), 1.0);
    assert!(
        low.zenith.x > low.zenith.z && low.zenith.z < day.zenith.z,
        "warmer, darker: {}",
        low.zenith
    );

    let dusk = sky_tint(toward(-3.0), 1.0);
    let sunward = cell(&dusk, horizon + 1, 0);
    let away = cell(&dusk, horizon + 1, TINT_COLUMNS - 1);
    assert!(sunward.x > away.x * 1.5, "toward where it set {sunward}, away {away}");
    assert!(dusk.zenith.max_element() < low.zenith.max_element(), "{}", dusk.zenith);

    let night = sky_tint(toward(-20.0), 1.0);
    assert!(night.zenith.max_element() < 1e-3 && night.horizon.max_element() < 1e-3, "{night:?}");
}

/// The table's numbers become the half floats the GPU reads: exact where a half float holds them,
/// and the smallest kept rather than lost.
#[test]
fn the_tables_numbers_become_half_floats() {
    assert_eq!(half_bits(0.0), 0);
    assert_eq!(half_bits(1.0), 0x3c00);
    assert_eq!(half_bits(0.5), 0x3800);
    assert_eq!(half_bits(0.25 + 0.25 / 1024.0), 0x3401);
    assert_eq!(half_bits(2.0f32.powi(-14)), 0x0400, "the smallest normal");
    assert_eq!(half_bits(2.0f32.powi(-24)), 0x0001, "the smallest subnormal");
    assert_eq!(half_bits(3.0 * 2.0f32.powi(-16)), 0x0300);
    assert_eq!(half_bits(-1.0), 0, "nothing below none");
}

/// The GPU reads the table over the same world, air and sun as the CPU does, and the table's size.
#[cfg(feature = "clouds")]
#[test]
fn the_gpu_reads_the_table_as_the_cpu_does() {
    let (width, height) = (TABLE_WIDTH as f32, TABLE_HEIGHT as f32);
    for line in [
        format!("const WORLD_RADIUS: f32 = {WORLD_RADIUS:.1};"),
        format!("const AIR_TOP: f32 = {AIR_TOP:.1};"),
        format!("const TABLE_SIZE: vec2<f32> = vec2<f32>({width:.1}, {height:.1});"),
        format!("const SUN_RADIUS: f32 = {};", super::SUN_RADIUS),
    ] {
        assert!(super::SHADER_SOURCE.contains(&line), "{line}");
    }
}
