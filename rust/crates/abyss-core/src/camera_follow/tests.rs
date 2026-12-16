use core::time::Duration;

use bevy_camera::{Camera, Camera2d, OrthographicProjection, Projection};
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::system::RunSystemOnce;
use bevy_math::{Rect, Vec2, Vec3};
use bevy_time::Time;
use bevy_transform::components::{GlobalTransform, Transform};

use super::*;
use crate::game::{GameMode, set_mode};

/// A world playing, a camera at the origin seeing 20 units across and 12 up, and a target there.
fn world() -> (World, Entity, Entity) {
    let mut world = World::new();
    world.init_resource::<FollowedCameras>();
    world.init_resource::<Time>();
    set_mode(&mut world, GameMode::Playing);
    let target = world.spawn((Transform::IDENTITY, GlobalTransform::IDENTITY)).id();
    let mut projection = OrthographicProjection::default_2d();
    projection.area = Rect::new(-10.0, -6.0, 10.0, 6.0);
    let camera = world
        .spawn((
            Camera2d,
            Camera::default(),
            Transform::from_xyz(0.0, 0.0, 5.0),
            GlobalTransform::from_xyz(0.0, 0.0, 5.0),
            Projection::Orthographic(projection),
        ))
        .id();
    (world, camera, target)
}

/// One frame `seconds` long, the target at `at` as Bevy would have placed it.
fn step(world: &mut World, target: Entity, at: Vec2, seconds: f32) {
    world.resource_mut::<Time>().advance_by(Duration::from_secs_f32(seconds));
    let place = at.extend(0.0);
    world
        .entity_mut(target)
        .insert((Transform::from_translation(place), GlobalTransform::from_translation(place)));
    world.run_system_once(follow).unwrap();
}

fn camera_at(world: &World, camera: Entity) -> Vec2 {
    let drawn = world.get::<GlobalTransform>(camera).unwrap().translation();
    let said = world.get::<Transform>(camera).unwrap().translation;
    assert_eq!(drawn, said, "what it says is where it is drawn");
    assert_eq!(drawn.z, 5.0, "as far from the screen as it was");
    drawn.truncate()
}

fn near(a: Vec2, b: Vec2) -> bool {
    (a - b).length() < 1e-4
}

/// The camera starts where it aims, then moves only as the target leaves the dead zone, its aim at
/// the zone's edge, catching up most of the way in its Smoothing's seconds; up and down the same
/// where it follows; with no target, it stays.
#[test]
fn a_camera_follows_past_its_dead_zone() {
    let (mut world, camera, target) = world();
    world.entity_mut(camera).insert(CameraFollow2D {
        target: target.to_bits(),
        smoothing: 0.0,
        vertical: VerticalFollow::Follow,
        offset: Vec2::new(0.0, 0.5),
        ..Default::default()
    });

    step(&mut world, target, Vec2::new(4.0, 1.0), 0.0);
    assert!(near(camera_at(&world, camera), Vec2::new(4.0, 1.5)), "where it aims, at once");

    step(&mut world, target, Vec2::new(4.9, 2.0), 0.1);
    assert!(near(camera_at(&world, camera), Vec2::new(4.0, 1.5)), "inside the dead zone");

    step(&mut world, target, Vec2::new(7.0, -1.5), 0.1);
    assert!(
        near(camera_at(&world, camera), Vec2::new(6.0, 0.5)),
        "{:?}",
        camera_at(&world, camera)
    );

    // Smoothed: most of the way there in the time it says.
    world.get_mut::<CameraFollow2D>(camera).unwrap().smoothing = 0.3;
    step(&mut world, target, Vec2::new(17.0, -1.5), 0.1);
    let part = camera_at(&world, camera).x;
    assert!(part > 6.0 && part < 16.0, "{part}");
    for _ in 0..2 {
        step(&mut world, target, Vec2::new(17.0, -1.5), 0.1);
    }
    let most = camera_at(&world, camera).x;
    assert!((most - 16.0).abs() < 0.6, "{most}");

    // Following nothing, it stays where it is.
    world.get_mut::<CameraFollow2D>(camera).unwrap().target = 0;
    let stayed = camera_at(&world, camera);
    step(&mut world, target, Vec2::new(-30.0, 0.0), 0.1);
    assert_eq!(camera_at(&world, camera), stayed);
    assert_eq!(world.resource::<FollowedCameras>().aim_of(camera), Some(Vec2::new(16.0, 0.5)));
}

