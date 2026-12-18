//! A clip file's tracks: which of its curves and orientations are tracks, a track's value its keys',
//! one made relative; and clips playing them through Bevy on what is under an animator, blending
//! with a value of another clip as they fade, and putting back what was under them as they stop.

use core::time::Duration;

use bevy_animation::AnimationClip;
use bevy_asset::Assets;
use bevy_curve::{Curve, Interval};
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::name::Name;
use bevy_math::{Quat, Vec3};
use bevy_transform::components::Transform;

use super::{AxesCurve, ClipMoves, Held, Part, Track, TrackKeys, TurnCurve, split};
use crate::animation::Animator;
use crate::animation::rotation::{ClipOrientation, OrientationKey};
use crate::model::animation::{ClipCurve, CurveKey, KeyEase, LengthUnit, target_id};
use crate::world::{AbyssWorld, WorldSetup};

/// A frame of the clocks: a tenth of a second.
const FRAME: Duration = Duration::from_millis(100);

fn curve(path: &str, field: &str, keys: &[CurveKey]) -> ClipCurve {
    ClipCurve {
        path: path.split('/').filter(|name| !name.is_empty()).map(str::to_owned).collect(),
        field: field.to_owned(),
        unit: LengthUnit::Px,
        smooth: true,
        keys: keys.to_vec(),
    }
}

fn turns(path: &str, field: Option<&str>, keys: &[(f32, Quat)]) -> ClipOrientation {
    ClipOrientation {
        path: path.split('/').filter(|name| !name.is_empty()).map(str::to_owned).collect(),
        field: field.map(str::to_owned),
        smooth: false,
        keys: keys
            .iter()
            .map(|&(time, rotation)| OrientationKey { time, rotation, ease: KeyEase::Curve })
            .collect(),
    }
}

fn path(of: &str) -> Vec<String> {
    vec![of.to_owned()]
}

/// A position keyed on its three axes is a track, a scale keyed on two is values; orientations of a
/// transform's rotation are a track, the first of an object's alone, and the object's angles are
/// dropped; a game's turn, an angle of an object with no orientations and a game's field are values.
#[test]
fn whole_transforms_are_tracks_and_the_rest_values() {
    let at = |time, value| CurveKey::at(time, value);
    let curves = [
        curve("Body", "Transform.translation.z", &[at(0.0, 3.0)]),
        curve("Body", "Transform.translation.x", &[at(0.0, 1.0), at(1.0, 2.0)]),
        curve("Body", "Transform.scale.x", &[at(0.0, 1.0)]),
        curve("Body", "Transform.translation.y", &[at(0.0, 2.0)]),
        curve("Body", "Transform.scale.y", &[at(0.0, 1.0)]),
        curve("Head", "Transform.rotation.y", &[at(0.0, 90.0)]),
        curve("Arm", "Transform.rotation.x", &[at(0.0, 45.0)]),
        curve("", "Footing.Plant", &[at(0.0, 1.0)]),
    ];
    let half = Quat::from_rotation_y(0.5);
    let orientations = [
        turns("Head", None, &[(0.0, half)]),
        turns("Head", None, &[(0.0, Quat::IDENTITY)]),
        turns("Aim", Some("Acme.Gait.Aim"), &[(0.0, half)]),
    ];
    let split = split(&curves, &orientations);

    assert_eq!(split.tracks.len(), 2);
    assert_eq!(
        (split.tracks[0].path.clone(), split.tracks[0].part()),
        (path("Body"), Part::Translation)
    );
    let TrackKeys::Translation(axes) = &split.tracks[0].keys else {
        panic!("a position: {:?}", split.tracks[0].keys);
    };
    assert_eq!(
        axes.iter().map(|axis| axis.field.as_str()).collect::<Vec<_>>(),
        ["Transform.translation.x", "Transform.translation.y", "Transform.translation.z"],
        "X, Y and Z, whatever order the file keys them in"
    );
    assert_eq!(
        (split.tracks[1].path.clone(), split.tracks[1].part()),
        (path("Head"), Part::Rotation)
    );
    assert_eq!(split.tracks[1].sample(0.0), Held::Turn(half), "the first of the Head's");

    assert_eq!(
        split.curves.iter().map(|curve| curve.field.as_str()).collect::<Vec<_>>(),
        ["Transform.scale.x", "Transform.scale.y", "Transform.rotation.x", "Footing.Plant"],
        "the Head's angle dropped"
    );
    assert_eq!(split.orientations, [orientations[2].clone()]);
}

