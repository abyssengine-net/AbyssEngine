use core::time::Duration;

use bevy_camera::{Camera, Camera3d, CameraProjection, PerspectiveProjection, Projection};
use bevy_ecs::entity_disabling::Disabled;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::system::RunSystemOnce;
use bevy_math::Vec2;
use bevy_window::{CursorGrabMode, CursorOptions, PrimaryWindow};
use serde_json::json;

use super::*;
use crate::camera_follow::{FollowedCameras, follow, shake};
use crate::game::{GameMode, set_mode};
use crate::input::actions::{ActionSet, Devices, PadAxis, PadReading};

/// A world playing, a perspective camera with a director at the origin, and a player at
/// (0, 0, 5) facing along -Z.
fn world() -> (World, Entity, Entity) {
    let mut world = World::new();
    world.init_resource::<DirectedCameras>();
    world.init_resource::<FollowedCameras>();
    world.init_resource::<Time>();
    set_mode(&mut world, GameMode::Playing);
    let camera = world
        .spawn((
            Camera3d::default(),
            Camera::default(),
            CameraDirector,
            Transform::IDENTITY,
            GlobalTransform::IDENTITY,
            Projection::Perspective(PerspectiveProjection::default()),
        ))
        .id();
    let player = world.spawn(placed(Vec3::new(0.0, 0.0, 5.0), Quat::IDENTITY)).id();
    (world, camera, player)
}

fn placed(at: Vec3, turn: Quat) -> (Transform, GlobalTransform) {
    let transform = Transform::from_translation(at).with_rotation(turn);
    (transform, GlobalTransform::from(transform))
}

/// A shot of `priority` at `at`, blending in over `blend_in` seconds, linearly.
fn shot(world: &mut World, priority: i32, at: Vec3, blend_in: f32) -> Entity {
    world
        .spawn((
            CameraShot { priority, blend_in, blend_curve: BlendCurve::Linear, ..default() },
            placed(at, Quat::IDENTITY),
        ))
        .id()
}

fn default<T: Default>() -> T {
    T::default()
}

/// One frame `seconds` long.
fn step(world: &mut World, seconds: f32) {
    world.resource_mut::<Time>().advance_by(Duration::from_secs_f32(seconds));
    world.run_system_once(direct).unwrap();
}

/// Where `camera` is drawn, checked to be where it says it is.
fn camera_at(world: &World, camera: Entity) -> Vec3 {
    let drawn = world.get::<GlobalTransform>(camera).unwrap().translation();
    let said = world.get::<Transform>(camera).unwrap().translation;
    assert!(near(drawn, said), "what it says, {said}, is where it is drawn, {drawn}");
    drawn
}

fn facing(world: &World, entity: Entity) -> Vec3 {
    world.get::<GlobalTransform>(entity).unwrap().rotation() * Vec3::NEG_Z
}

fn fov(world: &World, camera: Entity) -> f32 {
    match world.get::<Projection>(camera).unwrap() {
        Projection::Perspective(perspective) => perspective.fov.to_degrees(),
        _ => panic!("no perspective"),
    }
}

fn near(a: Vec3, b: Vec3) -> bool {
    (a - b).length() < 1e-3
}

fn close(a: f32, b: f32) -> bool {
    (a - b).abs() < 1e-3
}

/// The live shot is the one of the highest priority, and of two alike, the one enabled last;
/// disabling it hands the camera back, and one enabled again counts as enabled last.
#[test]
fn the_live_shot_is_the_highest_and_the_last_enabled() {
    let (mut world, camera, _) = world();
    let low = shot(&mut world, 5, Vec3::new(1.0, 0.0, 0.0), 0.0);
    let high = shot(&mut world, 10, Vec3::new(2.0, 0.0, 0.0), 0.0);
    step(&mut world, 0.1);
    assert_eq!(world.resource::<DirectedCameras>().live_shot(camera), Some(high));
    assert!(near(camera_at(&world, camera), Vec3::new(2.0, 0.0, 0.0)));

    let alike = shot(&mut world, 10, Vec3::new(3.0, 0.0, 0.0), 0.0);
    step(&mut world, 0.1);
    assert_eq!(world.resource::<DirectedCameras>().live_shot(camera), Some(alike));

    world.entity_mut(alike).insert(Disabled);
    step(&mut world, 0.1);
    assert_eq!(world.resource::<DirectedCameras>().live_shot(camera), Some(high));

    world.entity_mut(high).insert(Disabled);
    step(&mut world, 0.1);
    assert_eq!(world.resource::<DirectedCameras>().live_shot(camera), Some(low));
    assert!(near(camera_at(&world, camera), Vec3::new(1.0, 0.0, 0.0)));

    world.entity_mut(high).remove::<Disabled>();
    world.entity_mut(alike).remove::<Disabled>();
    step(&mut world, 0.1);
    assert_eq!(
        world.resource::<DirectedCameras>().live_shot(camera),
        Some(alike),
        "both enabled again, the later of the two"
    );

    for each in [low, high, alike] {
        world.entity_mut(each).insert(Disabled);
    }
    world.entity_mut(camera).insert(placed(Vec3::new(9.0, 0.0, 0.0), Quat::IDENTITY));
    step(&mut world, 0.1);
    assert_eq!(world.resource::<DirectedCameras>().live_shot(camera), None);
    assert!(near(camera_at(&world, camera), Vec3::new(9.0, 0.0, 0.0)), "left where it is");
}

