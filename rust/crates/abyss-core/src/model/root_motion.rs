//! A clip's root motion, taken out of it as its model is imported: what the clip's root bone does,
//! split into the travel and the turning the animator's entity is to be given
//! ([`crate::animation::root`]) and the rest, which the bone keeps.
//!
//! # The root bone
//!
//! The bone whose motion it is is named in the model's import settings, by its path; where they
//! name none, it is the skeleton's top bone: the node nearest the model's root that a clip carries
//! from place to place and is a joint of its skins or above one, or with none such the joint
//! nearest the root; for a file of clips alone, with no skin, the nodes its clips move stand for
//! the joints. The node a file's top was folded into the model's root as can be it, as a file of
//! clips alone with its hips at the top has it: its clips' channel of that node lands on the bone
//! of that name in the model they are played on, and the entity is moved there; see
//! [`crate::animation::root`].
//!
//! # What is taken out
//!
//! The bone is followed through the clip in the animator's space - it and every node above it, as
//! the clip moves them or as they stand - at each of their keys and sixty times a second besides.
//! From where it is and how it is turned at each moment, against its first frame:
//!
//! - **Moves** takes its travel along the ground, across X and Z;
//! - **Height** its rising and falling, along Y;
//! - **Turns** its turning about the up axis: the part about Y of how it has turned since its
//!   first frame, its twist, which leaves its leaning and rolling in the clip.
//!
//! What is taken is a frame moving with the bone - `F(t)`, the travel, then the turning - and
//! the bone keeps what is left of it in that frame, `F(t)^-1 * bone(t)`, so the entity moved by
//! `F` and the bone posed by what is left of it are where the clip had the bone, exactly. The bone's
//! translation and rotation are written again as keys at each of those moments, straight between
//! them; its scale is left as it was.

use bevy_math::{Affine3A, Quat, Vec3, Vec4};
use bevy_platform::collections::HashMap;

use super::animation::{Channel, Clip, Interpolation, Property, RootParts};
use crate::animation::root::RootCurve;

/// How many times a second the bone is followed besides at its keys, so a smooth curve's motion,
/// and what is left of a bone turned back as it travels, are kept between keys as they were played.
const SAMPLES_PER_SECOND: f32 = 60.0;

/// A node's transform where the clip does not move it: as it stands.
#[derive(Debug, Clone, Copy, PartialEq)]
pub(crate) struct Rest {
    pub translation: Vec3,
    pub rotation: Quat,
    pub scale: Vec3,
}

/// The skeleton's top bone, `joints` being every skin's joints by their paths (or for a file of
/// clips alone, the nodes they move): the node nearest the model's root of those some clip moves
/// (`moving`), as a skeleton's hips are moved, that is a joint or above one; and where none is,
/// the joint nearest the root. Either the first of those as near; none for none. The file's top,
/// folded into the model's root and of no path, can be it. A still joint above the hips, as many
/// an exporter writes, is passed over so, and hips no vertex is weighted to, which a skin may
/// leave out of its joints, are found all the same.
pub(crate) fn top_bone(
    joints: impl IntoIterator<Item = Vec<String>>,
    moving: &[Vec<String>],
) -> Option<Vec<String>> {
    let joints: Vec<Vec<String>> = joints.into_iter().collect();
    moving
        .iter()
        .filter(|path| joints.iter().any(|joint| joint.starts_with(path)))
        .min_by_key(|path| path.len())
        .or_else(|| joints.iter().min_by_key(|path| path.len()))
        .cloned()
}

/// Whether a translation's or a rotation's keys change: any key away from the first, a cubic
/// spline's tangents not counted, a rotation and its negative being one.
pub(crate) fn changes(property: Property, interpolation: Interpolation, values: &[f32]) -> bool {
    let width = match property {
        Property::Translation => 3,
        Property::Rotation => 4,
        Property::Scale | Property::Weights => return false,
    };
    let cubic = interpolation == Interpolation::CubicSpline;
    let (stride, start) = if cubic { (width * 3, width) } else { (width, 0) };
    let key = |at: usize| -> Option<Vec4> {
        let from = at * stride + start;
        let value = values.get(from..from + width)?;
        Some(Vec4::new(value[0], value[1], value[2], value.get(3).copied().unwrap_or(0.0)))
    };
    let Some(first) = key(0) else {
        return false;
    };
    (1..values.len() / stride).filter_map(key).any(|key| {
        if width == 4 { key.dot(first).abs() < 1.0 - 1e-6 } else { key.distance(first) > 1e-4 }
    })
}

