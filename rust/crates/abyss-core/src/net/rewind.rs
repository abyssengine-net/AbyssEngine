//! Lag compensation: where each player saw a server's entities, so a shot is checked against where
//! its shooter saw the target rather than where the target is now.
//!
//! A player shows each copy [`DELAY`](super::replication::DELAY) behind its server, and the server's
//! word took a while to reach it. Its inputs for a step reach the server as the server takes that
//! step, by which time what the player aimed at has moved on: a round trip and that delay later.
//! So each step's inputs say which moment of the server the player's screen showed as they were set
//! (`super::inputs`), and the server keeps where its entities were after each of its steps, for as
//! long as its [limit](Rewind::set_limit): what [`Rewind::seen_by`] answers with.
//!
//! # A moment
//!
//! A moment of a server is the number of one of its steps and how far toward the next: the copies a
//! player shows are between two of the server's snapshots, each of the server's world after one of
//! its steps. A player reads the moment its screen shows off the server's time it shows its copies
//! at and the snapshots it read, each with the server's time it was gathered at and the step it is
//! of ([`moment_at`]). Before the first, and after the newest, a copy is shown where that snapshot
//! put it, and so is the moment.
//!
//! # Kept
//!
//! After each of its fixed steps a server keeps where each networked entity is in the world, as it
//! copies it - one a player moves where its owner has it, as the other players are sent it - each
//! time that changed, and lets go of what is older than the limit but the last before it, which
//! says where the entity was from then on. Nothing where nothing could ask: a game with no inputs,
//! whose players never say what their screens showed, or a limit of 0.
//!
//! # Answered
//!
//! For a player whose screen showed moment `m` as it set the inputs of the step being taken, each
//! networked entity that was elsewhere at `m` than it is now, where it was at `m`, between the
//! steps either side; and each entity under it, not networked itself, with it, where it is under it
//! now. Not the player's own: one it predicts or moves itself, which its screen shows where it is. An entity the
//! server had not kept at `m` yet, being newer, is where it was first kept, as a player shows a copy
//! where its first snapshot put it until it is due. Nothing for a player whose screen showed now, or
//! whose moment no inputs said, as a host's own player's never do. No further back than the limit.
//!
//! Each answer is the entity (`u64`), where it is (three `f32`s) and how it is turned (four), and
//! four bytes of nothing, numbers little-endian: [`SEEN_BYTES`] each, as the C# reads it (`NetSeen`).

use std::collections::{HashMap, HashSet, VecDeque};

use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::{ChildOf, Children};
use bevy_ecs::world::World;

use super::replication::Networked;
use crate::engine::Transform;

#[cfg(test)]
mod tests;

/// How far back, in seconds, a server checks where a player saw its entities, where the game says
/// nothing: a round trip of about 450 milliseconds, with the delay copies are shown at and a
/// player's two steps ahead.
pub const LIMIT: f64 = 0.6;

/// How far back, in seconds, a game may have its server check at most: what it keeps of each entity
/// that moves is that long.
pub const MOST_LIMIT: f64 = 2.0;

/// How many bytes each answer of [`Rewind::seen_by`] takes.
pub const SEEN_BYTES: usize = 40;

/// How many snapshots a player keeps the server's time and step of, to read a moment off: more than
/// a second's.
const MOMENTS: usize = 128;

/// What a server keeps of where its entities were, and what it last answered.
pub struct Rewind {
    /// How far back, in seconds, it checks.
    limit: f64,
    /// Each networked entity's place in the world after each step it changed, oldest first, each
    /// with the step.
    kept: HashMap<Entity, VecDeque<(u64, Transform)>>,
    /// The entities found as it last kept, between steps so a step allocates nothing.
    found: Vec<(Entity, Transform)>,
    present: HashSet<Entity>,
    /// The last answer, as the module's notes say.
    answer: Vec<u8>,
}

impl Default for Rewind {
    fn default() -> Self {
        Self {
            limit: LIMIT,
            kept: HashMap::new(),
            found: Vec::new(),
            present: HashSet::new(),
            answer: Vec::new(),
        }
    }
}

