//! A clip file's frames shown by the sprite of the animator playing it: at the clip's time, its
//! image and its slice, as the file is read again, and as a controller's state plays it.

use core::time::Duration;
use std::path::PathBuf;

use bevy_animation::graph::{AnimationGraph, AnimationGraphHandle};
use bevy_asset::{Assets, Handle};
use bevy_ecs::entity::Entity;
use bevy_image::Image;
use bevy_sprite::Sprite;

use super::{Frame, frame_at};
use crate::animation::{Animator, ClipState};
use crate::asset::AssetState;
use crate::asset::index::{AssetIndex, FileId};
use crate::sprite::sheet::id_text;
use crate::world::{AbyssWorld, WorldSetup};

/// A frame of the game's clock: a tenth of a second.
const FRAME: Duration = Duration::from_millis(100);

const COIN: u64 = 0x0123_4567_89ab_cdef;
const SLIME: u64 = 0x0fed_cba9_8765_4321;

/// A clip at four samples a second: the coin slice of `sprites/sheet.png`, then its slime slice,
/// then the whole of `sprites/other.png`; three quarters of a second long, looping.
fn spin() -> String {
    serde_json::json!({
        "abyssClip": 1,
        "samples": 4,
        "loop": true,
        "frames": [
            { "time": 0, "image": "sprites/sheet.png", "slice": id_text(COIN) },
            { "time": 0.25, "image": "sprites/sheet.png", "slice": id_text(SLIME) },
            { "time": 0.5, "image": "sprites/other.png" },
        ],
    })
    .to_string()
}

