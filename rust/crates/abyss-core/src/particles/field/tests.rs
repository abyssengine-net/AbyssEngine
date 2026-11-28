use std::time::Duration;

use bevy_math::{Affine3A, Quat, Vec3};
use bevy_transform::components::{GlobalTransform, Transform};

use super::*;
use crate::gizmo::{MARKER_FORCE_FIELD, SHAPE_CYLINDER, scene_markers};
use crate::particles::simulate::ParticleRuns;
use crate::particles::{ParticleBurst, ParticleEmitter, ParticleShape, ParticleSpace};
use crate::world::{AbyssWorld, WorldSetup};

/// `field` where `placed` puts it, on `layer`, as particles feel it.
fn at(field: ParticleForceField, placed: Affine3A, layer: u8) -> FieldAt {
    let (_, turn, middle) = placed.to_scale_rotation_translation();
    FieldAt {
        field,
        field_from_world: placed.inverse(),
        world_from_field: placed,
        turn,
        middle,
        layer: 1 << layer,
    }
}

/// The velocity a still particle at `place` has after a second of `field`, at the world's middle,
/// on Default.
fn after_a_second(field: ParticleForceField, place: Vec3) -> Vec3 {
    let fields = [at(field, Affine3A::IDENTITY, 0)];
    pushed(&fields, u32::MAX, 1.0, place, Vec3::ZERO, 1.0, 0.5, 0.5, false, 1.0)
}

/// A field that does nothing but pull, `gravity` hard.
fn pulling(shape: ForceFieldShape, gravity: f32) -> ParticleForceField {
    ParticleForceField {
        shape,
        gravity: ParticleNumber::Constant(gravity),
        ..ParticleForceField::default()
    }
}

/// Each shape pulls what is within it, between its Start Range and its End Range, toward its
/// middle - a cylinder toward its axis, as long as its Length - and nothing out of its reach: a
/// hemisphere nothing below its middle, a box what is at its corners as well.
#[test]
fn each_shape_pulls_what_is_within_its_reach() {
    let sphere = pulling(ForceFieldShape::Sphere, 2.0);
    assert!(
        after_a_second(sphere.clone(), Vec3::new(0.5, 0.0, 0.0))
            .abs_diff_eq(Vec3::new(-2.0, 0.0, 0.0), 1e-5)
    );
    assert_eq!(
        after_a_second(sphere.clone(), Vec3::new(1.5, 0.0, 0.0)),
        Vec3::ZERO,
        "out of reach"
    );
    let hollow = ParticleForceField { start_range: 0.3, ..sphere.clone() };
    assert_eq!(
        after_a_second(hollow, Vec3::new(0.2, 0.0, 0.0)),
        Vec3::ZERO,
        "nearer than its start"
    );

    let half = pulling(ForceFieldShape::Hemisphere, 2.0);
    assert_eq!(after_a_second(half.clone(), Vec3::new(0.0, -0.5, 0.0)), Vec3::ZERO, "below it");
    assert!(
        after_a_second(half, Vec3::new(0.0, 0.5, 0.0)).abs_diff_eq(Vec3::new(0.0, -2.0, 0.0), 1e-5)
    );

    let cylinder = ParticleForceField { length: 2.0, ..pulling(ForceFieldShape::Cylinder, 2.0) };
    let toward_axis = after_a_second(cylinder.clone(), Vec3::new(0.5, 0.8, 0.0));
    assert!(toward_axis.abs_diff_eq(Vec3::new(-2.0, 0.0, 0.0), 1e-5), "{toward_axis}");
    assert_eq!(after_a_second(cylinder, Vec3::new(0.5, 1.2, 0.0)), Vec3::ZERO, "past its end");

    let corner = Vec3::new(0.9, 0.9, 0.0);
    assert_eq!(after_a_second(pulling(ForceFieldShape::Sphere, 2.0), corner), Vec3::ZERO);
    let boxed = after_a_second(pulling(ForceFieldShape::Box, 2.0), corner);
    assert!(boxed.abs_diff_eq(-corner.normalize() * 2.0, 1e-5), "{boxed}");
}

/// Gravity's Focus pulls toward the surface that far out: from inside it outward, from outside it
/// inward; negative Gravity pushes away.
#[test]
fn focus_pulls_toward_a_shell_and_negative_gravity_pushes() {
    let shell = ParticleForceField { gravity_focus: 0.5, ..pulling(ForceFieldShape::Sphere, 1.0) };
    assert!(after_a_second(shell.clone(), Vec3::new(0.2, 0.0, 0.0)).x > 0.0, "out to the shell");
    assert!(after_a_second(shell.clone(), Vec3::new(0.8, 0.0, 0.0)).x < 0.0, "in to the shell");
    // Focus is a share of its End Range: half of two units is a unit out.
    let wide = ParticleForceField { end_range: 2.0, ..shell };
    assert!(after_a_second(wide, Vec3::new(0.8, 0.0, 0.0)).x > 0.0, "out to a unit");
    assert!(
        after_a_second(pulling(ForceFieldShape::Sphere, -1.0), Vec3::new(0.5, 0.0, 0.0)).x > 0.0
    );
}

