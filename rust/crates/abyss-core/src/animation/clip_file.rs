//! A clip as a file of its own: an `.anim` in a game's assets holding one clip (a sprite's frames,
//! and the events, curves and sync markers a model's clip has).
//!
//! # What the file says
//!
//! ```json
//! {
//!   "abyssClip": 1,
//!   "samples": 12,
//!   "loop": true,
//!   "frames": [
//!     { "time": 0, "image": "sprites/coin.png", "guid": "bd0682ba36624411a3b60ffee2585e2a", "slice": "e1f027e90c274848" },
//!     { "time": 0.08333, "image": "sprites/coin.png", "guid": "bd0682ba36624411a3b60ffee2585e2a", "slice": "11ee6444f37c5ed7" }
//!   ],
//!   "events": [ { "time": 0.5, "type": "Footstep", "fields": { "Loud": true } } ],
//!   "curves": [
//!     {
//!       "field": "Footing.Plant",
//!       "smooth": true,
//!       "keys": [
//!         { "time": 0, "value": 0 },
//!         { "time": 0.5, "value": 1, "ease": "constant" },
//!         { "time": 0.75, "value": 0, "in": 0, "out": 0 }
//!       ]
//!     },
//!     { "path": "Door", "field": "Transform.rotation.y", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 90 } ] }
//!   ],
//!   "orientations": [
//!     {
//!       "path": "Head",
//!       "keys": [
//!         { "time": 0, "rotation": [0, 0, 0, 1] },
//!         { "time": 0.5, "rotation": [0, 0.7071, 0, 0.7071], "ease": "constant" }
//!       ]
//!     }
//!   ],
//!   "markers": [ { "time": 0, "name": "LeftDown" } ],
//!   "root": { "keys": [ { "time": 0, "move": [0, 0, 0], "turn": 0 }, { "time": 0.5, "move": [0, 0, 0.7], "turn": 0 } ] }
//! }
//! ```
//!
//! A curve's key is a time and a value and, optionally, how the curve continues to the next key
//! (`ease`: `smooth`, `linear` or `constant`) and its incoming and outgoing slopes, `in` and
//! `out`, in the value's units per second; a missing slope is the one between the neighboring keys.
//! `broken` says an editor moves the two slopes separately.
//!
//! A rotation is keyed as angles or as quaternions ([`super::rotation`]): curves of
//! `Transform.rotation.x`, `.y` and `.z` in degrees, or `orientations`, each key a time and a
//! quaternion `[x, y, z, w]`. A position or a scale keyed on its three axes, and a rotation keyed
//! as quaternions, play as a model's channels do ([`super::tracks`]).
//!
//! `root` is the root motion a model's clip copied into a clip file took out of its root bone
//! ([`crate::animation::root`]): at each of its keys' `time`, how far the root had travelled since
//! the clip's start, `move`, in the animator's space, and how far it had turned about the up axis,
//! `turn`, in radians; and `fromTop` where it was taken from the node a file of clips alone
//! folded into its model's root. An animator applying root motion moves its entity by it, as by the
//! model's clip.
//!
//! A frame shows until the next one, and the last for one sample; `samples` is samples per
//! second, the grid the editor places frames on. A clip lasts until the last thing on it (its last
//! frame plus a sample, its curves' last keys, its events and markers), and at least one sample.
//! Without `loop` it plays once, as a model's clip does.
//!
//! A frame names its image by path and by id (`guid`), and the id wins where the engine's
//! [`AssetIndex`] knows it, so a moved or renamed image is still found. For an image cut into
//! slices it also names the slice by id, as a scene names the slice a sprite draws
//! ([`crate::sprite::sheet`]); a frame naming no slice shows the whole image.
//!
//! Its frames change the `Sprite` of the animator playing it ([`super::frames`]). Its events,
//! curves and sync markers are those of a model's clip ([`crate::model::animation`]): a clip file
//! plays wherever a model's clip does, and a controller's state names it by path and id.
//!
//! # Packed
//!
//! A built game reads the clip's pack entry instead of its JSON ([`pack`]), every number
//! little-endian:
//!
//! - `ABYCLIP\0`, a version and the samples;
//! - the clip, laid out as a model's clip is ([`crate::model::animation`]'s *Layout*);
//! - the frame count, then per frame its time, its image's current path, and its slice: a `u32`
//!   saying whether it names one, then the slice's id as a `u64`;
//! - the orientation track count, then per track its path (laid out as a curve's), its field as a
//!   string (empty for a transform's rotation), whether it is smooth (`u32`), its key count, and
//!   per key its time and quaternion (five `f32`s) and how it continues (`u32`, as a curve's key);
//! - its root motion, as a model's clip's is ([`crate::model::animation`]'s *Layout*).