/// A track's value is its curves' or orientations' at the time, as Bevy samples it; its domain runs
/// from its first key to its last, and everywhere for a key alone.
#[test]
fn a_track_s_value_is_its_keys() {
    let axes = [
        curve("", "Transform.translation.x", &[CurveKey::at(0.0, 0.0), CurveKey::at(2.0, 4.0)]),
        curve(
            "",
            "Transform.translation.y",
            &[CurveKey::eased(0.5, 1.0, KeyEase::Constant), CurveKey::at(1.0, 3.0)],
        ),
        curve("", "Transform.translation.z", &[CurveKey::at(1.0, -1.0)]),
    ];
    let track = Track { path: Vec::new(), keys: TrackKeys::Translation(axes.clone().into()) };
    let played = AxesCurve(axes.clone().into());
    for time in [0.0, 0.25, 0.75, 1.0, 1.5, 2.0, 3.0] {
        let want = Vec3::new(axes[0].sample(time), axes[1].sample(time), axes[2].sample(time));
        assert_eq!(track.sample(time), Held::Vector(want), "at {time}");
        assert_eq!(played.sample_clamped(time), want, "at {time}");
    }
    assert_eq!(played.domain(), Interval::new(0.0, 2.0).unwrap());

    let turn = Quat::from_rotation_z(1.0);
    let alone = TurnCurve(turns("", None, &[(0.5, turn)]).into());
    assert_eq!(alone.domain(), Interval::EVERYWHERE, "a key alone holds everywhere");
    assert_eq!(alone.sample_unchecked(4.0), turn);
}

/// A track made relative moves from nothing as it moved from its first key: a position's less the
/// first's, a rotation from no turn at all to each key's turn after the first's undone.
#[test]
fn a_relative_track_moves_away_from_its_first_key() {
    let axes = [
        curve("", "Transform.scale.x", &[CurveKey::at(0.0, 2.0), CurveKey::at(1.0, 3.0)]),
        curve("", "Transform.scale.y", &[CurveKey::at(0.0, 1.0)]),
        curve("", "Transform.scale.z", &[CurveKey::at(0.0, 1.0), CurveKey::at(1.0, 0.5)]),
    ];
    let relative = Track { path: Vec::new(), keys: TrackKeys::Scale(axes.into()) }.relative();
    assert_eq!(relative.sample(0.0), Held::Vector(Vec3::ZERO));
    assert_eq!(relative.sample(1.0), Held::Vector(Vec3::new(1.0, 0.0, -0.5)));

    let first = Quat::from_rotation_y(0.7);
    let then = Quat::from_rotation_x(0.4) * first;
    let turned = Track {
        path: Vec::new(),
        keys: TrackKeys::Rotation(turns("", None, &[(0.0, first), (1.0, then)]).into()),
    }
    .relative();
    let Held::Turn(start) = turned.sample(0.0) else { panic!("a rotation") };
    let Held::Turn(end) = turned.sample(1.0) else { panic!("a rotation") };
    assert!(start.abs_diff_eq(Quat::IDENTITY, 1e-6), "{start:?}");
    assert!((end * first).abs_diff_eq(then, 1e-6), "laid over the first, the key again");
}

