//! Videos GStreamer encodes here and its decoders read back, from their files and from a pack: what
//! Windows' and Apple's decoders are tested for too. The test videos are made by a pipeline of
//! GStreamer's own rather than the editor's recorder, which writes one sound track: OpenH264 and
//! FFmpeg's AAC encoder, which the tests' container has (`tools/linux/Dockerfile`).

use std::ffi::CString;
use std::path::Path;
use std::ptr::null_mut;
use std::sync::Arc;

use super::Decoder;
use crate::asset::index::FileId;
use crate::gstreamer::{STATE_NULL, STATE_PLAYING};
use crate::pack::{EntryKind, Pack, PackWindow, PackWriter};
use crate::video::{Picture, SoundTrack, VideoSource};

const WIDTH: u32 = 64;
const HEIGHT: u32 = 48;
const FPS: u32 = 30;
const RATE: u32 = 48_000;

/// Red in BT.601's limited range, which a picture this small is drawn in: brightness, blue, red.
const RED: [f64; 3] = [81.0, 90.0, 240.0];

/// A folder of the test's own, gone as it ends.
struct Scratch(std::path::PathBuf);

impl Scratch {
    fn new(name: &str) -> Self {
        let folder =
            std::env::temp_dir().join(format!("abyss-gst-video-{name}-{}", std::process::id()));
        std::fs::create_dir_all(&folder).unwrap();
        Self(folder)
    }
}

impl Drop for Scratch {
    fn drop(&mut self) {
        let _ = std::fs::remove_dir_all(&self.0);
    }
}

/// Writes two seconds of red at 30 pictures a second, a 440 Hz tone at half loudness on its first
/// sound track and silence on its second, both stereo at 48 kHz, into an MP4.
fn write(path: &Path) {
    let gst = crate::gstreamer::gst().unwrap();
    let sound = |wave: &str| {
        format!(
            "audiotestsrc num-buffers=94 samplesperbuffer=1024 {wave} ! \
             audio/x-raw,format=F32LE,rate={RATE},channels=2 ! audioconvert ! avenc_aac ! \
             aacparse ! mux."
        )
    };
    let text = format!(
        "videotestsrc num-buffers={} pattern=solid-color foreground-color=0xffff0000 ! \
         video/x-raw,width={WIDTH},height={HEIGHT},framerate={FPS}/1 ! videoconvert ! \
         openh264enc ! h264parse ! mp4mux name=mux ! filesink location=\"{}\" {} {}",
        FPS * 2,
        path.display(),
        sound("freq=440 volume=0.5"),
        sound("wave=silence"),
    );
    let text = CString::new(text).unwrap();
    // SAFETY: test calls on what GStreamer made, each let go of once.
    unsafe {
        let mut error = null_mut();
        let pipeline = (gst.parse_launch)(text.as_ptr(), &mut error);
        assert!(error.is_null(), "the test video could not be made: {}", gst.taken(error));
        (gst.set_state)(pipeline, STATE_PLAYING);
        let failed = gst.error_of(pipeline, 60_000_000_000, true);
        (gst.set_state)(pipeline, STATE_NULL);
        (gst.object_unref)(pipeline);
        assert!(failed.is_none(), "the test video could not be made: {failed:?}");
    }
}

/// The average brightness, blue and red of a picture, from its NV12.
fn average(picture: &Picture) -> [f64; 3] {
    let mean = |bytes: &mut dyn Iterator<Item = &u8>, count: usize| {
        bytes.map(|&b| f64::from(b)).sum::<f64>() / count as f64
    };
    let pairs = picture.chroma.len() / 2;
    [
        mean(&mut picture.luma.iter(), picture.luma.len()),
        mean(&mut picture.chroma.iter().step_by(2), pairs),
        mean(&mut picture.chroma.iter().skip(1).step_by(2), pairs),
    ]
}

fn near(found: [f64; 3], wanted: [f64; 3]) -> bool {
    found.iter().zip(wanted).all(|(found, wanted)| (found - wanted).abs() <= 12.0)
}

/// How loud samples are: the root of their mean square.
fn loudness(samples: &[f32]) -> f64 {
    (samples.iter().map(|&s| f64::from(s) * f64::from(s)).sum::<f64>()
        / samples.len().max(1) as f64)
        .sqrt()
}

