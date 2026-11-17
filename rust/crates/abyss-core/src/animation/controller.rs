//! An animator controller as a file of its own: a `.controller` in a game's assets, which says
//! what an animator plays and when, as layers of states in order.
//!
//! # What the file says
//!
//! ```json
//! {
//!   "abyssController": 3,
//!   "layers": [
//!     {
//!       "name": "Base",
//!       "fade": 0.25,
//!       "curve": "smooth",
//!       "fades": [
//!         { "from": "Jump", "to": "Fall", "seconds": 0.1, "curve": "linear" },
//!         { "to": "Jump", "seconds": 0.05 }
//!       ],
//!       "states": [
//!         {
//!           "name": "Fall",
//!           "when": "!Movement.Grounded && Movement.VerticalSpeed < -2",
//!           "clip": "models/hero.glb#Fall",
//!           "model": "6d33cf113bfc4cd183855291b38be3c0"
//!         },
//!         { "name": "Jump", "when": "!Movement.Grounded", "clip": "models/hero.glb#Jump", "leaves": "end" },
//!         {
//!           "name": "Move",
//!           "when": "Movement.Speed > 0.1",
//!           "blend": {
//!             "along": "Movement.Speed",
//!             "points": [
//!               { "clip": "models/hero.glb#Walk", "model": "6d33cf113bfc4cd183855291b38be3c0", "at": 1.5 },
//!               { "clip": "models/hero.glb#Run", "model": "6d33cf113bfc4cd183855291b38be3c0", "at": 5 }
//!             ]
//!           }
//!         },
//!         { "name": "Idle", "clip": "models/hero.glb#Idle", "speed": 0.8, "leaves": { "after": 0.3 } }
//!       ]
//!     },
//!     {
//!       "name": "Upper Body",
//!       "weight": 0.8,
//!       "mask": {
//!         "from": "models/hero.glb",
//!         "model": "6d33cf113bfc4cd183855291b38be3c0",
//!         "bones": ["Spine1", "Neck", "Head", "Arm.L", "Arm.R"]
//!       },
//!       "states": [ { "name": "Aim", "when": "Weapon.Aiming", "clip": "models/hero.glb#Aim" } ]
//!     },
//!     { "name": "Hit", "blending": "additive", "states": [] }
//!   ]
//! }
//! ```
//!
//! **A layer is a list of states in order**, and the first whose `when` holds plays; see
//! [`crate::animation::states`]. A state with no `when` always holds. Its `clip` is a model's clip
//! by the model's path and the clip's name, or a clip file by its path, `sprites/coin.anim`
//! ([`crate::animation::clip_file`]); and `model` is the identity of the file the clip is in, which
//! wins over the path where the engine's [`AssetIndex`] knows it, so a file moved or renamed is
//! still found.
//!
//! **A state plays a blend space** where it has a `blend` rather than a `clip`: its points' clips
//! mixed by where the field it is placed `along` falls among the points' places, `at`
//! ([`crate::animation::blend`]). Placed along two fields, `"along": ["Movement.Strafe",
//! "Movement.Forward"]`, each point is `at` two numbers, `[0, 1]`, on a plane.
//!
//! **A change of state fades** over the layer's `fade` in seconds, along its `curve` — `linear`, or
//! `smooth` to ease in and out — unless one of its `fades` says otherwise for that change: `from`
//! one state `to` another, or to it from any state where `from` is not given. The first that fits
//! wins, one naming both states before one naming only where it goes.
//!
//! **A state is left** as its condition stops holding, unless its `leaves` says `"end"` — when its
//! clip is done, at the end of a lap for one that loops — or `{ "after": seconds }`, once it has
//! played that long.
//!
//! **Layers stack**, the first at the bottom, each above it laid over what is under it as much as
//! its `weight`: in place of it, the default, `override`, on the bones its `mask` names, by their
//! names, and on every bone where it has none; or `additive`, its clips' movement away from their
//! own first frames added on top. A mask also says the model it was ticked on, for the editor. A
//! layer above the first where no state holds lets go, and what is under it shows through; the
//! first's weight, blending and mask are not read.
//!
//! What the file does not give starts as here: a fade of a quarter of a second, linear, a speed of
//! 1, leaving as the condition stops holding, and a layer of weight 1 overriding every bone.
//! Version 1 had no blend spaces, and version 2 no layer's weight, blending or mask.
//!
//! # In a pack
//!
//! A built game reads the same, written out as [`pack`] writes it and read back with
//! [`read_packed`]: each clip by the path its model has when the game is built, and no JSON.

