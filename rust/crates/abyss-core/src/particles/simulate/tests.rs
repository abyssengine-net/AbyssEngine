use std::time::Duration;

use bevy_ecs::entity::Entity;
use bevy_math::Vec3;
use bevy_transform::components::{GlobalTransform, Transform};

use super::*;
use crate::game::GameMode;
use crate::particles::{
    ParticleBurst, ParticleEmitter, ParticleNumber, ParticleRequest, ParticleRequests,
    ParticleRotation3d, ParticleShape, ParticleSize3d, ParticleSpace,
};
use crate::world::{AbyssWorld, WorldSetup};

/// A frame's time: a tenth of a second, so ten make one.
const FRAME: Duration = Duration::from_millis(100);

/// A world with assets whose frames each take [`FRAME`], playing.
fn world() -> AbyssWorld {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    world
}

/// `count` frames.
fn frames(world: &mut AbyssWorld, count: u32) {
    for _ in 0..count {
        world.update_bevy().unwrap();
        world.tick();
    }
}

/// An emitter at the origin.
fn emitter(world: &mut AbyssWorld, emitter: ParticleEmitter) -> Entity {
    world.bevy_world_mut().spawn((emitter, Transform::default(), GlobalTransform::default())).id()
}

/// How many particles the emitter on `entity` has.
fn count(world: &AbyssWorld, entity: Entity) -> usize {
    world.bevy_world().resource::<ParticleRuns>().get(entity).map_or(0, |run| run.particles.len())
}

fn ask(world: &AbyssWorld, entity: Entity, request: ParticleRequest) {
    world.bevy_world().resource::<ParticleRequests>().ask(entity, request);
}

/// A burst once is sent as its time comes, at a cycle's start too, and never at or past the cycle's
/// end, which is the next one's start.
#[test]
fn a_burst_once_is_sent_as_its_time_comes() {
    let once = ParticleBurst::Once { time: 0.5, count: 7 };
    assert_eq!(bursts_between(once, 0.0, 0.4, true, 1.0), 0);
    assert_eq!(bursts_between(once, 0.4, 0.6, false, 1.0), 7);
    assert_eq!(bursts_between(once, 0.5, 0.6, false, 1.0), 0, "sent already, at the frame before");

    let start = ParticleBurst::Once { time: 0.0, count: 3 };
    assert_eq!(bursts_between(start, 0.0, 0.1, true, 1.0), 3, "at the start of a cycle");
    assert_eq!(bursts_between(start, 0.0, 0.1, false, 1.0), 0, "not again later in it");
    assert_eq!(
        bursts_between(ParticleBurst::Once { time: 1.0, count: 3 }, 0.9, 1.0, false, 1.0),
        0,
        "at the end is the next start"
    );
}

/// A repeated burst is sent its cycles' times, as many as fit in the window; with no number of
/// cycles, as long as the cycle goes on, never at its end.
#[test]
fn a_repeated_burst_is_sent_each_time() {
    let thrice = ParticleBurst::Repeated { time: 0.0, count: 2, cycles: 3, interval: 0.1 };
    assert_eq!(bursts_between(thrice, 0.0, 1.0, true, 1.0), 6);
    assert_eq!(bursts_between(thrice, 0.05, 0.15, false, 1.0), 2, "the second alone");

    let always = ParticleBurst::Repeated { time: 0.0, count: 1, cycles: 0, interval: 0.25 };
    assert_eq!(bursts_between(always, 0.0, 1.0, true, 1.0), 4, "0, 0.25, 0.5 and 0.75");
}

/// Each shape puts particles inside it and sends them its way: a cone up within its angle from a
/// disc, a hemisphere upward, a circle in the XY plane within its arc, an edge along X, up.
#[test]
fn each_shape_sends_particles_from_it_its_way() {
    let mut dice = Dice(7);
    for _ in 0..500 {
        let (place, way) =
            point_in(ParticleShape::Cone { angle: 25.0, radius: 2.0, thickness: 1.0 }, &mut dice);
        assert!(place.y.abs() < 1e-6 && place.length() <= 2.0 + 1e-4, "{place}");
        assert!(way.angle_between(Vec3::Y).to_degrees() <= 25.0 + 1e-3, "{way}");

        let (place, way) =
            point_in(ParticleShape::Hemisphere { radius: 1.0, thickness: 0.0 }, &mut dice);
        assert!(way.y >= 0.0 && (place.length() - 1.0).abs() < 1e-4, "its surface alone: {place}");

        let (place, way) =
            point_in(ParticleShape::Circle { radius: 1.0, thickness: 1.0, arc: 90.0 }, &mut dice);
        assert!(place.z == 0.0 && way.z == 0.0 && place.x >= -1e-5 && place.y >= -1e-5, "{place}");

        let (place, way) = point_in(ParticleShape::Edge { length: 4.0 }, &mut dice);
        assert!(place.y == 0.0 && place.x.abs() <= 2.0 && way == Vec3::Y, "{place}");

        let (place, _) =
            point_in(ParticleShape::Box { width: 2.0, height: 4.0, depth: 6.0 }, &mut dice);
        assert!(place.x.abs() <= 1.0 && place.y.abs() <= 2.0 && place.z.abs() <= 3.0, "{place}");
    }
}

/// An emitter plays on awake only while the game plays: ten a second for a second are ten; and
/// they all go as play stops.
#[test]
fn an_emitter_plays_on_awake_while_the_game_plays() {
    let mut world = world();
    world.set_game_mode(GameMode::Editing).unwrap();
    let fountain = emitter(&mut world, ParticleEmitter::default());
    frames(&mut world, 5);
    assert_eq!(count(&world, fountain), 0, "not while editing");

    world.set_game_mode(GameMode::Playing).unwrap();
    frames(&mut world, 10);
    let out = count(&world, fountain);
    assert!((9..=11).contains(&out), "{out}");
    let state = world.bevy_world().resource::<ParticleRequests>().state_of(fountain);
    assert_eq!((state.count as usize, state.playing), (out, true));

    world.set_game_mode(GameMode::Editing).unwrap();
    frames(&mut world, 1);
    assert_eq!(count(&world, fountain), 0);
    assert!(world.bevy_world().resource::<ParticleRuns>().get(fountain).is_none());
}

/// One that does not play on awake sends out what it is asked to emit; played, it sends out its
/// rate; stopped and cleared, it has none, and is not playing.
#[test]
fn an_emitter_plays_stops_and_emits_as_it_is_asked() {
    let mut world = world();
    let fountain = emitter(
        &mut world,
        ParticleEmitter {
            play_on_awake: false,
            rate_over_time: ParticleNumber::Constant(100.0),
            ..ParticleEmitter::default()
        },
    );
    frames(&mut world, 3);
    assert_eq!(count(&world, fountain), 0);

    ask(&world, fountain, ParticleRequest::Emit(5));
    frames(&mut world, 1);
    assert_eq!(count(&world, fountain), 5);

    ask(&world, fountain, ParticleRequest::Play);
    frames(&mut world, 2);
    assert!(count(&world, fountain) > 20);

    ask(&world, fountain, ParticleRequest::Stop { clear: true });
    frames(&mut world, 1);
    assert_eq!(count(&world, fountain), 0);
    assert!(!world.bevy_world().resource::<ParticleRequests>().state_of(fountain).playing);
}

/// A cycle that does not loop sends its burst and stops at its end; and no more than the most it
/// may have are ever out.
#[test]
fn a_cycle_that_does_not_loop_stops_and_the_most_is_kept_to() {
    let mut world = world();
    let burst = emitter(
        &mut world,
        ParticleEmitter {
            looping: false,
            duration: 0.5,
            rate_over_time: ParticleNumber::Constant(0.0),
            bursts: vec![ParticleBurst::Once { time: 0.0, count: 7 }],
            ..ParticleEmitter::default()
        },
    );
    let crowded = emitter(
        &mut world,
        ParticleEmitter {
            rate_over_time: ParticleNumber::Constant(1000.0),
            max_particles: 20,
            ..ParticleEmitter::default()
        },
    );
    frames(&mut world, 10);

    assert_eq!(count(&world, burst), 7);
    assert!(!world.bevy_world().resource::<ParticleRuns>().get(burst).unwrap().playing());
    assert_eq!(count(&world, crowded), 20);
}

/// An emitter at `place`.
fn emitter_at(world: &mut AbyssWorld, emitter: ParticleEmitter, place: Vec3) -> Entity {
    world
        .bevy_world_mut()
        .spawn((
            emitter,
            Transform::from_translation(place),
            GlobalTransform::from_translation(place),
        ))
        .id()
}

