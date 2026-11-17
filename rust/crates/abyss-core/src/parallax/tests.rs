use core::time::Duration;

use bevy_camera::{Camera, Camera2d, OrthographicProjection, Projection};
use bevy_ecs::system::RunSystemOnce;
use bevy_math::{IVec2, Rect, Vec2, Vec3};
use bevy_sprite::Sprite;
use bevy_time::Time;
use bevy_transform::components::{GlobalTransform, Transform};

use super::*;
use crate::game::{GameMode, set_mode};

/// A world playing, its game's camera at the origin seeing 20 units across and 12 up.
fn world() -> (World, Entity) {
    let mut world = World::new();
    world.init_resource::<ParallaxLayers>();
    world.init_resource::<Time>();
    set_mode(&mut world, GameMode::Playing);
    let mut projection = OrthographicProjection::default_2d();
    projection.area = Rect::new(-10.0, -6.0, 10.0, 6.0);
    let camera = world
        .spawn((
            Camera2d,
            Camera::default(),
            GlobalTransform::IDENTITY,
            Projection::Orthographic(projection),
        ))
        .id();
    (world, camera)
}

/// A layer at `at`, as Bevy would have placed it.
fn layer(world: &mut World, layer: Parallax2D, at: Vec3) -> Entity {
    world
        .spawn((layer, Transform::from_translation(at), GlobalTransform::from_translation(at)))
        .id()
}

fn drawn_at(world: &World, entity: Entity) -> Vec3 {
    world.get::<GlobalTransform>(entity).unwrap().translation()
}

/// A layer is drawn where it is placed as it is first drawn while the game plays, then shifted by how
/// far the camera has moved since, times one less its Speed, what is under it with it; while the
/// editor is not playing, where it is placed; and drifting on its own while the game plays, not
/// while it is held.
#[test]
fn a_layer_moves_by_how_far_the_camera_has_less_its_speed() {
    let (mut world, camera) = world();
    let far = layer(
        &mut world,
        Parallax2D { speed: Vec2::new(0.25, 1.0), ..Default::default() },
        Vec3::new(5.0, 0.0, -1.0),
    );
    let under = world
        .spawn((
            Transform::from_xyz(1.0, 2.0, 0.0),
            GlobalTransform::from_xyz(6.0, 2.0, -1.0),
            ChildOf(far),
        ))
        .id();
    world.run_system_once(shift).unwrap();
    assert_eq!(drawn_at(&world, far), Vec3::new(5.0, 0.0, -1.0), "as placed as it is first seen");

    world.entity_mut(camera).insert(GlobalTransform::from_xyz(8.0, 4.0, 0.0));
    world.run_system_once(shift).unwrap();
    assert_eq!(world.resource::<ParallaxLayers>().shift_of(far), Some(Vec2::new(6.0, 0.0)));
    assert_eq!(drawn_at(&world, far), Vec3::new(11.0, 0.0, -1.0));
    assert_eq!(drawn_at(&world, under), Vec3::new(12.0, 2.0, -1.0), "under it, with it");
    assert_eq!(
        world.get::<Transform>(far).unwrap().translation,
        Vec3::new(5.0, 0.0, -1.0),
        "what it says kept"
    );

    // Editing: where it is placed, the camera wherever it is.
    set_mode(&mut world, GameMode::Editing);
    world.run_system_once(shift).unwrap();
    assert_eq!(drawn_at(&world, far), Vec3::new(5.0, 0.0, -1.0));

    // Playing again: from where the camera is now; drifting as the clock goes, not while held.
    set_mode(&mut world, GameMode::Playing);
    world.get_mut::<Parallax2D>(far).unwrap().drift = Vec2::new(2.0, 0.0);
    world.resource_mut::<Time>().advance_by(Duration::from_millis(500));
    world.run_system_once(shift).unwrap();
    assert_eq!(drawn_at(&world, far), Vec3::new(6.0, 0.0, -1.0), "half a second at two a second");
    set_mode(&mut world, GameMode::Paused);
    world.resource_mut::<Time>().advance_by(Duration::from_millis(500));
    world.run_system_once(shift).unwrap();
    assert_eq!(drawn_at(&world, far), Vec3::new(6.0, 0.0, -1.0));

    // A layer under a layer moves with it alone.
    set_mode(&mut world, GameMode::Playing);
    let inner = world
        .spawn((
            Parallax2D::default(),
            Transform::IDENTITY,
            GlobalTransform::IDENTITY,
            ChildOf(far),
        ))
        .id();
    world.run_system_once(shift).unwrap();
    assert_eq!(world.resource::<ParallaxLayers>().shift_of(inner), None);
}

