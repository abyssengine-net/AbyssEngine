use std::cell::Cell;
use std::collections::HashMap;
use std::time::Duration;

use bevy_math::Vec3;

use super::super::super::tests::{Arrived, PROTOCOL, frames, read, served, steering};
use super::super::tests::{HEALTH, Health, ONE, Side, give};
use super::*;
use crate::engine::Transform;
use crate::net::Network;
use crate::net::replication::{NetMovement, NetPrefab, placement_of};

/// The prefab thrown, by its identity's halves.
const BALL: [u64; 2] = [0xBA11, 1];

/// The first of a player's spawns of a prefab in the step numbered 5.
const FIRST: Made = Made { step: 5, nth: 0 };

/// What a server's predicted system and the C# do for a spawn ahead of a ball for [`ONE`], `made`
/// as it says: the instance built, marked.
fn served_ball(server: &mut Side, made: Made, movement: NetMovement) -> Entity {
    let replication = &mut server.network.replication;
    replication.spawn_marked(ONE, BALL, made);
    let networked = Networked { movement, ..Networked::default() };
    let at = Transform::from_xyz(1.0, 0.0, 0.0);
    let ball = server.world.spawn((networked, NetPrefab(BALL), at, Health(3))).id();
    replication.spawn_made(ball, true);
    replication.built(&mut server.world, ball);
    ball
}

/// What [`ONE`]'s predicted system and the C# do for its own spawn ahead of a ball, `made` as it
/// says, the first time its step is taken: a stand-in built.
fn stand_in(player: &mut Side, made: Made) -> Entity {
    let replication = &mut player.network.replication;
    replication.session.me = ONE;
    assert_eq!(replication.spawn_ahead(BALL, made), None, "a stand-in to build");
    let networked = Networked { movement: NetMovement::Predicted, ..Networked::default() };
    let at = Transform::from_xyz(1.0, 0.0, 0.0);
    let ball = player.world.spawn((networked, NetPrefab(BALL), at, Health(3))).id();
    replication.spawn_made(ball, false);
    replication.built(&mut player.world, ball);
    ball
}

/// The server compares after its step `step`, at `seconds`, and the player reads what it sends
/// [`ONE`], if anything, building and despawning as told; said read at once.
fn hand_over(
    server: &mut Side,
    player: &mut Side,
    built: &mut HashMap<u64, Entity>,
    seconds: u64,
    step: u64,
) -> bool {
    let replication = &mut server.network.replication;
    let (gathered, told) =
        replication.gather(&mut server.world, Duration::from_secs(seconds), step);
    let snapshot = replication.snapshot(ONE, &gathered);
    player.network.replication.arrived(told.into());
    if snapshot.is_empty() {
        return false;
    }
    let number = abyss_net::bits::BitReader::new(&snapshot).varint().unwrap();
    replication.read_by(ONE, number);
    give(player, built, &snapshot, seconds);
    true
}

/// A server spawns an instance ahead as it is told to, its spawner's at once, marked with which of
/// that player's spawns of the prefab in the step it was: counted for each player and prefab, from
/// the first again in each step. A prefab of no identity, or an instance for nobody, is no spawn
/// ahead; nor is any in a game of one.
#[test]
fn a_server_marks_which_of_a_player_s_spawns_an_instance_was() {
    let (mut server, _) = served(false);
    let mut world = World::new();
    let spawn = |server: &mut Network, world: &mut World, prefab: [u64; 2], owner: u64| {
        assert_eq!(server.spawn(prefab, owner), Spawn::Make);
        let entity = world.spawn((Networked::default(), NetPrefab(prefab))).id();
        server.spawn_made(entity);
        server.instance_built(world, entity);
        let owned = world.get::<Networked>(entity).unwrap().owner;
        (owned, world.get::<NetAhead>(entity).map(|ahead| ahead.made))
    };
    let other = [7, 7];
    server.step_begin(&mut world, 40);
    let at = |nth| Some(Made { step: 40, nth });
    assert_eq!(spawn(&mut server, &mut world, BALL, ONE), (ONE, at(0)));
    assert_eq!(spawn(&mut server, &mut world, BALL, ONE), (ONE, at(1)));
    assert_eq!(spawn(&mut server, &mut world, other, ONE), (ONE, at(0)));
    assert_eq!(spawn(&mut server, &mut world, BALL, 9), (9, at(0)));
    assert_eq!(spawn(&mut server, &mut world, [0, 0], ONE), (0, None));
    assert_eq!(spawn(&mut server, &mut world, BALL, 0), (0, None));
    server.step_begin(&mut world, 41);
    let next = Some(Made { step: 41, nth: 0 });
    assert_eq!(spawn(&mut server, &mut world, BALL, ONE), (ONE, next));

    let mut alone = Network::default();
    assert_eq!(spawn(&mut alone, &mut world, BALL, ONE), (0, None));
}

