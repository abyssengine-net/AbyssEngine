//! Fields that move particles: a Particle Force Field on an entity pushes, pulls, spins and slows
//! the particles inside it for every emitter whose External Forces module includes its layer.
//!
//! # Its shape
//!
//! A sphere around its entity, a hemisphere (the upper half of one), a cylinder along its Y, or a
//! box, in its entity's space, moved, rotated and scaled with it. It acts between its Start Range
//! and End Range from its center (a sphere's or hemisphere's radius; a cylinder's distance from
//! its axis, within its Length; a box's half size, the largest of the three axes), and on nothing
//! nearer or further.
//!
//! # What it does
//!
//! Each effect is a [`ParticleNumber`] read over each particle's life, times the emitter's
//! Multiplier:
//! - **Direction**: a push along its X, Y and Z, in units per second per second, rotated with it.
//! - **Gravity**: a pull toward its center (its axis, in a cylinder) or, if negative, a push
//!   away; its Focus, from 0 to 1, pulls toward the surface that far out instead, so particles
//!   settle on a shell.
//! - **Rotation**: a swirl around its Y: each particle's tangential speed is brought toward
//!   Speed, in units per second, as fast as Attraction says, from 0 (not at all) to 1 (at once);
//!   Randomness tilts each particle's axis its own way, by up to that fraction of 90 degrees.
//! - **Drag**: speed lost, Strength of it per second, scaled by the particle's size and speed
//!   where it says so.
//!
//! Applied in world space, whatever the emitter's space. A particle drawn flat is moved in its XY
//! plane: no push along Z, and its swirl around Z, the way a 2D camera looks.
//!
//! # What it costs
//!
//! Nothing per frame by itself. Only an emitter with External Forces looks for fields: once a
//! frame they are gathered with their transforms, and each particle tests each field's range.

use bevy_ecs::prelude::*;
use bevy_math::{Affine3A, Quat, Vec3};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_transform::components::GlobalTransform;

use super::ParticleNumber;
use crate::engine::EngineOwned;
use crate::hint::Tooltip;
use crate::layer::EntityLayer;

/// How fast Attraction 1 brings a particle's way round to the swirl's Speed: all but a tenth of a
/// second's worth at once.
const ATTRACTION_RATE: f32 = 10.0;

/// Which shape a Particle Force Field acts within; see the module's notes.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum ForceFieldShape {
    /// A ball about its middle.
    #[default]
    Sphere,
    /// The upper half of one, above its XZ plane.
    Hemisphere,
    /// A cylinder standing along its Y, as long as its Length.
    Cylinder,
    /// A box, its End Range its half size along each axis.
    Box,
}

