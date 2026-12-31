//! A camera's sky: told and read back as a game gives it, nothing written where it is so already,
//! refused where it cannot be drawn; what its shader is given - its colors in linear light, the
//! glow times its alpha, the lights its camera sees as the air leaves them, the disk of each that
//! is a sun and the air's tint - its fog tinted as its horizon is, and the shader itself, composed
//! for each way a camera maps its colors.

use bevy_camera::Camera3d;
use bevy_color::{Alpha, Color, ColorToComponents, LinearRgba, Luminance};
use bevy_ecs::change_detection::DetectChanges;
use bevy_ecs::entity::Entity;
use bevy_math::{Mat3, Quat, Vec3, Vec4};
use bevy_transform::components::Transform;

use bevy_ecs::system::RunSystemOnce;
use bevy_pbr::DistanceFog;

use super::lights::{Body, Seen, SeenLight, SkyLight};
use super::{
    COMMON_SOURCE, CameraSky, DRAW_SOURCE, LIGHTS, MOON_SOURCE, STARS_SOURCE, SUNS_SOURCE, Sky,
    SkyAir, SkyFog, set_sky, sky_air_of, sky_fog, sky_of, tint_fog, uniform_of,
};
use crate::air::{SkyTint, TINT_COLUMNS, TINT_ROWS};
use crate::error::AbyssError;
use crate::moon::Moon;
use crate::sun::Sun;
use crate::world::{AbyssWorld, WorldSetup};

fn world() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

fn camera(world: &mut AbyssWorld) -> Entity {
    world.bevy_world_mut().spawn(Camera3d::default()).id()
}

/// A day's sky, glowing warm toward the sun.
fn day() -> CameraSky {
    CameraSky {
        top: [0.3, 0.5, 0.9, 1.0],
        horizon: [0.7, 0.8, 0.95, 1.0],
        bottom: [0.2, 0.25, 0.3, 1.0],
        sun_color: [1.0, 0.85, 0.6, 0.4],
        sun_exponent: 12.0,
        horizon_reach: 50.0,
        night: [0.2, 0.25, 0.35, 1.0],
        stars: 1.5,
    }
}

fn near(a: &CameraSky, b: &CameraSky) -> bool {
    let numbers = |sky: &CameraSky| {
        let mut all = Vec::new();
        all.extend(sky.top);
        all.extend(sky.horizon);
        all.extend(sky.bottom);
        all.extend(sky.sun_color);
        all.extend(sky.night);
        all.extend([sky.sun_exponent, sky.horizon_reach, sky.stars]);
        all
    };
    numbers(a).iter().zip(numbers(b)).all(|(x, y)| (x - y).abs() < 1e-5)
}

/// A camera starts with no sky; told one it has it, read back as told; told it again nothing is
/// written; and taken away, it has none.
#[test]
fn a_camera_has_the_sky_it_is_told() {
    let mut world = world();
    let camera = camera(&mut world);
    let bevy = world.bevy_world_mut();
    assert_eq!(sky_of(bevy, camera).unwrap(), None);

    set_sky(bevy, camera, Some(&day())).unwrap();
    assert!(near(&sky_of(bevy, camera).unwrap().unwrap(), &day()));
    let sky = bevy.get::<Sky>(camera).unwrap();
    assert_eq!(sky.horizon, Color::srgb(0.7, 0.8, 0.95));
    assert_eq!(sky.sun_color, Color::srgba(1.0, 0.85, 0.6, 0.4));

    let told = bevy.entity(camera).get_ref::<Sky>().unwrap().last_changed();
    bevy.increment_change_tick();
    set_sky(bevy, camera, Some(&day())).unwrap();
    assert_eq!(bevy.entity(camera).get_ref::<Sky>().unwrap().last_changed(), told, "told it again");

    let dusk = CameraSky { horizon: [0.95, 0.55, 0.35, 1.0], ..day() };
    set_sky(bevy, camera, Some(&dusk)).unwrap();
    assert!(near(&sky_of(bevy, camera).unwrap().unwrap(), &dusk));

    set_sky(bevy, camera, None).unwrap();
    assert_eq!(sky_of(bevy, camera).unwrap(), None);
    assert!(bevy.get::<Sky>(camera).is_none());
}

