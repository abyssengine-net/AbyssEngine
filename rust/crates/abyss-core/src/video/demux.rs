//! A video the engine reads itself, a sample at a time, for decoders that are handed encoded
//! samples rather than a file: a browser's (`web`) and GStreamer's (`gst`). Its tracks are found by
//! the engine's own MP4 reader (`mp4`, `mp4::samples`), and what they decode to is made the size
//! the rest of the video module takes.
//!
//! # Sound
//!
//! A sound track is heard at the channels and rate the file says, which its ring is made for
//! (`feed`, `player`). A decoder may give others - HE-AAC's sound at twice the rate the file's core
//! is at, a mono track as two channels - so each run is fitted to them ([`fit`]). What an AAC
//! encoder put before the sound (its priming) comes out before the movie's start, so it is cut off
//! ([`from_zero`]). AAC's frames overlap the one before, so a decoder starts two samples before the
//! time it is asked for ([`sound_start`]), and what comes before that time is passed over by the
//! feed.

use std::io::{Read, Seek, SeekFrom};

use super::mp4::samples::{self, Sample, TrackSamples};
use super::mp4::{self, Mp4Info, TrackKind};
use super::{Picture, Run, SoundTrack, VideoSource};

/// Bytes read from anywhere in them.
trait Source: Read + Seek + Send {}

impl<T: Read + Seek + Send> Source for T {}

/// An MP4 open to be read a sample at a time.
pub(super) struct Demuxer {
    reader: Box<dyn Source>,
    /// The body of its movie header, which its tracks' samples are read from.
    movie: Vec<u8>,
    pub(super) info: Mp4Info,
    /// Its first picture track, by its number among the file's tracks.
    pub(super) video: Option<usize>,
    /// Its sound tracks, in the file's order, by their numbers among the file's tracks.
    pub(super) sounds: Vec<usize>,
}

impl Demuxer {
    /// Opens the video at `source` and reads its header.
    ///
    /// # Errors
    ///
    /// Where it cannot be opened or holds no MP4, saying why.
    pub(super) fn open(source: &VideoSource) -> Result<Self, String> {
        let mut reader: Box<dyn Source> = match source {
            #[cfg(not(target_arch = "wasm32"))]
            VideoSource::File(path) => Box::new(
                std::fs::File::open(path)
                    .map_err(|why| format!("it could not be opened: {why}"))?,
            ),
            #[cfg(target_arch = "wasm32")]
            VideoSource::File(path) => {
                return Err(format!(
                    "{} is not in the game's packs, which a browser plays videos from",
                    path.display()
                ));
            }
            VideoSource::Packed(window) => Box::new(window.from_start()),
        };
        let movie = mp4::movie(&mut reader).map_err(|why| why.to_string())?;
        let info = mp4::movie_of(&movie).map_err(|why| why.to_string())?;
        let video = info.tracks.iter().position(|track| track.kind == TrackKind::Video);
        let sounds = info
            .tracks
            .iter()
            .enumerate()
            .filter(|(_, track)| track.kind == TrackKind::Audio)
            .map(|(index, _)| index)
            .collect();
        Ok(Self { reader, movie, info, video, sounds })
    }

    /// The samples of the file's track numbered `track`.
    ///
    /// # Errors
    ///
    /// Where its tables are malformed, or the file is fragmented, saying why.
    pub(super) fn samples(&self, track: usize) -> Result<TrackSamples, String> {
        samples::of(&self.movie, track).map_err(|why| why.to_string())
    }

    /// What the decoder of the file's track numbered `track` is set up with, its samples unread.
    pub(super) fn described(&self, track: usize) -> Option<TrackSamples> {
        samples::described(&self.movie, track).ok()
    }

    /// The bytes of `sample`.
    ///
    /// # Errors
    ///
    /// Where they cannot be read, saying why.
    pub(super) fn read(&mut self, sample: &Sample) -> Result<Vec<u8>, String> {
        let mut bytes = vec![0; sample.size as usize];
        self.reader
            .seek(SeekFrom::Start(sample.offset))
            .and_then(|_| self.reader.read_exact(&mut bytes))
            .map_err(|why| format!("its samples could not be read: {why}"))?;
        Ok(bytes)
    }