/// Takes the root motion `parts` say out of `clip`'s bone at `bone`, its nodes as they stand being
/// `rest`, and gives what was taken: none where the clip moves neither the bone nor anything above
/// it. A bone of no path is the file's top, folded into the model's root, with nothing above it.
pub(crate) fn extract(
    clip: &mut Clip,
    bone: &[String],
    rest: &HashMap<Vec<String>, Rest>,
    parts: RootParts,
) -> Option<RootCurve> {
    if !parts.any() {
        return None;
    }

    // The bone and every node above it, the nearest the root first, each with what moves it.
    let chain: Vec<Vec<String>> =
        (bone.len().min(1)..=bone.len()).map(|length| bone[..length].to_vec()).collect();
    let moved = |path: &[String], property: Property| {
        clip.channels.iter().find(|channel| channel.target == path && channel.property == property)
    };
    let mut times: Vec<f32> = Vec::new();
    for path in &chain {
        for property in [Property::Translation, Property::Rotation, Property::Scale] {
            if let Some(channel) = moved(path, property) {
                times.extend_from_slice(&channel.times);
            }
        }
    }
    if times.is_empty() || clip.duration <= 0.0 {
        return None;
    }
    let steps = (clip.duration * SAMPLES_PER_SECOND).ceil() as usize;
    times.extend((0..=steps).map(|step| (step as f32 / SAMPLES_PER_SECOND).min(clip.duration)));
    times.push(0.0);
    times.push(clip.duration);
    times.retain(|time| (0.0..=clip.duration).contains(time));
    times.sort_by(f32::total_cmp);
    times.dedup_by(|a, b| (*a - *b).abs() < 1e-5);

    // Each node of the chain at a moment: as the clip moves it, or as it stands.
    let local = |path: &[String], time: f32| {
        let stands = rest.get(path).copied().unwrap_or(Rest {
            translation: Vec3::ZERO,
            rotation: Quat::IDENTITY,
            scale: Vec3::ONE,
        });
        Rest {
            translation: moved(path, Property::Translation)
                .and_then(|channel| sample(channel, time))
                .map_or(stands.translation, |value| value.truncate()),
            rotation: moved(path, Property::Rotation)
                .and_then(|channel| sample(channel, time))
                .map_or(stands.rotation, |value| Quat::from_vec4(value).normalize()),
            scale: moved(path, Property::Scale)
                .and_then(|channel| sample(channel, time))
                .map_or(stands.scale, |value| value.truncate()),
        }
    };
    let matrix = |node: Rest| {
        Affine3A::from_scale_rotation_translation(node.scale, node.rotation, node.translation)
    };

    // The bone in the animator's space at each moment, and what is above it.
    let mut above = Vec::with_capacity(times.len());
    let mut bones = Vec::with_capacity(times.len());
    for &time in &times {
        let parent = chain[..chain.len() - 1]
            .iter()
            .fold(Affine3A::IDENTITY, |placed, path| placed * matrix(local(path, time)));
        let own = local(bone, time);
        let (_, parent_turn, _) = parent.to_scale_rotation_translation();
        above.push((parent, parent_turn));
        bones.push((
            parent.transform_point3(own.translation),
            (parent_turn * own.rotation).normalize(),
        ));
    }

    // What is taken out at each moment: the travel and the turning since the first.
    let (start, start_turn) = (bones[0].0, bones[0].1);
    let mut turns = Vec::with_capacity(times.len());
    let mut moves = Vec::with_capacity(times.len());
    let mut was = 0.0f32;
    for (at, &(position, rotation)) in bones.iter().enumerate() {
        let turned = if parts.turns { yaw(rotation * start_turn.inverse()) } else { 0.0 };
        // Kept going past a whole turn, rather than back round.
        let turned = if at == 0 { turned } else { was + wrap(turned - was) };
        was = turned;
        let travel = position - start;
        moves.push(Vec3::new(
            if parts.moves { travel.x } else { 0.0 },
            if parts.height { travel.y } else { 0.0 },
            if parts.moves { travel.z } else { 0.0 },
        ));
        turns.push(turned);
    }

    // What the bone keeps: what is left of it in the frame moving with it, in its parent.
    let mut translations = Vec::with_capacity(times.len() * 3);
    let mut rotations = Vec::with_capacity(times.len() * 4);
    for (at, &(position, rotation)) in bones.iter().enumerate() {
        let back = Quat::from_rotation_y(-turns[at]);
        let kept_position = back * (position - moves[at]);
        let kept_rotation = (back * rotation).normalize();
        let (parent, parent_turn) = above[at];
        let local_position = parent.inverse().transform_point3(kept_position);
        let local_rotation = (parent_turn.inverse() * kept_rotation).normalize();
        translations.extend_from_slice(&local_position.to_array());
        rotations.extend_from_slice(&local_rotation.to_array());
    }

    clip.channels.retain(|channel| {
        !(channel.target == bone
            && matches!(channel.property, Property::Translation | Property::Rotation))
    });
    clip.channels.push(Channel {
        target: bone.to_vec(),
        property: Property::Translation,
        interpolation: Interpolation::Linear,
        times: times.clone(),
        values: translations,
    });
    clip.channels.push(Channel {
        target: bone.to_vec(),
        property: Property::Rotation,
        interpolation: Interpolation::Linear,
        times: times.clone(),
        values: rotations,
    });

    Some(RootCurve { times, moves, turns, from_top: bone.is_empty() })
}

