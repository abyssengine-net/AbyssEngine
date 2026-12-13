//! Prediction: the copies a player moves ahead of its server, checked against the server's and put
//! right.
//!
//! An entity whose `Networked` says [`NetMovement::Predicted`](super::replication::NetMovement) is
//! moved on its owner's machine at once, by the owner's inputs, by the fixed systems the game marked
//! predicted: the same systems the server runs for it a little later, with the same inputs
//! ([`super::inputs`]). On the owner's machine they see only the copies it predicts
//! ([`Predicting`](super::replication::Predicting)); everything else there is where the server has
//! it, as ever.
//!
//! # Kept
//!
//! After each fixed step, a player keeps of each copy it predicts what crosses of it - its
//! Transform and each component copied - with the step's shared number and the inputs it was taken
//! with, for [`KEPT_STEPS`] steps.
//!
//! # Checked
//!
//! Each snapshot says after which of its steps the server compared (`replication::wire`), and a
//! player that predicts is sent one each time whether anything changed or not. As one of a newer
//! step is read, the server's values of each copy the player predicts are checked against what it
//! kept of that step: a Transform more than [`TRANSFORM_SLACK`] away or turned more than
//! [`ROTATION_SLACK`], or any other value not the same, is wrong. So is a step it kept nothing of:
//! one too old, or not taken yet.
//!
//! # Put right
//!
//! At the start of its next fixed step, before its input systems, the player writes the server's
//! values into every copy it predicts and runs its predicted systems again for each step it kept
//! since, with the inputs it kept: a replay, which ends where the server will have the copies once
//! it has those inputs too. What the replay moved a copy by is not shown at once but eased away
//! over [`EASE`]: the copy is drawn where it was, sliding to where it is, while its steps run from
//! where it is. One moved further than [`SNAP`] is drawn there at once.
//!
//! The easing is drawn alone: each frame it is put in a copy's Transform as Bevy propagates
//! Transforms, and the Transform put back as it was after, so a fixed step, a system of the
//! game's and what writes a Transform every frame - a body drawn between its steps - all find
//! where the copy is, never where it is drawn.
//!
//! A component copied for prediction only (`replication`) is put back with the rest, and never
//! checked: what it holds, such as a velocity, shows wrong in the Transform a step later, where a
//! step run again need not give it to the last digit.
//!
//! An instance the player spawned ahead of the server is predicted as a copy is, kept under a number
//! of its own until the server's copy comes (`replication::ahead`).

use std::collections::{HashMap, VecDeque};
use std::time::Duration;

use bevy_ecs::entity::Entity;
use bevy_ecs::system::Query;
use bevy_ecs::world::World;
use bevy_math::{Quat, Vec3};

use super::replication::{TRANSFORM_KEY, Values, transform_of};
use crate::engine::Transform;

#[cfg(test)]
mod tests;

/// How many steps a player keeps of what it predicted: a round trip's, however slow, at 4 seconds
/// of 60 steps.
pub const KEPT_STEPS: usize = 256;

/// How far, in meters, a copy's Transform may be from the server's before it is put right: what a
/// float's rounding, here and on the server, never comes to, and no one sees.
pub const TRANSFORM_SLACK: f32 = 0.001;

/// How far, in degrees, a copy may be turned from the server's before it is put right: more than a
/// rotation's crossing loses (`replication::wire`), and less than anyone sees.
pub const ROTATION_SLACK: f64 = 0.1;

/// How long, in seconds, a copy put right takes to slide from where it was drawn to where it is.
pub const EASE: f64 = 0.1;

/// How far, in meters, a copy put right may be moved before it is drawn there at once: a jump that
/// far is the game's own, such as a teleport, which should look like one.
pub const SNAP: f32 = 2.0;

/// What a player kept of one of its fixed steps.
struct Step {
    /// Its shared number.
    shared: u64,
    /// This copy's own number of it.
    local: u64,
    /// The inputs it was taken with, as they were committed.
    inputs: Vec<u8>,
    /// Each copy predicted, by the server's number, as the step left it.
    states: Vec<(u64, Values)>,
}

