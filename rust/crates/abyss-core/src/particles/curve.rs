//! A number along a span from 0 to 1 — an emitter's cycle, a particle's life — by keys it passes
//! through, each key saying how the curve leaves and reaches it.
//!
//! # Between two keys
//!
//! A cubic Bézier from one key to the next. Its first handle leaves the first key along that key's
//! slope out, as far as that key's weight out says — a share of the way to the next key in time — and
//! its second reaches the next key along that key's slope in, from as far back as its weight in says.
//! With both weights a third, the curve is the plain cubic those slopes make (a Hermite segment), and
//! is worked out as one; with others, the share of the way along in time is found first, by Newton's
//! method held by bisection, since time along a Bézier is not even.
//!
//! # A key's slopes, by its mode
//!
//! - **Auto**: smooth, and never past the keys either side — the slope Fritsch and Carlson give a
//!   monotone curve (SIAM J. Numer. Anal. 17, 1980), flat at a peak, a trough or an end — its weights
//!   a third.
//! - **Free**: as its handles say, the two the same slope; and **Broken**, each its own.
//! - **Linear**: straight to the keys either side.
//! - **Constant**: its value held to the next key, which the curve then jumps to.
//!
//! Before the first key it is the first's value, and after the last the last's.

use bevy_reflect::Reflect;
use bevy_reflect::prelude::ReflectDefault;

/// A number along a span from 0 to 1 by keys it passes through; see the module's notes.
#[derive(Debug, Clone, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleCurve {
    /// Its keys, in the order of their times.
    pub keys: Vec<ParticleKey>,
}

/// How a key's slopes are worked out; see the module's notes.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum ParticleKeyMode {
    /// Smooth, and never past the keys either side.
    #[default]
    Auto = 0,
    /// As its handles say, the two the same slope.
    Free = 1,
    /// As its handles say, each its own.
    Broken = 2,
    /// Straight to the keys either side.
    Linear = 3,
    /// Its value held to the next key.
    Constant = 4,
}

/// The weight a handle has unless it says another: a third of the way to the next key, which makes
/// the curve between them a plain cubic.
pub const THIRD: f32 = 1.0 / 3.0;

/// The least a handle's weight may be, so a curve's way along in time always moves on.
const LEAST_WEIGHT: f32 = 0.01;

/// A key of a [`ParticleCurve`]: where along it, what it is there, and how the curve leaves and
/// reaches it.
#[derive(Debug, Clone, Copy, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleKey {
    /// Where along it, from 0 to 1.
    pub time: f32,
    /// What it is there.
    pub value: f32,
    /// How steeply the curve reaches it, in value a unit of time: Free and Broken.
    pub in_slope: f32,
    /// How steeply the curve leaves it: Free and Broken.
    pub out_slope: f32,
    /// How far back toward the key before its handle in reaches, as a share of the way in time: Free
    /// and Broken.
    pub in_weight: f32,
    /// How far toward the key after its handle out reaches: Free and Broken.
    pub out_weight: f32,
    /// How its slopes are worked out.
    pub mode: ParticleKeyMode,
}

impl Default for ParticleKey {
    fn default() -> Self {
        Self::at(0.0, 0.0)
    }
}

impl ParticleKey {
    /// A key at `time` holding `value`, smooth as Auto makes it.
    pub fn at(time: f32, value: f32) -> Self {
        Self {
            time,
            value,
            in_slope: 0.0,
            out_slope: 0.0,
            in_weight: THIRD,
            out_weight: THIRD,
            mode: ParticleKeyMode::Auto,
        }
    }
}

impl Default for ParticleCurve {
    /// One all the way along.
    fn default() -> Self {
        Self { keys: vec![ParticleKey::at(0.0, 1.0), ParticleKey::at(1.0, 1.0)] }
    }
}

impl ParticleCurve {
    /// What it is `t` of the way along; nothing for a curve with no keys.
    pub fn at(&self, t: f32) -> f32 {
        let keys = &self.keys;
        let (Some(first), Some(last)) = (keys.first(), keys.last()) else {
            return 0.0;
        };
        if t <= first.time {
            return first.value;
        }
        if t >= last.time {
            return last.value;
        }

        let after = keys.partition_point(|key| key.time <= t).clamp(1, keys.len() - 1);
        let (from, to) = (keys[after - 1], keys[after]);
        let span = to.time - from.time;
        if span <= f32::EPSILON {
            return to.value;
        }
        if from.mode == ParticleKeyMode::Constant {
            return from.value;
        }

        let (m0, w0) = (self.slope_out(after - 1), self.weight_out(after - 1));
        let (m1, w1) = (self.slope_in(after), self.weight_in(after));
        let s = (t - from.time) / span;
        if (w0 - THIRD).abs() < 1e-4 && (w1 - THIRD).abs() < 1e-4 {
            return hermite(from.value, m0 * span, to.value, m1 * span, s);
        }

        // Where along the Bézier its time is s: its time is 0, w0, 1 − w1, 1 at its four points.
        let u = along(w0, 1.0 - w1, s);
        let (y1, y2) = (from.value + (m0 * w0 * span), to.value - (m1 * w1 * span));
        bezier(from.value, y1, y2, to.value, u)
    }

