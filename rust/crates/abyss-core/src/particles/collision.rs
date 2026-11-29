//! Particles colliding with their surroundings: the Collision module, and the surfaces it
//! collides with.
//!
//! # Planes, or the world
//!
//! The module collides with one or the other, as its Mode says: the built-in planes, or in World
//! mode the colliders of the physics package it names, or the one that fits it, through the hook
//! physics packages register with ([`super::colliders`]), on the layers the emitter's Collides
//! With says. What a particle does on a hit is the same for both.
//!
//! # Planes
//!
//! A [`ParticlePlane`] on an entity is a surface every emitter whose Collision module is in Planes
//! mode collides with: its entity's XZ plane, facing its +Y, as large as its size says along its
//! X and Z (scaled by its entity), or infinite. A particle hits one from either side. An emitter
//! names none; every plane in the world counts, as a light lights whatever it reaches, and a
//! disabled entity's plane counts for none. Rotated on edge into the XY plane, a plane is a line
//! that flat particles collide with.
//!
//! # What a particle does on a hit
//!
//! Each frame its movement is traced from where it was to where it went, in world space whatever
//! the emitter's, as a sphere its size times the module's Radius Scale; the first plane it
//! reaches, within its rectangle, is where it stops. Its velocity into the plane is reflected,
//! times Bounce, and its remaining speed reduced by Dampen; it loses Lifetime Loss of its life,
//! and dies at once where it is left slower than Min Kill Speed or faster than Max Kill Speed.
//! Each of the three is a number of any kind, read over its life.

use bevy_ecs::prelude::*;
use bevy_math::{Affine3A, Vec2, Vec3};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_transform::components::GlobalTransform;

use super::simulate::Particle;
use super::{ParticleNumber, ParticleSpace};
use crate::engine::EngineOwned;
use crate::hint::Tooltip;

/// A surface particles meet: its entity's XZ plane, facing its +Y. See the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct ParticlePlane {
    /// How big it is along its X and Z, in units, its entity's scale with it.
    #[reflect(@Tooltip("How big it is along its X and Z, in units: its entity's scale with it."))]
    pub size: Vec2,
    /// Whether it goes on for ever, whatever its size.
    #[reflect(@Tooltip("Whether it goes on for ever, whatever its size."))]
    pub infinite: bool,
}

impl Default for ParticlePlane {
    fn default() -> Self {
        Self { size: Vec2::splat(10.0), infinite: false }
    }
}

/// What particles meet: the planes, or the world's colliders.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum ParticleCollisionMode {
    /// Every [`ParticlePlane`].
    #[default]
    Planes,
    /// The colliders of a physics package; see [`super::colliders`].
    World,
}

/// The Collision module: what a particle meets and what it does as it meets it. See the module's
/// notes.
#[derive(Debug, Clone, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleCollision {
    /// What it meets: the planes, or the world's colliders.
    pub mode: ParticleCollisionMode,
    /// In World mode, the physics package whose colliders it meets, by its id; empty for Auto, the
    /// one that suits it: 2D for an emitter drawn flat, 3D for one that is not.
    pub collide_with: String,
    /// How much of what it moves it loses as it meets one, from 0, none, to 1, all.
    pub dampen: ParticleNumber,
    /// How much of what it was moving into one it is sent back with: 0 stops it, 1 sends it back as
    /// fast as it came.
    pub bounce: ParticleNumber,
    /// How much of its life it loses as it meets one, from 0, none, to 1, all.
    pub lifetime_loss: ParticleNumber,
    /// It goes as it meets one where it is left slower than this, in units a second.
    pub min_kill_speed: f32,
    /// It goes as it meets one where it is left faster than this, in units a second.
    pub max_kill_speed: f32,
    /// How wide it is as it meets one, times its size: half its size each way for 1.
    pub radius_scale: f32,
}

impl Default for ParticleCollision {
    fn default() -> Self {
        Self {
            mode: ParticleCollisionMode::Planes,
            collide_with: String::new(),
            dampen: ParticleNumber::Constant(0.0),
            bounce: ParticleNumber::Constant(1.0),
            lifetime_loss: ParticleNumber::Constant(0.0),
            min_kill_speed: 0.0,
            max_kill_speed: 10_000.0,
            radius_scale: 1.0,
        }
    }
}

