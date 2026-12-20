//! Spline Follower: an entity moved along a Spline at an even speed while the game plays, with no
//! code.
//!
//! # Moving
//!
//! Each frame the game plays ([`follow`]), a [`SplineFollower`] goes its Speed's units a second
//! along the Spline it names by its bits, as an entity slot does (`crate::hint::EntitySlot`), and
//! is put there: its `Transform` set so it is at that place in the world, under its parent as
//! anything is. Its Distance is how far along it is, in the world's units, the same as
//! `world.Splines.At` reads. It is written back each frame, so the Inspector shows it, a tween or a
//! clip moves it, and game code reads and sets it. An even speed needs no more than the spline's
//! length table ([`super::SplineTable`]), however its knots are spaced. A negative Speed goes back
//! toward the first knot.
//!
//! At an end, its [`FollowEnd`] says what it does: Stop stays there; Loop goes on from the other end,
//! which on a closed spline is the same place; Ping-pong turns back until it reaches the other end.
//! Which way a Ping-pong follower goes is kept beside the world ([`Followers`]) and forgotten when
//! play stops.
//!
//! [`FaceAlong`] turns it the way it goes: Forward its -Z, the way a model or a 3D camera looks, its
//! up the spline's entity's; Right its X, or Up its Y, turned about Z alone, for a 2D sprite drawn
//! facing right or up. None leaves it turned as it is.
//!
//! # When
//!
//! In `PostUpdate`, after the frame's tweens and clips have set its Distance, before the interface
//! is styled and Bevy propagates transforms, so it, everything under it and a document following
//! it are drawn there this frame. Its spline and
//! its parent are read where Bevy put them last frame. While the editor is not playing nothing
//! moves, so the Scene panel shows it where it was placed; as play starts it goes to its Distance
//! along its spline. One naming no spline, an entity with none, or itself, stays where it is.

use bevy_ecs::entity::EntityHashSet;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::prelude::*;
use bevy_math::{Quat, Vec3};
use bevy_reflect::Reflect;
use bevy_reflect::prelude::ReflectDefault;
use bevy_time::Time;
use bevy_transform::components::{GlobalTransform, Transform};

use crate::game::{GameMode, GamePlay};
use crate::hint::{EntitySlot, Tooltip};

#[cfg(test)]
mod tests;

/// What moves its entity along a [`super::Spline`] while the game plays; see the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
#[require(Transform)]
pub struct SplineFollower {
    /// The entity whose Spline it goes along, by its bits; 0 for none.
    #[reflect(@EntitySlot)]
    #[reflect(@Tooltip("The entity whose Spline it goes along: drag it here from the Hierarchy."))]
    pub spline: u64,
    /// How fast it goes along the spline, in units a second; below 0 back toward the first knot.
    #[reflect(@Tooltip("How fast it goes along the spline, in units a second. Below 0 goes back toward the first knot."))]
    pub speed: f32,
    /// How far along the spline it is, in units from the first knot.
    #[reflect(@Tooltip("How far along the spline it is, in units from the first knot."))]
    pub distance: f32,
    /// What it does at an end of the spline.
    #[reflect(@Tooltip("At an end: Stop stays there, Loop goes on from the other end, Ping Pong turns back."))]
    pub end: FollowEnd,
    /// Which of its axes it turns the way it goes, if any.
    #[reflect(@Tooltip("Turns it the way it goes: Forward its -Z, for 3D; Right its X or Up its Y, for a 2D sprite drawn facing that way."))]
    pub face_along: FaceAlong,
}

impl Default for SplineFollower {
    /// Along no spline yet, two units a second from its first knot, round again at the end, turned as
    /// it is.
    fn default() -> Self {
        Self {
            spline: 0,
            speed: 2.0,
            distance: 0.0,
            end: FollowEnd::Loop,
            face_along: FaceAlong::None,
        }
    }
}

/// What a [`SplineFollower`] does at an end of its spline.
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Default, PartialEq)]
pub enum FollowEnd {
    /// Stays there.
    Stop,
    /// Goes on from the other end.
    #[default]
    Loop,
    /// Turns back, to the other end and back again.
    PingPong,
}

/// Which way a [`SplineFollower`] is turned as it goes.
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Default, PartialEq)]
pub enum FaceAlong {
    /// As it is.
    #[default]
    None,
    /// Its -Z the way it goes, its up the spline's entity's: a model or a 3D camera.
    Forward,
    /// Its X the way it goes, turned about Z alone: a 2D sprite drawn facing right.
    Right,
    /// Its Y the way it goes, turned about Z alone: a 2D sprite drawn facing up.
    Up,
}

/// Which followers are going back on a Ping-pong, kept from frame to frame while the game plays.
#[derive(Resource, Debug, Default)]
pub struct Followers {
    back: EntityHashSet,
}

impl Followers {
    /// Whether `follower` is going back toward where its Speed takes it from, having turned at an end.
    pub fn going_back(&self, follower: Entity) -> bool {
        self.back.contains(&follower)
    }
}

