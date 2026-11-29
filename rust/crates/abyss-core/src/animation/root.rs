//! Root motion: the travel and rotation of a model's root bone, extracted from its clips on import
//! ([`crate::model::root_motion`]) and applied to the animator's entity as they play, so a
//! character walks in place inside its entity and the entity carries it.
//!
//! # What a clip keeps
//!
//! A clip with root motion on keeps a [`RootCurve`]: how far its root bone has traveled since its
//! first frame, and how far it has rotated about the up axis, at each moment, in the animator's
//! own space. What the import extracted is no longer in the bone's channels, so in those terms
//! the bone stays where the clip began.
//!
//! # What a frame does
//!
//! After Bevy has advanced the clips, each clip of the animator's first layer that has a curve
//! reports how far its root moved since the last frame ([`RootCurve::played`]): from where it was
//! to where it is, and for one that wrapped past its end, to its end and then from its start, so a
//! loop keeps going with no jump back. The steps are blended as Bevy blends the clips' poses, each
//! by its weight in the layer, so a walk fading into a run, or a blend space between them, moves
//! at the pace in between. Upper layers, masked or additive, change the pose and never the travel.
//!
//! The blend is kept on the entity ([`RootMotion`]) for code to read, and with the animator's
//! Apply Root Motion on, the entity is moved by it: along its own heading as it stood, by its own
//! scale, then rotated. The editor's model preview, which is the engine's own, is never moved,
//! and nothing is while a game is open in an editor and not playing: a clip played there, as the
//! Animation window plays one, plays in place, and the scene keeps its entities where they stand.
//!
//! # Claimed by a package
//!
//! A component type can claim an animator's root motion ([`RootMotionClaims`]): an animator on or
//! under an entity carrying one is not moved, and its step is added, in world space, to that
//! entity's [`ClaimedRootMotion`] for the package to move it by, as Physics 3D's Character
//! Controller 3D does, moving through its character so it collides and climbs slopes. With Apply
//! Root Motion off, nothing claims it either.
//!
//! A curve extracted from a file's top node, folded into its model's root, moves an entity only
//! where the clip's channel for that node binds to a bone of the model played: on the file's own
//! model that node is the entity, which the clip poses, and nothing is blended for it.

use std::sync::Arc;

use bevy_animation::graph::{AnimationGraph, AnimationNodeType};
use bevy_animation::{AnimationClip, AnimationPlayer};
use bevy_asset::{AssetId, Assets};
use bevy_ecs::component::{Component, ComponentId};
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::query::Without;
use bevy_ecs::resource::Resource;
use bevy_ecs::world::World;
use bevy_math::{Quat, Vec3};
use bevy_platform::collections::HashMap;
use bevy_transform::components::{GlobalTransform, Transform};

use super::{Animator, Played};

/// How far a clip's root bone has travelled and turned since its first frame, at each moment of
/// it: what its import took out of the bone; see the module's notes.
#[derive(Debug, Clone, Default, PartialEq)]
pub struct RootCurve {
    /// When each sample is, in seconds, in order, the first at the clip's start and the last at
    /// its end.
    pub times: Vec<f32>,
    /// How far the root has travelled at each, in the animator's space as it stood at the start.
    pub moves: Vec<Vec3>,
    /// How far it has turned about the up axis at each, in radians, going on past a whole turn.
    pub turns: Vec<f32>,
    /// Whether it was taken from the node its file folded into the model's root, as a file of
    /// clips alone folds its hips: what moves an entity only where that node's channel has landed
    /// on a bone of the model played, and never one the clip poses itself.
    pub from_top: bool,
}

/// How far an entity is moved over some time: along its own heading as it stood at the start, then
/// turned about its up axis.
#[derive(Debug, Clone, Copy, Default, PartialEq)]
pub struct Step {
    /// How far, in its own space as it stood.
    pub moved: Vec3,
    /// How far it turned about its up axis, in radians.
    pub turned: f32,
}

impl Step {
    /// This step, and then `next` from where it leaves the entity.
    #[must_use]
    pub fn then(self, next: Step) -> Step {
        Step {
            moved: self.moved + Quat::from_rotation_y(self.turned) * next.moved,
            turned: self.turned + next.turned,
        }
    }

    /// This step, as much as `share` of it.
    fn times(self, share: f32) -> Step {
        Step { moved: self.moved * share, turned: self.turned * share }
    }

    /// This step and `other` added: two clips' mixed.
    fn plus(self, other: Step) -> Step {
        Step { moved: self.moved + other.moved, turned: self.turned + other.turned }
    }
}

