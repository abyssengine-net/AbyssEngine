//! A clip as a file of its own: an `.anim` in a game's assets, which holds one clip — a sprite's
//! frames, and the events, curves and sync markers a model's clip has.
//!
//! # What the file says
//!
//! ```json
//! {
//!   "abyssClip": 2,
//!   "samples": 12,
//!   "loop": true,
//!   "frames": [
//!     { "time": 0, "image": "sprites/coin.png", "guid": "bd0682ba36624411a3b60ffee2585e2a", "slice": "e1f027e90c274848" },
//!     { "time": 0.08333, "image": "sprites/coin.png", "guid": "bd0682ba36624411a3b60ffee2585e2a", "slice": "11ee6444f37c5ed7" }
//!   ],
//!   "events": [ { "time": 0.5, "type": "Footstep", "fields": { "Loud": true } } ],
//!   "curves": [
//!     { "field": "Footing.Plant", "smooth": true, "keys": [[0, 0], [0.5, 1, "constant"], [0.75, 0]] },
//!     { "path": "Panel/Title", "field": "Node.left", "unit": "%", "keys": [[0, -20], [0.25, 0]] }
//!   ],
//!   "markers": [ { "time": 0, "name": "LeftDown" } ]
//! }
//! ```
//!
//! **A frame is shown until the next**, and the last for one sample: `samples` is how many there
//! are to a second, which the editor places frames by. A clip is as long as what is on it reaches —
//! its last frame and a sample, its curves' last keys, its events and markers — and a sample at
//! least. Where `loop` is not said, it plays once, as a model's clip does.
//!
//! **A frame names its image** by its path and, under `guid`, by its identity, which wins over the
//! path where the engine's [`AssetIndex`] knows it, so an image moved or renamed is still found;
//! and of an image cut into slices, the slice by its identity, as a scene names the slice a sprite
//! draws ([`crate::sprite::sheet`]). A frame naming no slice shows the whole image.
//!
//! **What its frames change** is the `Sprite` of the animator playing it ([`super::frames`]). Its
//! events, curves and sync markers are a model's clip's ([`crate::model::animation`]): a clip file
//! plays wherever a model's clip does, and a controller's state names it by its path and identity.
//!
//! # Packed
//!
//! A built game reads its pack entry rather than its JSON ([`pack`]): `ABYCLIP\0`, a version, the
//! samples, the clip laid out as a model's clip is ([`crate::model::animation`]'s *Layout*), then
//! how many frames, and each one's time, its image's path where it is now, and its slice — a `u32`
//! saying whether it names one, then the slice's identity, a `u64` — every number little-endian.

use crate::asset::index::{AssetIndex, FileId};
use crate::error::{AbyssError, AbyssResult};
use crate::model::animation::{self as clips, Clip, ClipCurve, ClipEvent, ClipMarker};
use crate::sprite::sheet;

/// The extension a clip file has.
pub const EXTENSION: &str = "anim";

/// The key that says a file is a clip file, and which version.
pub const KEY: &str = "abyssClip";

/// The version of a clip file this build reads, and every one before it: 2 lets a curve's key say
/// how the curve goes on from it, `[0.5, 1, "constant"]`.
pub const VERSION: u64 = 2;

/// How many samples a second a clip has where its file says none: twelve, as slices dragged
/// together are played.
pub const SAMPLES: f32 = 12.0;

/// The most samples a second a clip may have.
pub const MOST_SAMPLES: f32 = 1000.0;

/// What a clip file's pack entry starts with.
const MAGIC: &[u8; 8] = b"ABYCLIP\0";

/// The version of a clip file's pack entry this build writes and reads: 2 gave each curve the path
/// of what it writes on and the unit of a length, as the clip's layout did, 3 each key how the
/// curve goes on from it.
const PACKED_VERSION: u32 = 3;

/// One frame of a clip: the image a sprite shows from a time on, and the slice of it.
#[derive(Debug, Clone, PartialEq)]
pub struct FrameKey {
    /// When it is shown from, in seconds from the clip's start.
    pub time: f32,
    /// The image, by its path under the asset root.
    pub image: String,
    /// The image's identity, which wins over its path where it is known.
    pub guid: Option<FileId>,
    /// The slice of it, by its identity; none for the whole image.
    pub slice: Option<u64>,
}

/// What a clip file says.
#[derive(Debug, Clone, PartialEq)]
pub struct ClipFile {
    /// How many samples a second it has, which its frames are placed by.
    pub samples: f32,
    /// Whether it loops when nothing says otherwise.
    pub looped: bool,
    /// Its frames, in the order of their times.
    pub frames: Vec<FrameKey>,
    /// What it fires as it passes, in the order of their times.
    pub events: Vec<ClipEvent>,
    /// The fields it writes as it plays.
    pub curves: Vec<ClipCurve>,
    /// Its sync markers, in the order of their times.
    pub markers: Vec<ClipMarker>,
}