/// One that sends a burst of `count` still particles at its cycle's start and nothing else.
fn bursting(count: u32) -> ParticleEmitter {
    ParticleEmitter {
        start_speed: ParticleNumber::Constant(0.0),
        rate_over_time: ParticleNumber::Constant(0.0),
        bursts: vec![ParticleBurst::Once { time: 0.0, count }],
        shape: ParticleShape::Edge { length: 0.0 },
        ..ParticleEmitter::default()
    }
}

/// The particles of the emitter on `entity`.
fn particles(world: &AbyssWorld, entity: Entity) -> Vec<Particle> {
    world
        .bevy_world()
        .resource::<ParticleRuns>()
        .get(entity)
        .map_or_else(Vec::new, |run| run.particles.clone())
}

/// A particle in the world's space stays where it came out as the emitter moves on; one in the
/// emitter's stays where it is in it.
#[test]
fn particles_move_in_their_space() {
    let mut world = world();
    let still = |space| ParticleEmitter { simulation_space: space, ..bursting(1) };
    let worlds = emitter_at(&mut world, still(ParticleSpace::World), Vec3::new(5.0, 0.0, 0.0));
    let locals = emitter_at(&mut world, still(ParticleSpace::Local), Vec3::new(5.0, 0.0, 0.0));
    frames(&mut world, 1);

    for entity in [worlds, locals] {
        world.bevy_world_mut().get_mut::<Transform>(entity).unwrap().translation =
            Vec3::new(10.0, 0.0, 0.0);
    }
    frames(&mut world, 2);

    assert_eq!(
        particles(&world, worlds)[0].position,
        Vec3::new(5.0, 0.0, 0.0),
        "where it came out, in the world"
    );
    assert_eq!(
        particles(&world, locals)[0].position,
        Vec3::ZERO,
        "where it came out, in the emitter"
    );
}

/// A particle goes as its life ends.
#[test]
fn particles_go_as_their_lives_end() {
    let mut world = world();
    let short = emitter(
        &mut world,
        ParticleEmitter {
            start_lifetime: ParticleNumber::Constant(0.25),
            duration: 10.0,
            ..bursting(5)
        },
    );
    frames(&mut world, 3);
    assert_eq!(count(&world, short), 5, "a fifth of a second old");

    frames(&mut world, 1);
    assert_eq!(count(&world, short), 0, "three tenths old, past their quarter");
}

/// A cycle that loops sends its bursts again each time round: three cycles of half a second,
/// three bursts.
#[test]
fn a_looping_cycles_bursts_come_again_each_time_round() {
    let mut world = world();
    let pulsing = emitter(&mut world, ParticleEmitter { duration: 0.5, ..bursting(3) });
    frames(&mut world, 13);

    assert_eq!(count(&world, pulsing), 9);
}

/// Asked to play while it plays, an emitter goes on with its cycle rather than starting it again,
/// whose start would burst again.
#[test]
fn playing_what_plays_starts_nothing_again() {
    let mut world = world();
    let once =
        emitter(&mut world, ParticleEmitter { looping: false, duration: 1.0, ..bursting(4) });
    frames(&mut world, 3);
    ask(&world, once, ParticleRequest::Play);
    frames(&mut world, 2);

    assert_eq!(count(&world, once), 4);
}

/// A number picked between two is each of them at its ends and between them inside; particles
/// given one differ.
#[test]
fn a_number_between_two_is_picked_between_them() {
    let between = ParticleNumber::RandomBetween { min: 1.0, max: 3.0 };
    assert_eq!((between.at(0.0, 0.0), between.at(0.0, 0.5), between.at(0.0, 1.0)), (1.0, 2.0, 3.0));
    assert_eq!(ParticleNumber::Constant(4.0).at(0.0, 0.7), 4.0);
    assert_eq!(between.most(), 3.0);

    let mut world = world();
    let mixed = emitter(&mut world, ParticleEmitter { start_size: between, ..bursting(50) });
    frames(&mut world, 1);
    let sizes: Vec<f32> = particles(&world, mixed).iter().map(|particle| particle.size.x).collect();
    assert!(sizes.iter().all(|size| (1.0..=3.0).contains(size)), "{sizes:?}");
    let spread = sizes.iter().copied().fold(f32::MIN, f32::max)
        - sizes.iter().copied().fold(f32::MAX, f32::min);
    assert!(spread > 1.0, "{sizes:?}");
}

/// A cone sends particles out at angles up to its own, and not all straight up; a way turned at
/// random goes every way.
#[test]
fn a_cone_spreads_and_a_random_way_turns() {
    let mut dice = Dice(11);
    let widest = (0..500)
        .map(|_| {
            point_in(ParticleShape::Cone { angle: 25.0, radius: 1.0, thickness: 1.0 }, &mut dice).1
        })
        .map(|way| way.angle_between(Vec3::Y).to_degrees())
        .fold(0.0, f32::max);
    assert!(widest > 20.0 && widest <= 25.0 + 1e-3, "{widest}");

    let mut world = world();
    let scattered = emitter(
        &mut world,
        ParticleEmitter {
            start_speed: ParticleNumber::Constant(1.0),
            randomize_direction: 1.0,
            ..bursting(30)
        },
    );
    frames(&mut world, 1);
    let downward =
        particles(&world, scattered).iter().filter(|particle| particle.velocity.y < 0.0).count();
    assert!(downward > 0, "some go down, which the edge never sends");
}

/// Gravity pulls a particle down as hard as its share of it says.
#[test]
fn gravity_pulls_particles_down() {
    let mut world = world();
    let falling = emitter(
        &mut world,
        ParticleEmitter {
            gravity: ParticleNumber::Constant(1.0),
            simulation_space: ParticleSpace::World,
            ..bursting(1)
        },
    );
    frames(&mut world, 3);

    let particle = particles(&world, falling)[0];
    assert!((particle.velocity.y + (GRAVITY * 0.2)).abs() < 1e-3, "{}", particle.velocity.y);
    assert!(particle.position.y < 0.0);

    // An emitter upside down pulls its own particles toward its own up, which is the world's down.
    let turned = Transform::from_rotation(bevy_math::Quat::from_rotation_z(std::f32::consts::PI));
    let upside_down = world
        .bevy_world_mut()
        .spawn((
            ParticleEmitter { gravity: ParticleNumber::Constant(1.0), ..bursting(1) },
            turned,
            GlobalTransform::from(turned),
        ))
        .id();
    frames(&mut world, 3);
    assert!(
        particles(&world, upside_down)[0].velocity.y > 0.0,
        "{}",
        particles(&world, upside_down)[0].velocity
    );
}

/// A color picked between two is mixed in linear light, each of them at its ends.
#[test]
fn a_color_between_two_is_mixed() {
    let between = crate::particles::ParticleColor::RandomBetween {
        a: bevy_color::Color::BLACK,
        b: bevy_color::Color::WHITE,
    };
    assert_eq!(between.at(0.0, 0.0).red, 0.0);
    assert!((between.at(0.0, 0.5).red - 0.5).abs() < 1e-5, "{:?}", between.at(0.0, 0.5));
    assert_eq!(between.at(0.0, 1.0).red, 1.0);
}

/// An emitter with a rate over distance sends out as many as it is moved for: two a unit, five
/// units, ten.
#[test]
fn moving_an_emitter_sends_particles_by_the_distance() {
    let mut world = world();
    let trail = emitter(
        &mut world,
        ParticleEmitter {
            rate_over_time: ParticleNumber::Constant(0.0),
            rate_over_distance: ParticleNumber::Constant(2.0),
            ..ParticleEmitter::default()
        },
    );
    frames(&mut world, 2);
    for step in 1..=5 {
        world.bevy_world_mut().get_mut::<Transform>(trail).unwrap().translation =
            Vec3::new(step as f32, 0.0, 0.0);
        frames(&mut world, 1);
    }

    assert_eq!(count(&world, trail), 10);
}

/// Paused, nothing moves and what is asked waits for play to go on; an emitter that is gone takes
/// its particles with it.
#[test]
fn paused_it_waits_and_gone_it_takes_its_particles() {
    let mut world = world();
    let held =
        emitter(&mut world, ParticleEmitter { play_on_awake: false, ..ParticleEmitter::default() });
    frames(&mut world, 2);
    world.set_game_mode(GameMode::Paused).unwrap();
    ask(&world, held, ParticleRequest::Emit(3));
    frames(&mut world, 2);
    assert_eq!(count(&world, held), 0);

    world.set_game_mode(GameMode::Playing).unwrap();
    frames(&mut world, 1);
    assert_eq!(count(&world, held), 3);

    world.bevy_world_mut().despawn(held);
    frames(&mut world, 1);
    assert!(world.bevy_world().resource::<ParticleRuns>().get(held).is_none());
}

