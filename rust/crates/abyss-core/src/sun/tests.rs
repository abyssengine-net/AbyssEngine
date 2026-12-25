//! A directional light's sun: told and read back as a game gives it, nothing written where it is
//! so already, refused where it cannot be, offered by the Inspector as the real sun, and lighting the
//! scene as the air leaves its light.

use bevy_ecs::change_detection::DetectChanges;
use bevy_ecs::entity::Entity;
use bevy_light::{DirectionalLight, PointLight};
use bevy_transform::components::Transform;

use super::{LightSun, REAL_DISK_SIZE, Sun, disk_radius, scene_tint, set_sun, sun_of};
use crate::error::AbyssError;
use crate::world::{AbyssWorld, WorldSetup};

fn world() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

fn light(world: &mut AbyssWorld) -> Entity {
    world.bevy_world_mut().spawn(DirectionalLight::default()).id()
}

/// A sun a little wider than the real one, twice as bright, glaring half as much, through the air,
/// its shafts a quarter as strong.
fn wide() -> LightSun {
    LightSun { disk_size: 2.0, disk_brightness: 2.0, glare: 0.5, through_the_air: 1, shafts: 0.25 }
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
        Some(&Sun {
            disk_size: 2.0,
            disk_brightness: 2.0,
            glare: 0.5,
            through_the_air: true,
            shafts: 0.25
        })
    );

    let told = bevy.entity(light).get_ref::<Sun>().unwrap().last_changed();
    bevy.increment_change_tick();
    set_sun(bevy, light, Some(&wide())).unwrap();
    assert_eq!(bevy.entity(light).get_ref::<Sun>().unwrap().last_changed(), told, "told it again");

    let dim = LightSun { disk_brightness: 0.0, glare: 0.0, ..wide() };
    set_sun(bevy, light, Some(&dim)).unwrap();
    assert_eq!(sun_of(bevy, light).unwrap(), Some(dim), "no disk and no glare, still a sun");

    let airless = LightSun { through_the_air: 0, ..wide() };
    set_sun(bevy, light, Some(&airless)).unwrap();
    assert_eq!(sun_of(bevy, light).unwrap(), Some(airless));
    assert!(!bevy.get::<Sun>(light).unwrap().through_the_air);
    set_sun(bevy, light, Some(&LightSun { through_the_air: 7, ..wide() })).unwrap();
    assert_eq!(sun_of(bevy, light).unwrap(), Some(wide()), "any byte but 0 is through the air");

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
        LightSun { shafts: -1.0, ..wide() },
        LightSun { shafts: f32::INFINITY, ..wide() },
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
    assert_eq!(
        added,
        Some(Sun {
            disk_size: REAL_DISK_SIZE,
            disk_brightness: 1.0,
            glare: 1.0,
            through_the_air: true,
            shafts: 1.0
        })
    );
}

/// A sun going through the air lights the scene with what the air leaves of its light at the
/// ground: all of it overhead, an orange share low, a share of it while some of its disk shows,
/// none once it has set; one that does not, as set.
#[test]
fn the_scene_is_lit_by_a_sun_as_the_air_leaves_it() {
    use bevy_math::Vec3;

    let aired = Sun::default();
    let up = |degrees: f32| Vec3::new(degrees.to_radians().cos(), degrees.to_radians().sin(), 0.0);
    assert!((scene_tint(&aired, Vec3::Y) - Vec3::ONE).abs().max_element() < 1e-4);
    let low = scene_tint(&aired, up(5.0));
    assert_eq!(low, crate::air::sunlight(0.0, up(5.0).y, disk_radius(&aired)));
    assert!(low.x > low.y && low.y > low.z && low.x < 1.0, "orange and dimmer {low}");
    assert_eq!(scene_tint(&aired, up(-2.0)), Vec3::ZERO, "set");
    let wide = Sun { disk_size: 6.0, ..aired };
    assert!(scene_tint(&wide, up(-2.0)).x > 0.0, "its top still over the horizon");
    assert_eq!(scene_tint(&wide, up(-3.1)), Vec3::ZERO, "all of it gone down");
    let airless = Sun { through_the_air: false, ..aired };
    assert_eq!(scene_tint(&airless, up(-2.0)), Vec3::ONE);
}

/// The light Bevy extracted for a sun going through the air is tinted, once, each frame it is
/// extracted; any other light is left as it is.
#[cfg(feature = "3d")]
#[test]
fn the_light_bevy_lights_the_scene_by_is_tinted() {
    use bevy_color::LinearRgba;
    use bevy_ecs::system::RunSystemOnce;
    use bevy_ecs::world::World;
    use bevy_math::Vec3;
    use bevy_pbr::ExtractedDirectionalLight;
    use bevy_render::sync_world::MainEntity;

    use super::render::{SceneTints, tint};

    let extracted = || ExtractedDirectionalLight {
        color: LinearRgba::new(2.0, 4.0, 6.0, 1.0),
        illuminance: 1000.0,
        transform: Default::default(),
        shadow_maps_enabled: false,
        contact_shadows_enabled: false,
        volumetric: false,
        affects_lightmapped_mesh_diffuse: true,
        shadow_depth_bias: 0.0,
        shadow_normal_bias: 0.0,
        cascade_shadow_config: Default::default(),
        cascades: Default::default(),
        frusta: Default::default(),
        soft_shadow_size: None,
        occlusion_culling: false,
        sun_disk_angular_size: 0.0,
        sun_disk_intensity: 0.0,
    };
    let mut world = World::new();
    let (sun, other) = (world.spawn_empty().id(), world.spawn_empty().id());
    let mut tints = SceneTints::default();
    tints.0.insert(sun, Vec3::new(0.5, 0.25, 0.0));
    world.insert_resource(tints);
    let lit = world.spawn((extracted(), MainEntity::from(sun))).id();
    let left = world.spawn((extracted(), MainEntity::from(other))).id();

    world.run_system_once(tint).unwrap();
    let color =
        |world: &World, entity| world.get::<ExtractedDirectionalLight>(entity).unwrap().color;
    assert_eq!(color(&world, lit), LinearRgba::new(1.0, 1.0, 0.0, 1.0));
    assert_eq!(color(&world, left), LinearRgba::new(2.0, 4.0, 6.0, 1.0));
    assert_eq!(world.get::<ExtractedDirectionalLight>(lit).unwrap().illuminance, 1000.0);
}