use serde_json::{Map, Value};

use crate::asset::index::{AssetIndex, FileId};
use crate::error::{AbyssError, AbyssResult};

/// The extension a controller file has.
pub const EXTENSION: &str = "controller";

/// The version of the file this build writes; it reads this and every one before it.
pub const VERSION: u64 = 3;

/// The key that says a file is a controller file, and which version.
pub const KEY: &str = "abyssController";

/// How long a change of state fades where a file does not say, in seconds.
pub const DEFAULT_FADE: f32 = 0.25;

/// The longest fade a file may give, in seconds.
pub const LONGEST_FADE: f32 = 60.0;

/// The most layers, and the most states in one layer, a file may have.
pub const MOST_LAYERS: usize = 64;
/// See [`MOST_LAYERS`].
pub const MOST_STATES: usize = 1024;

/// The first bytes of a controller in a pack, and the version of what follows them.
const MAGIC: &[u8; 8] = b"ABYCTL\0\0";
const PACKED_VERSION: u32 = 3;

/// How a fade goes from one state to the next.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum Curve {
    /// At one pace from start to end.
    #[default]
    Linear,
    /// Slowly at first and last, quickest in the middle.
    Smooth,
}

impl Curve {
    /// Where a fade is, from 0 to 1, a fraction `t` of its time through.
    pub fn at(self, t: f32) -> f32 {
        let t = t.clamp(0.0, 1.0);
        match self {
            Self::Linear => t,
            Self::Smooth => t * t * (3.0 - 2.0 * t),
        }
    }

    fn name(self) -> &'static str {
        match self {
            Self::Linear => "linear",
            Self::Smooth => "smooth",
        }
    }
}

/// When a state may be left.
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub enum Leaves {
    /// As soon as its condition stops holding.
    #[default]
    Condition,
    /// When its clip is done, or at the end of a lap for one that loops.
    End,
    /// Once it has played for at least this long, in seconds.
    After(f32),
}

/// A fade a layer gives one change of state rather than its own.
#[derive(Debug, Clone, PartialEq)]
pub struct FadeRule {
    /// The state it fades from, or none for any.
    pub from: Option<String>,
    /// The state it fades to.
    pub to: String,
    /// How long, in seconds.
    pub seconds: f32,
    /// Along what.
    pub curve: Curve,
}

/// One of a blend space's clips, and where it is placed.
#[derive(Debug, Clone, PartialEq)]
pub struct BlendPoint {
    /// Its clip, `models/hero.glb#Walk`, or empty for none.
    pub clip: String,
    /// The identity of the clip's model, which wins over the path in `clip` where it is known.
    pub model: Option<FileId>,
    /// Where it is: along the first field, and along the second on a plane; 0 on a line.
    pub at: [f32; 2],
}

/// The clips a state mixes, by where one field or two fall among the places they are given.
#[derive(Debug, Clone, PartialEq)]
pub struct BlendFile {
    /// The fields it is placed along, `Component.Field`: one for a line, two for a plane. Empty
    /// text for one not given yet, which no state can run.
    pub along: Vec<String>,
    /// Its clips and their places.
    pub points: Vec<BlendPoint>,
}

impl BlendFile {
    /// Whether it is placed along two fields.
    pub fn on_plane(&self) -> bool {
        self.along.len() == 2
    }
}

/// One state of a layer.
#[derive(Debug, Clone, PartialEq)]
pub struct StateFile {
    /// Its name, which fades and a game's code know it by.
    pub name: String,
    /// When it may play, as written; empty for always. See [`crate::animation::condition`].
    pub when: String,
    /// The clip it plays, `models/hero.glb#Walk` or `sprites/coin.anim`, or empty for none or a
    /// blend space.
    pub clip: String,
    /// The identity of the file the clip is in, its model or its clip file, which wins over the
    /// path in `clip` where it is known.
    pub model: Option<FileId>,
    /// The blend space it plays rather than a clip.
    pub blend: Option<BlendFile>,
    /// How fast it plays its clip, 1 as it was made.
    pub speed: f32,
    /// When it may be left.
    pub leaves: Leaves,
}

/// The most bones a layer's mask may name.
pub const MOST_BONES: usize = 4096;

