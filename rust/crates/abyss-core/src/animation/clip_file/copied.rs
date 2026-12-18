//! A model's clip copied into a clip file, for the editor to save beside the model: a clip of its
//! own, edited as any clip file is, that a model imported again never reaches.
//!
//! # What the copy keys
//!
//! Each channel of the clip, as its import made it - rotated and scaled with the model - becomes
//! keys of the same node by its path: a position or a scale three curves of its axes, a rotation
//! orientations, quaternions as the file holds them, so no turn is lost to angles. A key held to
//! the next is a constant key, one straight to the next a linear key, and a cubic spline's key a
//! smooth key with the spline's tangents as its slopes, the same cubic. Orientations have no
//! slopes, so a cubic rotation is sampled at its keys and [`RESAMPLED`] times a second between,
//! each sample straight to the next. A channel of blend shapes' weights becomes a curve of each
//! shape, `BlendShapes.<shape>`, a shape of in-betweens one weight as the list holds it
//! ([`crate::shapes`]). Position and scale keyed whole and the rotation play as the model's
//! channels do ([`super::super::tracks`]).
//!
//! The clip's events, sync markers, curves - one keying a field a channel keys taking its place -
//! loop and root motion are copied as they are; how many frames a second it has is its take's.
//!
//! # Fewer keys
//!
//! Motion capture keys every bone at every frame. A key the keys either side of it already make,
//! to within [`Tolerance`], is left out: the copy's value at each key it leaves out and halfway to
//! each of its neighbors strays no further from the clip's. The first and last keys are kept.

use std::path::Path;

use bevy_math::{Quat, Vec4};

use super::{ClipFile, MOST_SAMPLES, SAMPLES};
use crate::animation::root::RootCurve;
use crate::animation::rotation::{ClipOrientation, OrientationKey};
use crate::animation::tracks::Part;
use crate::error::{AbyssError, AbyssResult};
use crate::model::animation::{
    self as clips, Channel, ClipCurve, CurveKey, Interpolation, KeyEase, LengthUnit, Property,
};
use crate::model::scene::Description;

/// How many samples a second a cubic rotation, and a cubic of a shape of in-betweens, is copied
/// as: Bevy's own rate for root motion, past any screen's frame.
pub const RESAMPLED: f32 = 60.0;

/// How far a copy may stray from the clip, where it leaves a key out.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Tolerance {
    /// A position's or a scale's axis, and root motion's travel, in the model's units.
    pub length: f32,
    /// A rotation, in degrees.
    pub degrees: f32,
    /// A blend shape's weight.
    pub weight: f32,
    /// Root motion's turn about the up axis, in radians.
    pub turn: f32,
}

impl Tolerance {
    /// What the editor copies with: a tenth of a millimeter, a twentieth of a degree, a thousandth
    /// of a shape, well under what is seen.
    pub const COPY: Self = Self { length: 1e-4, degrees: 0.05, weight: 1e-3, turn: 1e-4 };

    /// None at all: every key is kept.
    pub const NONE: Self = Self { length: 0.0, degrees: 0.0, weight: 0.0, turn: 0.0 };
}

/// The clip `clip` of the model whose import is `artifact` (its `.abymesh`, the description and
/// clips beside it) as a clip file; see the module's notes.
///
/// # Errors
///
/// [`AbyssError::InvalidAnimation`] for a model whose clips cannot be read, or that has no clip
/// called `clip`.
pub fn of_model(artifact: &Path, clip: &str, tolerance: Tolerance) -> AbyssResult<ClipFile> {
    let clips_path = clips::animation_of(artifact);
    let bytes = std::fs::read(&clips_path).map_err(|error| {
        AbyssError::InvalidAnimation(format!(
            "the clips of the model imported as {} cannot be read: {error}",
            artifact.display()
        ))
    })?;
    let file = clips::read_bytes(&clips_path.display().to_string(), &bytes)?;
    let Some(copied) = file.clips.iter().find(|held| held.name == clip) else {
        return Err(AbyssError::InvalidAnimation(format!(
            "the model imported as {} has no clip `{clip}`",
            artifact.display()
        )));
    };
    let described = std::fs::read_to_string(crate::model::scene::description_of(artifact))
        .ok()
        .and_then(|text| Description::from_json(&text));
    let contents = crate::model::contents(artifact).ok();

    let samples = described
        .as_ref()
        .and_then(|described| {
            let take = &described.clips.iter().find(|entry| entry.name == clip)?.take;
            described.takes.iter().find(|entry| entry.name == *take).map(|entry| entry.rate)
        })
        .filter(|&rate| rate.is_finite() && rate > 0.0 && rate <= MOST_SAMPLES)
        .unwrap_or(SAMPLES);

    let mut curves: Vec<ClipCurve> = Vec::new();
    let mut orientations: Vec<ClipOrientation> = Vec::new();
    for channel in &copied.channels {
        if channel.times.is_empty() {
            continue;
        }
        match channel.property {
            Property::Translation | Property::Scale => curves.extend(axes(channel, tolerance)),
            Property::Rotation => orientations.push(turns(channel, tolerance)),
            Property::Weights => {
                let names = shape_targets(
                    described.as_ref(),
                    contents.as_ref(),
                    &channel.target,
                    channel.width(),
                );
                if let Some(names) = names {
                    curves.extend(weights(channel, &names, tolerance));
                }
            }
        }
    }
    // A curve of the clip's own on what a channel keys is what plays there.
    for curve in &copied.curves {
        curves.retain(|keyed| keyed.path != curve.path || keyed.field != curve.field);
        curves.push(curve.clone());
    }

    let mut copy = ClipFile {
        samples,
        looped: copied.looped,
        frames: Vec::new(),
        events: copied.events.clone(),
        curves,
        orientations,
        markers: copied.markers.clone(),
        root: copied.root.as_ref().map(|root| fewer_root(root, tolerance)),
    };
    hold_to(&mut copy, copied.duration);
    Ok(copy)
}

