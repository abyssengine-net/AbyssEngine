//! A clip's turns: angles as the inspector reads them, orientations held exactly, gone the shortest
//! way or smooth, and mixed as rotations; and clips playing them on what is under an animator,
//! spinning past half a turn, keying one axis alone, holding a key, fading the shortest way, going
//! back as they stop, and turning by their orientations where they say both.

use core::time::Duration;

use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::name::Name;
use bevy_math::Quat;
use bevy_transform::components::Transform;

use super::{ClipOrientation, OrientationKey, Turn, angle_axis, blend, from_degrees, to_degrees};
use crate::animation::Animator;
use crate::model::animation::KeyEase;
use crate::world::{AbyssWorld, WorldSetup};

/// A frame of the clocks: a tenth of a second.
const FRAME: Duration = Duration::from_millis(100);

/// How far apart two rotations are, in degrees: from the chord between them, which keeps the
/// small angles an arccosine of their dot product loses in an f32.
fn apart(a: Quat, b: Quat) -> f32 {
    let chord = if a.dot(b) < 0.0 { a + b } else { a - b };
    (4.0 * (chord.length() / 2.0).min(1.0).asin()).to_degrees()
}

/// Its angle about Y, in degrees from -180 to 180, as the inspector reads it.
fn about_y(rotation: Quat) -> f32 {
    to_degrees(rotation)[1]
}

fn track(keys: &[(f32, Quat, KeyEase)], smooth: bool) -> ClipOrientation {
    ClipOrientation {
        path: Vec::new(),
        field: None,
        smooth,
        keys: keys
            .iter()
            .map(|&(time, rotation, ease)| OrientationKey { time, rotation, ease })
            .collect(),
    }
}

/// Angles are the inspector's: about X, Y and Z in degrees, as `Ry * Rx * Rz`, read back about X
/// from -90 to 90; and a curve names one by `Transform.rotation` and the axis.
#[test]
fn angles_are_the_inspectors() {
    let degrees = |angle: f32| angle.to_radians();
    assert!(apart(from_degrees([90.0, 0.0, 0.0]), Quat::from_rotation_x(degrees(90.0))) < 1e-3);
    assert!(apart(from_degrees([0.0, 90.0, 0.0]), Quat::from_rotation_y(degrees(90.0))) < 1e-3);
    let product = Quat::from_rotation_y(degrees(20.0))
        * Quat::from_rotation_x(degrees(10.0))
        * Quat::from_rotation_z(degrees(30.0));
    assert!(apart(from_degrees([10.0, 20.0, 30.0]), product) < 1e-3, "Ry · Rx · Rz");

    let read = to_degrees(from_degrees([-40.0, 170.0, -120.0]));
    for (got, want) in read.iter().zip([-40.0, 170.0, -120.0]) {
        assert!((got - want).abs() < 1e-3, "{read:?}");
    }
    let past = to_degrees(from_degrees([120.0, 0.0, 0.0]));
    assert!(past[0].abs() <= 90.0, "about X read back within ±90: {past:?}");

    assert_eq!(angle_axis("Transform.rotation.x"), Some(0));
    assert_eq!(angle_axis("Transform.rotation.y"), Some(1));
    assert_eq!(angle_axis("Transform.rotation.z"), Some(2));
    for not in [
        "Transform.rotation",
        "Transform.rotation.w",
        "Transform.translation.x",
        "UiTransform.rotation",
    ] {
        assert_eq!(angle_axis(not), None, "{not}");
    }

    // An axis a turn does not say is what is underneath says.
    let under = from_degrees([30.0, 0.0, 15.0]);
    let turned = Turn::Angles([None, Some(90.0), None]).over(under);
    assert!(apart(turned, from_degrees([30.0, 90.0, 15.0])) < 1e-3);
    assert_eq!(Turn::Whole(Quat::IDENTITY).over(under), Quat::IDENTITY);
}

/// A held key is its rotation exactly until the next, not one bit off; straight keys go the
/// shortest way at an even pace, a turn of 270 as one of -90; before the first key and after the
/// last, they are.
#[test]
fn a_held_orientation_is_its_key_exactly_and_others_go_the_shortest_way() {
    let start = Quat::from_rotation_y(0.3) * Quat::from_rotation_x(-0.7);
    let end = Quat::from_rotation_y(270_f32.to_radians());
    let held = track(&[(0.0, start, KeyEase::Constant), (1.0, end, KeyEase::Curve)], false);
    for time in [0.0, 0.25, 0.5, 0.999] {
        assert_eq!(held.sample(time), start, "held at {time}");
    }
    assert_eq!(held.sample(1.0), end);
    assert_eq!(held.sample(5.0), end, "after its last");

    let straight =
        track(&[(0.0, Quat::IDENTITY, KeyEase::Curve), (1.0, end, KeyEase::Curve)], false);
    assert!((about_y(straight.sample(0.5)) + 45.0).abs() < 1e-2, "the short way round");
    assert!(apart(straight.sample(0.25), Quat::from_rotation_y(-22.5_f32.to_radians())) < 1e-2);
    assert_eq!(straight.sample(-1.0), Quat::IDENTITY, "before its first");

    // A key of the same rotation by its other sign is no turn at all.
    let same = track(&[(0.0, end, KeyEase::Linear), (1.0, -end, KeyEase::Linear)], false);
    assert!(apart(same.sample(0.5), end) < 1e-3);
}