impl RootCurve {
    /// How long it is: its last sample's time.
    #[must_use]
    pub fn duration(&self) -> f32 {
        self.times.last().copied().unwrap_or(0.0)
    }

    /// How far the root has travelled and turned `time` seconds in: straight between the samples
    /// around it, and held before the first and past the last.
    #[must_use]
    pub fn at(&self, time: f32) -> (Vec3, f32) {
        let (Some(&first), Some(&last)) = (self.times.first(), self.times.last()) else {
            return (Vec3::ZERO, 0.0);
        };
        if time <= first {
            return (self.moves[0], self.turns[0]);
        }
        if time >= last {
            let end = self.times.len() - 1;
            return (self.moves[end], self.turns[end]);
        }
        let after = self.times.partition_point(|&at| at <= time);
        let before = after - 1;
        let span = self.times[after] - self.times[before];
        let along = if span > 0.0 { (time - self.times[before]) / span } else { 0.0 };
        (
            self.moves[before].lerp(self.moves[after], along),
            self.turns[before] + (self.turns[after] - self.turns[before]) * along,
        )
    }

    /// How far the root goes from `from` seconds in to `to`, in its own space as it stood at
    /// `from`: backwards for `to` before `from`.
    #[must_use]
    pub fn step(&self, from: f32, to: f32) -> Step {
        let (start, turned) = self.at(from);
        let (end, turning) = self.at(to);
        Step { moved: Quat::from_rotation_y(-turned) * (end - start), turned: turning - turned }
    }

    /// How far the root went over a frame of the clip, from `last` seconds in to `now`, played
    /// `forward` or backwards: on to its end and on from its start where it came round its end
    /// and goes on (`lapped`), and up to its end, and no further, for one that is done.
    #[must_use]
    pub fn played(&self, last: f32, now: f32, forward: bool, lapped: bool) -> Step {
        let end = self.duration();
        match (forward, lapped) {
            (true, true) => self.step(last, end).then(self.step(0.0, now)),
            (false, true) => self.step(last, 0.0).then(self.step(end, now)),
            _ => self.step(last, now.clamp(0.0, end)),
        }
    }
}

/// Each clip's root motion, by its asset, filled as clips land ([`crate::asset`]); a clip that has
/// none is not here.
#[derive(Resource, Debug, Default)]
pub(crate) struct ClipRoots(pub(crate) HashMap<AssetId<AnimationClip>, Arc<RootCurve>>);

/// How far an animator's clips moved its entity on the last frame, as their root motion mixed
/// says: what code reads, and what moves the entity where Apply Root Motion is on. The engine's,
/// worked out each frame, never saved.
#[derive(Component, Debug, Clone, Copy, Default, PartialEq)]
pub struct RootMotion {
    /// How far, in the entity's own space as it stood.
    pub moved: Vec3,
    /// How far it turned about its up axis, in radians.
    pub turned: f32,
}

/// The kinds of component that take an animator's root motion: an animator on an entity carrying
/// one, or under one, is not moved; its step is given to that entity ([`ClaimedRootMotion`]) for
/// what the component is - a package's character controller - to move it by. Set by
/// [`crate::world::AbyssWorld::claim_root_motion`].
#[derive(Resource, Debug, Default)]
pub(crate) struct RootMotionClaims(pub(crate) Vec<ComponentId>);

/// The root motion given to an entity that takes it, a component of [`RootMotionClaims`]' on it,
/// since it was last taken ([`crate::world::AbyssWorld::take_root_motion`]): each animator's on it
/// or under it with Apply Root Motion on, its travel in the world and its turning about the up
/// axis, added up. Never saved.
#[derive(Component, Debug, Clone, Copy, Default, PartialEq)]
pub struct ClaimedRootMotion {
    /// How far, in the world.
    pub moved: Vec3,
    /// How far it turned about the up axis, in radians.
    pub turned: f32,
}