/// How a layer above the first is laid over the layers under it.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum Blending {
    /// In place of what is under it, on the bones its mask names.
    #[default]
    Override,
    /// Its clips' movement away from their own first frames, added on top.
    Additive,
}

/// The bones a layer moves, by their names, as ticked on a model's tree of them.
#[derive(Debug, Clone, PartialEq, Default)]
pub struct MaskFile {
    /// The model they were ticked on, by its path: what the editor draws their tree from.
    pub from: String,
    /// The model's identity, which finds it where it has moved.
    pub model: Option<FileId>,
    /// The names of the bones it moves.
    pub bones: Vec<String>,
}

/// One layer of a controller.
#[derive(Debug, Clone, PartialEq)]
pub struct LayerFile {
    /// Its name.
    pub name: String,
    /// How much of it is laid over the layers under it, from 0 to 1.
    pub weight: f32,
    /// How it is laid over them.
    pub blending: Blending,
    /// The bones it moves, where it overrides; none for every bone.
    pub mask: Option<MaskFile>,
    /// How long a change of state fades, in seconds, where no rule says otherwise.
    pub fade: f32,
    /// Along what.
    pub curve: Curve,
    /// The changes that fade otherwise.
    pub fades: Vec<FadeRule>,
    /// Its states, the first to hold playing.
    pub states: Vec<StateFile>,
}

/// What a controller file says.
#[derive(Debug, Clone, PartialEq, Default)]
pub struct ControllerFile {
    /// Its layers, the first at the bottom.
    pub layers: Vec<LayerFile>,
}

/// Whether `path` names a controller file, by its extension.
pub fn is_controller_file(path: &str) -> bool {
    path.rsplit_once('.').is_some_and(|(_, extension)| extension.eq_ignore_ascii_case(EXTENSION))
}

fn invalid(path: &str, why: impl std::fmt::Display) -> AbyssError {
    AbyssError::InvalidAnimation(format!("the controller `{path}` {why}"))
}

impl LayerFile {
    /// The fade from the state named `from` — none for nothing playing — to the one named `to`:
    /// the rule naming both, then the one naming only `to`, then the layer's own.
    pub fn fade_into(&self, from: Option<&str>, to: &str) -> (f32, Curve) {
        let both = from.and_then(|from| {
            self.fades.iter().find(|rule| rule.to == to && rule.from.as_deref() == Some(from))
        });
        let any = || self.fades.iter().find(|rule| rule.to == to && rule.from.is_none());
        both.or_else(any).map_or((self.fade, self.curve), |rule| (rule.seconds, rule.curve))
    }
}

impl StateFile {
    /// The clip it plays, by its model's path now where the index knows the model's identity, or
    /// as written; empty for none.
    pub fn clip_in(&self, index: &AssetIndex) -> String {
        clip_where(&self.clip, self.model, index)
    }

    /// Each clip it names — its own, or its blend space's — by its model's path now where the index
    /// knows the model's identity, as [`StateFile::clip_in`] gives it.
    pub fn place_clips(&mut self, index: &AssetIndex) {
        self.clip = self.clip_in(index);
        for point in self.blend.iter_mut().flat_map(|blend| &mut blend.points) {
            point.clip = clip_where(&point.clip, point.model, index);
        }
    }
}

/// `clip` by its file's path now where `index` knows `model`, the identity of its model or its clip
/// file, or as written.
fn clip_where(clip: &str, model: Option<FileId>, index: &AssetIndex) -> String {
    let now = model.and_then(|model| index.path_of(model));
    let Some((written, name)) = clip.split_once('#') else {
        return match now {
            Some(file) if !clip.is_empty() && super::clip_file::is_clip_file(file) => {
                file.to_owned()
            }
            _ => clip.to_owned(),
        };
    };
    match now {
        Some(model) if model != written => format!("{model}#{name}"),
        _ => clip.to_owned(),
    }
}