/// A project of two images and the clip, the first image cut into two slices, its clock moving a
/// tenth of a second a frame.
fn project(name: &str) -> (AbyssWorld, PathBuf) {
    let root = std::env::temp_dir().join(format!("abyss-frames-{name}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("sprites")).unwrap();
    let checker = include_bytes!("../../../../../../assets/textures/checker.png");
    std::fs::write(root.join("sprites/sheet.png"), checker).unwrap();
    std::fs::write(root.join("sprites/other.png"), checker).unwrap();
    std::fs::write(root.join("sprites/spin.anim"), spin()).unwrap();

    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    let slices = serde_json::json!({
        "size": [64, 64],
        "slices": [
            { "id": id_text(COIN), "name": "coin", "rect": [0, 0, 32, 32] },
            { "id": id_text(SLIME), "name": "slime", "rect": [32, 32, 32, 32] },
        ],
    })
    .to_string();
    world.use_sprite_sheet("sprites/sheet.png", Some(&slices)).unwrap();
    (world, root)
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

/// What a sprite shows: its image's id, and the slice its atlas is on.
fn shown(world: &AbyssWorld, entity: Entity) -> (Option<u64>, Option<usize>) {
    let sprite = world.bevy_world().get::<Sprite>(entity);
    (
        world.sprite_image(entity.to_bits()),
        sprite.and_then(|sprite| sprite.texture_atlas.as_ref()).map(|atlas| atlas.index),
    )
}

#[test]
fn the_frame_shown_at_a_time_is_the_last_it_has_reached() {
    let at = |time: f32| Frame {
        time,
        image: Handle::<Image>::default(),
        path: format!("{time}"),
        slice: None,
    };
    let frames = [at(0.25), at(0.5), at(1.0)];
    let path = |time: f32| frame_at(&frames, time).map(|frame| frame.path.clone());
    assert_eq!(path(0.0).as_deref(), Some("0.25"), "the first, before it");
    assert_eq!(path(0.25).as_deref(), Some("0.25"));
    assert_eq!(path(0.49).as_deref(), Some("0.25"));
    assert_eq!(path(0.5).as_deref(), Some("0.5"));
    assert_eq!(path(9.0).as_deref(), Some("1"), "the last, past it");
    assert!(frame_at(&[], 0.0).is_none());
}

/// Played on an animator with no sprite, a clip file gives it one, and shows each frame at the
/// clip's time - the slice of the first image, its other slice, the whole of another image - round
/// and round as the file says.
#[test]
fn a_clip_files_frames_are_shown_by_its_animators_sprite_as_it_plays() {
    let (mut world, root) = project("plays");
    let animator = world.bevy_world_mut().spawn(Animator::default()).id();
    let clip = world.load_clip("sprites/spin.anim").unwrap();
    assert_eq!(world.asset_state(clip).unwrap(), AssetState::Loaded, "read at once");
    let sheet = world.load_image("sprites/sheet.png").unwrap();
    let other = world.load_image("sprites/other.png").unwrap();

    world.play_clip(animator.to_bits(), clip, 0.0, None).unwrap();
    let mut seen = [false; 3];
    let mut looped = false;
    let mut before = 0.0;
    for _ in 0..12 {
        frame(&mut world);
        let states: Vec<ClipState> = world.animator_state(animator.to_bits()).unwrap();
        let time = states[0].time;
        assert!((states[0].duration - 0.75).abs() < 1e-5, "{}", states[0].duration);
        assert!(states[0].flags & ClipState::LOOPS != 0, "it loops as its file says");
        looped |= time < before;
        before = time;

        let expected = match time {
            t if t < 0.25 => (Some(sheet), Some(0)),
            t if t < 0.5 => (Some(sheet), Some(1)),
            _ => (Some(other), None),
        };
        let index = if time < 0.25 {
            0
        } else if time < 0.5 {
            1
        } else {
            2
        };
        seen[index] = true;
        assert_eq!(shown(&world, animator), expected, "at {time}s");
    }
    assert_eq!(seen, [true; 3], "every frame");
    assert!(looped, "round and round");

    // Another image given by a game's code is put back to the clip's frame while it plays.
    let shown_now = shown(&world, animator);
    world.set_sprite_image(animator.to_bits(), other).unwrap();
    frame(&mut world);
    let time = world.animator_state(animator.to_bits()).unwrap()[0].time;
    if time < 0.5 && shown_now.0 == Some(sheet) {
        assert_eq!(shown(&world, animator).0, Some(sheet), "the clip's frame again at {time}s");
    }
    world.set_sprite_image(animator.to_bits(), sheet).unwrap();
    frame(&mut world);
    let time = world.animator_state(animator.to_bits()).unwrap()[0].time;
    if time >= 0.5 {
        assert_eq!(shown(&world, animator).0, Some(other), "the clip's frame again at {time}s");
    }

    // Stopped, it shows the frame it was on.
    let last = shown(&world, animator);
    world.stop_clips(animator.to_bits()).unwrap();
    frame(&mut world);
    assert_eq!(shown(&world, animator), last);
    let _ = std::fs::remove_dir_all(&root);
}

/// Saved again, a clip file is read into the same id, and what plays it shows its frames as they
/// are now; one that cannot be read is refused and the one read before kept.
#[test]
fn a_clip_file_read_again_shows_its_frames_as_they_are_now() {
    let (mut world, root) = project("again");
    let animator = world.bevy_world_mut().spawn(Animator::default()).id();
    let clip = world.load_clip("sprites/spin.anim").unwrap();
    let sheet = world.load_image("sprites/sheet.png").unwrap();
    let other = world.load_image("sprites/other.png").unwrap();
    world.release_asset(other).unwrap();
    world.play_clip(animator.to_bits(), clip, 0.0, Some(true)).unwrap();
    frame(&mut world);
    assert_eq!(shown(&world, animator), (Some(sheet), Some(0)));
    assert_ne!(world.asset_state(other).unwrap(), AssetState::Unloaded, "the clip holds it");

    let slime = serde_json::json!({
        "abyssClip": 1,
        "samples": 4,
        "frames": [ { "time": 0, "image": "sprites/sheet.png", "slice": id_text(SLIME) } ],
    });
    std::fs::write(root.join("sprites/spin.anim"), slime.to_string()).unwrap();
    world.reload_clip_file("sprites/spin.anim").unwrap();
    assert_eq!(world.load_clip("sprites/spin.anim").unwrap(), clip, "the same id");
    frame(&mut world);
    assert_eq!(shown(&world, animator), (Some(sheet), Some(1)), "its one frame now");
    frame(&mut world);
    assert_eq!(world.asset_state(other).unwrap(), AssetState::Unloaded, "what it showed let go of");
    let states = world.animator_state(animator.to_bits()).unwrap();
    assert!((states[0].duration - 0.25).abs() < 1e-5, "a sample long: {}", states[0].duration);

    std::fs::write(root.join("sprites/spin.anim"), "not json").unwrap();
    assert!(world.reload_clip_file("sprites/spin.anim").is_err());
    frame(&mut world);
    assert_eq!(shown(&world, animator), (Some(sheet), Some(1)), "kept");

    assert!(world.reload_clip_file("models/door.gltf").is_err(), "not a clip file");
    assert!(world.reload_clip_file("../spin.anim").is_err(), "outside the assets");
    world.reload_clip_file("sprites/never.anim").expect("nothing loaded of it is nothing to do");
    let _ = std::fs::remove_dir_all(&root);
}

/// While one clip file fades into another, the one drawn most shows its frame: the first at the
/// start of the fade, the second once it is most of what is drawn.
#[test]
fn while_clips_fade_the_one_drawn_most_shows_its_frame() {
    let (mut world, root) = project("fades");
    let other = serde_json::json!({
        "abyssClip": 1,
        "loop": true,
        "frames": [ { "time": 0, "image": "sprites/other.png" } ],
    });
    std::fs::write(root.join("sprites/other.anim"), other.to_string()).unwrap();
    let animator = world.bevy_world_mut().spawn(Animator::default()).id();
    let spin = world.load_clip("sprites/spin.anim").unwrap();
    let fade = world.load_clip("sprites/other.anim").unwrap();
    let (sheet, whole) = (
        world.load_image("sprites/sheet.png").unwrap(),
        world.load_image("sprites/other.png").unwrap(),
    );

    world.play_clip(animator.to_bits(), spin, 0.0, Some(true)).unwrap();
    frame(&mut world);
    world.play_clip(animator.to_bits(), fade, 2.0, None).unwrap();
    frame(&mut world);
    let weights = world.animator_state(animator.to_bits()).unwrap();
    assert_eq!(weights.len(), 2, "both drawn");
    let spin_time = weights.iter().find(|clip| clip.clip == spin).unwrap().time;
    if spin_time < 0.5 {
        assert_eq!(shown(&world, animator).0, Some(sheet), "the first, drawn most at first");
    }
    for _ in 0..15 {
        frame(&mut world);
    }
    assert_eq!(shown(&world, animator).0, Some(whole), "the second, drawn most by the end");
    let _ = std::fs::remove_dir_all(&root);
}

/// A clip file that is not there fails, and the images a clip file shows are let go of with it.
#[test]
fn a_clip_file_not_there_fails_and_its_images_go_with_it() {
    let (mut world, root) = project("goes");
    let missing = world.load_clip("sprites/missing.anim").unwrap();
    assert_eq!(world.asset_state(missing).unwrap(), AssetState::Failed);

    let clip = world.load_clip("sprites/spin.anim").unwrap();
    let other = world.load_image("sprites/other.png").unwrap();
    world.release_asset(other).unwrap();
    frame(&mut world);
    assert_ne!(world.asset_state(other).unwrap(), AssetState::Unloaded, "the clip holds it");

    world.release_asset(clip).unwrap();
    for _ in 0..4 {
        frame(&mut world);
    }
    assert_eq!(world.asset_state(clip).unwrap(), AssetState::Unloaded);
    assert_eq!(world.asset_state(other).unwrap(), AssetState::Unloaded, "let go of with the clip");
    assert!(
        world.bevy_world().resource::<super::ClipFrames>().0.is_empty(),
        "its frames forgotten"
    );
    let _ = std::fs::remove_dir_all(&root);
}

/// A built game reads a clip file out of its pack, as the editor packed it: no file in the folder.
#[test]
fn a_clip_file_is_read_out_of_a_pack() {
    use crate::pack::{EntryKind, PackWriter};

    let (mut world, root) = project("packed");
    let file = crate::animation::clip_file::ClipFile::parse("sprites/spin.anim", &spin()).unwrap();
    let bytes = crate::animation::clip_file::pack(&file, &AssetIndex::default());
    std::fs::remove_file(root.join("sprites/spin.anim")).unwrap();
    let pack = root.join("game.abypack");
    let mut writer = PackWriter::create(&pack, crate::pack::Codec::Lz4).unwrap();
    writer
        .add(FileId([4; 16]), 0, EntryKind::AnimationClip, "sprites/spin.anim", &bytes, &[])
        .unwrap();
    writer.finish().unwrap();
    world.mount_pack(&pack).unwrap();

    let animator = world.bevy_world_mut().spawn(Animator::default()).id();
    let clip = world.load_clip("sprites/spin.anim").unwrap();
    assert_eq!(world.asset_state(clip).unwrap(), AssetState::Loaded);
    let sheet = world.load_image("sprites/sheet.png").unwrap();
    world.play_clip(animator.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);
    assert_eq!(shown(&world, animator), (Some(sheet), Some(0)));
    assert_eq!(world.pack_clip_file("sprites/spin.anim").unwrap(), bytes, "packed as it was");
    assert!(world.pack_clip_file("sprites/sheet.png").is_err(), "not a clip file");
    let _ = std::fs::remove_dir_all(&root);
}

/// A controller's state names a clip file by its path and identity, and the animator naming the
/// controller shows its frames as the game plays.
#[test]
fn a_controllers_state_plays_a_clip_file_on_its_sprite() {
    let (mut world, root) = project("controlled");
    let (spin, controller) = (FileId([4; 16]), FileId([5; 16]));
    std::fs::rename(root.join("sprites/spin.anim"), root.join("sprites/moved.anim")).unwrap();
    let text = serde_json::json!({
        "abyssController": 1,
        "layers": [ { "name": "Base", "states": [
            { "name": "Spin", "clip": "sprites/spin.anim", "model": spin.text() }
        ] } ],
    });
    std::fs::write(root.join("sprites/spin.controller"), text.to_string()).unwrap();
    let mut index = AssetIndex::default();
    index.insert(spin, "sprites/moved.anim");
    index.insert(controller, "sprites/spin.controller");
    world.use_asset_index(index);

    let named =
        Animator { speed: 1.0, controller: [u64::from_le_bytes([5; 8]); 2], ..Animator::default() };
    let animator = world.bevy_world_mut().spawn(named).id();
    let sheet = world.load_image("sprites/sheet.png").unwrap();
    let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);
    while std::time::Instant::now() < deadline && shown(&world, animator).0 != Some(sheet) {
        frame(&mut world);
    }
    assert_eq!(shown(&world, animator).0, Some(sheet), "found where it has moved, and played");
    let _ = std::fs::remove_dir_all(&root);
}

/// A clip file in a package is read at once by its path in the package, as one of the game's is;
/// one in a package the world has not fails as a file that is not there does.
#[test]
fn a_clip_file_in_a_package_is_read_by_its_path_in_it() {
    let (mut world, root) = project("package");
    let package = root.join("packages").join("acme.demo");
    std::fs::create_dir_all(package.join("assets").join("sprites")).unwrap();
    std::fs::write(package.join("assets").join("sprites").join("spin.anim"), spin()).unwrap();

    world.put_package("acme.demo", &package).unwrap();
    let missing = world.load_clip("acme.other://sprites/spin.anim").unwrap();
    assert_eq!(world.asset_state(missing).unwrap(), AssetState::Failed, "no package of that id");
    let clip = world.load_clip("acme.demo://sprites/spin.anim").unwrap();
    assert_eq!(world.asset_state(clip).unwrap(), AssetState::Loaded, "read at once");
    assert_eq!(world.asset_path(clip).unwrap(), "acme.demo://sprites/spin.anim");
    let own = world.load_clip("sprites/spin.anim").unwrap();
    assert_ne!(own, clip, "the game's own");
    let _ = std::fs::remove_dir_all(&root);
}

/// Plays `clip` on `animator` for four frames, and says that it moved on through them and shows the
/// frame it has reached: the slime slice of the sheet, three or four tenths of a second in.
fn plays_through(world: &mut AbyssWorld, animator: Entity, clip: u64, why: &str) {
    let sheet = world.load_image("sprites/sheet.png").unwrap();
    world.play_clip(animator.to_bits(), clip, 0.0, None).unwrap();
    for _ in 0..4 {
        frame(world);
    }
    let time = world.animator_state(animator.to_bits()).unwrap()[0].time;
    assert!((0.25..0.5).contains(&time), "{why}: moved on to {time}s");
    assert_eq!(shown(world, animator), (Some(sheet), Some(1)), "{why}: its frame at {time}s");
}

/// An animator Stop brings back, despawned as the game played, plays its clips and shows their
/// frames: given a graph of its own as it came back, and then the one it had over Bevy's handle to
/// it, it plays them on the graph Bevy plays - whatever order the two arrived in, and whatever the
/// game played on it before, which that graph still holds.
#[test]
fn an_animator_brought_back_by_stop_shows_its_frames() {
    let (mut world, root) = project("brought-back");
    let still = serde_json::json!({
        "abyssClip": 1,
        "samples": 4,
        "frames": [ { "time": 0, "image": "sprites/other.png" } ],
    });
    std::fs::write(root.join("sprites/still.anim"), still.to_string()).unwrap();
    let animator = world.bevy_world_mut().spawn(Animator::default()).id();
    let clip = world.load_clip("sprites/spin.anim").unwrap();
    let before = world.load_clip("sprites/still.anim").unwrap();
    frame(&mut world);
    let mut snapshot = world.snapshot(&[]).unwrap();

    world.play_clip(animator.to_bits(), before, 0.0, None).unwrap();
    frame(&mut world);
    plays_through(&mut world, animator, clip, "as the game played");
    world.bevy_world_mut().despawn(animator);
    let restored = world.restore(&mut snapshot).unwrap();
    let back = restored.respawned.iter().find(|(was, _)| *was == animator).map(|&(_, now)| now);
    let back = back.expect("brought back");
    frame(&mut world);

    plays_through(&mut world, back, clip, "brought back");
    let _ = std::fs::remove_dir_all(&root);
}

/// An animator whose Bevy graph is another plays its clips on that one from then on.
#[test]
fn an_animator_given_another_graph_plays_on_it() {
    let (mut world, root) = project("other-graph");
    let animator = world.bevy_world_mut().spawn(Animator::default()).id();
    let clip = world.load_clip("sprites/spin.anim").unwrap();
    plays_through(&mut world, animator, clip, "on its own graph");

    let bevy = world.bevy_world_mut();
    let graph = bevy.resource_mut::<Assets<AnimationGraph>>().add(AnimationGraph::new());
    bevy.entity_mut(animator).insert(AnimationGraphHandle(graph));
    world.stop_clips(animator.to_bits()).unwrap();
    frame(&mut world);

    plays_through(&mut world, animator, clip, "on the graph it was given");
    let _ = std::fs::remove_dir_all(&root);
}
