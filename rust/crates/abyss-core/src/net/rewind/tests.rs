use std::collections::VecDeque;

use bevy_ecs::hierarchy::ChildOf;
use bevy_math::{Quat, Vec3};

use super::*;
use crate::net::replication::NetMovement;

/// Seconds of a step, as a game of 60 a second has.
const STEP: f64 = 1.0 / 60.0;

fn networked(id: u64, owner: u64, movement: NetMovement) -> Networked {
    Networked { id, owner, movement }
}

fn at_x(x: f32) -> Transform {
    Transform::from_xyz(x, 0.0, 0.0)
}

/// What an answer says: each entity, where it is and how it is turned, in the order given.
fn answers(answer: &[u8]) -> Vec<(Entity, Vec3, Quat)> {
    assert_eq!(answer.len() % SEEN_BYTES, 0);
    answer
        .as_chunks::<SEEN_BYTES>()
        .0
        .iter()
        .map(|seen| {
            let number = |at: usize| f32::from_le_bytes(seen[at..at + 4].try_into().unwrap());
            let entity = Entity::from_bits(u64::from_le_bytes(seen[..8].try_into().unwrap()));
            assert_eq!(seen[36..], [0; 4], "nothing after the turn");
            (
                entity,
                Vec3::new(number(8), number(12), number(16)),
                Quat::from_xyzw(number(20), number(24), number(28), number(32)),
            )
        })
        .collect()
}

/// A server's world with a runner moving a meter along X each step, X its step's number, kept
/// after steps 1 to `last` by `rewind`.
fn running(rewind: &mut Rewind, last: u64) -> (World, Entity) {
    let mut world = World::new();
    let runner = world.spawn((networked(1, 0, NetMovement::Server), at_x(0.0))).id();
    for step in 1..=last {
        world.get_mut::<Transform>(runner).unwrap().translation.x = step as f32;
        rewind.keep(&mut world, step, STEP, |_| None);
    }
    (world, runner)
}

/// A player whose screen showed step 7 and half of step 8 as it set step 11's inputs saw the runner
/// half way between where steps 7 and 8 left it.
#[test]
fn a_player_saw_an_entity_where_it_was_at_its_moment() {
    let mut rewind = Rewind::default();
    let (world, runner) = running(&mut rewind, 10);
    let seen = answers(rewind.seen_by(&world, 2, 11, Some(3.5), STEP));
    assert_eq!(seen, vec![(runner, Vec3::new(7.5, 0.0, 0.0), Quat::IDENTITY)]);
    assert_eq!(rewind.answer(), rewind.answer(), "kept until the next call");
    let seen = answers(rewind.seen_by(&world, 2, 11, Some(4.0), STEP));
    assert_eq!(seen, vec![(runner, Vec3::new(7.0, 0.0, 0.0), Quat::IDENTITY)], "on a step");
}

/// A player whose screen showed what is now - the world the step before left - or nothing of the
/// server, is answered nothing.
#[test]
fn a_player_that_saw_now_is_answered_nothing() {
    let mut rewind = Rewind::default();
    let (world, _) = running(&mut rewind, 10);
    assert!(rewind.seen_by(&world, 2, 11, None, STEP).is_empty(), "no moment said");
    assert!(rewind.seen_by(&world, 2, 11, Some(f64::NAN), STEP).is_empty());
    assert!(rewind.seen_by(&world, 2, 11, Some(1.0), STEP).is_empty(), "step 10, now");
    assert!(rewind.seen_by(&world, 2, 11, Some(0.25), STEP).is_empty(), "ahead of now is now");
    assert!(rewind.seen_by(&world, 2, 11, Some(3.0), 0.0).is_empty(), "steps of no length");
}

/// A server checks no further back than its limit, and keeps no more of an entity than that.
#[test]
fn no_further_back_than_the_limit() {
    let mut rewind = Rewind::default();
    assert_eq!(rewind.limit(), LIMIT);
    rewind.set_limit(0.05);
    let (world, runner) = running(&mut rewind, 100);
    let seen = answers(rewind.seen_by(&world, 2, 101, Some(30.0), STEP));
    assert_eq!(seen, vec![(runner, Vec3::new(97.0, 0.0, 0.0), Quat::IDENTITY)], "3 steps back");
    assert!(rewind.kept[&runner].len() <= 5, "{:?}", rewind.kept[&runner]);

    let mut rewind = Rewind::default();
    let (_, runner) = running(&mut rewind, 200);
    assert!(rewind.kept[&runner].len() <= 38, "0.6 s of 60 a second, and the one before");

    rewind.set_limit(100.0);
    assert_eq!(rewind.limit(), MOST_LIMIT);
    rewind.set_limit(-1.0);
    assert_eq!(rewind.limit(), 0.0);
    rewind.set_limit(f64::NAN);
    assert_eq!(rewind.limit(), LIMIT);
}