/// Prewarmed, a looping emitter starts as if a cycle had gone by: as many out at its first frame as
/// after five seconds of a cold one.
#[test]
fn a_prewarmed_emitter_starts_warm() {
    let mut world = world();
    let warm = emitter(&mut world, ParticleEmitter { prewarm: true, ..ParticleEmitter::default() });
    let once = emitter(
        &mut world,
        ParticleEmitter { prewarm: true, looping: false, ..ParticleEmitter::default() },
    );
    frames(&mut world, 1);

    let out = count(&world, warm);
    assert!((45..=55).contains(&out), "{out}");
    assert!(count(&world, once) <= 1, "a cycle that does not loop is never warm");
}

/// A curve with keys at its ends and middle.
fn curve(keys: &[(f32, f32)]) -> crate::particles::ParticleCurve {
    crate::particles::ParticleCurve {
        keys: keys
            .iter()
            .map(|&(time, value)| crate::particles::ParticleKey::at(time, value))
            .collect(),
    }
}

/// A curve is each key's value at its time, the first's before it and the last's after, smooth
/// between and never past the keys either side; one with no keys is nothing, and its most is its
/// highest key's.
#[test]
fn a_curve_passes_through_its_keys_and_never_past_them() {
    let rising = curve(&[(0.0, 0.0), (0.5, 1.0), (1.0, 4.0)]);
    assert_eq!(
        (rising.at(-1.0), rising.at(0.0), rising.at(0.5), rising.at(1.0), rising.at(2.0)),
        (0.0, 0.0, 1.0, 4.0, 4.0)
    );
    let mut last = rising.at(0.0);
    for step in 1..=100 {
        let now = rising.at(step as f32 / 100.0);
        assert!(now >= last - 1e-5, "rises all the way: {last} then {now} at {step}");
        last = now;
    }
    let hump = curve(&[(0.0, 0.0), (0.5, 1.0), (1.0, 0.0)]);
    assert!(
        (0..=100).all(|step| hump.at(step as f32 / 100.0) <= 1.0 + 1e-5),
        "never over its peak"
    );
    assert!((hump.at(0.25) - 0.5).abs() < 0.2, "{}", hump.at(0.25));
    assert_eq!(
        (rising.most(), hump.most(), curve(&[]).at(0.5), curve(&[]).most()),
        (4.0, 1.0, 0.0, 0.0)
    );

    // A gentle rise beside a steep one: the slope at the key between is held down so the gentle part
    // never dips under its start nor goes over its end.
    let kinked = curve(&[(0.0, 0.0), (0.5, 0.05), (1.0, 1.0)]);
    assert!(
        (0..=50).all(|step| (-1e-5..=0.05 + 1e-5).contains(&kinked.at(step as f32 / 100.0))),
        "{:?}",
        (0..=50).map(|step| kinked.at(step as f32 / 100.0)).collect::<Vec<_>>()
    );

    let between = ParticleNumber::RandomBetweenCurves {
        min: curve(&[(0.0, 0.0), (1.0, 0.0)]),
        max: curve(&[(0.0, 2.0), (1.0, 4.0)]),
    };
    assert_eq!((between.at(0.0, 0.5), between.at(1.0, 0.5), between.most()), (1.0, 2.0, 4.0));
    assert_eq!(
        (between.at(1.0, 0.0), between.at(1.0, 1.0), between.at(1.0, 0.25)),
        (0.0, 4.0, 1.0)
    );
}

/// A handle's weight says how far the curve keeps to its slope, though the key the other side's is a
/// third: a long flat handle out of the first key holds the curve low longer than a short one.
#[test]
fn a_weight_shapes_the_curve_beside_a_key_of_a_third() {
    use crate::particles::{ParticleCurve, ParticleKey, ParticleKeyMode};
    let leaving = |weight: f32| ParticleCurve {
        keys: vec![
            ParticleKey {
                out_weight: weight,
                mode: ParticleKeyMode::Free,
                ..ParticleKey::at(0.0, 0.0)
            },
            ParticleKey::at(1.0, 1.0),
        ],
    };
    let (long, plain) = (leaving(0.9).at(0.25), leaving(crate::particles::curve::THIRD).at(0.25));
    assert!(long < plain - 0.01, "{long} against {plain}");
}

/// A gradient is each key's color at its time, mixed in linear light between them.
#[test]
fn a_gradient_mixes_its_keys() {
    use bevy_color::Color;
    let fading = crate::particles::ParticleGradient {
        keys: vec![
            crate::particles::ParticleColorKey {
                time: 0.0,
                color: Color::linear_rgba(1.0, 0.0, 0.0, 1.0),
            },
            crate::particles::ParticleColorKey {
                time: 1.0,
                color: Color::linear_rgba(0.0, 0.0, 1.0, 0.0),
            },
        ],
    };
    let middle = fading.at(0.5);
    assert!(
        (middle.red - 0.5).abs() < 1e-5
            && (middle.blue - 0.5).abs() < 1e-5
            && (middle.alpha - 0.5).abs() < 1e-5,
        "{middle:?}"
    );
    let quarter = fading.at(0.25);
    assert!((quarter.red - 0.75).abs() < 1e-5 && (quarter.blue - 0.25).abs() < 1e-5, "{quarter:?}");
    assert_eq!(fading.at(2.0).blue, 1.0);

    let either = crate::particles::ParticleColor::RandomBetweenGradients {
        a: fading.clone(),
        b: crate::particles::ParticleGradient {
            keys: vec![crate::particles::ParticleColorKey { time: 0.0, color: Color::WHITE }],
        },
    };
    assert_eq!(either.at(0.0, 0.0), bevy_color::LinearRgba::RED);
    assert_eq!(either.at(0.0, 1.0), bevy_color::LinearRgba::WHITE);
    assert_eq!(
        crate::particles::ParticleGradient { keys: vec![] }.at(0.5),
        bevy_color::LinearRgba::WHITE
    );
}

/// Over its life a particle grows and fades as its curve and gradient say, half way along at half
/// its life, and turns as fast as its rotation over its life says.
#[test]
fn size_color_and_turn_follow_a_particles_life() {
    use bevy_color::Color;
    let mut world = world();
    let fading = emitter(
        &mut world,
        ParticleEmitter {
            start_lifetime: ParticleNumber::Constant(2.0),
            start_size: ParticleNumber::Constant(2.0),
            start_color: crate::particles::ParticleColor::Constant(Color::linear_rgba(
                0.5, 1.0, 1.0, 1.0,
            )),
            size_over_lifetime: Some(ParticleNumber::Curve(curve(&[(0.0, 0.5), (1.0, 0.0)]))),
            color_over_lifetime: Some(crate::particles::ParticleColor::Gradient(
                crate::particles::ParticleGradient {
                    keys: vec![
                        crate::particles::ParticleColorKey { time: 0.0, color: Color::WHITE },
                        crate::particles::ParticleColorKey {
                            time: 1.0,
                            color: Color::linear_rgba(1.0, 1.0, 1.0, 0.0),
                        },
                    ],
                },
            )),
            rotation_over_lifetime: Some(ParticleNumber::Constant(90.0)),
            ..bursting(1)
        },
    );
    frames(&mut world, 1);
    let born = particles(&world, fading)[0];
    assert_eq!(
        (born.size.x, born.color.x, born.color.w),
        (1.0, 0.5, 1.0),
        "as it starts, before it has lived a frame"
    );

    frames(&mut world, 10);
    let middle = particles(&world, fading)[0];
    assert!((middle.size.x - 0.5).abs() < 1e-3, "{}", middle.size);
    assert!((middle.color.w - 0.5).abs() < 1e-3, "{}", middle.color.w);
    assert!((middle.color.x - 0.5).abs() < 1e-3, "its own start color, faded: {}", middle.color);
    assert!((middle.rotation.z - std::f32::consts::FRAC_PI_2).abs() < 1e-3, "{}", middle.rotation);
}

/// Velocity over its life carries a particle along without changing its own speed, and a stretched
/// one is drawn along the way it is carried; force over its life speeds it up.
#[test]
fn velocity_carries_and_force_speeds_up() {
    let mut world = world();
    let axes = |x: f32, y: f32| crate::particles::ParticleAxes {
        x: ParticleNumber::Constant(x),
        y: ParticleNumber::Constant(y),
        z: ParticleNumber::Constant(0.0),
        space: ParticleSpace::World,
    };
    let carried = emitter(
        &mut world,
        ParticleEmitter { velocity_over_lifetime: Some(axes(0.0, 2.0)), ..bursting(1) },
    );
    let pushed = emitter(
        &mut world,
        ParticleEmitter { force_over_lifetime: Some(axes(1.0, 0.0)), ..bursting(1) },
    );
    frames(&mut world, 11);

    let carried = particles(&world, carried)[0];
    assert_eq!(carried.velocity, Vec3::ZERO, "its own speed is as it was");
    assert!((carried.position.y - 2.0).abs() < 1e-3, "{}", carried.position);
    assert!(
        carried.moving.abs_diff_eq(Vec3::new(0.0, 2.0, 0.0), 1e-4),
        "it is drawn along the way it was carried: {}",
        carried.moving
    );
    let pushed = particles(&world, pushed)[0];
    assert!((pushed.velocity.x - 1.0).abs() < 1e-3, "{}", pushed.velocity);
}