/// A plane as particles meet it this frame, in the world: a point on it, the way it faces, its two
/// sides, and how far it reaches along each from that point; no reach for one that goes on for
/// ever.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct CollisionPlane {
    point: Vec3,
    normal: Vec3,
    right: Vec3,
    forward: Vec3,
    reach: Option<Vec2>,
}

impl CollisionPlane {
    /// `plane` where `transform` puts it; none for one squashed flat or along its face.
    pub(crate) fn of(plane: &ParticlePlane, transform: &GlobalTransform) -> Option<Self> {
        let (scale, rotation, point) = transform.to_scale_rotation_translation();
        if !scale.is_finite() || scale.x == 0.0 || scale.y == 0.0 || scale.z == 0.0 {
            return None;
        }

        let reach = (!plane.infinite)
            .then(|| Vec2::new(plane.size.x * scale.x.abs(), plane.size.y * scale.z.abs()) / 2.0);
        Some(Self {
            point,
            normal: rotation * Vec3::Y,
            right: rotation * Vec3::X,
            forward: rotation * Vec3::Z,
            reach,
        })
    }

    /// Where a ball `radius` wide moving from `from` to `to` first reaches it, as a share of the
    /// way, and the way it faces on that side; none where it does not, or moves away from it.
    fn reached(&self, from: Vec3, to: Vec3, radius: f32) -> Option<(f32, Vec3)> {
        let before = (from - self.point).dot(self.normal);
        let side = if before >= 0.0 { 1.0 } else { -1.0 };
        let (before, after) = (before * side, (to - self.point).dot(self.normal) * side);
        if after >= radius || after >= before {
            return None;
        }

        let along = ((before - radius) / (before - after)).clamp(0.0, 1.0);
        let at = from + ((to - from) * along) - self.point;
        if let Some(reach) = self.reach
            && (at.dot(self.right).abs() > reach.x || at.dot(self.forward).abs() > reach.y)
        {
            return None;
        }
        Some((along, self.normal * side))
    }
}

/// Every plane in the world as particles meet them this frame.
pub(crate) fn planes_of(
    planes: &Query<(&ParticlePlane, &GlobalTransform), Without<EngineOwned>>,
) -> Vec<CollisionPlane> {
    planes.iter().filter_map(|(plane, transform)| CollisionPlane::of(plane, transform)).collect()
}

/// Where `particle`, which has just moved from `from`, both in `space`, met the first of `planes`
/// it reached on the way, as wide as `collision` says, and the way that plane faces it there, both
/// in the world; none where it met none. See the module's notes.
pub(crate) fn met_plane(
    particle: &Particle,
    from: Vec3,
    collision: &ParticleCollision,
    planes: &[CollisionPlane],
    space: ParticleSpace,
    world_from_local: &Affine3A,
) -> Option<(Vec3, Vec3)> {
    let in_world = |point: Vec3| match space {
        ParticleSpace::World => point,
        ParticleSpace::Local => world_from_local.transform_point3(point),
    };
    let (start, end) = (in_world(from), in_world(particle.position));
    let radius = radius_of(particle, collision);
    let (along, normal) = planes
        .iter()
        .filter_map(|plane| plane.reached(start, end, radius))
        .min_by(|a, b| a.0.total_cmp(&b.0))?;
    Some((start + ((end - start) * along), normal))
}

/// The radius `particle` meets a surface at, as `collision` says: half its size, times Radius
/// Scale.
pub(crate) fn radius_of(particle: &Particle, collision: &ParticleCollision) -> f32 {
    particle.size.x.max(particle.size.y) * 0.5 * collision.radius_scale.max(0.0)
}