fn every_picture(decoder: &mut Decoder) -> Vec<Picture> {
    let mut pictures = Vec::new();
    while let Some(picture) = decoder.picture().unwrap() {
        assert_eq!(picture.luma.len(), (WIDTH * HEIGHT) as usize);
        assert_eq!(picture.chroma.len(), (WIDTH * HEIGHT / 2) as usize);
        pictures.push(picture);
    }
    pictures
}

fn every_sample(decoder: &mut Decoder, track: usize) -> Vec<f32> {
    let mut samples = Vec::new();
    while let Some(run) = decoder.sound(track).unwrap() {
        samples.extend(run.samples);
    }
    samples
}

#[test]
fn a_video_s_picture_and_every_sound_track_are_decoded() {
    let scratch = Scratch::new("decode");
    let path = scratch.0.join("two tracks.mp4");
    write(&path);

    let mut decoder = Decoder::open(&VideoSource::File(path), &[2, 2]).unwrap();
    assert_eq!(decoder.picture_size(), Some((WIDTH, HEIGHT)));
    assert_eq!(decoder.sound_tracks(), [Some(SoundTrack { channels: 2, rate: RATE }); 2]);

    let pictures = every_picture(&mut decoder);
    assert_eq!(pictures.len(), (FPS * 2) as usize);
    assert!(pictures.windows(2).all(|pair| pair[1].time > pair[0].time));
    assert!(pictures[0].time.abs() < 0.05, "{}", pictures[0].time);
    let last = pictures.last().unwrap().time;
    assert!((last - (2.0 - 1.0 / f64::from(FPS))).abs() < 0.05, "{last}");
    let red = average(&pictures[30]);
    assert!(near(red, RED), "red came as {red:?}");

    let heard = [every_sample(&mut decoder, 0), every_sample(&mut decoder, 1)];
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

    let mut decoder = Decoder::open(&VideoSource::File(path), &[2, 2]).unwrap();
    decoder.seek(1.5).unwrap();
    // From the key picture at or before it.
    let mut picture = decoder.picture().unwrap().unwrap();
    assert!(picture.time <= 1.5 + 1e-3, "the first picture after the seek is at {}", picture.time);
    while picture.time < 1.5 - 1e-3 {
        picture = decoder.picture().unwrap().unwrap();
    }
    assert!((picture.time - 1.5).abs() < 0.02, "{}", picture.time);
    assert!(near(average(&picture), RED));

    // The sound starts just before it and runs on unbroken past it.
    let mut run = decoder.sound(0).unwrap().unwrap();
    assert!(
        run.time <= 1.5 + 0.05 && run.time > 1.3,
        "the sound after the seek is at {}",
        run.time
    );
    loop {
        let end = run.time + run.samples.len() as f64 / 2.0 / f64::from(RATE);
        if end >= 1.6 {
            break;
        }
        let next = decoder.sound(0).unwrap().unwrap();
        assert!((next.time - end).abs() < 2e-3, "a gap from {end} to {}", next.time);
        run = next;
    }

    // And back to the start, as a looping video goes each time round.
    decoder.seek(0.0).unwrap();
    let start = decoder.picture().unwrap().unwrap();
    assert!(start.time.abs() < 0.05);
    let sound = decoder.sound(0).unwrap().unwrap();
    assert!(sound.time.abs() < 0.03, "{}", sound.time);
}

#[test]
fn a_file_that_is_no_video_is_refused() {
    let scratch = Scratch::new("refused");
    let path = scratch.0.join("not a video.mp4");
    std::fs::write(&path, b"plain words, no movie").unwrap();
    assert!(Decoder::open(&VideoSource::File(path), &[]).is_err());
    assert!(Decoder::open(&VideoSource::File(scratch.0.join("missing.mp4")), &[]).is_err());
}

/// A built game's video, kept as it is in its pack after another entry, decodes from where it is
/// there as its file does.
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
    let mut decoder = Decoder::open(&source, &[2, 2]).unwrap();
    let pictures = every_picture(&mut decoder);
    assert_eq!(pictures.len(), (FPS * 2) as usize);
    assert!(near(average(&pictures[10]), RED));
    let heard = every_sample(&mut decoder, 0);
    let middle = &heard[heard.len() / 4..heard.len() * 3 / 4];
    assert!((loudness(middle) - 0.5 / 2f64.sqrt()).abs() < 0.05);
}