/// What a key of `channel` holds, `width` numbers to a value: its in-tangent, its value and its
/// out-tangent for a cubic spline, and its value alone, the tangents none, for any other.
fn key_of(channel: &Channel, width: usize, at: usize) -> (&[f32], &[f32], &[f32]) {
    if channel.interpolation == Interpolation::CubicSpline {
        let start = at * width * 3;
        let key = &channel.values[start..start + (width * 3)];
        (&key[..width], &key[width..width * 2], &key[width * 2..])
    } else {
        (&[], &channel.values[at * width..(at + 1) * width], &[])
    }
}

/// How a key of a channel interpolated as `interpolation` goes on to the next.
fn ease_of(interpolation: Interpolation) -> KeyEase {
    match interpolation {
        Interpolation::Step => KeyEase::Constant,
        Interpolation::Linear => KeyEase::Linear,
        Interpolation::CubicSpline => KeyEase::Smooth,
    }
}

/// glTF's cubic spline from `v0`, leaving it along `out0`, to `v1`, coming in along `in1`, over
/// `span` seconds, `s` of the way.
fn hermite<T>(v0: T, out0: T, v1: T, in1: T, span: f32, s: f32) -> T
where
    T: core::ops::Mul<f32, Output = T> + core::ops::Add<Output = T>,
{
    let (s2, s3) = (s * s, s * s * s);
    (v0 * ((2.0 * s3) - (3.0 * s2) + 1.0))
        + (out0 * ((s3 - (2.0 * s2) + s) * span))
        + (v1 * ((-2.0 * s3) + (3.0 * s2)))
        + (in1 * ((s3 - s2) * span))
}

/// Each time a cubic between `channel`'s keys is sampled at: its keys, and [`RESAMPLED`] a second
/// between them; with the key each is after and how far on from it.
fn resampled_times(channel: &Channel) -> Vec<(f32, usize, f32)> {
    let mut times = Vec::new();
    for (at, pair) in channel.times.windows(2).enumerate() {
        let span = pair[1] - pair[0];
        let steps = (span * RESAMPLED).ceil().max(1.0) as usize;
        for step in 0..steps {
            let s = step as f32 / steps as f32;
            times.push((pair[0] + (span * s), at, s));
        }
    }
    let last = channel.times.len() - 1;
    times.push((channel.times[last], last, 0.0));
    times
}

/// A position's or a scale's channel as a curve of each axis.
fn axes(channel: &Channel, tolerance: Tolerance) -> Vec<ClipCurve> {
    let part = if channel.property == Property::Scale { Part::Scale } else { Part::Translation };
    let Some(fields) = part.fields() else {
        return Vec::new();
    };
    let ease = ease_of(channel.interpolation);
    let cubic = channel.interpolation == Interpolation::CubicSpline;
    fields
        .into_iter()
        .enumerate()
        .map(|(axis, field)| {
            let keys = channel
                .times
                .iter()
                .enumerate()
                .map(|(at, &time)| {
                    let (into, value, out) = key_of(channel, 3, at);
                    CurveKey {
                        time,
                        value: value[axis],
                        ease,
                        slope_in: cubic.then(|| into[axis]),
                        slope_out: cubic.then(|| out[axis]),
                    }
                })
                .collect();
            fewer_curve(
                ClipCurve {
                    path: channel.target.clone(),
                    field: field.to_owned(),
                    unit: LengthUnit::Px,
                    smooth: cubic,
                    keys,
                },
                tolerance.length,
            )
        })
        .collect()
}