/// A world reading `anims/<name>.anim` for each clip given, its clocks moving a tenth of a second a
/// frame; and a box, its animator, with a lid under it at (1, 2, 3).
fn project(test: &str, clips: &[(&str, serde_json::Value)]) -> (AbyssWorld, Entity, Entity) {
    let root = std::env::temp_dir().join(format!("abyss-tracks-{test}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("anims")).unwrap();
    for (name, clip) in clips {
        std::fs::write(root.join(format!("anims/{name}.anim")), clip.to_string()).unwrap();
    }
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    let bevy = world.bevy_world_mut();
    let animator = bevy.spawn((Name::new("Box"), Transform::default(), Animator::default())).id();
    let lid =
        bevy.spawn((Name::new("Lid"), Transform::from_xyz(1.0, 2.0, 3.0), ChildOf(animator))).id();
    (world, animator, lid)
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

fn clip_time(world: &AbyssWorld, entity: Entity) -> f32 {
    world.animator_state(entity.to_bits()).unwrap()[0].time
}

fn placed(world: &AbyssWorld, entity: Entity) -> Transform {
    *world.bevy_world().get::<Transform>(entity).unwrap()
}

/// A position from 0 to (10, 0, -10) over a second, and a rotation a quarter turn about Y.
fn slide() -> serde_json::Value {
    let quarter = Quat::from_rotation_y(core::f32::consts::FRAC_PI_2);
    serde_json::json!({
        "abyssClip": 1,
        "curves": [
            { "path": "Lid", "field": "Transform.translation.x", "keys": [{ "time": 0, "value": 0, "ease": "linear" }, { "time": 1, "value": 10 }] },
            { "path": "Lid", "field": "Transform.translation.y", "keys": [{ "time": 0, "value": 0 }] },
            { "path": "Lid", "field": "Transform.translation.z", "keys": [{ "time": 0, "value": 0, "ease": "linear" }, { "time": 1, "value": -10 }] },
        ],
        "orientations": [ { "path": "Lid", "keys": [{ "time": 0, "rotation": [quarter.x, quarter.y, quarter.z, quarter.w] }] } ],
    })
}

/// A clip file's position and rotation of the lid are Bevy's curves, under the lid's target id, and
/// none of them a value; they move the lid as their keys say, and as the clip stops the lid goes back
/// to where it was, or to where the game put it while the clip played.
#[test]
fn a_clip_file_moves_a_transform_through_bevy_and_puts_it_back() {
    let (mut world, animator, lid) = project("slide", &[("slide", slide())]);
    let clip = world.load_clip("anims/slide.anim").unwrap();
    world.play_clip(animator.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);
    frame(&mut world);

    let bevy = world.bevy_world();
    let played = bevy.resource::<Assets<AnimationClip>>();
    assert!(
        played.iter().any(|(_, clip)| clip
            .curves_for_target(target_id(&path("Lid")))
            .is_some_and(|curves| curves.len() == 2)),
        "a position and a rotation, Bevy's"
    );
    let moves = bevy.resource::<ClipMoves>();
    assert!(moves.0.values().any(|moves| moves.tracks.len() == 2 && moves.values.is_empty()));
    assert!(
        bevy.resource::<crate::animation::ClipCurves>().0.values().all(|curves| curves.is_empty()),
        "no value"
    );

    let time = clip_time(&world, animator);
    assert!(time > 0.05 && time < 0.95, "{time}");
    let now = placed(&world, lid);
    assert!(
        now.translation.distance(Vec3::new(10.0 * time, 0.0, -10.0 * time)) < 1e-4,
        "{now:?} at {time}"
    );
    assert!(now.rotation.abs_diff_eq(Quat::from_rotation_y(core::f32::consts::FRAC_PI_2), 1e-6));

    world.stop_clips(animator.to_bits()).unwrap();
    frame(&mut world);
    assert_eq!(placed(&world, lid), Transform::from_xyz(1.0, 2.0, 3.0), "back where it was");

    // Where the game puts the lid as the clip plays is where it goes back to.
    world.play_clip(animator.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);
    world.bevy_world_mut().get_mut::<Transform>(lid).unwrap().translation = Vec3::splat(7.0);
    frame(&mut world);
    assert_ne!(placed(&world, lid).translation, Vec3::splat(7.0), "the clip moves it");
    world.stop_clips(animator.to_bits()).unwrap();
    frame(&mut world);
    assert_eq!(placed(&world, lid).translation, Vec3::splat(7.0), "where the game put it");
    assert_eq!(placed(&world, lid).rotation, Quat::IDENTITY);
}

/// A fade from a clip keying the lid's X alone, a value, to one keying its position whole, a track,
/// takes X from one to the other through what is between; the Y and Z the track keys are the
/// track's throughout; and as the second stops the lid goes back to where it was.
#[test]
fn a_value_and_a_track_fade_as_one() {
    let x = serde_json::json!({
        "abyssClip": 1,
        "loop": true,
        "curves": [ { "path": "Lid", "field": "Transform.translation.x", "keys": [{ "time": 0, "value": 5 }, { "time": 1, "value": 5 }] } ],
    });
    let whole = serde_json::json!({
        "abyssClip": 1,
        "loop": true,
        "curves": [
            { "path": "Lid", "field": "Transform.translation.x", "keys": [{ "time": 0, "value": -5 }, { "time": 1, "value": -5 }] },
            { "path": "Lid", "field": "Transform.translation.y", "keys": [{ "time": 0, "value": 8 }] },
            { "path": "Lid", "field": "Transform.translation.z", "keys": [{ "time": 0, "value": 9 }] },
        ],
    });
    let (mut world, animator, lid) = project("fade", &[("x", x), ("whole", whole)]);
    let from = world.load_clip("anims/x.anim").unwrap();
    let to = world.load_clip("anims/whole.anim").unwrap();
    world.play_clip(animator.to_bits(), from, 0.0, None).unwrap();
    frame(&mut world);
    assert_eq!(placed(&world, lid).translation, Vec3::new(5.0, 2.0, 3.0));

    world.play_clip(animator.to_bits(), to, 1.0, None).unwrap();
    let mut seen = Vec::new();
    for _ in 0..14 {
        frame(&mut world);
        seen.push(placed(&world, lid).translation);
    }
    assert!(seen.iter().any(|at| at.x.abs() < 1.5), "through 0: {seen:?}");
    assert!(seen.iter().all(|at| at.x >= -5.0 - 1e-4 && at.x <= 5.0 + 1e-4), "{seen:?}");
    assert!(seen.iter().all(|at| (at.y, at.z) == (8.0, 9.0)), "the track's: {seen:?}");
    assert_eq!(*seen.last().unwrap(), Vec3::new(-5.0, 8.0, 9.0));

    world.stop_clips(animator.to_bits()).unwrap();
    frame(&mut world);
    assert_eq!(placed(&world, lid).translation, Vec3::new(1.0, 2.0, 3.0), "back where it was");
}

/// A clip file keying the angle about X of a bone a model's clip turns, faded into from that clip,
/// turns it over the model clip's turn as it goes on: X as it keys, Y as the model's clip has it
/// each frame.
#[test]
fn a_value_turns_a_bone_over_its_model_clip() {
    let root = std::env::temp_dir().join(format!("abyss-tracks-lean-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets/models")).unwrap();
    std::fs::create_dir_all(root.join("assets/anims")).unwrap();
    let source = root.join("assets/models/door.gltf");
    std::fs::copy(
        std::path::Path::new(env!("CARGO_MANIFEST_DIR"))
            .join("../../../dotnet/samples/Abyss.Orbit/assets/models/door.gltf"),
        &source,
    )
    .unwrap();
    let artifact = root.join("cache/models/xx/model.abymesh");
    crate::model::import(
        &source,
        &crate::import::ImportSettings::default(),
        &crate::model::animation::AnimationImport::default(),
        &artifact,
    )
    .unwrap();
    let lean = serde_json::json!({
        "abyssClip": 1,
        "loop": true,
        "curves": [ { "path": "Hinge", "field": "Transform.rotation.x", "keys": [{ "time": 0, "value": 10 }, { "time": 1, "value": 10 }] } ],
    });
    std::fs::write(root.join("assets/anims/lean.anim"), lean.to_string()).unwrap();

    let mut world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    world.use_imported_model("models/door.gltf", &artifact).unwrap();
    let bevy = world.bevy_world_mut();
    let animator = bevy.spawn((Name::new("Door"), Transform::default(), Animator::default())).id();
    let hinge = bevy.spawn((Name::new("Hinge"), Transform::default(), ChildOf(animator))).id();
    let open = world.load_clip("models/door.gltf#Open").unwrap();
    let lean = world.load_clip("anims/lean.anim").unwrap();
    for _ in 0..3 {
        frame(&mut world);
    }
    world.play_clip(animator.to_bits(), open, 0.0, Some(false)).unwrap();
    for _ in 0..2 {
        frame(&mut world);
    }
    world.play_clip(animator.to_bits(), lean, 2.0, None).unwrap();
    let mut seen = Vec::new();
    for _ in 0..4 {
        frame(&mut world);
        seen.push(crate::animation::rotation::to_degrees(placed(&world, hinge).rotation));
    }

    for angles in &seen {
        assert!((angles[0] - 10.0).abs() < 1e-2, "X as the clip file keys it: {seen:?}");
    }
    for pair in seen.windows(2) {
        assert!(
            (pair[1][1] - pair[0][1]).abs() > 1.0,
            "Y as the door's Open turns it on: {seen:?}"
        );
    }
}