/// Its Direction pushes along its own axes, turned with it; its reach is scaled with it.
#[test]
fn direction_turns_and_reach_scales_with_the_field() {
    let pushing = ParticleForceField {
        direction_x: ParticleNumber::Constant(3.0),
        ..ParticleForceField::default()
    };
    let turned = Affine3A::from_scale_rotation_translation(
        Vec3::splat(2.0),
        Quat::from_rotation_z(core::f32::consts::FRAC_PI_2),
        Vec3::ZERO,
    );
    let fields = [at(pushing, turned, 0)];
    let pushed_up = pushed(
        &fields,
        u32::MAX,
        1.0,
        Vec3::new(1.5, 0.0, 0.0),
        Vec3::ZERO,
        1.0,
        0.5,
        0.5,
        false,
        1.0,
    );
    assert!(pushed_up.abs_diff_eq(Vec3::new(0.0, 3.0, 0.0), 1e-5), "{pushed_up}");
}

/// Rotation brings a particle's way round its Y toward its Speed, all at once with Attraction 1,
/// half as fast as it could with a half; flat, round Z. Randomness tilts each particle's axis its
/// own way.
#[test]
fn rotation_swirls_about_its_axis() {
    let swirl = |attraction: f32, randomness: f32| ParticleForceField {
        rotation_speed: ParticleNumber::Constant(2.0),
        rotation_attraction: ParticleNumber::Constant(attraction),
        rotation_randomness: randomness,
        drag_by_speed: false,
        ..ParticleForceField::default()
    };
    let place = Vec3::new(0.5, 0.0, 0.0);
    let round = |field: ParticleForceField, flat: bool, roll: f32, seconds: f32| {
        pushed(
            &[at(field, Affine3A::IDENTITY, 0)],
            u32::MAX,
            1.0,
            place,
            Vec3::ZERO,
            1.0,
            0.5,
            roll,
            flat,
            seconds,
        )
    };
    assert!(round(swirl(1.0, 0.0), false, 0.5, 1.0).abs_diff_eq(Vec3::new(0.0, 0.0, -2.0), 1e-5));
    assert!(
        round(swirl(1.0, 0.0), true, 0.5, 1.0).abs_diff_eq(Vec3::new(0.0, 2.0, 0.0), 1e-5),
        "flat, round Z"
    );
    let gently = round(swirl(0.5, 0.0), false, 0.5, 0.1);
    assert!(gently.abs_diff_eq(Vec3::new(0.0, 0.0, -1.0), 1e-5), "{gently}");
    assert_eq!(round(swirl(0.0, 0.0), false, 0.5, 1.0), Vec3::ZERO, "no attraction, no swirl");
    // At no Speed, a particle going round already goes on as it was: Attraction alone holds nothing.
    let still =
        ParticleForceField { rotation_speed: ParticleNumber::Constant(0.0), ..swirl(1.0, 0.0) };
    let going = Vec3::new(0.0, 0.0, -3.0);
    let kept = pushed(
        &[at(still, Affine3A::IDENTITY, 0)],
        u32::MAX,
        1.0,
        place,
        going,
        1.0,
        0.5,
        0.5,
        false,
        1.0,
    );
    assert_eq!(kept, going);
    let tilted = [0.1, 0.6].map(|roll| round(swirl(1.0, 1.0), false, roll, 1.0));
    assert!(!tilted[0].abs_diff_eq(tilted[1], 1e-3), "{tilted:?}");
}

/// Drag slows a particle, times its size and its speed where it says.
#[test]
fn drag_slows_by_size_and_speed() {
    let drag = |by_size: bool, by_speed: bool| ParticleForceField {
        drag: ParticleNumber::Constant(0.25),
        drag_by_size: by_size,
        drag_by_speed: by_speed,
        ..ParticleForceField::default()
    };
    let slowed = |field: ParticleForceField| {
        pushed(
            &[at(field, Affine3A::IDENTITY, 0)],
            u32::MAX,
            1.0,
            Vec3::ZERO,
            Vec3::new(2.0, 0.0, 0.0),
            2.0,
            0.5,
            0.5,
            false,
            1.0,
        )
        .x
    };
    assert!((slowed(drag(false, false)) - 1.5).abs() < 1e-5);
    assert!((slowed(drag(true, false)) - 1.0).abs() < 1e-5, "twice as big");
    assert!(slowed(drag(true, true)).abs() < 1e-5, "and twice as fast: stopped");
}

