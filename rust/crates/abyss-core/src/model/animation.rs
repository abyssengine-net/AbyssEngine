//! A model's skins and clips, imported beside its meshes: `<id>.abyanim`.
//!
//! # Read as Bevy's glTF loader reads them
//!
//! Each animation in the file becomes a clip, named as the file names it (`Animation0` where it
//! names none, as the loader labels one; bevy_gltf 0.20.1, `src/label.rs:43-44`), and each
//! channel a curve of its node's translation, rotation or scale, interpolated as the channel
//! says: the curves the loader makes (`src/loader/mod.rs:316-557`). Each skin becomes its joints
//! and their inverse bind matrices, an identity for each where the file gives none
//! (`src/loader/mod.rs:917-939`).
//!
//! # Rotated and scaled with the model
//!
//! The import rotates a model's nodes, not its root, and scales their translations by the Scale
//! Factor ([`super::scene`]). A curve is a node's transform over time, so it is rotated and scaled
//! the same way: a translation becomes `(-x, y, -z)` times the scale, a rotation `(-x, y, -z, w)`,
//! and a cubic curve's tangents follow their values. An inverse bind matrix takes a vertex from
//! the mesh's space into its joint's, and both are rotated and scaled, so it becomes
//! `S C M C S^-1`: the 180-degree rotation about Y on both sides, the scale on the left and its
//! inverse on the right.
//!
//! A channel of a mesh's blend shape weights (glTF's morph target weights, an FBX blend channel's
//! Deform Percent) is a curve of the node's weights, one value per shape in each key, played as
//! Bevy's loader plays one (`src/loader/mod.rs:513-551`): into the node's `MorphWeights`, which
//! the engine keeps matched to its list of shapes ([`crate::shapes`]). It is neither rotated nor
//! scaled, and is left out (and counted) where Import Blend Shapes is off.
//!
//! # A target is a path of names
//!
//! A clip names what it moves by the names of the nodes from the model's root down to it, and a
//! skin names its joints the same way, as Bevy's loader does (`src/loader/mod.rs:283-293` and
//! `:1555-1571`). The root is the entity its prefab's `Animator` is on ([`crate::animation`]), so
//! a path starts below it: below the file's single top node where the prefab makes that node its
//! root, and with that node's name where the prefab keeps its own root above it, as Preserve
//! Hierarchy says. So a clip in one file plays on a model in another whose nodes have the same
//! names: a rig, and its clips exported beside it one file each.
//!
//! # Layout
//!
//! Every number little-endian. A string is its length in bytes, a `u32`, then its UTF-8; a path is
//! how many names it has, a `u32`, then each name.
//!
//! | What | |
//! | :-- | :-- |
//! | `ABYANIM\0`, this layout's version and the importer's | `u32` each |
//! | Whether a node at the file's top was folded into the model's root (`u32`), then its name where one was | |
//! | How many skins, then each: its joints' paths, their inverse bind matrices - sixteen `f32`s each, by column - and the labels of the meshes drawn with it | |
//! | How many clips, then each: its name, its length in seconds, whether it loops (`u32`), its channels, its events, its curves and its sync markers | |
//! | A channel: its target's path, what it moves (`u8`: 0 translation, 1 rotation, 2 scale, 3 blend shapes' weights), how it is interpolated (`u8`: 0 step, 1 linear, 2 cubic spline), how many weights a key holds (`u16`, nothing but for weights), how many keys, each key's time, and its values | |
//! | An event: its time in seconds, its type's name, and its fields as the editor wrote them, JSON | |
//! | A curve: the path of what it writes on, under its animator; the field it writes, `Component.Field`; the unit of a length it writes (`u32`: 0 px, 1 %, 2 vw, 3 vh, 4 vmin, 5 vmax); whether it is smooth (`u32`); how many keys, then each key's time and value, two `f32`s, how it goes on (`u32`: 0 as the curve says, 1 smooth, 2 linear, 3 constant), which of its two slopes are set (`u32`: 1 in, 2 out), and the two, `f32`s, nought for one not set | |
//! | A sync marker: its time in seconds, and its name | |
//! | After the clips, each one's root motion: whether it has any (`u32`), then how many samples, their times, the root's travel at each (three `f32`s) and its turning (one) | |
//!
//! A key's values are three `f32`s for a translation or a scale, four for a rotation, and a weight
//! for each of the mesh's shapes; three times as many for a cubic spline, its in-tangent, value and
//! out-tangent, as glTF keeps them.

use bevy_animation::animation_curves::WeightsCurve;
use bevy_animation::animation_curves::{AnimatableCurve, AnimatedField};
use bevy_animation::gltf_curves::{
    CubicKeyframeCurve, CubicRotationCurve, SteppedKeyframeCurve, WideCubicKeyframeCurve,
    WideLinearKeyframeCurve, WideSteppedKeyframeCurve,
};
use bevy_animation::{AnimationClip, AnimationTargetId, VariableCurve, animated_field};
use bevy_curve::{ConstantCurve, Interval, UnevenSampleAutoCurve};
use bevy_math::{Mat4, Quat, Vec3, Vec4};
use bevy_mesh::skinning::SkinnedMeshInverseBindposes;
use bevy_platform::collections::HashMap;
use bevy_transform::components::Transform;

#[cfg(feature = "editor")]
use super::scene::Description;
#[cfg(feature = "editor")]
use super::source;
use crate::error::{AbyssError, AbyssResult};
#[cfg(feature = "editor")]
use crate::import::{ImportAxes, ModelImport};

/// The extension a model's skins and clips have.
pub const EXTENSION: &str = "abyanim";

/// What the file starts with.
const MAGIC: [u8; 8] = *b"ABYANIM\0";

/// The layout's version: a file of any other is refused, and imported again.
const VERSION: u32 = 1;

/// How a model's clips are imported, besides how its meshes are: which of them loop, and the
/// events on each. Each a clip's own setting in the model's import settings, by its name.
#[derive(Debug, Clone, Default, PartialEq)]
pub struct AnimationImport {
    /// Whether its clips are imported at all. Its skins are, either way: a skin is how its meshes
    /// are drawn.
    pub skip: bool,
    /// The names of the clips that loop. Every other plays once.
    pub looped: Vec<String>,
    /// The events on each clip, by its name.
    pub events: HashMap<String, Vec<ClipEvent>>,
    /// The curves on each clip, by its name.
    pub curves: HashMap<String, Vec<ClipCurve>>,
    /// The sync markers on each clip, by its name.
    pub markers: HashMap<String, Vec<ClipMarker>>,
    /// The bone whose travel and turning a clip's root motion takes out of it, by its path from the
    /// model's root; none for the skeleton's top bone ([`crate::model::root_motion`]).
    pub root_bone: Option<Vec<String>>,
    /// What each clip's root motion takes out of it and gives its animator's entity, by its name;
    /// a clip not here keeps its root bone's motion, as every clip does by default.
    pub root_motion: HashMap<String, RootParts>,
    /// The clips cut from the file's takes, in their order: a take named here is cut into the clips
    /// that name it, and any other is a clip of its own, whole, by its own name.
    pub cuts: Vec<ClipCut>,
}

/// A clip cut from one of a model's takes: what it is called, the take, and where in it it starts
/// and ends, in seconds, each none for the take's own start or end.
#[derive(Debug, Clone, PartialEq)]
pub struct ClipCut {
    /// What the clip is called: what code and a controller's state name it by.
    pub name: String,
    /// The take it is cut from, by the name the file gives it.
    pub take: String,
    /// Where in the take it starts, in seconds; none for the take's start.
    pub from: Option<f32>,
    /// Where in the take it ends, in seconds; none for the take's end.
    pub to: Option<f32>,
}

/// What a clip's root motion takes out of its root bone and gives the entity: each part off stays
/// in the clip, on the bone.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct RootParts {
    /// Its travel along the ground.
    pub moves: bool,
    /// Its turning about the up axis.
    pub turns: bool,
    /// Its rising and falling.
    pub height: bool,
}

impl RootParts {
    /// Whether it takes anything out.
    #[must_use]
    pub fn any(self) -> bool {
        self.moves || self.turns || self.height
    }
}

/// One sync marker on a clip: a moment named for what happens there, `LeftDown`, which a clip
/// faded into lines up with the same moment of the clip it fades from.
#[derive(Debug, Clone, PartialEq)]
pub struct ClipMarker {
    /// When, in seconds from the clip's start.
    pub time: f32,
    /// What it is called; markers of the same name on two clips are the same moment.
    pub name: String,
}

