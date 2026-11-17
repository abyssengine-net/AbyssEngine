//! A take cut to a stretch of it: the clips a model's import settings make of one of its file's
//! animations, each from its first time to its last, as the settings' `clips` list says
//! ([`super::animation::ClipCut`]).
//!
//! # The curve stays the curve
//!
//! Each channel keeps its keys between the two times, moved so the first time is zero, and is given
//! a key at either end where it has none there: what the channel has at that moment, as it plays.
//! A step's is the key before; a straight line's lies on the line, a rotation's on the arc between
//! its two keys as Bevy turns along it; a cubic spline's is the spline's value there with its slope
//! on both sides, so the piece from it to the next key is the same piece of the same cubic as
//! before. Before a channel's first key, and after its last, it holds still.

use bevy_math::Quat;

use super::animation::{Channel, Interpolation, Property};

/// Within how much of a cut a key is taken as on it, in seconds.
const ON: f32 = 1e-5;

/// `channels` cut to `from` .. `to`, in seconds, `from` made zero; see the module's notes.
pub(crate) fn cut(channels: &[Channel], from: f32, to: f32) -> Vec<Channel> {
    channels.iter().filter_map(|channel| cut_channel(channel, from, to)).collect()
}

fn cut_channel(channel: &Channel, from: f32, to: f32) -> Option<Channel> {
    let cubic = channel.interpolation == Interpolation::CubicSpline;
    let keys = channel.times.len();
    let width = width_of(channel)?;
    let block = width * if cubic { 3 } else { 1 };

    let mut times = Vec::new();
    let mut values = Vec::new();

    let kept: Vec<usize> = (0..keys)
        .filter(|&at| channel.times[at] >= from - ON && channel.times[at] <= to + ON)
        .collect();
    if kept.first().is_none_or(|&first| channel.times[first] > from + ON) {
        times.push(0.0);
        made(&mut values, cubic, at(channel, width, from));
    }
    for &key in &kept {
        times.push((channel.times[key] - from).max(0.0));
        values.extend_from_slice(&channel.values[key * block..(key + 1) * block]);
    }
    if kept.last().is_none_or(|&last| channel.times[last] < to - ON) && to - from > ON {
        times.push(to - from);
        made(&mut values, cubic, at(channel, width, to));
    }

    Some(Channel {
        target: channel.target.clone(),
        property: channel.property,
        interpolation: channel.interpolation,
        times,
        values,
    })
}

/// A key made at a cut: its value, and for a cubic spline its slope as both its tangents.
fn made(values: &mut Vec<f32>, cubic: bool, (value, slope): (Vec<f32>, Vec<f32>)) {
    if cubic {
        values.extend_from_slice(&slope);
        values.extend_from_slice(&value);
        values.extend_from_slice(&slope);
    } else {
        values.extend_from_slice(&value);
    }
}

/// How many numbers one of a channel's values is: 3 for a translation or a scale, 4 for a rotation,
/// one for each blend shape for weights; none for a channel whose numbers do not fit its keys.
fn width_of(channel: &Channel) -> Option<usize> {
    let keys = channel.times.len();
    let per = if channel.interpolation == Interpolation::CubicSpline { 3 } else { 1 };
    if keys == 0 || !channel.values.len().is_multiple_of(keys * per) {
        return None;
    }
    let width = channel.values.len() / (keys * per);
    (width > 0).then_some(width)
}

/// What `channel` has at `time`, and how fast it is changing there, per second: its value, held
/// before its first key and after its last; a cubic spline's slope, none for any other.
pub(crate) fn at(channel: &Channel, width: usize, time: f32) -> (Vec<f32>, Vec<f32>) {
    let cubic = channel.interpolation == Interpolation::CubicSpline;
    let block = width * if cubic { 3 } else { 1 };
    let start = if cubic { width } else { 0 };
    let value = |key: usize| &channel.values[key * block + start..key * block + start + width];
    let still = vec![0.0; width];
    let times = &channel.times;
    let last = times.len() - 1;

    if time <= times[0] {
        return (value(0).to_vec(), still);
    }
    if time >= times[last] {
        return (value(last).to_vec(), still);
    }
    let key = times.partition_point(|&each| each <= time) - 1;
    let span = times[key + 1] - times[key];
    if span <= 0.0 {
        return (value(key).to_vec(), still);
    }
    let along = (time - times[key]) / span;

    match channel.interpolation {
        Interpolation::Step => (value(key).to_vec(), still),
        Interpolation::Linear if channel.property == Property::Rotation && width == 4 => {
            let [a, b] = [value(key), value(key + 1)]
                .map(|each| Quat::from_xyzw(each[0], each[1], each[2], each[3]));
            (a.slerp(b, along).to_array().to_vec(), still)
        }
        Interpolation::Linear => {
            let (a, b) = (value(key), value(key + 1));
            ((0..width).map(|at| a[at] + (b[at] - a[at]) * along).collect(), still)
        }
        Interpolation::CubicSpline => {
            // Hermite's, its tangents per second as glTF gives them (glTF 2.0, Appendix C).
            let s = along;
            let (s2, s3) = (s * s, s * s * s);
            let (h00, h10, h01, h11) =
                (2.0 * s3 - 3.0 * s2 + 1.0, s3 - 2.0 * s2 + s, -2.0 * s3 + 3.0 * s2, s3 - s2);
            let (d00, d10, d01, d11) = (
                6.0 * s2 - 6.0 * s,
                3.0 * s2 - 4.0 * s + 1.0,
                -6.0 * s2 + 6.0 * s,
                3.0 * s2 - 2.0 * s,
            );
            let out =
                |key: usize| &channel.values[key * block + 2 * width..key * block + 3 * width];
            let into = |key: usize| &channel.values[key * block..key * block + width];
            let (v0, b0, v1, a1) = (value(key), out(key), value(key + 1), into(key + 1));
            let mut now = Vec::with_capacity(width);
            let mut slope = Vec::with_capacity(width);
            for at in 0..width {
                now.push(h00 * v0[at] + h10 * span * b0[at] + h01 * v1[at] + h11 * span * a1[at]);
                slope.push(
                    (d00 * v0[at] + d10 * span * b0[at] + d01 * v1[at] + d11 * span * a1[at])
                        / span,
                );
            }
            (now, slope)
        }
    }
}