/// A camera goes to a shot made live over its Blend In, from the shot before, which keeps moving;
/// a blend cut short by another starts from where the camera was. The first shot is cut to.
#[test]
fn a_camera_blends_from_the_shot_before() {
    let (mut world, camera, _) = world();
    let first = shot(&mut world, 10, Vec3::ZERO, 1.0);
    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), Vec3::ZERO), "cut to at the start");

    let second = shot(&mut world, 20, Vec3::new(10.0, 0.0, 0.0), 1.0);
    step(&mut world, 0.25);
    assert!(near(camera_at(&world, camera), Vec3::new(2.5, 0.0, 0.0)), "a quarter of the way");

    // The shot it comes from moves, and the blend with it.
    world.entity_mut(first).insert(placed(Vec3::new(0.0, 4.0, 0.0), Quat::IDENTITY));
    step(&mut world, 0.25);
    assert!(near(camera_at(&world, camera), Vec3::new(5.0, 2.0, 0.0)), "half way");

    // Cut short by a third, from where it is.
    shot(&mut world, 30, Vec3::new(5.0, 2.0, 10.0), 1.0);
    step(&mut world, 0.5);
    assert!(near(camera_at(&world, camera), Vec3::new(5.0, 2.0, 5.0)));
    step(&mut world, 0.6);
    assert!(near(camera_at(&world, camera), Vec3::new(5.0, 2.0, 10.0)), "there");
    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), Vec3::new(5.0, 2.0, 10.0)), "and stays");
    assert!(world.get::<CameraShot>(second).is_some());
}

/// Easing in and out, a blend is slower at its ends than at its middle; the camera's field of
/// view goes with it.
#[test]
fn a_blend_eases_and_takes_the_field_of_view() {
    let (mut world, camera, _) = world();
    let first = shot(&mut world, 10, Vec3::ZERO, 0.0);
    world.get_mut::<CameraShot>(first).unwrap().field_of_view = 40.0;
    step(&mut world, 0.1);
    assert!(close(fov(&world, camera), 40.0));

    let second = shot(&mut world, 20, Vec3::new(10.0, 0.0, 0.0), 1.0);
    let mut eased = world.get_mut::<CameraShot>(second).unwrap();
    eased.blend_curve = BlendCurve::EaseInOut;
    eased.field_of_view = 80.0;
    step(&mut world, 0.25);
    let quarter = camera_at(&world, camera).x;
    assert!(close(quarter, 10.0 * 0.15625), "slow at first: {quarter}");
    step(&mut world, 0.25);
    assert!(close(camera_at(&world, camera).x, 5.0));
    assert!(close(fov(&world, camera), 60.0));
    let Some(Projection::Perspective(perspective)) = world.get::<Projection>(camera) else {
        panic!("no perspective");
    };
    assert_eq!(
        world.get::<Camera>(camera).unwrap().computed.clip_from_view,
        perspective.get_clip_from_view(),
        "drawn this frame as it sees"
    );
    step(&mut world, 0.5);
    assert!(close(fov(&world, camera), 80.0));
}

/// A first-person shot is at its target's eyes, turned as the target is, and its own transform says
/// so; a parent of the shot does not change where it is.
#[test]
fn a_first_person_shot_is_at_its_targets_eyes() {
    let (mut world, camera, player) = world();
    let eyes = shot(&mut world, 10, Vec3::ZERO, 0.0);
    world
        .entity_mut(eyes)
        .insert(FirstPerson { target: player.to_bits(), eye_offset: Vec3::new(0.0, 1.5, -0.2) });
    let turned = Quat::from_rotation_y(core::f32::consts::FRAC_PI_2);
    world.entity_mut(player).insert(placed(Vec3::new(0.0, 0.0, 5.0), turned));
    step(&mut world, 0.1);

    let at = Vec3::new(-0.2, 1.5, 5.0);
    assert!(near(camera_at(&world, camera), at), "{}", camera_at(&world, camera));
    assert!(near(facing(&world, camera), Vec3::NEG_X), "faces the way the player does");
    assert!(near(world.get::<Transform>(eyes).unwrap().translation, at), "the shot says where");

    let parent = world.spawn(placed(Vec3::new(3.0, 0.0, 0.0), Quat::IDENTITY)).id();
    world.entity_mut(eyes).insert(ChildOf(parent));
    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), at));
    assert!(near(world.get::<Transform>(eyes).unwrap().translation, at - Vec3::X * 3.0));
}

/// A Look Control turns its shot by its yaw and pitch, and a Look At Target turns it toward the
/// target, its Look Control following so the view stays when the target goes.
#[test]
fn a_shot_turns_by_its_angles_or_toward_its_target() {
    let (mut world, camera, player) = world();
    let view = shot(&mut world, 10, Vec3::ZERO, 0.0);
    world.entity_mut(view).insert(LookControl { yaw: 90.0, pitch: 0.0, ..default() });
    step(&mut world, 0.1);
    assert!(near(facing(&world, camera), Vec3::NEG_X), "90 degrees to the left of -Z");

    world.entity_mut(view).insert(LookAtTarget { target: player.to_bits(), offset: Vec3::Y * 5.0 });
    step(&mut world, 0.1);
    let toward = Vec3::new(0.0, 5.0, 5.0).normalize();
    assert!(near(facing(&world, camera), toward), "{}", facing(&world, camera));
    let look = *world.get::<LookControl>(view).unwrap();
    assert!(close(look.yaw.abs(), 180.0) && close(look.pitch, 45.0), "{look:?}");

    world.entity_mut(view).remove::<LookAtTarget>();
    step(&mut world, 0.1);
    assert!(near(facing(&world, camera), toward), "where it was looking");
}

/// The player's input, as the engine reads it: a Look action on the mouse's motion and the right
/// stick, and its identity.
fn looking(world: &mut World) -> u64 {
    let file = json!({"abyssInput": 1, "maps": [{"id": "0000000000000001", "name": "Player",
        "priority": 0, "enabled": true, "actions": [{"id": "00000000000000aa", "name": "Look",
        "type": "Vector2", "bindings": [
            {"id": "0000000000000002", "mouse": "Motion"},
            {"id": "0000000000000003", "stick": "Right", "deadzone": 0.0}]}]}]});
    let mut actions = InputActions::default();
    actions.use_set(ActionSet::parse(&file.to_string()).unwrap());
    world.insert_resource(actions);
    0xaa
}

fn read(world: &mut World, devices: &Devices, seconds: f32) {
    world.resource_mut::<InputActions>().advance(devices, seconds);
}

fn stick(x: f32, y: f32) -> Devices {
    let mut pad = PadReading::default();
    pad.axes[PadAxis::RightStickX as usize] = x;
    pad.axes[PadAxis::RightStickY as usize] = y;
    Devices { pads: vec![pad], ..Devices::default() }
}

