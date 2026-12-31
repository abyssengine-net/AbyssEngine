//! A directional light's moon: told and read back as a game gives it, nothing written where it is
//! so already, refused where it cannot be and on a sun, offered by the Inspector as the real moon,
//! lit as the sun lights a ball, and lighting the scene by its phase and as the air leaves its
//! light.

use bevy_color::Color;
use bevy_ecs::change_detection::DetectChanges;
use bevy_ecs::entity::Entity;
use bevy_light::{DirectionalLight, PointLight};
use bevy_math::Vec3;
use bevy_transform::components::Transform;

use super::{LightMoon, Moon, REAL_MOON_SIZE, disk_radius, moon_of, phase, scene_tint, set_moon};
use crate::error::{AbyssError, AbyssResult};
use crate::sun::{LightSun, Sun, set_sun};
use crate::world::{AbyssWorld, WorldSetup};

fn world() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

fn light(world: &mut AbyssWorld) -> Entity {
    world.bevy_world_mut().spawn(DirectionalLight::default()).id()
}

/// A moon twice as wide as the real one, half as bright, warm, through the air.
fn wide() -> LightMoon {
    LightMoon {
        disk_size: 1.04,
        disk_brightness: 0.5,
        color: [1.0, 0.9, 0.8, 1.0],
        through_the_air: 1,
    }
}

/// Makes `light` the moon `moon` says, as a game does.
fn set(world: &mut AbyssWorld, light: Entity, moon: Option<&LightMoon>) -> AbyssResult<()> {
    set_moon(world.bevy_world_mut(), light, moon)
}

/// The moon `light` is, as a game reads it.
fn read(world: &mut AbyssWorld, light: Entity) -> AbyssResult<Option<LightMoon>> {
    moon_of(world.bevy_world(), light)
}

/// A directional light starts as no moon; told one it is one, read back as told; told it again
/// nothing is written; and told none, it is no moon.
#[test]
fn a_directional_light_is_the_moon_it_is_told() {
    let mut world = world();
    let light = light(&mut world);
    assert_eq!(read(&mut world, light).unwrap(), None);

    set(&mut world, light, Some(&wide())).unwrap();
    assert_eq!(read(&mut world, light).unwrap(), Some(wide()));
    assert_eq!(
        world.bevy_world().get::<Moon>(light),
        Some(&Moon {
            disk_size: 1.04,
            disk_brightness: 0.5,
            color: Color::srgb(1.0, 0.9, 0.8),
            through_the_air: true,
        })
    );

    let told = world.bevy_world().entity(light).get_ref::<Moon>().unwrap().last_changed();
    world.bevy_world_mut().increment_change_tick();
    set(&mut world, light, Some(&wide())).unwrap();
    let now = world.bevy_world().entity(light).get_ref::<Moon>().unwrap().last_changed();
    assert_eq!(now, told, "told it again");

    let dark = LightMoon { disk_brightness: 0.0, ..wide() };
    set(&mut world, light, Some(&dark)).unwrap();
    assert_eq!(read(&mut world, light).unwrap(), Some(dark), "no disk, still a moon");

    let airless = LightMoon { through_the_air: 0, ..wide() };
    set(&mut world, light, Some(&airless)).unwrap();
    assert!(!world.bevy_world().get::<Moon>(light).unwrap().through_the_air);
    set(&mut world, light, Some(&LightMoon { through_the_air: 7, ..wide() })).unwrap();
    assert_eq!(read(&mut world, light).unwrap(), Some(wide()), "any byte but 0 is through the air");

    set(&mut world, light, None).unwrap();
    assert_eq!(read(&mut world, light).unwrap(), None);
    assert!(world.bevy_world().get::<Moon>(light).is_none());
}

