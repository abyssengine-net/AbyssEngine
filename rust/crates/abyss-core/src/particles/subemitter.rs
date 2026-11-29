//! Sub-emitters: an emitter that plays on events of another's particles.
//!
//! # A child, firing on its parent's particles
//!
//! An emitter with a Sub Emitter module ([`ParticleSubEmitter`]) is a sub-emitter of the nearest
//! emitter above it in the hierarchy, its parent, and never plays on its own: not when play
//! starts, nor when a game plays it. Each time one of its parent's particles does what its
//! Trigger says, it fires, as often as its Emit Probability says, and each firing plays one cycle
//! of it from its start, its shape at the particle, rotated and scaled as its own entity is:
//!
//! - **Birth**: when a particle is emitted, a cycle that follows it for as long as it lives,
//!   emitting as the sub-emitter's Emission says over time and over distance, like a firework's
//!   trail. It loops as the sub-emitter's Looping says, and ends when the particle dies.
//! - **Collision**: when a particle hits something, one cycle where it hit, like a splash.
//! - **Death**: when a particle's life ends, one cycle where it ended, like a burst of sparks.
//!
//! A cycle on a collision or a death plays once whatever Looping says; most are a burst at the
//! start.
//!
//! # What a sub-emitter's particles inherit from the one that fired it
//!
//! Its velocity, times Inherit Velocity, added to their own; and where ticked, its color and size
//! multiplying theirs at the start, its lifetime multiplying theirs, and its rotation added to
//! theirs. Each as the particle was when it fired them; for Birth, as it is when each is emitted.
//!
//! # In step with its parent
//!
//! An emitter's particles are moved before those of the sub-emitters under it, so a firing plays
//! in the frame its particle fired it. A sub-emitter of a sub-emitter fires on its particles the
//! same way.

use bevy_math::{Affine3A, Vec3, Vec4};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use super::ParticleSpace;
use super::simulate::{Cycle, Particle};
use crate::hint::{Range, Tooltip};

/// What a parent's particle does that fires a sub-emitter. See the module's notes.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum SubEmitterTrigger {
    /// As it is sent out: a cycle that goes where it goes for as long as it lives.
    #[default]
    Birth,
    /// As it meets something: one cycle where it met it.
    Collision,
    /// As its life ends: one cycle where it ended.
    Death,
}

impl SubEmitterTrigger {
    /// Its bit among those an emitter's sub-emitters fire on.
    pub(crate) const fn bit(self) -> u8 {
        match self {
            Self::Birth => 1,
            Self::Collision => 2,
            Self::Death => 4,
        }
    }
}

/// Sub Emitter: this emitter plays at what its parent's particles do, never of its own accord. See
/// the module's notes.
#[derive(Debug, Clone, Copy, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleSubEmitter {
    /// What a parent's particle does that fires it.
    #[reflect(@Tooltip("Birth: as each of its parent's particles is sent out, playing where it goes for as long as it lives. Collision: where one meets something. Death: where one's life ends."))]
    pub trigger: SubEmitterTrigger,
    /// The share of firings that play, from 0, none, to 1, all.
    #[reflect(@Range(0.0, 1.0))]
    #[reflect(@Tooltip("The share of firings that play: 0 none, 1 every one."))]
    pub probability: f32,
    /// Whether its particles' color is multiplied by the particle's that fired it.
    #[reflect(@Tooltip("Its particles' color is multiplied by the color of the one that fired it."))]
    pub inherit_color: bool,
    /// Whether its particles' size is multiplied by the particle's that fired it.
    #[reflect(@Tooltip("Its particles' size is multiplied by the size of the one that fired it."))]
    pub inherit_size: bool,
    /// Whether the turn of the particle that fired it is added to its particles'.
    #[reflect(@Tooltip("The turn of the one that fired it is added to its particles'."))]
    pub inherit_rotation: bool,
    /// Whether its particles' lifetime is multiplied by the particle's that fired it.
    #[reflect(@Tooltip("Its particles' lifetime is multiplied by the lifetime of the one that fired it: its Start Lifetime a share of it."))]
    pub inherit_lifetime: bool,
    /// How much of the velocity of the particle that fired it its particles take, added to theirs:
    /// 0 none, 1 all of it.
    #[reflect(@Tooltip("How much of the velocity of the one that fired it its particles take, added to their own: 0 none, 1 all of it."))]
    pub inherit_velocity: f32,
}

impl Default for ParticleSubEmitter {
    /// Fired at every birth, taking nothing.
    fn default() -> Self {
        Self {
            trigger: SubEmitterTrigger::Birth,
            probability: 1.0,
            inherit_color: false,
            inherit_size: false,
            inherit_rotation: false,
            inherit_lifetime: false,
            inherit_velocity: 0.0,
        }
    }
}

/// What a parent's particle was as it fired its sub-emitters: in the world, whatever its emitter's
/// space.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Fired {
    /// What it did.
    pub trigger: SubEmitterTrigger,
    /// The particle, among its emitter's.
    pub id: u64,
    /// Where it was, in the world.
    pub position: Vec3,
    /// How it went, in the world.
    pub velocity: Vec3,
    /// Its color, and how opaque.
    pub color: Vec4,
    /// Its size along X, Y and Z.
    pub size: Vec3,
    /// Its turn about X, Y and Z, in radians.
    pub rotation: Vec3,
    /// How long it lives, in seconds.
    pub lifetime: f32,
}

impl Fired {
    /// `particle` firing on `trigger`, its emitter's particles in `space`.
    pub(crate) fn of(
        particle: &Particle,
        trigger: SubEmitterTrigger,
        space: ParticleSpace,
        world_from_local: &Affine3A,
    ) -> Self {
        let (position, velocity) = match space {
            ParticleSpace::World => (particle.position, particle.velocity),
            ParticleSpace::Local => (
                world_from_local.transform_point3(particle.position),
                world_from_local.transform_vector3(particle.velocity),
            ),
        };
        Self {
            trigger,
            id: particle.id,
            position,
            velocity,
            color: particle.color,
            size: particle.size,
            rotation: particle.rotation,
            lifetime: particle.lifetime,
        }
    }
}

/// A firing of a sub-emitter, playing a cycle of it where its particle is, or was.
#[derive(Debug, Clone)]
pub(crate) struct Firing {
    /// The particle as it fired it, or for Birth as it is now.
    pub fired: Fired,
    /// Whether it goes where its particle goes, ending as it does: Birth's.
    pub follows: bool,
    /// Where its cycle is.
    pub cycle: Cycle,
}