/// How far a copy put right is drawn from where it is, sliding back.
struct Eased {
    /// How far at first: a move, and a turn before its own.
    by: (Vec3, Quat),
    /// Seconds left of [`EASE`].
    left: f64,
    /// How much of it the copy was last drawn with.
    drawn: (Vec3, Quat),
    /// While it is drawn: the copy's Transform as it is, to be put back, and as it was drawn.
    held: Option<(Transform, Transform)>,
}

/// A player's prediction; see the module's notes.
#[derive(Default)]
pub struct Prediction {
    /// What it kept of each step, oldest first.
    steps: VecDeque<Step>,
    /// The server's step the copies are to be put right from, at the start of the next.
    due: Option<u64>,
    /// Whether a replay is running.
    replaying: bool,
    /// Where each copy predicted was drawn as it was put right.
    shown: Vec<(Entity, Transform)>,
    /// The copies drawn away from where they are, sliding back.
    eased: HashMap<Entity, Eased>,
    /// When each correction of the last second was, by the network's clock.
    corrections: VecDeque<Duration>,
    /// When the copies last slid, by the network's clock.
    slid: Option<Duration>,
}

impl Prediction {
    /// Keeps `batch`, the inputs committed for this copy's step `local`, numbered `shared`.
    pub fn inputs(&mut self, shared: u64, local: u64, batch: &[u8]) {
        let step = self.step(shared, local);
        step.inputs.clear();
        step.inputs.extend_from_slice(batch);
    }

    /// Keeps `states`, each copy predicted as this copy's step `local`, numbered `shared`, left it.
    pub fn keep(&mut self, shared: u64, local: u64, states: Vec<(u64, Values)>) {
        self.step(shared, local).states = states;
    }

    /// Keeps `states` again of the step `local` a replay took: as the step leaves the copies now.
    pub fn kept_again(&mut self, local: u64, states: Vec<(u64, Values)>) {
        if let Some(step) = self.steps.iter_mut().rev().find(|step| step.local == local) {
            step.states = states;
        }
    }

    /// Keeps what was kept of the copy numbered `from` under `to` from now on: a stand-in become the
    /// server's copy (`super::replication::ahead`).
    pub fn rename(&mut self, from: u64, to: u64) {
        let states = self.steps.iter_mut().flat_map(|step| step.states.iter_mut());
        for (id, _) in states.filter(|(id, _)| *id == from) {
            *id = to;
        }
    }

    /// Forgets where `entity` was drawn as the copies were put right: it goes before they slide.
    pub fn forget_shown(&mut self, entity: Entity) {
        self.shown.retain(|(shown, _)| *shown != entity);
    }

    /// The shared number of the step `local` kept; none for one not kept.
    pub fn shared_of(&self, local: u64) -> Option<u64> {
        self.steps.iter().rev().find(|step| step.local == local).map(|step| step.shared)
    }

    /// The inputs this copy's step `local` was taken with; none for one not kept.
    pub fn inputs_of(&self, local: u64) -> Option<&[u8]> {
        self.steps.iter().rev().find(|step| step.local == local).map(|step| &step.inputs[..])
    }

    /// What is kept of the step `local`, numbered `shared`: found, or begun. A step numbered again -
    /// the clock set back - takes the place of those numbered after it.
    fn step(&mut self, shared: u64, local: u64) -> &mut Step {
        if let Some(at) = self.steps.iter().rposition(|step| step.local == local) {
            return &mut self.steps[at];
        }
        while self.steps.back().is_some_and(|step| step.shared >= shared) {
            self.steps.pop_back();
        }
        self.steps.push_back(Step { shared, local, inputs: Vec::new(), states: Vec::new() });
        while self.steps.len() > KEPT_STEPS {
            self.steps.pop_front();
        }
        let last = self.steps.len() - 1;
        &mut self.steps[last]
    }