    /// The sound track numbered `sound` among the sound tracks as it is heard: the channels and
    /// rate the file says, `file_channels` giving the channels where the file's header says none.
    pub(super) fn heard_as(&self, sound: usize, file_channels: &[u16]) -> Option<SoundTrack> {
        let track = self.info.tracks.get(*self.sounds.get(sound)?)?;
        let channels = match track.channels {
            0 => file_channels.get(sound).copied().unwrap_or(0),
            channels => channels,
        };
        (channels > 0 && track.sample_rate > 0)
            .then_some(SoundTrack { channels, rate: track.sample_rate })
    }
}

/// The sample a sound track's decoder starts at to be heard from `time`: two before the one it
/// falls in, which the decoder needs to make that one whole.
pub(super) fn sound_start(samples: &TrackSamples, time: f64) -> usize {
    samples
        .samples
        .iter()
        .rposition(|sample| sample.time <= time + 1e-6)
        .map_or(0, |found| found.saturating_sub(2))
}

/// A decoded run's `samples`, `channels` interleaved at `rate` frames a second, made `heard`'s
/// channels and rate: one channel averaged from several, one copied to several, others kept as far
/// as both have them and silent past that; another rate reached by drawing straight lines between
/// its frames.
#[cfg_attr(
    not(target_arch = "wasm32"),
    allow(dead_code, reason = "GStreamer gives sound as the track is heard itself")
)]
pub(super) fn fit(samples: Vec<f32>, channels: usize, rate: u32, heard: SoundTrack) -> Vec<f32> {
    let wanted = usize::from(heard.channels.max(1));
    let channels = channels.max(1);
    let frames = samples.len() / channels;
    let mixed = if channels == wanted {
        samples
    } else {
        let mut mixed = Vec::with_capacity(frames * wanted);
        for frame in samples.chunks_exact(channels) {
            if wanted == 1 {
                mixed.push(frame.iter().sum::<f32>() / channels as f32);
            } else if channels == 1 {
                mixed.extend(std::iter::repeat_n(frame[0], wanted));
            } else {
                mixed.extend((0..wanted).map(|channel| frame.get(channel).copied().unwrap_or(0.0)));
            }
        }
        mixed
    };
    if rate == heard.rate || rate == 0 || frames == 0 {
        return mixed;
    }
    let made = (frames as f64 * f64::from(heard.rate) / f64::from(rate)).round() as usize;
    let step = f64::from(rate) / f64::from(heard.rate);
    let mut out = Vec::with_capacity(made * wanted);
    for index in 0..made {
        let at = index as f64 * step;
        let before = (at.floor() as usize).min(frames - 1);
        let after = (before + 1).min(frames - 1);
        let along = (at - before as f64) as f32;
        for channel in 0..wanted {
            let (from, to) = (mixed[before * wanted + channel], mixed[after * wanted + channel]);
            out.push(from + (to - from) * along);
        }
    }
    out
}

/// `run`, `channels` interleaved at `rate`, without what comes before the movie's start: none of a
/// run that ends before it.
pub(super) fn from_zero(run: Run, channels: usize, rate: u32) -> Option<Run> {
    if run.time >= 0.0 {
        return Some(run);
    }
    let channels = channels.max(1);
    let frames = run.samples.len() / channels;
    let cut = ((-run.time * f64::from(rate)).round() as usize).min(frames);
    (cut < frames).then(|| Run { time: 0.0, samples: run.samples[cut * channels..].to_vec() })
}

