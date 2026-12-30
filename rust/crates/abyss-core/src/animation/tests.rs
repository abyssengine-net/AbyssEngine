//! Clips played on a world's entities: what is under an animator found by its names, a clip
//! carried on, faded and stopped, played before its animator or its clip is there, a skin bound,
//! the commands that play and stop, and a clip read out of a pack.

use core::time::Duration;
use std::path::{Path, PathBuf};

use bevy_animation::{AnimatedBy, AnimationPlayer, AnimationTargetId};
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::name::Name;
use bevy_math::Quat;
use bevy_mesh::skinning::SkinnedMesh;
use bevy_transform::components::Transform;

use super::{Animator, ClipState, SkinPending};
use crate::asset::AssetState;
use crate::import::ImportSettings;
use crate::model::animation::{AnimationImport, target_id};
use crate::world::{AbyssWorld, WorldSetup};

/// A frame of the game's clock: a tenth of a second.
const FRAME: Duration = Duration::from_millis(100);

/// The sample's models.
fn sample(file: &str) -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR"))
        .join("../../../dotnet/samples/Abyss.Orbit/assets/models")
        .join(file)
}

/// A world reading `models/<file>` out of a project's assets, imported into its cache as `clips`
/// say, its clock moving a tenth of a second a frame.
fn project(name: &str, file: &str, clips: &AnimationImport) -> AbyssWorld {
    imported(name, file, &ImportSettings::default(), clips)
}