impl ClipMarker {
    /// `{"time": seconds, "name": name}`, the time a number of seconds, zero or more, and the name
    /// some text; anything else none.
    pub(crate) fn parse(value: &serde_json::Value) -> Option<Self> {
        let time = value.get("time")?.as_f64()? as f32;
        let name = value.get("name")?.as_str()?;
        (time.is_finite() && time >= 0.0 && !name.trim().is_empty())
            .then(|| Self { time, name: name.to_owned() })
    }
}

/// One curve on a clip: a field of a component on the animator, `Footing.Plant`, or on something
/// under it its path names - a UI element's `BackgroundColor.a` - written with its value at the
/// clip's time at every frame the clip plays ([`crate::animation`]).
#[derive(Debug, Clone, PartialEq)]
pub struct ClipCurve {
    /// What it writes on: the names from the animator down to it, as a channel names its node; none
    /// for the animator itself.
    pub path: Vec<String>,
    /// The field: the component's name, a dot, and where in it - a field's name in its field table,
    /// or the names down to a number, a color's part, a length or an angle.
    pub field: String,
    /// The unit a length it writes is in.
    pub unit: LengthUnit,
    /// Whether it is smooth between its keys rather than straight, where a key says nothing itself.
    pub smooth: bool,
    /// Its keys, in the order of their times.
    pub keys: Vec<CurveKey>,
}

/// One key of a curve: a time in seconds, the value there, how the curve goes on to the next, and
/// the slopes it comes in and goes out at where they are set.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct CurveKey {
    /// Seconds from the clip's start.
    pub time: f32,
    /// The value.
    pub value: f32,
    /// How the curve goes from it to the next key.
    pub ease: KeyEase,
    /// The slope the curve comes into it at, in the value's units a second, where it is set; the
    /// slope between the keys either side where not.
    pub slope_in: Option<f32>,
    /// The slope the curve leaves it at, as [`Self::slope_in`].
    pub slope_out: Option<f32>,
}

impl CurveKey {
    /// A key that goes on as its curve says, its slopes the curve's own.
    #[must_use]
    pub const fn at(time: f32, value: f32) -> Self {
        Self { time, value, ease: KeyEase::Curve, slope_in: None, slope_out: None }
    }

    /// The key at `time` of `value`, going on as `ease` says, its slopes the curve's own.
    #[must_use]
    pub const fn eased(time: f32, value: f32, ease: KeyEase) -> Self {
        Self { time, value, ease, slope_in: None, slope_out: None }
    }

    /// `{"time": seconds, "value": number, "ease": name, "in": slope, "out": slope, "broken":
    /// flag}`: a time of zero or more and a finite value; the ease, a [`KeyEase`]'s name, the
    /// slopes, finite numbers, and whether an editor moves the two apart, each where it is said.
    /// Anything else none.
    pub(crate) fn parse(said: &serde_json::Value) -> Option<Self> {
        let object = said.as_object()?;
        if object
            .keys()
            .any(|key| !matches!(key.as_str(), "time" | "value" | "ease" | "in" | "out" | "broken"))
        {
            return None;
        }
        let number = |key: &str| match object.get(key) {
            None => Some(None),
            Some(said) => said
                .as_f64()
                .map(|number| number as f32)
                .filter(|number| number.is_finite())
                .map(Some),
        };
        let time = number("time")??;
        let value = number("value")??;
        let ease = match object.get("ease") {
            None => KeyEase::Curve,
            Some(name) => KeyEase::named(name.as_str()?)?,
        };
        if let Some(broken) = object.get("broken") {
            broken.as_bool()?;
        }
        (time >= 0.0).then_some(Self {
            time,
            value,
            ease,
            slope_in: number("in")?,
            slope_out: number("out")?,
        })
    }
}

/// How a curve goes from a key to the next.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum KeyEase {
    /// As its curve says: smooth where the curve is, straight where it is not.
    #[default]
    Curve,
    /// A cubic to the next key, its slope at each of the two the slope between the keys either
    /// side.
    Smooth,
    /// A straight line to the next key.
    Linear,
    /// The key's value held until the next key, which it then jumps to.
    Constant,
}

impl KeyEase {
    /// Every ease, in the order of its number.
    pub const ALL: [Self; 4] = [Self::Curve, Self::Smooth, Self::Linear, Self::Constant];

    /// As a file writes it, after a key's time and value: `smooth`, `linear` or `constant`; none
    /// for a key that goes on as its curve says, which a file writes nothing for.
    #[must_use]
    pub fn name(self) -> Option<&'static str> {
        match self {
            Self::Curve => None,
            Self::Smooth => Some("smooth"),
            Self::Linear => Some("linear"),
            Self::Constant => Some("constant"),
        }
    }

    /// The ease a file names; none for what names none.
    #[must_use]
    pub fn named(name: &str) -> Option<Self> {
        Self::ALL.into_iter().find(|ease| ease.name() == Some(name))
    }

    /// Its number in a packed clip.
    pub(crate) fn number(self) -> u32 {
        Self::ALL.iter().position(|ease| *ease == self).unwrap_or(0) as u32
    }

    /// How a key with this ease goes on, on a curve that is `smooth` or not: as it says, or where
    /// it says nothing, as the curve does.
    #[must_use]
    pub fn or(self, smooth: bool) -> Self {
        match self {
            Self::Curve if smooth => Self::Smooth,
            Self::Curve => Self::Linear,
            ease => ease,
        }
    }
}

/// The names from an animator down to what a curve writes on, as a file says them: names with a `/`
/// between them, none empty; none for the animator itself, said as nothing or not at all. None for
/// anything else.
pub(crate) fn parse_path(said: Option<&serde_json::Value>) -> Option<Vec<String>> {
    let Some(said) = said else {
        return Some(Vec::new());
    };
    let said = said.as_str()?;
    if said.is_empty() {
        return Some(Vec::new());
    }
    let names: Vec<String> = said.split('/').map(str::to_owned).collect();
    (!names.iter().any(String::is_empty)).then_some(names)
}

/// The unit a curve writing a length of Bevy's UI - a `Val` - writes it in: pixels unless it says
/// otherwise, named as CSS names them.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum LengthUnit {
    /// `px`.
    #[default]
    Px,
    /// `%`, of what Bevy measures the length against.
    Percent,
    /// `vw`, a hundredth of the screen's width.
    Vw,
    /// `vh`, a hundredth of its height.
    Vh,
    /// `vmin`, of the shorter of the two.
    VMin,
    /// `vmax`, of the longer.
    VMax,
    /// `em`, the element's font size.
    Em,
    /// `rem`, the root's font size.
    Rem,
}

impl LengthUnit {
    /// Every unit, in the order of its number: a packed clip's numbers kept as units were added.
    pub const ALL: [Self; 8] =
        [Self::Px, Self::Percent, Self::Vw, Self::Vh, Self::VMin, Self::VMax, Self::Em, Self::Rem];

    /// As a file writes it: `px`, `%`, `vw`, `vh`, `vmin`, `vmax`, `em` or `rem`.
    #[must_use]
    pub fn name(self) -> &'static str {
        match self {
            Self::Px => "px",
            Self::Percent => "%",
            Self::Vw => "vw",
            Self::Vh => "vh",
            Self::VMin => "vmin",
            Self::VMax => "vmax",
            Self::Em => "em",
            Self::Rem => "rem",
        }
    }

    /// The unit a file names; none for what names none.
    #[must_use]
    pub fn named(name: &str) -> Option<Self> {
        Self::ALL.into_iter().find(|unit| unit.name() == name)
    }

    /// Its number in a packed clip.
    fn number(self) -> u32 {
        Self::ALL.iter().position(|unit| *unit == self).unwrap_or(0) as u32
    }
}

impl ClipCurve {
    /// `{"path": "Panel/Title", "field": "Component.Field", "unit": "%", "smooth": bool, "keys":
    /// [{"time": seconds, "value": number}, ..]}`: a field with a dot in it, and at least one key,
    /// as [`CurveKey::parse`] reads one; the path, names with a `/` between them and none empty,
    /// and the unit, one [`LengthUnit`] names, where they are said. Anything else none. The keys
    /// are put in the order of their times.
    pub(crate) fn parse(value: &serde_json::Value) -> Option<Self> {
        let field = value.get("field")?.as_str()?;
        let smooth = match value.get("smooth") {
            None => false,
            Some(said) => said.as_bool()?,
        };
        let path = parse_path(value.get("path"))?;
        let unit = match value.get("unit") {
            None => LengthUnit::Px,
            Some(said) => LengthUnit::named(said.as_str()?)?,
        };
        let mut keys = value
            .get("keys")?
            .as_array()?
            .iter()
            .map(CurveKey::parse)
            .collect::<Option<Vec<_>>>()?;
        keys.sort_by(|a, b| a.time.total_cmp(&b.time));
        let named = field
            .split_once('.')
            .is_some_and(|(component, rest)| !component.is_empty() && !rest.is_empty());
        (named && !keys.is_empty()).then(|| Self {
            path,
            field: field.to_owned(),
            unit,
            smooth,
            keys,
        })
    }