impl ControllerFile {
    /// Reads a controller file's text. `path` is what a mistake names it by.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAnimation`] for text that is not JSON, not a controller file, of a
    /// version newer than this build reads, or a value of the wrong shape: a fade that is not a
    /// time, a state with no name, two states of one name in a layer, a clip that is not a model's,
    /// a state with both a clip and a blend space, a blend space along neither one field nor two or
    /// with a point not where its fields say.
    /// A condition that is not one is not refused here: its state never plays, and says why.
    pub fn parse(path: &str, text: &str) -> AbyssResult<Self> {
        let value: Value = serde_json::from_str(text)
            .map_err(|error| invalid(path, format!("is not JSON: {error}")))?;
        let Value::Object(root) = value else {
            return Err(invalid(path, "is not a JSON object"));
        };
        let version = root.get(KEY).and_then(Value::as_u64).ok_or_else(|| {
            invalid(
                path,
                format!("does not say `\"{KEY}\": {VERSION}`, so it is not a controller file"),
            )
        })?;
        if version == 0 || version > VERSION {
            return Err(invalid(
                path,
                format!("is version {version}, and this build reads 1 to {VERSION}"),
            ));
        }

        let layers = match root.get("layers") {
            None => Vec::new(),
            Some(Value::Array(layers)) => {
                layers.iter().map(|layer| read_layer(path, layer)).collect::<AbyssResult<_>>()?
            }
            Some(_) => return Err(invalid(path, "has `layers` that are not a list")),
        };
        if layers.len() > MOST_LAYERS {
            return Err(invalid(
                path,
                format!(
                    "has {} layers, and a controller has no more than {MOST_LAYERS}",
                    layers.len()
                ),
            ));
        }
        Ok(Self { layers })
    }
}

fn string(
    path: &str,
    object: &Map<String, Value>,
    key: &str,
    what: &str,
) -> AbyssResult<Option<String>> {
    match object.get(key) {
        None | Some(Value::Null) => Ok(None),
        Some(Value::String(text)) => Ok(Some(text.clone())),
        Some(_) => Err(invalid(path, format!("has {what} whose `{key}` is not text"))),
    }
}

fn seconds(
    path: &str,
    object: &Map<String, Value>,
    key: &str,
    what: &str,
) -> AbyssResult<Option<f32>> {
    match object.get(key) {
        None | Some(Value::Null) => Ok(None),
        Some(value) => match value.as_f64() {
            Some(time) if time.is_finite() && (0.0..=f64::from(LONGEST_FADE)).contains(&time) => {
                Ok(Some(time as f32))
            }
            _ => Err(invalid(
                path,
                format!("has {what} whose `{key}` is not a time from 0 to {LONGEST_FADE} seconds"),
            )),
        },
    }
}

fn curve(path: &str, object: &Map<String, Value>, what: &str) -> AbyssResult<Option<Curve>> {
    match string(path, object, "curve", what)?.as_deref() {
        None => Ok(None),
        Some("linear") => Ok(Some(Curve::Linear)),
        Some("smooth") => Ok(Some(Curve::Smooth)),
        Some(other) => Err(invalid(
            path,
            format!("has {what} whose curve `{other}` is neither `linear` nor `smooth`"),
        )),
    }
}

fn read_layer(path: &str, value: &Value) -> AbyssResult<LayerFile> {
    let Value::Object(layer) = value else {
        return Err(invalid(path, "has a layer that is not a JSON object"));
    };
    let name = string(path, layer, "name", "a layer")?.unwrap_or_default();
    let what = format!("the layer `{name}`");
    let fade = seconds(path, layer, "fade", &what)?.unwrap_or(DEFAULT_FADE);
    let curve = curve(path, layer, &what)?.unwrap_or_default();
    let weight = match layer.get("weight") {
        None | Some(Value::Null) => 1.0,
        Some(value) => match value.as_f64() {
            Some(weight) if (0.0..=1.0).contains(&weight) => weight as f32,
            _ => return Err(invalid(path, format!("has {what}, whose weight is not from 0 to 1"))),
        },
    };
    let blending = match string(path, layer, "blending", &what)?.as_deref() {
        None | Some("override") => Blending::Override,
        Some("additive") => Blending::Additive,
        Some(other) => {
            return Err(invalid(
                path,
                format!(
                    "has {what}, whose blending `{other}` is neither `override` nor `additive`"
                ),
            ));
        }
    };
    let mask = match layer.get("mask") {
        None | Some(Value::Null) => None,
        Some(mask) => Some(read_mask(path, &what, mask)?),
    };

    let states: Vec<StateFile> = match layer.get("states") {
        None => Vec::new(),
        Some(Value::Array(states)) => {
            states.iter().map(|state| read_state(path, &name, state)).collect::<AbyssResult<_>>()?
        }
        Some(_) => return Err(invalid(path, format!("has {what}, whose `states` are not a list"))),
    };
    if states.len() > MOST_STATES {
        return Err(invalid(
            path,
            format!(
                "has {what} with {} states, and a layer has no more than {MOST_STATES}",
                states.len()
            ),
        ));
    }
    for (at, state) in states.iter().enumerate() {
        if states[..at].iter().any(|before| before.name == state.name) {
            return Err(invalid(path, format!("has two states named `{}` in {what}", state.name)));
        }
    }

    let fades = match layer.get("fades") {
        None => Vec::new(),
        Some(Value::Array(rules)) => {
            rules.iter().map(|rule| read_rule(path, &what, rule)).collect::<AbyssResult<_>>()?
        }
        Some(_) => return Err(invalid(path, format!("has {what}, whose `fades` are not a list"))),
    };
    Ok(LayerFile { name, weight, blending, mask, fade, curve, fades, states })
}

