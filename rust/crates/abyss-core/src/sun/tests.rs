//! A directional light's sun: told and read back as a game gives it, nothing written where it is
//! so already, refused where it cannot be, and offered by the Inspector as the real sun.

use bevy_ecs::change_detection::DetectChanges;
use bevy_ecs::entity::Entity;
use bevy_light::{DirectionalLight, PointLight};
use bevy_transform::components::Transform;

use super::{LightSun, REAL_DISK_SIZE, Sun, set_sun, sun_of};
use crate::error::AbyssError;
use crate::world::{AbyssWorld, WorldSetup};

fn world() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

fn light(world: &mut AbyssWorld) -> Entity {
    world.bevy_world_mut().spawn(DirectionalLight::default()).id()
}

/// A sun a little wider than the real one, twice as bright, and glaring half as much.
fn wide() -> LightSun {
    LightSun { disk_size: 2.0, disk_brightness: 2.0, glare: 0.5 }
}

/// A directional light starts as no sun; told one it is one, read back as told; told it again
/// nothing is written; and told none, it is no sun.
#[test]
fn a_directional_light_is_the_sun_it_is_told() {
    let mut world = world();
    let light = light(&mut world);
    let bevy = world.bevy_world_mut();
    assert_eq!(sun_of(bevy, light).unwrap(), None);

    set_sun(bevy, light, Some(&wide())).unwrap();
    assert_eq!(sun_of(bevy, light).unwrap(), Some(wide()));
    assert_eq!(
        bevy.get::<Sun>(light),
        Some(&Sun { disk_size: 2.0, disk_brightness: 2.0, glare: 0.5 })
    );

    let told = bevy.entity(light).get_ref::<Sun>().unwrap().last_changed();
    bevy.increment_change_tick();
    set_sun(bevy, light, Some(&wide())).unwrap();
    assert_eq!(bevy.entity(light).get_ref::<Sun>().unwrap().last_changed(), told, "told it again");

    let dim = LightSun { disk_brightness: 0.0, glare: 0.0, ..wide() };
    set_sun(bevy, light, Some(&dim)).unwrap();
    assert_eq!(sun_of(bevy, light).unwrap(), Some(dim), "no disk and no glare, still a sun");

    set_sun(bevy, light, None).unwrap();
    assert_eq!(sun_of(bevy, light).unwrap(), None);
    assert!(bevy.get::<Sun>(light).is_none());
}

/// A disk not wider than nothing or wider than a right angle, a brightness or a glare less than
/// nothing, or a number that is not one is refused, and the sun left as it was; and an entity that is no
/// directional light, a point light among them, is no sun and is made none.
#[test]
fn a_sun_that_cannot_be_is_refused() {
    let mut world = world();
    let light = light(&mut world);
    let bevy = world.bevy_world_mut();
    set_sun(bevy, light, Some(&wide())).unwrap();

    let refused = [
        LightSun { disk_size: 0.0, ..wide() },
        LightSun { disk_size: -1.0, ..wide() },
        LightSun { disk_size: 90.5, ..wide() },
        LightSun { disk_size: f32::NAN, ..wide() },
        LightSun { disk_brightness: -0.5, ..wide() },
        LightSun { disk_brightness: f32::INFINITY, ..wide() },
        LightSun { glare: -0.1, ..wide() },
        LightSun { glare: f32::NAN, ..wide() },
    ];
    for sun in refused {
        let result = set_sun(bevy, light, Some(&sun));
        assert!(matches!(result, Err(AbyssError::InvalidLight(_))), "{sun:?}: {result:?}");
    }
    assert_eq!(sun_of(bevy, light).unwrap(), Some(wide()), "left as it was");
    set_sun(bevy, light, Some(&LightSun { disk_size: 90.0, ..wide() })).unwrap();

    let lamp = bevy.spawn(PointLight::default()).id();
    let plain = bevy.spawn(Transform::default()).id();
    for other in [lamp, plain] {
        assert!(matches!(sun_of(bevy, other), Err(AbyssError::InvalidLight(_))));
        assert!(matches!(set_sun(bevy, other, Some(&wide())), Err(AbyssError::InvalidLight(_))));
        assert!(matches!(set_sun(bevy, other, None), Err(AbyssError::InvalidLight(_))));
        assert!(bevy.get::<Sun>(other).is_none());
    }
}

/// The Inspector's Add Component offers a sun, and one put on starts as the real sun, as bright as
/// its light, glaring.
#[test]
fn a_sun_is_offered_and_starts_as_the_real_one() {
    let mut world = world();
    assert!(world.addable_components().unwrap().iter().any(|(name, _)| name == "Sun"));

    let light = light(&mut world);
    let sun = world.component_by_name("Sun").unwrap();
    assert!(world.add_component(light.to_bits(), sun).unwrap());
    let added = world.bevy_world().get::<Sun>(light).copied();
    assert_eq!(added, Some(Sun { disk_size: REAL_DISK_SIZE, disk_brightness: 1.0, glare: 1.0 }));
}
