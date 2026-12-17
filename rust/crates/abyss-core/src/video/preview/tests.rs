use std::time::Duration;

use crate::video::player::{Drawn, PictureOf};
use crate::video::testing::{HEIGHT, Scratch, WIDTH, write};
use crate::world::{AbyssWorld, WorldSetup};

use super::*;

/// A world with sound, played silently.
fn world() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

/// Runs frames until `done`, or long enough that it never will.
fn until(world: &mut AbyssWorld, done: impl Fn(&mut AbyssWorld) -> bool) {
    let deadline = std::time::Instant::now() + Duration::from_secs(10);
    while std::time::Instant::now() < deadline && !done(world) {
        world.update_bevy().unwrap();
        std::thread::sleep(Duration::from_millis(5));
    }
    assert!(done(world), "it never happened");
}

fn status(world: &mut AbyssWorld) -> crate::world::VideoStatus {
    world.video_preview_status(7).unwrap()
}

/// Whether the world draws a picture of the preview in texture 7 this frame.
fn drawn(world: &mut AbyssWorld) -> bool {
    world
        .bevy_world()
        .resource::<Drawn>()
        .pictures
        .iter()
        .any(|picture| picture.of == PictureOf::Preview(7))
}

/// A video anywhere opened in a texture plays there from its first picture on, on the real clock,
/// drawn into a picture of its own size; is held where asked, goes where it is sought, and is over
/// at its end; and closed, plays there no more.
#[test]
fn a_preview_plays_is_held_sought_and_closed() {
    let scratch = Scratch::new("preview");
    let file = scratch.0.join("clip.mp4");
    write(&file);
    let mut world = world();

    let opened = world.video_preview_open(7, &file).unwrap();
    assert_eq!((opened.width, opened.height), (WIDTH, HEIGHT));
    assert!((opened.length - 2.0).abs() < 0.1, "{}", opened.length);
    until(&mut world, |world| status(world).state == 2 && status(world).time > 0.2);
    assert!(drawn(&mut world));
    assert_eq!((status(&mut world).width, status(&mut world).height), (WIDTH, HEIGHT));

    world.video_preview_control(7, PreviewControl::Pause).unwrap();
    assert_eq!(status(&mut world).state, 3);
    // Its sound, which its clock follows, is held at the next frame.
    for _ in 0..3 {
        world.update_bevy().unwrap();
        std::thread::sleep(Duration::from_millis(5));
    }
    let held = status(&mut world).time;
    for _ in 0..5 {
        world.update_bevy().unwrap();
        std::thread::sleep(Duration::from_millis(5));
    }
    assert!((status(&mut world).time - held).abs() < 1e-9, "held where it was");
    assert!(drawn(&mut world), "held, its picture is still drawn");

    world.video_preview_control(7, PreviewControl::Seek(1.6)).unwrap();
    assert_eq!(status(&mut world).state, 3, "sought, it stays held");
    assert!((status(&mut world).time - 1.6).abs() < 1e-9);
    world.video_preview_control(7, PreviewControl::Play).unwrap();
    until(&mut world, |world| status(world).state == 4);

    assert!(world.video_preview_close(7).unwrap());
    assert!(!world.video_preview_close(7).unwrap());
    assert_eq!(status(&mut world).state, 0);
    world.update_bevy().unwrap();
    assert!(!drawn(&mut world));
    assert!(world.video_preview_control(7, PreviewControl::Play).is_err());
}

/// A file that is no video is refused as it is opened, saying which.
#[test]
fn a_file_that_is_no_video_is_refused() {
    let scratch = Scratch::new("preview-noise");
    let file = scratch.0.join("noise.mp4");
    std::fs::write(&file, b"not a video at all").unwrap();
    let mut world = world();

    let Err(AbyssError::Video(why)) = world.video_preview_open(7, &file) else {
        panic!("noise was opened as a video");
    };
    assert!(why.starts_with("noise.mp4 cannot be played"), "{why}");
    assert_eq!(status(&mut world).state, 0);
}

/// A picture is drawn as large as its video, up to 1,920 pixels on its longest side, as it is shaped.
#[test]
fn a_picture_is_drawn_no_larger_than_the_longest_side() {
    assert_eq!(fitted(640, 360), (640, 360));
    assert_eq!(fitted(3840, 2160), (1920, 1080));
    assert_eq!(fitted(1080, 2400), (864, 1920));
}
