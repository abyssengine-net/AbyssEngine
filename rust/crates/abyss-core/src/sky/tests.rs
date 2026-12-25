//! A camera's sky: told and read back as a game gives it, nothing written where it is so already,
//! refused where it cannot be drawn; what its shader is given - its colors in linear light, the
//! glow times its alpha, the lights its camera sees as the air leaves them, the disk of each that
//! is a sun and the air's tint - its fog tinted as its horizon is, and the shader itself, composed
//! for each way a camera maps its colors.

use bevy_camera::Camera3d;
use bevy_camera::visibility::{RenderLayers, ViewVisibility};
use bevy_color::{Alpha, Color, ColorToComponents, LinearRgba};
use bevy_ecs::change_detection::DetectChanges;
use bevy_ecs::entity::Entity;
use bevy_light::DirectionalLight;
use bevy_math::{Vec3, Vec4};
use bevy_transform::components::{GlobalTransform, Transform};

use bevy_ecs::system::RunSystemOnce;
use bevy_pbr::DistanceFog;

use super::{
    CameraSky, Glowing, LIGHTS, SHADER_SOURCE, Sky, SkyAir, air_sun, seen_by, set_sky, sky_of,
    tint_fog, uniform_of,
};
use crate::air::{SkyTint, TINT_COLUMNS, TINT_ROWS, sunlight};
use crate::error::AbyssError;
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
        top: [0.3, 0.5, 0.9],
        horizon: [0.7, 0.8, 0.95],
        bottom: [0.2, 0.25, 0.3],
        sun_color: [1.0, 0.85, 0.6, 0.4],
        sun_exponent: 12.0,
        horizon_reach: 50.0,
    }
}