/// What `particle` does as it meets a surface facing `normal` with its middle `at`, both in the
/// world, as `collision` says, `life` of the way through its life: left there, its way sent back
/// from the surface and slowed, its life shortened, and gone where it is left too slow or too fast.
pub(crate) fn respond(
    particle: &mut Particle,
    at: Vec3,
    normal: Vec3,
    collision: &ParticleCollision,
    life: f32,
    space: ParticleSpace,
    world_from_local: &Affine3A,
) {
    let roll = particle.roll;
    let moving = match space {
        ParticleSpace::World => particle.velocity,
        ParticleSpace::Local => world_from_local.transform_vector3(particle.velocity),
    };
    let into = moving.dot(normal).min(0.0);
    let bounce = collision.bounce.at(life, roll).max(0.0);
    let kept = 1.0 - collision.dampen.at(life, roll).clamp(0.0, 1.0);
    let after = (moving - (normal * into * (1.0 + bounce))) * kept;
    let (position, velocity) = match space {
        ParticleSpace::World => (at, after),
        ParticleSpace::Local => {
            let local_from_world = world_from_local.inverse();
            (local_from_world.transform_point3(at), local_from_world.transform_vector3(after))
        }
    };
    particle.position = position;
    particle.velocity = velocity;
    particle.moving = velocity;

    particle.age += particle.lifetime * collision.lifetime_loss.at(life, roll).clamp(0.0, 1.0);
    let speed = after.length();
    if speed < collision.min_kill_speed || speed > collision.max_kill_speed {
        particle.age = particle.lifetime;
    }
}

#[cfg(test)]
mod tests {
    use bevy_math::{Quat, Vec4};
    use bevy_transform::components::Transform;

    use super::*;

    /// `plane` where `transform` puts it.
    fn placed(transform: Transform, plane: ParticlePlane) -> CollisionPlane {
        CollisionPlane::of(&plane, &GlobalTransform::from(transform)).unwrap()
    }

    /// A particle a fifth of a unit across, at `at`, going at `velocity`, two seconds to live.
    fn ball(at: Vec3, velocity: Vec3) -> Particle {
        Particle {
            position: at,
            velocity,
            age: 0.0,
            lifetime: 2.0,
            size: Vec3::splat(0.2),
            rotation: Vec3::ZERO,
            color: Vec4::ONE,
            gravity: 0.0,
            start_size: Vec3::splat(0.2),
            start_color: Vec4::ONE,
            roll: 0.0,
            moving: velocity,
            id: 0,
        }
    }

    /// `particle` moved on by a quarter of a second and met `planes` as `collision` says, in
    /// `space` where `world_from_local` puts it.
    fn moved(
        mut particle: Particle,
        collision: &ParticleCollision,
        planes: &[CollisionPlane],
        space: ParticleSpace,
        world_from_local: &Affine3A,
    ) -> Particle {
        let from = particle.position;
        particle.position += particle.velocity * 0.25;
        if let Some((at, normal)) =
            met_plane(&particle, from, collision, planes, space, world_from_local)
        {
            respond(&mut particle, at, normal, collision, 0.0, space, world_from_local);
        }
        particle
    }

    /// A particle moving into a plane is left on it, as far from it as it is wide, sent back as
    /// Bounce says and slowed by Dampen, losing Lifetime Loss of its life; from either side.
    #[test]
    fn a_particle_meeting_a_plane_bounces_off_it() {
        let ground = [placed(Transform::default(), ParticlePlane::default())];
        let collision = ParticleCollision {
            bounce: ParticleNumber::Constant(0.5),
            dampen: ParticleNumber::Constant(0.2),
            lifetime_loss: ParticleNumber::Constant(0.25),
            ..ParticleCollision::default()
        };
        let world = (ParticleSpace::World, Affine3A::IDENTITY);
        let met = moved(
            ball(Vec3::new(1.0, 0.5, 0.0), Vec3::new(2.0, -4.0, 0.0)),
            &collision,
            &ground,
            world.0,
            &world.1,
        );
        assert!(met.position.abs_diff_eq(Vec3::new(1.2, 0.1, 0.0), 1e-5), "{}", met.position);
        assert!(met.velocity.abs_diff_eq(Vec3::new(1.6, 1.6, 0.0), 1e-5), "{}", met.velocity);
        assert_eq!(met.moving, met.velocity);
        assert!((met.age - 0.5).abs() < 1e-5, "{}", met.age);

        let under = moved(
            ball(Vec3::new(0.0, -0.5, 0.0), Vec3::new(0.0, 4.0, 0.0)),
            &ParticleCollision::default(),
            &ground,
            world.0,
            &world.1,
        );
        assert!(under.position.abs_diff_eq(Vec3::new(0.0, -0.1, 0.0), 1e-5), "{}", under.position);
        assert!(under.velocity.abs_diff_eq(Vec3::new(0.0, -4.0, 0.0), 1e-5), "{}", under.velocity);

        let missed = moved(
            ball(Vec3::new(0.0, 2.0, 0.0), Vec3::NEG_Y),
            &collision,
            &ground,
            world.0,
            &world.1,
        );
        assert_eq!((missed.position, missed.velocity), (Vec3::new(0.0, 1.75, 0.0), Vec3::NEG_Y));
    }