/// Noise moves particles, and two in the same place the same way, as a field does.
#[test]
fn noise_moves_particles_as_a_field() {
    let mut world = world();
    let stirred = emitter(
        &mut world,
        ParticleEmitter {
            noise: Some(crate::particles::ParticleNoise {
                strength: 2.0,
                frequency: 0.7,
                scroll_speed: 0.3,
            }),
            ..bursting(2)
        },
    );
    frames(&mut world, 8);

    let out = particles(&world, stirred);
    assert!(out[0].position.length() > 0.05, "{}", out[0].position);
    assert!(
        out[0].position.distance(out[1].position) < 1e-5,
        "{} and {}",
        out[0].position,
        out[1].position
    );
    // Of two the same but for how fine the field is, each goes its own way.
    let noise = |frequency: f32| crate::particles::ParticleNoise {
        strength: 2.0,
        frequency,
        scroll_speed: 0.3,
    };
    let coarse = emitter(&mut world, ParticleEmitter { noise: Some(noise(0.7)), ..bursting(1) });
    let fine = emitter(&mut world, ParticleEmitter { noise: Some(noise(2.3)), ..bursting(1) });
    frames(&mut world, 8);
    let (coarse, fine) =
        (particles(&world, coarse)[0].position, particles(&world, fine)[0].position);
    assert!(coarse.distance(fine) > 1e-3, "{coarse} and {fine}");

    let field = noise_at(Vec3::new(0.3, 1.7, -2.2));
    assert!(
        field.abs().max_element() <= 1.0 && field != noise_at(Vec3::new(5.3, 1.7, -2.2)),
        "{field}"
    );
}

/// A field that scrolls moves on through a particle that hardly moves: what pushes it one frame is
/// not what pushes it the next, where a field that does not scroll pushes it the same way each time.
#[test]
fn a_scrolling_field_moves_through_what_stays() {
    let mut world = world();
    let still = |scroll_speed: f32| ParticleEmitter {
        noise: Some(crate::particles::ParticleNoise {
            strength: 0.001,
            frequency: 1.0,
            scroll_speed,
        }),
        ..bursting(1)
    };
    let scrolling = emitter(&mut world, still(2.0));
    let fixed = emitter(&mut world, still(0.0));
    frames(&mut world, 2);
    let at = |world: &AbyssWorld, entity| particles(world, entity)[0].position;
    let (scrolling_first, fixed_first) = (at(&world, scrolling), at(&world, fixed));
    frames(&mut world, 1);
    let (scrolling_second, fixed_second) = (at(&world, scrolling), at(&world, fixed));
    frames(&mut world, 1);
    let (scrolling_third, fixed_third) = (at(&world, scrolling), at(&world, fixed));

    let turned = |first: Vec3, second: Vec3, third: Vec3| {
        let (one, two) = (second - first, third - second);
        (one - two).length() / one.length().max(1e-12)
    };
    assert!(turned(scrolling_first, scrolling_second, scrolling_third) > 0.05);
    assert!(turned(fixed_first, fixed_second, fixed_third) < 0.01);
}

/// What a particle starts as is read along the cycle as it is sent out: a size rising over the
/// cycle, small at its start and big at its end, and a lifetime long and longer.
#[test]
fn a_start_value_follows_the_cycle() {
    let mut world = world();
    let growing = emitter(
        &mut world,
        ParticleEmitter {
            duration: 1.0,
            looping: false,
            start_size: ParticleNumber::Curve(curve(&[(0.0, 0.0), (1.0, 1.0)])),
            start_lifetime: ParticleNumber::Curve(curve(&[(0.0, 2.0), (1.0, 4.0)])),
            rate_over_time: ParticleNumber::Constant(20.0),
            ..ParticleEmitter::default()
        },
    );
    frames(&mut world, 12);

    let sizes: Vec<f32> =
        particles(&world, growing).iter().map(|particle| particle.size.x).collect();
    assert!(sizes.len() >= 18, "{}", sizes.len());
    assert!(sizes[0] < 0.2 && *sizes.last().unwrap() > 0.8, "{sizes:?}");
    let lives: Vec<f32> =
        particles(&world, growing).iter().map(|particle| particle.lifetime).collect();
    assert!(lives[0] < 2.3 && *lives.last().unwrap() > 3.6, "{lives:?}");
}

/// A 3D Start Size gives a particle its size along each axis apart and Size over Lifetime with its
/// axes apart multiplies each as it says; a 3D Start Rotation turns it about X and Y too, and
/// Rotation over Lifetime with its axes apart turns it about each. Without them, a particle is the
/// one size along every axis and turns on its face alone.
#[test]
fn sizes_and_turns_along_each_axis_apart() {
    let mut world = world();
    let apart = emitter(
        &mut world,
        ParticleEmitter {
            start_size: ParticleNumber::Constant(2.0),
            start_size_3d: Some(ParticleSize3d {
                y: ParticleNumber::Constant(3.0),
                z: ParticleNumber::Constant(4.0),
            }),
            start_rotation: ParticleNumber::Constant(90.0),
            start_rotation_3d: Some(ParticleRotation3d {
                x: ParticleNumber::Constant(30.0),
                y: ParticleNumber::Constant(60.0),
            }),
            size_over_lifetime: Some(ParticleNumber::Constant(1.0)),
            size_over_lifetime_3d: Some(ParticleSize3d {
                y: ParticleNumber::Constant(0.5),
                z: ParticleNumber::Constant(2.0),
            }),
            rotation_over_lifetime: Some(ParticleNumber::Constant(0.0)),
            rotation_over_lifetime_3d: Some(ParticleRotation3d {
                x: ParticleNumber::Constant(90.0),
                y: ParticleNumber::Constant(0.0),
            }),
            ..bursting(1)
        },
    );
    let one = emitter(
        &mut world,
        ParticleEmitter {
            start_size: ParticleNumber::Constant(2.0),
            start_rotation: ParticleNumber::Constant(90.0),
            rotation_over_lifetime: Some(ParticleNumber::Constant(90.0)),
            ..bursting(1)
        },
    );
    let degrees = |x: f32, y: f32, z: f32| Vec3::new(x, y, z).map(f32::to_radians);

    frames(&mut world, 1);
    let born = particles(&world, apart)[0];
    assert_eq!(born.start_size, Vec3::new(2.0, 3.0, 4.0));
    assert!(born.size.abs_diff_eq(Vec3::new(2.0, 1.5, 8.0), 1e-5), "{}", born.size);
    assert!(born.rotation.abs_diff_eq(degrees(30.0, 60.0, 90.0), 1e-5), "{}", born.rotation);
    let plain = particles(&world, one)[0];
    assert_eq!(plain.size, Vec3::splat(2.0));
    assert!(plain.rotation.abs_diff_eq(degrees(0.0, 0.0, 90.0), 1e-5), "{}", plain.rotation);

    frames(&mut world, 10);
    let later = particles(&world, apart)[0];
    assert!(later.size.abs_diff_eq(Vec3::new(2.0, 1.5, 8.0), 1e-5), "{}", later.size);
    assert!(later.rotation.abs_diff_eq(degrees(120.0, 60.0, 90.0), 1e-3), "{}", later.rotation);
    let plain = particles(&world, one)[0];
    assert!(plain.rotation.abs_diff_eq(degrees(0.0, 0.0, 180.0), 1e-3), "{}", plain.rotation);
}