/// The picture `bytes` hold in `format`, each plane at its offset and stride, as tight NV12.
#[cfg_attr(
    not(target_arch = "wasm32"),
    allow(dead_code, reason = "only a browser gives pictures in other forms")
)]
pub(super) fn nv12(
    format: &str,
    bytes: &[u8],
    planes: &[(usize, usize)],
    width: u32,
    height: u32,
    time: f64,
) -> Result<Picture, String> {
    let (w, h) = (width as usize, height as usize);
    let (cw, ch) = (w.div_ceil(2), h.div_ceil(2));
    let plane =
        |index: usize| planes.get(index).copied().ok_or("the browser's picture lacks a plane");
    let row = |(offset, stride): (usize, usize), y: usize, length: usize| {
        bytes
            .get(offset + y * stride..offset + y * stride + length)
            .ok_or("the browser's picture is short")
    };
    let mut picture = Picture {
        time,
        width,
        height,
        luma: Vec::with_capacity(w * h),
        chroma: Vec::with_capacity(cw * ch * 2),
    };
    if format == "RGBA" {
        let rgba = plane(0)?;
        let rows = (0..h).map(|y| row(rgba, y, w * 4)).collect::<Result<Vec<_>, _>>()?;
        rgb_to_nv12(&rows, &mut picture);
        return Ok(picture);
    }
    let luma = plane(0)?;
    for y in 0..h {
        picture.luma.extend_from_slice(row(luma, y, w)?);
    }
    match format {
        "NV12" | "NV12A" => {
            let chroma = plane(1)?;
            for y in 0..ch {
                picture.chroma.extend_from_slice(row(chroma, y, cw * 2)?);
            }
        }
        // Planes of blue and of red, at half the width and height (I420), half the width
        // (I422), or whole (I444): every other row and column is taken where there are more.
        _ => {
            let (step_x, step_y) = match format {
                "I444" => (2, 2),
                "I422" => (1, 2),
                _ => (1, 1),
            };
            let width_u = if step_x == 2 { w } else { cw };
            let (blue, red) = (plane(1)?, plane(2)?);
            for y in 0..ch {
                let source_y = (y * step_y).min(if step_y == 2 { h - 1 } else { ch - 1 });
                let (blue_row, red_row) =
                    (row(blue, source_y, width_u)?, row(red, source_y, width_u)?);
                for x in 0..cw {
                    let source_x = (x * step_x).min(width_u - 1);
                    picture.chroma.push(blue_row[source_x]);
                    picture.chroma.push(red_row[source_x]);
                }
            }
        }
    }
    Ok(picture)
}

/// RGBA rows turned into `picture`'s NV12, in the limited range and with the coefficients its
/// picture is drawn with: BT.709's from 720 rows on, BT.601's below (`picture.rs`).
#[cfg_attr(
    not(target_arch = "wasm32"),
    allow(dead_code, reason = "only a browser gives pictures in other forms")
)]
fn rgb_to_nv12(rows: &[&[u8]], picture: &mut Picture) {
    let (w, h) = (picture.width as usize, picture.height as usize);
    let (red_of, blue_of) = if h >= 720 { (0.2126, 0.0722) } else { (0.299, 0.114) };
    let green_of = 1.0 - red_of - blue_of;
    let parts = |pixel: &[u8]| {
        let [r, g, b] = [pixel[0], pixel[1], pixel[2]].map(|value| f64::from(value) / 255.0);
        let y = red_of * r + green_of * g + blue_of * b;
        (y, (b - y) / (2.0 * (1.0 - blue_of)), (r - y) / (2.0 * (1.0 - red_of)))
    };
    let byte = |value: f64| value.round().clamp(0.0, 255.0) as u8;
    for row in rows {
        for x in 0..w {
            picture.luma.push(byte(16.0 + 219.0 * parts(&row[x * 4..x * 4 + 4]).0));
        }
    }
    for y in (0..h).step_by(2) {
        for x in (0..w).step_by(2) {
            let mut sum = (0.0, 0.0);
            let mut count = 0.0;
            for (dx, dy) in [(0, 0), (1, 0), (0, 1), (1, 1)] {
                if x + dx < w && y + dy < h {
                    let (_, blue, red) = parts(&rows[y + dy][(x + dx) * 4..(x + dx) * 4 + 4]);
                    sum = (sum.0 + blue, sum.1 + red);
                    count += 1.0;
                }
            }
            picture.chroma.push(byte(128.0 + 224.0 * sum.0 / count));
            picture.chroma.push(byte(128.0 + 224.0 * sum.1 / count));
        }
    }
}

#[cfg(test)]
mod tests;