    /// The highest it reaches: its keys' and, where a handle takes it past them, its highest of a
    /// hundred points along it.
    pub fn most(&self) -> f32 {
        if self.keys.is_empty() {
            return 0.0;
        }

        let keys = self.keys.iter().map(|key| key.value).fold(f32::MIN, f32::max);
        (0..=100).map(|step| self.at(step as f32 / 100.0)).fold(keys, f32::max)
    }

    /// The slope the curve leaves key `at` with.
    pub fn slope_out(&self, at: usize) -> f32 {
        let key = self.keys[at];
        match key.mode {
            ParticleKeyMode::Auto => self.monotone(at),
            ParticleKeyMode::Free | ParticleKeyMode::Broken => key.out_slope,
            ParticleKeyMode::Linear => self.secant(at),
            ParticleKeyMode::Constant => 0.0,
        }
    }

    /// The slope the curve reaches key `at` with.
    pub fn slope_in(&self, at: usize) -> f32 {
        let key = self.keys[at];
        match key.mode {
            ParticleKeyMode::Auto => self.monotone(at),
            ParticleKeyMode::Free | ParticleKeyMode::Broken | ParticleKeyMode::Constant => {
                key.in_slope
            }
            ParticleKeyMode::Linear if at > 0 => self.secant(at - 1),
            ParticleKeyMode::Linear => 0.0,
        }
    }

    /// How far key `at`'s handle out reaches.
    pub fn weight_out(&self, at: usize) -> f32 {
        let key = self.keys[at];
        match key.mode {
            ParticleKeyMode::Free | ParticleKeyMode::Broken => {
                key.out_weight.clamp(LEAST_WEIGHT, 1.0)
            }
            _ => THIRD,
        }
    }

    /// How far key `at`'s handle in reaches.
    pub fn weight_in(&self, at: usize) -> f32 {
        let key = self.keys[at];
        match key.mode {
            ParticleKeyMode::Free | ParticleKeyMode::Broken | ParticleKeyMode::Constant => {
                key.in_weight.clamp(LEAST_WEIGHT, 1.0)
            }
            _ => THIRD,
        }
    }

    /// The slope from key `from` straight to the next; nothing after the last.
    fn secant(&self, from: usize) -> f32 {
        let keys = &self.keys;
        if from + 1 >= keys.len() {
            return 0.0;
        }

        let span = keys[from + 1].time - keys[from].time;
        if span <= f32::EPSILON { 0.0 } else { (keys[from + 1].value - keys[from].value) / span }
    }

    /// Fritsch and Carlson's slope at key `at`: flat at a peak, a trough or an end, otherwise the
    /// mean of the two either side, held to three times the steeper.
    fn monotone(&self, at: usize) -> f32 {
        if at == 0 || at + 1 >= self.keys.len() {
            return 0.0;
        }

        let (before, after) = (self.secant(at - 1), self.secant(at));
        if before * after <= 0.0 {
            return 0.0;
        }

        let mean = (before + after) / 2.0;
        let most = 3.0 * before.abs().min(after.abs());
        mean.clamp(-most, most)
    }
}

/// A cubic from `a` to `b`, leaving with slope `ma` and reaching with `mb` over the span, at `s`.
fn hermite(a: f32, ma: f32, b: f32, mb: f32, s: f32) -> f32 {
    let (s2, s3) = (s * s, s * s * s);
    (((2.0 * s3) - (3.0 * s2) + 1.0) * a)
        + ((s3 - (2.0 * s2) + s) * ma)
        + (((-2.0 * s3) + (3.0 * s2)) * b)
        + ((s3 - s2) * mb)
}

/// A cubic Bézier through `p0` to `p3`, its handles `p1` and `p2`, at `u`.
fn bezier(p0: f32, p1: f32, p2: f32, p3: f32, u: f32) -> f32 {
    let v = 1.0 - u;
    (v * v * v * p0) + (3.0 * v * v * u * p1) + (3.0 * v * u * u * p2) + (u * u * u * p3)
}

/// The share of the way along a Bézier whose time is 0, `x1`, `x2`, 1 at its four points where its
/// time is `s`: Newton's method from `s`, held between what bisection has left.
fn along(x1: f32, x2: f32, s: f32) -> f32 {
    let (mut low, mut high) = (0.0f32, 1.0f32);
    let mut u = s;
    for _ in 0..12 {
        let x = bezier(0.0, x1, x2, 1.0, u) - s;
        if x.abs() < 1e-6 {
            return u;
        }
        if x > 0.0 {
            high = u;
        } else {
            low = u;
        }

        let v = 1.0 - u;
        let slope = (3.0 * v * v * x1) + (6.0 * v * u * (x2 - x1)) + (3.0 * u * u * (1.0 - x2));
        let next = if slope.abs() > 1e-6 { u - (x / slope) } else { f32::NAN };
        u = if next > low && next < high { next } else { (low + high) / 2.0 };
    }

    u
}