/// While the game is edited the editor plays what is picked: the emitters on it and under it, from
/// their start whatever Play On Awake says, and no other; held while it pauses them; from nothing
/// again as it asks and as the picks change; never what a game asks; and none of it as play starts,
/// nor anything of the game's as play stops.
#[test]
fn the_editor_plays_the_emitters_picked_and_those_under_them() {
    let mut world = world();
    world.set_game_mode(GameMode::Editing).unwrap();
    let parent =
        emitter(&mut world, ParticleEmitter { play_on_awake: false, ..ParticleEmitter::default() });
    let child = emitter(&mut world, ParticleEmitter::default());
    world.bevy_world_mut().entity_mut(child).insert(bevy_ecs::hierarchy::ChildOf(parent));
    let other = emitter(&mut world, ParticleEmitter::default());
    let state = |world: &mut AbyssWorld| world.particle_preview();

    frames(&mut world, 3);
    assert_eq!((count(&world, parent), count(&world, other)), (0, 0), "nothing picked");
    assert_eq!(state(&mut world).emitters, 0);

    world.preview_particles(&[parent.to_bits()], false).unwrap();
    frames(&mut world, 10);
    let (from, under) = (count(&world, parent), count(&world, child));
    assert!((9..=11).contains(&from) && (9..=11).contains(&under), "{from} and {under}");
    assert_eq!(count(&world, other), 0, "not picked");
    let shown = state(&mut world);
    assert_eq!((shown.emitters, shown.count as usize, shown.playing), (2, from + under, true));
    assert!((0.85..=1.05).contains(&shown.seconds), "{}", shown.seconds);

    // Held where they are, the clock with them.
    world.preview_particles(&[parent.to_bits()], true).unwrap();
    frames(&mut world, 1);
    let held: Vec<Vec3> =
        particles(&world, child).iter().map(|particle| particle.position).collect();
    let seconds = state(&mut world).seconds;
    frames(&mut world, 5);
    let now: Vec<Vec3> =
        particles(&world, child).iter().map(|particle| particle.position).collect();
    assert_eq!((now, state(&mut world).seconds), (held, seconds));

    // From nothing again, as asked.
    world.preview_particles(&[parent.to_bits()], false).unwrap();
    world.restart_particle_preview();
    frames(&mut world, 1);
    assert!(count(&world, child) <= 2, "{}", count(&world, child));
    assert!(state(&mut world).seconds <= 0.15, "{}", state(&mut world).seconds);

    // The child alone picked: from its start, its parent's particles gone, and what a game asks of
    // it not done.
    frames(&mut world, 5);
    world.preview_particles(&[child.to_bits()], false).unwrap();
    ask(&world, child, ParticleRequest::Emit(50));
    frames(&mut world, 2);
    assert!(world.bevy_world().resource::<ParticleRuns>().get(parent).is_none());
    assert!(particles(&world, child).iter().all(|particle| particle.age < 0.25), "from its start");
    assert!(count(&world, child) < 10, "{}", count(&world, child));
    assert_eq!((count(&world, other), state(&mut world).emitters), (0, 1));

    // As play starts the game's begin afresh, as they say: the parent does not play on awake.
    frames(&mut world, 5);
    let young = |world: &AbyssWorld, entity| {
        particles(world, entity).iter().all(|particle| particle.age < 0.15)
    };
    assert!(!young(&world, child), "the editor's had lived a while");
    world.set_game_mode(GameMode::Playing).unwrap();
    frames(&mut world, 1);
    assert_eq!(count(&world, parent), 0);
    assert!(young(&world, child) && young(&world, other));

    // And as it stops, the editor's begin afresh too, its clock with them.
    frames(&mut world, 10);
    world.set_game_mode(GameMode::Editing).unwrap();
    frames(&mut world, 1);
    assert_eq!(count(&world, other), 0);
    assert!(young(&world, child));
    assert!(state(&mut world).seconds <= 0.15, "{}", state(&mut world).seconds);
}

/// Particles that fall onto a Particle Plane stay on it with a Collision module, its bounce sending
/// them back up; without one they fall through, and a plane switched off is met by none.
#[test]
fn particles_meet_a_plane_with_a_collision_module() {
    let mut world = world();
    let floor = world
        .bevy_world_mut()
        .spawn((
            crate::particles::collision::ParticlePlane::default(),
            Transform::default(),
            GlobalTransform::default(),
        ))
        .id();
    let falling =
        |collision: Option<crate::particles::collision::ParticleCollision>| ParticleEmitter {
            gravity: ParticleNumber::Constant(1.0),
            start_lifetime: ParticleNumber::Constant(10.0),
            simulation_space: ParticleSpace::World,
            collision,
            ..bursting(5)
        };
    let met = emitter_at(
        &mut world,
        falling(Some(crate::particles::collision::ParticleCollision {
            bounce: ParticleNumber::Constant(0.5),
            ..Default::default()
        })),
        Vec3::new(0.0, 2.0, 0.0),
    );
    let through = emitter_at(&mut world, falling(None), Vec3::new(1.0, 2.0, 0.0));
    let lowest = |world: &AbyssWorld, entity| {
        particles(world, entity).iter().map(|particle| particle.position.y).fold(f32::MAX, f32::min)
    };

    let mut rose = false;
    let mut last = 2.0;
    for _ in 0..30 {
        frames(&mut world, 1);
        let now = lowest(&world, met);
        assert!(now >= 0.5 - 1e-3, "{now}: half its size above the floor at the least");
        rose |= now > last + 1e-4;
        last = now;
    }
    assert!(rose, "sent back up as it met it");
    assert!(lowest(&world, through) < -5.0, "{}", lowest(&world, through));

    // Prewarmed, its warm cycle meets the floor too.
    let warm = emitter_at(
        &mut world,
        ParticleEmitter {
            prewarm: true,
            duration: 3.0,
            rate_over_time: ParticleNumber::Constant(10.0),
            ..falling(Some(crate::particles::collision::ParticleCollision::default()))
        },
        Vec3::new(2.0, 1.0, 0.0),
    );
    frames(&mut world, 1);
    assert!(count(&world, warm) > 10, "{}", count(&world, warm));
    assert!(lowest(&world, warm) >= 0.5 - 1e-3, "{}", lowest(&world, warm));

    world.bevy_world_mut().entity_mut(floor).insert(bevy_ecs::entity_disabling::Disabled);
    frames(&mut world, 20);
    assert!(lowest(&world, met) < -1.0, "{}", lowest(&world, met));
}

/// In World mode particles meet the colliders of the provider that suits their emitter, through
/// the hookup, asked about the layers its Collides With names, and no Particle Plane; in Planes
/// mode the planes, and no provider; one naming a provider not registered meets nothing.
#[test]
fn in_world_mode_particles_meet_a_providers_colliders() {
    use std::sync::atomic::{AtomicU32, Ordering};

    use crate::particles::collision::{ParticleCollision, ParticleCollisionMode, ParticlePlane};

    let mut world = world();
    let asked: &'static AtomicU32 = Box::leak(Box::new(AtomicU32::new(0)));
    // SAFETY: `asked` lives as long as the test does, and the provider reads nothing else.
    unsafe {
        world
            .register_particle_colliders(
                "floor",
                "Floor",
                false,
                crate::particles::colliders::PARTICLE_COLLIDERS_VERSION,
                crate::particles::colliders::tests::floor,
                std::ptr::from_ref(asked).cast_mut().cast(),
            )
            .unwrap();
    }
    world.bevy_world_mut().spawn((
        ParticlePlane { infinite: true, ..ParticlePlane::default() },
        Transform::from_xyz(0.0, 1.0, 0.0),
        GlobalTransform::from_xyz(0.0, 1.0, 0.0),
    ));
    let falling = |mode: ParticleCollisionMode, collide_with: &str| ParticleEmitter {
        gravity: ParticleNumber::Constant(1.0),
        start_lifetime: ParticleNumber::Constant(10.0),
        simulation_space: ParticleSpace::World,
        collides_with: 0b110,
        collision: Some(ParticleCollision {
            mode,
            collide_with: collide_with.to_owned(),
            bounce: ParticleNumber::Constant(0.5),
            ..ParticleCollision::default()
        }),
        ..bursting(5)
    };
    let met =
        emitter_at(&mut world, falling(ParticleCollisionMode::World, ""), Vec3::new(0.0, 2.0, 0.0));
    let planes = emitter_at(
        &mut world,
        falling(ParticleCollisionMode::Planes, ""),
        Vec3::new(1.0, 2.0, 0.0),
    );
    let missing = emitter_at(
        &mut world,
        falling(ParticleCollisionMode::World, "acme.physics"),
        Vec3::new(2.0, 2.0, 0.0),
    );
    let lowest = |world: &AbyssWorld, entity| {
        particles(world, entity).iter().map(|particle| particle.position.y).fold(f32::MAX, f32::min)
    };

    frames(&mut world, 30);
    let floor = lowest(&world, met);
    assert!((0.5 - 1e-3..1.0).contains(&floor), "{floor}: through the plane, on the floor");
    assert!(lowest(&world, planes) >= 1.5 - 1e-3, "{}", lowest(&world, planes));
    assert!(lowest(&world, missing) < -1.0, "{}", lowest(&world, missing));
    assert_eq!(asked.load(Ordering::Relaxed), 0b110);

    assert!(world.unregister_particle_colliders("floor"));
    frames(&mut world, 20);
    assert!(lowest(&world, met) < -1.0, "{}", lowest(&world, met));
}