    /// Checks the server's values of each copy predicted, `predicted` by the server's numbers and
    /// `heard` giving the server's values of one, as of its step `server`, against what was kept of
    /// that step, but for the components keyed `unchecked`, copied for prediction only; a correction
    /// is due where any is wrong, and none where all are right. Only the newest step heard counts:
    /// a correction writes the server's newest values, and runs again only the steps after theirs.
    pub fn check<'a>(
        &mut self,
        server: u64,
        predicted: &[u64],
        heard: impl Fn(u64) -> Option<&'a Values>,
        unchecked: &[u64],
    ) {
        let kept = self.steps.iter().find(|step| step.shared == server);
        let wrong = predicted.iter().any(|&id| {
            let Some(theirs) = heard(id) else {
                return false;
            };
            let mine = kept.and_then(|step| step.states.iter().find(|(has, _)| *has == id));
            mine.is_none_or(|(_, mine)| differ(mine, theirs, unchecked))
        });
        self.due = wrong.then_some(server);
    }

    /// Takes the correction due, now by the network's clock: the server's step the copies are to be
    /// put right from, where one is.
    pub fn take_due(&mut self, now: Duration) -> Option<u64> {
        let due = self.due.take()?;
        self.corrections.push_back(now);
        Some(due)
    }

    /// The steps a replay from the server's step `from` runs again, by this copy's own numbers: the
    /// first, and how many; and marks a replay running where there are any.
    pub fn replay(&mut self, from: u64) -> (u64, u64) {
        let mut since = self.steps.iter().filter(|step| step.shared > from);
        let Some(first) = since.next().map(|step| step.local) else {
            return (0, 0);
        };
        let last = since.next_back().map_or(first, |step| step.local);
        self.replaying = true;
        (first, last - first + 1)
    }

    /// Whether a replay is running.
    pub fn replaying(&self) -> bool {
        self.replaying
    }

    /// Notes where each copy predicted, `entities`, was drawn last, as it is put right: where it is,
    /// eased as it was drawn.
    pub fn note_shown(&mut self, world: &World, entities: impl IntoIterator<Item = Entity>) {
        self.shown.clear();
        for entity in entities {
            if let Some(&transform) = world.get::<Transform>(entity) {
                let drawn = self
                    .eased
                    .get(&entity)
                    .map_or(transform, |eased| eased_by(transform, eased.drawn));
                self.shown.push((entity, drawn));
            }
        }
    }

    /// Ends a correction: each copy drawn where it was noted to be, sliding over [`EASE`] to where
    /// it is now; or there at once, where it moved further than [`SNAP`].
    pub fn settle(&mut self, world: &World) {
        self.replaying = false;
        for (entity, shown) in std::mem::take(&mut self.shown) {
            let Some(now) = world.get::<Transform>(entity) else {
                continue;
            };
            let moved = shown.translation - now.translation;
            let turned = (shown.rotation * now.rotation.inverse()).normalize();
            if moved.length() > SNAP
                || (moved.length() <= TRANSFORM_SLACK && degrees(turned) <= ROTATION_SLACK)
            {
                self.eased.remove(&entity);
                continue;
            }
            let none = (Vec3::ZERO, Quat::IDENTITY);
            let eased = Eased { by: (moved, turned), left: EASE, drawn: none, held: None };
            self.eased.insert(entity, eased);
        }
    }

    /// Draws each copy eased where its easing says at `now`, by the network's clock, as Bevy is
    /// about to propagate Transforms: the part of it left, in its Transform, which
    /// [`undraw`](Self::undraw) puts back as it was.
    pub fn draw(&mut self, transforms: &mut Query<&mut Transform>, now: Duration) {
        let since = self.slid.map_or(0.0, |slid| now.saturating_sub(slid).as_secs_f64());
        self.slid = Some(now);
        for (&entity, eased) in &mut self.eased {
            eased.left -= since;
            let part = (eased.left / EASE).clamp(0.0, 1.0) as f32;
            let drawn = (eased.by.0 * part, Quat::IDENTITY.slerp(eased.by.1, part));
            let Ok(mut transform) = transforms.get_mut(entity) else {
                continue;
            };
            // Put back first where a frame drew it and never undrew it.
            if let Some((was, _)) = eased.held.take() {
                *transform = was;
            }
            let was = *transform;
            *transform = eased_by(was, drawn);
            eased.held = Some((was, *transform));
            eased.drawn = drawn;
        }
    }

    /// Puts back each copy's Transform as it was before it was [drawn](Self::draw) eased, once Bevy
    /// has propagated it: to the last digit where nothing wrote it since, and less its easing where
    /// something did. One no longer predicted, `predicting` says, or slid all the way, is let go.
    pub fn undraw(
        &mut self,
        transforms: &mut Query<&mut Transform>,
        predicting: impl Fn(Entity) -> bool,
    ) {
        for (&entity, eased) in &mut self.eased {
            let Some((was, drawn)) = eased.held.take() else {
                continue;
            };
            let Ok(mut transform) = transforms.get_mut(entity) else {
                continue;
            };
            *transform = if *transform == drawn {
                was
            } else {
                Transform {
                    translation: transform.translation - eased.drawn.0,
                    rotation: (eased.drawn.1.inverse() * transform.rotation).normalize(),
                    scale: transform.scale,
                }
            };
        }
        self.eased.retain(|&entity, eased| predicting(entity) && eased.left > 0.0);
    }

    /// How many corrections there were in the second before `now`, by the network's clock.
    pub fn corrections(&mut self, now: Duration) -> u32 {
        while self.corrections.front().is_some_and(|&at| now.saturating_sub(at).as_secs_f64() > 1.0)
        {
            self.corrections.pop_front();
        }
        self.corrections.len() as u32
    }

    /// Forgets everything: the network stopped, or a player left its server.
    pub fn end(&mut self) {
        *self = Self::default();
    }
}