fn read_mask(path: &str, layer: &str, value: &Value) -> AbyssResult<MaskFile> {
    let what = format!("{layer}, whose mask");
    let Value::Object(mask) = value else {
        return Err(invalid(path, format!("has {what} is not a JSON object")));
    };
    let from = string(path, mask, "from", &what)?.unwrap_or_default();
    let model = match string(path, mask, "model", &what)? {
        None => None,
        Some(text) => Some(FileId::parse(&text).ok_or_else(|| {
            invalid(path, format!("has {what} names a model `{text}` that is not an identity"))
        })?),
    };
    let bones = match mask.get("bones") {
        None | Some(Value::Null) => Vec::new(),
        Some(Value::Array(bones)) if bones.iter().all(Value::is_string) => {
            bones.iter().filter_map(Value::as_str).map(str::to_owned).collect()
        }
        Some(_) => return Err(invalid(path, format!("has {what} has `bones` that are not names"))),
    };
    if bones.len() > MOST_BONES {
        return Err(invalid(
            path,
            format!(
                "has {what} names {} bones, and one names no more than {MOST_BONES}",
                bones.len()
            ),
        ));
    }
    Ok(MaskFile { from, model, bones })
}

fn read_rule(path: &str, layer: &str, value: &Value) -> AbyssResult<FadeRule> {
    let what = format!("a fade in {layer}");
    let Value::Object(rule) = value else {
        return Err(invalid(path, format!("has {what} that is not a JSON object")));
    };
    let to = string(path, rule, "to", &what)?
        .filter(|to| !to.is_empty())
        .ok_or_else(|| invalid(path, format!("has {what} that does not say what it fades `to`")))?;
    let from = string(path, rule, "from", &what)?.filter(|from| !from.is_empty());
    let seconds = seconds(path, rule, "seconds", &what)?.ok_or_else(|| {
        invalid(path, format!("has {what} to `{to}` that does not say how many `seconds`"))
    })?;
    let curve = curve(path, rule, &what)?.unwrap_or_default();
    Ok(FadeRule { from, to, seconds, curve })
}

fn read_state(path: &str, layer: &str, value: &Value) -> AbyssResult<StateFile> {
    let Value::Object(state) = value else {
        return Err(invalid(
            path,
            format!("has a state in the layer `{layer}` that is not a JSON object"),
        ));
    };
    let name = string(path, state, "name", "a state")?
        .filter(|name| !name.trim().is_empty())
        .ok_or_else(|| invalid(path, format!("has a state with no name in the layer `{layer}`")))?;
    let what = format!("the state `{name}`");
    let when = string(path, state, "when", &what)?.unwrap_or_default();
    let (clip, model) = read_clip(path, state, &what)?;
    let blend = match state.get("blend") {
        None | Some(Value::Null) => None,
        Some(blend) => Some(read_blend(path, &what, blend)?),
    };
    if blend.is_some() && !clip.is_empty() {
        return Err(invalid(path, format!("has {what} with both a clip and a blend space")));
    }
    let speed = match state.get("speed") {
        None | Some(Value::Null) => 1.0,
        Some(value) => match value.as_f64() {
            Some(speed) if speed.is_finite() && (-100.0..=100.0).contains(&speed) => speed as f32,
            _ => {
                return Err(invalid(
                    path,
                    format!("has {what}, whose speed is not a number from -100 to 100"),
                ));
            }
        },
    };
    let leaves = match state.get("leaves") {
        None | Some(Value::Null) => Leaves::Condition,
        Some(Value::String(said)) if said == "condition" => Leaves::Condition,
        Some(Value::String(said)) if said == "end" => Leaves::End,
        Some(Value::Object(after)) => match seconds(path, after, "after", &what)? {
            Some(time) => Leaves::After(time),
            None => {
                return Err(invalid(
                    path,
                    format!(
                        "has {what}, whose `leaves` says neither `\"end\"` nor how long `after`"
                    ),
                ));
            }
        },
        Some(_) => {
            return Err(invalid(
                path,
                format!(
                    "has {what}, whose `leaves` is neither `\"end\"` nor `{{ \"after\": seconds }}`"
                ),
            ));
        }
    };
    Ok(StateFile { name, when, clip, model, blend, speed, leaves })
}