/// The live shot turns by its Look Action: the mouse by its sensitivity a count while the window
/// holds the cursor, and a stick by its speed for the frame's seconds; up looks up unless inverted,
/// and no further than its limits. A shot that is not live reads nothing.
#[test]
fn the_live_shot_turns_by_its_look_action() {
    let (mut world, _, _) = world();
    let look = looking(&mut world);
    let view = shot(&mut world, 10, Vec3::ZERO, 0.0);
    let other = shot(&mut world, 0, Vec3::ZERO, 0.0);
    let control = LookControl { look_action: look, pitch_max: 30.0, ..default() };
    world.entity_mut(view).insert(control);
    world.entity_mut(other).insert(control);
    let window = world
        .spawn((PrimaryWindow, CursorOptions { grab_mode: CursorGrabMode::None, ..default() }))
        .id();

    let moved = Devices { motion: Vec2::new(100.0, 0.0), ..Devices::default() };
    read(&mut world, &moved, 0.1);
    step(&mut world, 0.1);
    assert_eq!(world.get::<LookControl>(view).unwrap().yaw, 0.0, "the cursor is free");

    world.get_mut::<CursorOptions>(window).unwrap().grab_mode = CursorGrabMode::Locked;
    read(&mut world, &moved, 0.1);
    step(&mut world, 0.1);
    assert!(close(world.get::<LookControl>(view).unwrap().yaw, -10.0), "right turns right");

    read(&mut world, &stick(0.0, 0.5), 0.1);
    step(&mut world, 0.1);
    assert!(close(world.get::<LookControl>(view).unwrap().pitch, 9.0), "up, 180 a second x 0.1");

    world.get_mut::<LookControl>(view).unwrap().invert_y = true;
    read(&mut world, &stick(0.0, 0.5), 0.1);
    step(&mut world, 0.1);
    assert!(close(world.get::<LookControl>(view).unwrap().pitch, 0.0), "inverted");

    world.get_mut::<LookControl>(view).unwrap().invert_y = false;
    read(&mut world, &stick(0.0, 1.0), 1.0);
    step(&mut world, 1.0);
    assert!(close(world.get::<LookControl>(view).unwrap().pitch, 30.0), "held at its limit");

    let still = *world.get::<LookControl>(other).unwrap();
    assert_eq!((still.yaw, still.pitch), (0.0, 0.0), "not live, so not turned");

    world.get_mut::<LookControl>(view).unwrap().reads_input = false;
    read(&mut world, &moved, 0.1);
    step(&mut world, 0.1);
    assert!(close(world.get::<LookControl>(view).unwrap().yaw, -10.0), "reads nothing");
}

/// Smoothed, the view turns most of the way in its seconds, and all of it in the end.
#[test]
fn a_smoothed_look_catches_up() {
    let (mut world, _, _) = world();
    let look = looking(&mut world);
    let view = shot(&mut world, 10, Vec3::ZERO, 0.0);
    world.entity_mut(view).insert(LookControl { look_action: look, smoothing: 0.3, ..default() });
    world.spawn((PrimaryWindow, CursorOptions { grab_mode: CursorGrabMode::Locked, ..default() }));

    read(&mut world, &Devices { motion: Vec2::new(-100.0, 0.0), ..Devices::default() }, 0.1);
    step(&mut world, 0.1);
    let first = world.get::<LookControl>(view).unwrap().yaw;
    assert!(first > 0.0 && first < 10.0, "part of the way: {first}");
    for _ in 0..30 {
        read(&mut world, &Devices::default(), 0.1);
        step(&mut world, 0.1);
    }
    assert!(close(world.get::<LookControl>(view).unwrap().yaw, 10.0));
}

/// A shot made live looks the way the view did, within its limits.
#[test]
fn a_shot_made_live_looks_the_way_the_view_did() {
    let (mut world, _, _) = world();
    let hip = shot(&mut world, 10, Vec3::ZERO, 0.0);
    world.entity_mut(hip).insert(LookControl { yaw: 30.0, pitch: 50.0, ..default() });
    step(&mut world, 0.1);

    let aim = shot(&mut world, 20, Vec3::ZERO, 0.2);
    world.entity_mut(aim).insert(LookControl { pitch_max: 40.0, ..default() });
    step(&mut world, 0.1);
    let look = *world.get::<LookControl>(aim).unwrap();
    assert!(close(look.yaw, 30.0) && close(look.pitch, 40.0), "{look:?}");
}

/// Play stopped, every director and shot is forgotten, and the camera is no longer moved; paused,
/// it stays where it is.
#[test]
fn nothing_moves_while_the_game_does_not_play() {
    let (mut world, camera, _) = world();
    shot(&mut world, 10, Vec3::X, 0.0);
    set_mode(&mut world, GameMode::Paused);
    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), Vec3::ZERO));

    set_mode(&mut world, GameMode::Playing);
    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), Vec3::X));

    set_mode(&mut world, GameMode::Editing);
    step(&mut world, 0.1);
    assert_eq!(world.resource::<DirectedCameras>().live_shot(camera), None);
}

/// A shaken 3D camera turns about its own axes and moves a little, from where its director puts
/// it each frame, and is back at its shot when the shake is over.
#[test]
fn a_3d_camera_shakes_by_turning_from_its_shot() {
    let (mut world, camera, _) = world();
    shot(&mut world, 10, Vec3::new(0.0, 2.0, 0.0), 0.0);
    let frame = |world: &mut World| {
        step(world, 0.05);
        world.run_system_once(follow).unwrap();
    };
    frame(&mut world);
    shake(&mut world, camera, 3.0, 0.5).unwrap();

    let mut turned = 0f32;
    for _ in 0..9 {
        frame(&mut world);
        let angle = facing(&world, camera).angle_between(Vec3::NEG_Z).to_degrees();
        turned = turned.max(angle);
        assert!(angle <= 3.0 * 1.5, "no further than its strength: {angle}");
        let at = camera_at(&world, camera);
        assert!((at - Vec3::new(0.0, 2.0, 0.0)).length() <= 3.0 * 0.02 + 1e-4, "{at}");
    }
    assert!(turned > 0.3, "it turned: {turned}");

    for _ in 0..4 {
        frame(&mut world);
    }
    assert!(near(camera_at(&world, camera), Vec3::new(0.0, 2.0, 0.0)));
    assert!(near(facing(&world, camera), Vec3::NEG_Z), "back at its shot");
}