/// A smooth track goes through each of its keys, a rotation of unit length all the way, and turns
/// on the way between them where a straight one would.
#[test]
fn a_smooth_track_goes_through_its_keys() {
    let keys = [
        (0.0, Quat::IDENTITY, KeyEase::Curve),
        (0.5, Quat::from_rotation_y(1.0), KeyEase::Curve),
        (1.0, Quat::from_rotation_y(1.0) * Quat::from_rotation_x(1.0), KeyEase::Curve),
        (2.0, Quat::from_rotation_z(-0.5), KeyEase::Curve),
    ];
    let smooth = track(&keys, true);
    for (time, rotation, _) in keys {
        assert!(apart(smooth.sample(time), rotation) < 1e-3, "through its key at {time}");
    }
    for step in 0..=40 {
        let sampled = smooth.sample(step as f32 * 0.05);
        assert!((sampled.length() - 1.0).abs() < 1e-4, "{sampled:?}");
    }
    let straight = track(&keys, false);
    assert!(apart(smooth.sample(0.75), straight.sample(0.75)) > 0.1, "a cubic, not a slerp");

    // What the editor's ClipOrientation.Sample gives too, which its Rotation rows show
    // (AnimationClipTests.OrientationsAreSampledAsTheEngineSamplesThem).
    let engine = Quat::from_xyzw(0.240_832_7, 0.505_096_2, -0.121_077_4, 0.819_888_9);
    assert!(apart(smooth.sample(0.75), engine) < 1e-3, "in degrees");
}

/// Rotations are mixed the shortest way: half of 350 and half of 10 about Y is 0, never 180; a
/// weight of nothing is left out, and none at all is none.
#[test]
fn rotations_are_mixed_the_shortest_way() {
    let at = |degrees: f32| Quat::from_rotation_y(degrees.to_radians());
    let half = blend(&[(at(350.0), 0.5), (at(10.0), 0.5)]).unwrap();
    assert!(apart(half, Quat::IDENTITY) < 1e-3, "{}", about_y(half));
    let quarter = blend(&[(at(350.0), 0.75), (at(10.0), 0.25)]).unwrap();
    assert!((about_y(quarter) + 5.0).abs() < 1e-2, "{}", about_y(quarter));
    assert!(apart(blend(&[(at(40.0), 1.0), (at(90.0), 0.0)]).unwrap(), at(40.0)) < 1e-3);
    assert_eq!(blend(&[]), None);
}

/// Orientations as a file says them: keys of a time and a quaternion, made of unit length, how each
/// goes on where it says, a path; anything else refused.
#[test]
fn orientations_are_read_as_a_file_says_them() {
    let read = ClipOrientation::parse(&serde_json::json!({
        "path": "Arm/Hand",
        "smooth": true,
        "keys": [{ "time": 0.5, "rotation": [0, 2, 0, 0], "ease": "constant" }, { "time": 0, "rotation": [0, 0, 0, 1] }],
    }))
    .unwrap();
    assert_eq!(read.path, ["Arm", "Hand"]);
    assert!(read.smooth);
    assert_eq!(read.keys[0].time, 0.0, "in the order of their times");
    assert_eq!(read.keys[1].rotation, Quat::from_xyzw(0.0, 1.0, 0.0, 0.0), "of unit length");
    assert_eq!(read.keys[1].ease, KeyEase::Constant);
    assert_eq!(read.ease_of(&read.keys[0]), KeyEase::Smooth);

    for refused in [
        serde_json::json!({ "keys": [] }),
        serde_json::json!({ "keys": [{ "time": 0, "rotation": [0, 0, 0, 0] }] }),
        serde_json::json!({ "keys": [{ "time": 0, "rotation": [0, 0, 1] }] }),
        serde_json::json!({ "keys": [{ "time": -1, "rotation": [0, 0, 0, 1] }] }),
        serde_json::json!({ "keys": [{ "time": 0, "rotation": [0, 0, 0, 1], "ease": "bouncy" }] }),
        serde_json::json!({ "path": "Arm//Hand", "keys": [{ "time": 0, "rotation": [0, 0, 0, 1] }] }),
    ] {
        assert!(ClipOrientation::parse(&refused).is_none(), "{refused}");
    }
}