/// [`project`], imported with `settings`.
fn imported(
    name: &str,
    file: &str,
    settings: &ImportSettings,
    clips: &AnimationImport,
) -> AbyssWorld {
    let root = std::env::temp_dir().join(format!("abyss-animation-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    let source = root.join("assets/models").join(Path::new(file).file_name().unwrap());
    std::fs::create_dir_all(source.parent().unwrap()).unwrap();
    std::fs::copy(sample(file), &source).unwrap();
    let artifact = root.join("cache/models/xx/model.abymesh");
    crate::model::import(&source, settings, clips, &artifact).unwrap();

    let mut world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    let path = format!("models/{}", Path::new(file).file_name().unwrap().to_str().unwrap());
    world.use_imported_model(&path, &artifact).unwrap();
    world
}

/// One frame and its tick.
fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

/// Runs frames until `done`, or long enough that it never will.
fn until(world: &mut AbyssWorld, done: impl Fn(&AbyssWorld) -> bool) {
    let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);
    while std::time::Instant::now() < deadline && !done(world) {
        frame(world);
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    assert!(done(world), "it never happened");
}

/// A clip loaded, and there.
fn clip(world: &mut AbyssWorld, path: &str) -> u64 {
    let id = world.load_clip(path).unwrap();
    until(world, |world| world.asset_state(id).unwrap() == AssetState::Loaded);
    id
}

/// The door as its prefab makes it: `Door`, with the animator, over `Frame` and `Hinge`, and
/// `Panel` under the hinge.
struct Door {
    root: Entity,
    hinge: Entity,
    panel: Entity,
}

fn door(world: &mut AbyssWorld) -> Door {
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn((Name::new("Door"), Transform::default(), Animator::default())).id();
    bevy.spawn((Name::new("Frame"), Transform::default(), ChildOf(root)));
    let hinge =
        bevy.spawn((Name::new("Hinge"), Transform::from_xyz(-0.5, 0.0, 0.0), ChildOf(root))).id();
    let panel = bevy.spawn((Name::new("Panel"), Transform::default(), ChildOf(hinge))).id();
    Door { root, hinge, panel }
}

fn turned(world: &AbyssWorld, entity: Entity) -> Quat {
    world.bevy_world().get::<Transform>(entity).unwrap().rotation
}

/// How far round the hinge is, in degrees, the way it opens.
fn opened(world: &AbyssWorld, door: &Door) -> f32 {
    let (axis, angle) = turned(world, door.hinge).to_axis_angle();
    if angle.abs() < 1e-4 { 0.0 } else { -axis.y * angle.to_degrees() }
}

fn state(world: &AbyssWorld, entity: Entity) -> Vec<ClipState> {
    world.animator_state(entity.to_bits()).unwrap()
}

/// What is under an animator is given the id its clips name it by, the path of names below the
/// animator, and the animator that moves it; and Open turns the hinge, gently at first, a quarter
/// turn by its end, where it stays and is done.
#[test]
fn a_clip_moves_what_is_under_its_animator_by_its_names() {
    let mut world = project("open", "door.gltf", &AnimationImport::default());
    let door = door(&mut world);
    let open = clip(&mut world, "models/door.gltf#Open");
    frame(&mut world);

    let bevy = world.bevy_world();
    assert_eq!(bevy.get::<AnimationTargetId>(door.hinge), Some(&target_id(&["Hinge".to_owned()])));
    assert_eq!(
        bevy.get::<AnimationTargetId>(door.panel),
        Some(&target_id(&["Hinge".to_owned(), "Panel".to_owned()]))
    );
    assert_eq!(bevy.get::<AnimatedBy>(door.panel).map(|by| by.0), Some(door.root));
    assert!(bevy.get::<AnimationPlayer>(door.root).is_some());

    world.play_clip(door.root.to_bits(), open, 0.0, Some(false)).unwrap();
    frame(&mut world);
    frame(&mut world);
    let early = opened(&world, &door);
    assert!(early > 0.0 && early < 20.0, "eased in: {early}");
    for _ in 0..2 {
        frame(&mut world);
    }
    assert!((opened(&world, &door) - 45.0).abs() < 2.0, "{}", opened(&world, &door));
    for _ in 0..6 {
        frame(&mut world);
    }
    assert!((opened(&world, &door) - 90.0).abs() < 0.5);
    let played = state(&world, door.root);
    assert_eq!(played.len(), 1);
    assert_eq!(played[0].clip, open);
    assert_eq!(
        played[0].flags & (ClipState::MAIN | ClipState::FINISHED | ClipState::LOOPS),
        ClipState::MAIN | ClipState::FINISHED
    );
    assert!((played[0].duration - 0.8).abs() < 1e-6);
}

/// A clip of a file whose lone top node was folded into its model moves a model of the same
/// skeleton under a top node more, as an animation exported alone beside its model does: Open's
/// `Hinge` turns this one's `Top/Hinge` a quarter turn by its end; and a door named as the clip,
/// playing it at once, still turns its own.
#[test]
fn a_clip_moves_a_skeleton_named_one_level_apart() {
    let mut world = project("open-under", "door.gltf", &AnimationImport::default());
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn((Name::new("Kept"), Transform::default(), Animator::default())).id();
    let top = bevy.spawn((Name::new("Top"), Transform::default(), ChildOf(root))).id();
    let hinge = bevy.spawn((Name::new("Hinge"), Transform::default(), ChildOf(top))).id();
    let door = door(&mut world);
    let open = clip(&mut world, "models/door.gltf#Open");
    frame(&mut world);

    world.play_clip(root.to_bits(), open, 0.0, Some(false)).unwrap();
    world.play_clip(door.root.to_bits(), open, 0.0, Some(false)).unwrap();
    for _ in 0..12 {
        frame(&mut world);
    }

    let (axis, angle) = turned(&world, hinge).to_axis_angle();
    assert!(
        (-axis.y * angle.to_degrees() - 90.0).abs() < 0.5,
        "Top/Hinge turned {}",
        angle.to_degrees()
    );
    assert!((opened(&world, &door) - 90.0).abs() < 0.5, "the door named as the clip");
}

/// A world whose one model, made here, is one node, `Hinge`, and its clip Hold, one key of its
/// translation at (1, 2, 3): its node, the file's lone top, folded into the model's root.
fn held(name: &str) -> AbyssWorld {
    let root = std::env::temp_dir().join(format!("abyss-animation-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    let folder = root.join("assets/models");
    std::fs::create_dir_all(&folder).unwrap();
    let floats: [f32; 4] = [0.25, 1.0, 2.0, 3.0];
    let bytes: Vec<u8> = floats.iter().flat_map(|float| float.to_le_bytes()).collect();
    std::fs::write(folder.join("held.bin"), bytes).unwrap();
    let gltf = serde_json::json!({
        "asset": { "version": "2.0" },
        "scene": 0,
        "scenes": [{ "nodes": [0] }],
        "nodes": [{ "name": "Hinge" }],
        "buffers": [{ "uri": "held.bin", "byteLength": 16 }],
        "bufferViews": [
            { "buffer": 0, "byteOffset": 0, "byteLength": 4 },
            { "buffer": 0, "byteOffset": 4, "byteLength": 12 }
        ],
        "accessors": [
            { "bufferView": 0, "componentType": 5126, "count": 1, "type": "SCALAR",
              "min": [0.25], "max": [0.25] },
            { "bufferView": 1, "componentType": 5126, "count": 1, "type": "VEC3" }
        ],
        "animations": [
            { "name": "Hold",
              "samplers": [{ "input": 0, "output": 1, "interpolation": "LINEAR" }],
              "channels": [{ "sampler": 0, "target": { "node": 0, "path": "translation" } }] }
        ]
    });
    let source = folder.join("held.gltf");
    std::fs::write(&source, gltf.to_string()).unwrap();
    let artifact = root.join("cache/models/xx/held.abymesh");
    crate::model::import(
        &source,
        &ImportSettings::default(),
        &AnimationImport::default(),
        &artifact,
    )
    .unwrap();

    let mut world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    world.use_imported_model("models/held.gltf", &artifact).unwrap();
    world
}

/// A clip whose file folded its one top node into the model's root moves that node by its name on
/// a skeleton whose top was kept: Hold puts `Kept`'s `Hinge` at (1, 2, 3), and `Kept`, placed at
/// (5, 0, 5), stays where it was put; on its own model, which has no `Hinge` below its root, it
/// moves the root.
#[test]
fn a_clip_s_folded_top_moves_its_bone_and_not_the_animator() {
    let mut world = held("held");
    let bevy = world.bevy_world_mut();
    let kept = bevy
        .spawn((Name::new("Kept"), Transform::from_xyz(5.0, 0.0, 5.0), Animator::default()))
        .id();
    let hinge = bevy.spawn((Name::new("Hinge"), Transform::default(), ChildOf(kept))).id();
    let own = bevy
        .spawn((Name::new("Hinge"), Transform::from_xyz(-5.0, 0.0, 0.0), Animator::default()))
        .id();
    let hold = clip(&mut world, "models/held.gltf#Hold");
    frame(&mut world);

    world.play_clip(kept.to_bits(), hold, 0.0, Some(false)).unwrap();
    world.play_clip(own.to_bits(), hold, 0.0, Some(false)).unwrap();
    for _ in 0..6 {
        frame(&mut world);
    }

    let at = |entity: Entity| world.bevy_world().get::<Transform>(entity).unwrap().translation;
    assert_eq!(at(hinge), bevy_math::Vec3::new(1.0, 2.0, 3.0), "the bone of the folded top's name");
    assert_eq!(
        at(kept),
        bevy_math::Vec3::new(5.0, 0.0, 5.0),
        "the animator stands where it was put"
    );
    assert!(world.bevy_world().get::<AnimationTargetId>(kept).is_none());
    assert_eq!(at(own), bevy_math::Vec3::new(1.0, 2.0, 3.0), "its own model's root, as before");

    // A child put under it finds its bones again, and it stands where it was put still.
    world.bevy_world_mut().spawn((Name::new("Extra"), Transform::default(), ChildOf(kept)));
    for _ in 0..4 {
        frame(&mut world);
    }
    let at = |entity: Entity| world.bevy_world().get::<Transform>(entity).unwrap().translation;
    assert_eq!(at(kept), bevy_math::Vec3::new(5.0, 0.0, 5.0), "still where it was put");
    assert!(world.bevy_world().get::<AnimationTargetId>(kept).is_none());
}

/// Held where an editor's playhead is: a clip posed at a time moves the hinge there and keeps it
/// there as frames go by; posed again, it moves; another clip posed is cut to; and a time that is
/// none is refused. A clip new to the animator is drawn a frame later, once Bevy has taken in the
/// graph it was added to.
#[test]
fn a_clip_is_held_where_it_is_posed() {
    let mut world = project("pose", "door.gltf", &AnimationImport::default());
    let door = door(&mut world);
    let open = clip(&mut world, "models/door.gltf#Open");
    let close = clip(&mut world, "models/door.gltf#Close");
    frame(&mut world);

    world.pose_clip(door.root.to_bits(), open, 0.4).unwrap();
    frame(&mut world);
    frame(&mut world);
    assert!((opened(&world, &door) - 45.0).abs() < 2.0, "{}", opened(&world, &door));
    for _ in 0..5 {
        frame(&mut world);
    }
    assert!((opened(&world, &door) - 45.0).abs() < 2.0, "held: {}", opened(&world, &door));

    world.pose_clip(door.root.to_bits(), open, 0.8).unwrap();
    frame(&mut world);
    assert!((opened(&world, &door) - 90.0).abs() < 0.5, "{}", opened(&world, &door));

    world.pose_clip(door.root.to_bits(), close, 0.3).unwrap();
    frame(&mut world);
    frame(&mut world);
    assert!((opened(&world, &door) - 45.0).abs() < 0.5, "{}", opened(&world, &door));
    let held = state(&world, door.root);
    assert_eq!((held[0].clip, held[0].weight), (close, 1.0), "cut to at once");

    for time in [-1.0, f32::NAN] {
        let refused = world.pose_clip(door.root.to_bits(), open, time).unwrap_err().to_string();
        assert!(refused.contains("not a time"), "{refused}");
    }
}

/// The door with events on its clips: Open's at 0.25 and 0.55 s.
fn evented(name: &str) -> AbyssWorld {
    let events = |times: &[(f32, &str)]| {
        times
            .iter()
            .map(|&(time, kind)| crate::model::animation::ClipEvent {
                time,
                kind: kind.into(),
                fields: "{}".into(),
            })
            .collect::<Vec<_>>()
    };
    let mut clips = AnimationImport { looped: vec!["Open".into()], ..AnimationImport::default() };
    clips.events.insert("Open".into(), events(&[(0.25, "Creak"), (0.55, "Thud")]));
    clips.events.insert("Close".into(), events(&[(0.05, "Latch")]));
    project(name, "door.gltf", &clips)
}

/// Played, a clip fires its events as it passes each, in order, once a lap, each with the
/// animator, the clip, which event it is, its time and the clip's weight; the editor's way of
/// holding a clip fires none; and the clip's events are there to read, as the editor wrote them.
#[test]
fn a_clip_fires_its_events_as_it_passes_them() {
    let mut world = evented("events");
    let door = door(&mut world);
    let open = clip(&mut world, "models/door.gltf#Open");
    frame(&mut world);
    assert_eq!(
        world.clip_events(open).unwrap(),
        r#"[{"time":0.25,"type":"Creak","fields":{}},{"time":0.55,"type":"Thud","fields":{}}]"#
    );

    world.pose_clip(door.root.to_bits(), open, 0.3).unwrap();
    let mut fired = Vec::new();
    for _ in 0..12 {
        frame(&mut world);
        fired.extend(world.fired_events());
    }
    assert!(fired.is_empty(), "held, a clip fires nothing: {fired:?}");

    world.stop_clips(door.root.to_bits()).unwrap();
    world.play_clip(door.root.to_bits(), open, 0.0, Some(true)).unwrap();
    for _ in 0..12 {
        frame(&mut world);
        fired.extend(world.fired_events());
    }
    let seen: Vec<(u64, u64, u32, f32, f32)> = fired
        .iter()
        .map(|event| (event.animator, event.clip, event.index, event.time, event.weight))
        .collect();
    let root = door.root.to_bits();
    assert_eq!(
        seen,
        [(root, open, 0, 0.25, 1.0), (root, open, 1, 0.55, 1.0), (root, open, 0, 0.25, 1.0)],
        "both, in order, and the first again on the second lap"
    );
}

/// While one clip fades into another, only the one drawn most fires: Close's event, passed as it
/// comes in, is not; Open's, passed as it goes, is.
#[test]
fn only_the_clip_drawn_most_fires_while_they_fade() {
    let mut world = evented("events-fade");
    let door = door(&mut world);
    let open = clip(&mut world, "models/door.gltf#Open");
    let close = clip(&mut world, "models/door.gltf#Close");
    frame(&mut world);

    world.play_clip(door.root.to_bits(), open, 0.0, Some(true)).unwrap();
    frame(&mut world);
    frame(&mut world);
    world.play_clip(door.root.to_bits(), close, 1.0, Some(false)).unwrap();
    let mut fired = Vec::new();
    for _ in 0..2 {
        frame(&mut world);
        fired.extend(world.fired_events());
    }
    assert_eq!(
        fired.iter().map(|event| (event.clip, event.index)).collect::<Vec<_>>(),
        [(open, 0)],
        "{fired:?}"
    );
}

/// The door with a C# component on its root, `Hinged`, whose `Open` its clips' curves write: up from
/// 0 to 1 over Open, and down over Close; and a whole-number field, `Turns`, Open's curve writes.
fn hinged(name: &str) -> (AbyssWorld, Door, u32) {
    hinged_as(name, "Hinged", "Hinged")
}

/// The door of [`hinged`], its component registered as `registered` and its curves naming it as
/// `named`.
fn hinged_as(name: &str, registered: &str, named: &str) -> (AbyssWorld, Door, u32) {
    let mut clips = AnimationImport { looped: vec!["Open".into()], ..AnimationImport::default() };
    let curve = |field: &str, keys: &[(f32, f32)]| crate::model::animation::ClipCurve {
        path: Vec::new(),
        field: field.into(),
        unit: crate::model::animation::LengthUnit::Px,
        smooth: false,
        keys: keys
            .iter()
            .map(|&(time, value)| crate::model::animation::CurveKey::at(time, value))
            .collect(),
    };
    clips.curves.insert(
        "Open".into(),
        vec![
            curve(&format!("{named}.Open"), &[(0.0, 0.0), (0.8, 1.0)]),
            curve(&format!("{named}.Turns"), &[(0.0, 0.0), (0.8, 4.0)]),
        ],
    );
    clips
        .curves
        .insert("Close".into(), vec![curve(&format!("{named}.Open"), &[(0.0, 1.0), (0.6, 0.0)])]);
    let mut world = project(name, "door.gltf", &clips);
    let spec = crate::component::ComponentSpec::new(registered, 8, 4);
    let fields = [
        crate::layout::DeclaredField {
            name: "Open".into(),
            offset: 0,
            kind: crate::layout::FieldKind::F32,
            count: 1,
        },
        crate::layout::DeclaredField {
            name: "Turns".into(),
            offset: 4,
            kind: crate::layout::FieldKind::I32,
            count: 1,
        },
    ];
    let hinged = world.register_component_described(&spec, &fields).unwrap();
    let door = door(&mut world);
    world.add_component(door.root.to_bits(), hinged).unwrap();
    (world, door, hinged)
}

/// What the door's `Hinged` holds: its `Open` and its `Turns`.
fn read_hinged(world: &AbyssWorld, door: &Door, hinged: u32) -> (f32, i32) {
    let mut bytes = [0u8; 8];
    world.read_component(door.root.to_bits(), hinged, &mut bytes).unwrap();
    (
        f32::from_le_bytes(bytes[0..4].try_into().unwrap()),
        i32::from_le_bytes(bytes[4..8].try_into().unwrap()),
    )
}

/// A tween of a field a clip writes holds it while it runs, written after the clip; once it ends,
/// the clip writes the field again the next frame.
#[test]
fn a_tween_holds_a_field_a_clip_writes_while_it_runs() {
    let (mut world, door, hinged) = hinged("tween-over-clip");
    let open = clip(&mut world, "models/door.gltf#Open");
    frame(&mut world);
    world.pose_clip(door.root.to_bits(), open, 0.4).unwrap();
    frame(&mut world);
    frame(&mut world);
    assert!((read_hinged(&world, &door, hinged).0 - 0.5).abs() < 1e-5, "the clip holds it");

    let timing = crate::tween::TweenTiming {
        seconds: 1.0,
        delay: 0.0,
        ease: crate::tween::Ease::Linear,
        loops: 1,
        ping_pong: false,
        unscaled: false,
    };
    let id = crate::tween::start(
        world.bevy_world_mut(),
        door.root,
        &["Hinged.Open"],
        &[3.0],
        Some(&[2.0]),
        crate::model::animation::LengthUnit::Px,
        timing,
    )
    .unwrap();
    for _ in 0..5 {
        frame(&mut world);
    }
    let value = read_hinged(&world, &door, hinged).0;
    assert!((value - 2.5).abs() < 1e-4, "the tween's, half way: {value}");

    for _ in 0..5 {
        frame(&mut world);
    }
    assert_eq!(crate::tween::state(world.bevy_world(), id), crate::tween::TweenState::Done);
    assert!((read_hinged(&world, &door, hinged).0 - 3.0).abs() < 1e-5, "where the tween went");
    frame(&mut world);
    assert!((read_hinged(&world, &door, hinged).0 - 0.5).abs() < 1e-5, "the clip's again");
}

/// A clip's curves write an sbyte, a short and a ushort as the numbers they are, below zero and past
/// a short's top too, and a condition reads each back as it is held.
#[test]
fn a_clip_s_curves_write_small_whole_numbers_and_a_condition_reads_them() {
    let mut clips = AnimationImport { looped: vec!["Open".into()], ..AnimationImport::default() };
    let curve = |field: &str, keys: &[(f32, f32)]| crate::model::animation::ClipCurve {
        path: Vec::new(),
        field: field.into(),
        unit: crate::model::animation::LengthUnit::Px,
        smooth: false,
        keys: keys
            .iter()
            .map(|&(time, value)| crate::model::animation::CurveKey::at(time, value))
            .collect(),
    };
    clips.curves.insert(
        "Open".into(),
        vec![
            curve("Small.Step", &[(0.0, 10.0), (0.8, -110.0)]),
            curve("Small.Depth", &[(0.0, 0.0), (0.8, -30000.0)]),
            curve("Small.Span", &[(0.0, 0.0), (0.8, 60000.0)]),
        ],
    );
    let mut world = project("small", "door.gltf", &clips);
    let spec = crate::component::ComponentSpec::new("Small", 6, 2);
    let declared = |name: &str, offset: u32, kind: crate::layout::FieldKind| {
        crate::layout::DeclaredField { name: name.into(), offset, kind, count: 1 }
    };
    let fields = [
        declared("Step", 0, crate::layout::FieldKind::I8),
        declared("Depth", 2, crate::layout::FieldKind::I16),
        declared("Span", 4, crate::layout::FieldKind::U16),
    ];
    let small = world.register_component_described(&spec, &fields).unwrap();
    let door = door(&mut world);
    world.add_component(door.root.to_bits(), small).unwrap();
    let open = clip(&mut world, "models/door.gltf#Open");

    let held = |world: &AbyssWorld| {
        let mut bytes = [0u8; 6];
        world.read_component(door.root.to_bits(), small, &mut bytes).unwrap();
        (
            i8::from_le_bytes([bytes[0]]),
            i16::from_le_bytes([bytes[2], bytes[3]]),
            u16::from_le_bytes([bytes[4], bytes[5]]),
        )
    };
    let read = |world: &AbyssWorld, name: &str| {
        let bevy = world.bevy_world();
        super::fields::read(bevy, door.root, super::fields::find(bevy, name).unwrap())
    };

    world.pose_clip(door.root.to_bits(), open, 0.4).unwrap();
    frame(&mut world);
    frame(&mut world);
    assert_eq!(held(&world), (-50, -15000, 30000));

    world.pose_clip(door.root.to_bits(), open, 0.8).unwrap();
    frame(&mut world);
    assert_eq!(held(&world), (-110, -30000, 60000));
    assert_eq!(read(&world, "Small.Step"), Some(-110.0));
    assert_eq!(read(&world, "Small.Depth"), Some(-30000.0));
    assert_eq!(read(&world, "Small.Span"), Some(60000.0));
}

/// A clip's curves write the fields they name on its animator as it plays - a fraction as one, a
/// whole number rounded - held where a held clip is; and while one clip fades into another, the
/// field is the two curves' values weighed by how much of each is drawn.
#[test]
fn a_clip_s_curves_write_the_animator_s_fields() {
    let (mut world, door, hinged) = hinged("curves");
    let open = clip(&mut world, "models/door.gltf#Open");
    let close = clip(&mut world, "models/door.gltf#Close");
    frame(&mut world);
    assert_eq!(read_hinged(&world, &door, hinged), (0.0, 0));

    world.pose_clip(door.root.to_bits(), open, 0.4).unwrap();
    frame(&mut world);
    frame(&mut world);
    let (value, turns) = read_hinged(&world, &door, hinged);
    assert!((value - 0.5).abs() < 1e-5, "{value}");
    assert_eq!(turns, 2);

    // 0.36 s along, Turns is 1.8: rounded, not cut short.
    world.pose_clip(door.root.to_bits(), open, 0.36).unwrap();
    frame(&mut world);
    let (value, turns) = read_hinged(&world, &door, hinged);
    assert!((value - 0.45).abs() < 1e-5, "{value}");
    assert_eq!(turns, 2);

    world.pose_clip(door.root.to_bits(), open, 0.8).unwrap();
    frame(&mut world);
    assert_eq!(read_hinged(&world, &door, hinged), (1.0, 4));

    // Close faded in over a second from Open held at its end: a frame in, Close is a tenth of what
    // is drawn at its start, where its curve is 1 too; then, held there, Open's 1 and Close's 1.
    world.stop_clips(door.root.to_bits()).unwrap();
    world.play_clip(door.root.to_bits(), open, 0.0, Some(true)).unwrap();
    for _ in 0..3 {
        frame(&mut world);
    }
    world.play_clip(door.root.to_bits(), close, 1.0, Some(false)).unwrap();
    frame(&mut world);
    frame(&mut world);
    let states = state(&world, door.root);
    let weights: f32 = states.iter().map(|playing| playing.weight).sum();
    let open_at = states.iter().find(|playing| playing.clip == open).unwrap();
    let close_at = states.iter().find(|playing| playing.clip == close).unwrap();
    let want = ((open_at.time / 0.8).min(1.0) * open_at.weight
        + (1.0 - (close_at.time / 0.6).min(1.0)) * close_at.weight)
        / weights;
    let (value, _) = read_hinged(&world, &door, hinged);
    assert!((value - want).abs() < 0.02, "{value} is not {want}: {states:?}");
    assert!(close_at.weight > 0.0 && open_at.weight > 0.0, "{states:?}");

    // Open played once to its end writes Turns 4; Close, fading in, has no curve for Turns, so
    // Turns stays Open's 4 all the while, not 4 weighed down by how little of Open is left.
    world.stop_clips(door.root.to_bits()).unwrap();
    world.play_clip(door.root.to_bits(), open, 0.0, Some(false)).unwrap();
    for _ in 0..10 {
        frame(&mut world);
    }
    world.play_clip(door.root.to_bits(), close, 1.0, Some(false)).unwrap();
    for _ in 0..6 {
        frame(&mut world);
    }
    let states = state(&world, door.root);
    let open_at = states.iter().find(|playing| playing.clip == open).unwrap();
    assert!(open_at.weight < 0.8, "{states:?}");
    assert_eq!(read_hinged(&world, &door, hinged).1, 4, "{states:?}");
}

/// A game's component is named in full, and a clip's curves write its fields by its full name; by
/// its last word alone they write nothing.
#[test]
fn a_clip_s_curves_name_a_game_s_component_in_full() {
    for (name, named, written) in
        [("curves-full", "Acme.Game.Hinged", (1.0, 4)), ("curves-short", "Hinged", (0.0, 0))]
    {
        let (mut world, door, hinged) = hinged_as(name, "Acme.Game.Hinged", named);
        let open = clip(&mut world, "models/door.gltf#Open");
        frame(&mut world);
        world.pose_clip(door.root.to_bits(), open, 0.8).unwrap();
        frame(&mut world);
        frame(&mut world);
        assert_eq!(read_hinged(&world, &door, hinged), written, "{named}");
    }
}

/// What a curve names a component by: its name, and in a path to a field, the longest name before
/// a dot that names one; never the last word of a full name.
#[test]
fn a_curve_names_a_component_by_its_name() {
    let target = |id: usize| -> super::CurveTarget {
        (bevy_ecs::component::ComponentId::new(id), Vec::new().into())
    };
    let id =
        |targets: &super::CurveTargets, name: &str| targets.get(name).map(|found| found.0.index());
    let mut targets = super::CurveTargets::default();
    targets.insert("Gate".into(), target(1));
    targets.insert("Acme.Game".into(), target(2));
    targets.insert("Acme.Game.Hinged".into(), target(3));

    assert_eq!(id(&targets, "Gate"), Some(1));
    assert_eq!(id(&targets, "Acme.Game.Hinged"), Some(3));
    assert_eq!(id(&targets, "Hinged"), None, "not the last word of a full name");
    assert_eq!(id(&targets, "Acme.Game"), Some(2));
    assert_eq!(id(&targets, "Game"), None);
    assert_eq!(targets.split("Gate.Want"), Some(("Gate", "Want")));
    assert_eq!(targets.split("Acme.Game.Hinged.Offset.X"), Some(("Acme.Game.Hinged", "Offset.X")));
    assert_eq!(targets.split("Acme.Game.Open"), Some(("Acme.Game", "Open")));
    assert_eq!(targets.split("Hinged.Open"), None);
    assert_eq!(targets.split("Transform.translation.y"), None);
    assert_eq!(
        targets.split("Acme.Game.Hinged"),
        Some(("Acme.Game", "Hinged")),
        "a field of Acme.Game"
    );

    // Said again, a name names the newest; one let go names nothing.
    targets.insert("Acme.Game.Hinged".into(), target(4));
    assert_eq!(id(&targets, "Acme.Game.Hinged"), Some(4));
    targets.retain(|name, _| name != "Acme.Game.Hinged");
    assert_eq!(id(&targets, "Acme.Game.Hinged"), None);
    assert_eq!(id(&targets, "Gate"), Some(1), "kept");
}

/// A model imported again without a clip's curves: once the new import lands, the clip writes the
/// field no more.
#[test]
fn a_clip_imported_again_without_its_curves_writes_nothing() {
    let (mut world, door, hinged) = hinged("curves-again");
    let open = clip(&mut world, "models/door.gltf#Open");
    world.pose_clip(door.root.to_bits(), open, 0.4).unwrap();
    frame(&mut world);
    frame(&mut world);
    assert!((read_hinged(&world, &door, hinged).0 - 0.5).abs() < 1e-5);

    // Imported again with an event on Open and no curves: the event says when it has landed.
    let root = std::env::temp_dir().join("abyss-animation-curves-again");
    let mut clips = AnimationImport { looped: vec!["Open".into()], ..AnimationImport::default() };
    clips.events.insert(
        "Open".into(),
        vec![crate::model::animation::ClipEvent {
            time: 0.1,
            kind: "Creak".into(),
            fields: "{}".into(),
        }],
    );
    let artifact = root.join("cache/models/xx/model.abymesh");
    let source = root.join("assets/models/door.gltf");
    crate::model::import(&source, &ImportSettings::default(), &clips, &artifact).unwrap();
    world.use_imported_model("models/door.gltf", &artifact).unwrap();
    until(&mut world, |world| world.clip_events(open).unwrap().contains("Creak"));

    world.pose_clip(door.root.to_bits(), open, 0.8).unwrap();
    frame(&mut world);
    frame(&mut world);
    let (value, _) = read_hinged(&world, &door, hinged);
    assert!((value - 0.5).abs() < 1e-5, "written again: {value}");
}

/// A component taken out of a game's code is not written by a curve naming it, though the animator
/// keeps it, with what it held, and plays on.
#[test]
fn a_curve_leaves_a_component_taken_out_of_the_code_alone() {
    let (mut world, door, hinged) = hinged("curves-forgotten");
    let open = clip(&mut world, "models/door.gltf#Open");
    frame(&mut world);
    world.forget_declared_name(hinged);
    world.pose_clip(door.root.to_bits(), open, 0.8).unwrap();
    frame(&mut world);
    frame(&mut world);
    assert!(state(&world, door.root).iter().any(|playing| playing.clip == open));
    assert_eq!(read_hinged(&world, &door, hinged), (0.0, 0));
}

/// Sync markers, each a time and a name.
fn marked(markers: &[(f32, &str)]) -> Vec<crate::model::animation::ClipMarker> {
    markers
        .iter()
        .map(|&(time, name)| crate::model::animation::ClipMarker { time, name: name.into() })
        .collect()
}

/// Where a clip faded into starts by the markers of the one it fades from: the same fraction of
/// the way between the markers of the names the other is between - not the same seconds; a lap
/// back or on for a clip that loops, round again in one that loops and held at the end of one that
/// does not; seconds from the marker of the name where there is no pair of them; the first of the
/// pair where a name is used twice; and none where either has no markers, or the one faded into
/// has none of the name.
#[test]
fn a_clip_faded_into_starts_where_the_markers_line_it_up() {
    use super::sync::{Lined, synced_start};
    let open = marked(&[(0.2, "Ajar"), (0.6, "Wide")]);
    let close = marked(&[(0.1, "Ajar"), (0.5, "Wide")]);
    let from = |looped| Lined { markers: &open, duration: 0.8, looped };
    let to = |looped| Lined { markers: &close, duration: 0.6, looped };
    let start = |from: Lined<'_>, time: f32, to: Lined<'_>| synced_start(&from, time, &to);
    let near = |got: Option<f32>, want: f32| {
        assert!(got.is_some_and(|got| (got - want).abs() < 1e-5), "{got:?} is not {want}");
    };

    near(start(from(true), 0.4, to(true)), 0.3);
    near(start(from(true), 0.3, to(true)), 0.2);
    // Past Wide, Ajar is next a lap on, as it is after Close's Wide.
    near(start(from(true), 0.7, to(true)), 0.55);
    // Before Ajar, Wide was a lap back; Close's start, three quarters from Wide to Ajar, comes round.
    near(start(from(true), 0.1, to(true)), 0.05);
    // A clip that does not loop has no marker before its first, or after its last.
    near(start(from(false), 0.1, to(true)), 0.0);
    near(start(from(false), 0.7, to(false)), 0.6);
    // Held at the ends of a clip that does not loop.
    near(start(from(false), 0.79, to(false)), 0.6);
    near(start(from(false), 0.0, to(false)), 0.0);
    near(start(from(true), 0.7, to(false)), 0.6);

    let unpaired = marked(&[(0.1, "Ajar"), (0.3, "Shut")]);
    near(start(from(true), 0.4, Lined { markers: &unpaired, duration: 0.6, looped: true }), 0.3);
    let twice = marked(&[(0.1, "Ajar"), (0.3, "Ajar"), (0.4, "Wide")]);
    near(start(from(true), 0.4, Lined { markers: &twice, duration: 0.6, looped: true }), 0.35);

    let other = marked(&[(0.1, "Shut")]);
    assert_eq!(
        start(from(true), 0.4, Lined { markers: &other, duration: 0.6, looped: true }),
        None
    );
    assert_eq!(start(from(true), 0.4, Lined { markers: &[], duration: 0.6, looped: true }), None);
    assert_eq!(start(Lined { markers: &[], duration: 0.8, looped: true }, 0.4, to(true)), None);
}

/// Close faded in from Open, both marked: it starts where Open is between Ajar and Wide, at once;
/// cut to, it starts at its beginning; played to its end and faded in again, it starts again rather
/// than lined up with itself; and once the door is imported again without markers, faded in from
/// Open at its beginning.
#[test]
fn a_fade_starts_the_clip_where_its_markers_line_it_up() {
    let mut clips = AnimationImport { looped: vec!["Open".into()], ..AnimationImport::default() };
    let marker =
        |time: f32, name: &str| crate::model::animation::ClipMarker { time, name: name.into() };
    clips.markers.insert("Open".into(), vec![marker(0.2, "Ajar"), marker(0.6, "Wide")]);
    clips.markers.insert("Close".into(), vec![marker(0.1, "Ajar"), marker(0.5, "Wide")]);
    let mut world = project("synced", "door.gltf", &clips);
    let door = door(&mut world);
    let open = clip(&mut world, "models/door.gltf#Open");
    let close = clip(&mut world, "models/door.gltf#Close");
    let time_of = |world: &AbyssWorld, clip: u64| {
        state(world, door.root)
            .iter()
            .find(|playing| playing.clip == clip)
            .map(|playing| playing.time)
    };

    world.play_clip(door.root.to_bits(), open, 0.0, Some(true)).unwrap();
    until(&mut world, |world| time_of(world, open).is_some_and(|time| time > 0.25 && time < 0.55));
    let at = time_of(&world, open).unwrap();
    world.play_clip(door.root.to_bits(), close, 0.5, Some(false)).unwrap();
    let started = time_of(&world, close).unwrap();
    assert!((started - (at - 0.1)).abs() < 1e-4, "Close at {started}, Open at {at}");

    world.stop_clips(door.root.to_bits()).unwrap();
    world.play_clip(door.root.to_bits(), open, 0.0, Some(true)).unwrap();
    until(&mut world, |world| time_of(world, open).is_some_and(|time| time > 0.25 && time < 0.55));
    world.play_clip(door.root.to_bits(), close, 0.0, Some(false)).unwrap();
    assert_eq!(time_of(&world, close), Some(0.0), "a cut starts at the beginning");

    until(&mut world, |world| {
        state(world, door.root)
            .iter()
            .any(|playing| playing.clip == close && playing.flags & ClipState::FINISHED != 0)
    });
    world.play_clip(door.root.to_bits(), close, 0.5, Some(false)).unwrap();
    assert_eq!(time_of(&world, close), Some(0.0), "played again, not lined up with itself");

    // Imported again with an event on Open and no markers: the event says when it has landed.
    let root = std::env::temp_dir().join("abyss-animation-synced");
    let mut again = AnimationImport { looped: vec!["Open".into()], ..AnimationImport::default() };
    again.events.insert(
        "Open".into(),
        vec![crate::model::animation::ClipEvent {
            time: 0.1,
            kind: "Creak".into(),
            fields: "{}".into(),
        }],
    );
    let artifact = root.join("cache/models/xx/model.abymesh");
    let source = root.join("assets/models/door.gltf");
    crate::model::import(&source, &ImportSettings::default(), &again, &artifact).unwrap();
    world.use_imported_model("models/door.gltf", &artifact).unwrap();
    until(&mut world, |world| world.clip_events(open).unwrap().contains("Creak"));

    world.stop_clips(door.root.to_bits()).unwrap();
    world.play_clip(door.root.to_bits(), open, 0.0, Some(true)).unwrap();
    until(&mut world, |world| time_of(world, open).is_some_and(|time| time > 0.25 && time < 0.55));
    world.play_clip(door.root.to_bits(), close, 0.5, Some(false)).unwrap();
    assert_eq!(time_of(&world, close), Some(0.0), "no markers, so at its beginning");
}

/// Played again while it plays, a clip carries on where it is; played again once it is done, it
/// starts again.
#[test]
fn playing_what_already_plays_carries_it_on() {
    let mut world = project("again", "door.gltf", &AnimationImport::default());
    let door = door(&mut world);
    let open = clip(&mut world, "models/door.gltf#Open");

    world.play_clip(door.root.to_bits(), open, 0.0, Some(false)).unwrap();
    for _ in 0..3 {
        frame(&mut world);
    }
    let time = state(&world, door.root)[0].time;
    world.play_clip(door.root.to_bits(), open, 0.25, None).unwrap();
    frame(&mut world);
    assert!(state(&world, door.root)[0].time > time, "carried on, not started again");

    for _ in 0..8 {
        frame(&mut world);
    }
    assert!(state(&world, door.root)[0].flags & ClipState::FINISHED != 0);
    world.play_clip(door.root.to_bits(), open, 0.0, Some(false)).unwrap();
    assert_eq!(state(&world, door.root)[0].flags & ClipState::FINISHED, 0, "started again");
    assert!(state(&world, door.root)[0].time < 0.05);
}

/// A clip played with a fade comes in as the one before goes out, the two weighing one between
/// them, the newer first; and the one before stops once it has gone. Stop stops every clip.
#[test]
fn a_fade_takes_one_clip_into_another() {
    let mut world = project("fade", "door.gltf", &AnimationImport::default());
    let door = door(&mut world);
    let open = clip(&mut world, "models/door.gltf#Open");
    let close = clip(&mut world, "models/door.gltf#Close");

    world.play_clip(door.root.to_bits(), open, 0.0, Some(true)).unwrap();
    frame(&mut world);
    frame(&mut world);
    world.play_clip(door.root.to_bits(), close, 0.5, None).unwrap();
    frame(&mut world);
    frame(&mut world);

    let both = state(&world, door.root);
    assert_eq!(
        both.iter().map(|clip| clip.clip).collect::<Vec<_>>(),
        [close, open],
        "the newer first"
    );
    assert!(both[0].flags & ClipState::MAIN != 0 && both[1].flags & ClipState::MAIN == 0);
    assert!(both[1].flags & ClipState::LOOPS != 0);
    assert!((both[0].weight + both[1].weight - 1.0).abs() < 1e-4);
    assert!(both[1].weight > 0.0 && both[1].weight < 1.0, "still going: {}", both[1].weight);

    for _ in 0..6 {
        frame(&mut world);
    }
    assert_eq!(state(&world, door.root).iter().map(|clip| clip.clip).collect::<Vec<_>>(), [close]);

    world.stop_clips(door.root.to_bits()).unwrap();
    assert!(state(&world, door.root).is_empty());
}

/// A clip played as its own setting says, before it has landed, loops once it has, if its import
/// says it does; and one played so once it has landed, whether it plays already or afresh.
#[test]
fn a_clip_loops_as_its_import_says_once_it_lands() {
    let looping =
        AnimationImport { skip: false, looped: vec!["Close".into()], ..AnimationImport::default() };
    let mut world = project("loops", "door.gltf", &looping);
    let door = door(&mut world);

    // Before a frame: the model's file is on its way, and has not landed.
    let close = world.load_clip("models/door.gltf#Close").unwrap();
    world.play_clip(door.root.to_bits(), close, 0.0, None).unwrap();
    assert_eq!(state(&world, door.root)[0].flags & ClipState::LOOPS, 0, "not known yet");
    until(&mut world, |world| world.asset_state(close).unwrap() == AssetState::Loaded);
    frame(&mut world);
    assert!(state(&world, door.root)[0].flags & ClipState::LOOPS != 0);

    world.play_clip(door.root.to_bits(), close, 0.0, Some(false)).unwrap();
    assert_eq!(state(&world, door.root)[0].flags & ClipState::LOOPS, 0, "the call over the clip");
    world.play_clip(door.root.to_bits(), close, 0.0, None).unwrap();
    assert!(state(&world, door.root)[0].flags & ClipState::LOOPS != 0, "as the clip, playing");

    world.stop_clips(door.root.to_bits()).unwrap();
    world.play_clip(door.root.to_bits(), close, 0.0, None).unwrap();
    assert!(state(&world, door.root)[0].flags & ClipState::LOOPS != 0, "as the clip, afresh");
}

/// A clip played on an entity before it has an animator plays once it has one; and stopped before,
/// does not.
#[test]
fn a_clip_played_before_its_animator_plays_once_it_has_one() {
    let mut world = project("later", "door.gltf", &AnimationImport::default());
    let open = clip(&mut world, "models/door.gltf#Open");
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn((Name::new("Door"), Transform::default())).id();
    let hinge = bevy.spawn((Name::new("Hinge"), Transform::default(), ChildOf(root))).id();

    world.play_clip(root.to_bits(), open, 0.0, Some(false)).unwrap();
    assert!(world.animator_state(root.to_bits()).is_err(), "no animator yet");
    world.bevy_world_mut().entity_mut(root).insert(Animator::default());
    for _ in 0..4 {
        frame(&mut world);
    }
    assert_eq!(state(&world, root)[0].clip, open);
    assert!(turned(&world, hinge).angle_between(Quat::IDENTITY) > 0.1);

    let other = world.bevy_world_mut().spawn((Name::new("Door"), Transform::default())).id();
    world.play_clip(other.to_bits(), open, 0.0, None).unwrap();
    world.stop_clips(other.to_bits()).unwrap();
    world.bevy_world_mut().entity_mut(other).insert(Animator::default());
    frame(&mut world);
    assert!(state(&world, other).is_empty());
}

/// Renamed or put somewhere else under its animator, an entity is found again by its new path; and
/// what is under an animator under another is the inner one's, and stays so when only the outer
/// one looks again.
#[test]
fn what_is_under_an_animator_is_found_again_as_it_changes() {
    let mut world = project("found", "door.gltf", &AnimationImport::default());
    let door = door(&mut world);
    frame(&mut world);

    world.bevy_world_mut().entity_mut(door.hinge).insert(Name::new("Gate"));
    frame(&mut world);
    assert_eq!(
        world.bevy_world().get::<AnimationTargetId>(door.panel),
        Some(&target_id(&["Gate".to_owned(), "Panel".to_owned()]))
    );

    world.bevy_world_mut().entity_mut(door.panel).insert(ChildOf(door.root));
    frame(&mut world);
    assert_eq!(
        world.bevy_world().get::<AnimationTargetId>(door.panel),
        Some(&target_id(&["Panel".to_owned()]))
    );

    world.bevy_world_mut().entity_mut(door.hinge).insert(Animator::default());
    let inner = world
        .bevy_world_mut()
        .spawn((Name::new("Leaf"), Transform::default(), ChildOf(door.hinge)))
        .id();
    frame(&mut world);
    assert_eq!(world.bevy_world().get::<AnimatedBy>(inner).map(|by| by.0), Some(door.hinge));
    assert_eq!(
        world.bevy_world().get::<AnimationTargetId>(inner),
        Some(&target_id(&["Leaf".to_owned()]))
    );

    // The panel is the outer animator's alone, so only it looks again.
    world.bevy_world_mut().entity_mut(door.panel).insert(Name::new("Board"));
    frame(&mut world);
    assert_eq!(
        world.bevy_world().get::<AnimationTargetId>(door.panel),
        Some(&target_id(&["Board".to_owned()]))
    );
    assert_eq!(world.bevy_world().get::<AnimatedBy>(inner).map(|by| by.0), Some(door.hinge));
    assert_eq!(
        world.bevy_world().get::<AnimatedBy>(door.hinge).map(|by| by.0),
        Some(door.hinge),
        "an animator is the root of its own clips"
    );
}

/// A speed changed plays every clip at it; and asking what plays of an entity with no animator is
/// refused, saying so.
#[test]
fn an_animator_s_speed_plays_every_clip_at_it() {
    let mut world = project("speed", "door.gltf", &AnimationImport::default());
    let door = door(&mut world);
    let open = clip(&mut world, "models/door.gltf#Open");
    world.play_clip(door.root.to_bits(), open, 0.0, Some(true)).unwrap();
    frame(&mut world);

    world.bevy_world_mut().get_mut::<Animator>(door.root).unwrap().speed = 0.0;
    frame(&mut world);
    let held = state(&world, door.root)[0].time;
    frame(&mut world);
    assert!((state(&world, door.root)[0].time - held).abs() < 1e-6, "held");

    let refused = world.animator_state(door.hinge.to_bits()).unwrap_err().to_string();
    assert!(refused.contains("`Hinge` has no Animator"), "{refused}");
    assert!(
        world
            .play_clip(door.root.to_bits(), open, -1.0, None)
            .unwrap_err()
            .to_string()
            .contains("not a time")
    );
}

/// A skinned mesh not bound to its joints is drawn still: its skin's every joint the entity
/// itself, bound where it stands, and no bounds following its joints.
fn assert_still(world: &AbyssWorld, drawn: Entity, why: &str) {
    let bevy = world.bevy_world();
    let skin =
        bevy.get::<SkinnedMesh>(drawn).unwrap_or_else(|| panic!("{why}: no skin to draw it with"));
    assert!(skin.joints.iter().all(|&joint| joint == drawn), "{why}: {:?}", skin.joints);
    let binds = bevy
        .resource::<bevy_asset::Assets<bevy_mesh::skinning::SkinnedMeshInverseBindposes>>()
        .get(&skin.inverse_bindposes)
        .unwrap();
    assert!(binds.iter().all(|bind| *bind == bevy_math::Mat4::IDENTITY), "{why}");
    assert_eq!(binds.len(), skin.joints.len(), "{why}: a matrix a joint");
    assert!(bevy.get::<SkinPending>(drawn).is_some(), "{why}: still waiting");
    assert!(bevy.get::<bevy_camera::visibility::DynamicSkinnedMeshBounds>(drawn).is_none());
}

/// The Fox's mesh put on an entity with no animator above it, as a mesh is picked for a cube, is
/// drawn still for good, what it is drawn with kept; and its skin shows no bones in the Scene panel.
#[test]
fn a_skinned_mesh_with_no_animator_above_it_is_drawn_still() {
    let mut world = imported(
        "fox-alone",
        "fox/fox.glb",
        &ImportSettings::default(),
        &AnimationImport::default(),
    );
    let mesh = world.load_mesh("models/fox.glb#Mesh0/Primitive0").unwrap();
    let cube = world.mesh_by_name("Cube").unwrap();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();
    let drawn = world.bevy_world_mut().spawn((Name::new("Cube"), Transform::default())).id();
    let give = |world: &mut AbyssWorld, mesh: u64, material: u64| {
        world
            .with_registry(|bevy, registry| {
                crate::asset::attach_meshes(bevy, registry, &[drawn], &[mesh], &[material])
            })
            .unwrap();
    };
    // Its skin known first, from another entity drawn with it, so giving it marks the cube at once.
    let known = world.bevy_world_mut().spawn(Transform::default()).id();
    world
        .with_registry(|bevy, registry| {
            crate::asset::attach_mesh(bevy, registry, known, mesh, material)
        })
        .unwrap();
    until(&mut world, |world| world.bevy_world().get::<SkinPending>(known).is_some());

    give(&mut world, cube, material);
    give(&mut world, mesh, crate::asset::NO_ASSET);
    assert_still(&world, drawn, "given it");
    for _ in 0..3 {
        frame(&mut world);
    }
    assert_still(&world, drawn, "no animator");
    assert_eq!(world.mesh_of(drawn), Some((mesh, material)));
    assert!(crate::gizmo::scene_bones(world.bevy_world_mut()).is_empty());
}

/// The Fox's mesh, put on an entity under the animator its skeleton is under, is bound to its 24
/// joints by their names; one whose joint is not there is drawn as it was bound, and bound once it
/// is. Turned and scaled as the sample imports it, each joint's place times its inverse bind matrix
/// is where the mesh was bound: its vertices are where its import put them until a clip moves them.
/// Another mesh takes the skin away, and the Fox's put back, its skin known, is bound again.
#[test]
fn a_skinned_mesh_is_bound_to_its_joints_under_its_animator() {
    let settings = ImportSettings {
        axes: crate::import::ImportAxes::Convert as u32,
        scale: 0.01f32.to_bits(),
        ..ImportSettings::default()
    };
    let mut world = imported("fox", "fox/fox.glb", &settings, &AnimationImport::default());

    // The Fox's nodes, as its prefab makes them, read from its import's description.
    let description: serde_json::Value = serde_json::from_str(
        &std::fs::read_to_string(
            std::env::temp_dir().join("abyss-animation-fox/cache/models/xx/model.json"),
        )
        .unwrap(),
    )
    .unwrap();
    let nodes = description["nodes"].as_array().unwrap().clone();
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn((Name::new("fox"), Transform::default(), Animator::default())).id();
    let mut entities = vec![Entity::PLACEHOLDER; nodes.len()];
    let mut waiting: Vec<(usize, Entity)> = description["roots"]
        .as_array()
        .unwrap()
        .iter()
        .map(|at| (at.as_u64().unwrap() as usize, root))
        .collect();
    let numbers = |value: &serde_json::Value| -> Vec<f32> {
        value.as_array().unwrap().iter().map(|number| number.as_f64().unwrap() as f32).collect()
    };
    while let Some((at, parent)) = waiting.pop() {
        let name = nodes[at]["name"].as_str().unwrap();
        let (t, r, s) = (
            numbers(&nodes[at]["translation"]),
            numbers(&nodes[at]["rotation"]),
            numbers(&nodes[at]["scale"]),
        );
        let placed = Transform {
            translation: bevy_math::Vec3::new(t[0], t[1], t[2]),
            rotation: Quat::from_xyzw(r[0], r[1], r[2], r[3]),
            scale: bevy_math::Vec3::new(s[0], s[1], s[2]),
        };
        let entity = bevy.spawn((Name::new(name.to_owned()), placed, ChildOf(parent))).id();
        entities[at] = entity;
        for child in nodes[at]["children"].as_array().unwrap() {
            waiting.push((child.as_u64().unwrap() as usize, entity));
        }
    }
    let drawn = entities[nodes.iter().position(|node| node["name"] == "fox").unwrap()];
    let tail = entities[nodes.iter().position(|node| node["name"] == "b_Tail03_014").unwrap()];
    world.bevy_world_mut().entity_mut(tail).insert(Name::new("Stub"));

    let mesh = world.load_mesh("models/fox.glb#Mesh0/Primitive0").unwrap();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();
    world
        .with_registry(|bevy, registry| {
            crate::asset::attach_mesh(bevy, registry, drawn, mesh, material)
        })
        .unwrap();

    until(&mut world, |world| world.bevy_world().get::<SkinPending>(drawn).is_some());
    for _ in 0..3 {
        frame(&mut world);
    }
    assert_still(&world, drawn, "a joint is missing");

    world.bevy_world_mut().entity_mut(tail).insert(Name::new("b_Tail03_014"));
    until(&mut world, |world| world.bevy_world().get::<SkinPending>(drawn).is_none());
    let skinned = world.bevy_world().get::<SkinnedMesh>(drawn).unwrap();
    assert_eq!(skinned.joints.len(), 24);
    assert_eq!(
        world.bevy_world().get::<Name>(skinned.joints[0]).map(Name::as_str),
        Some("_rootJoint")
    );
    assert!(world.bevy_world().get::<SkinPending>(drawn).is_none());

    frame(&mut world);
    let bevy = world.bevy_world();
    let skinned = bevy.get::<SkinnedMesh>(drawn).unwrap();
    let binds = bevy
        .resource::<bevy_asset::Assets<bevy_mesh::skinning::SkinnedMeshInverseBindposes>>()
        .get(&skinned.inverse_bindposes)
        .unwrap();
    let mesh = bevy.get::<bevy_transform::components::GlobalTransform>(drawn).unwrap().to_matrix();
    for (joint, bind) in skinned.joints.iter().zip(binds.iter()) {
        let placed = bevy.get::<bevy_transform::components::GlobalTransform>(*joint).unwrap();
        assert!(
            (placed.to_matrix() * *bind).abs_diff_eq(mesh, 1e-4),
            "{} bends the mesh where it was not bound",
            bevy.get::<Name>(*joint).unwrap()
        );
    }
    assert!(
        world
            .bevy_world()
            .get::<bevy_camera::visibility::DynamicSkinnedMeshBounds>(drawn)
            .is_some()
    );

    // Given its mesh again, it waits to be bound again, drawn still, its joints' bounds gone.
    let fox = world.load_mesh("models/fox.glb#Mesh0/Primitive0").unwrap();
    world
        .with_registry(|bevy, registry| {
            crate::asset::attach_mesh(bevy, registry, drawn, fox, material)
        })
        .unwrap();
    assert_still(&world, drawn, "given its mesh again");
    until(&mut world, |world| world.bevy_world().get::<SkinPending>(drawn).is_none());

    // A mesh with no skin put on it in its place takes the skin away.
    let other = world.create_mesh(&crate::asset::MeshData {
        positions: &[[0.0; 3], [1.0, 0.0, 0.0], [0.0, 1.0, 0.0]],
        normals: None,
        uvs: None,
        colors: None,
        indices: &[0, 1, 2],
    });
    world
        .with_registry(|bevy, registry| {
            crate::asset::attach_mesh(bevy, registry, drawn, other.unwrap(), material)
        })
        .unwrap();
    assert!(world.bevy_world().get::<SkinnedMesh>(drawn).is_none());

    let fox = world.load_mesh("models/fox.glb#Mesh0/Primitive0").unwrap();
    world
        .with_registry(|bevy, registry| {
            crate::asset::attach_mesh(bevy, registry, drawn, fox, material)
        })
        .unwrap();
    assert!(world.bevy_world().get::<SkinPending>(drawn).is_some(), "marked as it is given");
    frame(&mut world);
    assert_eq!(
        world.bevy_world().get::<SkinnedMesh>(drawn).map(|skin| skin.joints.len()),
        Some(24)
    );
}

/// What an animator is given is Bevy's to work out, and what the engine keeps of it its own, so a
/// scene leaves both out, Play's snapshot does not name them, and the inspector grays them; the
/// animator is not.
#[test]
fn what_an_animator_is_given_is_computed() {
    let mut world = project("computed", "door.gltf", &AnimationImport::default());
    let door = door(&mut world);
    frame(&mut world);

    let bevy = world.bevy_world_mut();
    let computed = |bevy: &mut bevy_ecs::world::World, id| crate::computed::is_computed(bevy, id);
    for id in [
        bevy.register_component::<AnimationPlayer>(),
        bevy.register_component::<AnimationTargetId>(),
        bevy.register_component::<AnimatedBy>(),
        bevy.register_component::<bevy_animation::graph::AnimationGraphHandle>(),
        bevy.register_component::<bevy_animation::transition::AnimationTransitions>(),
        bevy.register_component::<SkinnedMesh>(),
        bevy.register_component::<super::Played>(),
        bevy.register_component::<super::PlayLater>(),
        bevy.register_component::<super::Retarget>(),
        bevy.register_component::<SkinPending>(),
    ] {
        assert!(computed(bevy, id));
    }
    let animator = bevy.register_component::<Animator>();
    assert!(!computed(bevy, animator));
    let _ = door;
}

/// The commands that play and stop: a clip faded and looped as each says, as the action whose id each
/// gave, an animator that has gone skipped, and every clip stopped.
#[test]
fn the_commands_play_and_stop() {
    use crate::command::{CommandHeader, CommandKind, apply};

    let mut world = project("commands", "door.gltf", &AnimationImport::default());
    let door = door(&mut world);
    let open = clip(&mut world, "models/door.gltf#Open");
    let gone = world.bevy_world_mut().spawn(Animator::default()).id();
    world.bevy_world_mut().despawn(gone);

    // As a command buffer gives them, apart from the world's own, which count up from 1.
    const OPENED: u64 = 1 << 63;
    let play = |fade: f32, looped: u64| u64::from(fade.to_bits()) | (looped << 32);
    let data: Vec<u64> = vec![
        door.root.to_bits(),
        gone.to_bits(),
        open,
        open,
        play(0.0, 1),
        play(0.0, 1),
        0,
        0,
        0,
        0,
        OPENED,
        OPENED + 1,
    ];
    let bytes: Vec<u8> = data.iter().flat_map(|value| value.to_le_bytes()).collect();
    let headers = [CommandHeader {
        kind: CommandKind::PlayClip as u32,
        archetype: 0,
        count: 2,
        data_offset: 0,
    }];
    // SAFETY: `bytes` holds exactly the payload the header describes.
    let outcome = unsafe { apply(&mut world, &headers, bytes.as_ptr(), bytes.len()) }.unwrap();
    assert_eq!(outcome.added, 1, "the one that has gone skipped");
    frame(&mut world);
    assert!(state(&world, door.root)[0].flags & ClipState::LOOPS != 0);
    assert_eq!(
        world.action_state(door.root.to_bits(), OPENED).unwrap(),
        super::ActionState::Playing
    );

    // Close, faded in over a second: a frame in, both are drawn, Close coming in.
    let close = clip(&mut world, "models/door.gltf#Close");
    let data: Vec<u64> = vec![door.root.to_bits(), close, play(1.0, 2), 0, 0, OPENED + 2];
    let bytes: Vec<u8> = data.iter().flat_map(|value| value.to_le_bytes()).collect();
    let headers = [CommandHeader { count: 1, ..headers[0] }];
    // SAFETY: as above.
    unsafe { apply(&mut world, &headers, bytes.as_ptr(), bytes.len()) }.unwrap();
    frame(&mut world);
    let states = state(&world, door.root);
    assert_eq!(states.iter().map(|state| state.clip).collect::<Vec<_>>(), [close, open]);
    assert!(states[0].weight > 0.0 && states[0].weight < 1.0, "{}", states[0].weight);
    let closing = world.action_state(door.root.to_bits(), OPENED + 2).unwrap();
    let opened = world.action_state(door.root.to_bits(), OPENED).unwrap();
    assert_eq!((closing, opened), (super::ActionState::Playing, super::ActionState::Replaced));

    let bytes: Vec<u8> = [door.root.to_bits(), 0].iter().flat_map(|v| v.to_le_bytes()).collect();
    let headers = [CommandHeader {
        kind: CommandKind::StopClips as u32,
        archetype: 0,
        count: 1,
        data_offset: 0,
    }];
    // SAFETY: as above.
    unsafe { apply(&mut world, &headers, bytes.as_ptr(), bytes.len()) }.unwrap();
    assert!(state(&world, door.root).is_empty());
}

/// A clip asked for of a model with no clip of its name has failed, its model's clips said; and a
/// path naming no clip is refused.
#[test]
fn a_clip_a_model_does_not_have_fails() {
    let mut world = project("missing", "door.gltf", &AnimationImport::default());
    let swing = world.load_clip("models/door.gltf#Swing").unwrap();
    until(&mut world, |world| world.asset_state(swing).unwrap() != AssetState::Loading);
    assert_eq!(world.asset_state(swing).unwrap(), AssetState::Failed);
    assert!(world.load_clip("models/door.gltf").is_err());
    assert!(world.load_clip("models/door.gltf#").is_err());
}

/// A built game's clip, read out of its pack as its model's meshes are: the model's skins and clips
/// under the model's path and `#Animation`, from a world with nothing in its folders.
#[test]
fn a_clip_is_read_out_of_a_pack() {
    use crate::asset::index::FileId;
    use crate::pack::{EntryKind, PackWriter};

    let root = std::env::temp_dir().join("abyss-animation-pack");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets")).unwrap();
    let artifact = root.join("cache/door.abymesh");
    crate::model::import(
        &sample("door.gltf"),
        &ImportSettings::default(),
        &AnimationImport::default(),
        &artifact,
    )
    .unwrap();

    let pack = root.join("game.abypack");
    let door = FileId([7; 16]);
    let mut writer = PackWriter::create(&pack, crate::pack::Codec::Lz4).unwrap();
    writer
        .add(door, 0, EntryKind::Mesh, "models/door.gltf", &std::fs::read(&artifact).unwrap(), &[])
        .unwrap();
    let animation = std::fs::read(crate::model::animation::animation_of(&artifact)).unwrap();
    writer
        .add(door, 2, EntryKind::Animation, "models/door.gltf#Animation", &animation, &[door])
        .unwrap();
    writer.finish().unwrap();

    let mut world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    world.mount_pack(&pack).unwrap();

    let door = self::door(&mut world);
    let open = clip(&mut world, "models/door.gltf#Open");
    world.play_clip(door.root.to_bits(), open, 0.0, Some(false)).unwrap();
    for _ in 0..10 {
        frame(&mut world);
    }
    assert!((opened(&world, &door) - 90.0).abs() < 0.5);
}

/// A layer's name is known from code by its FNV-1a hash, as C# makes it.
#[test]
fn a_layers_key_is_its_names_hash() {
    assert_eq!(super::layer_key(""), 0xcbf2_9ce4_8422_2325);
    assert_eq!(super::layer_key("a"), 0xaf63_dc4c_8601_ec8c);
    assert_eq!(super::layer_key("Look"), super::layer_key("Look"));
    assert_ne!(super::layer_key("Look"), super::layer_key("look"));
}

/// Played from code on an animator no controller runs, an action plays until another takes its
/// place, whatever its layer and priority, or until its clip is done or it is stopped; the same
/// clip played again is carried on, both actions playing; and an animator keeps the ends of its
/// last [`super::ENDS_KEPT`] actions, forgetting older ones.
#[test]
fn an_action_on_an_animator_no_controller_runs_ends_as_another_takes_its_place() {
    use super::ActionState::{Played, Playing, Replaced, Stopped, Unknown};

    let mut world = project("actions", "door.gltf", &AnimationImport::default());
    let door = door(&mut world);
    let root = door.root.to_bits();
    let open = clip(&mut world, "models/door.gltf#Open");
    let close = clip(&mut world, "models/door.gltf#Close");
    let how = |world: &AbyssWorld, action| world.action_state(root, action).unwrap();

    let first = world.play_action(root, open, 0.0, Some(true), 0, 0).unwrap();
    let again =
        world.play_action(root, open, 0.0, Some(true), super::layer_key("Over"), 9).unwrap();
    assert_ne!(first, again, "each its own id");
    frame(&mut world);
    assert_eq!((how(&world, first), how(&world, again)), (Playing, Playing), "carried on");

    let other = world.play_action(root, close, 0.0, Some(false), 0, -5).unwrap();
    assert_eq!(how(&world, first), Replaced, "its priority not read");
    assert_eq!(how(&world, again), Replaced);
    until(&mut world, |world| how(world, other) != Playing);
    assert_eq!(how(&world, other), Played);

    let stopped = world.play_action(root, open, 0.0, Some(true), 0, 0).unwrap();
    assert_eq!(how(&world, other), Played, "kept as it ended");
    world.stop_clips(root).unwrap();
    assert_eq!(how(&world, stopped), Stopped);
    assert_eq!(how(&world, u64::MAX), Unknown, "never played");

    // Four ends kept, and as many more as are kept: the three oldest forgotten.
    for at in 0..super::ENDS_KEPT {
        let clip = if at % 2 == 0 { close } else { open };
        world.play_action(root, clip, 0.0, Some(true), 0, 0).unwrap();
    }
    assert_eq!(how(&world, other), Unknown, "forgotten");
    assert_eq!(how(&world, stopped), Stopped, "still kept");
}

/// Two clips played on an entity before it has an animator play in order once it has: the first
/// replaced by the second. So too on one whose animator was taken away and given back.
#[test]
fn actions_asked_for_before_an_animator_is_added_play_in_order() {
    use super::ActionState::{Playing, Replaced};

    let mut world = project("actions-early", "door.gltf", &AnimationImport::default());
    let open = clip(&mut world, "models/door.gltf#Open");
    let close = clip(&mut world, "models/door.gltf#Close");
    let door = door(&mut world);
    for again in [false, true] {
        let bevy = world.bevy_world_mut();
        let entity = if again { door.root } else { bevy.spawn(Name::new("Door")).id() };
        bevy.entity_mut(entity).remove::<Animator>();
        let root = entity.to_bits();
        let first = world.play_action(root, open, 0.0, Some(true), 0, 0).unwrap();
        let second = world.play_action(root, close, 0.0, Some(true), 0, 0).unwrap();
        assert!(world.bevy_world().get::<super::PlayLater>(entity).is_some(), "both wait");
        assert_eq!(world.action_state(root, first).unwrap(), Playing, "waiting");
        world.bevy_world_mut().entity_mut(entity).insert(Animator::default());
        for _ in 0..3 {
            frame(&mut world);
        }
        assert_eq!(world.action_state(root, first).unwrap(), Replaced, "again: {again}");
        assert_eq!(world.action_state(root, second).unwrap(), Playing);
        assert_eq!(state(&world, entity)[0].clip, close);
    }

    // Stopped before it has an animator, a layer's or all: forgotten, and never played.
    let entity = world.bevy_world_mut().spawn(Name::new("Door")).id();
    let root = entity.to_bits();
    let over = world.play_action(root, open, 0.0, Some(true), super::layer_key("Over"), 0).unwrap();
    let under = world.play_action(root, close, 0.0, Some(true), 0, 0).unwrap();
    world.stop_layer(root, super::layer_key("Over")).unwrap();
    assert_eq!(world.action_state(root, over).unwrap(), super::ActionState::Unknown);
    assert_eq!(world.action_state(root, under).unwrap(), Playing);
    let again =
        world.play_action(root, open, 0.0, Some(true), super::layer_key("Over"), 0).unwrap();
    world.stop_clips(root).unwrap();
    assert_eq!(world.action_state(root, under).unwrap(), super::ActionState::Unknown);
    assert_eq!(world.action_state(root, again).unwrap(), super::ActionState::Unknown);
    world.bevy_world_mut().entity_mut(entity).insert(Animator::default());
    for _ in 0..3 {
        frame(&mut world);
    }
    assert!(state(&world, entity).is_empty());
}