impl Default for ClipFile {
    fn default() -> Self {
        Self {
            samples: SAMPLES,
            looped: false,
            frames: Vec::new(),
            events: Vec::new(),
            curves: Vec::new(),
            markers: Vec::new(),
        }
    }
}

/// Whether `path` names a clip file, by its extension, and not a model's clip: `models/fox.glb#Walk`
/// names one of a model's.
pub fn is_clip_file(path: &str) -> bool {
    !path.contains('#')
        && path
            .rsplit_once('.')
            .is_some_and(|(_, extension)| extension.eq_ignore_ascii_case(EXTENSION))
}

fn invalid(path: &str, why: impl std::fmt::Display) -> AbyssError {
    AbyssError::InvalidAnimation(format!("the clip `{path}` {why}"))
}

impl ClipFile {
    /// Reads a clip file's text. `path` is what a mistake names it by.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAnimation`] for text that is not JSON, not a clip file, of a version
    /// newer than this build reads, or a value of the wrong shape: samples that are not a number
    /// above nothing and no more than [`MOST_SAMPLES`], a frame with no time or image, a slice that
    /// is not sixteen hexadecimal digits, an event, curve or marker not as a model's clip has one.
    pub fn parse(path: &str, text: &str) -> AbyssResult<Self> {
        let value: serde_json::Value = serde_json::from_str(text)
            .map_err(|error| invalid(path, format!("is not JSON: {error}")))?;
        let Some(object) = value.as_object() else {
            return Err(invalid(path, "is not a JSON object"));
        };
        let version = object.get(KEY).and_then(serde_json::Value::as_u64);
        match version {
            None => {
                return Err(invalid(path, format!("does not say \"{KEY}\", so it is not a clip")));
            }
            Some(version) if version == 0 || version > VERSION => {
                return Err(invalid(
                    path,
                    format!("is version {version}, and this build reads 1 to {VERSION}"),
                ));
            }
            Some(_) => {}
        }

        let samples = match object.get("samples") {
            None => SAMPLES,
            Some(said) => said
                .as_f64()
                .map(|samples| samples as f32)
                .filter(|&samples| samples.is_finite() && samples > 0.0 && samples <= MOST_SAMPLES)
                .ok_or_else(|| {
                    invalid(path, format!("has samples, {said}, that are not 0 to {MOST_SAMPLES}"))
                })?,
        };
        let looped = match object.get("loop") {
            None => false,
            Some(said) => said.as_bool().ok_or_else(|| {
                invalid(path, "says whether it loops with neither true nor false")
            })?,
        };

        let listed = |key: &str| -> AbyssResult<&[serde_json::Value]> {
            match object.get(key) {
                None | Some(serde_json::Value::Null) => Ok(&[]),
                Some(serde_json::Value::Array(items)) => Ok(items),
                Some(_) => Err(invalid(path, format!("has {key} that are not a list"))),
            }
        };

        let mut frames = listed("frames")?
            .iter()
            .map(|frame| read_frame(path, frame))
            .collect::<AbyssResult<Vec<_>>>()?;
        frames.sort_by(|a, b| a.time.total_cmp(&b.time));
        let mut events = listed("events")?
            .iter()
            .map(|event| {
                ClipEvent::parse(event).ok_or_else(|| {
                    invalid(path, "has an event that is not a time, a type and fields")
                })
            })
            .collect::<AbyssResult<Vec<_>>>()?;
        events.sort_by(|a, b| a.time.total_cmp(&b.time));
        let curves = listed("curves")?
            .iter()
            .map(|curve| {
                ClipCurve::parse(curve).ok_or_else(|| {
                    invalid(
                        path,
                        "has a curve that is not a field, keys of times and values, how each goes on where it says, and a path and a unit where it says them",
                    )
                })
            })
            .collect::<AbyssResult<Vec<_>>>()?;
        let mut markers = listed("markers")?
            .iter()
            .map(|marker| {
                ClipMarker::parse(marker)
                    .ok_or_else(|| invalid(path, "has a sync marker that is not a time and a name"))
            })
            .collect::<AbyssResult<Vec<_>>>()?;
        markers.sort_by(|a, b| a.time.total_cmp(&b.time));

        Ok(Self { samples, looped, frames, events, curves, markers })
    }

    /// How long it is, in seconds: as far as what is on it reaches — its last frame and a sample,
    /// its curves' last keys, its events and its markers — and a sample at least.
    #[must_use]
    pub fn duration(&self) -> f32 {
        let sample = 1.0 / self.samples;
        let frames = self.frames.last().map_or(0.0, |last| last.time + sample);
        let curves = self.curves.iter().filter_map(|curve| curve.keys.last()).map(|key| key.time);
        let events = self.events.iter().map(|event| event.time);
        let markers = self.markers.iter().map(|marker| marker.time);
        curves.chain(events).chain(markers).fold(frames.max(sample), f32::max)
    }