fn near(a: &CameraSky, b: &CameraSky) -> bool {
    let numbers = |sky: &CameraSky| {
        let mut all = Vec::new();
        all.extend(sky.top);
        all.extend(sky.horizon);
        all.extend(sky.bottom);
        all.extend(sky.sun_color);
        all.extend([sky.sun_exponent, sky.horizon_reach]);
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

    let dusk = CameraSky { horizon: [0.95, 0.55, 0.35], ..day() };
    set_sky(bevy, camera, Some(&dusk)).unwrap();
    assert!(near(&sky_of(bevy, camera).unwrap().unwrap(), &dusk));

    set_sky(bevy, camera, None).unwrap();
    assert_eq!(sky_of(bevy, camera).unwrap(), None);
    assert!(bevy.get::<Sky>(camera).is_none());
}

/// A sky whose horizon reaches less than a degree or past straight up, whose glow's exponent is
/// below 1, or with a number that is not one, is refused, and the sky left as it was; and an entity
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
        CameraSky { top: [f32::NAN, 0.0, 0.0], ..day() },
        CameraSky { sun_color: [1.0, 1.0, 1.0, f32::INFINITY], ..day() },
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
/// a game may ask for, and whether it goes through the air; and the air's tint, toward its sun,
/// where one goes through the air.
#[test]
fn a_skys_shader_is_given_its_colors_in_linear_light_and_the_lights() {
    let sky = Sky {
        top: Color::srgb(0.3, 0.5, 0.9),
        horizon: Color::srgb(0.7, 0.8, 0.95),
        bottom: Color::srgb(0.2, 0.25, 0.3),
        horizon_reach: 30.0,
        sun_color: Color::srgba(1.0, 0.5, 0.25, 0.5),
        sun_exponent: 16.0,
    };
    let light = |x: f32| Glowing {
        toward: Vec3::new(x, 2.0, 0.0),
        light: LinearRgba::rgb(1.0, 0.5, 0.25) * 2_000.0,
        sun: match x as u32 {
            1 => Some(Sun {
                disk_size: 2.0,
                disk_brightness: 3.0,
                glare: 0.5,
                through_the_air: true,
                shafts: 1.0,
            }),
            2 => Some(Sun {
                disk_size: 200.0,
                disk_brightness: -1.0,
                glare: -2.0,
                through_the_air: false,
                shafts: 0.0,
            }),
            _ => None,
        },
        sunlight: if x as u32 == 1 { Vec3::new(0.5, 0.25, 1.0) } else { Vec3::ONE },
    };
    let mut tint = SkyTint::NONE;
    tint.cells[7] = Vec3::new(0.25, 0.5, 0.75);
    let uniform =
        uniform_of(&sky, (0..6).map(|i| light(i as f32)), Some((Vec3::new(0.0, 0.0, 3.0), &tint)));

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

    assert_eq!(uniform.air, Vec4::new(0.0, 0.0, 1.0, 1.0), "toward the air's sun");
    assert_eq!(uniform.tint[7], Vec4::new(0.25, 0.5, 0.75, 1.0));
    assert_eq!(uniform.tint[8], Vec4::ONE);

    let unlit = uniform_of(&sky, [], None);
    assert_eq!(unlit.shape.z, 0.0);
    assert_eq!(unlit.light, [Vec4::ZERO; LIGHTS]);
    assert_eq!(unlit.disk, [Vec4::ZERO; LIGHTS]);
    assert_eq!(unlit.air.w, 0.0, "no air, no tint");
    assert_eq!(unlit.tint, [Vec4::ONE; TINT_ROWS * TINT_COLUMNS]);
}

/// The air tints a camera's sky by the brightest of its suns going through it, as the air leaves
/// their light at the camera; none where no sun goes through the air.
#[test]
fn a_sky_is_tinted_by_its_brightest_sun_through_the_air() {
    let glowing = |toward: Vec3, brightness: f32, air: bool, sunlight: f32| Glowing {
        toward,
        light: LinearRgba::WHITE * brightness,
        sun: Some(Sun { through_the_air: air, ..Sun::default() }),
        sunlight: Vec3::splat(sunlight),
    };
    let lamp = Glowing { sun: None, ..glowing(Vec3::Z, 9_000.0, false, 1.0) };
    let set = glowing(Vec3::X, 5_000.0, true, 0.1);
    let risen = glowing(Vec3::Y, 2_000.0, true, 1.0);
    let still = glowing(Vec3::NEG_X, 7_000.0, false, 1.0);
    assert_eq!(
        air_sun(&[lamp, set, risen, still]).map(|sun| sun.toward),
        Some(Vec3::Y),
        "500 lux left of 5000, 2000 of 2000"
    );
    assert_eq!(air_sun(&[lamp, still]), None);
}

/// A camera's fog is tinted as the air tints its sky's horizon, and left as it is without a tint.
#[test]
fn a_fog_is_tinted_as_its_skys_horizon() {
    let mut world = bevy_ecs::world::World::new();
    let fog = DistanceFog { color: Color::linear_rgba(0.5, 0.5, 0.5, 0.8), ..Default::default() };
    let air = SkyAir { zenith: Vec3::ONE, horizon: Vec3::new(1.0, 0.5, 0.25) };
    let tinted = world.spawn((fog.clone(), air)).id();
    let untinted = world.spawn((fog.clone(), SkyAir::NONE)).id();
    world.run_system_once(tint_fog).unwrap();
    let color = |entity: Entity| LinearRgba::from(world.get::<DistanceFog>(entity).unwrap().color);
    let now = color(tinted);
    assert!((now.to_vec4() - Vec4::new(0.5, 0.25, 0.125, 0.8)).length() < 1e-5, "{now:?}");
    assert_eq!(color(untinted), LinearRgba::from(fog.color));
}

/// A sky glows toward the directional lights its camera sees: those shown, on a layer of the
/// camera's, toward the light's back, which is where it shines from; each with the sun it is, and
/// what the air leaves of its light at the camera's height where it goes through the air.
#[test]
fn a_sky_glows_toward_the_lights_its_camera_sees() {
    let sun = DirectionalLight { color: Color::WHITE, illuminance: 1_000.0, ..Default::default() };
    let shining_down = GlobalTransform::from(Transform::default().looking_to(Vec3::NEG_Y, Vec3::Z));
    let hidden = ViewVisibility::HIDDEN;
    let shown = ViewVisibility::VISIBLE;
    let elsewhere = RenderLayers::layer(5);

    let disk = Sun::default();
    let airless = Sun { through_the_air: false, ..disk };
    let low = Vec3::new(0.0, 5f32.to_radians().sin(), 5f32.to_radians().cos());
    let setting = GlobalTransform::from(Transform::default().looking_to(-low, Vec3::Y));

    let lights = [
        (&sun, &shining_down, Some(&shown), None, Some(&disk)),
        (&sun, &shining_down, Some(&hidden), None, None),
        (&sun, &shining_down, None, Some(&elsewhere), None),
        (&sun, &shining_down, None, None, None),
        (&sun, &setting, None, None, Some(&disk)),
        (&sun, &setting, None, None, Some(&airless)),
    ];
    let seen: Vec<Glowing> = seen_by(None, 300.0, lights.into_iter()).collect();
    assert_eq!(seen.len(), 4, "the shown ones on the camera's layer");
    assert!((seen[0].toward - Vec3::Y).length() < 1e-6, "{}", seen[0].toward);
    assert_eq!(seen[0].light, LinearRgba::WHITE * 1_000.0);
    assert_eq!((seen[0].sun, seen[1].sun), (Some(disk), None));
    assert!((seen[0].sunlight - Vec3::ONE).length() < 1e-4, "overhead, all of it");
    assert_eq!(seen[1].sunlight, Vec3::ONE, "no sun");
    let wide = crate::sun::disk_radius(&disk);
    let low_light = sunlight(300.0, low.y, wide);
    assert!((seen[2].sunlight - low_light).length() < 1e-5, "{}", seen[2].sunlight);
    assert!(seen[2].sunlight.z < 0.2, "low, orange: {}", seen[2].sunlight);
    assert_eq!(seen[3].sunlight, Vec3::ONE, "not through the air");

    let on_five: Vec<Glowing> = seen_by(Some(&elsewhere), 0.0, lights.into_iter()).collect();
    assert_eq!(on_five.len(), 1, "only the light on layer 5");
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
}

/// The sky's shader lays out the tint as Rust does: its rows, its columns and how many there are.
#[test]
fn the_skys_shader_keeps_the_tint_as_rust_does() {
    for line in [
        format!("const TINT_ROWS: u32 = {TINT_ROWS}u;"),
        format!("const TINT_COLUMNS: u32 = {TINT_COLUMNS}u;"),
        format!("tint: array<vec4<f32>, {}>,", TINT_ROWS * TINT_COLUMNS),
    ] {
        assert!(SHADER_SOURCE.contains(&line), "{line}");
    }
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
        (module("abyss_core", &["sky"]), SHADER_SOURCE),
        (module("abyss_core", &["air"]), crate::air::SHADER_SOURCE),
    ];
    for flags in [&[][..], &["TONEMAP_IN_SHADER"], &["TONEMAP_IN_SHADER", "DEBAND_DITHER"]] {
        let source = composed(&module("abyss_core", &["sky"]), &modules, flags, "");
        assert_eq!(valid(&source, &format!("sky {flags:?}")), ["vertex", "fragment"]);
    }
}