/// A rotation's channel as orientations: its keys held or straight as it says, and a cubic's
/// sampled; see the module's notes.
fn turns(channel: &Channel, tolerance: Tolerance) -> ClipOrientation {
    let quat = |values: &[f32]| Vec4::new(values[0], values[1], values[2], values[3]);
    let keys: Vec<OrientationKey> = if channel.interpolation == Interpolation::CubicSpline {
        resampled_times(channel)
            .into_iter()
            .map(|(time, at, s)| {
                let (_, v0, out0) = key_of(channel, 4, at);
                let rotation = if s == 0.0 {
                    quat(v0)
                } else {
                    let span = channel.times[at + 1] - channel.times[at];
                    let (in1, v1, _) = key_of(channel, 4, at + 1);
                    hermite(quat(v0), quat(out0), quat(v1), quat(in1), span, s)
                };
                OrientationKey {
                    time,
                    rotation: Quat::from_vec4(rotation).normalize(),
                    ease: KeyEase::Linear,
                }
            })
            .collect()
    } else {
        let ease = ease_of(channel.interpolation);
        channel
            .times
            .iter()
            .enumerate()
            .map(|(at, &time)| OrientationKey {
                time,
                rotation: Quat::from_vec4(quat(key_of(channel, 4, at).1)).normalize(),
                ease,
            })
            .collect()
    };
    fewer_orientations(
        ClipOrientation { path: channel.target.clone(), field: None, smooth: false, keys },
        tolerance.degrees,
    )
}

/// Bevy's targets of the mesh of the node at `path` - its shapes, each frame of a shape of
/// in-betweens one ([`crate::shapes::FRAME`]) - where they are `width`, a key of its weights
/// channel; none where they are not known.
fn shape_targets(
    described: Option<&Description>,
    contents: Option<&crate::model::Contents>,
    path: &[String],
    width: usize,
) -> Option<Vec<String>> {
    let described = described?;
    let node = described.paths.iter().position(|named| named.as_slice() == path)?;
    let mesh = described.meshes.get(described.nodes.get(node)?.mesh?)?;
    let drawn = mesh.primitives.iter().find_map(|primitive| {
        contents?
            .meshes
            .iter()
            .find(|row| row.label == primitive.label)
            .map(|row| row.shapes.clone())
            .filter(|names| names.len() == width)
    });
    drawn.or_else(|| {
        (mesh.shapes.len() == width)
            .then(|| mesh.shapes.iter().map(|shape| shape.name.clone()).collect())
    })
}

/// A channel of blend shapes' weights as a curve of each shape's, Bevy's targets `names`.
fn weights(channel: &Channel, names: &[String], tolerance: Tolerance) -> Vec<ClipCurve> {
    let targets = crate::shapes::Targets(names);
    let shapes: Vec<&str> = targets.names().collect();
    let width = names.len();
    let cubic = channel.interpolation == Interpolation::CubicSpline;
    // A shape is a target where each is a shape of one frame; a cubic's tangents are then its own.
    let whole = shapes.len() == width;

    let mut keyed: Vec<Vec<CurveKey>> = vec![Vec::new(); shapes.len()];
    if cubic && !whole {
        for (time, at, s) in resampled_times(channel) {
            let (_, v0, out0) = key_of(channel, width, at);
            let drawn: Vec<f32> = if s == 0.0 {
                v0.to_vec()
            } else {
                let span = channel.times[at + 1] - channel.times[at];
                let (in1, v1, _) = key_of(channel, width, at + 1);
                (0..width).map(|n| hermite(v0[n], out0[n], v1[n], in1[n], span, s)).collect()
            };
            for (shape, weight) in targets.gather(&drawn).into_iter().enumerate() {
                keyed[shape].push(CurveKey::eased(time, weight, KeyEase::Linear));
            }
        }
    } else {
        let ease = ease_of(channel.interpolation);
        for (at, &time) in channel.times.iter().enumerate() {
            let (into, value, out) = key_of(channel, width, at);
            for (shape, weight) in targets.gather(value).into_iter().enumerate() {
                keyed[shape].push(CurveKey {
                    time,
                    value: weight,
                    ease,
                    slope_in: cubic.then(|| into[shape]),
                    slope_out: cubic.then(|| out[shape]),
                });
            }
        }
    }

    shapes
        .iter()
        .zip(keyed)
        .map(|(shape, keys)| {
            fewer_curve(
                ClipCurve {
                    path: channel.target.clone(),
                    field: format!("{}.{shape}", crate::shapes::LIST),
                    unit: LengthUnit::Px,
                    smooth: cubic,
                    keys,
                },
                tolerance.weight,
            )
        })
        .collect()
}

