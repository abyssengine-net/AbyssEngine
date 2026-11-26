//! A clip's turns of an object: keyed as angles or as orientations, and played as quaternions alone.
//!
//! # Two ways to key a turn
//!
//! **Angles**, the default: up to three curves, `Transform.rotation.x`, `.y` and `.z`, in degrees,
//! the numbers the inspector shows: a turn about Z, then about X, then about Y, each about the
//! world's axes, which as a product is `Ry · Rx · Rz`, glam's `EulerRot::YXZ`. Each goes from key to
//! key as any curve does, so keys of 0 and 720 spin twice, and an axis can be keyed alone: one no
//! curve keys is the turn underneath's, as its angles say ([`to_degrees`]).
//!
//! **Orientations** ([`ClipOrientation`]): keys that are each a whole rotation, a quaternion, gone
//! between the shortest way. For a pose a free turn made, which angles would wobble between, and
//! for what is kept as quaternions already. A clip file lists them apart from its curves; where a
//! clip has both for one object, its orientations are what it plays.
//!
//! # Played as quaternions
//!
//! Each frame a clip's angles at its time are made one rotation, and from then on a turn is a
//! quaternion: the clips an animator plays are mixed as rotations, each by how much of what is
//! drawn it is ([`blend`]), so a fade from one turn to another takes the shortest way, however
//! either was keyed. A key held — `constant` — is its rotation exactly until the next key.
//!
//! # A game's turn
//!
//! A C# component's `Quaternion` field is a turn as a transform's rotation is, where the game says
//! it is one ([`super::CurveTargets`]): its angles are curves of its own `X`, `Y` and `Z`, in
//! degrees, `Acme.Game.Gait.Aim.Y`, and never its four numbers one by one; its orientations are a
//! track that says its field, `"field": "Acme.Game.Gait.Aim"`. An axis no curve keys is the turn's
//! as the clip found it, and the turn is left as the clip leaves it, as a game's field is.

use std::collections::HashMap;
use std::sync::Arc;

use bevy_animation::AnimationClip;
use bevy_asset::AssetId;
use bevy_ecs::resource::Resource;
use bevy_math::{EulerRot, Quat, Vec4};

use crate::model::animation::KeyEase;

/// The field a turn is written into: a `Transform`'s rotation.
pub const ROTATION: &str = "Transform.rotation";

/// The axis a curve's field is an angle about, where it is one of a rotation's angles —
/// `Transform.rotation.x`, `.y` or `.z` — 0, 1 or 2; none for any other field.
#[must_use]
pub fn angle_axis(field: &str) -> Option<usize> {
    match field.strip_prefix(ROTATION)?.strip_prefix('.')? {
        "x" => Some(0),
        "y" => Some(1),
        "z" => Some(2),
        _ => None,
    }
}

/// The rotation three angles make, in degrees about X, Y and Z, as the inspector reads them.
#[must_use]
pub fn from_degrees(angles: [f32; 3]) -> Quat {
    Quat::from_euler(
        EulerRot::YXZ,
        angles[1].to_radians(),
        angles[0].to_radians(),
        angles[2].to_radians(),
    )
}

/// A set of angles, in degrees about X, Y and Z, that makes `rotation`: about X from −90 to 90, the
/// others from −180 to 180, as the inspector reads one out of a quaternion.
#[must_use]
pub fn to_degrees(rotation: Quat) -> [f32; 3] {
    let (y, x, z) = rotation.to_euler(EulerRot::YXZ);
    [x.to_degrees(), y.to_degrees(), z.to_degrees()]
}

/// One turn a clip gives an object this frame: the angles its curves say, an axis none says left as
/// it is underneath; or a whole rotation.
#[derive(Debug, Clone, Copy, PartialEq)]
pub(crate) enum Turn {
    Angles([Option<f32>; 3]),
    Whole(Quat),
}

impl Turn {
    /// The rotation it is over `under`, the rotation underneath, whose angles fill an axis it does
    /// not say.
    pub(crate) fn over(self, under: Quat) -> Quat {
        match self {
            Self::Whole(rotation) => rotation,
            Self::Angles(angles) => {
                let rest = to_degrees(under);
                from_degrees([0, 1, 2].map(|axis| angles[axis].unwrap_or(rest[axis])))
            }
        }
    }
}

/// Rotations mixed by their weights: each taken in its share of the weight so far, the shortest way
/// from what the ones before made. None for none, or weights of nothing.
#[must_use]
pub fn blend(rotations: &[(Quat, f32)]) -> Option<Quat> {
    let mut mixed: Option<Quat> = None;
    let mut weighed = 0.0;
    for &(rotation, weight) in rotations {
        if weight <= 0.0 {
            continue;
        }
        weighed += weight;
        mixed = Some(match mixed {
            None => rotation,
            Some(so_far) => so_far.slerp(rotation, weight / weighed),
        });
    }
    mixed.map(Quat::normalize)
}

/// One track of orientations on a clip: what it turns, as the names from the animator down to it,
/// and its keys, each a whole rotation.
#[derive(Debug, Clone, PartialEq)]
pub struct ClipOrientation {
    /// What it turns: the names from the animator down to it; none for the animator itself.
    pub path: Vec<String>,
    /// The turn it keys there: a game's, `Acme.Game.Gait.Aim`; none for a transform's rotation.
    pub field: Option<String>,
    /// Whether it is smooth between its keys rather than the shortest way at an even pace, where a
    /// key says nothing itself.
    pub smooth: bool,
    /// Its keys, in the order of their times.
    pub keys: Vec<OrientationKey>,
}

/// One key of orientations: a time in seconds, the rotation there, and how it goes on to the next.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct OrientationKey {
    /// Seconds from the clip's start.
    pub time: f32,
    /// The rotation, of unit length.
    pub rotation: Quat,
    /// How it goes from this key to the next.
    pub ease: KeyEase,
}