/// A world reading `anims/<name>.anim` for each clip given, its clocks moving a tenth of a second a
/// frame; and a box, its animator, with a lid under it turned 30 about X.
fn project(test: &str, clips: &[(&str, serde_json::Value)]) -> (AbyssWorld, Entity, Entity) {
    let root = std::env::temp_dir().join(format!("abyss-turns-{test}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("anims")).unwrap();
    for (name, clip) in clips {
        std::fs::write(root.join(format!("anims/{name}.anim")), clip.to_string()).unwrap();
    }
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    let bevy = world.bevy_world_mut();
    let animator = bevy.spawn((Name::new("Box"), Transform::default(), Animator::default())).id();
    let lid = bevy
        .spawn((
            Name::new("Lid"),
            Transform::from_rotation(from_degrees([30.0, 0.0, 0.0])),
            ChildOf(animator),
        ))
        .id();
    (world, animator, lid)
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

fn clip_time(world: &AbyssWorld, entity: Entity) -> f32 {
    world.animator_state(entity.to_bits()).unwrap()[0].time
}

fn rotation(world: &AbyssWorld, entity: Entity) -> Quat {
    world.bevy_world().get::<Transform>(entity).unwrap().rotation
}

/// A clip's angles spin past half a turn as their numbers say, an axis keyed alone turning it while
/// the others stay as the lid was; a held key is held exactly; and as the clip stops, the lid goes
/// back to how it was.
#[test]
fn a_clips_angles_spin_as_their_numbers_say_and_go_back() {
    let spin = serde_json::json!({
        "abyssClip": 1,
        "curves": [ { "path": "Lid", "field": "Transform.rotation.y", "keys": [{ "time": 0, "value": 0 }, { "time": 1, "value": 720 }] } ],
    });
    let (mut world, animator, lid) = project("spin", &[("spin", spin)]);
    let clip = world.load_clip("anims/spin.anim").unwrap();
    world.play_clip(animator.to_bits(), clip, 0.0, None).unwrap();
    for _ in 0..4 {
        frame(&mut world);
    }

    let time = clip_time(&world, animator);
    assert!(time > 0.25 && time < 0.75, "past half a turn: {time}");
    let want = from_degrees([30.0, 720.0 * time, 0.0]);
    assert!(
        apart(rotation(&world, lid), want) < 1e-2,
        "at {time}: {:?} for {:?}",
        to_degrees(rotation(&world, lid)),
        to_degrees(want)
    );
    assert!(apart(rotation(&world, lid), from_degrees([30.0, 0.0, 0.0])) > 1.0);

    world.stop_clips(animator.to_bits()).unwrap();
    frame(&mut world);
    assert!(apart(rotation(&world, lid), from_degrees([30.0, 0.0, 0.0])) < 1e-3, "back as it was");

    let held = serde_json::json!({
        "abyssClip": 1,
        "curves": [
            { "path": "Lid", "field": "Transform.rotation.z", "keys": [{ "time": 0, "value": 10, "ease": "constant" }, { "time": 5, "value": 80 }] },
            { "path": "Lid", "field": "Transform.rotation.x", "keys": [{ "time": 0, "value": -20, "ease": "constant" }, { "time": 5, "value": 0 }] },
        ],
    });
    let (mut world, animator, lid) = project("held", &[("held", held)]);
    let clip = world.load_clip("anims/held.anim").unwrap();
    world.play_clip(animator.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);
    let first = rotation(&world, lid);
    assert!(apart(first, from_degrees([-20.0, 0.0, 10.0])) < 1e-3);
    for _ in 0..5 {
        frame(&mut world);
        assert_eq!(rotation(&world, lid), first, "held exactly");
    }
}

/// A fade from a clip turning the lid 350 about Y to one turning it 10 goes through 0, the short
/// way, whichever way each is keyed; and a clip with both angles and orientations for the lid turns
/// it by its orientations.
#[test]
fn clips_fade_from_turn_to_turn_the_shortest_way() {
    let angles = serde_json::json!({
        "abyssClip": 1,
        "loop": true,
        "curves": [ { "path": "Lid", "field": "Transform.rotation.y", "keys": [{ "time": 0, "value": 350 }, { "time": 1, "value": 350 }] } ],
    });
    let ten = Quat::from_rotation_y(10_f32.to_radians());
    let orientations = serde_json::json!({
        "abyssClip": 1,
        "loop": true,
        "curves": [ { "path": "Lid", "field": "Transform.rotation.y", "keys": [{ "time": 0, "value": 180 }] } ],
        "orientations": [ { "path": "Lid", "keys": [{ "time": 0, "rotation": [ten.x, ten.y, ten.z, ten.w] }, { "time": 1, "rotation": [ten.x, ten.y, ten.z, ten.w] }] } ],
    });
    let (mut world, animator, lid) =
        project("fade", &[("angles", angles), ("orientations", orientations)]);
    let from = world.load_clip("anims/angles.anim").unwrap();
    let to = world.load_clip("anims/orientations.anim").unwrap();
    world.play_clip(animator.to_bits(), from, 0.0, None).unwrap();
    frame(&mut world);
    assert!(
        apart(rotation(&world, lid), from_degrees([30.0, 350.0, 0.0])) < 1e-2,
        "{:?}",
        to_degrees(rotation(&world, lid))
    );

    world.play_clip(animator.to_bits(), to, 1.0, None).unwrap();
    let mut seen = Vec::new();
    for _ in 0..14 {
        frame(&mut world);
        seen.push(rotation(&world, lid));
    }
    for turned in &seen {
        assert!(about_y(*turned).abs() <= 10.0 + 1e-2, "never the long way: {}", about_y(*turned));
    }
    assert!(seen.iter().any(|turned| about_y(*turned).abs() < 2.0), "through 0");
    assert!(apart(*seen.last().unwrap(), ten) < 1e-2, "its orientations, not its angle of 180");
}

/// A game's turn, a C# component's `Quaternion` field the game says is one, plays as a transform's
/// rotation does: by its angles, an axis no curve keys as the clip found it, and by orientations of
/// its field, the transform untouched; the editor reads its angle as the inspector shows one. A turn
/// whose four numbers the table does not hold is refused.
#[test]
fn a_games_turn_plays_from_its_angles_and_its_orientations() {
    let quarter = from_degrees([0.0, 90.0, 0.0]);
    let angles = serde_json::json!({
        "abyssClip": 1,
        "curves": [ { "field": "Acme.Game.Gait.Aim.Y", "keys": [{ "time": 0, "value": 0 }, { "time": 1, "value": 720 }] } ],
    });
    let orientations = serde_json::json!({
        "abyssClip": 1,
        "orientations": [ { "field": "Acme.Game.Gait.Aim", "keys": [{ "time": 0, "rotation": [quarter.x, quarter.y, quarter.z, quarter.w] }] } ],
    });
    let (mut world, animator, _) =
        project("game", &[("angles", angles), ("orientations", orientations)]);
    let spec = crate::component::ComponentSpec::new("Acme.Game.Gait", 20, 4);
    let field = |name: &str, offset: u32| crate::layout::DeclaredField {
        name: name.into(),
        offset,
        kind: crate::layout::FieldKind::F32,
        count: 1,
    };
    let fields = [
        field("Speed", 0),
        field("Aim.X", 4),
        field("Aim.Y", 8),
        field("Aim.Z", 12),
        field("Aim.W", 16),
    ];
    let gait = world.register_component_described(&spec, &fields).unwrap();
    assert!(world.set_component_turns(gait, &["Speed".into()]).is_err(), "no four numbers");
    world.set_component_turns(gait, &["Aim".into()]).unwrap();
    world.add_component(animator.to_bits(), gait).unwrap();

    // Tilted 30 about X, as the game left it.
    let tilted = from_degrees([30.0, 0.0, 0.0]);
    let bytes: Vec<u8> = tilted.to_array().iter().flat_map(|part| part.to_le_bytes()).collect();
    world.write_component(animator.to_bits(), gait, 4, &bytes).unwrap();
    let aim = |world: &AbyssWorld| {
        let mut held = [0u8; 20];
        world.read_component(animator.to_bits(), gait, &mut held).unwrap();
        let part = |at: usize| f32::from_le_bytes(held[at..at + 4].try_into().unwrap());
        Quat::from_xyzw(part(4), part(8), part(12), part(16))
    };
    let (shown, _) =
        world.curve_value(animator.to_bits(), "Acme.Game.Gait.Aim.X").unwrap().unwrap();
    assert!((shown - 30.0).abs() < 1e-3, "{shown}");

    let clip = world.load_clip("anims/angles.anim").unwrap();
    world.play_clip(animator.to_bits(), clip, 0.0, None).unwrap();
    for _ in 0..4 {
        frame(&mut world);
    }
    let time = clip_time(&world, animator);
    let want = from_degrees([30.0, 720.0 * time, 0.0]);
    assert!(
        apart(aim(&world), want) < 1e-2,
        "at {time}: {:?} for {:?}",
        to_degrees(aim(&world)),
        to_degrees(want)
    );

    world.stop_clips(animator.to_bits()).unwrap();
    let turned = world.load_clip("anims/orientations.anim").unwrap();
    world.play_clip(animator.to_bits(), turned, 0.0, None).unwrap();
    frame(&mut world);
    frame(&mut world);
    assert!(apart(aim(&world), quarter) < 1e-3, "{:?}", to_degrees(aim(&world)));
    assert_eq!(world.bevy_world().get::<Transform>(animator).unwrap().rotation, Quat::IDENTITY);
}