impl Rewind {
    /// Checks no further back than `seconds`, 0 to [`MOST_LIMIT`]; [`LIMIT`] for a number that is
    /// none.
    pub fn set_limit(&mut self, seconds: f64) {
        self.limit = if seconds.is_nan() { LIMIT } else { seconds.clamp(0.0, MOST_LIMIT) };
        if self.limit <= 0.0 {
            self.kept.clear();
        }
    }

    /// How far back, in seconds, it checks.
    #[must_use]
    pub fn limit(&self) -> f64 {
        self.limit
    }

    /// How many steps of `step_seconds` the limit reaches back: a step more only for more than a
    /// rounding into it, as 0.05 seconds is 3.0000000000000004 sixtieths.
    fn steps(&self, step_seconds: f64) -> u64 {
        if step_seconds > 0.0 {
            (self.limit / step_seconds - 1e-6).ceil().max(0.0) as u64
        } else {
            0
        }
    }

    /// Keeps where each networked entity is after step `step`, each step `step_seconds` long: as
    /// its Transform puts it, or, for one `sent` names, the Transform the server copies of it
    /// instead, by its number; and lets go of what is older than the limit. Nothing with no limit,
    /// as no answer reaches back past now, so a server whose game never asks pays nothing a step.
    pub fn keep(
        &mut self,
        world: &mut World,
        step: u64,
        step_seconds: f64,
        sent: impl Fn(u64) -> Option<Transform>,
    ) {
        if self.limit <= 0.0 {
            return;
        }
        let oldest = step.saturating_sub(self.steps(step_seconds));
        self.found.clear();
        self.found.extend(world.query::<(Entity, &Networked, &Transform)>().iter(world).map(
            |(entity, networked, transform)| (entity, sent(networked.id).unwrap_or(*transform)),
        ));
        self.present.clear();
        for &(entity, local) in &self.found {
            self.present.insert(entity);
            let place = in_world(world, entity, local);
            let kept = self.kept.entry(entity).or_default();
            if kept.back().is_none_or(|&(_, was)| was != place) {
                kept.push_back((step, place));
            }
            while kept.len() >= 2 && kept[1].0 <= oldest {
                kept.pop_front();
            }
        }
        let present = &self.present;
        self.kept.retain(|entity, _| present.contains(entity));
    }

    /// Where player `player`, by the server's number, saw the server's entities, as the module's
    /// notes say, as it set its inputs for step `step`, while its screen showed `lag` steps before
    /// it; each step `step_seconds` long. Empty where it saw them as they are: kept until the next
    /// call.
    pub fn seen_by(
        &mut self,
        world: &World,
        player: u64,
        step: u64,
        lag: Option<f64>,
        step_seconds: f64,
    ) -> &[u8] {
        self.answer.clear();
        let Some(lag) = lag.filter(|lag| lag.is_finite()) else {
            return &self.answer;
        };
        // The step begins from the world the step before left: what is now.
        let now = step.saturating_sub(1);
        let earliest = now.saturating_sub(self.steps(step_seconds));
        let moment = (step as f64 - lag).clamp(earliest as f64, now as f64);
        if moment >= now as f64 {
            return &self.answer;
        }
        for (&entity, kept) in &self.kept {
            let Some(&networked) = world.get::<Networked>(entity) else {
                continue;
            };
            if networked.predicted_by(player) || networked.moved_by(player) {
                continue;
            }
            let Some(&(_, newest)) = kept.back() else {
                continue;
            };
            let then = at_moment(kept, moment);
            if then == newest {
                continue;
            }
            put(&mut self.answer, entity, &then);
            put_under(&mut self.answer, world, entity, &then);
        }
        &self.answer
    }

    /// Whether it keeps where any entity was.
    #[cfg(test)]
    pub fn keeps_any(&self) -> bool {
        !self.kept.is_empty()
    }

    /// The last answer of [`Self::seen_by`].
    #[must_use]
    pub fn answer(&self) -> &[u8] {
        &self.answer
    }