/// How far `rotation` turns about the up axis: the angle of its twist about Y.
fn yaw(rotation: Quat) -> f32 {
    2.0 * rotation.y.atan2(rotation.w)
}

/// An angle brought between a half turn back and a half turn on.
fn wrap(angle: f32) -> f32 {
    (angle + std::f32::consts::PI).rem_euclid(std::f32::consts::TAU) - std::f32::consts::PI
}

/// A translation's, a rotation's or a scale's value at `time`, as Bevy plays the channel: held
/// before its first key and past its last, held to the next key for a step, straight for a line -
/// the short way round for a rotation - and along the curve its tangents shape for a cubic
/// spline. None for blend shapes' weights.
pub(crate) fn sample(channel: &Channel, time: f32) -> Option<Vec4> {
    let width = match channel.property {
        Property::Translation | Property::Scale => 3,
        Property::Rotation => 4,
        Property::Weights => return None,
    };
    let cubic = channel.interpolation == Interpolation::CubicSpline;
    let per_key = if cubic { width * 3 } else { width };
    let value = |key: usize, part: usize| -> Vec4 {
        let start = key * per_key + part * width;
        let slice = &channel.values[start..start + width];
        if width == 3 {
            Vec4::new(slice[0], slice[1], slice[2], 0.0)
        } else {
            Vec4::from_slice(slice)
        }
    };
    let keys = channel.times.len();
    if keys == 0 || channel.values.len() < keys * per_key {
        return None;
    }
    let held = |key: usize| value(key, usize::from(cubic));
    if keys == 1 || time <= channel.times[0] {
        return Some(held(0));
    }
    if time >= channel.times[keys - 1] {
        return Some(held(keys - 1));
    }
    let after = channel.times.partition_point(|&at| at <= time);
    let before = after - 1;
    let span = channel.times[after] - channel.times[before];
    let along = if span > 0.0 { (time - channel.times[before]) / span } else { 0.0 };
    let rotation = channel.property == Property::Rotation;
    Some(match channel.interpolation {
        Interpolation::Step => held(before),
        Interpolation::Linear if rotation => {
            let (from, to) = (Quat::from_vec4(held(before)), Quat::from_vec4(held(after)));
            Vec4::from(from.slerp(to, along))
        }
        Interpolation::Linear => held(before).lerp(held(after), along),
        Interpolation::CubicSpline => {
            // glTF's: each key's tangent in, value and tangent out, the tangents per second.
            let (p0, m0) = (value(before, 1), value(before, 2) * span);
            let (p1, m1) = (value(after, 1), value(after, 0) * span);
            let (t, t2) = (along, along * along);
            let t3 = t2 * t;
            let mixed = p0 * (2.0 * t3 - 3.0 * t2 + 1.0)
                + m0 * (t3 - 2.0 * t2 + t)
                + p1 * (-2.0 * t3 + 3.0 * t2)
                + m1 * (t3 - t2);
            if rotation { mixed.normalize() } else { mixed }
        }
    })
}