/// A sky whose horizon reaches less than a degree or past straight up, whose glow's exponent is
/// below 1, whose stars are less bright than none, or with a number that is not one, is refused, and the sky left as it was; and an entity
/// that is no camera has none and is given none.
#[test]
fn a_sky_that_cannot_be_drawn_is_refused() {
    let mut world = world();
    let camera = camera(&mut world);
    let bevy = world.bevy_world_mut();
    set_sky(bevy, camera, Some(&day())).unwrap();

    let refused = [
        CameraSky { horizon_reach: 0.5, ..day() },
        CameraSky { horizon_reach: 91.0, ..day() },
        CameraSky { sun_exponent: 0.5, ..day() },
        CameraSky { top: [f32::NAN, 0.0, 0.0, 1.0], ..day() },
        CameraSky { sun_color: [1.0, 1.0, 1.0, f32::INFINITY], ..day() },
        CameraSky { night: [0.1, f32::NAN, 0.1, 1.0], ..day() },
        CameraSky { stars: -0.5, ..day() },
        CameraSky { stars: f32::NAN, ..day() },
    ];
    for sky in refused {
        let result = set_sky(bevy, camera, Some(&sky));
        assert!(matches!(result, Err(AbyssError::InvalidSky(_))), "{sky:?}: {result:?}");
    }
    assert!(near(&sky_of(bevy, camera).unwrap().unwrap(), &day()), "left as it was");

    let plain = bevy.spawn(Transform::default()).id();
    assert!(matches!(sky_of(bevy, plain), Err(AbyssError::InvalidSky(_))));
    assert!(matches!(set_sky(bevy, plain, Some(&day())), Err(AbyssError::InvalidSky(_))));
    assert!(bevy.get::<Sky>(plain).is_none());
}