    /// A plane is met only within its rectangle, its entity's scale with it, or anywhere for one
    /// that goes on for ever; where its entity turns it, as a line on its edge in the XY plane; and
    /// not by a particle moving away from it or not reaching it. One squashed flat is none.
    #[test]
    fn a_plane_is_met_only_where_it_is() {
        let small = ParticlePlane { size: Vec2::splat(2.0), infinite: false };
        let down = |x: f32, z: f32| (Vec3::new(x, 1.0, z), Vec3::new(x, -1.0, z));
        let meets = |plane: &CollisionPlane, (from, to): (Vec3, Vec3)| plane.reached(from, to, 0.1);

        let tile = placed(Transform::default(), small);
        assert!(meets(&tile, down(0.9, 0.0)).is_some());
        assert!(meets(&tile, down(1.1, 0.0)).is_none() && meets(&tile, down(0.0, 1.1)).is_none());
        let endless = placed(Transform::default(), ParticlePlane { infinite: true, ..small });
        assert!(meets(&endless, down(50.0, -80.0)).is_some());
        let wide = placed(Transform::from_scale(Vec3::new(3.0, 1.0, 1.0)), small);
        assert!(meets(&wide, down(2.9, 0.0)).is_some() && meets(&wide, down(0.0, 1.1)).is_none());
        let deep = placed(Transform::from_scale(Vec3::new(1.0, 1.0, 3.0)), small);
        assert!(meets(&deep, down(0.0, 2.9)).is_some() && meets(&deep, down(1.1, 0.0)).is_none());
        let raised = placed(Transform::from_xyz(0.0, 5.0, 0.0), small);
        assert!(meets(&raised, down(0.0, 0.0)).is_none());

        let wall = placed(
            Transform::from_rotation(Quat::from_rotation_z(-std::f32::consts::FRAC_PI_2)),
            small,
        );
        let (along, facing) =
            meets(&wall, (Vec3::new(-1.0, 0.0, 0.0), Vec3::new(1.0, 0.0, 0.0))).unwrap();
        assert!(
            (along - 0.45).abs() < 1e-5 && facing.abs_diff_eq(Vec3::NEG_X, 1e-5),
            "{along} {facing}"
        );

        assert!(
            meets(&tile, (Vec3::new(0.0, 0.05, 0.0), Vec3::new(0.0, 0.5, 0.0))).is_none(),
            "away"
        );
        let near = |y: f32| Vec3::new(0.0, y, 0.0);
        assert!(meets(&tile, (near(0.02), near(0.08))).is_none(), "away, within its reach");
        let along = (near(0.05), Vec3::new(0.5, 0.05, 0.0));
        assert!(meets(&tile, along).is_none(), "along it, within its reach");
        assert!(
            meets(&tile, (Vec3::new(0.0, 1.0, 0.0), Vec3::new(0.0, 0.5, 0.0))).is_none(),
            "short"
        );
        let squashed = GlobalTransform::from(Transform::from_scale(Vec3::new(1.0, 0.0, 1.0)));
        assert!(CollisionPlane::of(&small, &squashed).is_none());
    }