/// Drawn flat, every shape lies in the emitter's XY plane: what a cone, a sphere and a box send out
/// is where Z is nought, going nowhere along it, though noise moves it about; in 3D a cone's are not.
#[test]
fn a_flat_emitters_shapes_lie_in_its_xy_plane() {
    let mut world = world();
    let sending = |shape: ParticleShape, flat: bool| ParticleEmitter {
        shape,
        flat,
        start_speed: ParticleNumber::Constant(2.0),
        start_lifetime: ParticleNumber::Constant(10.0),
        noise: Some(crate::particles::ParticleNoise::default()),
        ..bursting(30)
    };
    let cone = ParticleShape::Cone { angle: 30.0, radius: 1.0, thickness: 1.0 };
    let flat = [
        emitter(&mut world, sending(cone, true)),
        emitter(&mut world, sending(ParticleShape::Sphere { radius: 1.0, thickness: 1.0 }, true)),
        emitter(
            &mut world,
            sending(ParticleShape::Box { width: 2.0, height: 2.0, depth: 2.0 }, true),
        ),
    ];
    let deep = emitter(&mut world, sending(cone, false));
    frames(&mut world, 5);

    for entity in flat {
        let sent = particles(&world, entity);
        assert_eq!(sent.len(), 30);
        assert!(
            sent.iter().all(|particle| particle.position.z == 0.0 && particle.moving.z == 0.0),
            "{:?}",
            sent.iter().map(|particle| particle.position).collect::<Vec<_>>()
        );
    }
    assert!(particles(&world, deep).iter().any(|particle| particle.position.z.abs() > 1e-3));
}

/// Code reads an emitter's particles as of the last frame, in the world: where the emitter's space
/// puts them, how they go, how long they have lived and live, how big and what color; none for an
/// emitter with none out, and an id that packs no entity refused.
#[test]
fn code_reads_an_emitters_particles_in_the_world() {
    let mut world = world();
    let turned = Transform::from_xyz(0.0, 5.0, 0.0)
        .with_rotation(bevy_math::Quat::from_rotation_z(std::f32::consts::PI));
    let entity = world
        .bevy_world_mut()
        .spawn((
            ParticleEmitter {
                start_speed: ParticleNumber::Constant(2.0),
                start_size: ParticleNumber::Constant(0.5),
                start_lifetime: ParticleNumber::Constant(3.0),
                shape: ParticleShape::Edge { length: 0.0 },
                ..bursting(3)
            },
            turned,
            GlobalTransform::from(turned),
        ))
        .id();
    let none = world.bevy_world_mut().spawn(ParticleEmitter::default()).id();
    frames(&mut world, 2);

    let read = world.particles_of(entity.to_bits()).unwrap();
    assert_eq!(read.len(), 3);
    for particle in &read {
        // Sent up the emitter's +Y, which it turns to the world's -Y, from five units up.
        assert!(particle.velocity[1] < -1.9, "{particle:?}");
        assert!((4.0..5.0).contains(&particle.position[1]), "{particle:?}");
        assert_eq!((particle.lifetime, particle.size), (3.0, [0.5; 3]));
        assert!(particle.age > 0.0 && particle.color[3] > 0.0, "{particle:?}");
    }
    assert!(world.particles_of(none.to_bits()).unwrap().is_empty());
    assert!(world.particles_of(0).is_err());
}

/// In Planes mode particles meet the planes alone: with none in the world, a provider registered
/// is met by none of them, and they fall.
#[test]
fn in_planes_mode_a_provider_is_never_met() {
    use std::sync::atomic::AtomicU32;

    use crate::particles::collision::{ParticleCollision, ParticleCollisionMode};

    let mut world = world();
    let asked: &'static AtomicU32 = Box::leak(Box::new(AtomicU32::new(0)));
    // SAFETY: `asked` lives as long as the test does, and the provider reads nothing else.
    unsafe {
        world
            .register_particle_colliders(
                "floor",
                "Floor",
                false,
                crate::particles::colliders::PARTICLE_COLLIDERS_VERSION,
                crate::particles::colliders::tests::floor,
                std::ptr::from_ref(asked).cast_mut().cast(),
            )
            .unwrap();
    }
    let planes = emitter_at(
        &mut world,
        ParticleEmitter {
            gravity: ParticleNumber::Constant(1.0),
            start_lifetime: ParticleNumber::Constant(10.0),
            simulation_space: ParticleSpace::World,
            collision: Some(ParticleCollision {
                mode: ParticleCollisionMode::Planes,
                ..ParticleCollision::default()
            }),
            ..bursting(5)
        },
        Vec3::new(0.0, 2.0, 0.0),
    );
    frames(&mut world, 20);
    assert!(particles(&world, planes).iter().all(|particle| particle.position.y < -1.0));
}

/// A sub-emitter under `parent` at `place` in its parent's space, fired as `sub` says.
fn sub_emitter(
    world: &mut AbyssWorld,
    parent: Entity,
    emitter: ParticleEmitter,
    sub: crate::particles::subemitter::ParticleSubEmitter,
    place: Vec3,
) -> Entity {
    let child = emitter_at(world, ParticleEmitter { sub_emitter: Some(sub), ..emitter }, place);
    world.bevy_world_mut().entity_mut(child).insert(bevy_ecs::hierarchy::ChildOf(parent));
    child
}

/// Fired at `trigger`, every time, taking nothing.
fn fired_at(
    trigger: crate::particles::subemitter::SubEmitterTrigger,
) -> crate::particles::subemitter::ParticleSubEmitter {
    crate::particles::subemitter::ParticleSubEmitter {
        trigger,
        ..crate::particles::subemitter::ParticleSubEmitter::default()
    }
}

/// Still particles, in the world, that live a quarter of a second: gone in the fourth frame.
fn short_lived(count: u32) -> ParticleEmitter {
    ParticleEmitter {
        start_lifetime: ParticleNumber::Constant(0.25),
        simulation_space: ParticleSpace::World,
        looping: false,
        ..bursting(count)
    }
}

/// A burst of `count` still particles in the world that live ten seconds, once.
fn lasting(count: u32) -> ParticleEmitter {
    ParticleEmitter {
        start_lifetime: ParticleNumber::Constant(10.0),
        simulation_space: ParticleSpace::World,
        looping: false,
        ..bursting(count)
    }
}

/// A sub-emitter at death plays where each of its parent's particles died, as it dies, its burst
/// for each; never of its own accord, though it plays on awake, nor where it is itself, which a
/// firing's shape is not.
#[test]
fn a_sub_emitter_plays_where_its_parents_particles_die() {
    use crate::particles::subemitter::SubEmitterTrigger;

    let mut world = world();
    let parent = emitter_at(&mut world, short_lived(5), Vec3::new(0.0, 2.0, 0.0));
    let sparks = sub_emitter(
        &mut world,
        parent,
        lasting(3),
        fired_at(SubEmitterTrigger::Death),
        Vec3::new(5.0, 0.0, 0.0),
    );

    frames(&mut world, 3);
    assert_eq!((count(&world, parent), count(&world, sparks)), (5, 0), "none died yet");

    frames(&mut world, 1);
    assert_eq!(count(&world, parent), 0);
    let made = particles(&world, sparks);
    assert_eq!(made.len(), 15, "three for each of five, in the frame they died");
    assert!(made.iter().all(|spark| spark.position.abs_diff_eq(Vec3::new(0.0, 2.0, 0.0), 1e-4)));

    frames(&mut world, 10);
    assert_eq!(count(&world, sparks), 15, "nothing more");
    assert!(!world.bevy_world().resource::<ParticleRuns>().get(sparks).unwrap().playing());
}

/// A sub-emitter at a collision plays where each particle met a plane, as it met it.
#[test]
fn a_sub_emitter_plays_where_its_parents_particles_meet_something() {
    use crate::particles::collision::{ParticleCollision, ParticlePlane};
    use crate::particles::subemitter::SubEmitterTrigger;

    let mut world = world();
    world.bevy_world_mut().spawn((
        ParticlePlane { infinite: true, ..ParticlePlane::default() },
        Transform::default(),
        GlobalTransform::default(),
    ));
    let falling = ParticleEmitter {
        gravity: ParticleNumber::Constant(1.0),
        collision: Some(ParticleCollision {
            lifetime_loss: ParticleNumber::Constant(1.0),
            radius_scale: 0.0,
            ..ParticleCollision::default()
        }),
        ..lasting(4)
    };
    let parent = emitter_at(&mut world, falling, Vec3::new(0.0, 1.0, 0.0));
    let splash = sub_emitter(
        &mut world,
        parent,
        lasting(2),
        fired_at(SubEmitterTrigger::Collision),
        Vec3::ZERO,
    );

    frames(&mut world, 20);
    assert_eq!(count(&world, parent), 0, "each lost all its life where it met the plane");
    let made = particles(&world, splash);
    assert_eq!(made.len(), 8, "two for each of four");
    assert!(made.iter().all(|drop| drop.position.y.abs() < 1e-3), "on the plane");
}