/// The fewest keys of `count` that still make what they made, each run of left-out keys between
/// two kept ones checked by `strays`: whether the two kept, `from` and `to`, stray further than
/// allowed from what the keys made between them. The first and last are always kept.
fn kept(count: usize, strays: impl Fn(usize, usize) -> bool) -> Vec<usize> {
    // How far a run of left-out keys is checked for: a curve of a thousand frames still reduces to
    // a key every hundred where nothing moves, in a time that grows with its keys.
    const LONGEST: usize = 128;
    if count <= 2 {
        return (0..count).collect();
    }
    let mut kept = vec![0];
    let mut from = 0;
    let mut to = 2;
    while to < count {
        if to - from > LONGEST || strays(from, to) {
            from = to - 1;
            kept.push(from);
        }
        to += 1;
    }
    kept.push(count - 1);
    kept
}

/// The times `curve`'s keys from `from` to `to` are checked at: each key between, and halfway
/// between each two.
fn checked_times(
    times: impl Fn(usize) -> f32,
    from: usize,
    to: usize,
) -> impl Iterator<Item = f32> {
    (from..to).flat_map(move |at| {
        let (here, next) = (times(at), times(at + 1));
        [here, (here + next) / 2.0]
    })
}

/// `curve` with the keys its neighbors make to within `tolerance` left out; see the module's notes.
fn fewer_curve(curve: ClipCurve, tolerance: f32) -> ClipCurve {
    if tolerance <= 0.0 {
        return curve;
    }
    let keep = kept(curve.keys.len(), |from, to| {
        let between = ClipCurve { keys: vec![curve.keys[from], curve.keys[to]], ..curve.clone() };
        checked_times(|at| curve.keys[at].time, from, to)
            .any(|time| (between.sample(time) - curve.sample(time)).abs() > tolerance)
    });
    let keys = keep.into_iter().map(|at| curve.keys[at]).collect();
    ClipCurve { keys, ..curve }
}

/// How far apart two rotations are, in degrees: from the chord between them, which keeps the
/// small angles an arccosine of their dot product loses in an `f32`.
fn degrees_apart(a: Quat, b: Quat) -> f32 {
    let chord = if a.dot(b) < 0.0 { a + b } else { a - b };
    (4.0 * (chord.length() / 2.0).min(1.0).asin()).to_degrees()
}

/// `track` with the keys its neighbors make to within `tolerance` degrees left out.
fn fewer_orientations(track: ClipOrientation, tolerance: f32) -> ClipOrientation {
    if tolerance <= 0.0 {
        return track;
    }
    let keep = kept(track.keys.len(), |from, to| {
        let between =
            ClipOrientation { keys: vec![track.keys[from], track.keys[to]], ..track.clone() };
        checked_times(|at| track.keys[at].time, from, to)
            .any(|time| degrees_apart(between.sample(time), track.sample(time)) > tolerance)
    });
    let keys = keep.into_iter().map(|at| track.keys[at]).collect();
    ClipOrientation { keys, ..track }
}

/// `root` with the samples its neighbors make to within `tolerance` left out: its travel and its
/// turn, each straight from a sample to the next as it plays.
fn fewer_root(root: &RootCurve, tolerance: Tolerance) -> RootCurve {
    if tolerance.length <= 0.0 && tolerance.turn <= 0.0 {
        return root.clone();
    }
    let keep = kept(root.times.len(), |from, to| {
        let between = RootCurve {
            times: vec![root.times[from], root.times[to]],
            moves: vec![root.moves[from], root.moves[to]],
            turns: vec![root.turns[from], root.turns[to]],
            from_top: root.from_top,
        };
        checked_times(|at| root.times[at], from, to).any(|time| {
            let ((moved, turned), (was, turn)) = (between.at(time), root.at(time));
            moved.distance(was) > tolerance.length || (turned - turn).abs() > tolerance.turn
        })
    });
    RootCurve {
        times: keep.iter().map(|&at| root.times[at]).collect(),
        moves: keep.iter().map(|&at| root.moves[at]).collect(),
        turns: keep.iter().map(|&at| root.turns[at]).collect(),
        from_top: root.from_top,
    }
}

/// Makes `copy` last `duration` seconds, as the clip did, where nothing on it reaches so far: its
/// first curve's last value, or its first orientation's, held to then.
fn hold_to(copy: &mut ClipFile, duration: f32) {
    if copy.duration() >= duration || !duration.is_finite() {
        return;
    }
    if let Some(curve) = copy.curves.iter_mut().find(|curve| !curve.keys.is_empty()) {
        let value = curve.sample(duration);
        curve.keys.push(CurveKey::eased(duration, value, KeyEase::Constant));
    } else if let Some(track) = copy.orientations.iter_mut().find(|track| !track.keys.is_empty()) {
        let rotation = track.sample(duration);
        track.keys.push(OrientationKey { time: duration, rotation, ease: KeyEase::Constant });
    }
}

#[cfg(test)]
mod tests;