/// A clip `object` names, and its model's identity: none for no clip.
fn read_clip(
    path: &str,
    object: &Map<String, Value>,
    what: &str,
) -> AbyssResult<(String, Option<FileId>)> {
    let clip = string(path, object, "clip", what)?.unwrap_or_default();
    if !clip.is_empty()
        && !super::clip_file::is_clip_file(&clip)
        && !clip
            .split_once('#')
            .is_some_and(|(model, label)| !model.is_empty() && !label.is_empty())
    {
        return Err(invalid(
            path,
            format!(
                "has {what}, whose clip `{clip}` is neither a model's clip, `models/x.glb#Walk`, nor a clip file, `sprites/x.anim`"
            ),
        ));
    }
    let model = match string(path, object, "model", what)? {
        None => None,
        Some(text) => Some(FileId::parse(&text).ok_or_else(|| {
            invalid(path, format!("has {what}, whose model `{text}` is not an identity"))
        })?),
    };
    Ok((clip, model))
}

/// The most a point may be from nothing, along either field.
const FURTHEST: f64 = 1e6;

fn read_blend(path: &str, state: &str, value: &Value) -> AbyssResult<BlendFile> {
    let Value::Object(blend) = value else {
        return Err(invalid(path, format!("has {state}, whose blend space is not a JSON object")));
    };
    let along: Vec<String> = match blend.get("along") {
        None | Some(Value::Null) => vec![String::new()],
        Some(Value::String(field)) => vec![field.clone()],
        Some(Value::Array(fields))
            if (1..=2).contains(&fields.len()) && fields.iter().all(Value::is_string) =>
        {
            fields.iter().filter_map(Value::as_str).map(str::to_owned).collect()
        }
        Some(_) => {
            return Err(invalid(
                path,
                format!(
                    "has {state}, whose blend space is placed `along` neither one field nor two"
                ),
            ));
        }
    };
    let on_plane = along.len() == 2;
    let points = match blend.get("points") {
        None | Some(Value::Null) => Vec::new(),
        Some(Value::Array(points)) => points
            .iter()
            .enumerate()
            .map(|(at, point)| read_point(path, state, at, on_plane, point))
            .collect::<AbyssResult<Vec<_>>>()?,
        Some(_) => {
            return Err(invalid(
                path,
                format!("has {state}, whose blend space's `points` are not a list"),
            ));
        }
    };
    if points.len() > super::blend::MOST_POINTS {
        return Err(invalid(
            path,
            format!(
                "has {state}, whose blend space has {} points, and one has no more than {}",
                points.len(),
                super::blend::MOST_POINTS
            ),
        ));
    }
    Ok(BlendFile { along, points })
}

fn read_point(
    path: &str,
    state: &str,
    at: usize,
    on_plane: bool,
    value: &Value,
) -> AbyssResult<BlendPoint> {
    let what = format!("{state}, whose blend space's point {}", at + 1);
    let Value::Object(point) = value else {
        return Err(invalid(path, format!("has {what} that is not a JSON object")));
    };
    let (clip, model) = read_clip(path, point, &what)?;
    let place = |value: &Value| value.as_f64().filter(|value| value.abs() <= FURTHEST);
    let placed = match (point.get("at"), on_plane) {
        (None | Some(Value::Null), _) => Some([0.0, 0.0]),
        (Some(Value::Array(pair)), true) if pair.len() == 2 => {
            place(&pair[0]).zip(place(&pair[1])).map(|(x, y)| [x as f32, y as f32])
        }
        (Some(Value::Array(_)), true) => None,
        (Some(single), false) => place(single).map(|x| [x as f32, 0.0]),
        (Some(_), true) => None,
    };
    let Some(at) = placed else {
        let wanted = if on_plane { "two numbers, `[x, y]`" } else { "a number" };
        return Err(invalid(
            path,
            format!(
                "has {what} not `at` {wanted} no further than {FURTHEST} from 0, as its fields are"
            ),
        ));
    };
    Ok(BlendPoint { clip, model, at })
}