/// A layer that repeats is drawn again that far apart, as often as fills the camera's view and one
/// more each side, by copies the engine owns of what is drawn of it; a copy follows its original's
/// sprite as it changes; and taken off, its copies go.
#[test]
fn a_repeated_layer_fills_the_cameras_view() {
    let (mut world, camera) = world();
    let hills = layer(
        &mut world,
        Parallax2D {
            speed: Vec2::new(0.5, 1.0),
            repeat: Vec2::new(4.0, 0.0),
            ..Default::default()
        },
        Vec3::new(5.0, 0.0, 0.0),
    );
    world.entity_mut(hills).insert(Sprite::from_color(bevy_color::Color::WHITE, Vec2::ONE));
    world.run_system_once(shift).unwrap();

    let copies = world.resource::<ParallaxLayers>().copies_of(hills);
    let steps: Vec<i32> = copies.iter().map(|(step, _)| step.x).collect();
    assert_eq!(steps, [-5, -4, -3, -2, -1, 1, 2, 3], "from 14 left of the camera to 14 right");
    for (step, copy) in &copies {
        assert_eq!(drawn_at(&world, *copy), Vec3::new(5.0 + 4.0 * step.x as f32, 0.0, 0.0));
        let found = world.entity(*copy);
        assert!(found.contains::<crate::engine::EngineOwned>() && found.contains::<Sprite>());
        assert!(!found.contains::<Parallax2D>(), "a copy is drawn, not a layer");
    }

    // The camera far along: copies where it is, the layer shifted half as far.
    world.entity_mut(camera).insert(GlobalTransform::from_xyz(100.0, 0.0, 0.0));
    world.run_system_once(shift).unwrap();
    let at = drawn_at(&world, hills).x;
    assert_eq!(at, 55.0);
    let copies = world.resource::<ParallaxLayers>().copies_of(hills);
    let reach: Vec<f32> = copies.iter().map(|(_, copy)| drawn_at(&world, *copy).x).collect();
    assert!(reach.iter().any(|x| *x <= 86.0) && reach.iter().any(|x| *x >= 114.0), "{reach:?}");

    // Sorted in the groups the layer is: its own.
    world.entity_mut(hills).insert(crate::sprite::SortingGroup { order: 5, ..Default::default() });
    let (_, copy) = world.resource::<ParallaxLayers>().copies_of(hills)[0];
    let order = crate::sprite::draw_order(&world, copy).unwrap();
    assert_eq!(order.groups.iter().map(|(_, group)| *group).collect::<Vec<_>>(), [hills]);

    // The sprite changed: each copy given it.
    world.get_mut::<Sprite>(hills).unwrap().flip_x = true;
    world.run_system_once(shift).unwrap();
    let (_, copy) = world.resource::<ParallaxLayers>().copies_of(hills)[0];
    assert!(world.get::<Sprite>(copy).unwrap().flip_x);

    world.entity_mut(hills).remove::<Parallax2D>();
    world.run_system_once(shift).unwrap();
    assert_eq!(world.query_filtered::<(), With<ParallaxCopy>>().iter(&world).count(), 0);
    assert!(world.resource::<ParallaxLayers>().copies_of(hills).is_empty());
}

/// The steps a repeated layer is copied at reach a step past the camera's view each side, none at the
/// layer itself, and no more than so many each way.
#[test]
fn the_steps_reach_past_the_view() {
    let wanted = steps(Vec2::ZERO, Vec2::new(10.0, 0.0), Vec2::ZERO, Vec2::new(20.0, 12.0));
    assert_eq!(wanted, [IVec2::new(-2, 0), IVec2::new(-1, 0), IVec2::new(1, 0), IVec2::new(2, 0)]);
    let both = steps(Vec2::ZERO, Vec2::new(10.0, 10.0), Vec2::ZERO, Vec2::new(20.0, 12.0));
    assert_eq!(both.len(), 5 * 5 - 1);
    let tiny = steps(Vec2::ZERO, Vec2::new(0.001, 0.0), Vec2::ZERO, Vec2::new(20.0, 12.0));
    assert_eq!(tiny.len(), 2 * 32);
}
