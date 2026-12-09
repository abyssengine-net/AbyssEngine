//! Videos written by Windows' own encoder and read back by its decoder (`crate::video::testing`),
//! from their files and from a pack.

use std::sync::Arc;

use super::{Decoder, listed_in_reverse};
use crate::asset::index::FileId;
use crate::pack::{EntryKind, Pack, PackWindow, PackWriter};
use crate::video::mp4;
use crate::video::testing::{
    BLUE, FPS, HEIGHT, RATE, RED, Scratch, WIDTH, average, loudness, near, write,
};
use crate::video::{SoundTrack, VideoSource};

#[test]
fn a_video_s_picture_and_every_sound_track_are_decoded() {
    let scratch = Scratch::new("decode");
    let path = scratch.0.join("two tracks.mp4");
    write(&path);

    let mut decoder = open(&VideoSource::File(path.clone()));
    assert_eq!(decoder.picture_size(), Some((WIDTH, HEIGHT)));
    let tracks = decoder.sound_tracks();
    assert_eq!(tracks, [Some(SoundTrack { channels: 2, rate: RATE }); 2]);

    let mut pictures = Vec::new();
    while let Some(picture) = decoder.picture().unwrap() {
        assert_eq!(picture.luma.len(), (WIDTH * HEIGHT) as usize);
        assert_eq!(picture.chroma.len(), (WIDTH * HEIGHT / 2) as usize);
        pictures.push(picture);
    }
    assert_eq!(pictures.len(), (FPS * 2) as usize);
    assert!(pictures.windows(2).all(|pair| pair[1].time > pair[0].time));
    assert!(pictures[0].time.abs() < 0.05, "{}", pictures[0].time);
    let (red, blue) = (average(&pictures[10]), average(&pictures[45]));
    assert!(near(red, RED, 12.0), "red came as {red:?}");
    assert!(near(blue, BLUE, 12.0), "blue came as {blue:?}");

    let mut heard = [Vec::new(), Vec::new()];
    for (track, samples) in heard.iter_mut().enumerate() {
        while let Some(run) = decoder.sound(track).unwrap() {
            samples.extend(run.samples);
        }
    }
    // Two channels of two seconds, give or take what AAC adds at its start.
    for samples in &heard {
        let seconds = samples.len() as f64 / 2.0 / f64::from(RATE);
        assert!((seconds - 2.0).abs() < 0.1, "{seconds} s");
    }
    let middle = |samples: &[f32]| samples[samples.len() / 4..samples.len() * 3 / 4].to_vec();
    let (tone, silence) = (loudness(&middle(&heard[0])), loudness(&middle(&heard[1])));
    assert!((tone - 0.5 / 2f64.sqrt()).abs() < 0.05, "the tone came at {tone}");
    assert!(silence < 0.01, "the silence came at {silence}");
}

#[test]
fn a_seek_goes_to_the_picture_and_the_sound_there() {
    let scratch = Scratch::new("seek");
    let path = scratch.0.join("seek.mp4");
    write(&path);

    let mut decoder = open(&VideoSource::File(path.clone()));
    decoder.seek(1.5).unwrap();
    // From the key picture at or before it, which may be the first, the encoder's only one.
    let first = decoder.picture().unwrap().unwrap();
    assert!(first.time <= 1.5 + 1e-3, "the first picture after the seek is at {}", first.time);
    let mut picture = first;
    while picture.time < 1.5 - 1e-3 {
        picture = decoder.picture().unwrap().unwrap();
    }
    assert!(near(average(&picture), BLUE, 12.0), "{:?} at {}", average(&picture), picture.time);

    // The sound starts there too, and runs on unbroken to where the seek asked.
    let mut run = decoder.sound(0).unwrap().unwrap();
    assert!(run.time <= 1.5 + 0.05, "the sound after the seek is at {}", run.time);
    loop {
        let end = run.time + run.samples.len() as f64 / 2.0 / f64::from(RATE);
        if end >= 1.5 {
            break;
        }
        let next = decoder.sound(0).unwrap().unwrap();
        assert!((next.time - end).abs() < 1e-3, "a gap from {end} to {}", next.time);
        run = next;
    }

    // And back to the start.
    decoder.seek(0.0).unwrap();
    let start = decoder.picture().unwrap().unwrap();
    assert!(start.time.abs() < 0.05);
    assert!(near(average(&start), RED, 12.0));
}