    /// How the curve goes on from a key: as the key says, or, where it says nothing, as the curve
    /// does.
    #[must_use]
    pub fn ease_of(&self, key: &CurveKey) -> KeyEase {
        key.ease.or(self.smooth)
    }

    /// The slope the curve has at key `at` where none is set: the slope between the keys either
    /// side of it - at an end, the slope to its one neighbor; nothing for a curve of one key.
    #[must_use]
    pub fn auto_slope(&self, at: usize) -> f32 {
        let keys = &self.keys;
        if keys.len() < 2 || at >= keys.len() {
            return 0.0;
        }
        let (a, b) = (keys[at.saturating_sub(1)], keys[(at + 1).min(keys.len() - 1)]);
        if b.time > a.time { (b.value - a.value) / (b.time - a.time) } else { 0.0 }
    }

    /// The curve's value at `time`: its first key's before it and its last's after it, and between
    /// two keys as the first of them goes on ([`Self::ease_of`]): its value held, a straight line,
    /// or a cubic through them, leaving the first at its slope out and coming into the second at
    /// its slope in - each where it is set, its [`Self::auto_slope`] where not.
    #[must_use]
    pub fn sample(&self, time: f32) -> f32 {
        let keys = &self.keys;
        let (Some(first), Some(last)) = (keys.first(), keys.last()) else {
            return 0.0;
        };
        if time <= first.time {
            return first.value;
        }
        if time >= last.time {
            return last.value;
        }

        let at = keys.partition_point(|key| key.time <= time).saturating_sub(1);
        let (from, to) = (keys[at], keys[at + 1]);
        let ((t0, v0), (t1, v1)) = ((from.time, from.value), (to.time, to.value));
        let span = t1 - t0;
        if span <= 0.0 {
            return v1;
        }
        let s = (time - t0) / span;
        match self.ease_of(&from) {
            KeyEase::Constant => return v0,
            KeyEase::Linear | KeyEase::Curve => return v0 + ((v1 - v0) * s),
            KeyEase::Smooth => {}
        }

        let m0 = from.slope_out.unwrap_or_else(|| self.auto_slope(at));
        let m1 = to.slope_in.unwrap_or_else(|| self.auto_slope(at + 1));
        let (s2, s3) = (s * s, s * s * s);
        (((2.0 * s3) - (3.0 * s2) + 1.0) * v0)
            + ((s3 - (2.0 * s2) + s) * span * m0)
            + (((-2.0 * s3) + (3.0 * s2)) * v1)
            + ((s3 - s2) * span * m1)
    }
}

/// One event on a clip's timeline: a struct of a game's, fired as the clip passes `time`.
#[derive(Debug, Clone, PartialEq)]
pub struct ClipEvent {
    /// When, in seconds from the clip's start.
    pub time: f32,
    /// The name its type was registered by: `Footstep`.
    pub kind: String,
    /// Its fields as the editor wrote them, a JSON object the engine keeps and never reads: a game
    /// makes its struct of them.
    pub fields: String,
}

impl AnimationImport {
    /// What the editor sends: `{"import": false}` to leave the clips out, `"loop": [names]`,
    /// `"events": {clip: [{"time": seconds, "type": name, "fields": {..}}]}` and `"curves": {clip:
    /// [{"field": "Component.Field", "smooth": bool, "keys": [{"time": seconds, "value":
    /// number}]}]}` and `"markers": {clip: [{"time": seconds, "name": name}]}`; nothing at all for
    /// the defaults, every clip imported to play once, with no events, curves or markers.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImportSettings`] for text that is not that.
    pub fn parse(json: Option<&str>) -> AbyssResult<Self> {
        let Some(json) = json.filter(|json| !json.trim().is_empty()) else {
            return Ok(Self::default());
        };

        let refused = |why: &str| {
            AbyssError::InvalidImportSettings(format!("a model's clip settings {why}: {json}"))
        };
        let value: serde_json::Value =
            serde_json::from_str(json).map_err(|error| refused(&error.to_string()))?;
        let object = value.as_object().ok_or_else(|| refused("are not an object"))?;

        let skip = match object.get("import") {
            None => false,
            Some(serde_json::Value::Bool(import)) => !import,
            Some(_) => {
                return Err(refused("say whether to import with something not true or false"));
            }
        };
        let looped = match object.get("loop") {
            None => Vec::new(),
            Some(serde_json::Value::Array(names)) => names
                .iter()
                .map(|name| name.as_str().map(ToOwned::to_owned))
                .collect::<Option<Vec<String>>>()
                .ok_or_else(|| refused("name a clip that loops with something not text"))?,
            Some(_) => return Err(refused("list the clips that loop as something not a list")),
        };

        let mut events = HashMap::default();
        match object.get("events") {
            None => {}
            Some(serde_json::Value::Object(clips)) => {
                for (clip, listed) in clips {
                    let listed = listed
                        .as_array()
                        .ok_or_else(|| refused("list a clip's events as something not a list"))?;
                    let mut on: Vec<ClipEvent> = listed
                        .iter()
                        .map(|event| {
                            ClipEvent::parse(event).ok_or_else(|| {
                                refused("have an event that is not a time, a type and fields")
                            })
                        })
                        .collect::<AbyssResult<_>>()?;
                    on.sort_by(|a, b| a.time.total_cmp(&b.time));
                    events.insert(clip.clone(), on);
                }
            }
            Some(_) => return Err(refused("keep the clips' events as something not an object")),
        }

        let mut curves = HashMap::default();
        match object.get("curves") {
            None => {}
            Some(serde_json::Value::Object(clips)) => {
                for (clip, listed) in clips {
                    let listed = listed
                        .as_array()
                        .ok_or_else(|| refused("list a clip's curves as something not a list"))?;
                    let on: Vec<ClipCurve> = listed
                        .iter()
                        .map(|curve| {
                            ClipCurve::parse(curve).ok_or_else(|| {
                                refused(
                                    "have a curve that is not a field and keys of times and values",
                                )
                            })
                        })
                        .collect::<AbyssResult<_>>()?;
                    curves.insert(clip.clone(), on);
                }
            }
            Some(_) => return Err(refused("keep the clips' curves as something not an object")),
        }

        let mut markers = HashMap::default();
        match object.get("markers") {
            None => {}
            Some(serde_json::Value::Object(clips)) => {
                for (clip, listed) in clips {
                    let listed = listed
                        .as_array()
                        .ok_or_else(|| refused("list a clip's markers as something not a list"))?;
                    let mut on: Vec<ClipMarker> = listed
                        .iter()
                        .map(|marker| {
                            ClipMarker::parse(marker).ok_or_else(|| {
                                refused("have a sync marker that is not a time and a name")
                            })
                        })
                        .collect::<AbyssResult<_>>()?;
                    on.sort_by(|a, b| a.time.total_cmp(&b.time));
                    markers.insert(clip.clone(), on);
                }
            }
            Some(_) => return Err(refused("keep the clips' markers as something not an object")),
        }

        let root_bone = match object.get("rootBone") {
            None => None,
            Some(serde_json::Value::Array(names)) => Some(
                names
                    .iter()
                    .map(|name| name.as_str().map(ToOwned::to_owned))
                    .collect::<Option<Vec<String>>>()
                    .ok_or_else(|| refused("name the root bone's path with something not text"))?,
            ),
            Some(_) => return Err(refused("give the root bone as something not a path of names")),
        };

        let mut root_motion = HashMap::default();
        match object.get("rootMotion") {
            None => {}
            Some(serde_json::Value::Object(clips)) => {
                for (clip, parts) in clips {
                    let part = |name: &str| match parts.get(name) {
                        None => Ok(false),
                        Some(serde_json::Value::Bool(on)) => Ok(*on),
                        Some(_) => Err(refused(
                            "say a part of a clip's root motion with something not true or false",
                        )),
                    };
                    let parts = RootParts {
                        moves: part("moves")?,
                        turns: part("turns")?,
                        height: part("height")?,
                    };
                    if parts.any() {
                        root_motion.insert(clip.clone(), parts);
                    }
                }
            }
            Some(_) => {
                return Err(refused("keep the clips' root motion as something not an object"));
            }
        }

        let cuts = match object.get("clips") {
            None => Vec::new(),
            Some(serde_json::Value::Array(listed)) => listed
                .iter()
                .map(|cut| {
                    let text = |key: &str| {
                        cut.get(key)
                            .and_then(serde_json::Value::as_str)
                            .filter(|text| !text.is_empty())
                    };
                    let time = |key: &str| match cut.get(key) {
                        None | Some(serde_json::Value::Null) => Ok(None),
                        Some(value) => value
                            .as_f64()
                            .map(|time| time as f32)
                            .filter(|time| time.is_finite() && *time >= 0.0)
                            .map(Some)
                            .ok_or_else(|| {
                                refused("give where a clip starts or ends as something not a time")
                            }),
                    };
                    Ok(ClipCut {
                        name: text("name")
                            .ok_or_else(|| refused("give a clip no name"))?
                            .to_owned(),
                        take: text("take")
                            .ok_or_else(|| refused("cut a clip from no take"))?
                            .to_owned(),
                        from: time("from")?,
                        to: time("to")?,
                    })
                })
                .collect::<AbyssResult<Vec<_>>>()?,
            Some(_) => return Err(refused("list the clips as something not a list")),
        };

        Ok(Self { skip, looped, events, curves, markers, root_bone, root_motion, cuts })
    }
}