/// A sub-emitter at birth plays a cycle for each of its parent's particles, going where it goes —
/// its trail left along its way — and ending as it does; stopped, it sends no more.
#[test]
fn a_sub_emitter_at_birth_follows_each_particle_while_it_lives() {
    use crate::particles::subemitter::SubEmitterTrigger;

    let mut world = world();
    let rising = ParticleEmitter {
        start_speed: ParticleNumber::Constant(5.0),
        start_lifetime: ParticleNumber::Constant(0.55),
        simulation_space: ParticleSpace::World,
        looping: false,
        ..bursting(2)
    };
    let parent = emitter(&mut world, rising);
    let trail = ParticleEmitter {
        rate_over_time: ParticleNumber::Constant(10.0),
        bursts: Vec::new(),
        ..lasting(0)
    };
    let trail =
        sub_emitter(&mut world, parent, trail, fired_at(SubEmitterTrigger::Birth), Vec3::ZERO);

    frames(&mut world, 5);
    let left = particles(&world, trail);
    assert!((6..=10).contains(&left.len()), "a tenth of a second each, for two: {}", left.len());
    let highest = left.iter().map(|spark| spark.position.y).fold(0.0, f32::max);
    assert!(highest > 1.4, "left along the way up, not where it started: {highest}");
    assert!(
        left.iter().all(|spark| spark.position.x.abs() < 1e-4 && spark.position.z.abs() < 1e-4)
    );

    frames(&mut world, 3);
    let ended = count(&world, trail);
    frames(&mut world, 5);
    assert_eq!(count(&world, parent), 0);
    assert_eq!(count(&world, trail), ended, "its firings ended as their particles went");
    assert!(!world.bevy_world().resource::<ParticleRuns>().get(trail).unwrap().playing());

    // Stopped while a particle it follows lives, it sends no more.
    let again = emitter(
        &mut world,
        ParticleEmitter { start_lifetime: ParticleNumber::Constant(10.0), ..bursting(1) },
    );
    let trail = ParticleEmitter {
        rate_over_time: ParticleNumber::Constant(10.0),
        bursts: Vec::new(),
        ..lasting(0)
    };
    let stopped =
        sub_emitter(&mut world, again, trail, fired_at(SubEmitterTrigger::Birth), Vec3::ZERO);
    frames(&mut world, 3);
    ask(&world, stopped, ParticleRequest::Stop { clear: false });
    frames(&mut world, 1);
    let then = count(&world, stopped);
    frames(&mut world, 5);
    assert!(then > 0 && count(&world, stopped) == then, "{then}");
}

/// A sub-emitter's particles take from the one that fired it what its module says: its velocity
/// times Inherit Velocity added to theirs, its color and size multiplying theirs, its lifetime
/// multiplying theirs and its turn added to theirs; and none of it where nothing is ticked.
#[test]
fn a_sub_emitters_particles_take_what_it_says_from_the_one_that_fired_it() {
    use bevy_color::Color;

    use crate::particles::subemitter::{ParticleSubEmitter, SubEmitterTrigger};

    let mut world = world();
    let parent = ParticleEmitter {
        start_speed: ParticleNumber::Constant(4.0),
        start_size: ParticleNumber::Constant(2.0),
        start_rotation: ParticleNumber::Constant(30.0),
        start_color: crate::particles::ParticleColor::Constant(Color::linear_rgba(
            1.0, 0.5, 0.25, 0.8,
        )),
        ..short_lived(1)
    };
    let parent = emitter(&mut world, parent);
    let child = ParticleEmitter {
        start_size: ParticleNumber::Constant(0.5),
        start_lifetime: ParticleNumber::Constant(2.0),
        start_speed: ParticleNumber::Constant(0.0),
        ..lasting(1)
    };
    let taking = ParticleSubEmitter {
        trigger: SubEmitterTrigger::Death,
        inherit_color: true,
        inherit_size: true,
        inherit_rotation: true,
        inherit_lifetime: true,
        inherit_velocity: 0.5,
        ..ParticleSubEmitter::default()
    };
    let took = sub_emitter(&mut world, parent, child.clone(), taking, Vec3::ZERO);
    let plain =
        sub_emitter(&mut world, parent, child, fired_at(SubEmitterTrigger::Death), Vec3::ZERO);

    frames(&mut world, 4);
    let taken = particles(&world, took)[0];
    assert!(taken.velocity.abs_diff_eq(Vec3::new(0.0, 2.0, 0.0), 1e-4), "{}", taken.velocity);
    assert!(taken.size.abs_diff_eq(Vec3::ONE, 1e-5), "{}", taken.size);
    assert!((taken.lifetime - 0.5).abs() < 1e-5, "{}", taken.lifetime);
    assert!(
        taken.color.abs_diff_eq(bevy_math::Vec4::new(1.0, 0.5, 0.25, 0.8), 1e-5),
        "{}",
        taken.color
    );
    assert!((taken.rotation.z - 30f32.to_radians()).abs() < 1e-4, "{}", taken.rotation);

    let alone = particles(&world, plain)[0];
    assert_eq!((alone.velocity, alone.size, alone.lifetime), (Vec3::ZERO, Vec3::splat(0.5), 2.0));
    assert_eq!((alone.color, alone.rotation), (bevy_math::Vec4::ONE, Vec3::ZERO));
}

/// Emit Probability is the share of firings that play: about half of two hundred at a half, none at
/// nought.
#[test]
fn emit_probability_is_the_share_of_firings_that_play() {
    use crate::particles::subemitter::{ParticleSubEmitter, SubEmitterTrigger};

    let mut world = world();
    let parent = emitter(&mut world, ParticleEmitter { max_particles: 1000, ..short_lived(200) });
    let half = ParticleSubEmitter { probability: 0.5, ..fired_at(SubEmitterTrigger::Death) };
    let half = sub_emitter(&mut world, parent, lasting(1), half, Vec3::ZERO);
    let never = ParticleSubEmitter { probability: 0.0, ..fired_at(SubEmitterTrigger::Death) };
    let never = sub_emitter(&mut world, parent, lasting(1), never, Vec3::ZERO);

    frames(&mut world, 5);
    assert!((70..=130).contains(&count(&world, half)), "{}", count(&world, half));
    assert_eq!(count(&world, never), 0);
}

/// A sub-emitter plays in the frame its parent's particles fired it, made before its parent or
/// after; and a sub-emitter of a sub-emitter at what its particles do, in that frame too.
#[test]
fn a_sub_emitter_plays_in_the_frame_it_is_fired_and_so_does_one_under_it() {
    use crate::particles::subemitter::{ParticleSubEmitter, SubEmitterTrigger};

    let mut world = world();
    let death = fired_at(SubEmitterTrigger::Death);
    let parent = emitter(&mut world, short_lived(2));
    let after = sub_emitter(&mut world, parent, lasting(1), death, Vec3::ZERO);

    // Made before its parent.
    let before = emitter_at(
        &mut world,
        ParticleEmitter { sub_emitter: Some(death), ..lasting(1) },
        Vec3::ZERO,
    );
    let late_parent = emitter(&mut world, short_lived(2));
    world.bevy_world_mut().entity_mut(before).insert(bevy_ecs::hierarchy::ChildOf(late_parent));

    // Under the first, firing at births: each particle it sends, as it is sent.
    let born = ParticleSubEmitter { ..fired_at(SubEmitterTrigger::Birth) };
    let grandchild =
        ParticleEmitter { bursts: vec![ParticleBurst::Once { time: 0.0, count: 2 }], ..lasting(0) };
    let grandchild = sub_emitter(&mut world, after, grandchild, born, Vec3::ZERO);

    frames(&mut world, 4);
    assert_eq!((count(&world, parent), count(&world, late_parent)), (0, 0));
    assert_eq!((count(&world, after), count(&world, before)), (2, 2), "in the frame they died");
    assert_eq!(count(&world, grandchild), 4, "two for each of the two, in that frame");
}