/// Settling on landing, a jump inside the dead zone leaves the camera where it is, one higher moves
/// it only past the zone, and landing up there brings it to the target; a fall goes down with it,
/// and landing below settles there.
#[test]
fn a_camera_settles_as_its_target_lands() {
    let (mut world, camera, target) = world();
    world.entity_mut(camera).insert(CameraFollow2D {
        target: target.to_bits(),
        smoothing: 0.0,
        ..Default::default()
    });
    let y = |world: &World| camera_at(world, camera).y;

    step(&mut world, target, Vec2::ZERO, 0.0);
    for height in [0.6, 1.2, 1.4, 1.2, 0.6, 0.0] {
        step(&mut world, target, Vec2::new(0.0, height), 0.05);
        assert_eq!(y(&world), 0.0, "a jump of {height}");
    }

    // Up past the zone's top, half of three, and landing on a ledge two and a half up.
    for height in [1.0, 2.0, 2.8] {
        step(&mut world, target, Vec2::new(0.0, height), 0.05);
    }
    assert!((y(&world) - 1.3).abs() < 1e-4, "at the zone's edge: {}", y(&world));
    for _ in 0..4 {
        step(&mut world, target, Vec2::new(0.0, 2.5), 0.05);
    }
    assert!((y(&world) - 2.5).abs() < 1e-4, "settled on the ledge: {}", y(&world));

    // Off it, falling: with the target past the zone's bottom, then settled below.
    for height in [1.5, -0.5, -3.0] {
        step(&mut world, target, Vec2::new(0.0, height), 0.05);
    }
    assert!((y(&world) - -1.5).abs() < 1e-4, "{}", y(&world));
    for _ in 0..4 {
        step(&mut world, target, Vec2::new(0.0, -3.0), 0.05);
    }
    assert!((y(&world) - -3.0).abs() < 1e-4, "{}", y(&world));
}

/// Looking ahead, the camera's aim leads the way the target goes across and turns with it, and stays
/// leading where the target stops.
#[test]
fn a_camera_looks_ahead_the_way_its_target_goes() {
    let (mut world, camera, target) = world();
    world.entity_mut(camera).insert(CameraFollow2D {
        target: target.to_bits(),
        smoothing: 0.0,
        dead_zone: Vec2::ZERO,
        look_ahead: 3.0,
        vertical: VerticalFollow::Follow,
        ..Default::default()
    });

    step(&mut world, target, Vec2::ZERO, 0.0);
    let mut x = 0.0;
    for _ in 0..40 {
        x += 0.1;
        step(&mut world, target, Vec2::new(x, 0.0), 0.05);
    }
    let ahead = camera_at(&world, camera).x - x;
    assert!((ahead - 3.0).abs() < 0.05, "{ahead}");

    for _ in 0..10 {
        step(&mut world, target, Vec2::new(x, 0.0), 0.05);
    }
    assert!((camera_at(&world, camera).x - x - ahead).abs() < 1e-4, "still leading");

    for _ in 0..40 {
        x -= 0.1;
        step(&mut world, target, Vec2::new(x, 0.0), 0.05);
    }
    let behind = camera_at(&world, camera).x - x;
    assert!((behind + 3.0).abs() < 0.05, "{behind}");
}