impl ClipEvent {
    /// `{"time": seconds, "type": name, "fields": {..}}`, the time a number of seconds, zero or
    /// more, the type a name, and the fields an object; anything else none.
    pub(crate) fn parse(value: &serde_json::Value) -> Option<Self> {
        let time = value.get("time")?.as_f64()? as f32;
        let kind = value.get("type")?.as_str()?;
        let fields = value.get("fields").cloned().unwrap_or_else(|| serde_json::json!({}));
        (time.is_finite() && time >= 0.0 && !kind.is_empty() && fields.is_object()).then(|| Self {
            time,
            kind: kind.to_owned(),
            fields: fields.to_string(),
        })
    }
}

/// A model's skins and clips.
#[derive(Debug, Clone, Default, PartialEq)]
pub struct AnimationFile {
    /// The name of the one node at the file's top, where it was folded into the model's root: what
    /// a channel of no path, the root's, moved in the file, by which it lands on a bone of that
    /// name in a model whose top was kept ([`fit`]). None where the hierarchy was kept.
    pub top: Option<String>,
    /// Its skins, in the file's order.
    pub skins: Vec<Skin>,
    /// Its clips, in the file's order.
    pub clips: Vec<Clip>,
}

/// One skin: the joints a mesh drawn with it bends by.
#[derive(Debug, Clone, PartialEq)]
pub struct Skin {
    /// Each joint, by the names of the nodes from the model's root down to it.
    pub joints: Vec<Vec<String>>,
    /// Each joint's inverse bind matrix, by column, turned and scaled with the model.
    pub inverse_binds: Vec<[f32; 16]>,
    /// The meshes drawn with it, by their labels: `Mesh0/Primitive0`.
    pub meshes: Vec<String>,
}

/// One clip: what each node it moves does over its length.
#[derive(Debug, Clone, PartialEq)]
pub struct Clip {
    /// What the file calls it, or `Animation0`.
    pub name: String,
    /// How long it is, in seconds: its last key.
    pub duration: f32,
    /// Whether it loops when nothing says otherwise.
    pub looped: bool,
    /// What it moves.
    pub channels: Vec<Channel>,
    /// What it fires as it passes, in the order of their times.
    pub events: Vec<ClipEvent>,
    /// The fields it writes as it plays.
    pub curves: Vec<ClipCurve>,
    /// Its sync markers, in the order of their times.
    pub markers: Vec<ClipMarker>,
    /// The travel and the turning its import took out of its root bone, where its root motion is
    /// on; see [`crate::animation::root`].
    pub root: Option<crate::animation::root::RootCurve>,
    /// What a clip file keys of its objects' transforms whole, played as its channels are; none for a
    /// model's clip, whose channels are its own. See [`crate::animation::tracks`].
    pub tracks: Vec<crate::animation::tracks::Track>,
}

/// One channel of a clip: one property of one node, over time.
#[derive(Debug, Clone, PartialEq)]
pub struct Channel {
    /// The node, by the names from the model's root down to it.
    pub target: Vec<String>,
    /// Which of its transform's parts it moves.
    pub property: Property,
    /// How it moves between keys.
    pub interpolation: Interpolation,
    /// When each key is, in seconds.
    pub times: Vec<f32>,
    /// Each key's values, one after another; see the module's *Layout*.
    pub values: Vec<f32>,
}

/// Which part of a node's transform a channel moves, or its mesh's blend shapes' weights.
#[repr(u8)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Property {
    /// Where it is.
    Translation = 0,
    /// How it is turned.
    Rotation = 1,
    /// How it is scaled.
    Scale = 2,
    /// How much of each of its mesh's blend shapes it is drawn with.
    Weights = 3,
}

impl Property {
    /// How many numbers one of its values is; none for weights, as many as the mesh has shapes,
    /// which a channel says ([`Channel::width`]).
    pub const fn width(self) -> usize {
        match self {
            Self::Rotation => 4,
            Self::Translation | Self::Scale => 3,
            Self::Weights => 0,
        }
    }
}

/// How a channel moves between its keys, as glTF names it.
#[repr(u8)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Interpolation {
    /// It holds each key's value until the next.
    Step = 0,
    /// Straight from each key to the next: a rotation the short way round.
    Linear = 1,
    /// Along a curve its tangents shape.
    CubicSpline = 2,
}

/// What an import of a model's animation made, for its description: each clip's name, length and
/// how much of it there is, each skin's joints, and how many channels were left out.
#[derive(Debug, Clone, Default, PartialEq)]
pub struct Imported {
    /// The file's skins and clips.
    pub file: AnimationFile,
    /// How many channels moved blend shapes' weights that Import Blend Shapes left out.
    pub morph_channels: u32,
    /// How many channels moved a node outside the scene the prefab is made of.
    pub stray_channels: u32,
    /// The bone a clip's root motion is taken from: the one the settings name, or the skeleton's
    /// top bone.
    pub root_bone: Option<Vec<String>>,
    /// Each clip's root bone's travel from its first frame to its last and its turning, in the
    /// order of the clips, taken out or not; none for a clip that moves no root bone.
    pub roots: Vec<Option<([f32; 3], f32)>>,
    /// The file's takes, in its order.
    pub takes: Vec<super::scene::TakeEntry>,
    /// Each clip's take, by its name, and where in it it starts and ends, in seconds, in the order
    /// of the clips.
    pub cuts: Vec<(String, f32, f32)>,
}