/// With no limit nothing is kept, as no answer reaches back past now, and what was kept goes.
#[test]
fn nothing_is_kept_with_no_limit() {
    let mut rewind = Rewind::default();
    let (mut world, _) = running(&mut rewind, 10);
    assert!(rewind.keeps_any());
    rewind.set_limit(0.0);
    assert!(!rewind.keeps_any(), "let go of");
    rewind.keep(&mut world, 11, STEP, |_| None);
    assert!(!rewind.keeps_any(), "kept nothing");
    assert!(rewind.seen_by(&world, 2, 12, Some(5.0), STEP).is_empty());

    let mut rewind = Rewind::default();
    rewind.set_limit(0.0);
    running(&mut rewind, 10);
    assert!(!rewind.keeps_any());
}

/// What a player predicts or moves itself, its screen shows where it is, so it is never answered
/// to that player; it is to the others, as is what it owns that the server moves.
#[test]
fn a_player_s_own_entities_are_where_they_are() {
    let mut rewind = Rewind::default();
    let mut world = World::new();
    let predicted = world.spawn((networked(1, 2, NetMovement::Predicted), at_x(0.0))).id();
    let moved = world.spawn((networked(2, 2, NetMovement::Owner), at_x(0.0))).id();
    let served = world.spawn((networked(3, 2, NetMovement::Server), at_x(0.0))).id();
    for step in 1..=10 {
        for entity in [predicted, moved, served] {
            world.get_mut::<Transform>(entity).unwrap().translation.x = step as f32;
        }
        rewind.keep(&mut world, step, STEP, |_| None);
    }
    let seen: Vec<Entity> =
        answers(rewind.seen_by(&world, 2, 11, Some(3.0), STEP)).iter().map(|s| s.0).collect();
    assert_eq!(seen, vec![served], "its own the server moves only");
    let mut seen: Vec<Entity> =
        answers(rewind.seen_by(&world, 3, 11, Some(3.0), STEP)).iter().map(|s| s.0).collect();
    seen.sort();
    let mut all = vec![predicted, moved, served];
    all.sort();
    assert_eq!(seen, all, "another player saw them all behind");
}

/// What did not move since the moment is not answered.
#[test]
fn what_did_not_move_is_not_answered() {
    let mut rewind = Rewind::default();
    let mut world = World::new();
    let still = world.spawn((networked(1, 0, NetMovement::Server), at_x(5.0))).id();
    let stopped = world.spawn((networked(2, 0, NetMovement::Server), at_x(0.0))).id();
    for step in 1..=10 {
        world.get_mut::<Transform>(stopped).unwrap().translation.x = (step as f32).min(4.0);
        rewind.keep(&mut world, step, STEP, |_| None);
    }
    assert!(rewind.seen_by(&world, 2, 11, Some(5.0), STEP).is_empty(), "both still since 6");
    let seen = answers(rewind.seen_by(&world, 2, 11, Some(8.0), STEP));
    assert_eq!(seen, vec![(stopped, Vec3::new(3.0, 0.0, 0.0), Quat::IDENTITY)]);
    assert!(rewind.kept[&still].len() == 1, "kept once");
}

/// What is under an entity answered goes with it, where it is under it now; one networked has its
/// own answer, once.
#[test]
fn what_is_under_it_goes_with_it() {
    let mut rewind = Rewind::default();
    let mut world = World::new();
    let runner = world.spawn((networked(1, 0, NetMovement::Server), at_x(0.0))).id();
    let head = world.spawn((ChildOf(runner), Transform::from_xyz(0.0, 1.0, 0.0))).id();
    let hat = world.spawn((ChildOf(head), Transform::from_xyz(0.0, 0.5, 0.0))).id();
    let flag = world.spawn((ChildOf(runner), networked(2, 0, NetMovement::Server), at_x(1.0))).id();
    for step in 1..=10 {
        world.get_mut::<Transform>(runner).unwrap().translation.x = step as f32;
        rewind.keep(&mut world, step, STEP, |_| None);
    }
    world.get_mut::<Transform>(head).unwrap().translation.y = 2.0;
    let mut seen = answers(rewind.seen_by(&world, 3, 11, Some(4.0), STEP));
    seen.sort_by_key(|seen| seen.0);
    let mut expected = vec![
        (runner, Vec3::new(7.0, 0.0, 0.0), Quat::IDENTITY),
        (head, Vec3::new(7.0, 2.0, 0.0), Quat::IDENTITY),
        (hat, Vec3::new(7.0, 2.5, 0.0), Quat::IDENTITY),
        (flag, Vec3::new(8.0, 0.0, 0.0), Quat::IDENTITY),
    ];
    expected.sort_by_key(|seen| seen.0);
    assert_eq!(seen, expected, "the head where it is under the runner now");
}