/// The camera shows nothing outside the smallest box its target is in: a room, and an arena inside
/// it the size of the view, which holds it still; the last one while the target is in none; and the
/// middle of a box narrower than the view.
#[test]
fn a_camera_keeps_inside_the_box_its_target_is_in() {
    let (mut world, camera, target) = world();
    world.entity_mut(camera).insert(CameraFollow2D {
        target: target.to_bits(),
        smoothing: 0.0,
        dead_zone: Vec2::ZERO,
        vertical: VerticalFollow::Follow,
        ..Default::default()
    });
    let room = world
        .spawn((
            CameraBounds2D { size: Vec2::new(40.0, 6.0) },
            GlobalTransform::from_scale(Vec3::new(1.0, 2.0, 1.0)),
        ))
        .id();
    world.spawn((
        CameraBounds2D { size: Vec2::new(20.0, 12.0) },
        GlobalTransform::from_xyz(10.0, 0.0, 0.0),
    ));

    step(&mut world, target, Vec2::new(-18.0, 4.0), 0.0);
    assert!(
        near(camera_at(&world, camera), Vec2::new(-10.0, 0.0)),
        "{:?}",
        camera_at(&world, camera)
    );

    step(&mut world, target, Vec2::new(14.0, -2.0), 0.1);
    assert!(near(camera_at(&world, camera), Vec2::new(10.0, 0.0)), "held in the arena");

    step(&mut world, target, Vec2::new(60.0, 0.0), 0.1);
    assert!(near(camera_at(&world, camera), Vec2::new(10.0, 0.0)), "in none: the arena's still");

    // A box narrower than the view, the room put out of the way.
    world.entity_mut(room).insert(GlobalTransform::from_xyz(-500.0, 0.0, 0.0));
    world.spawn((
        CameraBounds2D { size: Vec2::new(8.0, 4.0) },
        GlobalTransform::from_xyz(60.0, 1.0, 0.0),
    ));
    step(&mut world, target, Vec2::new(62.0, 0.0), 0.1);
    assert!(
        near(camera_at(&world, camera), Vec2::new(60.0, 1.0)),
        "{:?}",
        camera_at(&world, camera)
    );
}

/// While the editor is not playing nothing moves and what was followed is forgotten, so playing again
/// starts the camera where it aims at once; held, it stays.
#[test]
fn a_camera_follows_only_while_the_game_plays() {
    let (mut world, camera, target) = world();
    world.entity_mut(camera).insert(CameraFollow2D {
        target: target.to_bits(),
        smoothing: 1.0,
        ..Default::default()
    });

    set_mode(&mut world, GameMode::Editing);
    step(&mut world, target, Vec2::new(8.0, 0.0), 0.1);
    assert_eq!(camera_at(&world, camera), Vec2::ZERO);

    set_mode(&mut world, GameMode::Playing);
    step(&mut world, target, Vec2::new(8.0, 0.0), 0.1);
    assert_eq!(camera_at(&world, camera), Vec2::new(8.0, 0.0), "at once as it starts");

    set_mode(&mut world, GameMode::Paused);
    step(&mut world, target, Vec2::new(20.0, 0.0), 0.1);
    assert_eq!(camera_at(&world, camera), Vec2::new(8.0, 0.0), "held");

    set_mode(&mut world, GameMode::Editing);
    world.run_system_once(follow).unwrap();
    assert!(world.resource::<FollowedCameras>().aim_of(camera).is_none(), "forgotten");
}

/// A camera under another entity is placed where it follows in the world, what it says under its
/// parent.
#[test]
fn a_camera_under_an_entity_is_placed_in_the_world() {
    let (mut world, camera, target) = world();
    let parent = world
        .spawn((Transform::from_xyz(5.0, 0.0, 0.0), GlobalTransform::from_xyz(5.0, 0.0, 0.0)))
        .id();
    world.entity_mut(camera).insert((
        ChildOf(parent),
        CameraFollow2D { target: target.to_bits(), ..Default::default() },
    ));
    world.entity_mut(camera).insert(GlobalTransform::from_xyz(5.0, 0.0, 5.0));

    step(&mut world, target, Vec2::new(1.0, 2.0), 0.0);
    assert_eq!(
        world.get::<GlobalTransform>(camera).unwrap().translation(),
        Vec3::new(1.0, 2.0, 5.0)
    );
    assert_eq!(world.get::<Transform>(camera).unwrap().translation, Vec3::new(-4.0, 2.0, 5.0));
}

/// What is under a followed camera, and under that, is drawn with it the frame the camera moves,
/// though Bevy placed it under the camera where it was before.
#[test]
fn what_is_under_a_followed_camera_moves_with_it() {
    let (mut world, camera, target) = world();
    world
        .entity_mut(camera)
        .insert(CameraFollow2D { target: target.to_bits(), ..Default::default() });
    let held = world
        .spawn((
            ChildOf(camera),
            Transform::from_xyz(1.0, -1.0, -5.0),
            GlobalTransform::from_xyz(1.0, -1.0, 0.0),
        ))
        .id();
    let under = world
        .spawn((
            ChildOf(held),
            Transform::from_xyz(0.0, 0.5, 0.0),
            GlobalTransform::from_xyz(1.0, -0.5, 0.0),
        ))
        .id();

    step(&mut world, target, Vec2::new(3.0, 2.0), 0.0);
    assert_eq!(camera_at(&world, camera), Vec2::new(3.0, 2.0));
    assert_eq!(world.get::<GlobalTransform>(held).unwrap().translation(), Vec3::new(4.0, 1.0, 0.0));
    assert_eq!(
        world.get::<GlobalTransform>(under).unwrap().translation(),
        Vec3::new(4.0, 1.5, 0.0)
    );
}