/// The skins and clips a reader handed over, as `wanted` and `settings` say: each node they move
/// named by its path from the model's root ([`paths`]), turned and scaled with the model, and each
/// clip given its settings - whether it loops, its events, curves and sync markers - by its name.
#[cfg(feature = "editor")]
pub(crate) fn assemble(
    described: &Description,
    skins: &[source::Skin],
    clips: &[source::Clip],
    morph_channels: u32,
    wanted: &ModelImport,
    settings: &AnimationImport,
) -> Imported {
    let paths = paths(described, wanted.preserve_hierarchy);
    let convert = wanted.axes == ImportAxes::Convert;
    let scale = wanted.scale;

    let mut imported = Imported { morph_channels, ..Imported::default() };
    if !wanted.preserve_hierarchy && described.roots.len() == 1 {
        imported.file.top = Some(described.nodes[described.roots[0]].name.clone());
    }

    // `S C M C S^-1`; see the module's notes.
    let turn = if convert { Mat4::from_scale(Vec3::new(-1.0, 1.0, -1.0)) } else { Mat4::IDENTITY };
    let (scaled, unscaled) =
        (Mat4::from_scale(Vec3::splat(scale)), Mat4::from_scale(Vec3::splat(1.0 / scale)));

    for skin in skins {
        imported.file.skins.push(Skin {
            joints: skin
                .joints
                .iter()
                .map(|joint| paths.get(joint).cloned().unwrap_or_default())
                .collect(),
            inverse_binds: skin
                .inverse_binds
                .iter()
                .map(|matrix| (scaled * turn * *matrix * turn * unscaled).to_cols_array())
                .collect(),
            meshes: skin.meshes.clone(),
        });
    }

    if settings.skip {
        return imported;
    }

    // What a camera's node is turned by, and each of its children turned back by, as the node and
    // they are where they stand: see `scene::camera_turns`.
    // The bone whose motion a clip's root motion is, and every node as it stands: see
    // `super::root_motion`.
    let moving: Vec<Vec<String>> = clips
        .iter()
        .flat_map(|clip| clip.channels.iter())
        .filter(|channel| {
            super::root_motion::changes(channel.property, channel.interpolation, &channel.values)
        })
        .filter_map(|channel| paths.get(&channel.node).cloned())
        .collect();
    // A file of clips alone, with no mesh and no skin, names its skeleton by the nodes its clips
    // move; a model of meshes with no skin, a door on its hinge, has no root bone unless named.
    let animated = || {
        clips
            .iter()
            .flat_map(|clip| clip.channels.iter())
            .filter(|channel| channel.property != Property::Weights)
            .filter_map(|channel| paths.get(&channel.node).cloned())
    };
    let root_bone = settings.root_bone.clone().or_else(|| {
        let joints: Vec<Vec<String>> =
            if imported.file.skins.is_empty() && described.meshes.is_empty() {
                animated().collect()
            } else {
                imported.file.skins.iter().flat_map(|skin| skin.joints.iter().cloned()).collect()
            };
        super::root_motion::top_bone(joints, &moving)
    });
    let rest: HashMap<Vec<String>, super::root_motion::Rest> = paths
        .iter()
        .map(|(&node, path)| {
            let node = &described.nodes[node];
            (
                path.clone(),
                super::root_motion::Rest {
                    translation: Vec3::from_array(node.translation),
                    rotation: Quat::from_array(node.rotation),
                    scale: Vec3::from_array(node.scale),
                },
            )
        })
        .collect();

    let turns: HashMap<usize, Quat> =
        super::scene::camera_turns(described, wanted).into_iter().collect();
    let mut backs: HashMap<usize, Quat> = HashMap::default();
    for (&at, turn) in &turns {
        for &child in &described.nodes[at].children {
            backs.insert(child, turn.inverse());
        }
    }

    for read in clips {
        let mut clip = Clip {
            looped: false,
            events: Vec::new(),
            curves: Vec::new(),
            markers: Vec::new(),
            name: read.name.clone(),
            duration: 0.0,
            channels: Vec::new(),
            root: None,
            tracks: Vec::new(),
        };

        for channel in &read.channels {
            let Some(target) = paths.get(&channel.node) else {
                imported.stray_channels += 1;
                continue;
            };
            if channel.times.is_empty() {
                continue;
            }

            let mut values: Vec<f32> = match channel.property {
                Property::Translation => channel
                    .values
                    .as_chunks::<3>()
                    .0
                    .iter()
                    .flat_map(|&[x, y, z]| {
                        let [x, y, z] = [x * scale, y * scale, z * scale];
                        if convert { [-x, y, -z] } else { [x, y, z] }
                    })
                    .collect(),
                Property::Rotation => channel
                    .values
                    .as_chunks::<4>()
                    .0
                    .iter()
                    .flat_map(|&[x, y, z, w]| if convert { [-x, y, -z, w] } else { [x, y, z, w] })
                    .collect(),
                Property::Scale => channel.values.clone(),
                Property::Weights if !wanted.blend_shapes => {
                    imported.morph_channels += 1;
                    continue;
                }
                Property::Weights => channel.values.clone(),
            };
            turn_keys(
                &mut values,
                channel.property,
                turns.get(&channel.node),
                backs.get(&channel.node),
            );

            let width = match channel.property {
                Property::Weights => {
                    weights_width(values.len(), channel.times.len(), channel.interpolation)
                }
                property => property.width(),
            };
            let per_key =
                width * if channel.interpolation == Interpolation::CubicSpline { 3 } else { 1 };
            if width == 0
                || values.len() != channel.times.len() * per_key
                || channel.values.len() != values.len()
            {
                continue;
            }

            clip.duration = clip.duration.max(channel.times.iter().copied().fold(0.0, f32::max));
            clip.channels.push(Channel {
                target: target.clone(),
                property: channel.property,
                interpolation: channel.interpolation,
                times: channel.times.clone(),
                values,
            });
        }

        // The take whole, as one clip by its name, or cut into the clips its settings name it in.
        let whole = clip;
        let rate = read.rate.unwrap_or_else(|| rate_of_keys(&whole.channels));
        imported.takes.push(super::scene::TakeEntry {
            name: whole.name.clone(),
            duration: whole.duration,
            rate,
        });
        let pieces: Vec<(String, f32, f32)> =
            match settings.cuts.iter().filter(|cut| cut.take == whole.name).collect::<Vec<_>>() {
                cuts if cuts.is_empty() => vec![(whole.name.clone(), 0.0, whole.duration)],
                cuts => cuts
                    .into_iter()
                    .map(|cut| {
                        let from = cut.from.unwrap_or(0.0).clamp(0.0, whole.duration);
                        let to = cut.to.unwrap_or(whole.duration).clamp(from, whole.duration);
                        (cut.name.clone(), from, to)
                    })
                    .collect(),
            };
        for (name, from, to) in pieces {
            let whole_take = from <= 0.0 && to >= whole.duration;
            let mut clip = Clip {
                looped: settings.looped.contains(&name),
                events: settings.events.get(&name).cloned().unwrap_or_default(),
                curves: settings.curves.get(&name).cloned().unwrap_or_default(),
                markers: settings.markers.get(&name).cloned().unwrap_or_default(),
                name,
                duration: if whole_take { whole.duration } else { to - from },
                channels: if whole_take {
                    whole.channels.clone()
                } else {
                    super::cut::cut(&whole.channels, from, to)
                },
                root: None,
                tracks: Vec::new(),
            };
            imported.cuts.push((whole.name.clone(), from, to));
            finish_clip(&mut imported, &mut clip, root_bone.as_deref(), &rest, settings);
            imported.file.clips.push(clip);
        }
    }

    imported.root_bone = root_bone;
    imported
}

/// How many frames a second a take's keys say it was made at: one over the shortest time between
/// two of a channel's keys, rounded, up to 240, where they are ten a second or more, as a take
/// baked at its frames has them; 30 for a take keyed by hand, its keys further apart, or of no such
/// keys.
#[cfg(feature = "editor")]
fn rate_of_keys(channels: &[Channel]) -> f32 {
    let shortest = channels
        .iter()
        .flat_map(|channel| channel.times.windows(2).map(|pair| pair[1] - pair[0]))
        .filter(|gap| *gap > 1e-4)
        .fold(f32::INFINITY, f32::min);
    let rate = (1.0 / shortest).round();
    if rate.is_finite() && rate >= 10.0 { rate.min(240.0) } else { 30.0 }
}

/// A clip's root motion, as its settings say: what it would take measured, taken or not, and what
/// its settings ask for taken out of its root bone.
#[cfg(feature = "editor")]
fn finish_clip(
    imported: &mut Imported,
    clip: &mut Clip,
    root_bone: Option<&[String]>,
    rest: &HashMap<Vec<String>, super::root_motion::Rest>,
    settings: &AnimationImport,
) {
    // What its root motion would take, said whether it is taken or not.
    let all = RootParts { moves: true, turns: true, height: true };
    let measured = root_bone.and_then(|bone| {
        let curve = super::root_motion::extract(&mut clip.clone(), bone, rest, all)?;
        let travel = curve.moves.last()?.to_array();
        Some((travel, *curve.turns.last()?))
    });
    imported.roots.push(measured);

    if let Some(parts) = settings.root_motion.get(&clip.name).copied()
        && let Some(bone) = root_bone
    {
        clip.root = super::root_motion::extract(clip, bone, rest, parts);
    }
}

/// A channel's keys, tangents with them, turned as its node is where it is a camera's (`turn`, on
/// the right of each rotation) or a child of one (`back`, on the left of each rotation and
/// translation).
#[cfg(feature = "editor")]
fn turn_keys(values: &mut [f32], property: Property, turn: Option<&Quat>, back: Option<&Quat>) {
    match property {
        Property::Rotation => {
            for value in values.as_chunks_mut::<4>().0 {
                let mut rotation = Quat::from_array(*value);
                if let Some(turn) = turn {
                    rotation *= *turn;
                }
                if let Some(back) = back {
                    rotation = *back * rotation;
                }
                *value = rotation.to_array();
            }
        }
        Property::Translation => {
            if let Some(back) = back {
                for value in values.as_chunks_mut::<3>().0 {
                    *value = (*back * Vec3::from_array(*value)).to_array();
                }
            }
        }
        Property::Scale | Property::Weights => {}
    }
}

/// How many weights each key of a channel of blend shapes' weights holds: its values over its keys,
/// three of each for a cubic spline; none where they do not divide, or are more than Bevy draws.
pub(crate) fn weights_width(values: usize, keys: usize, interpolation: Interpolation) -> usize {
    let per = keys * if interpolation == Interpolation::CubicSpline { 3 } else { 1 };
    match values.checked_div(per) {
        Some(width) if width * per == values && width <= bevy_mesh::morph::MAX_MORPH_WEIGHTS => {
            width
        }
        _ => 0,
    }
}