/// A disk not wider than nothing or wider than a right angle, a brightness less than nothing, or a
/// number that is not one is refused, and the moon left as it was; an entity that is no directional
/// light is no moon and is made none; and a sun is made no moon, nor a moon a sun.
#[test]
fn a_moon_that_cannot_be_is_refused() {
    let mut world = world();
    let light = light(&mut world);
    set(&mut world, light, Some(&wide())).unwrap();

    let refused = [
        LightMoon { disk_size: 0.0, ..wide() },
        LightMoon { disk_size: -1.0, ..wide() },
        LightMoon { disk_size: 90.5, ..wide() },
        LightMoon { disk_size: f32::NAN, ..wide() },
        LightMoon { disk_brightness: -0.5, ..wide() },
        LightMoon { disk_brightness: f32::INFINITY, ..wide() },
        LightMoon { color: [1.0, f32::NAN, 1.0, 1.0], ..wide() },
    ];
    for moon in refused {
        let result = set(&mut world, light, Some(&moon));
        assert!(matches!(result, Err(AbyssError::InvalidLight(_))), "{moon:?}: {result:?}");
    }
    assert_eq!(read(&mut world, light).unwrap(), Some(wide()), "left as it was");
    set(&mut world, light, Some(&LightMoon { disk_size: 90.0, ..wide() })).unwrap();

    let bevy = world.bevy_world_mut();
    let lamp = bevy.spawn(PointLight::default()).id();
    let plain = bevy.spawn(Transform::default()).id();
    for other in [lamp, plain] {
        assert!(matches!(read(&mut world, other), Err(AbyssError::InvalidLight(_))));
        let result = set(&mut world, other, Some(&wide()));
        assert!(matches!(result, Err(AbyssError::InvalidLight(_))));
        assert!(matches!(set(&mut world, other, None), Err(AbyssError::InvalidLight(_))));
        assert!(world.bevy_world().get::<Moon>(other).is_none());
    }

    let sun = LightSun {
        disk_size: 0.53,
        disk_brightness: 1.0,
        glare: 1.0,
        through_the_air: 1,
        shafts: 1.0,
    };
    let bevy = world.bevy_world_mut();
    let result = set_sun(bevy, light, Some(&sun));
    assert!(matches!(result, Err(AbyssError::InvalidLight(_))), "a moon: {result:?}");
    assert!(bevy.get::<Sun>(light).is_none());
    set(&mut world, light, None).unwrap();
    set_sun(world.bevy_world_mut(), light, Some(&sun)).unwrap();
    let result = set(&mut world, light, Some(&wide()));
    assert!(matches!(result, Err(AbyssError::InvalidLight(_))), "a sun: {result:?}");
    assert!(world.bevy_world().get::<Moon>(light).is_none());
    set(&mut world, light, None).unwrap();
    assert!(world.bevy_world().get::<Sun>(light).is_some(), "told no moon, still the sun");
}

/// The Inspector's Add Component offers a moon, and one put on starts as the real moon, twice as
/// bright as white, through the air.
#[test]
fn a_moon_is_offered_and_starts_as_the_real_one() {
    let mut world = world();
    assert!(world.addable_components().unwrap().iter().any(|(name, _)| name == "Moon"));

    let light = light(&mut world);
    let moon = world.component_by_name("Moon").unwrap();
    assert!(world.add_component(light.to_bits(), moon).unwrap());
    let added = world.bevy_world().get::<Moon>(light).copied();
    assert_eq!(
        added,
        Some(Moon {
            disk_size: REAL_MOON_SIZE,
            disk_brightness: 2.0,
            color: Color::srgb(1.0, 1.0, 1.0),
            through_the_air: true,
        })
    );
}

/// A moon is as lit as a ball the sun lights from where it is: full opposite the sun, half beside
/// it, a quarter between, new toward it, whatever the ways' lengths; full with no sun.
#[test]
fn a_moon_is_lit_as_the_sun_lights_a_ball() {
    let moon = Vec3::new(0.0, 0.5, 1.0);
    let near = |have: f32, want: f32| (have - want).abs() < 1e-5;
    assert!(near(phase(moon, Some(-moon * 3.0)), 1.0), "full");
    assert!(near(phase(moon, Some(moon)), 0.0), "new");
    let beside = Vec3::new(1.0, 0.0, 0.0);
    assert!(near(phase(moon, Some(beside)), 0.5), "half");
    let between = (moon.normalize() + beside).normalize();
    assert!(near(phase(moon, Some(between)), (1.0 - 45f32.to_radians().cos()) * 0.5));
    assert_eq!(phase(moon, None), 1.0, "no sun, full");
}

/// A moon lights the scene by how much of it the sun lights, times what the air leaves of its light
/// at the ground where it goes through the air: dimmer and orange low, none once it has set; one
/// that does not keeps its color at any height.
#[test]
fn the_scene_is_lit_by_a_moon_by_its_phase_and_the_air() {
    let aired = Moon::default();
    let up = |degrees: f32| Vec3::new(degrees.to_radians().cos(), degrees.to_radians().sin(), 0.0);
    let opposite = Some(Vec3::new(-1.0, -0.2, 0.0));
    let overhead = scene_tint(&aired, Vec3::Y, opposite);
    assert!((overhead - Vec3::splat(phase(Vec3::Y, opposite))).abs().max_element() < 1e-3);
    let half = scene_tint(&aired, Vec3::Y, Some(Vec3::X));
    assert!((half - Vec3::splat(0.5)).abs().max_element() < 1e-3, "{half}");

    let low = scene_tint(&aired, up(5.0), None);
    assert_eq!(low, crate::air::sunlight(0.0, up(5.0).y, disk_radius(&aired)));
    assert!(low.x > low.y && low.y > low.z && low.x < 1.0, "orange and dimmer {low}");
    assert_eq!(scene_tint(&aired, up(-2.0), None), Vec3::ZERO, "set");

    let airless = Moon { through_the_air: false, ..aired };
    assert_eq!(scene_tint(&airless, up(-2.0), None), Vec3::ONE);
    assert_eq!(scene_tint(&airless, Vec3::Y, Some(Vec3::X)), Vec3::splat(0.5));
}