/// A player's own spawn ahead is built at once, a stand-in it predicts under a number of its own;
/// the server's copy, come with the same mark, is that stand-in: the same entity, never built
/// again, now kept by the server's number, its values the server's to check it against.
#[test]
fn a_stand_in_becomes_the_server_s_copy() {
    let mut server = Side::new(Network::default());
    let mut player = Side::new(Network::default());
    let mut built = HashMap::new();
    server.network.replication.audience(&[ONE]);

    let ball = served_ball(&mut server, FIRST, NetMovement::Predicted);
    let marked = NetAhead { owner: ONE, made: FIRST };
    assert_eq!(server.world.get::<NetAhead>(ball), Some(&marked));
    assert_eq!(server.world.get::<Networked>(ball).unwrap().owner, ONE);

    let mine = stand_in(&mut player, FIRST);
    assert!(player.world.get::<Predicting>(mine).is_some());
    assert_eq!(player.world.get::<Networked>(mine).unwrap().owner, ONE);
    let replication = &player.network.replication;
    assert_eq!(replication.predicted(&player.world), [(STAND_IN, mine)]);

    // Moved the same on both before the server's copy came.
    for (world, entity) in [(&mut server.world, ball), (&mut player.world, mine)] {
        world.get_mut::<Transform>(entity).unwrap().translation.x = 2.0;
    }
    assert!(hand_over(&mut server, &mut player, &mut built, 1, FIRST.step));
    let id = server.world.get::<Networked>(ball).unwrap().id;
    assert!(built.is_empty(), "built again: {built:?}");
    let replication = &mut player.network.replication;
    assert_eq!(replication.entity_of(id), Some(mine));
    assert_eq!(replication.take_adopted(), [(STAND_IN, id)]);
    assert_eq!(replication.predicted(&player.world), [(id, mine)]);
    let networked = Networked { id, owner: ONE, movement: NetMovement::Predicted };
    assert_eq!(player.world.get::<Networked>(mine), Some(&networked));
    let heard = replication.heard_of(id).unwrap();
    assert_eq!(placement_of(heard).unwrap().translation.x, 2.0);

    // A copy as any other from then on.
    server.world.get_mut::<Health>(ball).unwrap().0 = 1;
    assert!(hand_over(&mut server, &mut player, &mut built, 2, FIRST.step + 1));
    let one = (HEALTH, 1u32.to_le_bytes().to_vec());
    assert!(player.network.replication.heard_of(id).unwrap().contains(&one));
    assert!(player.world.get_entity(mine).is_ok());
    assert!(built.is_empty());
}

/// A server's state of a stand-in's step that comes without its copy says the server never made
/// it, and the stand-in goes; one of an earlier step says nothing yet.
#[test]
fn a_stand_in_the_server_never_made_goes() {
    let mut server = Side::new(Network::default());
    let mut player = Side::new(Network::default());
    let mut built = HashMap::new();
    server.network.replication.audience(&[ONE]);
    let crate_ = (Networked::default(), NetPrefab([2, 0]), Transform::default(), Health(0));
    let other = server.world.spawn(crate_).id();
    let mine = stand_in(&mut player, FIRST);

    assert!(hand_over(&mut server, &mut player, &mut built, 1, FIRST.step - 1));
    assert!(player.world.get_entity(mine).is_ok(), "gone before its step came");
    assert_eq!(player.network.replication.predicted(&player.world), [(STAND_IN, mine)]);

    server.world.get_mut::<Health>(other).unwrap().0 = 1;
    assert!(hand_over(&mut server, &mut player, &mut built, 2, FIRST.step));
    assert!(player.world.get_entity(mine).is_err());
    assert!(player.network.replication.predicted(&player.world).is_empty());
}

/// An instance spawned ahead is sent with its mark only while it is its spawner's: given to another
/// first, it is no stand-in of theirs, but a copy built as any other, and the stand-in goes.
#[test]
fn an_instance_given_to_another_is_no_stand_in() {
    let mut server = Side::new(Network::default());
    let mut player = Side::new(Network::default());
    let mut built = HashMap::new();
    server.network.replication.audience(&[ONE]);
    let ball = served_ball(&mut server, FIRST, NetMovement::Predicted);
    server.network.replication.own(ball, 0);
    let mine = stand_in(&mut player, FIRST);

    assert!(hand_over(&mut server, &mut player, &mut built, 1, FIRST.step));
    let id = server.world.get::<Networked>(ball).unwrap().id;
    let copy = built[&id];
    assert_ne!(copy, mine);
    assert!(player.world.get_entity(mine).is_err());
    assert_eq!(player.world.get::<Networked>(copy).unwrap().owner, 0);
}