/// An entity turning is seen turned as far as its moment says, and one under it carried round.
#[test]
fn an_entity_turning_is_seen_turned_between_steps() {
    let mut rewind = Rewind::default();
    let mut world = World::new();
    let turning = world.spawn((networked(1, 0, NetMovement::Server), at_x(0.0))).id();
    let arm = world.spawn((ChildOf(turning), at_x(1.0))).id();
    for step in 1..=10u64 {
        let turn = Quat::from_rotation_y(step as f32 * 0.1);
        world.get_mut::<Transform>(turning).unwrap().rotation = turn;
        rewind.keep(&mut world, step, STEP, |_| None);
    }
    let seen = answers(rewind.seen_by(&world, 2, 11, Some(4.5), STEP));
    let turned = seen.iter().find(|seen| seen.0 == turning).unwrap().2;
    assert!(turned.angle_between(Quat::from_rotation_y(0.65)) < 1e-5, "{turned}");
    let reach = seen.iter().find(|seen| seen.0 == arm).unwrap().1;
    assert!(reach.distance(Quat::from_rotation_y(0.65) * Vec3::X) < 1e-5, "{reach}");
}

/// An entity newer than the moment is where it was first kept, as a player shows a copy where its
/// first snapshot put it; one gone is forgotten.
#[test]
fn an_entity_newer_than_the_moment_is_where_it_was_first_kept() {
    let mut rewind = Rewind::default();
    let (mut world, runner) = running(&mut rewind, 8);
    let newcomer = world.spawn((networked(2, 0, NetMovement::Server), at_x(100.0))).id();
    for step in 9..=10 {
        world.get_mut::<Transform>(runner).unwrap().translation.x = step as f32;
        world.get_mut::<Transform>(newcomer).unwrap().translation.x = 91.0 + step as f32;
        rewind.keep(&mut world, step, STEP, |_| None);
    }
    let seen = answers(rewind.seen_by(&world, 2, 11, Some(4.0), STEP));
    assert!(seen.contains(&(newcomer, Vec3::new(100.0, 0.0, 0.0), Quat::IDENTITY)), "{seen:?}");

    world.despawn(newcomer);
    rewind.keep(&mut world, 11, STEP, |_| None);
    assert!(!rewind.kept.contains_key(&newcomer));
    rewind.end();
    assert!(rewind.kept.is_empty() && rewind.answer().is_empty());
}

/// An entity a player moves is kept where the server copies it, the newest its owner sent, not
/// where the server shows it.
#[test]
fn an_entity_a_player_moves_is_kept_where_the_server_copies_it() {
    let mut rewind = Rewind::default();
    let mut world = World::new();
    let moved = world.spawn((networked(4, 2, NetMovement::Owner), at_x(0.0))).id();
    for step in 1..=10 {
        world.get_mut::<Transform>(moved).unwrap().translation.x = step as f32;
        let sent = at_x(step as f32 + 50.0);
        rewind.keep(&mut world, step, STEP, |id| (id == 4).then_some(sent));
    }
    let seen = answers(rewind.seen_by(&world, 3, 11, Some(4.0), STEP));
    assert_eq!(seen, vec![(moved, Vec3::new(57.0, 0.0, 0.0), Quat::IDENTITY)]);
}

/// A player's copies show the moment between the two snapshots the server's time they are shown at
/// falls between; before the first, the first's, and after the newest, the newest's.
#[test]
fn a_player_reads_the_moment_off_its_snapshots() {
    let mut moments = Moments::default();
    assert_eq!(moments.at(1.0), None, "no snapshot yet");
    moments.read(1.0, 10);
    moments.read(1.1, 16);
    moments.read(1.05, 99);
    moments.read(1.2, 22);
    let at = |shown: f64| moments.at(shown).unwrap();
    assert_eq!(at(0.5), 10.0);
    assert!((at(1.05) - 13.0).abs() < 1e-9, "{}", at(1.05));
    assert!((at(1.15) - 19.0).abs() < 1e-9, "{}", at(1.15));
    assert_eq!(at(1.1), 16.0);
    assert_eq!(at(5.0), 22.0, "an older snapshot read late was passed over");

    let mut many = Moments::default();
    for snapshot in 0..1000u64 {
        many.read(snapshot as f64, snapshot);
    }
    assert_eq!(many.0.len(), MOMENTS);
    assert_eq!(moment_at(&VecDeque::new(), 1.0), None);
}
