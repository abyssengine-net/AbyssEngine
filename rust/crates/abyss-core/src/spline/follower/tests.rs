use core::time::Duration;

use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::system::RunSystemOnce;
use bevy_math::{Quat, Vec3};
use bevy_time::Time;
use bevy_transform::components::{GlobalTransform, Transform};

use super::*;
use crate::game::{GameMode, set_mode};
use crate::spline::{KnotMode, Spline, SplineKnot};
use crate::world::{AbyssWorld, WorldSetup};

/// A world playing, holding a spline of Corner knots from the origin four units along X, then four
/// up Y: eight units long, its corners' spans each slow at their ends, so only its length table
/// keeps a follower's speed even.
fn world() -> (World, Entity) {
    let mut world = World::new();
    world.init_resource::<Time>();
    set_mode(&mut world, GameMode::Playing);
    let spline = world
        .spawn((
            corners(&[[0.0, 0.0, 0.0], [4.0, 0.0, 0.0], [4.0, 4.0, 0.0]]),
            GlobalTransform::IDENTITY,
        ))
        .id();
    (world, spline)
}

/// A spline of Corner knots at `places`.
fn corners(places: &[[f32; 3]]) -> Spline {
    Spline {
        knots: places
            .iter()
            .map(|&at| SplineKnot {
                mode: KnotMode::Corner,
                ..SplineKnot::at(Vec3::from_array(at))
            })
            .collect(),
        closed: false,
    }
}

/// A follower along `spline` as `follower` says but for its spline.
fn follower(world: &mut World, spline: Entity, follower: SplineFollower) -> Entity {
    world
        .spawn((
            SplineFollower { spline: spline.to_bits(), ..follower },
            Transform::IDENTITY,
            GlobalTransform::IDENTITY,
        ))
        .id()
}

/// One frame `seconds` long.
fn step(world: &mut World, seconds: f32) {
    world.resource_mut::<Time>().advance_by(Duration::from_secs_f32(seconds));
    world.run_system_once(follow).unwrap();
}

fn at(world: &World, entity: Entity) -> Vec3 {
    world.get::<Transform>(entity).unwrap().translation
}

fn distance(world: &World, entity: Entity) -> f32 {
    world.get::<SplineFollower>(entity).unwrap().distance
}

fn near(a: Vec3, b: Vec3) -> bool {
    a.distance(b) < 1e-3
}

/// A follower goes its Speed's units a second along its spline, however the spline's spans pace
/// it, its Distance written back as it goes; Stop holds it at the end.
#[test]
fn a_follower_goes_at_an_even_speed_and_stops_at_the_end() {
    let (mut world, spline) = world();
    let cart = follower(
        &mut world,
        spline,
        SplineFollower { speed: 2.0, end: FollowEnd::Stop, ..Default::default() },
    );

    step(&mut world, 1.0);
    assert!(near(at(&world, cart), Vec3::new(2.0, 0.0, 0.0)), "{}", at(&world, cart));
    assert!((distance(&world, cart) - 2.0).abs() < 1e-5);
    step(&mut world, 2.0);
    assert!(near(at(&world, cart), Vec3::new(4.0, 2.0, 0.0)), "{}", at(&world, cart));

    step(&mut world, 5.0);
    assert_eq!(distance(&world, cart), 8.0);
    assert!(near(at(&world, cart), Vec3::new(4.0, 4.0, 0.0)));
    step(&mut world, 1.0);
    assert_eq!(distance(&world, cart), 8.0, "held at the end");
}

/// Loop goes on from the start past the end; a negative Speed goes back, and past the start goes on
/// from the end.
#[test]
fn a_follower_loops_round_either_way() {
    let (mut world, spline) = world();
    let cart = follower(
        &mut world,
        spline,
        SplineFollower { speed: 2.0, distance: 7.0, ..Default::default() },
    );
    step(&mut world, 1.0);
    assert!((distance(&world, cart) - 1.0).abs() < 1e-5);
    assert!(near(at(&world, cart), Vec3::new(1.0, 0.0, 0.0)));

    world.get_mut::<SplineFollower>(cart).unwrap().speed = -2.0;
    step(&mut world, 1.0);
    assert!((distance(&world, cart) - 7.0).abs() < 1e-5);
}

/// Ping-pong turns back at the end and goes back to the start, then out again; which way it goes is
/// kept while the game plays, held while paused, and forgotten while editing, when nothing moves.
#[test]
fn a_ping_pong_follower_turns_back_at_each_end_while_the_game_plays() {
    let (mut world, spline) = world();
    let cart = follower(
        &mut world,
        spline,
        SplineFollower {
            speed: 2.0,
            distance: 7.0,
            end: FollowEnd::PingPong,
            ..Default::default()
        },
    );

    step(&mut world, 1.0);
    assert!((distance(&world, cart) - 7.0).abs() < 1e-5, "past the end by one, so one back");
    assert!(world.resource::<Followers>().going_back(cart));
    step(&mut world, 1.0);
    assert!((distance(&world, cart) - 5.0).abs() < 1e-5);
    step(&mut world, 3.0);
    assert!((distance(&world, cart) - 1.0).abs() < 1e-5, "past the start by one, so one out");
    assert!(!world.resource::<Followers>().going_back(cart));

    step(&mut world, 4.0);
    assert!((distance(&world, cart) - 7.0).abs() < 1e-5);
    assert!(world.resource::<Followers>().going_back(cart));
    set_mode(&mut world, GameMode::Paused);
    step(&mut world, 1.0);
    assert!((distance(&world, cart) - 7.0).abs() < 1e-5, "held");

    set_mode(&mut world, GameMode::Editing);
    step(&mut world, 1.0);
    assert!((distance(&world, cart) - 7.0).abs() < 1e-5, "nothing moves while editing");
    assert!(!world.resource::<Followers>().going_back(cart), "forgotten");
}