/// Each node of the model under its top, by the names from the prefab's root down to it; see the
/// module's *A target is a path of names*.
#[cfg(feature = "editor")]
fn paths(described: &Description, preserve_hierarchy: bool) -> HashMap<usize, Vec<String>> {
    let mut paths = HashMap::default();
    let collapsed = !preserve_hierarchy && described.roots.len() == 1;
    let mut waiting: Vec<(usize, Vec<String>)> = described
        .roots
        .iter()
        .map(|&root| {
            let path =
                if collapsed { Vec::new() } else { vec![described.nodes[root].name.clone()] };
            (root, path)
        })
        .collect();

    // A node reached twice is refused by the reader before this is read; see `super::gltf`.
    while let Some((node, path)) = waiting.pop() {
        for &child in &described.nodes[node].children {
            let mut below = path.clone();
            below.push(described.nodes[child].name.clone());
            waiting.push((child, below));
        }
        paths.insert(node, path);
    }

    paths
}

/// Each node's path of names below the prefab's root ([`paths`]), by its place in the file: what
/// the description lists, for the editor to name a clip's bones by. A node no root reaches is none.
#[cfg(feature = "editor")]
pub(crate) fn node_paths(described: &Description, preserve_hierarchy: bool) -> Vec<Vec<String>> {
    let mut found = paths(described, preserve_hierarchy);
    (0..described.nodes.len()).map(|node| found.remove(&node).unwrap_or_default()).collect()
}

/// What a target's path is to Bevy: the id its curves are kept under, as the loader makes one.
pub fn target_id(path: &[String]) -> AnimationTargetId {
    AnimationTargetId::from_iter(path)
}

/// Where each of a clip's channel paths lands on a skeleton: the bone of its path where the
/// skeleton has one; else the bone whose path is the channel's with nodes at its top added or taken
/// away; else the bone of its name, where the skeleton has only one bone and the clip only one
/// channel of that name. So a clip of a file whose lone top node was folded into the model,
/// `Dino_Center/Spine1`, moves a model of the same skeleton whose top was kept,
/// `Root/Dino_Center/Spine1`, and the other way about, and a skeleton under a top named otherwise
/// is found by its bones' names. The model's root, a path of no names, lands on a root of none.
///
/// Returns, for each of `paths`, the bone it lands on by its place in `rig`; none where it lands
/// nowhere - no bone of its name, or none decided: two bones named alike whose paths are not the
/// channel's, the right foot for a skeleton's one left foot.
pub fn fit(paths: &[Vec<String>], rig: &[Vec<String>]) -> Vec<Option<usize>> {
    let mut held: HashMap<&[String], usize> = HashMap::default();
    for (at, path) in rig.iter().enumerate() {
        held.entry(path.as_slice()).or_insert(at);
    }
    let mut named: HashMap<&str, Vec<usize>> = HashMap::default();
    for (at, path) in rig.iter().enumerate() {
        if let Some(last) = path.last() {
            named.entry(last.as_str()).or_default().push(at);
        }
    }
    let mut channels_named: HashMap<&str, usize> = HashMap::default();
    for last in paths.iter().filter_map(|path| path.last()) {
        *channels_named.entry(last.as_str()).or_default() += 1;
    }

    let mut landed = Vec::with_capacity(paths.len());
    for path in paths {
        if let Some(&same) = held.get(path.as_slice()) {
            landed.push(Some(same));
            continue;
        }
        let Some(last) = path.last() else {
            landed.push(None);
            continue;
        };

        let bones = named.get(last.as_str()).map_or(&[][..], Vec::as_slice);

        // A bone whose path ends as the channel's, or the channel's as its: the same below the top.
        let mut whole: Option<usize> = None;
        let mut tied = false;
        for &bone in bones {
            let shorter = rig[bone].len().min(path.len());
            if rig[bone].iter().rev().zip(path.iter().rev()).take(shorter).all(|(a, b)| a == b) {
                tied |= whole.is_some();
                whole = Some(bone);
            }
        }

        landed.push(match (whole, bones) {
            (Some(bone), _) if !tied => Some(bone),
            (None, &[bone]) if channels_named.get(last.as_str()) == Some(&1) => Some(bone),
            _ => None,
        });
    }

    landed
}

impl Clip {
    /// The clip as Bevy plays it: a curve for each channel, made as Bevy's glTF loader makes it,
    /// and for each track.
    pub fn to_bevy(&self) -> AnimationClip {
        let mut clip = AnimationClip::default();
        for channel in &self.channels {
            if let Some(curve) = channel.curve() {
                clip.add_variable_curve_to_target(target_id(&channel.target), curve);
            }
        }
        for track in &self.tracks {
            clip.add_variable_curve_to_target(target_id(&track.path), track.curve());
        }
        clip.set_duration(self.duration);
        clip
    }

    /// The clip as an additive layer lays it on: each channel's movement away from its own first
    /// key - a translation's and a scale's less the first's, a rotation turned back by the first's
    /// from the side Bevy adds one on (bevy_animation 0.20.1, `src/animatable.rs:182-195`) - so
    /// that laid over its own first frame it is itself; and each track so ([`Track::relative`]).
    /// Its events, curves and markers are as they were.
    ///
    /// [`Track::relative`]: crate::animation::tracks::Track::relative
    pub fn relative(&self) -> Clip {
        let mut relative = self.clone();
        for channel in &mut relative.channels {
            channel.make_relative();
        }
        for track in &mut relative.tracks {
            *track = track.relative();
        }
        relative
    }
}

impl Channel {
    /// Each of its keys made its movement away from the first; see [`Clip::relative`]. A smooth
    /// channel's tangents, which are changes already, are only turned with its rotations.
    fn make_relative(&mut self) {
        let cubic = self.interpolation == Interpolation::CubicSpline;
        // A smooth channel's keys are each its tangent in, its value and its tangent out.
        let is_value = |at: usize| !cubic || at % 3 == 1;
        match self.property {
            Property::Translation | Property::Scale => {
                let first = if cubic { 1 } else { 0 };
                let Some(&[x, y, z]) = self.values.as_chunks::<3>().0.get(first) else {
                    return;
                };
                for (at, value) in self.values.as_chunks_mut::<3>().0.iter_mut().enumerate() {
                    if is_value(at) {
                        *value = [value[0] - x, value[1] - y, value[2] - z];
                    }
                }
            }
            Property::Rotation => {
                let first = if cubic { 1 } else { 0 };
                let Some(&first) = self.values.as_chunks::<4>().0.get(first) else {
                    return;
                };
                let back = Quat::from_array(first).normalize().inverse();
                for (at, value) in self.values.as_chunks_mut::<4>().0.iter_mut().enumerate() {
                    let turned = Quat::from_array(*value) * back;
                    *value = if is_value(at) { turned.normalize() } else { turned }.to_array();
                }
            }
            Property::Weights => {
                let width = self.width();
                if width == 0 {
                    return;
                }
                let start = if cubic { width } else { 0 };
                let Some(first) = self.values.get(start..start + width).map(<[f32]>::to_vec) else {
                    return;
                };
                for (at, key) in self.values.chunks_exact_mut(width).enumerate() {
                    if is_value(at) {
                        for (weight, first) in key.iter_mut().zip(&first) {
                            *weight -= first;
                        }
                    }
                }
            }
        }
    }

    /// How many numbers one of its values is: as its property says, and for blend shapes' weights
    /// as many as its keys hold; see [`weights_width`].
    pub fn width(&self) -> usize {
        match self.property {
            Property::Weights => {
                weights_width(self.values.len(), self.times.len(), self.interpolation)
            }
            property => property.width(),
        }
    }