/// A shaken 3D camera nobody moves is back where it was when the shake is over.
#[test]
fn a_3d_camera_alone_is_put_back_after_its_shake() {
    let (mut world, camera, _) = world();
    world.entity_mut(camera).remove::<CameraDirector>();
    let turn = Quat::from_rotation_y(0.4);
    world.entity_mut(camera).insert(placed(Vec3::new(1.0, 2.0, 3.0), turn));
    shake(&mut world, camera, 5.0, 0.3).unwrap();
    for _ in 0..10 {
        world.resource_mut::<Time>().advance_by(Duration::from_secs_f32(0.05));
        world.run_system_once(follow).unwrap();
    }
    assert!(near(camera_at(&world, camera), Vec3::new(1.0, 2.0, 3.0)));
    assert!(near(facing(&world, camera), turn * Vec3::NEG_Z));
}

/// Whether `entity` is drawn as what it says under `above`.
fn drawn_under(world: &World, entity: Entity, above: Entity) -> bool {
    let above = world.get::<GlobalTransform>(above).unwrap();
    let local = *world.get::<Transform>(entity).unwrap();
    let drawn = world.get::<GlobalTransform>(entity).unwrap();
    drawn.affine().abs_diff_eq(above.mul_transform(local).affine(), 1e-4)
}

/// What is under a directed camera, a held gun and what is under that, is drawn with it the frame
/// the camera moves and turns, though Bevy placed it under the camera where it was before.
#[test]
fn what_is_under_a_directed_camera_moves_with_it() {
    let (mut world, camera, _) = world();
    let gun =
        world.spawn((ChildOf(camera), placed(Vec3::new(0.3, -0.2, -0.5), Quat::IDENTITY))).id();
    let sight = world.spawn((ChildOf(gun), placed(Vec3::new(0.0, 0.1, 0.0), Quat::IDENTITY))).id();
    let view = shot(&mut world, 10, Vec3::new(2.0, 1.0, 0.0), 0.0);
    let turned = Quat::from_rotation_y(core::f32::consts::FRAC_PI_2);
    world.entity_mut(view).insert(placed(Vec3::new(2.0, 1.0, 0.0), turned));

    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), Vec3::new(2.0, 1.0, 0.0)));
    assert!(drawn_under(&world, gun, camera), "the gun with the camera");
    assert!(drawn_under(&world, sight, gun), "and what is under the gun with it");
    let at = world.get::<GlobalTransform>(sight).unwrap().translation();
    assert!(near(at, Vec3::new(1.5, 0.9, -0.3)), "{at}");
    assert_eq!(world.get::<Transform>(gun).unwrap().translation, Vec3::new(0.3, -0.2, -0.5));
}

/// The Z of the wall [`wall`] puts across the world.
const WALL: f32 = 7.0;

/// A provider whose world is a wall across Z 7, facing -Z: a move going into it within its radius
/// meets it, on entity 9, its middle left 0.002 clear of it.
unsafe extern "C" fn wall(
    _: *mut std::ffi::c_void,
    casts: *const ColliderCast,
    count: u32,
    _: u32,
    hits: *mut ColliderHit,
) -> i32 {
    // SAFETY: the engine gives as many casts and hits as `count`.
    let (casts, hits) = unsafe {
        (
            std::slice::from_raw_parts(casts, count as usize),
            std::slice::from_raw_parts_mut(hits, count as usize),
        )
    };
    for (cast, hit) in casts.iter().zip(hits) {
        let (from, to) = (cast.from[2] + cast.radius, cast.to[2] + cast.radius);
        if from <= WALL && to > WALL {
            let along = (WALL - from) / (to - from);
            let at = |axis: usize| cast.from[axis] + (cast.to[axis] - cast.from[axis]) * along;
            *hit = ColliderHit {
                fraction: along,
                point: [at(0), at(1), at(2) - 0.002],
                normal: [0.0, 0.0, -1.0],
                met: true,
                entity: 9,
            };
        }
    }
    0
}

/// Puts [`wall`] in the world, as a physics package's colliders, 3D.
fn build_wall(world: &mut World) {
    let mut colliders = world.get_resource_or_init::<Colliders>();
    // SAFETY: the wall never reads its context.
    unsafe {
        colliders
            .register(
                "walls",
                "Walls",
                false,
                crate::colliders::COLLIDERS_VERSION,
                wall,
                std::ptr::null_mut(),
            )
            .unwrap();
    }
}

/// A Third Person shot of `priority` following `target` at once, with a Look Control.
fn behind(world: &mut World, priority: i32, target: Entity) -> Entity {
    let view = shot(world, priority, Vec3::ZERO, 0.0);
    world.entity_mut(view).insert((
        ThirdPerson { target: target.to_bits(), follow_lag: 0.0, ..default() },
        LookControl::default(),
    ));
    view
}