/// Whether `mine`, a copy's values as a player kept them, are wrong of `theirs`, the server's: a
/// Transform past the slack, or any other value of the server's not the same, but for those keyed
/// `unchecked`.
pub fn differ(mine: &Values, theirs: &Values, unchecked: &[u64]) -> bool {
    theirs.iter().filter(|(key, _)| !unchecked.contains(key)).any(|(key, bytes)| {
        let Some((_, kept)) = mine.iter().find(|(has, _)| has == key) else {
            return true;
        };
        if *key != TRANSFORM_KEY {
            return kept != bytes;
        }
        match (transform_of(kept), transform_of(bytes)) {
            (Some(kept), Some(server)) => {
                kept.translation.distance(server.translation) > TRANSFORM_SLACK
                    || kept.scale.distance(server.scale) > TRANSFORM_SLACK
                    || degrees(kept.rotation * server.rotation.inverse()) > ROTATION_SLACK
            }
            _ => kept != bytes,
        }
    })
}

/// `transform` drawn `by` a move, and a turn before its own.
fn eased_by(transform: Transform, by: (Vec3, Quat)) -> Transform {
    Transform {
        translation: transform.translation + by.0,
        rotation: (by.1 * transform.rotation).normalize(),
        scale: transform.scale,
    }
}

/// How far `turn` turns, in degrees, from the gap between its numbers and none's: two unit rotations
/// `t` apart differ by 2 sin(t / 4), which keeps its precision near none where an arccosine of their
/// dot product in `f32` does not.
fn degrees(turn: Quat) -> f64 {
    let turn = turn.as_dquat().normalize();
    let turn = if turn.w < 0.0 { -turn } else { turn };
    let gap = (turn - bevy_math::DQuat::IDENTITY).length();
    (4.0 * (gap / 2.0).min(1.0).asin()).to_degrees()
}
