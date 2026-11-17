//! The preview's camera, light and model: made once and drawn where an editor asks, on a layer of
//! their own; the model marked the engine's; and the camera framing it and turning round it.

use bevy_asset::Handle;
use bevy_camera::primitives::Aabb;
use bevy_camera::visibility::RenderLayers;
use bevy_camera::{Camera, Projection, RenderTarget};
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::system::RunSystemOnce;
use bevy_ecs::world::World;
use bevy_image::Image;
use bevy_math::Vec3;
use bevy_mesh::Mesh3d;
use bevy_transform::components::{GlobalTransform, Transform};

use super::{Orbit, PREVIEW_RENDER_LAYER, Preview, adopt, hide, orbit, place, show_in};
use crate::engine::EngineOwned;

fn layer_of(world: &World, entity: bevy_ecs::entity::Entity) -> Option<RenderLayers> {
    world.get::<RenderLayers>(entity).cloned()
}

/// Shown, the camera and the light are made, once, the engine's and on the preview's layer, the
/// camera drawing into the image asked for and switched on; asked again, nothing changes, and at
/// another scale Bevy is told; hidden, it is switched off; and a scale of nothing is refused.
#[test]
fn the_preview_s_camera_draws_into_the_image_on_a_layer_of_its_own() {
    use bevy_ecs::change_detection::DetectChanges;

    let mut world = World::new();
    hide(&mut world);
    assert!(!world.contains_resource::<Preview>(), "hiding what was never shown makes nothing");

    let image = Handle::<Image>::default();
    show_in(&mut world, image.clone(), 1.25).unwrap();
    let (camera, light) = {
        let preview = world.resource::<Preview>();
        (preview.camera(), preview.light())
    };

    let layer = Some(RenderLayers::layer(PREVIEW_RENDER_LAYER));
    assert_eq!(layer_of(&world, camera), layer);
    assert_eq!(layer_of(&world, light), layer);
    assert!(
        world.get::<EngineOwned>(camera).is_some() && world.get::<EngineOwned>(light).is_some()
    );
    assert!(world.get::<bevy_light::DirectionalLight>(light).is_some());
    assert!(world.get::<bevy_light::AmbientLight>(camera).is_some(), "its own ambient light");
    let target = |world: &World| match world.get::<RenderTarget>(camera) {
        Some(RenderTarget::Image(target)) => Some((target.handle.clone(), target.scale_factor)),
        _ => None,
    };
    assert_eq!(target(&world), Some((image.clone(), 1.25)));
    assert!(world.get::<Camera>(camera).unwrap().is_active);

    world.clear_trackers();
    show_in(&mut world, image.clone(), 1.25).unwrap();
    let projection = world.entity(camera).get_ref::<Projection>().unwrap();
    assert!(!projection.is_changed(), "asked again, nothing changes");
    assert_eq!(world.resource::<Preview>().camera(), camera, "and nothing is made again");

    show_in(&mut world, image.clone(), 2.0).unwrap();
    assert_eq!(target(&world), Some((image.clone(), 2.0)));
    let projection = world.entity(camera).get_ref::<Projection>().unwrap();
    assert!(projection.is_changed(), "Bevy does not notice a target changing by itself");

    hide(&mut world);
    assert!(!world.get::<Camera>(camera).unwrap().is_active);
    show_in(&mut world, image, 1.25).unwrap();
    assert!(world.get::<Camera>(camera).unwrap().is_active);

    assert!(show_in(&mut world, Handle::default(), 0.0).is_err());
}

/// Adopted, a model and everything under it are the engine's and on the preview's layer; one that
/// is not there is refused; and none shows none.
#[test]
fn an_adopted_model_is_the_engine_s_and_on_the_preview_s_layer() {
    let mut world = World::new();
    let root = world.spawn(Transform::default()).id();
    let child = world.spawn((Transform::default(), ChildOf(root))).id();
    let grandchild = world.spawn((Transform::default(), ChildOf(child))).id();
    let outside = world.spawn(Transform::default()).id();

    adopt(&mut world, Some(child)).unwrap();
    for (entity, adopted) in [(root, false), (child, true), (grandchild, true), (outside, false)] {
        assert_eq!(world.get::<EngineOwned>(entity).is_some(), adopted);
        assert_eq!(
            layer_of(&world, entity),
            adopted.then(|| RenderLayers::layer(PREVIEW_RENDER_LAYER))
        );
    }
    assert_eq!(world.resource::<Preview>().root(), Some(child));

    let gone = world.spawn_empty().id();
    world.despawn(gone);
    assert!(adopt(&mut world, Some(gone)).is_err());
    assert_eq!(world.resource::<Preview>().root(), Some(child), "a refusal changes nothing");

    adopt(&mut world, None).unwrap();
    assert_eq!(world.resource::<Preview>().root(), None);
}

/// A model with two meshes, a unit cube at the origin and another 4 units along X.
fn two_cubes(world: &mut World) -> bevy_ecs::entity::Entity {
    let root = world.spawn((Transform::default(), GlobalTransform::default())).id();
    for x in [0.0, 4.0] {
        world.spawn((
            Mesh3d(Handle::default()),
            Aabb::from_min_max(Vec3::splat(-0.5), Vec3::splat(0.5)),
            Transform::from_xyz(x, 0.0, 0.0),
            GlobalTransform::from_xyz(x, 0.0, 0.0),
            ChildOf(root),
        ));
    }
    root
}