/// Where more waits than a snapshot holds, an instance a player spawned ahead goes in the first,
/// though its movement is not predicted and it waited no longer than the rest: a snapshot of its
/// step without it would take the stand-in for one never made.
#[test]
fn an_instance_spawned_ahead_goes_before_what_waits() {
    let mut server = Side::new(Network::default());
    server.network.replication.audience(&[ONE]);
    for at in 0..1500 {
        let entity = (
            Networked::default(),
            NetPrefab([1, 0]),
            Transform::from_xyz(at as f32, 0.0, 0.0),
            Health(at),
        );
        server.world.spawn(entity);
    }
    let ball = served_ball(&mut server, FIRST, NetMovement::Server);

    let replication = &mut server.network.replication;
    let now = Duration::from_secs(1);
    let (gathered, _) = replication.gather(&mut server.world, now, FIRST.step);
    let snapshot = replication.snapshot(ONE, &gathered);
    let number = abyss_net::bits::BitReader::new(&snapshot).varint().unwrap();
    replication.read_by(ONE, number);
    let known = &replication.session.views[&ONE].known;
    assert!(known.len() < 1500, "all of it in one snapshot");
    let id = server.world.get::<Networked>(ball).unwrap().id;
    assert!(known.contains_key(&id), "the ball waits");
}

/// A correction puts back each stand-in spawned in the steps it runs again as it was built, out of
/// the predicted systems' sight, until the replay's spawn of it - which finds it rather than
/// building another - and the step's end; one the replay does not spawn again goes as it ends.
/// One spawned before the steps run again is left as it is.
#[test]
fn a_replay_spawns_a_stand_in_again_in_place() {
    let mut player = Side::new(Network::default());
    let second = Made { nth: 1, ..FIRST };
    let later = Made { step: FIRST.step + 2, nth: 0 };
    let [first_ball, second_ball, later_ball] =
        [FIRST, second, later].map(|made| stand_in(&mut player, made));
    for ball in [first_ball, second_ball, later_ball] {
        let mut moved = player.world.get_mut::<Transform>(ball).unwrap();
        moved.translation.x = 3.0;
    }
    let replication = &mut player.network.replication;
    let x = |world: &World, ball| world.get::<Transform>(ball).unwrap().translation.x;

    replication.park(&mut player.world, FIRST.step + 1);
    assert_eq!(replication.predicted(&player.world).len(), 2, "from a later step");
    assert_eq!(x(&player.world, later_ball), 1.0);
    replication.unpark(&mut player.world);
    assert_eq!(replication.unspawned(), [later_ball]);

    replication.park(&mut player.world, FIRST.step);
    assert!(replication.predicted(&player.world).is_empty());
    assert_eq!([first_ball, second_ball].map(|ball| x(&player.world, ball)), [1.0, 1.0]);
    assert_eq!(replication.spawn_ahead(BALL, FIRST), Some(first_ball));
    replication.unpark(&mut player.world);
    assert_eq!(replication.predicted(&player.world), [(STAND_IN, first_ball)]);
    assert_eq!(replication.unspawned(), [second_ball]);
    assert_eq!(replication.predicted(&player.world), [(STAND_IN, first_ball)]);
}

/// A copy of the game in [`a_ball_thrown_ahead_is_the_server_s_copy_through_corrections`].
struct Game {
    network: Network,
    world: World,
}

/// One fixed step of `game`, its `step`, as the C# takes it: what arrived read, the copies told
/// built or despawned, the steps a correction runs again taken again, the step's inputs, and what
/// changed sent. `systems` is the game's predicted systems, given the step's number and whether it
/// runs again.
fn take_step(
    game: &mut Game,
    step: u64,
    systems: &mut impl FnMut(&mut Network, &mut World, u64, bool),
    arrived: &mut Vec<Arrived>,
) {
    let Game { network, world } = game;
    network.receive().unwrap();
    network.replicate_in(world);
    for told in read(&network.received) {
        match told {
            Arrived::Spawn(id, ..) => {
                let copy = world.spawn((Networked::default(), Transform::default())).id();
                network.bind(world, id, copy);
            }
            Arrived::Despawn(bits) => {
                world.despawn(Entity::from_bits(bits));
            }
            _ => {}
        }
        arrived.push(told);
    }

    let (first, count) = network.step_begin(world, step);
    if count > 0 {
        for again in first..first + count {
            network.replay_inputs(world, again);
            systems(network, world, again, true);
            network.step_taken(world, again);
        }
        for bits in network.replay_end(world).to_vec() {
            world.despawn(Entity::from_bits(bits));
        }
    }
    network.commit_inputs(world, step, &[]).unwrap();
    systems(network, world, step, false);
    network.step_taken(world, step);
    network.replicate_out(world);
    network.send(&[]).unwrap();
}