use bevy_math::Quat;

use super::root::RootCurve;
use super::rotation::{ClipOrientation, OrientationKey};
use crate::asset::index::{AssetIndex, FileId};
use crate::error::{AbyssError, AbyssResult};
use crate::model::animation::{self as clips, Clip, ClipCurve, ClipEvent, ClipMarker, KeyEase};
use crate::sprite::sheet;

/// The extension a clip file has.
pub const EXTENSION: &str = "anim";

/// The key that says a file is a clip file, and which version.
pub const KEY: &str = "abyssClip";

/// The version of a clip file this build writes and reads; a file of any other is refused.
pub const VERSION: u64 = 1;

/// How many samples a second a clip has where its file says none: twelve, as slices dragged
/// together are played.
pub const SAMPLES: f32 = 12.0;

/// The most samples a second a clip may have.
pub const MOST_SAMPLES: f32 = 1000.0;

/// What a clip file's pack entry starts with.
const MAGIC: &[u8; 8] = b"ABYCLIP\0";

/// The version of a clip file's pack entry this build writes and reads; an entry of any other is
/// refused.
const PACKED_VERSION: u32 = 1;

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
    /// What it turns, keyed as whole rotations.
    pub orientations: Vec<ClipOrientation>,
    /// Its sync markers, in the order of their times.
    pub markers: Vec<ClipMarker>,
    /// The root motion of the model's clip it was copied from; none for any other.
    pub root: Option<RootCurve>,
}

impl Default for ClipFile {
    fn default() -> Self {
        Self {
            samples: SAMPLES,
            looped: false,
            frames: Vec::new(),
            events: Vec::new(),
            curves: Vec::new(),
            orientations: Vec::new(),
            markers: Vec::new(),
            root: None,
        }
    }
}