/// A field that moves the particles inside it of emitters with External Forces; see the module's
/// notes.
#[derive(Component, Reflect, Clone, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct ParticleForceField {
    /// The shape it acts within.
    #[reflect(@Tooltip("The shape it acts within: a sphere, its upper half, a cylinder along its Y, or a box."))]
    pub shape: ForceFieldShape,
    /// How far from its middle it begins to act, in its entity's units.
    #[reflect(@Tooltip("How far from its middle it begins to act: nothing nearer is moved."))]
    pub start_range: f32,
    /// How far from its middle it reaches, in its entity's units: a box's half size.
    #[reflect(@Tooltip("How far from its middle it reaches: a box's half size along each axis."))]
    pub end_range: f32,
    /// How long a cylinder is along its Y, in its entity's units.
    #[reflect(@Tooltip("How long the cylinder is along its Y."))]
    pub length: f32,
    /// A push along its X, in units a second each second.
    #[reflect(@Tooltip("A push along its X, in units a second each second."))]
    pub direction_x: ParticleNumber,
    /// A push along its Y, in units a second each second.
    #[reflect(@Tooltip("A push along its Y, in units a second each second."))]
    pub direction_y: ParticleNumber,
    /// A push along its Z, in units a second each second.
    #[reflect(@Tooltip("A push along its Z, in units a second each second. None for particles drawn flat."))]
    pub direction_z: ParticleNumber,
    /// A pull toward its middle, or toward its Focus, in units a second each second; negative, a
    /// push away.
    #[reflect(@Tooltip("A pull toward its middle, or toward its Focus, in units a second each second. Negative pushes away."))]
    pub gravity: ParticleNumber,
    /// Where Gravity pulls toward: 0 its middle, 1 the surface its End Range makes.
    #[reflect(@Tooltip("Where Gravity pulls toward: 0 its middle, 1 its outer surface, so particles settle on a shell."))]
    pub gravity_focus: f32,
    /// How fast particles go round its Y, in units a second.
    #[reflect(@Tooltip("How fast particles go round its Y, in units a second. Negative goes the other way."))]
    pub rotation_speed: ParticleNumber,
    /// How strongly particles are brought to that speed: 0 not at all, 1 at once.
    #[reflect(@Tooltip("How strongly particles are brought round at its Speed: 0 not at all, 1 at once."))]
    pub rotation_attraction: ParticleNumber,
    /// How far each particle's axis is tilted its own way: 0 none, 1 a quarter turn.
    #[reflect(@Tooltip("How far each particle's axis is tilted its own way: 0 none, 1 a quarter turn."))]
    pub rotation_randomness: f32,
    /// How much of their speed particles lose each second.
    #[reflect(@Tooltip("How much of their speed particles lose each second."))]
    pub drag: ParticleNumber,
    /// Whether bigger particles are slowed more, by their size.
    #[reflect(@Tooltip("Slows bigger particles more, by their size."))]
    pub drag_by_size: bool,
    /// Whether faster particles are slowed more, by their speed.
    #[reflect(@Tooltip("Slows faster particles more, by their speed."))]
    pub drag_by_speed: bool,
}

impl Default for ParticleForceField {
    fn default() -> Self {
        Self {
            shape: ForceFieldShape::Sphere,
            start_range: 0.0,
            end_range: 1.0,
            length: 1.0,
            direction_x: ParticleNumber::Constant(0.0),
            direction_y: ParticleNumber::Constant(0.0),
            direction_z: ParticleNumber::Constant(0.0),
            gravity: ParticleNumber::Constant(0.0),
            gravity_focus: 0.0,
            rotation_speed: ParticleNumber::Constant(0.0),
            rotation_attraction: ParticleNumber::Constant(0.5),
            rotation_randomness: 0.0,
            drag: ParticleNumber::Constant(0.0),
            drag_by_size: true,
            drag_by_speed: true,
        }
    }
}

/// An emitter's External Forces: how much the fields its Influenced By counts move its particles.
#[derive(Debug, Clone, Copy, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleExternalForces {
    /// What each field's push, pull, swirl and drag are multiplied by.
    pub multiplier: f32,
}

impl Default for ParticleExternalForces {
    fn default() -> Self {
        Self { multiplier: 1.0 }
    }
}

/// A Particle Force Field as particles feel it this frame: where it is, and its layer's bit.
#[derive(Debug, Clone)]
pub(crate) struct FieldAt {
    field: ParticleForceField,
    field_from_world: Affine3A,
    world_from_field: Affine3A,
    turn: Quat,
    middle: Vec3,
    layer: u32,
}

/// Every Particle Force Field in the world as particles feel it this frame.
pub(crate) fn fields_of(
    fields: &Query<
        (&ParticleForceField, &GlobalTransform, Option<&EntityLayer>),
        Without<EngineOwned>,
    >,
) -> Vec<FieldAt> {
    fields
        .iter()
        .map(|(field, transform, layer)| {
            let world_from_field = transform.affine();
            let (_, turn, middle) = transform.to_scale_rotation_translation();
            FieldAt {
                field: field.clone(),
                field_from_world: world_from_field.inverse(),
                world_from_field,
                turn,
                middle,
                layer: 1 << layer.map_or(0, |layer| layer.layer.min(31)),
            }
        })
        .collect()
}

