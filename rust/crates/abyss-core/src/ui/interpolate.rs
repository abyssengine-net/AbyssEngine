//! How a stylesheet's transition moves a color and a turn, as CSS moves them where bevy_flair moves
//! them otherwise (bevy_flair_style 0.8.1, `src/animations/reflect.rs`).
//!
//! - **A color** is mixed in Oklab, as flair mixes one, but each weighted by its alpha first (CSS
//!   Color 4, 12.3, "Interpolating with Alpha"). Unweighted, a color from none - an option of a
//!   dropdown with no background, hovered - went by way of a half-seen grey, as transparent black
//!   is dark.
//! - **A turn** goes the shorter way, as flair's does, but half a turn exactly goes the way the
//!   numbers go, as CSS turns between angles: from 45 degrees to 225 degrees clockwise, and back the other way.
//!   Flair's took whichever way the rounding of the two angles' sines said, so an arrow turned
//!   over as a dropdown opened sometimes one way and sometimes the other.
//!
//! What `@keyframes` move is flair's as it is: its easing between keyframes is its own.

use std::f32::consts::{PI, TAU};
use std::sync::Arc;

use bevy_color::{Color, Oklaba};
use bevy_curve::{Curve, Interval};
use bevy_ecs::reflect::AppTypeRegistry;
use bevy_flair::core::ReflectValue;
use bevy_flair::style::animations::ReflectAnimatable;
use bevy_math::Rot2;

/// Gives a transition of a color and of a turn the engine's way of moving, keeping flair's for
/// `@keyframes`.
pub(crate) fn install(app: &mut bevy_app::App) {
    let registry = app.world().resource::<AppTypeRegistry>().clone();
    let mut registry = registry.write();
    for (type_id, transition) in [
        (std::any::TypeId::of::<Color>(), color_transition as TransitionFn),
        (std::any::TypeId::of::<Rot2>(), turn_transition as TransitionFn),
    ] {
        if let Some(registration) = registry.get_mut(type_id)
            && let Some(flairs) = registration.data::<ReflectAnimatable>().cloned()
        {
            registration
                .insert(ReflectAnimatable { create_property_transition_fn: transition, ..flairs });
        }
    }
}

type TransitionFn =
    fn(Option<ReflectValue>, ReflectValue) -> Arc<dyn Curve<ReflectValue> + Send + Sync>;

/// A transition from `start`, or what flair starts one from where there is none, to `end`.
fn color_transition(
    start: Option<ReflectValue>,
    end: ReflectValue,
) -> Arc<dyn Curve<ReflectValue> + Send + Sync> {
    let start = start.and_then(|start| start.downcast_value::<Color>().ok()).unwrap_or_default();
    let end = end.downcast_value::<Color>().unwrap_or_default();
    Arc::new(Between { start, end, by: mixed })
}

/// A transition from the turn `start` to `end`.
fn turn_transition(
    start: Option<ReflectValue>,
    end: ReflectValue,
) -> Arc<dyn Curve<ReflectValue> + Send + Sync> {
    let start = start.and_then(|start| start.downcast_value::<Rot2>().ok()).unwrap_or_default();
    let end = end.downcast_value::<Rot2>().unwrap_or_default();
    Arc::new(Between { start, end, by: turned })
}

/// `start` and `end` a part `t` of the way between, by `by`: before 0 and past 1 as well, for an
/// easing that overshoots.
struct Between<T> {
    start: T,
    end: T,
    by: fn(T, T, f32) -> T,
}

impl<T: Copy + Send + Sync + bevy_reflect::FromReflect> Curve<ReflectValue> for Between<T> {
    fn domain(&self) -> Interval {
        Interval::UNIT
    }

    fn sample_unchecked(&self, t: f32) -> ReflectValue {
        ReflectValue::new((self.by)(self.start, self.end, t))
    }
}

/// `from` and `to` mixed a part `t` of the way, in Oklab, each weighted by its alpha.
pub(crate) fn mixed(from: Color, to: Color, t: f32) -> Color {
    let (from, to) = (Oklaba::from(from), Oklaba::from(to));
    let alpha = from.alpha + (to.alpha - from.alpha) * t;
    if alpha <= f32::EPSILON {
        return Color::Oklaba(Oklaba { alpha: 0.0, ..to });
    }
    let part = |a: f32, b: f32| (a * from.alpha + (b * to.alpha - a * from.alpha) * t) / alpha;
    Color::Oklaba(Oklaba::new(
        part(from.lightness, to.lightness),
        part(from.a, to.a),
        part(from.b, to.b),
        alpha.min(1.0),
    ))
}

/// The turn `from` turned a part `t` of the way to `to`: the shorter way, or for half a turn the way
/// the angles go, each from 0 degrees to 360 degrees.
pub(crate) fn turned(from: Rot2, to: Rot2, t: f32) -> Rot2 {
    let mut by = from.angle_to(to);
    if (by.abs() - PI).abs() < 1e-3 {
        let (start, end) = (from.as_radians().rem_euclid(TAU), to.as_radians().rem_euclid(TAU));
        by = if end >= start { PI } else { -PI };
    }
    from * Rot2::radians(by * t)
}

#[cfg(test)]
mod tests;
