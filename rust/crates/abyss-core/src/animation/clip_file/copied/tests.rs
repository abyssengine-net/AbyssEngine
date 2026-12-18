//! A model's clip copied into a clip file: its channels' keys as they are, a cubic rotation
//! sampled, a shape's weights by its name, its root motion; fewer keys within the tolerance; the
//! file read back as it was written; and the copy playing as the model's clip does.

use core::time::Duration;
use std::path::{Path, PathBuf};

use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::name::Name;
use bevy_math::Quat;
use bevy_transform::components::Transform;

use super::{RESAMPLED, Tolerance, degrees_apart, of_model};
use crate::animation::Animator;
use crate::animation::clip_file::ClipFile;
use crate::asset::AssetState;
use crate::import::ImportSettings;
use crate::model::animation::{AnimationImport, Interpolation, KeyEase, Property, RootParts};
use crate::world::{AbyssWorld, WorldSetup};

/// A frame of the clocks: a tenth of a second.
const FRAME: Duration = Duration::from_millis(100);

fn sample(file: &str) -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR"))
        .join("../../../dotnet/samples/Abyss.Orbit/assets/models")
        .join(file)
}

/// The sample model `file` imported as `clips` say into a project of its own: the project's
/// folder, and the model's import.
fn imported(test: &str, file: &str, clips: &AnimationImport) -> (PathBuf, PathBuf) {
    let root = std::env::temp_dir().join(format!("abyss-copied-{test}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    let source = root.join("assets/models").join(Path::new(file).file_name().unwrap());
    std::fs::create_dir_all(source.parent().unwrap()).unwrap();
    std::fs::create_dir_all(root.join("assets/anims")).unwrap();
    std::fs::copy(sample(file), &source).unwrap();
    let artifact = root.join("cache/models/xx/model.abymesh");
    crate::model::import(&source, &ImportSettings::default(), clips, &artifact).unwrap();
    (root, artifact)
}

/// The model's clips as its import cached them.
fn cached(artifact: &Path) -> crate::model::animation::AnimationFile {
    let path = crate::model::animation::animation_of(artifact);
    crate::model::animation::read_bytes("clips", &std::fs::read(path).unwrap()).unwrap()
}

/// Every channel of a clip whose keys are straight or held is copied key for key, in order, at
/// its times: a position's three axes and a rotation's quaternion; nothing is left out with no
/// tolerance; and the copy lasts as long as the clip.
#[test]
fn a_clip_s_keys_are_copied_as_they_are() {
    let (_, artifact) = imported("keys", "fox/fox.glb", &AnimationImport::default());
    let file = cached(&artifact);
    for clip in &file.clips {
        let copy = of_model(&artifact, &clip.name, Tolerance::NONE).unwrap();
        assert!((copy.duration() - clip.duration).abs() < 1e-5, "{}", clip.name);
        for channel in &clip.channels {
            assert_eq!(channel.interpolation, Interpolation::Linear);
            match channel.property {
                Property::Rotation => {
                    let track = copy
                        .orientations
                        .iter()
                        .find(|track| track.path == channel.target)
                        .unwrap();
                    assert_eq!(track.keys.len(), channel.times.len());
                    for (at, key) in track.keys.iter().enumerate() {
                        let said = Quat::from_slice(&channel.values[at * 4..at * 4 + 4]);
                        assert_eq!(key.time, channel.times[at]);
                        assert_eq!(key.ease, KeyEase::Linear);
                        assert!(degrees_apart(key.rotation, said) < 1e-3);
                    }
                }
                Property::Translation => {
                    for (axis, field) in ["x", "y", "z"].into_iter().enumerate() {
                        let field = format!("Transform.translation.{field}");
                        let curve = copy
                            .curves
                            .iter()
                            .find(|curve| curve.path == channel.target && curve.field == field)
                            .unwrap();
                        let values: Vec<f32> = curve.keys.iter().map(|key| key.value).collect();
                        let said: Vec<f32> =
                            channel.values.chunks(3).map(|value| value[axis]).collect();
                        assert_eq!(values, said, "{field}");
                    }
                }
                property => panic!("the fox has no {property:?}"),
            }
        }
    }
}

/// Fewer keys stray no further from every key's copy than the tolerance anywhere along the clip,
/// and motion that holds still for a while keeps far fewer keys.
#[test]
fn fewer_keys_stay_within_the_tolerance() {
    let (_, artifact) = imported("fewer", "fox/fox.glb", &AnimationImport::default());
    let tolerance = Tolerance::COPY;
    let mut every = 0;
    let mut fewer = 0;
    for clip in &cached(&artifact).clips {
        let whole = of_model(&artifact, &clip.name, Tolerance::NONE).unwrap();
        let copy = of_model(&artifact, &clip.name, tolerance).unwrap();
        assert!((copy.duration() - clip.duration).abs() < 1e-5);
        let steps = (clip.duration * 240.0) as usize;
        for (curve, all) in copy.curves.iter().zip(&whole.curves) {
            assert_eq!((&curve.path, &curve.field), (&all.path, &all.field));
            every += all.keys.len();
            fewer += curve.keys.len();
            for step in 0..=steps {
                let time = clip.duration * step as f32 / steps as f32;
                let off = (curve.sample(time) - all.sample(time)).abs();
                assert!(
                    off <= tolerance.length * 1.25,
                    "{} {} at {time}: {off}",
                    clip.name,
                    curve.field
                );
            }
        }
        for (track, all) in copy.orientations.iter().zip(&whole.orientations) {
            assert_eq!(track.path, all.path);
            every += all.keys.len();
            fewer += track.keys.len();
            assert_eq!(
                track.keys.first().map(|key| key.time),
                all.keys.first().map(|key| key.time)
            );
            assert_eq!(track.keys.last().map(|key| key.time), all.keys.last().map(|key| key.time));
            for step in 0..=steps {
                let time = clip.duration * step as f32 / steps as f32;
                let off = degrees_apart(track.sample(time), all.sample(time));
                assert!(
                    off <= tolerance.degrees * 1.25,
                    "{} {:?} at {time}: {off}",
                    clip.name,
                    track.path
                );
            }
        }
    }
    assert!(fewer * 3 < every * 2, "{fewer} of {every} keys kept");
}

/// A copy written and read back is the copy: its curves, orientations, events, markers and root
/// motion, each number as it was.
#[test]
fn a_copy_reads_back_as_it_was_written() {
    let walk = AnimationImport {
        root_motion: [("Walk".to_owned(), RootParts { moves: true, turns: true, height: false })]
            .into_iter()
            .collect(),
        ..AnimationImport::default()
    };
    let (_, artifact) = imported("read", "fox/fox.glb", &walk);
    let copy = of_model(&artifact, "Walk", Tolerance::COPY).unwrap();
    let root = copy.root.as_ref().expect("the walk's root motion");
    assert_eq!(root.times.first(), Some(&0.0));
    assert!((root.times.last().unwrap() - copy.duration()).abs() < 1e-5, "to its end");
    assert!(root.moves.len() == root.times.len() && root.turns.len() == root.times.len());

    let text = copy.to_json();
    assert_eq!(ClipFile::parse("anims/walk.anim", &text).unwrap(), copy);
    assert!(!text.contains("0000000"), "numbers in their fewest digits");

    let error = of_model(&artifact, "Gallop", Tolerance::COPY).unwrap_err().to_string();
    assert!(error.contains("no clip `Gallop`"), "{error}");
}

/// A channel of blend shapes' weights is a curve of each shape by its name, on the node its
/// channel moves, its weights as the clip's.
#[test]
fn a_shape_s_weights_are_a_curve_of_its_name() {
    let (_, artifact) =
        imported("shapes", "morph-cube/morph-cube.glb", &AnimationImport::default());
    let file = cached(&artifact);
    let clip = &file.clips[0];
    let channel = &clip.channels[0];
    assert_eq!(channel.property, Property::Weights);
    let described = crate::model::scene::Description::from_json(
        &std::fs::read_to_string(crate::model::scene::description_of(&artifact)).unwrap(),
    )
    .unwrap();
    let names: Vec<String> =
        described.meshes[0].shapes.iter().map(|shape| shape.name.clone()).collect();
    assert_eq!(names.len(), 2);

    let copy = of_model(&artifact, &clip.name, Tolerance::NONE).unwrap();
    assert_eq!(
        copy.curves.iter().map(|curve| curve.field.clone()).collect::<Vec<_>>(),
        names.iter().map(|name| format!("BlendShapes.{name}")).collect::<Vec<_>>()
    );
    for (shape, curve) in copy.curves.iter().enumerate() {
        assert_eq!(curve.path, channel.target);
        let said: Vec<f32> = channel.values.chunks(2).map(|key| key[shape]).collect();
        assert_eq!(curve.keys.iter().map(|key| key.value).collect::<Vec<_>>(), said);
    }
}

/// The door, an animator over its frame and its hinge, as its prefab makes it.
fn door(world: &mut AbyssWorld) -> (Entity, Entity) {
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn((Name::new("Door"), Transform::default(), Animator::default())).id();
    bevy.spawn((Name::new("Frame"), Transform::default(), ChildOf(root)));
    let hinge =
        bevy.spawn((Name::new("Hinge"), Transform::from_xyz(-0.5, 0.0, 0.0), ChildOf(root))).id();
    bevy.spawn((Name::new("Panel"), Transform::default(), ChildOf(hinge)));
    (root, hinge)
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

fn loaded(world: &mut AbyssWorld, path: &str) -> u64 {
    let id = world.load_clip(path).unwrap();
    let deadline = std::time::Instant::now() + Duration::from_secs(10);
    while world.asset_state(id).unwrap() != AssetState::Loaded {
        assert!(std::time::Instant::now() < deadline, "{path} never loaded");
        frame(world);
    }
    id
}

/// The door's Open, a cubic rotation, and Close, straight, each copied and played on one door as
/// the model's clip plays on another, turn the two hinges alike every frame.
#[test]
fn a_copy_plays_as_the_model_s_clip() {
    let (root, artifact) = imported("plays", "door.gltf", &AnimationImport::default());
    for name in ["Open", "Close"] {
        let copy = of_model(&artifact, name, Tolerance::COPY).unwrap();
        if name == "Open" {
            let keys = copy.orientations[0].keys.len();
            assert!(
                keys > 2 && (keys as f32) < copy.duration() * RESAMPLED,
                "sampled, then fewer: {keys}"
            );
        }
        std::fs::write(root.join(format!("assets/anims/{name}.anim")), copy.to_json()).unwrap();
    }

    let mut world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    world.use_imported_model("models/door.gltf", &artifact).unwrap();
    let (model, model_hinge) = door(&mut world);
    let (copied, copied_hinge) = door(&mut world);
    for name in ["Open", "Close"] {
        let original = loaded(&mut world, &format!("models/door.gltf#{name}"));
        let copy = loaded(&mut world, &format!("anims/{name}.anim"));
        world.play_clip(model.to_bits(), original, 0.0, Some(false)).unwrap();
        world.play_clip(copied.to_bits(), copy, 0.0, Some(false)).unwrap();
        let mut turned = 0.0_f32;
        for _ in 0..14 {
            frame(&mut world);
            let bevy = world.bevy_world();
            let (a, b) = (
                bevy.get::<Transform>(model_hinge).unwrap().rotation,
                bevy.get::<Transform>(copied_hinge).unwrap().rotation,
            );
            assert!(degrees_apart(a, b) < 0.1, "{name}: {a:?} and {b:?}");
            turned = turned.max(degrees_apart(a, Quat::IDENTITY));
        }
        assert!(turned > 45.0, "{name} turns the hinge: {turned}");
    }
}