/// A Third Person shot is its distance behind its pivot, turned by its Look Control, and its
/// shoulder to the right; with no Look Control, level behind the way its target faces. It wins
/// over a First Person on the same shot, and with no target it is not there.
#[test]
fn a_third_person_shot_is_behind_its_target() {
    let (mut world, camera, player) = world();
    let view = behind(&mut world, 10, player);
    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), Vec3::new(0.0, 1.5, 9.0)), "4 behind, 1.5 up");
    assert!(near(facing(&world, camera), Vec3::NEG_Z));
    assert!(near(world.get::<Transform>(view).unwrap().translation, Vec3::new(0.0, 1.5, 9.0)));

    let mut third = world.get_mut::<ThirdPerson>(view).unwrap();
    third.shoulder = 0.5;
    let mut look = world.get_mut::<LookControl>(view).unwrap();
    look.yaw = 90.0;
    step(&mut world, 0.1);
    assert!(
        near(camera_at(&world, camera), Vec3::new(4.0, 1.5, 4.5)),
        "facing -X, its right is -Z: {}",
        camera_at(&world, camera)
    );
    assert!(near(facing(&world, camera), Vec3::NEG_X));

    world.entity_mut(view).remove::<LookControl>();
    world.get_mut::<ThirdPerson>(view).unwrap().shoulder = 0.0;
    let turned = Quat::from_rotation_y(-core::f32::consts::FRAC_PI_2);
    world.entity_mut(player).insert(placed(Vec3::new(0.0, 0.0, 5.0), turned));
    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), Vec3::new(-4.0, 1.5, 5.0)), "behind it, facing +X");
    assert!(near(facing(&world, camera), Vec3::X));

    world.entity_mut(view).insert(FirstPerson { target: player.to_bits(), ..default() });
    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), Vec3::new(-4.0, 1.5, 5.0)), "Third Person wins");

    world.get_mut::<ThirdPerson>(view).unwrap().target = 0;
    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), Vec3::new(0.0, 1.6, 5.0)), "at the eyes instead");
}

/// A wall between the pivot and the view brings the view in front of it at once, its radius
/// clear; gone, the view goes back out over a moment. With Avoid Walls off it goes through.
#[test]
fn a_wall_brings_a_third_person_shot_in_at_once_and_it_eases_back_out() {
    let (mut world, camera, player) = world();
    let view = behind(&mut world, 10, player);
    build_wall(&mut world);
    step(&mut world, 0.1);
    let held = WALL - 0.2 - 0.002;
    assert!(close(camera_at(&world, camera).z, held), "{}", camera_at(&world, camera));

    world.resource_mut::<Colliders>().unregister("walls");
    step(&mut world, 0.1);
    let easing = camera_at(&world, camera).z;
    assert!(easing > held + 0.5 && easing < 8.5, "on its way out: {easing}");
    for _ in 0..30 {
        step(&mut world, 0.1);
    }
    assert!(close(camera_at(&world, camera).z, 9.0), "all the way out");

    build_wall(&mut world);
    step(&mut world, 0.1);
    assert!(close(camera_at(&world, camera).z, held), "in at once");

    world.get_mut::<ThirdPerson>(view).unwrap().avoid_walls = false;
    for _ in 0..30 {
        step(&mut world, 0.1);
    }
    assert!(close(camera_at(&world, camera).z, 9.0), "through the wall");
}

/// The pivot catches up with a target that moves over its Follow Lag, and keeps up at once the
/// first frame.
#[test]
fn a_third_person_shot_catches_up_with_its_target() {
    let (mut world, camera, player) = world();
    let view = behind(&mut world, 10, player);
    world.get_mut::<ThirdPerson>(view).unwrap().follow_lag = 0.3;
    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), Vec3::new(0.0, 1.5, 9.0)), "there at once");

    world.entity_mut(player).insert(placed(Vec3::new(3.0, 0.0, 5.0), Quat::IDENTITY));
    step(&mut world, 0.1);
    let caught = 3.0 * (1.0 - (-1f32).exp());
    assert!(close(camera_at(&world, camera).x, caught), "{}", camera_at(&world, camera));
    for _ in 0..30 {
        step(&mut world, 0.1);
    }
    assert!(close(camera_at(&world, camera).x, 3.0));
}

/// Given another target, a Third Person view starts behind it rather than flying over from the
/// last one, whether code or the Inspector changes it.
#[test]
fn a_third_person_view_starts_behind_a_new_target() {
    let (mut world, camera, player) = world();
    let view = behind(&mut world, 10, player);
    world.get_mut::<ThirdPerson>(view).unwrap().follow_lag = 0.3;
    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), Vec3::new(0.0, 1.5, 9.0)));

    let other = world.spawn(placed(Vec3::new(20.0, 0.0, 5.0), Quat::IDENTITY)).id();
    set_target(&mut world, view, Some(other)).unwrap();
    step(&mut world, 0.1);
    let at = camera_at(&world, camera);
    assert!(near(at, Vec3::new(20.0, 1.5, 9.0)), "behind the new one at once: {at}");

    world.get_mut::<ThirdPerson>(view).unwrap().target = player.to_bits();
    step(&mut world, 0.1);
    let at = camera_at(&world, camera);
    assert!(near(at, Vec3::new(0.0, 1.5, 9.0)), "as the Inspector sets it: {at}");
}

/// Code gives a shot its target, as for a player spawned in play: a First Person's and a Third
/// Person's alike, a Look At Target's on its own, and none again with nothing. The same target
/// again writes nothing; a shot with no such target, or an entity that is gone, is refused.
#[test]
fn a_shot_is_given_its_target_from_code() {
    let (mut world, camera, player) = world();
    let eyes = shot(&mut world, 10, Vec3::ZERO, 0.0);
    world.entity_mut(eyes).insert(FirstPerson::default());
    set_target(&mut world, eyes, Some(player)).unwrap();
    step(&mut world, 0.1);
    assert!(near(camera_at(&world, camera), Vec3::new(0.0, 1.6, 5.0)), "at its eyes");

    let written =
        |world: &World| world.entity(eyes).get_ref::<FirstPerson>().unwrap().last_changed();
    let before = written(&world);
    world.increment_change_tick();
    set_target(&mut world, eyes, Some(player)).unwrap();
    assert_eq!(written(&world), before, "the same target is not written again");

    let both = shot(&mut world, 0, Vec3::ZERO, 0.0);
    world.entity_mut(both).insert((FirstPerson::default(), ThirdPerson::default()));
    set_target(&mut world, both, Some(player)).unwrap();
    assert_eq!(world.get::<FirstPerson>(both).unwrap().target, player.to_bits());
    assert_eq!(world.get::<ThirdPerson>(both).unwrap().target, player.to_bits());
    set_target(&mut world, both, None).unwrap();
    assert_eq!(world.get::<ThirdPerson>(both).unwrap().target, 0, "nothing");

    world.entity_mut(both).insert(LookAtTarget::default());
    set_look_at_target(&mut world, both, Some(player)).unwrap();
    assert_eq!(world.get::<LookAtTarget>(both).unwrap().target, player.to_bits());
    assert_eq!(world.get::<FirstPerson>(both).unwrap().target, 0, "on its own");

    let plain = shot(&mut world, 0, Vec3::ZERO, 0.0);
    let refused = set_target(&mut world, plain, Some(player));
    assert!(matches!(refused, Err(AbyssError::InvalidCameraEffect(_))), "{refused:?}");
    let refused = set_look_at_target(&mut world, plain, Some(player));
    assert!(matches!(refused, Err(AbyssError::InvalidCameraEffect(_))), "{refused:?}");
    let gone = world.spawn_empty().id();
    world.despawn(gone);
    let refused = set_target(&mut world, eyes, Some(gone));
    assert!(matches!(refused, Err(AbyssError::EntityNotFound(_))), "{refused:?}");
    let refused = set_target(&mut world, gone, Some(player));
    assert!(matches!(refused, Err(AbyssError::EntityNotFound(_))), "{refused:?}");
    assert_eq!(world.get::<FirstPerson>(eyes).unwrap().target, player.to_bits(), "kept");
}

