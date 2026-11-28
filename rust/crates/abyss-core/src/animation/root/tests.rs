//! Root motion's tests: a curve's step within a lap, over its end, backwards and at the end of a clip
//! that is done; a model's walk and turn taken out of its hips, moving and turning the animator's
//! entity as they play while the hips stay where they began; and a file of clips alone whose top
//! is its hips, moving a model it is played on and not its own.

use std::time::Duration;

use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::name::Name;
use bevy_math::{Quat, Vec3};
use bevy_transform::components::Transform;

use super::*;
use crate::asset::AssetState;
use crate::import::ImportSettings;
use crate::model::animation::{AnimationImport, RootParts};
use crate::world::{AbyssWorld, WorldSetup};

/// A frame of the game's clock: a tenth of a second.
const FRAME: Duration = Duration::from_millis(100);

fn near(got: Vec3, want: Vec3) {
    assert!((got - want).length() < 1e-3, "{got} is not {want}");
}

/// A root that goes 2 forward along Z over a second while turning a quarter turn, straight.
fn curve() -> RootCurve {
    RootCurve {
        times: vec![0.0, 1.0],
        moves: vec![Vec3::ZERO, Vec3::new(0.0, 0.0, 2.0)],
        turns: vec![0.0, std::f32::consts::FRAC_PI_2],
        from_top: false,
    }
}

/// A step is the travel since where it began, in its own space as it stood there, and its turning;
/// over the end of a lap it goes on from the start; backwards it comes back; a clip that is done
/// goes no further than its end.
#[test]
fn a_curve_steps_within_a_lap_over_its_end_backwards_and_to_its_end() {
    let curve = curve();
    let whole = curve.step(0.0, 1.0);
    near(whole.moved, Vec3::new(0.0, 0.0, 2.0));
    assert!((whole.turned - std::f32::consts::FRAC_PI_2).abs() < 1e-5);

    // From halfway, the travel left is seen as the root stood there, an eighth turn round.
    let rest = curve.step(0.5, 1.0);
    near(
        rest.moved,
        Quat::from_rotation_y(-std::f32::consts::FRAC_PI_4) * Vec3::new(0.0, 0.0, 1.0),
    );

    // Round the end: to the end, then from the start, as the entity stands after the first.
    let lapped = curve.played(0.9, 0.1, true, true);
    let want = curve.step(0.9, 1.0).then(curve.step(0.0, 0.1));
    near(lapped.moved, want.moved);
    assert!((lapped.turned - want.turned).abs() < 1e-5);
    assert!((lapped.turned - 0.2 * std::f32::consts::FRAC_PI_2).abs() < 1e-5);

    let back = curve.played(0.6, 0.4, false, false);
    near(back.moved, curve.step(0.6, 0.4).moved);
    assert!(back.turned < 0.0);
    let back_round = curve.played(0.1, 0.9, false, true);
    assert!((back_round.turned + 0.2 * std::f32::consts::FRAC_PI_2).abs() < 1e-5);

    // Done: up to the end, past which a clip that does not loop says it is.
    let done = curve.played(0.9, 1.3, true, false);
    near(done.moved, curve.step(0.9, 1.0).moved);
}

/// A world whose one model, made here, is `Rig` over `Hips`: Walk carries the hips 2 forward along
/// the file's Z over a second at a height of 1, looping; Turn turns them a quarter turn about Y
/// over a second, standing. Imported with their root motion as `parts` say, on the hips.
fn walker(name: &str, parts: RootParts) -> AbyssWorld {
    imported_walker(name, parts, &ImportSettings::default())
}

