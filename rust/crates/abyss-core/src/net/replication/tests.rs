use std::time::{Duration, Instant};

use bevy_ecs::component::Component;

use super::super::tests::{Arrived, PROTOCOL, read, served};
use super::*;
use crate::net::Network;

/// A component of the game's, copied: as a C# component is, by its bytes.
#[repr(C)]
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
struct Health(u32);

/// The key `Health` crosses under.
const HEALTH: u64 = 0xBEEF;

/// One side: its network and its world, `Health` copied.
struct Side {
    network: Network,
    world: World,
    /// What its frames read, gathered.
    arrived: Vec<Arrived>,
}

impl Side {
    fn new(network: Network) -> Self {
        let mut world = World::new();
        let health = world.register_component::<Health>();
        let mut side = Self { network, world, arrived: Vec::new() };
        side.network.replicate(&side.world, health, HEALTH);
        side
    }

    /// One frame: what arrived read and copied into the world, then what changed sent.
    fn frame(&mut self) {
        self.network.receive().unwrap();
        self.network.replicate_in(&mut self.world);
        self.arrived.extend(read(&self.network.received));
        self.network.replicate_out(&mut self.world);
        self.network.send(&[]).unwrap();
    }
}

/// Frames of each side until `done` says so; five seconds at most.
fn frames(sides: &mut [&mut Side], mut done: impl FnMut(&[&mut Side]) -> bool) {
    let started = Instant::now();
    loop {
        for side in sides.iter_mut() {
            side.frame();
        }
        if done(sides) {
            return;
        }
        assert!(started.elapsed() < Duration::from_secs(5), "never came");
        std::thread::sleep(Duration::from_millis(2));
    }
}

fn spawned_on(side: &Side) -> Vec<(u64, [u64; 2], [f32; 3])> {
    side.arrived
        .iter()
        .filter_map(|arrived| match arrived {
            Arrived::Spawn(id, prefab, position, _) => Some((*id, *prefab, *position)),
            _ => None,
        })
        .collect()
}

/// A server and a player joined to it.
fn joined() -> (Side, Side) {
    let (network, address) = served(false);
    let mut server = Side::new(network);
    let mut network = Network::default();
    network.join(&address, PROTOCOL, 21).unwrap();
    let mut player = Side::new(network);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].arrived.iter().any(|arrived| matches!(arrived, Arrived::Connected(_)))
    });
    (server, player)
}

/// What the C# does for a spawn: the prefab's instance, built with its top's `Networked`.
fn build(player: &mut Side, id: u64) -> Entity {
    let entity = player.world.spawn((Networked::default(), Transform::default())).id();
    player.network.bind(&mut player.world, id, entity);
    entity
}

/// An instance of a networked prefab the server builds is told a player to build, where the server
/// has it; once built, it has everything the server copies, and keeps up with what the server
/// changes, gives, takes away and despawns.
#[test]
fn a_networked_instance_is_copied_and_follows_the_server() {
    let (mut server, mut player) = joined();
    let made = server
        .world
        .spawn((
            Networked::default(),
            NetPrefab([5, 6]),
            Transform::from_xyz(1.0, 2.0, 3.0),
            Health(10),
        ))
        .id();

    frames(&mut [&mut server, &mut player], |sides| !spawned_on(sides[1]).is_empty());
    let id = server.world.get::<Networked>(made).unwrap().id;
    assert_ne!(id, 0);
    assert_eq!(spawned_on(&player), [(id, [5, 6], [1.0, 2.0, 3.0])]);

    let copy = build(&mut player, id);
    assert_eq!(player.world.get::<Health>(copy), Some(&Health(10)));
    assert_eq!(player.world.get::<Transform>(copy).unwrap().translation, Vec3::new(1.0, 2.0, 3.0));
    assert_eq!(player.world.get::<Networked>(copy), Some(&Networked { id, owner: 0 }));

    let me = player.network.player();
    server.world.get_mut::<Health>(made).unwrap().0 = 7;
    server.world.get_mut::<Transform>(made).unwrap().translation.x = 9.0;
    server.network.own(made, me);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Health>(copy) == Some(&Health(7))
            && sides[1].world.get::<Networked>(copy).unwrap().owner == me
    });
    assert_eq!(player.world.get::<Transform>(copy).unwrap().translation.x, 9.0);

    server.world.entity_mut(made).remove::<Health>();
    frames(&mut [&mut server, &mut player], |sides| sides[1].world.get::<Health>(copy).is_none());

    server.world.despawn(made);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].arrived.contains(&Arrived::Despawn(copy.to_bits()))
    });
}

/// A player that joins late is sent every entity the server copies, and an entity of no prefab or
/// not networked is never sent.
#[test]
fn a_player_that_joins_late_is_sent_everything() {
    let (network, address) = served(false);
    let mut server = Side::new(network);
    server.world.spawn((Networked::default(), NetPrefab([1, 1]), Transform::default()));
    server.world.spawn((Networked::default(), NetPrefab([2, 2]), Transform::default(), Health(3)));
    server.world.spawn((Networked::default(), Transform::default()));
    server.world.spawn((NetPrefab([3, 3]), Transform::default()));
    for _ in 0..3 {
        server.frame();
    }

    let mut network = Network::default();
    network.join(&address, PROTOCOL, 22).unwrap();
    let mut player = Side::new(network);
    frames(&mut [&mut server, &mut player], |sides| spawned_on(sides[1]).len() >= 2);
    let mut prefabs: Vec<[u64; 2]> = spawned_on(&player).iter().map(|spawned| spawned.1).collect();
    prefabs.sort_unstable();
    assert_eq!(prefabs, [[1, 1], [2, 2]]);
}

/// An instance still loading when the C# answers is written once it is built, with what changed
/// in between.
#[test]
fn an_instance_built_late_is_written_once_built() {
    let (mut server, mut player) = joined();
    let made = server.world.spawn((Networked::default(), NetPrefab([4, 4]), Health(1))).id();
    frames(&mut [&mut server, &mut player], |sides| !spawned_on(sides[1]).is_empty());
    let id = spawned_on(&player)[0].0;

    // Only reserved: nothing written yet.
    let copy = player.world.spawn_empty().id();
    player.network.bind(&mut player.world, id, copy);
    server.world.get_mut::<Health>(made).unwrap().0 = 2;
    std::thread::sleep(Duration::from_millis(40));
    for _ in 0..20 {
        server.frame();
        player.frame();
        std::thread::sleep(Duration::from_millis(2));
    }
    assert_eq!(player.world.get::<Health>(copy), None);

    player.world.entity_mut(copy).insert(Networked::default());
    player.frame();
    assert_eq!(player.world.get::<Health>(copy), Some(&Health(2)));
    assert_eq!(player.world.get::<Networked>(copy).unwrap().id, id);
}

/// A value crosses as the other side reads it: a Transform as ten numbers, whatever the layout.
#[test]
fn a_transform_crosses_as_ten_numbers() {
    let transform = Transform {
        translation: Vec3::new(1.0, -2.0, 3.5),
        rotation: Quat::from_rotation_y(0.5),
        scale: Vec3::splat(2.0),
    };
    let bytes = transform_bytes(&transform);
    assert_eq!(bytes.len(), 40);
    assert_eq!(transform_of(&bytes), Some(transform));
    assert_eq!(transform_of(&bytes[1..]), None);
}