/// Not turned for Recenter After seconds, the view swings back behind its target; turned by code,
/// it waits again.
#[test]
fn a_third_person_shot_swings_back_behind_its_target() {
    let (mut world, _, player) = world();
    let view = behind(&mut world, 10, player);
    world.get_mut::<ThirdPerson>(view).unwrap().recenter_after = 1.0;
    let turned = Quat::from_rotation_y(core::f32::consts::FRAC_PI_2);
    world.entity_mut(player).insert(placed(Vec3::new(0.0, 0.0, 5.0), turned));
    step(&mut world, 0.5);
    assert_eq!(world.get::<LookControl>(view).unwrap().yaw, 0.0, "not yet");

    step(&mut world, 0.5);
    let swung = world.get::<LookControl>(view).unwrap().yaw;
    assert!(swung > 80.0 && swung < 90.0, "most of the way: {swung}");
    for _ in 0..10 {
        step(&mut world, 0.5);
    }
    assert!(close(world.get::<LookControl>(view).unwrap().yaw, 90.0));

    set_look(&mut world, view, 0.0, 0.0).unwrap();
    step(&mut world, 0.5);
    assert_eq!(world.get::<LookControl>(view).unwrap().yaw, 0.0, "turned, so it waits");
}

/// The player's input with a Zoom action on the wheel and the left stick, and its identity.
fn zooming(world: &mut World) -> u64 {
    let file = json!({"abyssInput": 1, "maps": [{"id": "0000000000000001", "name": "Player",
        "priority": 0, "enabled": true, "actions": [{"id": "00000000000000bb", "name": "Zoom",
        "type": "Vector2", "bindings": [
            {"id": "0000000000000002", "mouse": "Scroll"},
            {"id": "0000000000000003", "stick": "Left", "deadzone": 0.0}]}]}]});
    let mut actions = InputActions::default();
    actions.use_set(ActionSet::parse(&file.to_string()).unwrap());
    world.insert_resource(actions);
    0xbb
}

/// The live shot's Zoom Action brings it in and out: a step a line of the wheel while the window
/// holds the cursor, ten a second by a stick, up in, never past its limits; its Distance says so.
#[test]
fn a_third_person_shot_zooms_by_its_zoom_action() {
    let (mut world, camera, player) = world();
    let zoom = zooming(&mut world);
    let view = behind(&mut world, 10, player);
    world.get_mut::<ThirdPerson>(view).unwrap().zoom_action = zoom;
    let window = world
        .spawn((PrimaryWindow, CursorOptions { grab_mode: CursorGrabMode::None, ..default() }))
        .id();
    let wheel = |lines: f32| Devices { scroll: Vec2::new(0.0, lines), ..Devices::default() };
    let distance = |world: &World| world.get::<ThirdPerson>(view).unwrap().distance;

    read(&mut world, &wheel(1.0), 0.1);
    step(&mut world, 0.1);
    assert_eq!(distance(&world), 4.0, "the cursor is free");

    world.get_mut::<CursorOptions>(window).unwrap().grab_mode = CursorGrabMode::Locked;
    read(&mut world, &wheel(1.0), 0.1);
    step(&mut world, 0.1);
    assert!(close(distance(&world), 3.6), "a line up, in");
    assert!(close(camera_at(&world, camera).z, 5.0 + 3.6));

    read(&mut world, &wheel(-50.0), 0.1);
    step(&mut world, 0.1);
    assert!(close(distance(&world), 8.0), "out, no further than its Max Distance");

    read(&mut world, &stick_left(0.0, 1.0), 0.1);
    step(&mut world, 0.1);
    assert!(close(distance(&world), 7.2), "a tenth of a second held up: a step");

    read(&mut world, &wheel(50.0), 0.1);
    step(&mut world, 0.1);
    assert!(close(distance(&world), 1.5), "in, no nearer than its Min Distance");
}

fn stick_left(x: f32, y: f32) -> Devices {
    let mut pad = PadReading::default();
    pad.axes[PadAxis::LeftStickX as usize] = x;
    pad.axes[PadAxis::LeftStickY as usize] = y;
    Devices { pads: vec![pad], ..Devices::default() }
}

/// Locked on with a Look At Target, a Third Person shot turns its yaw toward that target from its
/// pivot, its Look Control following, keeps the player's pitch, and looks halfway between.
#[test]
fn a_third_person_shot_locks_on_to_its_look_at_target() {
    let (mut world, camera, player) = world();
    let view = behind(&mut world, 10, player);
    let enemy = world.spawn(placed(Vec3::new(10.0, 0.0, 5.0), Quat::IDENTITY)).id();
    world.get_mut::<LookControl>(view).unwrap().pitch = -10.0;
    world.entity_mut(view).insert(LookAtTarget { target: enemy.to_bits(), offset: Vec3::Y * 1.5 });
    step(&mut world, 0.1);

    let look = *world.get::<LookControl>(view).unwrap();
    assert!(close(look.yaw, -90.0) && close(look.pitch, -10.0), "{look:?}");
    let at = camera_at(&world, camera);
    let orbit = Quat::from_euler(EulerRot::YXZ, -90f32.to_radians(), -10f32.to_radians(), 0.0);
    assert!(near(at, Vec3::new(0.0, 1.5, 5.0) + orbit * Vec3::Z * 4.0), "{at}");
    let halfway = Vec3::new(5.0, 1.5, 5.0);
    assert!(near(facing(&world, camera), (halfway - at).normalize()), "looks halfway");

    world.entity_mut(view).remove::<LookAtTarget>();
    step(&mut world, 0.1);
    assert!(close(world.get::<LookControl>(view).unwrap().yaw, -90.0), "stays that way");
}