/// Whether `path` names a clip file, by its extension, and not a model's clip:
/// `models/fox.glb#Walk` names one of a model's.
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
            Some(version) if version != VERSION => {
                return Err(invalid(
                    path,
                    format!("is version {version}, and this build reads version {VERSION} alone"),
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
        let orientations = listed("orientations")?
            .iter()
            .map(|track| {
                ClipOrientation::parse(track).ok_or_else(|| {
                    invalid(
                        path,
                        "has orientations that are not keys of a time and a quaternion, how each goes on where it says, and a path where it says one",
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
        let root = match object.get("root") {
            None | Some(serde_json::Value::Null) => None,
            Some(said) => Some(read_root(said).ok_or_else(|| {
                invalid(
                    path,
                    "has root motion that is not keys of a time, a travel of three numbers and a turn, in order",
                )
            })?),
        };

        Ok(Self { samples, looped, frames, events, curves, orientations, markers, root })
    }

    /// How long it is, in seconds: as far as what is on it reaches - its last frame and a sample,
    /// its curves' and orientations' last keys, its events, its markers and its root motion's last
    /// time - and a sample at least.
    #[must_use]
    pub fn duration(&self) -> f32 {
        let sample = 1.0 / self.samples;
        let frames = self.frames.last().map_or(0.0, |last| last.time + sample);
        let curves = self.curves.iter().filter_map(|curve| curve.keys.last()).map(|key| key.time);
        let turns = self.orientations.iter().filter_map(|track| track.keys.last());
        let events = self.events.iter().map(|event| event.time);
        let markers = self.markers.iter().map(|marker| marker.time);
        let root = self.root.iter().filter_map(|root| root.times.last().copied());
        curves
            .chain(turns.map(|key| key.time))
            .chain(events)
            .chain(markers)
            .chain(root)
            .fold(frames.max(sample), f32::max)
    }

    /// The clip it is, called `name`, as the engine plays a model's: no channels, its transforms
    /// keyed whole as tracks and the rest of its curves as values ([`super::tracks::split`]), its
    /// root motion; and beside it the orientations it writes as values. Its frames are played beside
    /// it too ([`super::frames`]).
    #[must_use]
    pub fn to_clip(&self, name: &str) -> (Clip, Vec<ClipOrientation>) {
        let split = super::tracks::split(&self.curves, &self.orientations);
        let clip = Clip {
            name: name.to_owned(),
            duration: self.duration(),
            looped: self.looped,
            channels: Vec::new(),
            events: self.events.clone(),
            curves: split.curves,
            markers: self.markers.clone(),
            root: self.root.clone(),
            tracks: split.tracks,
        };
        (clip, split.orientations)
    }

    /// The file's text: what [`Self::parse`] reads, each key and number as it is held, and nothing
    /// for a list with nothing in it. The editor writes it again its own way.
    #[must_use]
    pub fn to_json(&self) -> String {
        use serde_json::{Map, Value, json};
        let mut file = Map::new();
        file.insert(KEY.to_owned(), json!(VERSION));
        file.insert("samples".to_owned(), number(self.samples));
        file.insert("loop".to_owned(), json!(self.looped));
        let path = |names: &[String]| (!names.is_empty()).then(|| json!(names.join("/")));
        if !self.frames.is_empty() {
            let frames: Vec<Value> = self
                .frames
                .iter()
                .map(|frame| {
                    let mut said = Map::new();
                    said.insert("time".to_owned(), number(frame.time));
                    said.insert("image".to_owned(), json!(frame.image));
                    if let Some(guid) = frame.guid {
                        said.insert("guid".to_owned(), json!(guid.text()));
                    }
                    if let Some(slice) = frame.slice {
                        said.insert("slice".to_owned(), json!(format!("{slice:016x}")));
                    }
                    Value::Object(said)
                })
                .collect();
            file.insert("frames".to_owned(), Value::Array(frames));
        }
        if !self.events.is_empty() {
            let events: Vec<Value> = self
                .events
                .iter()
                .map(|event| {
                    let fields = serde_json::from_str::<Value>(&event.fields)
                        .ok()
                        .filter(Value::is_object)
                        .unwrap_or_else(|| json!({}));
                    json!({ "time": number(event.time), "type": event.kind, "fields": fields })
                })
                .collect();
            file.insert("events".to_owned(), Value::Array(events));
        }
        if !self.curves.is_empty() {
            let curves: Vec<Value> = self
                .curves
                .iter()
                .map(|curve| {
                    let mut said = Map::new();
                    if let Some(path) = path(&curve.path) {
                        said.insert("path".to_owned(), path);
                    }
                    said.insert("field".to_owned(), json!(curve.field));
                    if curve.unit != clips::LengthUnit::Px {
                        said.insert("unit".to_owned(), json!(curve.unit.name()));
                    }
                    if curve.smooth {
                        said.insert("smooth".to_owned(), json!(true));
                    }
                    let keys: Vec<Value> = curve
                        .keys
                        .iter()
                        .map(|key| {
                            let mut said = Map::new();
                            said.insert("time".to_owned(), number(key.time));
                            said.insert("value".to_owned(), number(key.value));
                            if let Some(ease) = key.ease.name() {
                                said.insert("ease".to_owned(), json!(ease));
                            }
                            if let Some(slope) = key.slope_in {
                                said.insert("in".to_owned(), number(slope));
                            }
                            if let Some(slope) = key.slope_out {
                                said.insert("out".to_owned(), number(slope));
                            }
                            Value::Object(said)
                        })
                        .collect();
                    said.insert("keys".to_owned(), Value::Array(keys));
                    Value::Object(said)
                })
                .collect();
            file.insert("curves".to_owned(), Value::Array(curves));
        }
        if !self.orientations.is_empty() {
            let tracks: Vec<Value> = self
                .orientations
                .iter()
                .map(|track| {
                    let mut said = Map::new();
                    if let Some(path) = path(&track.path) {
                        said.insert("path".to_owned(), path);
                    }
                    if let Some(field) = &track.field {
                        said.insert("field".to_owned(), json!(field));
                    }
                    if track.smooth {
                        said.insert("smooth".to_owned(), json!(true));
                    }
                    let keys: Vec<Value> = track
                        .keys
                        .iter()
                        .map(|key| {
                            let mut said = Map::new();
                            said.insert("time".to_owned(), number(key.time));
                            said.insert("rotation".to_owned(), numbers(key.rotation.to_array()));
                            if let Some(ease) = key.ease.name() {
                                said.insert("ease".to_owned(), json!(ease));
                            }
                            Value::Object(said)
                        })
                        .collect();
                    said.insert("keys".to_owned(), Value::Array(keys));
                    Value::Object(said)
                })
                .collect();
            file.insert("orientations".to_owned(), Value::Array(tracks));
        }
        if !self.markers.is_empty() {
            let markers: Vec<Value> = self
                .markers
                .iter()
                .map(|marker| json!({ "time": number(marker.time), "name": marker.name }))
                .collect();
            file.insert("markers".to_owned(), Value::Array(markers));
        }
        if let Some(root) = &self.root {
            let mut said = Map::new();
            if root.from_top {
                said.insert("fromTop".to_owned(), json!(true));
            }
            let keys = root
                .times
                .iter()
                .zip(&root.moves)
                .zip(&root.turns)
                .map(|((&time, moved), &turn)| {
                    json!({ "time": number(time), "move": numbers(moved.to_array()), "turn": number(turn) })
                })
                .collect();
            said.insert("keys".to_owned(), Value::Array(keys));
            file.insert("root".to_owned(), Value::Object(said));
        }
        Value::Object(file).to_string()
    }

    /// Each frame's image by its path now where `index` knows its identity, the piece of a file it
    /// names kept, or as written.
    pub fn place_images(&mut self, index: &AssetIndex) {
        for frame in &mut self.frames {
            frame.image = index.placed(frame.guid, &frame.image);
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

/// `value` as JSON, in the fewest digits that read back as it: `0.1`, where an `f64` of it
/// writes `0.10000000149011612`. Nothing finite is null.
fn number(value: f32) -> serde_json::Value {
    format!("{value}")
        .parse::<f64>()
        .ok()
        .and_then(serde_json::Number::from_f64)
        .map_or(serde_json::Value::Null, serde_json::Value::Number)
}

/// Each of `values` as [`number`] does, in a list.
fn numbers(values: impl IntoIterator<Item = f32>) -> serde_json::Value {
    serde_json::Value::Array(values.into_iter().map(number).collect())
}

/// Root motion as a file says it: `{"fromTop": flag, "keys": [{"time": seconds, "move": [x, y, z],
/// "turn": radians}]}`, a key or more, their times zero or more and in order, each number finite,
/// and `fromTop` where it is said; none for anything else.
fn read_root(said: &serde_json::Value) -> Option<RootCurve> {
    let object = said.as_object()?;
    if object.keys().any(|key| !matches!(key.as_str(), "fromTop" | "keys")) {
        return None;
    }
    let number = |value: &serde_json::Value| {
        value.as_f64().map(|number| number as f32).filter(|number| number.is_finite())
    };
    let from_top = match object.get("fromTop") {
        None => false,
        Some(said) => said.as_bool()?,
    };
    let mut root = RootCurve { times: Vec::new(), moves: Vec::new(), turns: Vec::new(), from_top };
    for key in object.get("keys")?.as_array()? {
        let key = key.as_object()?;
        if key.keys().any(|name| !matches!(name.as_str(), "time" | "move" | "turn")) {
            return None;
        }
        let moved: Vec<f32> =
            key.get("move")?.as_array()?.iter().map(number).collect::<Option<_>>()?;
        let [x, y, z] = moved[..] else {
            return None;
        };
        root.times.push(number(key.get("time")?)?);
        root.moves.push(bevy_math::Vec3::new(x, y, z));
        root.turns.push(number(key.get("turn")?)?);
    }
    let ordered = root.times.first().is_some_and(|&first| first >= 0.0)
        && root.times.windows(2).all(|pair| pair[0] <= pair[1]);
    ordered.then_some(root)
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
    // As the file says it, its curves whole: a built game splits them as it plays them.
    clips::put_clip(
        &mut out,
        &Clip {
            name: String::new(),
            duration: placed.duration(),
            looped: placed.looped,
            channels: Vec::new(),
            events: placed.events.clone(),
            curves: placed.curves.clone(),
            markers: placed.markers.clone(),
            root: None,
            tracks: Vec::new(),
        },
    );
    clips::put_u32(&mut out, placed.frames.len() as u32);
    for frame in &placed.frames {
        out.extend_from_slice(&frame.time.to_le_bytes());
        clips::put_text(&mut out, &frame.image);
        clips::put_u32(&mut out, u32::from(frame.slice.is_some()));
        out.extend_from_slice(&frame.slice.unwrap_or_default().to_le_bytes());
    }
    clips::put_u32(&mut out, placed.orientations.len() as u32);
    for track in &placed.orientations {
        clips::put_path(&mut out, &track.path);
        clips::put_text(&mut out, track.field.as_deref().unwrap_or_default());
        clips::put_u32(&mut out, u32::from(track.smooth));
        clips::put_u32(&mut out, track.keys.len() as u32);
        for key in &track.keys {
            out.extend_from_slice(&key.time.to_le_bytes());
            for part in key.rotation.to_array() {
                out.extend_from_slice(&part.to_le_bytes());
            }
            clips::put_u32(&mut out, key.ease.number());
        }
    }
    clips::put_root(&mut out, placed.root.as_ref());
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
    let mut orientations = Vec::new();
    for _ in 0..reading.count()? {
        let path = reading.path()?;
        let field = reading.text()?;
        let field = (!field.is_empty()).then_some(field);
        let smooth = reading.u32()? != 0;
        let mut keys = Vec::new();
        for _ in 0..reading.count()? {
            let time = reading.f32()?;
            let rotation =
                Quat::from_xyzw(reading.f32()?, reading.f32()?, reading.f32()?, reading.f32()?);
            let ease = reading.u32()?;
            let ease = KeyEase::ALL
                .get(ease as usize)
                .copied()
                .ok_or_else(|| reading.broken(&format!("a key goes on as ease {ease}")))?;
            keys.push(OrientationKey { time, rotation, ease });
        }
        orientations.push(ClipOrientation { path, field, smooth, keys });
    }
    let root = reading.root()?;
    if !reading.done() {
        return Err(reading.broken("it goes on past its root motion"));
    }

    Ok(ClipFile {
        samples,
        looped: clip.looped,
        frames,
        events: clip.events,
        curves: clip.curves,
        orientations,
        markers: clip.markers,
        root,
    })
}

#[cfg(feature = "editor")]
pub mod copied;

#[cfg(test)]
mod tests;