impl ClipOrientation {
    /// `{"path": "Lid", "field": "Acme.Game.Gait.Aim", "smooth": bool, "keys": [{"time": seconds,
    /// "rotation": [x, y, z, w], "ease": name}]}`: at least one key, each a time of zero or more and a
    /// quaternion that is not nothing, made of unit length, and how it goes on where it says, a
    /// [`KeyEase`]'s name; the path as a curve's is said, and the field, a game's turn, where it says
    /// one. Anything else none. The keys are put in the order of their times.
    pub(crate) fn parse(value: &serde_json::Value) -> Option<Self> {
        let smooth = match value.get("smooth") {
            None => false,
            Some(said) => said.as_bool()?,
        };
        let field = match value.get("field") {
            None => None,
            Some(said) => Some(said.as_str().filter(|named| !named.is_empty())?.to_owned()),
        };
        let path = crate::model::animation::parse_path(value.get("path"))?;
        let mut keys = value
            .get("keys")?
            .as_array()?
            .iter()
            .map(|key| {
                let said = key.as_object()?;
                if said.keys().any(|name| !matches!(name.as_str(), "time" | "rotation" | "ease")) {
                    return None;
                }
                let time = said.get("time")?.as_f64()? as f32;
                let parts = said.get("rotation")?.as_array().filter(|parts| parts.len() == 4)?;
                let part = |at: usize| parts[at].as_f64().map(|number| number as f32);
                let rotation = Quat::from_xyzw(part(0)?, part(1)?, part(2)?, part(3)?);
                let ease = match said.get("ease") {
                    None => KeyEase::Curve,
                    Some(name) => KeyEase::named(name.as_str()?)?,
                };
                let length = rotation.length();
                // Made of unit length only where it is not already, so a key is the rotation it
                // says, to the bit.
                let rotation =
                    if (length - 1.0).abs() > 1e-5 { rotation / length } else { rotation };
                (time.is_finite() && time >= 0.0 && length.is_finite() && length > 1e-6)
                    .then_some(OrientationKey { time, rotation, ease })
            })
            .collect::<Option<Vec<_>>>()?;
        keys.sort_by(|a, b| a.time.total_cmp(&b.time));
        (!keys.is_empty()).then_some(Self { path, field, smooth, keys })
    }

    /// The turn it keys: its field, or a transform's rotation where it says none.
    #[must_use]
    pub fn turned(&self) -> &str {
        self.field.as_deref().unwrap_or(ROTATION)
    }

    /// How it goes on from a key: as the key says, or, where it says nothing, as the track does.
    #[must_use]
    pub fn ease_of(&self, key: &OrientationKey) -> KeyEase {
        key.ease.or(self.smooth)
    }

    /// The rotation at `time`: its first key's before it and its last's after it, and between two
    /// keys as the first of them goes on ([`Self::ease_of`]): its rotation held exactly, the shortest
    /// way at an even pace, or smooth, a cubic through the keys either side as a curve's is, made of
    /// unit length.
    #[must_use]
    pub fn sample(&self, time: f32) -> Quat {
        let keys = &self.keys;
        let (Some(first), Some(last)) = (keys.first(), keys.last()) else {
            return Quat::IDENTITY;
        };
        if time <= first.time {
            return first.rotation;
        }
        if time >= last.time {
            return last.rotation;
        }

        let at = keys.partition_point(|key| key.time <= time).saturating_sub(1);
        let (from, to) = (keys[at], keys[at + 1]);
        let span = to.time - from.time;
        if span <= 0.0 {
            return to.rotation;
        }
        let s = (time - from.time) / span;
        match self.ease_of(&from) {
            KeyEase::Constant => return from.rotation,
            KeyEase::Linear | KeyEase::Curve => return from.rotation.slerp(to.rotation, s),
            KeyEase::Smooth => {}
        }

        // Each key taken on the side of the one before it, so the cubic goes the shortest way.
        let near = |rotation: Quat, to: Quat| {
            let rotation = Vec4::from(rotation);
            if rotation.dot(Vec4::from(to)) < 0.0 { -rotation } else { rotation }
        };
        let v0 = Vec4::from(from.rotation);
        let v1 = near(to.rotation, from.rotation);
        let before = keys[at.saturating_sub(1)];
        let after = keys[(at + 2).min(keys.len() - 1)];
        let vb = near(before.rotation, from.rotation);
        let va = near(after.rotation, Quat::from_vec4(v1));
        let slope = |a: Vec4, ta: f32, b: Vec4, tb: f32| {
            if tb > ta { (b - a) / (tb - ta) } else { Vec4::ZERO }
        };
        let m0 = if at == 0 {
            slope(v0, from.time, v1, to.time)
        } else {
            slope(vb, before.time, v1, to.time)
        };
        let m1 = if at + 2 >= keys.len() {
            slope(v0, from.time, v1, to.time)
        } else {
            slope(v0, from.time, va, after.time)
        };
        let (s2, s3) = (s * s, s * s * s);
        let cubic = (((2.0 * s3) - (3.0 * s2) + 1.0) * v0)
            + ((s3 - (2.0 * s2) + s) * span * m0)
            + (((-2.0 * s3) + (3.0 * s2)) * v1)
            + ((s3 - s2) * span * m1);
        Quat::from_vec4(cubic).normalize()
    }
}

/// The orientations each clip file's clip turns things by, by the clip's asset, as its file said;
/// see [`crate::animation`]'s writing of curves.
#[derive(Resource, Debug, Default)]
pub struct ClipOrientations(pub(crate) HashMap<AssetId<AnimationClip>, Arc<[ClipOrientation]>>);

#[cfg(test)]
mod tests;
