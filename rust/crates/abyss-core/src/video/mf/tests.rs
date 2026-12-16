//! Videos written by Windows' own encoder and read back by its decoder (`crate::video::testing`),
//! from their files and from a pack.

use std::sync::Arc;

use super::{Decoder, gpu, listed_in_reverse};
use crate::asset::index::FileId;
use crate::media_foundation::Started;
use crate::pack::{EntryKind, Pack, PackWindow, PackWriter};
use crate::record::{VideoSpec, VideoWriter};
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
    assert!(!decoder.on_gpu(), "a picture this small is decoded on the processor");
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
    let mut writer = PackWriter::create(&packed, crate::pack::Codec::Lz4).unwrap();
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

/// A picture as big as a film's, whose 1080 rows a decoder lays out as 1088, decodes on the GPU,
/// where there is one, to what the processor decodes: the same pictures, each copied out from
/// under its texture's padding, its top red and its bottom blue to the last row.
#[test]
fn a_picture_decoded_on_the_gpu_is_the_one_decoded_on_the_processor() {
    let scratch = Scratch::new("gpu");
    let path = scratch.0.join("film.mp4");
    let (width, height) = (1920u32, 1080u32);
    let spec = VideoSpec { width, height, fps: FPS, bitrate: 4_000_000 };
    let mut writer = VideoWriter::create(&path, spec, None).unwrap();
    let rgba: Vec<u8> = (0..height)
        .flat_map(|row| {
            let color = if row < height / 2 { [255, 0, 0, 255] } else { [0, 0, 255, 255] };
            (0..width).flat_map(move |_| color)
        })
        .collect();
    for _ in 0..10 {
        writer.picture(&rgba, width as usize * 4).unwrap();
    }
    writer.finish().unwrap();

    let source = VideoSource::File(path);
    let mut on_gpu = Decoder::open_on(&source, &[], true).unwrap();
    let mut on_processor = Decoder::open_on(&source, &[], false).unwrap();
    let started = Started::new().unwrap();
    if gpu::Gpu::new(started.functions).is_some() {
        assert!(on_gpu.on_gpu(), "a GPU's device was made, yet the reader would not take it");
    }
    assert!(!on_processor.on_gpu());
    assert_eq!(on_gpu.picture_size(), Some((width, height)));

    let mut count = 0;
    while let Some(picture) = on_gpu.picture().unwrap() {
        let wanted = on_processor.picture().unwrap().expect("as many pictures either way");
        assert_eq!((picture.width, picture.height), (width, height));
        assert!((picture.time - wanted.time).abs() < 1e-3);
        assert_eq!(picture.luma.len(), wanted.luma.len());
        assert_eq!(picture.chroma.len(), wanted.chroma.len());
        let apart = |found: &[u8], wanted: &[u8]| {
            found.iter().zip(wanted).map(|(a, b)| f64::from(a.abs_diff(*b))).sum::<f64>()
                / found.len() as f64
        };
        assert!(apart(&picture.luma, &wanted.luma) < 1.0);
        assert!(apart(&picture.chroma, &wanted.chroma) < 1.0);
        // Rows of color, each a blue and a red byte for two pixels across: the first is the red
        // top's and the last the blue bottom's, in BT.709's limited range, which a picture this
        // big is written in.
        let row = width as usize;
        let colors = |row: &[u8]| {
            let pairs = row.len() / 2;
            let sum = |skip| row.iter().skip(skip).step_by(2).map(|&b| f64::from(b)).sum::<f64>();
            [sum(0) / pairs as f64, sum(1) / pairs as f64]
        };
        let (first, last) =
            (colors(&picture.chroma[..row]), colors(&picture.chroma[picture.chroma.len() - row..]));
        assert!(near([0.0, first[0], first[1]], [0.0, 102.0, 240.0], 8.0), "{first:?}");
        assert!(near([0.0, last[0], last[1]], [0.0, 240.0, 118.0], 8.0), "{last:?}");
        count += 1;
    }
    assert_eq!(count, 10);
    assert!(on_processor.picture().unwrap().is_none());

    // And again from the start, as a video that loops goes round.
    on_gpu.seek(0.0).unwrap();
    on_processor.seek(0.0).unwrap();
    let (again, wanted) =
        (on_gpu.picture().unwrap().unwrap(), on_processor.picture().unwrap().unwrap());
    assert!(again.time.abs() < 0.05);
    assert_eq!((again.luma.len(), again.chroma.len()), (wanted.luma.len(), wanted.chroma.len()));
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