/// [`walker`], imported as `settings` say.
fn imported_walker(name: &str, parts: RootParts, settings: &ImportSettings) -> AbyssWorld {
    let root = std::env::temp_dir().join(format!("abyss-root-motion-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    let folder = root.join("assets/models");
    std::fs::create_dir_all(&folder).unwrap();
    let half = std::f32::consts::FRAC_PI_4;
    let floats: Vec<f32> = [
        // Times.
        vec![0.0, 1.0],
        // Walk: the hips' translation.
        vec![0.0, 1.0, 0.0, 0.0, 1.0, 2.0],
        // Turn: the hips' rotation, none, then a quarter turn about Y.
        vec![0.0, 0.0, 0.0, 1.0, 0.0, half.sin(), 0.0, half.cos()],
    ]
    .concat();
    let bytes: Vec<u8> = floats.iter().flat_map(|float| float.to_le_bytes()).collect();
    std::fs::write(folder.join("walker.bin"), &bytes).unwrap();
    let gltf = serde_json::json!({
        "asset": { "version": "2.0" },
        "scene": 0,
        "scenes": [{ "nodes": [0] }],
        "nodes": [{ "name": "Rig", "children": [1] }, { "name": "Hips", "translation": [0.0, 1.0, 0.0] }],
        "buffers": [{ "uri": "walker.bin", "byteLength": bytes.len() }],
        "bufferViews": [
            { "buffer": 0, "byteOffset": 0, "byteLength": 8 },
            { "buffer": 0, "byteOffset": 8, "byteLength": 24 },
            { "buffer": 0, "byteOffset": 32, "byteLength": 32 }
        ],
        "accessors": [
            { "bufferView": 0, "componentType": 5126, "count": 2, "type": "SCALAR", "min": [0.0], "max": [1.0] },
            { "bufferView": 1, "componentType": 5126, "count": 2, "type": "VEC3" },
            { "bufferView": 2, "componentType": 5126, "count": 2, "type": "VEC4" }
        ],
        "animations": [
            { "name": "Walk",
              "samplers": [{ "input": 0, "output": 1, "interpolation": "LINEAR" }],
              "channels": [{ "sampler": 0, "target": { "node": 1, "path": "translation" } }] },
            { "name": "Turn",
              "samplers": [{ "input": 0, "output": 2, "interpolation": "LINEAR" }],
              "channels": [{ "sampler": 0, "target": { "node": 1, "path": "rotation" } }] }
        ]
    });
    let source = folder.join("walker.gltf");
    std::fs::write(&source, gltf.to_string()).unwrap();
    let artifact = root.join("cache/models/xx/walker.abymesh");
    let mut clips = AnimationImport {
        looped: vec!["Walk".into()],
        root_bone: Some(vec!["Hips".into()]),
        ..AnimationImport::default()
    };
    clips.root_motion.insert("Walk".into(), parts);
    clips.root_motion.insert("Turn".into(), parts);
    crate::model::import(&source, settings, &clips, &artifact).unwrap();

    let mut world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    world.use_imported_model("models/walker.gltf", &artifact).unwrap();
    world
}

/// A world whose model, made here, is a file of clips alone with `Hips` at its top, folded into the
/// model's root: Walk carries them 2 forward along Z over a second at a height of 1, looping. Its
/// root bone is left to be found, and Walk's travel taken out.
fn hips_alone(name: &str) -> AbyssWorld {
    let root = std::env::temp_dir().join(format!("abyss-root-motion-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    let folder = root.join("assets/models");
    std::fs::create_dir_all(&folder).unwrap();
    let floats: [f32; 8] = [0.0, 1.0, 0.0, 1.0, 0.0, 0.0, 1.0, 2.0];
    let bytes: Vec<u8> = floats.iter().flat_map(|float| float.to_le_bytes()).collect();
    std::fs::write(folder.join("walker.bin"), &bytes).unwrap();
    let gltf = serde_json::json!({
        "asset": { "version": "2.0" },
        "scene": 0,
        "scenes": [{ "nodes": [0] }],
        "nodes": [{ "name": "Hips", "translation": [0.0, 1.0, 0.0] }],
        "buffers": [{ "uri": "walker.bin", "byteLength": bytes.len() }],
        "bufferViews": [
            { "buffer": 0, "byteOffset": 0, "byteLength": 8 },
            { "buffer": 0, "byteOffset": 8, "byteLength": 24 }
        ],
        "accessors": [
            { "bufferView": 0, "componentType": 5126, "count": 2, "type": "SCALAR", "min": [0.0], "max": [1.0] },
            { "bufferView": 1, "componentType": 5126, "count": 2, "type": "VEC3" }
        ],
        "animations": [
            { "name": "Walk",
              "samplers": [{ "input": 0, "output": 1, "interpolation": "LINEAR" }],
              "channels": [{ "sampler": 0, "target": { "node": 0, "path": "translation" } }] }
        ]
    });
    let source = folder.join("walker.gltf");
    std::fs::write(&source, gltf.to_string()).unwrap();
    let artifact = root.join("cache/models/xx/walker.abymesh");
    let mut clips = AnimationImport { looped: vec!["Walk".into()], ..AnimationImport::default() };
    clips.root_motion.insert("Walk".into(), RootParts { moves: true, turns: true, height: false });
    crate::model::import(&source, &ImportSettings::default(), &clips, &artifact).unwrap();

    let mut world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    world.use_imported_model("models/walker.gltf", &artifact).unwrap();
    world
}

/// The walker as its prefab makes it: `Rig`, its root, with the animator, over `Hips`.
fn rig(world: &mut AbyssWorld) -> (Entity, Entity) {
    let bevy = world.bevy_world_mut();
    let animator = Animator { apply_root_motion: true, ..Animator::default() };
    let rig = bevy.spawn((Name::new("Rig"), Transform::default(), animator)).id();
    let hips =
        bevy.spawn((Name::new("Hips"), Transform::from_xyz(0.0, 1.0, 0.0), ChildOf(rig))).id();
    (rig, hips)
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

/// Plays `name` on the rig, once its clip is there, and runs a frame for it to start.
fn played(world: &mut AbyssWorld, rig: Entity, name: &str, looped: bool) {
    let clip = world.load_clip(&format!("models/walker.gltf#{name}")).unwrap();
    let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);
    while world.asset_state(clip).unwrap() != AssetState::Loaded {
        assert!(std::time::Instant::now() < deadline, "the clip never landed");
        frame(world);
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    world.play_clip(rig.to_bits(), clip, 0.0, Some(looped)).unwrap();
    frame(world);
}

fn placed(world: &AbyssWorld, entity: Entity) -> Transform {
    *world.bevy_world().get::<Transform>(entity).unwrap()
}

/// Walk, its travel taken out: the rig goes 2 a second along the way the hips walked, Z, on over
/// every lap with no jump back, and the hips stay where they began, at their height; each frame's
/// step is kept for code. With Apply Root Motion off, the step is still worked out and the rig
/// stays. In an editor and not playing, it plays in place, and the rig stays where it stands.
#[test]
fn a_walk_moves_its_entity_and_leaves_its_hips_where_they_began() {
    let mut world = walker("walk", RootParts { moves: true, turns: true, height: false });
    let (rig, hips) = rig(&mut world);
    played(&mut world, rig, "Walk", true);
    let start = placed(&world, rig).translation;

    for _ in 0..15 {
        frame(&mut world);
    }
    let gone = placed(&world, rig).translation - start;
    near(gone, Vec3::new(0.0, 0.0, 3.0));
    near(placed(&world, hips).translation, Vec3::new(0.0, 1.0, 0.0));
    let step = *world.bevy_world().get::<RootMotion>(rig).unwrap();
    near(step.moved, Vec3::new(0.0, 0.0, 0.2));
    assert!(step.turned.abs() < 1e-5);

    world.bevy_world_mut().get_mut::<Animator>(rig).unwrap().apply_root_motion = false;
    let held = placed(&world, rig).translation;
    for _ in 0..5 {
        frame(&mut world);
    }
    near(placed(&world, rig).translation, held);
    near(world.bevy_world().get::<RootMotion>(rig).unwrap().moved, Vec3::new(0.0, 0.0, 0.2));

    world.bevy_world_mut().get_mut::<Animator>(rig).unwrap().apply_root_motion = true;
    world.set_game_mode(crate::game::GameMode::Editing).unwrap();
    let (other, _) = self::rig(&mut world);
    world.bevy_world_mut().get_mut::<Animator>(other).unwrap().unscaled_time = true;
    played(&mut world, other, "Walk", true);
    for _ in 0..5 {
        frame(&mut world);
    }
    near(placed(&world, rig).translation, held);
    near(placed(&world, other).translation, Vec3::ZERO);
}

/// Turn, its turning taken out: the rig turns a quarter turn about Y over the clip's second, and
/// stops there as the clip is done; the hips are not turned at all.
#[test]
fn a_turn_turns_its_entity_and_not_its_hips() {
    let mut world = walker("turn", RootParts { moves: false, turns: true, height: false });
    let (rig, hips) = rig(&mut world);
    played(&mut world, rig, "Turn", false);

    for _ in 0..20 {
        frame(&mut world);
    }
    let turned = placed(&world, rig).rotation;
    let quarter = Quat::from_rotation_y(std::f32::consts::FRAC_PI_2);
    assert!(turned.angle_between(quarter) < 1e-3, "turned {turned}, not a quarter turn");
    assert!(placed(&world, hips).rotation.angle_between(Quat::IDENTITY) < 1e-3);
    near(placed(&world, rig).translation, Vec3::ZERO);
}

/// Walk imported turned to the engine's forward and twice as large: the rig goes twice as far along
/// -Z, where Bake Axis Conversion puts the file's Z, and the hips stay where they began, at twice
/// their height: the bone as it stands and as the clip moves it are turned and scaled alike.
#[test]
fn a_walk_turned_and_scaled_with_its_model_moves_as_its_model_was() {
    let settings = ImportSettings {
        axes: crate::import::ImportAxes::Convert as u32,
        scale: 2.0f32.to_bits(),
        ..ImportSettings::default()
    };
    let parts = RootParts { moves: true, turns: false, height: false };
    let mut world = imported_walker("walk-turned", parts, &settings);
    let (rig, hips) = rig(&mut world);
    played(&mut world, rig, "Walk", true);
    let start = placed(&world, rig).translation;
    for _ in 0..10 {
        frame(&mut world);
    }
    near(placed(&world, rig).translation - start, Vec3::new(0.0, 0.0, -4.0));
    near(placed(&world, hips).translation, Vec3::new(0.0, 2.0, 0.0));
}

/// A file of clips alone with its hips at its top: the hips are found as its root bone, and played
/// on a model whose rig has hips, Walk lands on them and its travel moves the rig as the walker's
/// does, the hips staying where they began. On the file's own model, whose root the hips are, the
/// clip poses that entity itself, which nothing takes the travel to: it does not creep forward.
#[test]
fn hips_at_the_top_of_a_file_of_clips_alone_move_the_model_they_land_on() {
    let mut world = hips_alone("alone");
    let (rig, hips) = rig(&mut world);
    played(&mut world, rig, "Walk", true);
    let start = placed(&world, rig).translation;
    for _ in 0..15 {
        frame(&mut world);
    }
    near(placed(&world, rig).translation - start, Vec3::new(0.0, 0.0, 3.0));
    near(placed(&world, hips).translation, Vec3::new(0.0, 1.0, 0.0));

    let own = world
        .bevy_world_mut()
        .spawn((
            Name::new("Hips"),
            Transform::from_xyz(0.0, 1.0, 0.0),
            Animator { apply_root_motion: true, ..Animator::default() },
        ))
        .id();
    played(&mut world, own, "Walk", true);
    for _ in 0..15 {
        frame(&mut world);
        near(placed(&world, own).translation, Vec3::new(0.0, 1.0, 0.0));
    }
}

/// A component that takes root motion, on the walker's rig's parent turned a quarter turn: Walk
/// moves the rig not at all, and is given to the parent, in the world - the hips' Z the parent's
/// X - added up until taken, none left after; the rig's own step still kept for code.
#[test]
fn a_claimed_walk_moves_nothing_and_is_given_to_the_entity_that_takes_it() {
    #[derive(bevy_ecs::component::Component)]
    struct Mover;

    let mut world = walker("claimed", RootParts { moves: true, turns: false, height: false });
    let mover = world.bevy_world_mut().register_component::<Mover>();
    world.claim_root_motion(mover.index() as u32).unwrap();
    world.claim_root_motion(mover.index() as u32).unwrap();
    let body = world
        .bevy_world_mut()
        .spawn((
            Mover,
            Transform::from_rotation(Quat::from_rotation_y(std::f32::consts::FRAC_PI_2)),
        ))
        .id();
    let (rig, _) = self::rig(&mut world);
    world.bevy_world_mut().entity_mut(rig).insert(ChildOf(body));
    played(&mut world, rig, "Walk", true);
    for _ in 0..15 {
        frame(&mut world);
    }

    near(placed(&world, rig).translation, Vec3::ZERO);
    let (moved, turned) = world.take_root_motion(body.to_bits()).unwrap();
    assert!(moved.x > 2.5 && moved.z.abs() < 1e-3, "given {moved}");
    assert!(turned.abs() < 1e-5);
    near(world.take_root_motion(body.to_bits()).unwrap().0, Vec3::ZERO);
    let (step, _) = world.root_motion(rig.to_bits()).unwrap().unwrap();
    near(step, Vec3::new(0.0, 0.0, 0.2));
    assert_eq!(
        world.take_root_motion(rig.to_bits()).unwrap(),
        (Vec3::ZERO, 0.0),
        "the rig takes nothing"
    );
}