/// Face Along turns it the way it goes, and the other way once it goes back: Right its X and Up its
/// Y about Z alone, Forward its -Z with its up the spline's; None leaves it turned as it was.
#[test]
fn face_along_turns_it_the_way_it_goes() {
    let (mut world, spline) = world();
    let right = follower(
        &mut world,
        spline,
        SplineFollower {
            speed: -2.0,
            distance: 6.0,
            face_along: FaceAlong::Right,
            ..Default::default()
        },
    );
    let up = follower(
        &mut world,
        spline,
        SplineFollower {
            speed: 0.0,
            distance: 2.0,
            face_along: FaceAlong::Up,
            ..Default::default()
        },
    );
    let kept = follower(&mut world, spline, SplineFollower { distance: 2.0, ..Default::default() });
    let turned = Quat::from_rotation_y(1.0);
    world.get_mut::<Transform>(kept).unwrap().rotation = turned;

    step(&mut world, 0.0);
    let turn = |world: &World, entity: Entity| world.get::<Transform>(entity).unwrap().rotation;
    assert!(near(turn(&world, right) * Vec3::X, Vec3::NEG_Y), "going back down the second span");
    assert!(near(turn(&world, up) * Vec3::Y, Vec3::X));
    assert_eq!(turn(&world, kept), turned);

    let ground =
        world.spawn((corners(&[[0.0, 0.0, 0.0], [0.0, 0.0, 4.0]]), GlobalTransform::IDENTITY)).id();
    let forward = follower(
        &mut world,
        ground,
        SplineFollower { face_along: FaceAlong::Forward, distance: 1.0, ..Default::default() },
    );
    step(&mut world, 0.0);
    assert!(near(turn(&world, forward) * Vec3::NEG_Z, Vec3::Z));
    assert!(near(turn(&world, forward) * Vec3::Y, Vec3::Y));
}

/// A follower under another entity is put where it is along the spline in the world, what it says
/// under its parent; one naming no spline, an entity with none, or itself, stays where it is.
#[test]
fn a_follower_is_put_in_the_world_and_one_with_no_spline_stays() {
    let (mut world, spline) = world();
    let parent = world
        .spawn((Transform::from_xyz(1.0, 0.0, 0.0), GlobalTransform::from_xyz(1.0, 0.0, 0.0)))
        .id();
    let cart = follower(&mut world, spline, SplineFollower { distance: 6.0, ..Default::default() });
    world.entity_mut(cart).insert(ChildOf(parent));

    let rock = world.spawn(GlobalTransform::IDENTITY).id();
    let lost = follower(&mut world, rock, SplineFollower::default());
    let none = world.spawn((SplineFollower::default(), Transform::from_xyz(3.0, 3.0, 3.0))).id();
    let own = world
        .spawn((
            corners(&[[0.0, 0.0, 0.0], [4.0, 0.0, 0.0]]),
            Transform::IDENTITY,
            GlobalTransform::IDENTITY,
        ))
        .id();
    world.entity_mut(own).insert(SplineFollower {
        spline: own.to_bits(),
        distance: 2.0,
        ..Default::default()
    });

    step(&mut world, 0.0);
    assert!(near(at(&world, cart), Vec3::new(3.0, 2.0, 0.0)), "{}", at(&world, cart));
    assert_eq!(at(&world, lost), Vec3::ZERO);
    assert_eq!(at(&world, none), Vec3::new(3.0, 3.0, 3.0));
    assert_eq!(at(&world, own), Vec3::ZERO);
}

/// In a world's frame a follower is moved before Bevy works out where everything is, so it is drawn
/// where it is along its spline that frame, and what is under it with it.
#[test]
fn a_follower_is_drawn_where_it_is_the_frame_it_moves() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.set_game_mode(GameMode::Playing).unwrap();
    let bevy = world.bevy_world_mut();
    let spline = bevy.spawn(corners(&[[0.0, 0.0, 0.0], [4.0, 0.0, 0.0], [4.0, 4.0, 0.0]])).id();
    let cart = bevy
        .spawn(SplineFollower {
            spline: spline.to_bits(),
            speed: 0.0,
            distance: 6.0,
            ..Default::default()
        })
        .id();
    let rider = bevy.spawn((ChildOf(cart), Transform::from_xyz(0.0, 1.0, 0.0))).id();

    world.update_bevy().unwrap();
    let drawn = |world: &AbyssWorld, entity: Entity| {
        world.bevy_world().get::<GlobalTransform>(entity).unwrap().translation()
    };
    assert!(near(drawn(&world, cart), Vec3::new(4.0, 2.0, 0.0)), "{}", drawn(&world, cart));
    assert!(near(drawn(&world, rider), Vec3::new(4.0, 3.0, 0.0)), "{}", drawn(&world, rider));
}
