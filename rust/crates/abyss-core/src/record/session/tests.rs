//! A video of the Game view, or a built game's window, recorded frame by frame, Bevy's copies of
//! its picture handed in as a drawing world would hand them, out of order where it may.

// What the writing tests share, which run on Windows and macOS alone.
#![cfg_attr(
    not(any(windows, target_os = "macos")),
    allow(dead_code, unused_imports, reason = "videos are encoded on Windows and macOS alone")
)]

use std::path::PathBuf;
use std::time::{Duration, Instant};

use bevy_asset::Assets;
use bevy_ecs::prelude::*;
use bevy_ecs::system::RunSystemOnce;
use bevy_image::Image;
use bevy_render::gpu_readback::{Readback, ReadbackComplete};
use bevy_render::render_resource::{Extent3d, TextureDimension, TextureFormat};
use bevy_render::view::screenshot::{Screenshot, ScreenshotCaptured};
use bevy_time::TimeUpdateStrategy;
use bevy_window::{PrimaryWindow, Window};

use super::{
    Asked, Finished, Recordings, Request, Resample, State, ask_once, copied, keep, next_finished,
    slot, start, start_of, state, stop, take_finished,
};
use crate::error::AbyssError;
use crate::game::{GameMode, GamePlay};
use crate::record::Quality;
use crate::render::GameView;