/// The shader is given the sky's colors in linear light, the glow's color times its alpha, the
/// horizon's reach in radians, the glow's exponent and how many lights it glows toward, the first
/// four, each toward it, its color times its illuminance as the air leaves it and before, and its
/// disk where it is a sun: half its size in radians, its brightness and its glare, kept within what
/// a game may ask for, and whether it goes through the air; where it is a moon, its disk's size,
/// whether it goes through the air, its color times its brightness and how it is turned; the air's
/// tint, toward its sun, where one goes through the air; and the stars turned and the moons lit as
/// the brightest sun is turned and lies.
#[test]
fn a_skys_shader_is_given_its_colors_in_linear_light_and_the_lights() {
    let sky = Sky {
        top: Color::srgb(0.3, 0.5, 0.9),
        horizon: Color::srgb(0.7, 0.8, 0.95),
        bottom: Color::srgb(0.2, 0.25, 0.3),
        horizon_reach: 30.0,
        sun_color: Color::srgba(1.0, 0.5, 0.25, 0.5),
        sun_exponent: 16.0,
        night: Color::srgb(0.2, 0.25, 0.35),
        stars: 2.0,
    };
    let light = |x: f32| SeenLight {
        toward: Vec3::new(x, 2.0, 0.0),
        source: Vec3::new(1.0, 0.5, 0.25) * 2_000.0,
        body: match x as u32 {
            1 => Body::Sun(Sun {
                disk_size: 2.0,
                disk_brightness: 3.0,
                glare: 0.5,
                through_the_air: true,
                shafts: 1.0,
            }),
            2 => Body::Sun(Sun {
                disk_size: 200.0,
                disk_brightness: -1.0,
                glare: -2.0,
                through_the_air: false,
                shafts: 0.0,
            }),
            3 => Body::Moon(Moon {
                disk_size: 1.0,
                disk_brightness: 2.0,
                color: Color::linear_rgb(0.25, 0.5, 1.0),
                through_the_air: true,
            }),
            _ => Body::Plain,
        },
        air: if x as u32 == 1 { Vec3::new(0.5, 0.25, 1.0) } else { Vec3::ONE },
        turn: Quat::from_rotation_z(0.1 * x),
    };
    let mut tint = SkyTint::NONE;
    tint.cells[7] = Vec3::new(0.25, 0.5, 0.75);
    let turned = Quat::from_rotation_x(-0.7) * Quat::from_rotation_y(0.4);
    let sun = SkyLight {
        toward: Vec3::new(1.0, 2.0, 0.0),
        turn: turned,
        light: Vec3::ONE,
        body: Body::Sun(Sun::default()),
    };
    let air = Some((Vec3::new(0.0, 0.0, 3.0), &tint));
    let seen = Seen { lights: (0..6).map(|i| light(i as f32)).collect(), sun: Some(sun) };
    let uniform = uniform_of(&sky, &seen, air);

    let linear = |color: Color| LinearRgba::from(color).to_vec4().truncate().extend(1.0);
    assert_eq!(uniform.top, linear(sky.top));
    assert_eq!(uniform.horizon, linear(sky.horizon));
    assert_eq!(uniform.bottom, linear(sky.bottom));
    let sun = LinearRgba::from(sky.sun_color);
    assert!((uniform.glow - Vec4::new(sun.red, sun.green, sun.blue, 0.0) * 0.5).length() < 1e-6);
    assert!((uniform.shape.x - 30f32.to_radians()).abs() < 1e-6);
    assert_eq!((uniform.shape.y, uniform.shape.z), (16.0, LIGHTS as f32));

    assert_eq!(uniform.toward[0], Vec4::new(0.0, 1.0, 0.0, 0.0), "toward it, of length one");
    assert!((uniform.toward[3] - Vec3::new(3.0, 2.0, 0.0).normalize().extend(0.0)).length() < 1e-6);
    assert_eq!(uniform.light[1], Vec4::new(1_000.0, 250.0, 500.0, 0.0), "as the air leaves it");
    assert_eq!(uniform.light[2], Vec4::new(2_000.0, 1_000.0, 500.0, 0.0));
    assert_eq!(uniform.source[1], Vec4::new(2_000.0, 1_000.0, 500.0, 0.0), "before the air");
    assert_eq!(uniform.disk[0], Vec4::ZERO, "no sun, no disk");
    assert!((uniform.disk[1] - Vec4::new(1f32.to_radians(), 3.0, 0.5, 1.0)).length() < 1e-6);
    assert!((uniform.disk[2] - Vec4::new(45f32.to_radians(), 0.0, 0.0, 0.0)).length() < 1e-6);
    assert!((uniform.disk[3] - Vec4::new(0.5f32.to_radians(), 0.0, 0.0, 1.0)).length() < 1e-6);
    let own = Vec4::new(0.5, 1.0, 2.0, 1.0);
    assert_eq!(uniform.moon[3], own, "its own color twice as bright, never the light's");
    assert_eq!(uniform.moon[0..3], [Vec4::ZERO; 3], "no moons");
    let moon_turn = Quat::from_vec4(uniform.moon_turn[3]);
    assert!((moon_turn * (light(3.0).turn * Vec3::X) - Vec3::X).length() < 1e-5, "turned back");
    let toward_sun = Vec3::new(1.0, 2.0, 0.0).normalize();
    assert!((uniform.moon_sun - toward_sun.extend(1.0)).length() < 1e-6, "lit from the sun");

    assert_eq!(uniform.air, Vec4::new(0.0, 0.0, 1.0, 1.0), "toward the air's sun");
    assert_eq!(uniform.tint[7], Vec4::new(0.25, 0.5, 0.75, 1.0));
    assert_eq!(uniform.tint[8], Vec4::ONE);
    let night = LinearRgba::from(sky.night);
    assert_eq!(uniform.night, Vec4::new(night.red, night.green, night.blue, 0.0), "linear");
    assert_eq!(uniform.stars, Vec4::new(2.0, 0.0, 0.0, 0.0));
    let [x, y, z] = uniform.star_turn.map(|column| column.truncate());
    let among = Mat3::from_cols(x, y, z);
    for way in [Vec3::X, Vec3::Y, Vec3::new(0.3, -0.5, 0.8).normalize()] {
        assert!((among * (turned * way) - way).length() < 1e-5, "{way} turned back");
    }

    let starless = Sky { stars: -1.0, ..sky };
    let unlit = uniform_of(&starless, &Seen::default(), None);
    assert_eq!(unlit.moon_sun, Vec4::ZERO, "no sun, full moons");
    assert_eq!(unlit.stars.x, 0.0, "no less than none");
    assert_eq!(unlit.star_turn.map(|column| column.truncate()), [Vec3::X, Vec3::Y, Vec3::Z]);
    assert_eq!(unlit.shape.z, 0.0);
    assert_eq!(unlit.light, [Vec4::ZERO; LIGHTS]);
    assert_eq!(unlit.disk, [Vec4::ZERO; LIGHTS]);
    assert_eq!(unlit.air.w, 0.0, "no air, no tint");
    assert_eq!(unlit.tint, [Vec4::ONE; TINT_ROWS * TINT_COLUMNS]);
}