    /// The channel as one of Bevy's curves, as the loader makes it (bevy_gltf 0.20.1,
    /// `src/loader/mod.rs:340-485`): a constant for one key, and otherwise by its interpolation;
    /// none for keys Bevy's curves refuse, out of order or repeated.
    fn curve(&self) -> Option<VariableCurve> {
        let vec3s = || self.values.as_chunks::<3>().0.iter().map(|&value| Vec3::from_array(value));
        match self.property {
            Property::Weights => self.weights_curve(),
            Property::Translation => {
                self.vec3_curve(animated_field!(Transform::translation), vec3s())
            }
            Property::Scale => self.vec3_curve(animated_field!(Transform::scale), vec3s()),
            Property::Rotation => {
                let property = animated_field!(Transform::rotation);
                let quats =
                    self.values.as_chunks::<4>().0.iter().map(|&value| Quat::from_array(value));
                if self.times.len() == 1 {
                    let only = quats.into_iter().nth(
                        if self.interpolation == Interpolation::CubicSpline { 1 } else { 0 },
                    )?;
                    return Some(VariableCurve::new(AnimatableCurve::new(
                        property,
                        ConstantCurve::new(Interval::EVERYWHERE, only),
                    )));
                }
                let times = self.times.iter().copied();
                match self.interpolation {
                    Interpolation::Linear => UnevenSampleAutoCurve::new(times.zip(quats))
                        .ok()
                        .map(|curve| VariableCurve::new(AnimatableCurve::new(property, curve))),
                    Interpolation::Step => SteppedKeyframeCurve::new(times.zip(quats))
                        .ok()
                        .map(|curve| VariableCurve::new(AnimatableCurve::new(property, curve))),
                    Interpolation::CubicSpline => CubicRotationCurve::new(
                        times,
                        self.values.as_chunks::<4>().0.iter().map(|&value| Vec4::from_array(value)),
                    )
                    .ok()
                    .map(|curve| VariableCurve::new(AnimatableCurve::new(property, curve))),
                }
            }
        }
    }

    /// A curve of blend shapes' weights, as the loader makes one (`src/loader/mod.rs:508-546`).
    fn weights_curve(&self) -> Option<VariableCurve> {
        let width = self.width();
        if width == 0 {
            return None;
        }
        if self.times.len() == 1 {
            let start = if self.interpolation == Interpolation::CubicSpline { width } else { 0 };
            let only = self.values.get(start..start + width)?.to_vec();
            return Some(VariableCurve::new(WeightsCurve(ConstantCurve::new(
                Interval::EVERYWHERE,
                only,
            ))));
        }
        let (times, values) = (self.times.iter().copied(), self.values.iter().copied());
        match self.interpolation {
            Interpolation::Linear => WideLinearKeyframeCurve::new(times, values)
                .ok()
                .map(|curve| VariableCurve::new(WeightsCurve(curve))),
            Interpolation::Step => WideSteppedKeyframeCurve::new(times, values)
                .ok()
                .map(|curve| VariableCurve::new(WeightsCurve(curve))),
            Interpolation::CubicSpline => WideCubicKeyframeCurve::new(times, values)
                .ok()
                .map(|curve| VariableCurve::new(WeightsCurve(curve))),
        }
    }

    /// A translation's or a scale's curve.
    fn vec3_curve<F>(
        &self,
        property: AnimatedField<Transform, Vec3, F>,
        values: impl Iterator<Item = Vec3>,
    ) -> Option<VariableCurve>
    where
        F: Fn(&mut Transform) -> &mut Vec3 + Clone + Send + Sync + 'static,
    {
        if self.times.len() == 1 {
            let only = values
                .into_iter()
                .nth(if self.interpolation == Interpolation::CubicSpline { 1 } else { 0 })?;
            return Some(VariableCurve::new(AnimatableCurve::new(
                property,
                ConstantCurve::new(Interval::EVERYWHERE, only),
            )));
        }
        let times = self.times.iter().copied();
        match self.interpolation {
            Interpolation::Linear => UnevenSampleAutoCurve::new(times.zip(values))
                .ok()
                .map(|curve| VariableCurve::new(AnimatableCurve::new(property, curve))),
            Interpolation::Step => SteppedKeyframeCurve::new(times.zip(values))
                .ok()
                .map(|curve| VariableCurve::new(AnimatableCurve::new(property, curve))),
            Interpolation::CubicSpline => CubicKeyframeCurve::new(times, values)
                .ok()
                .map(|curve| VariableCurve::new(AnimatableCurve::new(property, curve))),
        }
    }
}

impl Skin {
    /// Its inverse bind matrices, as Bevy keeps them.
    pub fn inverse_bindposes(&self) -> SkinnedMeshInverseBindposes {
        SkinnedMeshInverseBindposes::from(
            self.inverse_binds.iter().map(Mat4::from_cols_array).collect::<Vec<_>>(),
        )
    }
}

/// The file's bytes; see the module's *Layout*.
pub fn write(importer: u32, file: &AnimationFile) -> Vec<u8> {
    let mut out = Vec::new();
    out.extend_from_slice(&MAGIC);
    put_u32(&mut out, VERSION);
    put_u32(&mut out, importer);
    put_u32(&mut out, u32::from(file.top.is_some()));
    if let Some(top) = &file.top {
        put_text(&mut out, top);
    }

    put_u32(&mut out, file.skins.len() as u32);
    for skin in &file.skins {
        put_u32(&mut out, skin.joints.len() as u32);
        for joint in &skin.joints {
            put_path(&mut out, joint);
        }
        for matrix in &skin.inverse_binds {
            for value in matrix {
                out.extend_from_slice(&value.to_le_bytes());
            }
        }
        put_u32(&mut out, skin.meshes.len() as u32);
        for mesh in &skin.meshes {
            put_text(&mut out, mesh);
        }
    }

    put_u32(&mut out, file.clips.len() as u32);
    for clip in &file.clips {
        put_clip(&mut out, clip);
    }
    // Each clip's root motion after them all, where a clip file's clip has none.
    for clip in &file.clips {
        put_root(&mut out, clip.root.as_ref());
    }

    out
}

/// One clip's bytes, as the file lays each out; see the module's *Layout*. A clip file's pack entry
/// lays its clip out the same way ([`crate::animation::clip_file`]).
pub(crate) fn put_clip(out: &mut Vec<u8>, clip: &Clip) {
    put_text(out, &clip.name);
    out.extend_from_slice(&clip.duration.to_le_bytes());
    put_u32(out, u32::from(clip.looped));
    put_u32(out, clip.channels.len() as u32);
    for channel in &clip.channels {
        put_path(out, &channel.target);
        let width = match channel.property {
            Property::Weights => channel.width() as u16,
            _ => 0,
        };
        out.extend_from_slice(&[channel.property as u8, channel.interpolation as u8]);
        out.extend_from_slice(&width.to_le_bytes());
        put_u32(out, channel.times.len() as u32);
        for time in &channel.times {
            out.extend_from_slice(&time.to_le_bytes());
        }
        for value in &channel.values {
            out.extend_from_slice(&value.to_le_bytes());
        }
    }
    put_u32(out, clip.events.len() as u32);
    for event in &clip.events {
        out.extend_from_slice(&event.time.to_le_bytes());
        put_text(out, &event.kind);
        put_text(out, &event.fields);
    }
    put_u32(out, clip.curves.len() as u32);
    for curve in &clip.curves {
        put_path(out, &curve.path);
        put_text(out, &curve.field);
        put_u32(out, curve.unit.number());
        put_u32(out, u32::from(curve.smooth));
        put_u32(out, curve.keys.len() as u32);
        for key in &curve.keys {
            out.extend_from_slice(&key.time.to_le_bytes());
            out.extend_from_slice(&key.value.to_le_bytes());
            put_u32(out, key.ease.number());
            put_u32(
                out,
                u32::from(key.slope_in.is_some()) | (u32::from(key.slope_out.is_some()) << 1),
            );
            out.extend_from_slice(&key.slope_in.unwrap_or_default().to_le_bytes());
            out.extend_from_slice(&key.slope_out.unwrap_or_default().to_le_bytes());
        }
    }
    put_u32(out, clip.markers.len() as u32);
    for marker in &clip.markers {
        out.extend_from_slice(&marker.time.to_le_bytes());
        put_text(out, &marker.name);
    }
}

/// A file's skins and clips, out of its bytes.
///
/// # Errors
///
/// [`AbyssError::InvalidAnimation`] for bytes that are not a file this build writes, saying how,
/// `named` naming it.
pub fn read_bytes(named: &str, bytes: &[u8]) -> AbyssResult<AnimationFile> {
    let mut reading = Reading::new(named, bytes, "a model's skins and clips");
    if reading.take(8)? != MAGIC {
        return Err(reading.broken("it is not an .abyanim file"));
    }
    let version = reading.u32()?;
    if version != VERSION {
        return Err(reading.broken(&format!("it is laid out as version {version}, not {VERSION}")));
    }
    let _importer = reading.u32()?;

    let mut file = AnimationFile::default();
    if reading.u32()? != 0 {
        file.top = Some(reading.text()?);
    }
    for _ in 0..reading.count()? {
        let joints = reading.count()?;
        let paths = (0..joints).map(|_| reading.path()).collect::<AbyssResult<Vec<_>>>()?;
        let mut inverse_binds = Vec::with_capacity(joints);
        for _ in 0..joints {
            let mut matrix = [0.0; 16];
            for value in &mut matrix {
                *value = reading.f32()?;
            }
            inverse_binds.push(matrix);
        }
        let meshes = (0..reading.count()?).map(|_| reading.text()).collect::<AbyssResult<_>>()?;
        file.skins.push(Skin { joints: paths, inverse_binds, meshes });
    }

    for _ in 0..reading.count()? {
        file.clips.push(reading.clip()?);
    }
    for clip in &mut file.clips {
        clip.root = reading.root()?;
    }

    if !reading.done() {
        return Err(reading.broken("it goes on past its last clip"));
    }
    Ok(file)
}