/// Mixes each animator's first layer's root motion for the frame and moves its entity by it, or
/// gives it to the entity that takes it; see the module's notes.
pub(crate) fn move_by_root(world: &mut World) {
    let editing = world
        .get_resource::<crate::game::GamePlay>()
        .is_some_and(|play| play.mode() == crate::game::GameMode::Editing);
    if editing || world.get_resource::<ClipRoots>().is_none_or(|roots| roots.0.is_empty()) {
        return;
    }

    let mut animators = world.query_filtered::<(
        Entity,
        &Animator,
        &AnimationPlayer,
        &Played,
        Option<&super::states::Controlled>,
    ), Without<crate::engine::EngineOwned>>();
    let steps: Vec<(Entity, bool, Step, bool)> = {
        let world: &World = world;
        let (Some(graphs), Some(roots)) =
            (world.get_resource::<Assets<AnimationGraph>>(), world.get_resource::<ClipRoots>())
        else {
            return;
        };
        animators
            .iter(world)
            .filter_map(|(entity, animator, player, played, controlled)| {
                let graph = graphs.get(&played.graph)?;
                let (step, moving) = mixed(graph, player, played, controlled, roots);
                Some((entity, animator.apply_root_motion, step, moving))
            })
            .collect()
    };

    let claims =
        world.get_resource::<RootMotionClaims>().map(|claims| claims.0.clone()).unwrap_or_default();
    for (entity, apply, step, moving) in steps {
        let now = RootMotion { moved: step.moved, turned: step.turned };
        match world.get_mut::<RootMotion>(entity) {
            Some(mut kept) if *kept != now => *kept = now,
            Some(_) => {}
            None if moving => {
                world.entity_mut(entity).insert(now);
            }
            None => {}
        }
        if !apply || (step.moved == Vec3::ZERO && step.turned == 0.0) {
            continue;
        }

        // Taken by an entity it is on or under: given to it, in the world, as the animator stands.
        if let Some(claimer) = claimer_of(world, entity, &claims) {
            let moved = world
                .get::<GlobalTransform>(entity)
                .map_or(step.moved, |placed| placed.affine().transform_vector3(step.moved));
            let mut taking = world.entity_mut(claimer);
            if let Some(mut claimed) = taking.get_mut::<ClaimedRootMotion>() {
                claimed.moved += moved;
                claimed.turned += step.turned;
            } else {
                taking.insert(ClaimedRootMotion { moved, turned: step.turned });
            }
            continue;
        }

        if let Some(mut transform) = world.get_mut::<Transform>(entity) {
            let heading = transform.rotation;
            let scale = transform.scale;
            transform.translation += heading * (scale * step.moved);
            transform.rotation = (heading * Quat::from_rotation_y(step.turned)).normalize();
        }
    }
}

/// An animator's first layer's root motion for the frame: each clip under the layer's node by its
/// share of it, as Bevy blends their poses, one with no root motion taking its share and moving
/// nothing; and whether any clip had root motion.
fn mixed(
    graph: &AnimationGraph,
    player: &AnimationPlayer,
    played: &Played,
    controlled: Option<&super::states::Controlled>,
    roots: &ClipRoots,
) -> (Step, bool) {
    let base = controlled.and_then(|controlled| controlled.base).unwrap_or(graph.root);
    let (mut mixed, mut shares, mut moving) = (Step::default(), 0.0, false);
    for node in graph.graph.neighbors(base) {
        let Some(drawn) = graph.get(node) else {
            continue;
        };
        let AnimationNodeType::Clip(clip) = &drawn.node_type else {
            continue;
        };
        let Some(playing) = player.animation(node) else {
            continue;
        };
        let share = playing.weight() * drawn.weight;
        if share <= 0.0 {
            continue;
        }
        shares += share;
        // Bevy moves no paused clip on, and leaves its last time where it was.
        let (Some(curve), false) = (roots.0.get(&clip.id()), playing.is_paused()) else {
            continue;
        };
        if curve.from_top && !played.root_still {
            continue;
        }
        let Some(last) = playing.last_seek_time() else {
            continue;
        };
        let lapped = playing.just_completed() && !playing.is_finished();
        let step = curve.played(last, playing.seek_time(), playing.speed() >= 0.0, lapped);
        mixed = mixed.plus(step.times(share));
        moving = true;
    }

    let step = if moving && shares > 0.0 { mixed.times(1.0 / shares) } else { Step::default() };
    (step, moving)
}

/// The entity that takes `entity`'s root motion: it, or the nearest above it, carrying a component
/// of `claims`; none where none does.
fn claimer_of(world: &World, entity: Entity, claims: &[ComponentId]) -> Option<Entity> {
    if claims.is_empty() {
        return None;
    }
    let mut at = Some(entity);
    while let Some(now) = at {
        let here = world.get_entity(now).ok()?;
        if claims.iter().any(|&id| here.contains_id(id)) {
            return Some(now);
        }
        at = here.get::<ChildOf>().map(ChildOf::parent);
    }
    None
}

#[cfg(test)]
mod tests;