/// A sub-emitter in its own space keeps its particles there: where a firing put them in the world,
/// relative to where it is.
#[test]
fn a_sub_emitter_in_its_own_space_puts_its_particles_where_the_firing_was() {
    use crate::particles::subemitter::SubEmitterTrigger;

    let mut world = world();
    let parent = emitter_at(&mut world, short_lived(1), Vec3::new(0.0, 2.0, 0.0));
    let local = ParticleEmitter { simulation_space: ParticleSpace::Local, ..lasting(1) };
    let local = sub_emitter(
        &mut world,
        parent,
        local,
        fired_at(SubEmitterTrigger::Death),
        Vec3::new(5.0, 0.0, 0.0),
    );

    frames(&mut world, 4);
    let kept = particles(&world, local)[0];
    assert!(kept.position.abs_diff_eq(Vec3::new(-5.0, 0.0, 0.0), 1e-4), "{}", kept.position);
    let seen = world.particles_of(local.to_bits()).unwrap();
    assert!(Vec3::from_array(seen[0].position).abs_diff_eq(Vec3::new(0.0, 2.0, 0.0), 1e-4));
}

/// While the game is edited, a sub-emitter picked plays its whole effect: the emitter at its top,
/// and every sub-emitter under that.
#[test]
fn a_sub_emitter_picked_plays_its_whole_effect() {
    use crate::particles::subemitter::SubEmitterTrigger;

    let mut world = world();
    world.set_game_mode(GameMode::Editing).unwrap();
    let parent = emitter(&mut world, short_lived(3));
    let sparks =
        sub_emitter(&mut world, parent, lasting(1), fired_at(SubEmitterTrigger::Death), Vec3::ZERO);

    world.preview_particles(&[sparks.to_bits()], false).unwrap();
    frames(&mut world, 5);
    assert!(world.bevy_world().resource::<ParticleRuns>().get(parent).is_some());
    assert_eq!(count(&world, sparks), 3);
    assert_eq!(world.particle_preview().emitters, 2);
}

/// A firing at a death plays its cycle from its start, in that frame its start alone, and once,
/// though the sub-emitter loops: its bursts later in the cycle too, and what it sends over time for
/// the cycle's length alone. A game's Play does not play a sub-emitter.
#[test]
fn a_firing_at_a_death_plays_its_cycle_once_and_play_does_not_play_a_sub_emitter() {
    use crate::particles::subemitter::SubEmitterTrigger;

    let mut world = world();
    let parent = emitter(&mut world, short_lived(1));
    let pops = ParticleEmitter {
        looping: true,
        duration: 0.5,
        bursts: vec![
            ParticleBurst::Once { time: 0.0, count: 2 },
            ParticleBurst::Once { time: 0.05, count: 3 },
        ],
        ..lasting(0)
    };
    let pops =
        sub_emitter(&mut world, parent, pops, fired_at(SubEmitterTrigger::Death), Vec3::ZERO);
    let steady = ParticleEmitter {
        looping: true,
        duration: 0.5,
        rate_over_time: ParticleNumber::Constant(20.0),
        bursts: Vec::new(),
        ..lasting(0)
    };
    let steady =
        sub_emitter(&mut world, parent, steady, fired_at(SubEmitterTrigger::Death), Vec3::ZERO);
    ask(&world, pops, ParticleRequest::Play);

    frames(&mut world, 3);
    assert_eq!(count(&world, pops), 0, "Play plays no sub-emitter");
    let state = world.bevy_world().resource::<ParticleRequests>().state_of(pops);
    assert!(!state.playing, "nor says it plays");
    frames(&mut world, 1);
    assert_eq!(count(&world, pops), 2, "its first burst as the particle died, the next not yet");
    frames(&mut world, 1);
    assert_eq!(count(&world, pops), 5, "its next in the frame after");
    frames(&mut world, 20);
    assert_eq!(count(&world, pops), 5, "and its cycle never again");
    let sent = count(&world, steady);
    assert!((9..=11).contains(&sent), "twenty a second for half a second: {sent}");
}

/// A sub-emitter at a collision plays where each particle met the world's colliders, as where one
/// met a plane.
#[test]
fn a_sub_emitter_plays_where_its_parents_particles_meet_the_worlds_colliders() {
    use std::sync::atomic::AtomicU32;

    use crate::particles::collision::{ParticleCollision, ParticleCollisionMode};
    use crate::particles::subemitter::SubEmitterTrigger;

    let mut world = world();
    let asked: &'static AtomicU32 = Box::leak(Box::new(AtomicU32::new(0)));
    // SAFETY: `asked` lives as long as the test does, and the provider reads nothing else.
    unsafe {
        world
            .register_particle_colliders(
                "floor",
                "Floor",
                false,
                crate::particles::colliders::PARTICLE_COLLIDERS_VERSION,
                crate::particles::colliders::tests::floor,
                std::ptr::from_ref(asked).cast_mut().cast(),
            )
            .unwrap();
    }
    let falling = ParticleEmitter {
        gravity: ParticleNumber::Constant(1.0),
        collision: Some(ParticleCollision {
            mode: ParticleCollisionMode::World,
            lifetime_loss: ParticleNumber::Constant(1.0),
            radius_scale: 0.0,
            ..ParticleCollision::default()
        }),
        ..lasting(3)
    };
    let parent = emitter_at(&mut world, falling, Vec3::new(0.0, 1.0, 0.0));
    let splash = sub_emitter(
        &mut world,
        parent,
        lasting(2),
        fired_at(SubEmitterTrigger::Collision),
        Vec3::ZERO,
    );

    frames(&mut world, 20);
    assert_eq!(count(&world, parent), 0, "each lost all its life where it met the floor");
    let made = particles(&world, splash);
    assert_eq!(made.len(), 6, "two for each of three");
    assert!(made.iter().all(|drop| drop.position.y.abs() < 1e-3), "on the floor");
}

/// A parent prewarmed has what a whole cycle left out from the start, and a sub-emitter at birth
/// fires at each of those as if it had just been sent out.
#[test]
fn a_prewarmed_parents_particles_each_fire_its_sub_emitter_at_birth() {
    use crate::particles::subemitter::SubEmitterTrigger;

    let mut world = world();
    let warm = ParticleEmitter {
        prewarm: true,
        duration: 1.0,
        start_lifetime: ParticleNumber::Constant(10.0),
        simulation_space: ParticleSpace::World,
        ..ParticleEmitter::default()
    };
    let parent = emitter(&mut world, warm);
    let once = ParticleEmitter {
        rate_over_time: ParticleNumber::Constant(0.0),
        bursts: vec![ParticleBurst::Once { time: 0.0, count: 1 }],
        ..lasting(0)
    };
    let marks =
        sub_emitter(&mut world, parent, once, fired_at(SubEmitterTrigger::Birth), Vec3::ZERO);

    frames(&mut world, 1);
    let out = count(&world, parent);
    assert!(out >= 9, "a warm cycle's: {out}");
    assert_eq!(count(&world, marks), out, "one for each, those the warm cycle left as well");
}

/// With Trails in Particle mode a run keeps a trail behind each particle as it goes, a point each
/// Minimum Vertex Distance; in Ribbon mode none, as the ribbon is drawn through the particles; and
/// Stop with clear takes them away with the particles.
#[test]
fn a_run_keeps_a_trail_behind_each_particle_in_particle_mode() {
    use crate::particles::trails::{ParticleTrails, TrailMode};

    let mut world = world();
    let going = ParticleEmitter {
        start_speed: ParticleNumber::Constant(5.0),
        start_lifetime: ParticleNumber::Constant(10.0),
        trails: Some(ParticleTrails {
            minimum_vertex_distance: 0.1,
            die_with_particles: false,
            ..ParticleTrails::default()
        }),
        ..bursting(3)
    };
    let entity = emitter(&mut world, going);
    let trails = |world: &AbyssWorld| {
        world.bevy_world().resource::<ParticleRuns>().get(entity).unwrap().trails().to_vec()
    };

    frames(&mut world, 5);
    let kept = trails(&world);
    assert_eq!(kept.len(), 3);
    assert!(kept.iter().all(|trail| trail.points.len() >= 3), "{kept:?}");

    let mode = |world: &mut AbyssWorld, mode| {
        let mut emitter = world.bevy_world_mut().get_mut::<ParticleEmitter>(entity).unwrap();
        emitter.trails.as_mut().unwrap().mode = mode;
    };
    mode(&mut world, TrailMode::Ribbon);
    frames(&mut world, 1);
    assert!(trails(&world).is_empty());

    mode(&mut world, TrailMode::Particle);
    frames(&mut world, 2);
    assert_eq!(trails(&world).len(), 3);
    ask(&world, entity, ParticleRequest::Stop { clear: true });
    frames(&mut world, 1);
    assert!(trails(&world).is_empty());
}