/// The camera looks at the middle of the model's meshes from as far as it takes to see them all,
/// a little to the side and above; turned, it goes round that middle and the light with it, from
/// above the camera; zoomed, it stands further back; and an orbit that is none is refused.
#[test]
fn the_camera_frames_the_model_and_turns_round_it() {
    let mut world = World::new();
    let root = two_cubes(&mut world);
    show_in(&mut world, Handle::default(), 1.0).unwrap();
    adopt(&mut world, Some(root)).unwrap();
    world.run_system_once(place).unwrap();

    let (camera, light) = {
        let preview = world.resource::<Preview>();
        (preview.camera(), preview.light())
    };
    let at = |world: &World, entity| world.get::<Transform>(entity).unwrap().translation;
    let center = Vec3::new(2.0, 0.0, 0.0);
    // From -0.5 to 4.5 along X, and a unit across: half the box's diagonal.
    let radius = Vec3::new(5.0, 1.0, 1.0).length() * 0.5;
    let distance = radius / (core::f32::consts::FRAC_PI_4 * 0.5).sin();

    let seen = at(&world, camera) - center;
    assert!((seen.length() - distance).abs() < 1e-3, "{} away", seen.length());
    assert!(
        seen.y > 0.0 && seen.z < 0.0 && seen.x > 0.0,
        "in front, to the side and above: {seen}"
    );
    let looking = world.get::<Transform>(camera).unwrap().forward();
    assert!(looking.dot(-seen.normalize()) > 0.999, "looking at the middle");
    assert!((at(&world, light) - center).y > seen.y, "lit from above the camera");

    orbit(&mut world, Orbit { yaw: 210.0, pitch: 15.0, zoom: 2.0 }).unwrap();
    world.run_system_once(place).unwrap();
    let behind = at(&world, camera) - center;
    assert!((behind.length() - distance * 2.0).abs() < 1e-3);
    assert!(behind.z > 0.0 && behind.x < 0.0, "round the other side: {behind}");
    let lit = at(&world, light) - center;
    assert!(lit.dot(behind) > 0.0, "the light turned with it");

    for wrong in [
        Orbit { yaw: f32::NAN, ..Orbit::default() },
        Orbit { pitch: 90.0, ..Orbit::default() },
        Orbit { zoom: 0.0, ..Orbit::default() },
    ] {
        assert!(orbit(&mut world, wrong).is_err());
    }
    assert_eq!(world.resource::<Preview>().orbit().zoom, 2.0, "a refusal changes nothing");
}

/// The framing is worked out once, and again when more of the model's meshes are there, not as a
/// mesh moves; another model adopted is framed afresh, as many meshes as it has; a model with none
/// yet, and no model, are framed at the origin.
#[test]
fn the_framing_follows_more_meshes_not_a_moving_one() {
    let mut world = World::new();
    let root = world.spawn((Transform::default(), GlobalTransform::default())).id();
    show_in(&mut world, Handle::default(), 1.0).unwrap();
    adopt(&mut world, Some(root)).unwrap();
    world.run_system_once(place).unwrap();
    let camera = world.resource::<Preview>().camera();
    let looked_at = |world: &World| {
        let transform = world.get::<Transform>(camera).unwrap();
        let ray = transform.forward();
        // Where the camera's line of sight crosses the plane y = 0.
        transform.translation - ray * (transform.translation.y / ray.y)
    };
    assert!(looked_at(&world).length() < 1e-3, "nothing drawn yet: the origin");

    let first = world
        .spawn((
            Mesh3d(Handle::default()),
            Aabb::from_min_max(Vec3::splat(-0.5), Vec3::splat(0.5)),
            GlobalTransform::from_xyz(4.0, 0.0, 0.0),
            ChildOf(root),
        ))
        .id();
    world.run_system_once(place).unwrap();
    assert!((looked_at(&world) - Vec3::new(4.0, 0.0, 0.0)).length() < 1e-3);

    world.entity_mut(first).insert(GlobalTransform::from_xyz(9.0, 0.0, 0.0));
    world.run_system_once(place).unwrap();
    assert!((looked_at(&world) - Vec3::new(4.0, 0.0, 0.0)).length() < 1e-3, "a mesh moving");

    world.spawn((
        Mesh3d(Handle::default()),
        Aabb::from_min_max(Vec3::splat(-0.5), Vec3::splat(0.5)),
        GlobalTransform::from_xyz(-9.0, 0.0, 0.0),
        ChildOf(root),
    ));
    world.run_system_once(place).unwrap();
    assert!(looked_at(&world).length() < 1e-3, "another mesh there: from -9 to 9");

    let other = world.spawn((Transform::default(), GlobalTransform::default())).id();
    for x in [-1.0, 1.0] {
        world.spawn((
            Mesh3d(Handle::default()),
            Aabb::from_min_max(Vec3::splat(-0.5), Vec3::splat(0.5)),
            GlobalTransform::from_xyz(x, 0.0, 20.0),
            ChildOf(other),
        ));
    }
    adopt(&mut world, Some(other)).unwrap();
    world.run_system_once(place).unwrap();
    assert!(
        (looked_at(&world) - Vec3::new(0.0, 0.0, 20.0)).length() < 1e-3,
        "another model, with as many meshes, framed afresh"
    );

    adopt(&mut world, None).unwrap();
    world.run_system_once(place).unwrap();
    assert!(looked_at(&world).length() < 1e-3);
}
