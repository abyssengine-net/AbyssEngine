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
    for name in ["CameraDirector", "CameraShot", "LookControl", "FirstPerson", "LookAtTarget"] {
        assert!(offered.contains(&name), "{name} in {offered:?}");
    }

    let first = world.register_component::<FirstPerson>();
    let hints = crate::hint::hints_of(world, first);
    assert!(hints.iter().any(|hint| hint.field == "target" && hint.entity), "{hints:?}");
    let look_at = world.register_component::<LookAtTarget>();
    let hints = crate::hint::hints_of(world, look_at);
    assert!(hints.iter().any(|hint| hint.field == "target" && hint.entity), "{hints:?}");
    let look = world.register_component::<LookControl>();
    let hints = crate::hint::hints_of(world, look);
    assert!(hints.iter().any(|hint| hint.field == "look_action" && hint.action), "{hints:?}");
    assert_eq!(LookControl::default().look_action, 0, "reading nothing until one is picked");
}