#[cfg(test)]
mod tests {
    use super::*;

    fn curve(keys: &[ParticleKey]) -> ParticleCurve {
        ParticleCurve { keys: keys.to_vec() }
    }

    fn free(time: f32, value: f32, slope: f32, weight: f32) -> ParticleKey {
        ParticleKey {
            in_slope: slope,
            out_slope: slope,
            in_weight: weight,
            out_weight: weight,
            mode: ParticleKeyMode::Free,
            ..ParticleKey::at(time, value)
        }
    }

    /// Two Auto keys make the plain smooth step; their handles left at a third, Free keys with the
    /// same slopes make the same curve.
    #[test]
    fn free_keys_at_a_third_are_the_auto_curve() {
        let auto = curve(&[ParticleKey::at(0.0, 0.0), ParticleKey::at(1.0, 1.0)]);
        let flat = curve(&[free(0.0, 0.0, 0.0, THIRD), free(1.0, 1.0, 0.0, THIRD)]);
        for step in 0..=10 {
            let t = step as f32 / 10.0;
            assert!((auto.at(t) - flat.at(t)).abs() < 1e-5, "at {t}");
        }
        assert!((auto.at(0.5) - 0.5).abs() < 1e-5);
    }

    /// A handle's slope tilts the curve as it leaves its key, and its weight how long it keeps to it:
    /// a heavier handle out keeps the curve lower longer after a key leaving flat.
    #[test]
    fn a_handles_slope_and_weight_shape_the_curve() {
        let steep = curve(&[free(0.0, 0.0, 4.0, THIRD), free(1.0, 1.0, 0.0, THIRD)]);
        assert!(steep.at(0.1) > 0.25, "leaves steeply: {}", steep.at(0.1));

        let light = curve(&[free(0.0, 0.0, 0.0, 0.1), free(1.0, 1.0, 0.0, 0.1)]);
        let heavy = curve(&[free(0.0, 0.0, 0.0, 0.9), free(1.0, 1.0, 0.0, 0.9)]);
        assert!(heavy.at(0.25) < light.at(0.25), "{} against {}", heavy.at(0.25), light.at(0.25));
        assert!(
            (heavy.at(0.5) - 0.5).abs() < 1e-3 && (light.at(0.5) - 0.5).abs() < 1e-3,
            "both through the middle"
        );
        assert!((heavy.at(1.0) - 1.0).abs() < 1e-6 && heavy.at(0.0) == 0.0);
    }

    /// Broken keys leave and reach at their own slopes; Linear goes straight between keys; Constant
    /// holds its value to the next.
    #[test]
    fn broken_linear_and_constant_keys() {
        let broken = ParticleKey {
            in_slope: 0.0,
            out_slope: -2.0,
            mode: ParticleKeyMode::Broken,
            ..ParticleKey::at(0.5, 1.0)
        };
        let peak = curve(&[ParticleKey::at(0.0, 0.0), broken, ParticleKey::at(1.0, 0.0)]);
        assert!((peak.slope_out(1) + 2.0).abs() < 1e-6 && peak.slope_in(1).abs() < 1e-6);

        let linear = ParticleKey { mode: ParticleKeyMode::Linear, ..ParticleKey::at(0.0, 0.0) };
        let straight = curve(&[
            linear,
            ParticleKey { mode: ParticleKeyMode::Linear, ..ParticleKey::at(1.0, 2.0) },
        ]);
        assert!((straight.at(0.25) - 0.5).abs() < 1e-5, "{}", straight.at(0.25));

        let held = ParticleKey { mode: ParticleKeyMode::Constant, ..ParticleKey::at(0.0, 3.0) };
        let step = curve(&[held, ParticleKey::at(1.0, 7.0)]);
        assert_eq!((step.at(0.99), step.at(1.0)), (3.0, 7.0));
    }

    /// Time along a Bézier is found where it is asked for, its handles anywhere between.
    #[test]
    fn time_along_a_bezier_is_found() {
        for (x1, x2) in [(0.1, 0.9), (0.9, 0.1), (0.01, 0.99), (0.5, 0.5)] {
            for step in 0..=20 {
                let s = step as f32 / 20.0;
                let u = along(x1, x2, s);
                assert!((bezier(0.0, x1, x2, 1.0, u) - s).abs() < 1e-4, "{x1} {x2} at {s}: {u}");
            }
        }
    }

    /// The most a curve reaches is past its keys where a handle takes it there.
    #[test]
    fn the_most_counts_what_a_handle_overshoots() {
        let over = curve(&[free(0.0, 0.0, 6.0, 0.5), free(1.0, 1.0, -6.0, 0.5)]);
        assert!(over.most() > 1.2, "{}", over.most());
        assert_eq!(curve(&[]).most(), 0.0);
    }
}