#[test]
fn a_file_that_is_no_video_is_refused() {
    let scratch = Scratch::new("refused");
    let path = scratch.0.join("not a video.mp4");
    std::fs::write(&path, b"plain words, no movie").unwrap();
    assert!(Decoder::open(&VideoSource::File(path), &[]).is_err());
    assert!(Decoder::open(&VideoSource::File(scratch.0.join("missing.mp4")), &[]).is_err());
}

/// Media Foundation lists a file's streams in reverse; its sound streams are paired with the
/// file's tracks so where their channels agree, and in the file's order only where that alone does.
#[test]
fn sound_streams_are_paired_with_the_file_s_tracks() {
    // As a file of a stereo mix and stems lists: mono after mono, then the stereo ones.
    let found = [1, 1, 1, 2, 1, 2];
    let file = [2, 1, 2, 1, 1, 1];
    assert!(listed_in_reverse(&found, &file));
    assert!(!listed_in_reverse(&file, &file));
    // Tracks all alike agree either way: in reverse, as Media Foundation lists them.
    assert!(listed_in_reverse(&[2, 2], &[2, 2]));
    // Neither agrees, such as where a track was left out: in reverse.
    assert!(listed_in_reverse(&[1, 2, 2], &[2, 1]));
}

/// A built game's video, kept as it is in its pack after another entry, decodes from where it is
/// there as its file does: every picture, the sound, and a seek, read a piece at a time.
#[test]
fn a_packed_video_decodes_from_where_it_is_in_its_pack() {
    let scratch = Scratch::new("packed");
    let path = scratch.0.join("packed.mp4");
    write(&path);
    let packed = scratch.0.join("game.abypack");
    let mut writer = PackWriter::create(&packed, [7; 16]).unwrap();
    writer
        .add(FileId([1; 16]), 0, EntryKind::Scene, "scenes/first.scene", &[1, 2, 3], &[])
        .unwrap();
    writer.add_file(FileId([2; 16]), 0, EntryKind::Video, "videos/packed.mp4", &path, &[]).unwrap();
    writer.finish().unwrap();
    let pack = Arc::new(Pack::open(&packed).unwrap());
    let entry = pack.named("videos/packed.mp4").unwrap().clone();
    let (start, length) = pack.video_window(&entry).unwrap();
    let source = VideoSource::Packed(PackWindow::new(pack, start, length));
    assert_eq!(source.info().unwrap().tracks.len(), 3);

    let mut decoder = open(&source);
    assert_eq!(decoder.picture_size(), Some((WIDTH, HEIGHT)));
    let mut pictures = Vec::new();
    while let Some(picture) = decoder.picture().unwrap() {
        pictures.push(picture);
    }
    assert_eq!(pictures.len(), (FPS * 2) as usize);
    assert!(near(average(&pictures[10]), RED, 12.0));
    assert!(near(average(&pictures[45]), BLUE, 12.0));
    let mut heard = Vec::new();
    while let Some(run) = decoder.sound(0).unwrap() {
        heard.extend(run.samples);
    }
    let middle = &heard[heard.len() / 4..heard.len() * 3 / 4];
    assert!((loudness(middle) - 0.5 / 2f64.sqrt()).abs() < 0.05);

    decoder.seek(0.0).unwrap();
    let start = decoder.picture().unwrap().unwrap();
    assert!(start.time.abs() < 0.05 && near(average(&start), RED, 12.0));
}

/// Opens a video as a game does: its sound tracks' channels as the engine reads them itself.
fn open(source: &VideoSource) -> Decoder {
    let info = source.info().unwrap();
    let channels: Vec<u16> = info
        .tracks
        .iter()
        .filter(|track| track.kind == mp4::TrackKind::Audio)
        .map(|track| track.channels)
        .collect();
    Decoder::open(source, &channels).unwrap()
}
