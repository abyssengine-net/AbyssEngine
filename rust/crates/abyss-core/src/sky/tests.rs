//! A camera's sky: told and read back as a game gives it, nothing written where it is so already,
//! refused where it cannot be drawn; and what its shader is given — its colors in linear light, the
//! glow times its alpha, and the lights its camera sees.

use bevy_camera::Camera3d;
use bevy_camera::visibility::{RenderLayers, ViewVisibility};
use bevy_color::{Alpha, Color, ColorToComponents, LinearRgba};
use bevy_ecs::change_detection::DetectChanges;
use bevy_ecs::entity::Entity;
use bevy_light::DirectionalLight;
use bevy_math::{Vec3, Vec4};
use bevy_transform::components::{GlobalTransform, Transform};

use super::{CameraSky, Glowing, LIGHTS, Sky, seen_by, set_sky, sky_of, uniform_of};
use crate::error::AbyssError;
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
/// four, each toward it and its color times its illuminance.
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
    };
    let uniform = uniform_of(&sky, (0..6).map(|i| light(i as f32)));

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
    assert_eq!(uniform.light[1], Vec4::new(2_000.0, 1_000.0, 500.0, 0.0));

    let unlit = uniform_of(&sky, []);
    assert_eq!(unlit.shape.z, 0.0);
    assert_eq!(unlit.light, [Vec4::ZERO; LIGHTS]);
}

/// A sky glows toward the directional lights its camera sees: those shown, on a layer of the
/// camera's, toward the light's back, which is where it shines from.
#[test]
fn a_sky_glows_toward_the_lights_its_camera_sees() {
    let sun = DirectionalLight { color: Color::WHITE, illuminance: 1_000.0, ..Default::default() };
    let shining_down = GlobalTransform::from(Transform::default().looking_to(Vec3::NEG_Y, Vec3::Z));
    let hidden = ViewVisibility::HIDDEN;
    let shown = ViewVisibility::VISIBLE;
    let elsewhere = RenderLayers::layer(5);

    let lights = [
        (&sun, &shining_down, Some(&shown), None),
        (&sun, &shining_down, Some(&hidden), None),
        (&sun, &shining_down, None, Some(&elsewhere)),
        (&sun, &shining_down, None, None),
    ];
    let seen: Vec<Glowing> = seen_by(None, lights.into_iter()).collect();
    assert_eq!(seen.len(), 2, "the shown ones on the camera's layer");
    assert!((seen[0].toward - Vec3::Y).length() < 1e-6, "{}", seen[0].toward);
    assert_eq!(seen[0].light, LinearRgba::WHITE * 1_000.0);

    let on_five: Vec<Glowing> = seen_by(Some(&elsewhere), lights.into_iter()).collect();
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
