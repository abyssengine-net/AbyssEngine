//! A video written by Windows' own encoder, fed as a game plays it: pictures in order, its sound
//! into rings, a seek, and a loop.

use std::path::Path;
use std::time::{Duration, Instant};

use super::*;
use crate::video::mp4;
use crate::video::testing::{BLUE, FPS, RATE, Scratch, average, loudness, near, write};

/// How long a test waits for the thread before it fails.
const PATIENCE: Duration = Duration::from_secs(10);

fn channels_of(path: &Path) -> Vec<u16> {
    let info = mp4::read(&mut std::fs::File::open(path).unwrap()).unwrap();
    info.tracks
        .iter()
        .filter(|track| track.kind == mp4::TrackKind::Audio)
        .map(|track| track.channels)
        .collect()
}

/// A ring for each of `count` stereo tracks, half a second long, and their reading ends.
fn rings(count: usize) -> (Vec<Option<Ring>>, Vec<rtrb::Consumer<f32>>) {
    (0..count)
        .map(|_| {
            let (producer, consumer) = rtrb::RingBuffer::new(RATE as usize);
            (Some(producer), consumer)
        })
        .unzip()
}

/// Everything the thread hands over until `until` says to stop, the rings read as they fill: the
/// pictures, what it told, and each ring's samples.
fn gather(
    feed: &Feed,
    readers: &mut [rtrb::Consumer<f32>],
    mut until: impl FnMut(&[Decoded], &[Told]) -> bool,
) -> (Vec<Decoded>, Vec<Told>, Vec<Vec<f32>>) {
    let started = Instant::now();
    let (mut pictures, mut told) = (Vec::new(), Vec::new());
    let mut heard = vec![Vec::new(); readers.len()];
    while !until(&pictures, &told) {
        assert!(
            started.elapsed() < PATIENCE,
            "it never came: {told:?}, {} pictures",
            pictures.len()
        );
        let mut moved = false;
        while let Ok(decoded) = feed.next_picture() {
            pictures.push(decoded);
            moved = true;
        }
        while let Some(said) = feed.next_told() {
            assert!(!matches!(said, Told::Failed(_)), "{said:?}");
            told.push(said);
            moved = true;
        }
        for (reader, heard) in readers.iter_mut().zip(&mut heard) {
            let ready = reader.slots();
            if let Ok(chunk) = reader.read_chunk(ready) {
                heard.extend(chunk);
                moved |= ready > 0;
            }
        }
        if !moved {
            std::thread::sleep(Duration::from_millis(1));
        }
    }
    (pictures, told, heard)
}

fn ended(told: &[Told]) -> bool {
    told.iter().any(|said| matches!(said, Told::Ended { .. }))
}

#[test]
fn every_picture_comes_in_order_and_then_the_end() {
    let scratch = Scratch::new("feed-order");
    let path = scratch.0.join("order.mp4");
    write(&path);

    let feed = Feed::start(
        VideoSource::File(path.clone()),
        channels_of(&path),
        vec![None, None],
        None,
        false,
    );
    let (pictures, told, _) = gather(&feed, &mut [], |_, told| ended(told));
    assert!(matches!(
        &told[0],
        Told::Opened { tracks } if tracks.len() == 2 && tracks.iter().all(Option::is_some)
    ));
    assert!(matches!(told.last(), Some(Told::Ended { seek: 0, lap: 0 })));
    assert_eq!(pictures.len(), (FPS * 2) as usize);
    assert!(pictures.iter().all(|decoded| decoded.seek == 0 && decoded.lap == 0));
    assert!(pictures.windows(2).all(|pair| pair[1].picture.time > pair[0].picture.time));
}

#[test]
fn each_heard_sound_track_reaches_its_ring() {
    let scratch = Scratch::new("feed-sound");
    let path = scratch.0.join("sound.mp4");
    write(&path);

    let (rings, mut readers) = rings(2);
    let feed = Feed::start(VideoSource::File(path.clone()), channels_of(&path), rings, None, false);
    let (_, _, heard) = gather(&feed, &mut readers, |_, told| ended(told));
    for samples in &heard {
        let seconds = samples.len() as f64 / 2.0 / f64::from(RATE);
        assert!((seconds - 2.0).abs() < 0.1, "{seconds} s");
    }
    let middle = |samples: &[f32]| loudness(&samples[samples.len() / 4..samples.len() * 3 / 4]);
    assert!((middle(&heard[0]) - 0.5 / 2f64.sqrt()).abs() < 0.05);
    assert!(middle(&heard[1]) < 0.01);
}

#[test]
fn a_seek_shows_the_picture_there_and_is_heard_from_there() {
    let scratch = Scratch::new("feed-seek");
    let path = scratch.0.join("seek.mp4");
    write(&path);

    let (rings_before, mut readers) = rings(1);
    let feed =
        Feed::start(VideoSource::File(path.clone()), channels_of(&path), rings_before, None, false);
    gather(&feed, &mut readers, |_, told| {
        told.iter().any(|said| matches!(said, Told::Opened { .. }))
    });

    let (rings_after, mut readers) = rings(1);
    feed.seek(1.5, 1, rings_after, None);
    let (pictures, _, heard) = gather(&feed, &mut readers, |_, told| ended(told));
    let after: Vec<&Decoded> = pictures.iter().filter(|decoded| decoded.seek == 1).collect();
    // The picture shown at 1.5 s first, and every one after it.
    assert!(after[0].picture.time <= 1.5 + 1e-3, "{}", after[0].picture.time);
    assert!(after[1].picture.time > 1.5, "{}", after[1].picture.time);
    // 1.5 s is a picture's own time, the 45th: it and the 14 after it.
    assert_eq!(after.len(), (FPS / 2) as usize);
    assert!(near(average(&after[0].picture), BLUE, 12.0));
    // Half a second of sound, from 1.5 s on.
    let seconds = heard[0].len() as f64 / 2.0 / f64::from(RATE);
    assert!((seconds - 0.5).abs() < 0.05, "{seconds} s");
}

#[test]
fn a_looping_video_starts_again_and_tells_its_laps() {
    let scratch = Scratch::new("feed-loop");
    let path = scratch.0.join("loop.mp4");
    write(&path);

    let (rings, mut readers) = rings(2);
    let feed =
        Feed::start(VideoSource::File(path.clone()), channels_of(&path), rings, Some(0), true);
    let (pictures, told, _) = gather(&feed, &mut readers, |pictures, _| {
        pictures.iter().any(|decoded| decoded.lap == 1 && decoded.picture.time > 0.5)
    });
    let first_of_next = pictures.iter().position(|decoded| decoded.lap == 1).unwrap();
    assert_eq!(first_of_next, (FPS * 2) as usize);
    assert!(pictures[first_of_next].picture.time.abs() < 0.05);
    assert!(!ended(&told));
    let lapped = told.iter().find_map(|said| match said {
        Told::Lapped { seek: 0, frames } => Some(*frames),
        _ => None,
    });
    let seconds = lapped.expect("its lap was told") as f64 / f64::from(RATE);
    assert!((seconds - 2.0).abs() < 0.1, "{seconds} s");

    feed.set_looping(false);
    gather(&feed, &mut readers, |_, told| ended(told));
}
