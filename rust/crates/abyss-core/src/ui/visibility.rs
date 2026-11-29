//! A UI element hidden by a stylesheet as its transition ends, as a browser hides one. CSS's
//! `visibility` does not move between its values; while it is transitioned it is `visible` the
//! whole way where either end is (CSS Transitions Level 1, 3.1, "visibility"), and the end's after.
//! So a panel closing plays its transition out before it is hidden, and takes no more clicks
//! (bevy_ui 0.20.1, `src/picking_backend.rs:185-192`), the web's own recipe:
//!
//! ```css
//! .panel { visibility: hidden; opacity: 0; transition: opacity 0.2s, visibility 0.2s; }
//! .panel.open { visibility: visible; opacity: 1; }
//! ```
//!
//! bevy_flair transitions a property only where its value's type says how
//! (`ReflectAnimatable`; bevy_flair_style 0.8.1, `src/components/properties.rs:108-135`), which
//! Bevy's `Visibility` has not, so a transition of it was dropped. The engine gives it one that
//! steps as CSS's does, between `@keyframes` too.

use std::any::TypeId;
use std::sync::Arc;

use bevy_camera::visibility::Visibility;
use bevy_curve::{Curve, Interval};
use bevy_ecs::reflect::AppTypeRegistry;
use bevy_flair::core::ReflectValue;
use bevy_flair::style::animations::{AnimationPropertyKeyframe, ReflectAnimatable};

/// Gives Bevy's `Visibility` its way of being transitioned, once bevy_flair has registered it.
pub(crate) fn install(app: &mut bevy_app::App) {
    let registry = app.world().resource::<AppTypeRegistry>().clone();
    let mut registry = registry.write();
    if let Some(registration) = registry.get_mut(TypeId::of::<Visibility>())
        && !registration.contains::<ReflectAnimatable>()
    {
        registration.insert(ReflectAnimatable {
            create_property_transition_fn: transition,
            create_keyframes_animation_fn: keyframes,
        });
    }
}

/// A transition of `visibility` from `start`, or Bevy's default where it had none, to `end`.
fn transition(
    start: Option<ReflectValue>,
    end: ReflectValue,
) -> Arc<dyn Curve<ReflectValue> + Send + Sync> {
    let start = start.map_or(Visibility::default(), visibility);
    Arc::new(Steps(vec![(0.0, start), (1.0, visibility(end))]))
}

/// `visibility` through `@keyframes`, each at its time.
fn keyframes(frames: &[AnimationPropertyKeyframe]) -> Arc<dyn Curve<ReflectValue> + Send + Sync> {
    Arc::new(Steps(
        frames.iter().map(|frame| (frame.time, visibility(frame.value.clone()))).collect(),
    ))
}

/// The visibility a value holds; Bevy's default for one that holds none.
fn visibility(value: ReflectValue) -> Visibility {
    value.downcast_value::<Visibility>().unwrap_or_default()
}

/// Visibilities at times through a transition or an animation, each from its time: between two,
/// the one that shows the element where either does, as CSS steps `visibility`.
#[derive(Debug, Clone)]
struct Steps(Vec<(f32, Visibility)>);

impl Steps {
    fn at(&self, t: f32) -> Visibility {
        let Some(from) = self.0.iter().rposition(|(time, _)| *time <= t) else {
            return self.0.first().map_or(Visibility::default(), |(_, first)| *first);
        };
        let (time, value) = self.0[from];
        match self.0.get(from + 1) {
            Some(&(_, next)) if t > time && value == Visibility::Hidden => next,
            _ => value,
        }
    }
}

impl Curve<ReflectValue> for Steps {
    fn domain(&self) -> Interval {
        Interval::UNIT
    }

    fn sample_unchecked(&self, t: f32) -> ReflectValue {
        ReflectValue::new(self.at(t))
    }
}

#[cfg(test)]
mod tests;