    /// The clip it is, called `name`, as the engine plays a model's: no channels, its frames
    /// played beside it ([`super::frames`]).
    #[must_use]
    pub fn to_clip(&self, name: &str) -> Clip {
        Clip {
            name: name.to_owned(),
            duration: self.duration(),
            looped: self.looped,
            channels: Vec::new(),
            events: self.events.clone(),
            curves: self.curves.clone(),
            markers: self.markers.clone(),
            root: None,
        }
    }

    /// Each frame's image by its path now where `index` knows its identity, or as written.
    pub fn place_images(&mut self, index: &AssetIndex) {
        for frame in &mut self.frames {
            if let Some(now) = frame.guid.and_then(|id| index.path_of(id)) {
                now.clone_into(&mut frame.image);
            }
        }
    }
}

/// One frame of the file at `path`: `{"time": seconds, "image": path, "guid": id, "slice": id}`,
/// the identity and the slice left out where they are not known.
fn read_frame(path: &str, value: &serde_json::Value) -> AbyssResult<FrameKey> {
    let wrong = || invalid(path, format!("has a frame, {value}, that is not a time and an image"));
    let object = value.as_object().ok_or_else(wrong)?;
    let time = object.get("time").and_then(serde_json::Value::as_f64).ok_or_else(wrong)? as f32;
    let image = object.get("image").and_then(serde_json::Value::as_str).ok_or_else(wrong)?;
    if !time.is_finite() || time < 0.0 || image.trim().is_empty() {
        return Err(wrong());
    }
    let guid = match object.get("guid") {
        None | Some(serde_json::Value::Null) => None,
        Some(said) => Some(said.as_str().and_then(FileId::parse).ok_or_else(|| {
            invalid(path, format!("has a frame whose image's identity, {said}, is not one"))
        })?),
    };
    let slice = match object.get("slice") {
        None | Some(serde_json::Value::Null) => None,
        Some(said) => Some(said.as_str().and_then(sheet::parse_id).ok_or_else(|| {
            invalid(path, format!("has a frame whose slice, {said}, is not sixteen hex digits"))
        })?),
    };
    Ok(FrameKey { time, image: image.to_owned(), guid, slice })
}

/// A clip file as a built game reads it: see the module's *Packed*. Each frame's image is named by
/// the path `index` gives its identity now, and no identity.
pub fn pack(file: &ClipFile, index: &AssetIndex) -> Vec<u8> {
    let mut placed = file.clone();
    placed.place_images(index);

    let mut out = Vec::with_capacity(64 + (placed.frames.len() * 48));
    out.extend_from_slice(MAGIC);
    clips::put_u32(&mut out, PACKED_VERSION);
    out.extend_from_slice(&placed.samples.to_le_bytes());
    clips::put_clip(&mut out, &placed.to_clip(""));
    clips::put_u32(&mut out, placed.frames.len() as u32);
    for frame in &placed.frames {
        out.extend_from_slice(&frame.time.to_le_bytes());
        clips::put_text(&mut out, &frame.image);
        clips::put_u32(&mut out, u32::from(frame.slice.is_some()));
        out.extend_from_slice(&frame.slice.unwrap_or_default().to_le_bytes());
    }
    out
}

/// A clip file out of its pack entry, as [`pack`] wrote it. `path` is what a mistake names it by.
///
/// # Errors
///
/// [`AbyssError::InvalidAnimation`] for bytes that are not a clip file's pack entry, saying how.
pub fn read_packed(path: &str, bytes: &[u8]) -> AbyssResult<ClipFile> {
    let mut reading = clips::Reading::new(path, bytes, "a clip's pack entry");
    if reading.take(MAGIC.len())? != MAGIC {
        return Err(reading.broken("it is not a clip's pack entry"));
    }
    let version = reading.u32()?;
    if version != PACKED_VERSION {
        return Err(
            reading.broken(&format!("it is laid out as version {version}, not {PACKED_VERSION}"))
        );
    }
    let samples = reading.f32()?;
    if !(samples.is_finite() && samples > 0.0 && samples <= MOST_SAMPLES) {
        return Err(reading.broken(&format!("it has {samples} samples a second")));
    }
    let clip = reading.clip()?;
    let mut frames = Vec::new();
    for _ in 0..reading.count()? {
        let time = reading.f32()?;
        let image = reading.text()?;
        let named = reading.u32()? != 0;
        let low = u64::from(reading.u32()?);
        let high = u64::from(reading.u32()?);
        let slice = named.then_some(low | (high << 32));
        frames.push(FrameKey { time, image, guid: None, slice });
    }
    if !reading.done() {
        return Err(reading.broken("it goes on past its last frame"));
    }

    Ok(ClipFile {
        samples,
        looped: clip.looped,
        frames,
        events: clip.events,
        curves: clip.curves,
        markers: clip.markers,
    })
}

#[cfg(test)]
mod tests;