/// Where the skins and clips of the import `artifact` - `<id>.abymesh` - are: `<id>.abyanim`.
#[must_use]
pub fn animation_of(artifact: &std::path::Path) -> std::path::PathBuf {
    artifact.with_extension(EXTENSION)
}

/// A clip's root motion: whether it has any (`u32`), then how many samples, their times, how
/// far the root has travelled at each - three `f32`s - and how far it has turned, one.
pub(crate) fn put_root(out: &mut Vec<u8>, root: Option<&crate::animation::root::RootCurve>) {
    let Some(root) = root else {
        put_u32(out, 0);
        return;
    };
    put_u32(out, if root.from_top { 2 } else { 1 });
    put_u32(out, root.times.len() as u32);
    for time in &root.times {
        out.extend_from_slice(&time.to_le_bytes());
    }
    for moved in &root.moves {
        for value in moved.to_array() {
            out.extend_from_slice(&value.to_le_bytes());
        }
    }
    for turned in &root.turns {
        out.extend_from_slice(&turned.to_le_bytes());
    }
}

pub(crate) fn put_u32(out: &mut Vec<u8>, value: u32) {
    out.extend_from_slice(&value.to_le_bytes());
}

pub(crate) fn put_text(out: &mut Vec<u8>, text: &str) {
    put_u32(out, text.len() as u32);
    out.extend_from_slice(text.as_bytes());
}

pub(crate) fn put_path(out: &mut Vec<u8>, path: &[String]) {
    put_u32(out, path.len() as u32);
    for name in path {
        put_text(out, name);
    }
}

/// Bytes being read, and how far: a model's skins and clips, or a clip file's pack entry.
pub(crate) struct Reading<'a> {
    bytes: &'a [u8],
    at: usize,
    named: &'a str,
    /// What they are read as, for a mistake to say: `a model's skins and clips`.
    what: &'a str,
}

impl<'a> Reading<'a> {
    /// `bytes` from their start, `named` and read as `what` where a mistake says so.
    pub(crate) fn new(named: &'a str, bytes: &'a [u8], what: &'a str) -> Self {
        Self { bytes, at: 0, named, what }
    }

    /// Whether every byte has been read.
    pub(crate) fn done(&self) -> bool {
        self.at == self.bytes.len()
    }

    /// One clip, laid out as [`put_clip`] lays it.
    /// A clip's root motion, as [`put_root`] wrote it.
    pub(crate) fn root(&mut self) -> AbyssResult<Option<crate::animation::root::RootCurve>> {
        let from_top = match self.u32()? {
            0 => return Ok(None),
            kept => kept == 2,
        };
        let samples = self.count()?;
        let times = (0..samples).map(|_| self.f32()).collect::<AbyssResult<Vec<_>>>()?;
        let moves = (0..samples)
            .map(|_| Ok(Vec3::new(self.f32()?, self.f32()?, self.f32()?)))
            .collect::<AbyssResult<Vec<_>>>()?;
        let turns = (0..samples).map(|_| self.f32()).collect::<AbyssResult<Vec<_>>>()?;
        Ok(Some(crate::animation::root::RootCurve { times, moves, turns, from_top }))
    }

    pub(crate) fn clip(&mut self) -> AbyssResult<Clip> {
        let name = self.text()?;
        let duration = self.f32()?;
        let looped = self.u32()? != 0;
        let mut channels = Vec::new();
        for _ in 0..self.count()? {
            let target = self.path()?;
            let kinds = self.take(4)?;
            let (moves, interpolated) = (kinds[0], kinds[1]);
            let weights = u16::from_le_bytes([kinds[2], kinds[3]]) as usize;
            let property = match moves {
                0 => Property::Translation,
                1 => Property::Rotation,
                2 => Property::Scale,
                3 => Property::Weights,
                other => return Err(self.broken(&format!("a channel moves {other}"))),
            };
            let interpolation = match interpolated {
                0 => Interpolation::Step,
                1 => Interpolation::Linear,
                2 => Interpolation::CubicSpline,
                other => {
                    return Err(self.broken(&format!("a channel is interpolated as {other}")));
                }
            };
            let keys = self.count()?;
            let times = (0..keys).map(|_| self.f32()).collect::<AbyssResult<Vec<_>>>()?;
            let width = if property == Property::Weights { weights } else { property.width() };
            let per_key = width * if interpolation == Interpolation::CubicSpline { 3 } else { 1 };
            let values =
                (0..keys * per_key).map(|_| self.f32()).collect::<AbyssResult<Vec<_>>>()?;
            channels.push(Channel { target, property, interpolation, times, values });
        }
        let mut events = Vec::new();
        for _ in 0..self.count()? {
            let time = self.f32()?;
            let kind = self.text()?;
            let fields = self.text()?;
            events.push(ClipEvent { time, kind, fields });
        }
        let mut curves = Vec::new();
        for _ in 0..self.count()? {
            let path = self.path()?;
            let field = self.text()?;
            let unit = self.u32()?;
            let unit = LengthUnit::ALL
                .get(unit as usize)
                .copied()
                .ok_or_else(|| self.broken(&format!("a curve's length is in unit {unit}")))?;
            let smooth = self.u32()? != 0;
            let keys = (0..self.count()?)
                .map(|_| {
                    let (time, value) = (self.f32()?, self.f32()?);
                    let ease = self.u32()?;
                    let ease = KeyEase::ALL
                        .get(ease as usize)
                        .copied()
                        .ok_or_else(|| self.broken(&format!("a key goes on as ease {ease}")))?;
                    let set = self.u32()?;
                    let (slope_in, slope_out) = (self.f32()?, self.f32()?);
                    Ok(CurveKey {
                        time,
                        value,
                        ease,
                        slope_in: (set & 1 != 0).then_some(slope_in),
                        slope_out: (set & 2 != 0).then_some(slope_out),
                    })
                })
                .collect::<AbyssResult<Vec<_>>>()?;
            curves.push(ClipCurve { path, field, unit, smooth, keys });
        }
        let mut markers = Vec::new();
        for _ in 0..self.count()? {
            let time = self.f32()?;
            let name = self.text()?;
            markers.push(ClipMarker { time, name });
        }
        Ok(Clip {
            name,
            duration,
            looped,
            channels,
            events,
            curves,
            markers,
            root: None,
            tracks: Vec::new(),
        })
    }

    pub(crate) fn take(&mut self, length: usize) -> AbyssResult<&[u8]> {
        let end = self.at.checked_add(length).filter(|&end| end <= self.bytes.len());
        let Some(end) = end else {
            return Err(self.broken("it ends part way through"));
        };
        let taken = &self.bytes[self.at..end];
        self.at = end;
        Ok(taken)
    }

    pub(crate) fn u32(&mut self) -> AbyssResult<u32> {
        let taken = self.take(4)?;
        Ok(u32::from_le_bytes([taken[0], taken[1], taken[2], taken[3]]))
    }

    pub(crate) fn f32(&mut self) -> AbyssResult<f32> {
        self.u32().map(f32::from_bits)
    }

    /// A count of what follows, no more than the bytes left could hold, so a broken count is
    /// refused rather than allocated.
    pub(crate) fn count(&mut self) -> AbyssResult<usize> {
        let count = self.u32()? as usize;
        if count > self.bytes.len() - self.at {
            return Err(self.broken(&format!("it says {count} of something it has no room for")));
        }
        Ok(count)
    }

    pub(crate) fn text(&mut self) -> AbyssResult<String> {
        let length = self.count()?;
        let taken = self.take(length)?.to_vec();
        String::from_utf8(taken).map_err(|_| self.broken("a name is not UTF-8"))
    }

    pub(crate) fn path(&mut self) -> AbyssResult<Vec<String>> {
        (0..self.count()?).map(|_| self.text()).collect()
    }

    pub(crate) fn broken(&self, why: &str) -> AbyssError {
        AbyssError::InvalidAnimation(format!(
            "`{}` could not be read as {}: {why}",
            self.named, self.what
        ))
    }
}