/// One frame while the game is edited: the director, then the editor's look through a shot, in
/// the order the app runs them.
fn edit(world: &mut World) {
    world.resource_mut::<Time>().advance_by(Duration::from_secs_f32(0.1));
    world.run_system_once(direct).unwrap();
    world.run_system_once(preview).unwrap();
}

/// When each of what a camera is drawn from, and what a scene saves of it, was last marked
/// changed.
fn changed(world: &World, camera: Entity) -> [bevy_ecs::change_detection::Tick; 5] {
    let entity = world.entity(camera);
    [
        entity.get_change_ticks::<GlobalTransform>().unwrap().changed,
        entity.get_change_ticks::<Transform>().unwrap().changed,
        entity.get_change_ticks::<Projection>().unwrap().changed,
        entity.get_change_ticks::<Camera>().unwrap().changed,
        entity.get_change_ticks::<Frustum>().unwrap().changed,
    ]
}

/// Each plane of `frustum`, as a normal and a distance.
fn planes(frustum: &Frustum) -> Vec<bevy_math::Vec4> {
    frustum.half_spaces.iter().map(|half| half.normal_d()).collect()
}

/// While the game is edited, a directed camera is drawn from the shot the editor names, where it
/// would put the camera as play starts and through its field of view, and culled by what it sees;
/// what a scene saves of the camera stays as it was and nothing is marked changed. It follows the
/// shot's target, and named no shot, the camera is drawn from where it is again.
#[test]
fn a_named_shot_is_looked_through_while_editing() {
    let (mut world, camera, player) = world();
    set_mode(&mut world, GameMode::Editing);
    world.entity_mut(camera).insert(Frustum::default());
    let eyes = shot(&mut world, 10, Vec3::ZERO, 0.0);
    world.entity_mut(eyes).insert(FirstPerson { target: player.to_bits(), ..default() });
    world.get_mut::<CameraShot>(eyes).unwrap().field_of_view = 40.0;
    let own = fov(&world, camera);
    edit(&mut world);
    let before = changed(&world, camera);

    look_through(&mut world, Some(eyes));
    edit(&mut world);
    let drawn = *world.get::<GlobalTransform>(camera).unwrap();
    assert!(near(drawn.translation(), Vec3::new(0.0, 1.6, 5.0)), "at the player's eyes");
    assert_eq!(*world.get::<Transform>(camera).unwrap(), Transform::IDENTITY, "nothing saved");
    assert!(close(fov(&world, camera), own), "its own field of view kept");
    let through =
        Projection::Perspective(PerspectiveProjection { fov: 40f32.to_radians(), ..default() });
    assert_eq!(
        world.get::<Camera>(camera).unwrap().computed.clip_from_view,
        through.get_clip_from_view(),
        "drawn through the shot's field of view"
    );
    assert_eq!(
        planes(world.get::<Frustum>(camera).unwrap()),
        planes(&through.compute_frustum(&drawn))
    );
    assert_eq!(changed(&world, camera), before, "none of it marked changed");
    assert!(near(world.get::<Transform>(eyes).unwrap().translation, Vec3::ZERO), "nor the shot");

    world.entity_mut(player).insert(placed(Vec3::new(2.0, 0.0, 5.0), Quat::IDENTITY));
    edit(&mut world);
    let drawn = world.get::<GlobalTransform>(camera).unwrap().translation();
    assert!(near(drawn, Vec3::new(2.0, 1.6, 5.0)), "after the player: {drawn}");

    look_through(&mut world, None);
    edit(&mut world);
    let drawn = *world.get::<GlobalTransform>(camera).unwrap();
    assert_eq!(drawn, GlobalTransform::IDENTITY, "where it is");
    let Some(Projection::Perspective(perspective)) = world.get::<Projection>(camera) else {
        panic!("no perspective");
    };
    let seen = Projection::Perspective(perspective.clone());
    assert_eq!(
        world.get::<Camera>(camera).unwrap().computed.clip_from_view,
        seen.get_clip_from_view()
    );
    assert_eq!(
        planes(world.get::<Frustum>(camera).unwrap()),
        planes(&seen.compute_frustum(&drawn))
    );
    assert_ne!(changed(&world, camera)[0], before[0], "where it is drawn marked changed");
}

/// An entity with no Camera Shot is not looked through; nor is a shot while the game plays or is
/// paused, the camera put back the frame it is no longer edited.
#[test]
fn only_a_shot_is_looked_through_and_only_while_editing() {
    let (mut world, camera, player) = world();
    set_mode(&mut world, GameMode::Editing);
    world.entity_mut(camera).insert(Frustum::default());
    look_through(&mut world, Some(player));
    edit(&mut world);
    assert_eq!(*world.get::<GlobalTransform>(camera).unwrap(), GlobalTransform::IDENTITY);

    let away = shot(&mut world, 10, Vec3::new(3.0, 0.0, 0.0), 0.0);
    look_through(&mut world, Some(away));
    edit(&mut world);
    assert!(near(world.get::<GlobalTransform>(camera).unwrap().translation(), Vec3::X * 3.0));

    set_mode(&mut world, GameMode::Paused);
    edit(&mut world);
    assert_eq!(*world.get::<GlobalTransform>(camera).unwrap(), GlobalTransform::IDENTITY, "back");

    set_mode(&mut world, GameMode::Playing);
    world.get_mut::<CameraShot>(away).unwrap().priority = -1;
    world.entity_mut(away).insert(Disabled);
    edit(&mut world);
    assert_eq!(*world.get::<GlobalTransform>(camera).unwrap(), GlobalTransform::IDENTITY);
}