/// No tint of the air leaves less of a sky's colors than its night, each color on its own: the
/// light around its clouds and its fog keep the night's tint after sunset, and the day's is left
/// as it is.
#[test]
fn the_air_leaves_no_less_of_a_skys_colors_than_its_night() {
    let sky = Sky { night: Color::srgb(0.2, 0.25, 0.35), ..Sky::default() };
    let night = LinearRgba::from(sky.night).to_vec3();

    let mut dark = SkyTint::NONE;
    dark.zenith = Vec3::ZERO;
    dark.horizon = Vec3::new(0.5, night.y * 0.5, 0.0);
    let air = sky_air_of(&sky, &dark);
    assert_eq!(air.zenith, night, "all night");
    assert_eq!(air.horizon, Vec3::new(0.5, night.y, night.z), "red still from the sun");

    let day = SkyTint { zenith: Vec3::ONE, horizon: Vec3::new(1.0, 0.9, 0.8), ..SkyTint::NONE };
    let air = sky_air_of(&sky, &day);
    assert_eq!((air.zenith, air.horizon), (day.zenith, day.horizon));

    let black = Sky { night: Color::BLACK, ..Sky::default() };
    assert_eq!(sky_air_of(&black, &dark).zenith, Vec3::ZERO, "a black night stays black");
}

/// A camera's fog is tinted as the air tints its sky's horizon, from the fog's own color: given
/// again with no new copy from Bevy it stays the same; with no tint, or no fog, it is left as it
/// is.
#[test]
fn a_fog_is_tinted_as_its_skys_horizon() {
    let mut world = bevy_ecs::world::World::new();
    let fog = DistanceFog { color: Color::linear_rgba(0.5, 0.5, 0.5, 0.8), ..Default::default() };
    let air = SkyAir { zenith: Vec3::ONE, horizon: Vec3::new(1.0, 0.5, 0.25) };
    let tinted = world.spawn((fog.clone(), sky_fog(Some(&fog), air))).id();
    let untinted = world.spawn((fog.clone(), sky_fog(Some(&fog), SkyAir::NONE))).id();
    world.run_system_once(tint_fog).unwrap();
    world.run_system_once(tint_fog).unwrap();
    let color = |entity: Entity| LinearRgba::from(world.get::<DistanceFog>(entity).unwrap().color);
    let now = color(tinted);
    assert!((now.to_vec4() - Vec4::new(0.5, 0.25, 0.125, 0.8)).length() < 1e-5, "{now:?}");
    assert_eq!(color(untinted), LinearRgba::from(fog.color));
    assert_eq!(sky_fog(None, air), SkyFog(None), "no fog");
}

