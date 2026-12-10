//! Videos the tests write with the platform's own encoder (`crate::record`) to read back: a second
//! of red then a second of blue, a tone on one sound track and silence on another.

use std::path::{Path, PathBuf};

use super::Picture;
use crate::record::{SoundSpec, VideoSpec, VideoWriter};

pub(super) const WIDTH: u32 = 64;
pub(super) const HEIGHT: u32 = 48;
pub(super) const FPS: u32 = 30;
pub(super) const RATE: u32 = 48_000;

/// Red and blue in BT.601's limited range, which a picture this small is written in: brightness,
/// blue, red.
pub(super) const RED: [f64; 3] = [81.0, 90.0, 240.0];
pub(super) const BLUE: [f64; 3] = [41.0, 240.0, 110.0];

/// A folder of the test's own, gone as it ends.
pub(super) struct Scratch(pub(super) PathBuf);

impl Scratch {
    pub(super) fn new(name: &str) -> Self {
        let folder =
            std::env::temp_dir().join(format!("abyss-video-{name}-{}", std::process::id()));
        std::fs::create_dir_all(&folder).unwrap();
        Self(folder)
    }
}

impl Drop for Scratch {
    fn drop(&mut self) {
        let _ = std::fs::remove_dir_all(&self.0);
    }
}

/// Writes the video: red for its first second, blue for its second; a 440 Hz tone at half
/// loudness on its first sound track and silence on its second.
pub(super) fn write(path: &Path) {
    let spec = VideoSpec { width: WIDTH, height: HEIGHT, fps: FPS, bitrate: 1_000_000 };
    let sound = SoundSpec { rate: RATE };
    let mut writer = VideoWriter::with_tracks(path, spec, &[sound, sound]).unwrap();
    let frames_a_picture = (RATE / FPS) as usize;
    for picture in 0..FPS * 2 {
        let color = if picture < FPS { [255, 0, 0, 255] } else { [0, 0, 255, 255] };
        let rgba: Vec<u8> = (0..WIDTH * HEIGHT).flat_map(|_| color).collect();
        writer.picture(&rgba, WIDTH as usize * 4).unwrap();
        let first = picture as usize * frames_a_picture;
        let tone: Vec<[f32; 2]> = (first..first + frames_a_picture)
            .map(|frame| {
                let value =
                    0.5 * (frame as f32 / RATE as f32 * 440.0 * std::f32::consts::TAU).sin();
                [value, value]
            })
            .collect();
        writer.sound_of(0, &tone).unwrap();
        writer.sound_of(1, &vec![[0.0, 0.0]; frames_a_picture]).unwrap();
    }
    writer.finish().unwrap();
}

/// The average brightness, blue and red of a picture, from its NV12.
pub(super) fn average(picture: &Picture) -> [f64; 3] {
    let luma = picture.luma.iter().map(|&b| f64::from(b)).sum::<f64>() / picture.luma.len() as f64;
    let pairs = picture.chroma.len() / 2;
    let blue = picture.chroma.iter().step_by(2).map(|&b| f64::from(b)).sum::<f64>() / pairs as f64;
    let red =
        picture.chroma.iter().skip(1).step_by(2).map(|&b| f64::from(b)).sum::<f64>() / pairs as f64;
    [luma, blue, red]
}

pub(super) fn near(found: [f64; 3], wanted: [f64; 3], within: f64) -> bool {
    found.iter().zip(wanted).all(|(found, wanted)| (found - wanted).abs() <= within)
}

/// How loud samples are: the root of their mean square.
pub(super) fn loudness(samples: &[f32]) -> f64 {
    (samples.iter().map(|&s| f64::from(s) * f64::from(s)).sum::<f64>()
        / samples.len().max(1) as f64)
        .sqrt()
}