/// A shake moves a camera about where it is, less as it fades, back where it was once it is over; a
/// stronger one takes over and a weaker one does not; a Pixel Perfect Camera by whole art pixels;
/// and what is no camera, no distance or no time is refused.
#[test]
fn a_camera_is_shaken_about_where_it_is() {
    let (mut world, camera, target) = world();
    world
        .entity_mut(camera)
        .insert((Transform::from_xyz(1.0, 2.0, 5.0), GlobalTransform::from_xyz(1.0, 2.0, 5.0)));

    shake(&mut world, camera, 0.5, 0.4).unwrap();
    let mut furthest: f32 = 0.0;
    for frame in 1..=3 {
        step(&mut world, target, Vec2::ZERO, 0.1);
        let off = (camera_at(&world, camera) - Vec2::new(1.0, 2.0)).length();
        let reach = 0.5 * (1.0 - frame as f32 * 0.1 / 0.4).powi(2);
        assert!(off <= reach + 1e-4, "frame {frame}: {off} past {reach}");
        furthest = furthest.max(off);
    }
    assert!(furthest > 0.0, "it moved");
    step(&mut world, target, Vec2::ZERO, 0.2);
    assert!(near(camera_at(&world, camera), Vec2::new(1.0, 2.0)), "back where it was");
    assert!(world.resource::<FollowedCameras>().shaking.is_empty());

    // A weaker shake does not take over a stronger one.
    shake(&mut world, camera, 1.0, 1.0).unwrap();
    shake(&mut world, camera, 0.1, 5.0).unwrap();
    assert_eq!(world.resource::<FollowedCameras>().shaking[&camera].strength, 1.0);
    shake(&mut world, camera, 2.0, 0.5).unwrap();
    assert_eq!(world.resource::<FollowedCameras>().shaking[&camera].seconds, 0.5);

    // By whole art pixels.
    world.entity_mut(camera).insert(crate::pixel_camera::PixelPerfectCamera {
        pixels_per_unit: 32.0,
        ..Default::default()
    });
    for _ in 0..3 {
        step(&mut world, target, Vec2::ZERO, 0.05);
        let off = (camera_at(&world, camera) - Vec2::new(1.0, 2.0)) * 32.0;
        assert!((off - off.round()).length() < 1e-3, "{off}");
    }

    assert!(matches!(shake(&mut world, target, 1.0, 1.0), Err(AbyssError::InvalidCameraEffect(_))));
    assert!(matches!(
        shake(&mut world, camera, -1.0, 1.0),
        Err(AbyssError::InvalidCameraEffect(_))
    ));
    assert!(matches!(shake(&mut world, camera, 1.0, 0.0), Err(AbyssError::InvalidCameraEffect(_))));
    assert!(matches!(
        shake(&mut world, camera, f32::NAN, 1.0),
        Err(AbyssError::InvalidCameraEffect(_))
    ));
}

/// A camera's Target is an entity slot, and both components are offered.
#[test]
fn the_target_is_an_entity_slot_and_both_are_offered() {
    let mut app = bevy_app::App::new();
    app.init_resource::<bevy_ecs::reflect::AppTypeRegistry>();
    install(&mut app);
    let world = app.world_mut();
    let id = world.register_component::<CameraFollow2D>();
    let hints = crate::hint::hints_of(world, id);
    assert!(hints.iter().any(|hint| hint.field == "target" && hint.entity), "{hints:?}");
    assert!(!hints.iter().any(|hint| hint.field != "target" && hint.entity));
    assert_eq!(CameraFollow2D::default().target, 0, "following nothing");
    assert_eq!(
        kept_in(
            Vec2::new(3.0, 0.0),
            Rect::new(-1.0, -1.0, 1.0, 1.0),
            Rect::new(0.0, 0.0, 10.0, 10.0)
        ),
        Vec2::new(3.0, 1.0)
    );
}