/// A second camera under a directed one is drawn and culled from where the shot looked through
/// puts it, none of it marked changed, and put back with it.
#[test]
fn what_is_under_a_camera_is_looked_through_with_it() {
    let (mut world, camera, _) = world();
    set_mode(&mut world, GameMode::Editing);
    world.entity_mut(camera).insert(Frustum::default());
    let local = Transform::from_xyz(0.0, 0.0, -1.0);
    let projection = Projection::Perspective(PerspectiveProjection::default());
    let second = world
        .spawn((
            ChildOf(camera),
            local,
            GlobalTransform::from(local),
            projection.clone(),
            Frustum::default(),
        ))
        .id();
    edit(&mut world);
    let ticks = |world: &World| {
        let entity = world.entity(second);
        [
            entity.get_change_ticks::<GlobalTransform>().unwrap().changed,
            entity.get_change_ticks::<Frustum>().unwrap().changed,
        ]
    };
    let before = ticks(&world);

    let away = shot(&mut world, 10, Vec3::new(3.0, 0.0, 0.0), 0.0);
    look_through(&mut world, Some(away));
    edit(&mut world);
    let drawn = *world.get::<GlobalTransform>(second).unwrap();
    assert!(near(drawn.translation(), Vec3::new(3.0, 0.0, -1.0)), "with the shot");
    assert_eq!(
        planes(world.get::<Frustum>(second).unwrap()),
        planes(&projection.compute_frustum(&drawn)),
        "culled from there"
    );
    assert_eq!(ticks(&world), before, "none of it marked changed");

    look_through(&mut world, None);
    edit(&mut world);
    let drawn = *world.get::<GlobalTransform>(second).unwrap();
    assert_eq!(drawn, GlobalTransform::from(local), "put back");
    assert_eq!(
        planes(world.get::<Frustum>(second).unwrap()),
        planes(&projection.compute_frustum(&drawn))
    );
    let after = ticks(&world);
    assert!(after[0] != before[0] && after[1] != before[1], "both marked changed");
}

/// A Third Person shot is looked through as play starts it: caught up with its target whatever its
/// Follow Lag, in front of a wall at once, and turned toward what it locks on to, its Look Control
/// left as it is.
#[test]
fn a_third_person_shot_is_looked_through_as_play_starts_it() {
    let (mut world, camera, player) = world();
    set_mode(&mut world, GameMode::Editing);
    world.entity_mut(camera).insert(Frustum::default());
    let view = behind(&mut world, 10, player);
    world.get_mut::<ThirdPerson>(view).unwrap().follow_lag = 0.3;
    look_through(&mut world, Some(view));
    edit(&mut world);
    let at = world.get::<GlobalTransform>(camera).unwrap().translation();
    assert!(near(at, Vec3::new(0.0, 1.5, 9.0)), "{at}");

    world.entity_mut(player).insert(placed(Vec3::new(3.0, 0.0, 5.0), Quat::IDENTITY));
    edit(&mut world);
    let at = world.get::<GlobalTransform>(camera).unwrap().translation();
    assert!(near(at, Vec3::new(3.0, 1.5, 9.0)), "no lag: {at}");

    build_wall(&mut world);
    edit(&mut world);
    let at = world.get::<GlobalTransform>(camera).unwrap().translation();
    assert!(close(at.z, WALL - 0.2 - 0.002), "in front of the wall at once: {at}");

    let enemy = world.spawn(placed(Vec3::new(13.0, 0.0, 5.0), Quat::IDENTITY)).id();
    world.entity_mut(view).insert(LookAtTarget { target: enemy.to_bits(), offset: Vec3::Y * 1.5 });
    world.resource_mut::<Colliders>().unregister("walls");
    edit(&mut world);
    let at = world.get::<GlobalTransform>(camera).unwrap().translation();
    assert!(near(at, Vec3::new(3.0, 1.5, 5.0) + Vec3::NEG_X * 4.0), "locked on: {at}");
    assert_eq!(world.get::<LookControl>(view).unwrap().yaw, 0.0, "nothing saved");
}

/// Every component is offered to add, the targets are entity slots, and the Look Action names an
/// input action.
#[test]
fn the_components_are_offered_and_their_fields_say_what_they_hold() {
    let mut app = bevy_app::App::new();
    app.init_resource::<bevy_ecs::reflect::AppTypeRegistry>();
    install(&mut app);
    let world = app.world_mut();
    let offered: Vec<&str> =
        crate::reflect::makeable(world).iter().map(|makeable| makeable.short).collect();
    for name in [
        "CameraDirector",
        "CameraShot",
        "LookControl",
        "FirstPerson",
        "ThirdPerson",
        "LookAtTarget",
    ] {
        assert!(offered.contains(&name), "{name} in {offered:?}");
    }

    let first = world.register_component::<FirstPerson>();
    let hints = crate::hint::hints_of(world, first);
    assert!(hints.iter().any(|hint| hint.field == "target" && hint.entity), "{hints:?}");
    let third = world.register_component::<ThirdPerson>();
    let hints = crate::hint::hints_of(world, third);
    assert!(hints.iter().any(|hint| hint.field == "target" && hint.entity), "{hints:?}");
    assert!(hints.iter().any(|hint| hint.field == "zoom_action" && hint.action), "{hints:?}");
    assert!(hints.iter().any(|hint| hint.field == "wall_layers" && hint.layer_mask), "{hints:?}");
    assert_eq!(ThirdPerson::default().wall_layers, u32::MAX, "every layer's walls");
    assert!(ThirdPerson::default().avoid_walls);
    let look_at = world.register_component::<LookAtTarget>();
    let hints = crate::hint::hints_of(world, look_at);
    assert!(hints.iter().any(|hint| hint.field == "target" && hint.entity), "{hints:?}");
    let look = world.register_component::<LookControl>();
    let hints = crate::hint::hints_of(world, look);
    assert!(hints.iter().any(|hint| hint.field == "look_action" && hint.action), "{hints:?}");
    assert_eq!(LookControl::default().look_action, 0, "reading nothing until one is picked");
}