/// Only fields on the layers it counts move a particle, each force times its Multiplier; flat, it
/// is pushed and pulled in its XY plane alone.
#[test]
fn layers_multiplier_and_flat() {
    let both = ParticleForceField {
        direction_z: ParticleNumber::Constant(1.0),
        ..pulling(ForceFieldShape::Sphere, 1.0)
    };
    let fields = [at(both, Affine3A::from_translation(Vec3::new(0.0, 0.0, 0.5)), 3)];
    let felt = |layers: u32, multiplier: f32, flat: bool| {
        pushed(
            &fields,
            layers,
            multiplier,
            Vec3::new(0.3, 0.0, 0.0),
            Vec3::ZERO,
            1.0,
            0.5,
            0.5,
            flat,
            1.0,
        )
    };
    assert_eq!(felt(!(1 << 3), 1.0, false), Vec3::ZERO, "its layer not counted");
    let once = felt(1 << 3, 1.0, false);
    assert!(felt(1 << 3, 2.0, false).abs_diff_eq(once * 2.0, 1e-5));
    let flat = felt(1 << 3, 1.0, true);
    assert!(flat.z == 0.0 && flat.x < 0.0, "{flat}");
}

/// An emitter with External Forces has its particles moved by a field in the world; one without, or
/// one in its own space with it, as it does - its particles' ways in its space.
#[test]
fn an_emitter_with_external_forces_feels_the_fields() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world
        .bevy_world_mut()
        .insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(Duration::from_millis(100)));
    let still = |external: Option<ParticleExternalForces>, space: ParticleSpace| ParticleEmitter {
        start_speed: ParticleNumber::Constant(0.0),
        rate_over_time: ParticleNumber::Constant(0.0),
        bursts: vec![ParticleBurst::Once { time: 0.0, count: 1 }],
        shape: ParticleShape::Edge { length: 0.0 },
        external_forces: external,
        simulation_space: space,
        ..ParticleEmitter::default()
    };
    let place = Vec3::new(1.0, 0.0, 0.0);
    let mut spawn = |emitter: ParticleEmitter, place: Vec3, turned: Quat| {
        let transform = Transform::from_translation(place).with_rotation(turned);
        world.bevy_world_mut().spawn((emitter, transform, GlobalTransform::from(transform))).id()
    };
    let feels = spawn(
        still(Some(ParticleExternalForces::default()), ParticleSpace::World),
        place,
        Quat::IDENTITY,
    );
    let deaf = spawn(still(None, ParticleSpace::World), place, Quat::IDENTITY);
    let turned = Quat::from_rotation_z(core::f32::consts::FRAC_PI_2);
    let local =
        spawn(still(Some(ParticleExternalForces::default()), ParticleSpace::Local), place, turned);
    world.bevy_world_mut().spawn((
        pulling(ForceFieldShape::Sphere, 4.0),
        Transform::from_scale(Vec3::splat(3.0)),
        GlobalTransform::from_scale(Vec3::splat(3.0)),
    ));
    for _ in 0..3 {
        world.update_bevy().unwrap();
        world.tick();
    }
    let velocity = |entity| {
        world.bevy_world().resource::<ParticleRuns>().get(entity).unwrap().particles[0].velocity
    };
    assert!(velocity(feels).x < -0.5, "pulled toward the field's middle: {}", velocity(feels));
    assert_eq!(velocity(deaf), Vec3::ZERO);
    // Its own X is the world's Y: pulled along the world's -X, which is its own +Y.
    let own = velocity(local);
    assert!(own.y > 0.5 && own.x.abs() < 1e-4, "{own}");
}

/// The Scene panel marks a field with its shape, its Start Range, End Range and Length.
#[test]
fn the_scene_panel_marks_a_field() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let field = ParticleForceField {
        shape: ForceFieldShape::Cylinder,
        start_range: 0.25,
        end_range: 2.0,
        length: 3.0,
        ..ParticleForceField::default()
    };
    world.bevy_world_mut().spawn((field, Transform::default(), GlobalTransform::default()));
    let markers = scene_markers(world.bevy_world_mut());
    let marker = markers.iter().find(|marker| marker.kind == MARKER_FORCE_FIELD).unwrap();
    assert_eq!((marker.shape, marker.area), (SHAPE_CYLINDER, [0.25, 2.0, 3.0, 0.0]));
}