/// Moves each follower along its spline while the game plays; forgets which way they go while it
/// does not. See the module's notes.
pub fn follow(world: &mut World) {
    let mode = world.get_resource::<GamePlay>().map_or(GameMode::Playing, GamePlay::mode);
    if mode != GameMode::Playing {
        if mode == GameMode::Editing
            && let Some(mut followers) = world.get_resource_mut::<Followers>()
        {
            followers.back.clear();
        }
        return;
    }

    let dt = world.get_resource::<Time>().map_or(0.0, Time::delta_secs);
    let moving: Vec<(Entity, SplineFollower)> = world
        .query::<(Entity, &SplineFollower)>()
        .iter(world)
        .map(|(entity, follower)| (entity, *follower))
        .collect();
    let mut followers = std::mem::take(&mut *world.get_resource_or_init::<Followers>());
    followers.back.retain(|follower| moving.iter().any(|(entity, _)| entity == follower));

    for (entity, follower) in moving {
        let Some(spline) =
            Entity::try_from_bits(follower.spline).filter(|&spline| spline != entity)
        else {
            continue;
        };
        let back = followers.back.contains(&entity);
        let read = crate::spline::read(world, spline, |table, affine| {
            let (distance, back) = along(table.length(), &follower, back, dt);
            let at = table.at(distance, affine);
            (distance, back, at.position, at.direction, affine.transform_vector3(Vec3::Y))
        });
        let Ok((distance, back, position, way, up)) = read else {
            continue;
        };

        if back {
            followers.back.insert(entity);
        } else {
            followers.back.remove(&entity);
        }
        if distance != follower.distance
            && let Some(mut kept) = world.get_mut::<SplineFollower>(entity)
        {
            kept.distance = distance;
        }

        // Going toward the first knot where its Speed is below 0 or it turned back, but not both.
        let heading = if (follower.speed < 0.0) != back { -way } else { way };
        place(world, entity, position, facing(follower.face_along, heading, up));
    }

    *world.get_resource_or_init::<Followers>() = followers;
}

/// Where `follower` is after `seconds` along a spline `length` long, from its Distance, and
/// whether it is going back after: on a Ping-pong, turned back where `back` says; otherwise never.
/// See the module's notes. A spline with no length holds it at its start.
fn along(length: f32, follower: &SplineFollower, back: bool, seconds: f32) -> (f32, bool) {
    let back = back && follower.end == FollowEnd::PingPong;
    let step = follower.speed * seconds;
    let went = if back { follower.distance - step } else { follower.distance + step };
    if length <= 0.0 || !went.is_finite() {
        return (0.0, back);
    }

    match follower.end {
        FollowEnd::Stop => (went.clamp(0.0, length), false),
        FollowEnd::Loop => (went.rem_euclid(length), false),
        // Out and back is one way round a loop twice as long: past its middle, it is on its way
        // back, as far from the start as it has still to go.
        FollowEnd::PingPong => {
            let round = went.rem_euclid(2.0 * length);
            if round <= length { (round, back) } else { (2.0 * length - round, !back) }
        }
    }
}

/// How a follower facing as `face` says is turned in the world, going `heading` on a spline whose
/// up is `up`; none where it is not turned, or goes no way at all.
fn facing(face: FaceAlong, heading: Vec3, up: Vec3) -> Option<Quat> {
    let flat = heading.truncate();
    match face {
        FaceAlong::None => None,
        FaceAlong::Forward if heading.length_squared() > 0.0 => {
            Some(Transform::IDENTITY.looking_to(heading, up).rotation)
        }
        FaceAlong::Right if flat.length_squared() > 0.0 => {
            Some(Quat::from_rotation_z(flat.y.atan2(flat.x)))
        }
        FaceAlong::Up if flat.length_squared() > 0.0 => {
            Some(Quat::from_rotation_z(flat.y.atan2(flat.x) - core::f32::consts::FRAC_PI_2))
        }
        _ => None,
    }
}

/// Sets `entity`'s Transform so it is at `position` in the world, and turned `turned` there if
/// that is said, as its parent was put last frame; unchanged where it is there already.
fn place(world: &mut World, entity: Entity, position: Vec3, turned: Option<Quat>) {
    let parent = world
        .get::<ChildOf>(entity)
        .and_then(|of| world.get::<GlobalTransform>(of.parent()))
        .copied();
    let Some(was) = world.get::<Transform>(entity).copied() else {
        return;
    };

    let mut now = was;
    match parent {
        Some(parent) => {
            now.translation = parent.affine().inverse().transform_point3(position);
            if let Some(turned) = turned {
                now.rotation = parent.rotation().inverse() * turned;
            }
        }
        None => {
            now.translation = position;
            if let Some(turned) = turned {
                now.rotation = turned;
            }
        }
    }

    if now != was
        && let Some(mut transform) = world.get_mut::<Transform>(entity)
    {
        *transform = now;
    }
}