/// A ball a player throws is in its game from the step it threw it, and is the server's copy once
/// that comes: never built twice, through the corrections of a runner the server moves faster than
/// the player predicts, each running the throw again. One the server never threw goes; another
/// player's throw builds nothing.
#[test]
fn a_ball_thrown_ahead_is_the_server_s_copy_through_corrections() {
    let (mut server, address) = served(false);
    let mut player = Network::default();
    player.join(&address, PROTOCOL, None, &[41; 32]).unwrap();
    frames(&mut [&mut server, &mut player], |seen| {
        seen[1].iter().any(|arrived| matches!(arrived, Arrived::Connected(_)))
    });
    let me = player.player();
    // A shared clock comes with inputs.
    let (world, _) = steering(&mut server);
    let mut server = Game { network: server, world };
    let (world, _) = steering(&mut player);
    let mut player = Game { network: player, world };
    let runner = (
        Networked { owner: me, movement: NetMovement::Predicted, ..Networked::default() },
        NetPrefab([2, 0]),
        Transform::default(),
    );
    let runs = server.world.spawn(runner).id();
    let (mut playing, mut serving) = (Vec::new(), Vec::new());

    // The server throws at its step `thrown`; the player at the step of the same number, and again
    // at `unthrown`'s, which the server never does.
    let thrown: Cell<Option<u64>> = Cell::new(None);
    let unthrown = |thrown: u64| thrown + 40;
    let mut server_balls = Vec::new();
    let mut serve = |network: &mut Network, world: &mut World, step: u64, _: bool| {
        for &ball in &server_balls {
            world.get_mut::<Transform>(ball).unwrap().translation.x += 1.0;
        }
        world.get_mut::<Transform>(runs).unwrap().translation.x += 2.0;
        if thrown.get() == Some(step) {
            assert_eq!(network.spawn(BALL, me), Spawn::Make);
            let networked = Networked { movement: NetMovement::Predicted, ..Default::default() };
            let ball = world.spawn((networked, NetPrefab(BALL), Transform::default())).id();
            network.spawn_made(ball);
            network.instance_built(world, ball);
            server_balls.push(ball);
        }
    };
    let (mut made, mut again) = (Vec::new(), 0);
    let mut play = |network: &mut Network, world: &mut World, step: u64, replaying: bool| {
        // The runner and the balls, as the server moves a ball.
        let predicted: Vec<Entity> =
            network.replication.predicted(world).into_iter().map(|(_, entity)| entity).collect();
        for entity in predicted {
            world.get_mut::<Transform>(entity).unwrap().translation.x += 1.0;
        }
        let Some(shared) = network.prediction.shared_of(step) else {
            return;
        };
        let throws = thrown.get().unwrap_or(shared + 10);
        thrown.set(Some(throws));
        if shared != throws && shared != unthrown(throws) {
            return;
        }
        assert_eq!(network.spawn(BALL, me + 1), Spawn::Nothing, "another player's");
        match network.spawn(BALL, me) {
            Spawn::Make => {
                assert!(!replaying, "built again in a replay");
                let networked =
                    Networked { movement: NetMovement::Predicted, ..Default::default() };
                let ball = world.spawn((networked, NetPrefab(BALL), Transform::default())).id();
                network.spawn_made(ball);
                network.instance_built(world, ball);
                made.push(ball);
            }
            Spawn::Again(ball) => {
                assert!(replaying);
                world.get_mut::<Transform>(ball).unwrap().translation = Vec3::ZERO;
                again += 1;
            }
            Spawn::Nothing => panic!("its own throw built nothing"),
        }
    };

    let mut step = 1;
    loop {
        take_step(&mut server, step, &mut serve, &mut serving);
        take_step(&mut player, step, &mut play, &mut playing);
        let done = thrown.get().is_some_and(|thrown| {
            let shared = player.network.prediction.shared_of(step).unwrap_or(0);
            shared > unthrown(thrown) + 20
        });
        if done {
            break;
        }
        step += 1;
        assert!(step < 600, "never thrown");
        std::thread::sleep(Duration::from_millis(16));
    }

    assert_eq!(made.len(), 2, "one stand-in a throw");
    assert!(again > 0, "no correction ran a throw again");
    let [ball] = server_balls[..] else { panic!("the server threw {server_balls:?}") };
    let id = server.world.get::<Networked>(ball).unwrap().id;
    let caught = player.network.replication.entity_of(id);
    assert_eq!(caught, Some(made[0]), "the stand-in is the server's copy");
    assert_eq!(player.world.get::<Networked>(made[0]).unwrap().id, id);
    let built_again =
        playing.iter().any(|arrived| matches!(arrived, Arrived::Spawn(of, ..) if *of == id));
    assert!(!built_again, "the server's copy built");
    assert!(player.world.get_entity(made[1]).is_err(), "never thrown, yet kept");
}