fn folder(name: &str) -> PathBuf {
    let root = std::env::temp_dir().join(format!("abyss-recording-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    root
}

/// A world with a Game view `width` by `height` and what records it.
fn world_with_view(width: u32, height: u32) -> World {
    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    world.init_resource::<GameView>();
    let handle = world.resource_mut::<Assets<Image>>().add(crate::paint::view_image(width, height));
    crate::render::show_game_in(&mut world, handle, 1.0).expect("a scale of its own");
    world.init_resource::<Recordings>();
    world.add_observer(copied);
    world
}

fn request(path: PathBuf, steady: bool) -> Request {
    Request { path, fps: 30, quality: Quality::Medium, steady, sound: false }
}

/// A frame as the engine runs one: the last frame's ask taken away, then this one's made.
fn frame(world: &mut World) {
    world.run_system_once(ask_once).unwrap();
    world.flush();
    keep(world);
}

/// The asks made and not yet answered, by the picture each is for.
fn asks(world: &mut World) -> Vec<(Entity, u64)> {
    let mut asks: Vec<_> =
        world.query::<(Entity, &Asked)>().iter(world).map(|(at, ask)| (at, ask.index)).collect();
    asks.sort_by_key(|&(_, index)| index);
    asks
}

/// The color picture `index` is drawn in.
fn color(index: u64) -> [u8; 3] {
    let step = (index * 30).min(255) as u8;
    [step, 255 - step, 128]
}

/// Bevy's copy of a picture of a view `width` by `height` all in `color(index)`: its rows as long
/// as a copy's are, a multiple of 256 bytes.
fn copy_of(index: u64, width: u32, height: u32) -> Vec<u8> {
    let row = (width as usize * 4).next_multiple_of(256);
    let [r, g, b] = color(index);
    let mut bytes = vec![0; row * height as usize];
    for line in bytes.chunks_exact_mut(row) {
        for pixel in line[..width as usize * 4].as_chunks_mut::<4>().0 {
            *pixel = [r, g, b, 255];
        }
    }
    bytes
}

/// What [`take_finished`] says, once the thread has said it: what [`next_finished`] said of it
/// first, which left it to be taken.
fn finished(world: &World) -> Finished {
    let deadline = Instant::now() + Duration::from_secs(20);
    loop {
        if let Some(next) = next_finished(world) {
            assert_eq!(next_finished(world).as_ref(), Some(&next), "left to be taken");
            assert_eq!(take_finished(world).as_ref(), Some(&next), "the one taken next");
            assert_eq!(next_finished(world), None, "taken once");
            return next;
        }
        assert!(Instant::now() < deadline, "the video was never finished");
        std::thread::sleep(Duration::from_millis(10));
    }
}

/// At a steady rate a video is each frame the Game view draws, in order however Bevy's copies come
/// back, a pixel short of a side of an odd length: the game's clock stepped a picture's time a frame
/// while it records and moving as it did once it stops, each copy asked for once, one video at a
/// time, and its file written once the copies of its last pictures are in.
#[cfg(any(windows, target_os = "macos"))]
#[test]
fn a_steady_video_is_each_frame_of_the_game_view_in_order() {
    #[cfg(target_os = "macos")]
    use crate::record::tests::macos_encoders::{near, read_back};
    #[cfg(windows)]
    use crate::record::tests::windows_encoders::{near, read_back};

    let root = folder("steady");
    let path = root.join("clips").join("steady.mp4");
    let mut world = world_with_view(65, 47);
    let id = start(&mut world, request(path.clone(), true)).unwrap();

    let step = Duration::from_nanos(1_000_000_000 / 30);
    assert!(
        matches!(world.get_resource::<TimeUpdateStrategy>(), Some(TimeUpdateStrategy::ManualDuration(by)) if *by == step),
        "the game's clock stepped"
    );
    assert_eq!(state(&world).0, State::Recording);
    let again = start(&mut world, request(root.join("again.mp4"), true));
    assert!(matches!(again, Err(AbyssError::InvalidRecording(_))), "one at a time");

    for _ in 0..8 {
        frame(&mut world);
    }
    let asked = asks(&mut world);
    assert_eq!(
        asked.iter().map(|&(_, index)| index).collect::<Vec<_>>(),
        (0..8).collect::<Vec<_>>()
    );
    let asking = world.query_filtered::<Entity, With<Readback>>().iter(&world).count();
    assert_eq!(asking, 1, "each asks once, the last this frame");

    for &(entity, index) in asked.iter().rev() {
        world.trigger(ReadbackComplete { entity, data: copy_of(index, 65, 47) });
        world.flush();
    }
    let (now, seconds) = state(&world);
    assert_eq!(now, State::Recording);
    assert!((seconds - 8.0 / 30.0).abs() < 1e-9, "{seconds} s kept");

    stop(&mut world);
    assert!(matches!(
        world.get_resource::<TimeUpdateStrategy>(),
        Some(TimeUpdateStrategy::Automatic)
    ));
    assert_eq!(state(&world).0, State::Finishing);
    frame(&mut world);
    assert_eq!(state(&world).0, State::Idle);
    assert!(asks(&mut world).is_empty(), "no picture kept once stopped");

    let done = finished(&world);
    assert_eq!(done, Finished { id, path: path.clone(), pictures: 8, failed: None });
    let read = read_back(&path);
    assert_eq!(read.pictures.len(), 8);
    for (index, (_, top, bottom)) in read.pictures.iter().enumerate() {
        let want = color(index as u64);
        assert!(near(*top, want, 24) && near(*bottom, want, 24), "picture {index}: {top:?}");
    }
    let _ = std::fs::remove_dir_all(&root);
}

/// A world with no Game view on show, as a built game's has none, and a primary window `width` by
/// `height` pixels.
fn world_with_window(width: u32, height: u32) -> World {
    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    world.init_resource::<GameView>();
    let mut window = Window::default();
    window.resolution.set_physical_resolution(width, height);
    world.spawn((window, PrimaryWindow));
    world.init_resource::<Recordings>();
    world.add_observer(copied);
    world
}

/// Bevy's screenshot of a window `width` by `height` all in `color(index)`, blue first as most
/// platforms' windows hold their colors.
fn screenshot_of(index: u64, width: u32, height: u32) -> Image {
    let [r, g, b] = color(index);
    Image::new(
        Extent3d { width, height, depth_or_array_layers: 1 },
        TextureDimension::D2,
        [b, g, r, 255].repeat(width as usize * height as usize),
        TextureFormat::Bgra8UnormSrgb,
        bevy_asset::RenderAssetUsages::MAIN_WORLD,
    )
}

/// A built game, which has no Game view, records its window: a screenshot of it a picture, its
/// colors turned round from the window's order, and a screenshot of another size, the window
/// having changed since the video started, the picture before again. The editor, whose window is
/// its own, records the Game view or nothing.
#[cfg(any(windows, target_os = "macos"))]
#[test]
fn a_built_game_records_its_window() {
    #[cfg(target_os = "macos")]
    use crate::record::tests::macos_encoders::{near, read_back};
    #[cfg(windows)]
    use crate::record::tests::windows_encoders::{near, read_back};

    let root = folder("window");
    let path = root.join("window.mp4");
    let mut world = world_with_window(64, 48);
    let refused = start_of(&mut world, request(root.join("editor.mp4"), true), false);
    assert!(
        matches!(&refused, Err(AbyssError::InvalidRecording(why)) if why.contains("Game view")),
        "{refused:?}"
    );

    let id = start_of(&mut world, request(path.clone(), true), true).unwrap();
    for _ in 0..4 {
        frame(&mut world);
    }
    let asked = asks(&mut world);
    assert_eq!(asked.iter().map(|&(_, index)| index).collect::<Vec<_>>(), [0, 1, 2, 3]);
    let shots = world.query_filtered::<Entity, With<Screenshot>>().iter(&world).count();
    assert_eq!(shots, 4, "a screenshot a picture");
    assert_eq!(world.query_filtered::<Entity, With<Readback>>().iter(&world).count(), 0);

    for &(entity, index) in asked.iter().rev() {
        let image =
            if index == 2 { screenshot_of(index, 32, 24) } else { screenshot_of(index, 64, 48) };
        world.trigger(ScreenshotCaptured { entity, image });
        world.flush();
    }
    stop(&mut world);
    frame(&mut world);
    assert_eq!(state(&world).0, State::Idle);

    let done = finished(&world);
    assert_eq!(done, Finished { id, path: path.clone(), pictures: 4, failed: None });
    let read = read_back(&path);
    let wanted = [color(0), color(1), color(1), color(3)];
    assert_eq!(read.pictures.len(), 4);
    for (index, (_, top, bottom)) in read.pictures.iter().enumerate() {
        let want = wanted[index];
        assert!(near(*top, want, 24) && near(*bottom, want, 24), "picture {index}: {top:?}");
    }
    let _ = std::fs::remove_dir_all(&root);
}

/// Paused, a video waits: no picture asked for, its time standing still with the game's.
#[cfg(any(windows, target_os = "macos"))]
#[test]
fn a_paused_game_is_not_recorded() {
    let root = folder("paused");
    let mut world = world_with_view(64, 48);
    world.init_resource::<GamePlay>();
    crate::game::set_mode(&mut world, GameMode::Playing);
    start(&mut world, request(root.join("paused.mp4"), true)).unwrap();

    frame(&mut world);
    crate::game::set_mode(&mut world, GameMode::Paused);
    frame(&mut world);
    frame(&mut world);
    assert_eq!(asks(&mut world).len(), 1, "one picture before the pause, none during it");
    crate::game::set_mode(&mut world, GameMode::Playing);
    frame(&mut world);
    assert_eq!(asks(&mut world).iter().map(|&(_, index)| index).collect::<Vec<_>>(), [0, 1]);

    for (entity, index) in asks(&mut world) {
        world.trigger(ReadbackComplete { entity, data: copy_of(index, 64, 48) });
        world.flush();
    }
    stop(&mut world);
    frame(&mut world);
    assert_eq!(finished(&world).pictures, 2);
    let _ = std::fs::remove_dir_all(&root);
}

/// As it plays, the game's sound heard while it is paused is let go of with its pictures, so the
/// sound after a pause stays with the pictures it goes with: the game's track goes on making the
/// pause's silence, its sounds alone paused.
#[cfg(any(windows, target_os = "macos"))]
#[test]
fn as_it_plays_a_paused_games_sound_is_not_kept() {
    use crate::audio::AudioOutput;
    #[cfg(target_os = "macos")]
    use crate::record::tests::macos_encoders::read_back;
    #[cfg(windows)]
    use crate::record::tests::windows_encoders::read_back;

    let root = folder("paused-sound");
    let path = root.join("paused-sound.mp4");
    let mut world = world_with_view(64, 48);
    world.init_resource::<GamePlay>();
    crate::game::set_mode(&mut world, GameMode::Playing);
    // The mock output, made here a pass at a time as the platform's would make it.
    world.insert_non_send(AudioOutput::open(false).unwrap());
    let passes = |world: &mut World, count: usize| {
        let mut audio = world.non_send_mut::<AudioOutput>();
        (0..count).map(|_| audio.step()).sum::<usize>()
    };
    start(&mut world, Request { sound: true, ..request(path.clone(), false) }).unwrap();

    frame(&mut world);
    let mut kept = passes(&mut world, 200);
    frame(&mut world);
    crate::game::set_mode(&mut world, GameMode::Paused);
    let paused = passes(&mut world, 400);
    frame(&mut world);
    crate::game::set_mode(&mut world, GameMode::Playing);
    kept += passes(&mut world, 200);
    frame(&mut world);

    for (entity, index) in asks(&mut world) {
        world.trigger(ReadbackComplete { entity, data: copy_of(index, 64, 48) });
        world.flush();
    }
    stop(&mut world);
    frame(&mut world);
    assert_eq!(finished(&world).failed, None);
    let read = read_back(&path);
    assert!(
        read.frames.abs_diff(kept as u64) <= 2_048,
        "{} frames of sound, of {kept} played and {paused} paused",
        read.frames
    );
    let _ = std::fs::remove_dir_all(&root);
}

/// As it plays, a frame is the picture its time falls in: none where it falls in the last's, and
/// the pictures it skipped are the one before them again.
#[test]
fn as_it_plays_a_frame_is_the_picture_its_time_falls_in() {
    assert_eq!(slot(Duration::ZERO, 30, 0), Some((0, None)));
    assert_eq!(slot(Duration::from_millis(20), 30, 1), None, "within the first thirtieth");
    assert_eq!(slot(Duration::from_millis(40), 30, 1), Some((1, None)));
    assert_eq!(slot(Duration::from_millis(140), 30, 2), Some((4, Some((2, 4)))), "two skipped");
}

/// Sound at a rate the encoder does not take is brought to its rate a run at a time: as long as it
/// was, and a line still a line across the runs.
#[test]
fn sound_at_another_rate_is_brought_to_the_encoders() {
    let mut resample = Resample::new(96_000);
    let ramp: Vec<[f32; 2]> = (0..9_600).map(|at| [at as f32 / 9_600.0; 2]).collect();
    let mut out = Vec::new();
    for run in ramp.chunks(1_000) {
        out.extend(resample.run(run, 48_000));
    }
    assert!(out.len().abs_diff(4_800) <= 1, "{} frames", out.len());
    for pair in out.windows(2) {
        let step = pair[1][0] - pair[0][0];
        assert!((step - 2.0 / 9_600.0).abs() < 1e-5, "a step of {step}");
    }
}

/// What cannot be recorded is refused, saying why: with no Game view, and at a rate there is none
/// of.
#[test]
fn what_cannot_be_recorded_is_refused() {
    let root = folder("refused");
    let mut bare = World::new();
    let refused = start(&mut bare, request(root.join("a.mp4"), true));
    assert!(matches!(refused, Err(AbyssError::InvalidRecording(_))), "no Game view");

    let mut world = world_with_view(64, 48);
    let refused = start(&mut world, Request { fps: 0, ..request(root.join("b.mp4"), true) });
    assert!(matches!(refused, Err(AbyssError::InvalidRecording(_))), "no pictures a second");
    assert_eq!(state(&world).0, State::Idle);
}