/// A controller as a built game reads it: [`MAGIC`], then each layer and its states in order,
/// little-endian, each clip by the path `index` gives its model now and no identity.
pub fn pack(file: &ControllerFile, index: &AssetIndex) -> Vec<u8> {
    let mut out = Vec::with_capacity(256);
    out.extend_from_slice(MAGIC);
    out.extend_from_slice(&PACKED_VERSION.to_le_bytes());
    put_count(&mut out, file.layers.len());
    for layer in &file.layers {
        put_text(&mut out, &layer.name);
        out.extend_from_slice(&layer.fade.to_le_bytes());
        out.push(curve_byte(layer.curve));
        out.extend_from_slice(&layer.weight.to_le_bytes());
        out.push(match layer.blending {
            Blending::Override => 0,
            Blending::Additive => 1,
        });
        match &layer.mask {
            None => out.push(0),
            Some(mask) => {
                out.push(1);
                put_count(&mut out, mask.bones.len());
                for bone in &mask.bones {
                    put_text(&mut out, bone);
                }
            }
        }
        put_count(&mut out, layer.fades.len());
        for rule in &layer.fades {
            put_text(&mut out, rule.from.as_deref().unwrap_or(""));
            put_text(&mut out, &rule.to);
            out.extend_from_slice(&rule.seconds.to_le_bytes());
            out.push(curve_byte(rule.curve));
        }
        put_count(&mut out, layer.states.len());
        for state in &layer.states {
            put_text(&mut out, &state.name);
            put_text(&mut out, &state.when);
            put_text(&mut out, &state.clip_in(index));
            out.extend_from_slice(&state.speed.to_le_bytes());
            let (leaves, after) = match state.leaves {
                Leaves::Condition => (0u8, 0.0f32),
                Leaves::End => (1, 0.0),
                Leaves::After(time) => (2, time),
            };
            out.push(leaves);
            out.extend_from_slice(&after.to_le_bytes());
            match &state.blend {
                None => out.push(0),
                Some(blend) => {
                    out.push(blend.along.len() as u8);
                    for field in &blend.along {
                        put_text(&mut out, field);
                    }
                    put_count(&mut out, blend.points.len());
                    for point in &blend.points {
                        put_text(&mut out, &clip_where(&point.clip, point.model, index));
                        out.extend_from_slice(&point.at[0].to_le_bytes());
                        out.extend_from_slice(&point.at[1].to_le_bytes());
                    }
                }
            }
        }
    }
    out
}

fn curve_byte(curve: Curve) -> u8 {
    match curve {
        Curve::Linear => 0,
        Curve::Smooth => 1,
    }
}

fn put_count(out: &mut Vec<u8>, count: usize) {
    out.extend_from_slice(&(count as u32).to_le_bytes());
}

fn put_text(out: &mut Vec<u8>, text: &str) {
    put_count(out, text.len());
    out.extend_from_slice(text.as_bytes());
}