impl FieldAt {
    /// Where `place`, in the world, is in the field's space, and the way toward where its Gravity
    /// pulls, in the world, a unit long - none where that is where it is; none at all where it is
    /// out of the field's reach.
    fn within(&self, place: Vec3) -> Option<(Vec3, Vec3)> {
        let field = &self.field;
        let local = self.field_from_world.transform_point3(place);
        // How far from its middle, and the place on the same way out as far as its Focus says.
        let (far, focused) = match field.shape {
            ForceFieldShape::Sphere | ForceFieldShape::Hemisphere => {
                if field.shape == ForceFieldShape::Hemisphere && local.y < 0.0 {
                    return None;
                }
                (local.length(), local)
            }
            ForceFieldShape::Cylinder => {
                if local.y.abs() > field.length / 2.0 {
                    return None;
                }
                let across = Vec3::new(local.x, 0.0, local.z);
                (across.length(), across)
            }
            ForceFieldShape::Box => (local.abs().max_element(), local),
        };
        if far < field.start_range || far > field.end_range {
            return None;
        }
        let toward = if far > 1e-6 {
            let target =
                (local - focused) + (focused * (field.gravity_focus * field.end_range / far));
            self.world_from_field.transform_vector3(target - local).normalize_or_zero()
        } else {
            Vec3::ZERO
        };
        Some((local, toward))
    }
}

/// The velocity, in the world, of a particle at `place` in the world going `velocity`, after
/// `seconds` of what those of `fields` on the layers `layers` says do to it - `life` of the way
/// through its life, its `roll` and its `size` its own, each force times `multiplier`. One drawn
/// `flat` is moved in its XY plane. See the module's notes.
#[allow(clippy::too_many_arguments)]
pub(crate) fn pushed(
    fields: &[FieldAt],
    layers: u32,
    multiplier: f32,
    place: Vec3,
    velocity: Vec3,
    size: f32,
    life: f32,
    roll: f32,
    flat: bool,
    seconds: f32,
) -> Vec3 {
    let mut velocity = velocity;
    let flatten = |way: Vec3| if flat { Vec3::new(way.x, way.y, 0.0) } else { way };
    for at in fields.iter().filter(|at| at.layer & layers != 0) {
        let Some((_, toward)) = at.within(place) else {
            continue;
        };
        let field = &at.field;

        // Its push one way and its pull, speeding it up.
        let push = Vec3::new(
            field.direction_x.at(life, roll),
            field.direction_y.at(life, roll),
            field.direction_z.at(life, roll),
        );
        let speeding = (at.turn * push) + (toward * field.gravity.at(life, roll));
        velocity += flatten(speeding * multiplier) * seconds;

        // Its swirl: the way round its axis brought toward its speed, as fast as it attracts; none
        // at no speed, which would only hold a particle's way round still.
        let attraction = field.rotation_attraction.at(life, roll).clamp(0.0, 1.0);
        let speed = field.rotation_speed.at(life, roll) * multiplier;
        if attraction > 0.0 && speed != 0.0 {
            let axis = if flat {
                Vec3::Z
            } else {
                tilted(at.turn * Vec3::Y, field.rotation_randomness, roll)
            };
            let out = place - at.middle;
            let across = out - (axis * out.dot(axis));
            if let Some(round) = axis.cross(across).try_normalize() {
                let share = (attraction * ATTRACTION_RATE * seconds).min(1.0);
                velocity += round * ((speed - velocity.dot(round)) * share);
            }
        }

        // Its drag, slowing it.
        let mut slowing = field.drag.at(life, roll).max(0.0) * multiplier;
        if field.drag_by_size {
            slowing *= size.abs();
        }
        if field.drag_by_speed {
            slowing *= velocity.length();
        }
        velocity *= (1.0 - (slowing * seconds)).max(0.0);
    }
    velocity
}

/// `axis` tilted up to `randomness` of a quarter turn, the way `roll` says.
fn tilted(axis: Vec3, randomness: f32, roll: f32) -> Vec3 {
    if randomness <= 0.0 {
        return axis;
    }
    let (across, other) = axis.any_orthonormal_pair();
    let way = core::f32::consts::TAU * roll;
    let side = (across * way.cos()) + (other * way.sin());
    let tilt = randomness.clamp(0.0, 1.0) * core::f32::consts::FRAC_PI_2;
    ((axis * tilt.cos()) + (side * tilt.sin())).normalize_or(axis)
}

#[cfg(test)]
mod tests;