    /// Forgets what it kept: the network stopped.
    pub fn end(&mut self) {
        self.kept.clear();
        self.answer.clear();
    }
}

/// Where `local`, `entity`'s Transform, puts it in the world, under each entity above it as its
/// Transform puts that.
fn in_world(world: &World, entity: Entity, local: Transform) -> Transform {
    let mut place = local;
    let mut at = entity;
    while let Some(above) = world.get::<ChildOf>(at).map(ChildOf::parent) {
        let Some(&transform) = world.get::<Transform>(above) else {
            break;
        };
        place = transform.mul_transform(place);
        at = above;
    }
    place
}

/// Where what `kept` says puts its entity after step `step`: the last kept at or before it, or the
/// first, where it is older than all.
fn at_step(kept: &VecDeque<(u64, Transform)>, step: u64) -> Transform {
    let after = kept.partition_point(|&(kept, _)| kept <= step);
    kept[after.saturating_sub(1)].1
}

/// Where what `kept` says puts its entity at `moment`, between the steps either side of it.
fn at_moment(kept: &VecDeque<(u64, Transform)>, moment: f64) -> Transform {
    let floor = moment.floor();
    let from = at_step(kept, floor as u64);
    let along = (moment - floor) as f32;
    if along <= 0.0 {
        return from;
    }
    let to = at_step(kept, floor as u64 + 1);
    if to == from {
        return from;
    }
    Transform {
        translation: from.translation.lerp(to.translation, along),
        rotation: from.rotation.slerp(to.rotation, along),
        scale: from.scale.lerp(to.scale, along),
    }
}

/// Each entity under `entity`, but one networked, which has its own answer, and those under that,
/// where it is under `place`, `entity`'s place.
fn put_under(answer: &mut Vec<u8>, world: &World, entity: Entity, place: &Transform) {
    let Some(children) = world.get::<Children>(entity) else {
        return;
    };
    for &child in children {
        if world.get::<Networked>(child).is_some() {
            continue;
        }
        let Some(&local) = world.get::<Transform>(child) else {
            continue;
        };
        let under = place.mul_transform(local);
        put(answer, child, &under);
        put_under(answer, world, child, &under);
    }
}

/// One answer: `entity` at `place`.
fn put(answer: &mut Vec<u8>, entity: Entity, place: &Transform) {
    answer.extend_from_slice(&entity.to_bits().to_le_bytes());
    for number in place.translation.to_array().into_iter().chain(place.rotation.to_array()) {
        answer.extend_from_slice(&number.to_le_bytes());
    }
    answer.extend_from_slice(&[0; 4]);
}

/// A player's moments of its server: the server's time and step of each snapshot it read, newest
/// last.
#[derive(Default)]
pub struct Moments(VecDeque<(f64, u64)>);

impl Moments {
    /// A snapshot read, gathered at the server's time `time` after its step `step`.
    pub fn read(&mut self, time: f64, step: u64) {
        if self.0.back().is_some_and(|&(last, _)| time <= last) {
            return;
        }
        self.0.push_back((time, step));
        while self.0.len() > MOMENTS {
            self.0.pop_front();
        }
    }

    /// The moment of the server a player's copies show at the server's time `shown`; see
    /// [`moment_at`].
    #[must_use]
    pub fn at(&self, shown: f64) -> Option<f64> {
        moment_at(&self.0, shown)
    }
}

/// The moment of the server `moments` - the server's time and step of each snapshot, oldest first -
/// say a player's copies show at the server's time `shown`: between the two snapshots it falls
/// between, the first's before it and the newest's after it, as a copy is shown no further. None
/// before any snapshot.
#[must_use]
pub fn moment_at(moments: &VecDeque<(f64, u64)>, shown: f64) -> Option<f64> {
    let after = moments.partition_point(|&(time, _)| time <= shown);
    let &(from_time, from) = moments.get(after.saturating_sub(1))?;
    let (Some(&(to_time, to)), true) = (moments.get(after), after > 0) else {
        return Some(from as f64);
    };
    let along = (shown - from_time) / (to_time - from_time);
    Some(from as f64 + along * (to as f64 - from as f64))
}