    /// Of two planes in its way, a particle meets the one it reaches first.
    #[test]
    fn the_first_plane_reached_is_the_one_met() {
        let upper = placed(Transform::default(), ParticlePlane::default());
        let lower = placed(Transform::from_xyz(0.0, -0.5, 0.0), ParticlePlane::default());
        for planes in [[upper, lower], [lower, upper]] {
            let met = moved(
                ball(Vec3::new(0.0, 0.5, 0.0), Vec3::new(0.0, -6.0, 0.0)),
                &ParticleCollision::default(),
                &planes,
                ParticleSpace::World,
                &Affine3A::IDENTITY,
            );
            assert!((met.position.y - 0.1).abs() < 1e-5, "{}", met.position);
        }
    }

    /// Left slower than Min Kill Speed or faster than Max Kill Speed, it goes; Radius Scale says
    /// how near it comes; in the emitter's space it meets a plane where the emitter puts it, and is
    /// left there in that space.
    #[test]
    fn kill_speeds_radius_and_the_emitters_space() {
        let ground = [placed(Transform::default(), ParticlePlane::default())];
        let world = Affine3A::IDENTITY;
        let falling = ball(Vec3::new(0.0, 0.5, 0.0), Vec3::new(0.0, -4.0, 0.0));
        let killed = |collision: ParticleCollision| {
            let met = moved(falling, &collision, &ground, ParticleSpace::World, &world);
            met.age >= met.lifetime
        };
        assert!(!killed(ParticleCollision::default()));
        assert!(killed(ParticleCollision { min_kill_speed: 5.0, ..ParticleCollision::default() }));
        assert!(killed(ParticleCollision { max_kill_speed: 3.0, ..ParticleCollision::default() }));

        let wider = ParticleCollision { radius_scale: 2.0, ..ParticleCollision::default() };
        let met = moved(falling, &wider, &ground, ParticleSpace::World, &world);
        assert!((met.position.y - 0.2).abs() < 1e-5, "{}", met.position);

        // The emitter five units up, turned upside down: its -Y is the world's up.
        let emitter = Affine3A::from_rotation_translation(
            Quat::from_rotation_z(std::f32::consts::PI),
            Vec3::new(0.0, 5.0, 0.0),
        );
        let local = ball(Vec3::new(0.0, 4.5, 0.0), Vec3::new(0.0, 4.0, 0.0));
        let met =
            moved(local, &ParticleCollision::default(), &ground, ParticleSpace::Local, &emitter);
        assert!(met.position.abs_diff_eq(Vec3::new(0.0, 4.9, 0.0), 1e-4), "{}", met.position);
        assert!(met.velocity.abs_diff_eq(Vec3::new(0.0, -4.0, 0.0), 1e-4), "{}", met.velocity);
    }

    /// A plane is marked for the Scene panel by its rectangle in its XZ plane, its entity's scale
    /// with it, and one that goes on for ever by none; switched off, by nothing.
    #[test]
    fn a_plane_is_marked_by_its_rectangle() {
        use crate::gizmo::{MARKER_PARTICLE_PLANE, scene_markers};

        let mut abyss = crate::world::AbyssWorld::new();
        let world = abyss.bevy_world_mut();
        let placed = Transform::from_xyz(1.0, 2.0, 3.0).with_scale(Vec3::new(2.0, 5.0, 3.0));
        let tile = world
            .spawn((
                ParticlePlane { size: Vec2::new(4.0, 2.0), infinite: false },
                placed,
                GlobalTransform::from(placed),
            ))
            .id();
        let endless = world
            .spawn((
                ParticlePlane { infinite: true, ..ParticlePlane::default() },
                Transform::default(),
                GlobalTransform::default(),
            ))
            .id();
        let marked = scene_markers(world);
        let mark = |entity: Entity| {
            marked.iter().find(|marker| marker.entity == entity.to_bits()).copied().unwrap()
        };
        assert_eq!(mark(tile).kind, MARKER_PARTICLE_PLANE);
        assert_eq!(
            (mark(tile).area, mark(tile).position),
            ([-4.0, -3.0, 4.0, 3.0], [1.0, 2.0, 3.0])
        );
        assert_eq!(mark(endless).area, [0.0; 4]);

        world.entity_mut(endless).insert(bevy_ecs::entity_disabling::Disabled);
        assert!(scene_markers(world).iter().all(|marker| marker.entity != endless.to_bits()));
    }
}