/// The inspector's Add Component offers a sky, and one put on starts as a clear day's, with no
/// glow until its alpha is raised.
#[test]
fn a_sky_is_offered_and_starts_as_a_clear_day() {
    let mut world = world();
    assert!(world.addable_components().unwrap().iter().any(|(name, _)| name == "Sky"));

    let camera = camera(&mut world);
    let sky = world.component_by_name("Sky").unwrap();
    assert!(world.add_component(camera.to_bits(), sky).unwrap());
    assert_eq!(world.bevy_world().get::<Sky>(camera), Some(&Sky::default()));
    assert_eq!(Sky::default().sun_color.alpha(), 0.0);
    assert!(Sky::default().night.luminance() > 0.0, "a night that is not black");
    assert_eq!(Sky::default().stars, 1.0, "stars at night");
}

/// The sky's shader lays out its uniform as Rust does: the tint's rows, its columns and how many
/// there are, and how many lights.
#[test]
fn the_skys_shader_keeps_its_uniform_as_rust_does() {
    for line in [
        format!("const TINT_ROWS: u32 = {TINT_ROWS}u;"),
        format!("const TINT_COLUMNS: u32 = {TINT_COLUMNS}u;"),
        format!("tint: array<vec4<f32>, {}>,", TINT_ROWS * TINT_COLUMNS),
        format!("const LIGHTS: u32 = {LIGHTS}u;"),
    ] {
        assert!(COMMON_SOURCE.contains(&line), "{line}");
    }
    assert!(!COMMON_SOURCE.contains(", 4>"), "every light's array as long as LIGHTS");
}

/// The sky's shader composes for each way a camera maps its colors - in HDR, mapped in the shader,
/// and dithered too - and is WGSL naga takes, given what it reads of Bevy's in place of Bevy's own.
#[test]
fn the_skys_shader_is_valid() {
    use crate::shading::composed::{composed, module, valid};

    let modules = [
        (
            module("bevy_render", &["view"]),
            "struct ColorGrading { exposure: f32, gamma: f32 }
            struct View {
                clip_from_view: mat4x4<f32>,
                view_from_clip: mat4x4<f32>,
                world_from_view: mat4x4<f32>,
                world_position: vec3<f32>,
                exposure: f32,
                viewport: vec4<f32>,
                color_grading: ColorGrading,
            }",
        ),
        (
            module("bevy_render", &["maths"]),
            "fn powsafe(color: vec3<f32>, power: f32) -> vec3<f32> { return pow(abs(color), vec3<f32>(power)) * sign(color); }",
        ),
        (
            module("bevy_core_pipeline", &["tonemapping"]),
            "import bevy_render::view::ColorGrading;
            fn tone_mapping(in: vec4<f32>, grading: ColorGrading) -> vec4<f32> { return in * grading.exposure; }
            fn screen_space_dither(at: vec2<f32>) -> vec3<f32> { return vec3<f32>(at.x * 0.0); }",
        ),
        (module("abyss_core", &["sky_draw"]), DRAW_SOURCE),
        (module("abyss_core", &["sky"]), COMMON_SOURCE),
        (module("abyss_core", &["sky_suns"]), SUNS_SOURCE),
        (module("abyss_core", &["sky_stars"]), STARS_SOURCE),
        (module("abyss_core", &["sky_moon"]), MOON_SOURCE),
        (module("abyss_core", &["air"]), crate::air::SHADER_SOURCE),
    ];
    for flags in [&[][..], &["TONEMAP_IN_SHADER"], &["TONEMAP_IN_SHADER", "DEBAND_DITHER"]] {
        let source = composed(&module("abyss_core", &["sky_draw"]), &modules, flags, "");
        assert_eq!(valid(&source, &format!("sky {flags:?}")), ["vertex", "fragment"]);
    }
}