/// Reads what [`pack`] wrote. `path` is what a mistake names it by.
///
/// # Errors
///
/// [`AbyssError::InvalidAnimation`] for bytes that are not a packed controller, of a version this
/// build does not read, cut short, or saying more than a controller may have.
pub fn read_packed(path: &str, bytes: &[u8]) -> AbyssResult<ControllerFile> {
    let mut reader = Reader { bytes, at: 0, path };
    if reader.take(MAGIC.len())? != MAGIC {
        return Err(invalid(path, "in the pack is not a packed controller"));
    }
    let version = reader.u32()?;
    if version != PACKED_VERSION {
        return Err(invalid(
            path,
            format!("in the pack is version {version}, and this build reads {PACKED_VERSION}"),
        ));
    }
    let layers = reader.count(MOST_LAYERS, "layers")?;
    let mut file = ControllerFile { layers: Vec::with_capacity(layers) };
    for _ in 0..layers {
        let name = reader.text()?;
        let fade = reader.f32()?;
        let curve = reader.curve()?;
        let weight = reader.f32()?;
        let blending = match reader.take(1)?[0] {
            0 => Blending::Override,
            1 => Blending::Additive,
            other => {
                return Err(invalid(
                    path,
                    format!(
                        "in the pack says a layer blends in way {other}, which this build does not know"
                    ),
                ));
            }
        };
        let mask = match reader.take(1)?[0] {
            0 => None,
            _ => {
                let count = reader.count(MOST_BONES, "bones")?;
                let bones = (0..count).map(|_| reader.text()).collect::<AbyssResult<_>>()?;
                Some(MaskFile { from: String::new(), model: None, bones })
            }
        };
        let rules = reader.count(MOST_STATES * 2, "fades")?;
        let mut fades = Vec::with_capacity(rules);
        for _ in 0..rules {
            let from = reader.text()?;
            let to = reader.text()?;
            let seconds = reader.f32()?;
            let curve = reader.curve()?;
            fades.push(FadeRule { from: (!from.is_empty()).then_some(from), to, seconds, curve });
        }
        let count = reader.count(MOST_STATES, "states")?;
        let mut states = Vec::with_capacity(count);
        for _ in 0..count {
            let name = reader.text()?;
            let when = reader.text()?;
            let clip = reader.text()?;
            let speed = reader.f32()?;
            let leaves = match (reader.take(1)?[0], reader.f32()?) {
                (0, _) => Leaves::Condition,
                (1, _) => Leaves::End,
                (2, time) => Leaves::After(time),
                (other, _) => {
                    return Err(invalid(
                        path,
                        format!(
                            "in the pack says a state leaves in way {other}, which this build does not know"
                        ),
                    ));
                }
            };
            let blend = match reader.take(1)?[0] {
                0 => None,
                fields @ (1 | 2) => {
                    let along = (0..fields).map(|_| reader.text()).collect::<AbyssResult<_>>()?;
                    let count = reader.count(super::blend::MOST_POINTS, "points")?;
                    let mut points = Vec::with_capacity(count);
                    for _ in 0..count {
                        let clip = reader.text()?;
                        let at = [reader.f32()?, reader.f32()?];
                        points.push(BlendPoint { clip, model: None, at });
                    }
                    Some(BlendFile { along, points })
                }
                other => {
                    return Err(invalid(
                        path,
                        format!(
                            "in the pack says a blend space is placed along {other} fields, and one is along one or two"
                        ),
                    ));
                }
            };
            states.push(StateFile { name, when, clip, model: None, blend, speed, leaves });
        }
        file.layers.push(LayerFile { name, weight, blending, mask, fade, curve, fades, states });
    }
    if reader.at != bytes.len() {
        return Err(invalid(path, "in the pack has bytes left over after its last layer"));
    }
    Ok(file)
}

struct Reader<'a> {
    bytes: &'a [u8],
    at: usize,
    path: &'a str,
}

impl Reader<'_> {
    fn take(&mut self, count: usize) -> AbyssResult<&[u8]> {
        let end = self.at.checked_add(count).filter(|&end| end <= self.bytes.len());
        let Some(end) = end else {
            return Err(invalid(self.path, "in the pack is cut short"));
        };
        let taken = &self.bytes[self.at..end];
        self.at = end;
        Ok(taken)
    }

    fn u32(&mut self) -> AbyssResult<u32> {
        let bytes = self.take(4)?;
        Ok(u32::from_le_bytes([bytes[0], bytes[1], bytes[2], bytes[3]]))
    }

    fn f32(&mut self) -> AbyssResult<f32> {
        Ok(f32::from_bits(self.u32()?))
    }

    fn count(&mut self, most: usize, what: &str) -> AbyssResult<usize> {
        let count = self.u32()? as usize;
        if count > most {
            return Err(invalid(
                self.path,
                format!("in the pack says it has {count} {what}, more than a controller may"),
            ));
        }
        Ok(count)
    }

    fn text(&mut self) -> AbyssResult<String> {
        let length = self.count(1 << 20, "bytes of text")?;
        let path = self.path;
        let bytes = self.take(length)?;
        String::from_utf8(bytes.to_vec())
            .map_err(|_| invalid(path, "in the pack has text that is not UTF-8"))
    }

    fn curve(&mut self) -> AbyssResult<Curve> {
        match self.take(1)?[0] {
            0 => Ok(Curve::Linear),
            1 => Ok(Curve::Smooth),
            other => Err(invalid(
                self.path,
                format!(
                    "in the pack says a fade goes along curve {other}, which this build does not know"
                ),
            )),
        }
    }
}

impl std::fmt::Display for Curve {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str(self.name())
    }
}

#[cfg(test)]
mod tests;
