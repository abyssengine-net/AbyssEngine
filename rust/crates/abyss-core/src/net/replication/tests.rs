use std::time::{Duration, Instant};

use bevy_ecs::component::Component;

use super::super::tests::{Arrived, PROTOCOL, read, served};
use super::*;
use crate::net::Network;
use abyss_net::Conditions;

/// A component of the game's, copied: as a C# component is, by its bytes.
#[repr(C)]
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub(super) struct Health(pub(super) u32);

/// The key `Health` crosses under.
pub(super) const HEALTH: u64 = 0xBEEF;

/// One side: its network and its world, `Health` copied.
pub(super) struct Side {
    pub(super) network: Network,
    pub(super) world: World,
    /// What its frames read, gathered.
    arrived: Vec<Arrived>,
}

impl Side {
    pub(super) fn new(network: Network) -> Self {
        let mut world = World::new();
        let health = world.register_component::<Health>();
        let mut side = Self { network, world, arrived: Vec::new() };
        side.network.replicate(&side.world, health, HEALTH, Vec::new(), false);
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
    network.join(&address, PROTOCOL, None, &[21; 32]).unwrap();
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
    assert_eq!(
        player.world.get::<Networked>(copy),
        Some(&Networked { id, owner: 0, movement: NetMovement::Server })
    );

    let me = player.network.player();
    server.world.get_mut::<Health>(made).unwrap().0 = 7;
    server.world.get_mut::<Transform>(made).unwrap().translation.x = 9.0;
    server.network.own(made, me);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Health>(copy) == Some(&Health(7))
            && sides[1].world.get::<Networked>(copy).unwrap().owner == me
            && sides[1].world.get::<Transform>(copy).unwrap().translation.x == 9.0
    });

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
    network.join(&address, PROTOCOL, None, &[22; 32]).unwrap();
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

/// A copy is shown a little behind the server, moving between the Transforms that arrive: a jump
/// on the server is a glide on the player, ending where the server is.
#[test]
fn a_copy_glides_between_what_arrives() {
    let (mut server, mut player) = joined();
    let made =
        server.world.spawn((Networked::default(), NetPrefab([7, 7]), Transform::default())).id();
    frames(&mut [&mut server, &mut player], |sides| !spawned_on(sides[1]).is_empty());
    let id = spawned_on(&player)[0].0;
    let copy = build(&mut player, id);

    // Long enough after the first that the two are far apart in time.
    let started = Instant::now();
    while started.elapsed() < Duration::from_millis(200) {
        server.frame();
        player.frame();
        std::thread::sleep(Duration::from_millis(2));
    }
    server.world.get_mut::<Transform>(made).unwrap().translation.x = 10.0;

    let mut seen = Vec::new();
    frames(&mut [&mut server, &mut player], |sides| {
        let x = sides[1].world.get::<Transform>(copy).unwrap().translation.x;
        seen.push(x);
        x == 10.0
    });
    assert!(seen.iter().any(|&x| x > 0.5 && x < 9.5), "it jumped: {seen:?}");
    // Within what a float rounds to: a glide that ends at its last Transform may land a millionth past it.
    assert!(seen.windows(2).all(|pair| pair[1] >= pair[0] - 1e-4), "it went back: {seen:?}");
}

/// Between two Transforms, one is shown at a time between theirs, the first before it and the last
/// after it.
#[test]
fn a_transform_is_shown_between_the_two_its_time_falls_between() {
    let at = |x: f32| Transform::from_xyz(x, 0.0, 0.0);
    let samples: VecDeque<(f64, Transform)> = [(1.0, at(0.0)), (2.0, at(10.0))].into();
    assert_eq!(between(&samples, 1.5).translation.x, 5.0);
    assert_eq!(between(&samples, 0.5).translation.x, 0.0);
    assert_eq!(between(&samples, 3.0).translation.x, 10.0);
    assert_eq!(between(&[(1.0, at(4.0))].into(), 9.0).translation.x, 4.0);
}

/// An entity's id in its scene, as the C# component of that name is: what a placed entity is found
/// by.
#[repr(C)]
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
struct SceneEntityId(u64);

/// A scene of `path` in `side`'s world, with a networked door of `health` placed at id 42 in it,
/// and something else at 43.
fn door_in_scene(side: &mut Side, path: &str, health: u32) -> Entity {
    let scene = side.world.spawn(crate::scene::Scene { path: path.to_owned() }).id();
    side.world.spawn((crate::scene::InScene(scene), SceneEntityId(43), Transform::default()));
    side.world
        .spawn((
            Networked::default(),
            crate::scene::InScene(scene),
            SceneEntityId(42),
            Transform::default(),
            Health(health),
        ))
        .id()
}

/// An entity placed in a scene is the player's own entity of the same scene and id: nothing is
/// built for it, and it follows the server, and goes as the server despawns it.
#[test]
fn an_entity_placed_in_a_scene_is_the_players_own_of_that_place() {
    let (mut server, mut player) = joined();
    let door = door_in_scene(&mut server, "scenes/castle.scene", 3);
    let theirs = door_in_scene(&mut player, "scenes/castle.scene", 1);
    let elsewhere = door_in_scene(&mut player, "scenes/other.scene", 1);

    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Health>(theirs) == Some(&Health(3))
    });
    assert!(spawned_on(&player).is_empty());
    assert_eq!(player.world.get::<Health>(elsewhere), Some(&Health(1)));
    let id = server.world.get::<Networked>(door).unwrap().id;
    assert_eq!(player.world.get::<Networked>(theirs).unwrap().id, id);

    server.world.get_mut::<Health>(door).unwrap().0 = 0;
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Health>(theirs) == Some(&Health(0))
    });

    server.world.despawn(door);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].arrived.contains(&Arrived::Despawn(theirs.to_bits()))
    });
}

/// A scene is named the same in every copy of the game: by its path inside the project's assets,
/// whether a game loaded it by that or an editor by the whole path to its file.
#[test]
fn a_scene_is_named_by_its_path_inside_the_assets() {
    assert_eq!(asset_path("scenes/castle.scene"), "scenes/castle.scene");
    assert_eq!(asset_path(r"C:\Games\Castle\assets\scenes\castle.scene"), "scenes/castle.scene");
    assert_eq!(asset_path("/home/me/castle/assets/scenes/castle.scene"), "scenes/castle.scene");
}

/// What a turret aims at: an entity, as a C# `EntityRef` holds one, and a number beside it.
#[repr(C)]
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
struct Aim {
    target: u64,
    power: u64,
}

/// A field naming an entity crosses as that entity: a player's copy names the player's copy of the
/// target, written as soon as that is built, and nothing where the target is not networked.
#[test]
fn an_entity_named_in_a_copied_value_is_the_players_copy_of_it() {
    let (mut server, mut player) = joined();
    for side in [&mut server, &mut player] {
        let aim = side.world.register_component::<Aim>();
        side.network.replicate(&side.world, aim, 0xA1, vec![0], false);
    }
    let ship =
        server.world.spawn((Networked::default(), NetPrefab([1, 0]), Transform::default())).id();
    let rock = server.world.spawn(Transform::default()).id();
    let turret = server
        .world
        .spawn((
            Networked::default(),
            NetPrefab([2, 0]),
            Transform::default(),
            Aim { target: ship.to_bits(), power: 5 },
        ))
        .id();
    frames(&mut [&mut server, &mut player], |sides| spawned_on(sides[1]).len() == 2);
    let id_of = |entity: Entity| server.world.get::<Networked>(entity).unwrap().id;
    let (ship_id, turret_id) = (id_of(ship), id_of(turret));

    // The turret is built before the ship it aims at: nothing named, until the ship is built.
    let turret_copy = build(&mut player, turret_id);
    assert_eq!(player.world.get::<Aim>(turret_copy), Some(&Aim { target: 0, power: 5 }));
    let ship_copy = build(&mut player, ship_id);
    assert_eq!(
        player.world.get::<Aim>(turret_copy),
        Some(&Aim { target: ship_copy.to_bits(), power: 5 })
    );

    server.world.get_mut::<Aim>(turret).unwrap().target = rock.to_bits();
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Aim>(turret_copy).unwrap().target == 0
    });
}

/// An entity its owner moves follows the owner's copy everywhere: the owner's Transform is the
/// server's, and what the server sends does not move the owner's copy back. An entity a player
/// does not own, or whose owner does not move it, the player cannot move.
#[test]
fn an_owner_moves_its_own() {
    let (mut server, mut player) = joined();
    let me = player.network.player();
    let mine = Networked { id: 0, owner: me, movement: NetMovement::Owner };
    let ours = server.world.spawn((mine, NetPrefab([1, 0]), Transform::default())).id();
    let nobodys = Networked { movement: NetMovement::Owner, ..Networked::default() };
    let theirs = server.world.spawn((nobodys, NetPrefab([2, 0]), Transform::default())).id();
    let held = Networked { owner: me, ..Networked::default() };
    let kept = server.world.spawn((held, NetPrefab([3, 0]), Transform::default())).id();
    frames(&mut [&mut server, &mut player], |sides| spawned_on(sides[1]).len() == 3);
    let copies: Vec<Entity> = [ours, theirs, kept]
        .map(|made| {
            let id = server.world.get::<Networked>(made).unwrap().id;
            build(&mut player, id)
        })
        .to_vec();
    for &copy in &copies {
        player.world.get_mut::<Transform>(copy).unwrap().translation.x = 5.0;
    }

    frames(&mut [&mut server, &mut player], |sides| {
        sides[0].world.get::<Transform>(ours).unwrap().translation.x == 5.0
    });
    let started = Instant::now();
    while started.elapsed() < Duration::from_millis(200) {
        server.frame();
        player.frame();
        std::thread::sleep(Duration::from_millis(2));
    }
    assert_eq!(server.world.get::<Transform>(theirs).unwrap().translation.x, 0.0);
    assert_eq!(server.world.get::<Transform>(kept).unwrap().translation.x, 0.0);
    assert_eq!(player.world.get::<Transform>(copies[0]).unwrap().translation.x, 5.0);

    // Moved on every frame, the owner's copy is where the owner put it after each: what the server
    // sends of it, a little behind, never moves it back.
    let mut x = 5.0;
    for _ in 0..120 {
        x += 0.05;
        player.world.get_mut::<Transform>(copies[0]).unwrap().translation.x = x;
        server.frame();
        player.frame();
        assert_eq!(player.world.get::<Transform>(copies[0]).unwrap().translation.x, x);
        std::thread::sleep(Duration::from_millis(2));
    }
}

/// A copy whose movement is predicted is predicted by its owner alone: the server's values of it are
/// heard, not written, so what the owner's game moved it by stands until it is checked; any other
/// copy follows the server. Given to no one, it is where the server has it at once, though nothing
/// of it changed on the server since.
#[test]
fn only_its_owner_predicts_a_copy_and_the_server_writes_none_of_it() {
    let (mut server, mut player) = joined();
    let me = player.network.player();
    let runner = Networked { id: 0, owner: me, movement: NetMovement::Predicted };
    let ours = server.world.spawn((runner, NetPrefab([1, 0]), Transform::default(), Health(10)));
    let ours = ours.id();
    let nobodys = Networked { movement: NetMovement::Predicted, ..Networked::default() };
    let theirs = server.world.spawn((nobodys, NetPrefab([2, 0]), Transform::default())).id();
    frames(&mut [&mut server, &mut player], |sides| spawned_on(sides[1]).len() == 2);
    let id = server.world.get::<Networked>(ours).unwrap().id;
    let mine = build(&mut player, id);
    let other = build(&mut player, server.world.get::<Networked>(theirs).unwrap().id);
    assert!(player.world.get::<Predicting>(mine).is_some());
    assert!(player.world.get::<Predicting>(other).is_none());
    assert_eq!(player.network.replication.predicted(&player.world), [(id, mine)]);

    for made in [ours, theirs] {
        server.world.get_mut::<Transform>(made).unwrap().translation.x = 3.0;
    }
    server.world.get_mut::<Health>(ours).unwrap().0 = 4;
    let four = (HEALTH, 4u32.to_le_bytes().to_vec());
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Transform>(other).unwrap().translation.x == 3.0
            && sides[1].network.replication.heard_of(id).is_some_and(|heard| heard.contains(&four))
    });
    assert_eq!(player.world.get::<Transform>(mine).unwrap().translation.x, 0.0);
    assert_eq!(player.world.get::<Health>(mine), Some(&Health(10)));

    server.network.own(ours, 0);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Predicting>(mine).is_none()
            && sides[1].world.get::<Transform>(mine).unwrap().translation.x == 3.0
    });
    assert_eq!(player.world.get::<Health>(mine), Some(&Health(4)));
    assert_eq!(player.network.replication.heard_of(id), None);
}

/// A server sends an entity a player predicts as its last fixed step left it, not as the frame drew
/// it since - a body drawn between two steps - which the player's own of that step never is; any
/// other entity as it is.
#[test]
fn a_predicted_entity_is_sent_as_its_step_left_it() {
    let (mut server, mut player) = joined();
    let me = player.network.player();
    let runner = Networked { id: 0, owner: me, movement: NetMovement::Predicted };
    let ours = server.world.spawn((runner, NetPrefab([1, 0]), Transform::default())).id();
    let crate_ = (Networked::default(), NetPrefab([2, 0]), Transform::default());
    let theirs = server.world.spawn(crate_).id();
    frames(&mut [&mut server, &mut player], |sides| spawned_on(sides[1]).len() == 2);
    let id = server.world.get::<Networked>(ours).unwrap().id;
    build(&mut player, id);
    let other = build(&mut player, server.world.get::<Networked>(theirs).unwrap().id);
    let heard = |side: &Side| {
        let heard = side.network.replication.heard_of(id);
        heard.and_then(|values| placement_of(values)).map(|placed| placed.translation.x)
    };

    let place = |server: &mut Side, x: f32| {
        for made in [ours, theirs] {
            server.world.get_mut::<Transform>(made).unwrap().translation.x = x;
        }
    };
    place(&mut server, 1.0);
    server.network.step_begin(&mut server.world, 1);
    server.network.step_taken(&mut server.world, 1);
    place(&mut server, 1.5);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Transform>(other).unwrap().translation.x == 1.5
            && heard(sides[1]) == Some(1.0)
    });
    let mut count = 0;
    frames(&mut [&mut server, &mut player], |sides| {
        assert_eq!(heard(sides[1]), Some(1.0), "as the step left it");
        count += 1;
        count == 30
    });

    server.network.step_begin(&mut server.world, 2);
    server.network.step_taken(&mut server.world, 2);
    frames(&mut [&mut server, &mut player], |sides| heard(sides[1]) == Some(1.5));
}

/// The server shows an entity a player moves a little behind the player, gliding between the
/// Transforms that came: a jump on the owner's copy is a glide on the server, ending where the
/// owner put it.
#[test]
fn a_server_glides_what_an_owner_moves() {
    let (mut server, mut player) = joined();
    let me = player.network.player();
    let glider = Networked { id: 0, owner: me, movement: NetMovement::Owner };
    let made = server.world.spawn((glider, NetPrefab([1, 0]), Transform::default())).id();
    frames(&mut [&mut server, &mut player], |sides| !spawned_on(sides[1]).is_empty());
    let id = server.world.get::<Networked>(made).unwrap().id;
    let copy = build(&mut player, id);

    // Long enough after the first that the two are far apart in time.
    let started = Instant::now();
    while started.elapsed() < Duration::from_millis(200) {
        server.frame();
        player.frame();
        std::thread::sleep(Duration::from_millis(2));
    }
    player.world.get_mut::<Transform>(copy).unwrap().translation.x = 10.0;

    let mut seen = Vec::new();
    frames(&mut [&mut server, &mut player], |sides| {
        let x = sides[0].world.get::<Transform>(made).unwrap().translation.x;
        seen.push(x);
        x == 10.0
    });
    assert!(seen.iter().any(|&x| x > 0.5 && x < 9.5), "it jumped: {seen:?}");
    // Within a rounding: one pair's lerp near its end may come a float's step past where the next
    // pair starts.
    assert!(seen.windows(2).all(|pair| pair[1] >= pair[0] - 1e-4), "it went back: {seen:?}");
}

/// A place in a scene whose entity the server despawned before a player joined is told the
/// player, which despawns its own there: a pickup taken stays taken for a player who comes later.
/// One whose entity is back, its scene loaded again, is not.
#[test]
fn a_player_that_joins_late_does_not_see_what_was_taken() {
    let (network, address) = served(false);
    let mut server = Side::new(network);
    let door = door_in_scene(&mut server, "scenes/castle.scene", 3);
    for _ in 0..3 {
        server.frame();
        std::thread::sleep(Duration::from_millis(20));
    }
    server.world.despawn(door);
    for _ in 0..3 {
        server.frame();
        std::thread::sleep(Duration::from_millis(20));
    }

    let mut network = Network::default();
    network.join(&address, PROTOCOL, None, &[23; 32]).unwrap();
    let mut player = Side::new(network);
    let theirs = door_in_scene(&mut player, "scenes/castle.scene", 3);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].arrived.contains(&Arrived::Despawn(theirs.to_bits()))
    });

    // The scene again on the server: the place has its entity, and is no longer gone.
    let again = server
        .world
        .query::<(Entity, &crate::scene::Scene)>()
        .iter(&server.world)
        .next()
        .unwrap()
        .0;
    server.world.spawn((
        Networked::default(),
        crate::scene::InScene(again),
        SceneEntityId(42),
        Transform::default(),
    ));
    for _ in 0..5 {
        server.frame();
        std::thread::sleep(Duration::from_millis(20));
    }
    let mut network = Network::default();
    network.join(&address, PROTOCOL, None, &[24; 32]).unwrap();
    let mut later = Side::new(network);
    let kept = door_in_scene(&mut later, "scenes/castle.scene", 3);
    frames(&mut [&mut server, &mut later], |sides| {
        sides[1].world.get::<Networked>(kept).unwrap().id != 0
    });
    assert!(!later.arrived.contains(&Arrived::Despawn(kept.to_bits())));
}

/// An entity placed in a scene the player has not loaded yet, despawned by the server, is despawned
/// on the player once the scene loads there.
#[test]
fn a_place_taken_before_its_scene_loads_is_taken_once_it_does() {
    let (mut server, mut player) = joined();
    let door = door_in_scene(&mut server, "scenes/castle.scene", 3);
    for _ in 0..10 {
        server.frame();
        player.frame();
        std::thread::sleep(Duration::from_millis(10));
    }
    server.world.despawn(door);
    for _ in 0..10 {
        server.frame();
        player.frame();
        std::thread::sleep(Duration::from_millis(10));
    }

    let theirs = door_in_scene(&mut player, "scenes/castle.scene", 3);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].arrived.contains(&Arrived::Despawn(theirs.to_bits()))
    });
}

/// The scenes a player is told the server has, each time they change: scene files alone, by their
/// paths inside the assets, whatever path the server loaded them by.
#[test]
fn a_player_is_told_the_scenes_the_server_has() {
    let (mut server, mut player) = joined();
    let scenes = |side: &Side| -> Vec<Vec<String>> {
        side.arrived
            .iter()
            .filter_map(|arrived| match arrived {
                Arrived::Scenes(told) => Some(told.clone()),
                _ => None,
            })
            .collect()
    };
    let castle =
        server.world.spawn(crate::scene::Scene { path: "scenes/castle.scene".to_owned() }).id();
    server.world.spawn(crate::scene::Scene { path: "ui/hud.uidoc".to_owned() });
    frames(&mut [&mut server, &mut player], |sides| !scenes(sides[1]).is_empty());
    assert_eq!(scenes(&player).last().unwrap(), &["scenes/castle.scene"]);

    server
        .world
        .spawn(crate::scene::Scene { path: r"C:\Castle\assets\scenes\cellar.scene".to_owned() });
    frames(&mut [&mut server, &mut player], |sides| scenes(sides[1]).len() == 2);
    assert_eq!(scenes(&player)[1], ["scenes/castle.scene", "scenes/cellar.scene"]);

    server.world.despawn(castle);
    frames(&mut [&mut server, &mut player], |sides| scenes(sides[1]).len() == 3);
    assert_eq!(scenes(&player)[2], ["scenes/cellar.scene"]);
}

/// A network losing `loss` of what either side sends, each datagram held `delay` first.
fn worsen(sides: [&mut Side; 2], delay: u64, loss: f32) {
    let conditions = Conditions { delay: Duration::from_millis(delay), loss };
    for side in sides {
        side.network.simulate(conditions);
    }
}

/// A frame of both sides as the C# plays it: each copy the server spawned built, and each it
/// despawned despawned, as told.
fn play(server: &mut Side, player: &mut Side, built: &mut HashMap<u64, Entity>) {
    server.frame();
    player.frame();
    for arrived in std::mem::take(&mut player.arrived) {
        match arrived {
            Arrived::Spawn(id, ..) => {
                built.entry(id).or_insert_with(|| build(player, id));
            }
            Arrived::Despawn(bits) => {
                let entity = Entity::from_bits(bits);
                built.retain(|_, copy| *copy != entity);
                player.world.despawn(entity);
            }
            _ => {}
        }
    }
}

/// Through a network losing a quarter of what is sent, a copy keeps up: a snapshot lost holds
/// nothing back, as the next carries what it did, so the newest Transform a player has is never
/// older than a few snapshots - never a resend's wait, as on a reliable channel.
#[test]
fn a_lost_snapshot_holds_nothing_back() {
    let (mut server, mut player) = joined();
    worsen([&mut server, &mut player], 20, 0.25);
    let made =
        server.world.spawn((Networked::default(), NetPrefab([1, 0]), Transform::default())).id();
    frames(&mut [&mut server, &mut player], |sides| !spawned_on(sides[1]).is_empty());
    let id = server.world.get::<Networked>(made).unwrap().id;
    build(&mut player, id);

    // Moved a step every frame for two seconds; each step's time kept, to tell how old the newest
    // the player has is.
    let mut stepped = vec![Instant::now()];
    let mut worst = Duration::ZERO;
    while stepped[0].elapsed() < Duration::from_secs(2) {
        stepped.push(Instant::now());
        server.world.get_mut::<Transform>(made).unwrap().translation.x = (stepped.len() - 1) as f32;
        server.frame();
        player.frame();
        let newest =
            player.network.replication.session.samples.get(&id).and_then(|samples| samples.back());
        if let Some((_, transform)) = newest {
            worst = worst.max(stepped[transform.translation.x as usize].elapsed());
        }
        std::thread::sleep(Duration::from_millis(2));
    }
    assert!(worst < Duration::from_millis(250), "the newest was {worst:?} old");
}

/// What a player has is not sent again: once it read the snapshots that carried an entity, the
/// server sends it nothing for that entity until something changes, and then that alone.
#[test]
fn what_a_player_has_is_not_sent_again() {
    let (mut server, mut player) = joined();
    let me = player.network.player();
    let made = server
        .world
        .spawn((Networked::default(), NetPrefab([1, 0]), Transform::default(), Health(5)))
        .id();
    server.world.spawn((Networked::default(), NetPrefab([2, 0]), Transform::default()));
    frames(&mut [&mut server, &mut player], |sides| {
        spawned_on(sides[1]).len() == 2
            && sides[0].network.replication.session.views[&me].flight.is_empty()
    });

    let replication = &mut server.network.replication;
    let (gathered, _) = replication.gather(&mut server.world, Duration::from_secs(100), 0);
    assert!(replication.snapshot(me, &gathered).is_empty());

    server.world.get_mut::<Health>(made).unwrap().0 = 6;
    let replication = &mut server.network.replication;
    let (gathered, _) = replication.gather(&mut server.world, Duration::from_secs(101), 0);
    let snapshot = replication.snapshot(me, &gathered);
    let keys = wire::dictionary(&replication.session.keys);
    let read = wire::snapshot_of(&snapshot, &keys).unwrap();
    assert_eq!(read.time, 101.0);
    let id = server.world.get::<Networked>(made).unwrap().id;
    assert_eq!(read.carried, [Carried::Changed(id, vec![(HEALTH, 6u32.to_le_bytes().to_vec())])]);
}

/// Through a network losing a third of what is sent, a player ends with what the server has: a
/// value changed again and again, a component taken away, an entity despawned soon after it
/// spawned.
#[test]
fn a_player_ends_with_what_the_server_has_through_loss() {
    let (mut server, mut player) = joined();
    worsen([&mut server, &mut player], 10, 0.33);
    let kept = server
        .world
        .spawn((Networked::default(), NetPrefab([1, 0]), Transform::default(), Health(0)))
        .id();
    let mut built = HashMap::new();
    for step in 1..=30 {
        server.world.get_mut::<Health>(kept).unwrap().0 = step;
        play(&mut server, &mut player, &mut built);
        std::thread::sleep(Duration::from_millis(2));
    }
    let brief =
        server.world.spawn((Networked::default(), NetPrefab([2, 0]), Transform::default())).id();
    play(&mut server, &mut player, &mut built);
    let brief_id = server.world.get::<Networked>(brief).unwrap().id;
    server.world.despawn(brief);
    let id = server.world.get::<Networked>(kept).unwrap().id;

    let started = Instant::now();
    loop {
        play(&mut server, &mut player, &mut built);
        let copy = built.get(&id).copied();
        if copy.is_some_and(|copy| player.world.get::<Health>(copy) == Some(&Health(30))) {
            break;
        }
        assert!(started.elapsed() < Duration::from_secs(5), "never came");
        std::thread::sleep(Duration::from_millis(2));
    }

    server.world.entity_mut(kept).remove::<Health>();
    let started = Instant::now();
    loop {
        play(&mut server, &mut player, &mut built);
        let copy = built[&id];
        if player.world.get::<Health>(copy).is_none() && !built.contains_key(&brief_id) {
            break;
        }
        assert!(started.elapsed() < Duration::from_secs(5), "never came");
        std::thread::sleep(Duration::from_millis(2));
    }
}

/// A place emptied is told every player reliably as well as its entity despawned: a player whose
/// snapshots of the entity were all lost still empties its own there.
#[test]
fn a_place_emptied_is_told_every_player() {
    let (mut server, _player) = joined();
    let door = door_in_scene(&mut server, "scenes/castle.scene", 3);
    let replication = &mut server.network.replication;
    let (_, told) = replication.gather(&mut server.world, Duration::ZERO, 0);
    let mut gone = vec![GONE, IN_SCENE];
    gone.extend_from_slice(&fnv1a("scenes/castle.scene").to_le_bytes());
    gone.extend_from_slice(&place_key(&[42]).to_le_bytes());
    assert!(!told.windows(gone.len()).any(|bytes| bytes == gone));

    server.world.despawn(door);
    let replication = &mut server.network.replication;
    let (_, told) = replication.gather(&mut server.world, Duration::from_millis(20), 0);
    assert!(told.windows(gone.len()).any(|bytes| bytes == gone));
}

/// The player a server copies to in [`snapshots_carry_what_is_now_until_read`].
pub(super) const ONE: ClientId = 7;

/// The server compares at `seconds` and its snapshot for [`ONE`], if any, is read by the player,
/// each copy it is told to build built and each it is told to despawn despawned: the snapshot's
/// number and bytes.
fn hand_over(
    server: &mut Side,
    player: &mut Side,
    built: &mut HashMap<u64, Entity>,
    seconds: u64,
) -> Option<(u64, Vec<u8>)> {
    let replication = &mut server.network.replication;
    let (gathered, told) = replication.gather(&mut server.world, Duration::from_secs(seconds), 0);
    let snapshot = replication.snapshot(ONE, &gathered);
    // What the reliable channel carries - the component keys among it - comes first.
    player.network.replication.arrived(told.into());
    if snapshot.is_empty() {
        return None;
    }
    give(player, built, &snapshot, seconds);
    let number = abyss_net::bits::BitReader::new(&snapshot).varint().unwrap();
    Some((number, snapshot))
}

/// The player reads `snapshot` at `seconds`, building and despawning as told.
pub(super) fn give(
    player: &mut Side,
    built: &mut HashMap<u64, Entity>,
    snapshot: &[u8],
    seconds: u64,
) {
    let replication = &mut player.network.replication;
    replication.snapshot_arrived(snapshot.to_vec().into());
    let mut batch = Vec::new();
    replication.read(&mut player.world, &mut batch, Duration::from_secs(seconds), ONE);
    for arrived in read(&batch) {
        match arrived {
            Arrived::Spawn(id, ..) => {
                built.entry(id).or_insert_with(|| build(player, id));
            }
            Arrived::Despawn(bits) => {
                let entity = Entity::from_bits(bits);
                built.retain(|_, copy| *copy != entity);
                player.world.despawn(entity);
            }
            _ => {}
        }
    }
}

/// Until a player says it read a snapshot, each after it carries again what it did, as it is now:
/// a value back to what the player had is sent as it is, an entity despawned before the player
/// said it had it is despawned, and an entity sent whole again takes away what it no longer has.
/// A snapshot older than one read is not read.
#[test]
fn snapshots_carry_what_is_now_until_read() {
    let mut server = Side::new(Network::default());
    let mut player = Side::new(Network::default());
    let mut built = HashMap::new();
    server.network.replication.audience(&[ONE]);
    let made = server
        .world
        .spawn((Networked::default(), NetPrefab([1, 0]), Transform::default(), Health(5)))
        .id();
    let (first, _) = hand_over(&mut server, &mut player, &mut built, 1).unwrap();
    server.network.replication.read_by(ONE, first);
    let copy = built[&server.world.get::<Networked>(made).unwrap().id];
    assert_eq!(player.world.get::<Health>(copy), Some(&Health(5)));

    // 6 read but not said, then back to 5: what the player had, sent again all the same.
    server.world.get_mut::<Health>(made).unwrap().0 = 6;
    hand_over(&mut server, &mut player, &mut built, 2).unwrap();
    assert_eq!(player.world.get::<Health>(copy), Some(&Health(6)));
    server.world.get_mut::<Health>(made).unwrap().0 = 5;
    let (back, _) = hand_over(&mut server, &mut player, &mut built, 3).unwrap();
    assert_eq!(player.world.get::<Health>(copy), Some(&Health(5)));
    server.network.replication.read_by(ONE, back);
    assert!(hand_over(&mut server, &mut player, &mut built, 4).is_none());

    // Spawned, read but not said, and despawned: despawned on the player too.
    let brief =
        server.world.spawn((Networked::default(), NetPrefab([2, 0]), Transform::default())).id();
    hand_over(&mut server, &mut player, &mut built, 5).unwrap();
    let brief_id = server.world.get::<Networked>(brief).unwrap().id;
    assert!(built.contains_key(&brief_id));
    server.world.despawn(brief);
    hand_over(&mut server, &mut player, &mut built, 6).unwrap();
    assert!(!built.contains_key(&brief_id));

    // Spawned with Health, read but not said, and Health taken away: sent whole again without it.
    let third = server
        .world
        .spawn((Networked::default(), NetPrefab([3, 0]), Transform::default(), Health(1)))
        .id();
    let (_, older) = hand_over(&mut server, &mut player, &mut built, 7).unwrap();
    let third_copy = built[&server.world.get::<Networked>(third).unwrap().id];
    assert_eq!(player.world.get::<Health>(third_copy), Some(&Health(1)));
    server.world.entity_mut(third).remove::<Health>();
    hand_over(&mut server, &mut player, &mut built, 8).unwrap();
    assert_eq!(player.world.get::<Health>(third_copy), None);

    give(&mut player, &mut built, &older, 9);
    assert_eq!(player.world.get::<Health>(third_copy), None, "an older snapshot read");
}

/// An entity sent whole again, before the player said it read it, takes nothing away that is
/// copied for prediction only where the player does not predict it: the server sends that player
/// none of it, so its lack is no news, and the player's copy keeps what its prefab gave it - a
/// body that physics moves where the server has it.
#[test]
fn an_entity_sent_whole_again_keeps_what_only_its_predictor_is_sent() {
    const ARMOR: u64 = 0xA4;
    let mut server = Side::new(Network::default());
    let mut player = Side::new(Network::default());
    for side in [&mut server, &mut player] {
        let armor = side.world.register_component::<Armor>();
        side.network.replicate(&side.world, armor, ARMOR, Vec::new(), true);
    }
    let mut built = HashMap::new();
    server.network.replication.audience(&[ONE]);
    let theirs = Networked { id: 0, owner: ONE + 1, movement: NetMovement::Predicted };
    let made = server.world.spawn((theirs, NetPrefab([1, 0]), Transform::default(), Armor(5))).id();
    hand_over(&mut server, &mut player, &mut built, 1).unwrap();
    let id = server.world.get::<Networked>(made).unwrap().id;
    let copy = built[&id];
    player.world.entity_mut(copy).insert(Armor(2));

    server.world.get_mut::<Transform>(made).unwrap().translation.x = 1.0;
    hand_over(&mut server, &mut player, &mut built, 2).unwrap();
    let samples = &player.network.replication.session.samples;
    let newest = samples.get(&id).and_then(|samples| samples.back());
    assert_eq!(newest.map(|(_, transform)| transform.translation.x), Some(1.0), "read again");
    assert_eq!(player.world.get::<Armor>(copy), Some(&Armor(2)));
}

/// A snapshot is small: an entity that moved costs under 20 bytes - its number, which values, and
/// its Transform packed - and one whose component of the game's changed a number a few bytes.
#[test]
fn a_snapshot_is_small() {
    let mut server = Side::new(Network::default());
    server.network.replication.audience(&[ONE]);
    let made: Vec<Entity> = (0..20)
        .map(|_| {
            let entity = (Networked::default(), NetPrefab([1, 0]), Transform::default(), Health(5));
            server.world.spawn(entity).id()
        })
        .collect();
    let replication = &mut server.network.replication;
    let (gathered, _) = replication.gather(&mut server.world, Duration::from_secs(1), 0);
    replication.snapshot(ONE, &gathered);
    replication.read_by(ONE, 1);

    for (at, &entity) in made.iter().enumerate() {
        let mut transform = server.world.get_mut::<Transform>(entity).unwrap();
        transform.translation = Vec3::new(at as f32, 1.5, -3.25);
        transform.rotation = Quat::from_rotation_y(at as f32 * 0.1);
    }
    let replication = &mut server.network.replication;
    let (gathered, _) = replication.gather(&mut server.world, Duration::from_secs(2), 0);
    let moved = replication.snapshot(ONE, &gathered);
    assert!(moved.len() <= 4 + 20 * 20, "{} bytes for 20 moved", moved.len());
    replication.read_by(ONE, 2);

    for &entity in &made {
        server.world.get_mut::<Health>(entity).unwrap().0 = 6;
    }
    let replication = &mut server.network.replication;
    let (gathered, _) = replication.gather(&mut server.world, Duration::from_secs(3), 0);
    let changed = replication.snapshot(ONE, &gathered);
    assert!(changed.len() <= 4 + 20 * 5, "{} bytes for 20 changed", changed.len());
}

/// Armor: a component of the game's copied only from a time after a player joined.
#[repr(C)]
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
struct Armor(u8);

/// A component the server starts to copy after a player joined reaches it: the server tells the
/// player the key its values cross under before a snapshot names it, or the snapshot is read once
/// the key has come.
#[test]
fn a_component_copied_later_reaches_a_player_that_joined_before() {
    let (mut server, mut player) = joined();
    let made =
        server.world.spawn((Networked::default(), NetPrefab([1, 0]), Transform::default())).id();
    frames(&mut [&mut server, &mut player], |sides| !spawned_on(sides[1]).is_empty());
    let copy = build(&mut player, server.world.get::<Networked>(made).unwrap().id);

    const ARMOR: u64 = 0xA4;
    for side in [&mut server, &mut player] {
        let armor = side.world.register_component::<Armor>();
        side.network.replicate(&side.world, armor, ARMOR, Vec::new(), false);
    }
    server.world.entity_mut(made).insert(Armor(3));
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Armor>(copy) == Some(&Armor(3))
    });
}

/// A component copied for prediction only reaches the player that predicts the entity alone, heard
/// as the rest of what it predicts is. Another player's copy is neither sent it nor has it taken
/// away: one the player no longer predicts keeps what it had, as the server changes it, until the
/// player predicts it again and is sent it afresh.
#[test]
fn a_value_copied_for_prediction_only_reaches_the_player_predicting_it_alone() {
    let (mut server, mut player) = joined();
    const ARMOR: u64 = 0xA4;
    for side in [&mut server, &mut player] {
        let armor = side.world.register_component::<Armor>();
        side.network.replicate(&side.world, armor, ARMOR, Vec::new(), true);
    }
    let me = player.network.player();
    let runner = Networked { id: 0, owner: me, movement: NetMovement::Predicted };
    let ours = server.world.spawn((runner, NetPrefab([1, 0]), Transform::default(), Armor(3)));
    let ours = ours.id();
    let crate_ = (Networked::default(), NetPrefab([2, 0]), Transform::default(), Armor(5));
    let theirs = server.world.spawn(crate_).id();
    frames(&mut [&mut server, &mut player], |sides| spawned_on(sides[1]).len() == 2);
    let id = server.world.get::<Networked>(ours).unwrap().id;
    let mine = build(&mut player, id);
    let other = build(&mut player, server.world.get::<Networked>(theirs).unwrap().id);
    let heard = |side: &Side, armor: u8| {
        side.network
            .replication
            .heard_of(id)
            .is_some_and(|heard| heard.contains(&(ARMOR, vec![armor])))
    };
    frames(&mut [&mut server, &mut player], |sides| heard(sides[1], 3));
    assert_eq!(player.world.get::<Armor>(mine), Some(&Armor(3)), "made with what the server has");
    server.world.get_mut::<Armor>(ours).unwrap().0 = 4;
    frames(&mut [&mut server, &mut player], |sides| heard(sides[1], 4));
    assert_eq!(player.world.get::<Armor>(mine), Some(&Armor(3)), "heard, not written");

    let mut count = 0;
    frames(&mut [&mut server, &mut player], |_| {
        count += 1;
        count == 30
    });
    assert_eq!(player.world.get::<Armor>(other), None, "never sent to one not predicting it");

    // No longer the player's: what it heard is written, and the server's changes are not sent.
    server.network.own(ours, 0);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Predicting>(mine).is_none()
    });
    assert_eq!(player.world.get::<Armor>(mine), Some(&Armor(4)));
    server.world.get_mut::<Armor>(ours).unwrap().0 = 7;
    let mut count = 0;
    frames(&mut [&mut server, &mut player], |_| {
        count += 1;
        count == 30
    });
    assert_eq!(player.world.get::<Armor>(mine), Some(&Armor(4)), "neither sent nor taken away");

    // The player's again: sent what the server has now.
    server.network.own(ours, me);
    frames(&mut [&mut server, &mut player], |sides| heard(sides[1], 7));
    assert!(player.world.get::<Predicting>(mine).is_some());
}

/// A level of more entities than a snapshot has room for reaches a player over several, none larger
/// than [`BUDGET`]: what is on its way goes again in each, and what is new fills the rest.
#[test]
fn a_large_level_reaches_a_player_in_parts() {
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

    let mut snapshots = 0;
    for second in 1..200 {
        let replication = &mut server.network.replication;
        let (gathered, _) = replication.gather(&mut server.world, Duration::from_secs(second), 0);
        let snapshot = replication.snapshot(ONE, &gathered);
        if snapshot.is_empty() {
            break;
        }
        snapshots += 1;
        assert!(snapshot.len() <= BUDGET, "a snapshot of {} bytes", snapshot.len());
        let number = abyss_net::bits::BitReader::new(&snapshot).varint().unwrap();
        replication.read_by(ONE, number);
    }
    assert_eq!(server.network.replication.session.views[&ONE].known.len(), 1500);
    assert!(snapshots > 3, "all of it in {snapshots} snapshots");
}

/// A player that joins a level of thousands of entities is sent every one: a snapshot of all of them
/// at once would be more than a connection sends in a frame, and dropped every time.
#[test]
fn a_player_joining_a_large_level_is_sent_all_of_it() {
    let (network, address) = served(false);
    let mut server = Side::new(network);
    for at in 0..2500 {
        let entity = (
            Networked::default(),
            NetPrefab([1, 0]),
            Transform::from_xyz(at as f32, 0.0, 0.0),
            Health(at),
        );
        server.world.spawn(entity);
    }
    server.frame();

    let mut network = Network::default();
    network.join(&address, PROTOCOL, None, &[25; 32]).unwrap();
    let mut player = Side::new(network);
    let started = Instant::now();
    while spawned_on(&player).len() < 2500 {
        server.frame();
        player.frame();
        assert!(started.elapsed() < Duration::from_secs(10), "{} came", spawned_on(&player).len());
        std::thread::sleep(Duration::from_millis(2));
    }
}

/// Where more changes every snapshot than there is room for, each entity takes its turn: those
/// that waited longest go first, so none waits for ever behind the others.
#[test]
fn entities_that_waited_longest_go_first() {
    let mut server = Side::new(Network::default());
    server.network.replication.audience(&[ONE]);
    let made: Vec<Entity> = (0..1000)
        .map(|_| {
            let entity = (Networked::default(), NetPrefab([1, 0]), Transform::default());
            server.world.spawn(entity).id()
        })
        .collect();
    let mut second = 0;
    let mut hand_over = |server: &mut Side| {
        second += 1;
        let replication = &mut server.network.replication;
        let (gathered, _) = replication.gather(&mut server.world, Duration::from_secs(second), 0);
        let snapshot = replication.snapshot(ONE, &gathered);
        if !snapshot.is_empty() {
            let number = abyss_net::bits::BitReader::new(&snapshot).varint().unwrap();
            replication.read_by(ONE, number);
        }
        !snapshot.is_empty()
    };
    while hand_over(&mut server) {}

    // All of them moving all the time: more than a snapshot holds.
    for step in 1..=5 {
        for &entity in &made {
            server.world.get_mut::<Transform>(entity).unwrap().translation.x = step as f32;
        }
        hand_over(&mut server);
    }
    let known = &server.network.replication.session.views[&ONE].known;
    let behind = known
        .values()
        .filter(|(_, values)| {
            placement_of(values).is_none_or(|transform| transform.translation.x == 0.0)
        })
        .count();
    assert_eq!(behind, 0, "{behind} never sent their moves");
}

/// An instance of a prefab with parts under its top, each at its id in the prefab, networked or not,
/// with a Health: as a server's instance is built, its top numbered by its prefab, or as a player's
/// is, by `bind`, where the server's number is given.
fn instance(
    side: &mut Side,
    prefab: [u64; 2],
    bound: Option<u64>,
    parts: &[(u64, bool, u32)],
) -> (Entity, Vec<Entity>) {
    let top = side
        .world
        .spawn((Networked::default(), NetPrefab(prefab), Transform::default(), SceneEntityId(1)))
        .id();
    let parts = parts
        .iter()
        .map(|&(id, networked, health)| {
            let mut part = side.world.spawn((
                SceneEntityId(id),
                Transform::default(),
                Health(health),
                bevy_ecs::hierarchy::ChildOf(top),
            ));
            if networked {
                part.insert(Networked::default());
            }
            part.id()
        })
        .collect();
    if let Some(id) = bound {
        side.network.bind(&mut side.world, id, top);
    }
    (top, parts)
}

/// A part of a networked prefab's instance marked Networked is copied into the player's copy of the
/// instance, found there by its place: its values follow the server's, and it goes as the server
/// despawns it. A part not marked is not copied. The instance despawned whole is told the C# alone,
/// its parts going with it.
#[test]
fn a_networked_part_of_an_instance_is_copied_into_the_players_copy() {
    let (mut server, mut player) = joined();
    let layout = [(5, true, 3), (6, false, 9), (7, true, 4)];
    let (top, parts) = instance(&mut server, [8, 8], None, &layout);
    frames(&mut [&mut server, &mut player], |sides| !spawned_on(sides[1]).is_empty());
    assert_eq!(spawned_on(&player).len(), 1, "only the instance is built");
    let top_id = server.world.get::<Networked>(top).unwrap().id;
    let blank = [(5, true, 0), (6, false, 0), (7, true, 0)];
    let (copy, copies) = instance(&mut player, [8, 8], Some(top_id), &blank);

    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Health>(copies[0]) == Some(&Health(3))
            && sides[1].world.get::<Health>(copies[2]) == Some(&Health(4))
    });
    assert_eq!(player.world.get::<Health>(copies[1]), Some(&Health(0)), "not networked");
    let part_id = server.world.get::<Networked>(parts[0]).unwrap().id;
    assert_eq!(player.world.get::<Networked>(copies[0]).unwrap().id, part_id);

    server.world.get_mut::<Health>(parts[0]).unwrap().0 = 30;
    server.world.get_mut::<Transform>(parts[2]).unwrap().translation.y = 2.0;
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Health>(copies[0]) == Some(&Health(30))
            && sides[1].world.get::<Transform>(copies[2]).unwrap().translation.y == 2.0
    });

    server.world.despawn(parts[0]);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].arrived.contains(&Arrived::Despawn(copies[0].to_bits()))
    });
    player.world.despawn(copies[0]);

    server.world.despawn(top);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].arrived.contains(&Arrived::Despawn(copy.to_bits()))
    });
    assert!(!player.arrived.contains(&Arrived::Despawn(copies[2].to_bits())));
}

/// The parts of two instances of one prefab, at the same id in it, are each the part of its own
/// instance's copy.
#[test]
fn parts_of_two_instances_are_told_apart() {
    let (mut server, mut player) = joined();
    let (first, _) = instance(&mut server, [8, 8], None, &[(5, true, 1)]);
    let (second, _) = instance(&mut server, [8, 8], None, &[(5, true, 2)]);
    frames(&mut [&mut server, &mut player], |sides| spawned_on(sides[1]).len() == 2);
    let ids = [first, second].map(|top| server.world.get::<Networked>(top).unwrap().id);
    let copies = ids.map(|id| instance(&mut player, [8, 8], Some(id), &[(5, true, 0)]).1[0]);

    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Health>(copies[0]) == Some(&Health(1))
            && sides[1].world.get::<Health>(copies[1]) == Some(&Health(2))
    });
}

/// Two instances of one prefab placed in a scene, their tops not networked, each with a networked
/// part at the same id: each part is found on the player by the ids from the scene's top down.
#[test]
fn parts_of_instances_placed_in_a_scene_are_told_apart() {
    let (mut server, mut player) = joined();
    let place = |side: &mut Side, healths: [u32; 2]| -> [Entity; 2] {
        let scene =
            side.world.spawn(crate::scene::Scene { path: "scenes/yard.scene".to_owned() }).id();
        [10, 11].map(|top_id| {
            let top = side
                .world
                .spawn((crate::scene::InScene(scene), SceneEntityId(top_id), Transform::default()))
                .id();
            let health = healths[(top_id - 10) as usize];
            side.world
                .spawn((
                    Networked::default(),
                    crate::scene::InScene(scene),
                    SceneEntityId(5),
                    Transform::default(),
                    Health(health),
                    bevy_ecs::hierarchy::ChildOf(top),
                ))
                .id()
        })
    };
    place(&mut server, [1, 2]);
    let theirs = place(&mut player, [0, 0]);

    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].world.get::<Health>(theirs[0]) == Some(&Health(1))
            && sides[1].world.get::<Health>(theirs[1]) == Some(&Health(2))
    });
}

/// A part of an instance the server despawned before a player joined is despawned on the player's
/// copy of the instance too, once built: a wheel shot off stays off.
#[test]
fn a_part_taken_before_a_player_joined_stays_taken() {
    let (network, address) = served(false);
    let mut server = Side::new(network);
    let (top, parts) = instance(&mut server, [8, 8], None, &[(5, true, 1), (6, true, 2)]);
    for _ in 0..3 {
        server.frame();
    }
    server.world.despawn(parts[0]);
    for _ in 0..3 {
        server.frame();
    }

    let mut network = Network::default();
    network.join(&address, PROTOCOL, None, &[26; 32]).unwrap();
    let mut player = Side::new(network);
    frames(&mut [&mut server, &mut player], |sides| !spawned_on(sides[1]).is_empty());
    let top_id = server.world.get::<Networked>(top).unwrap().id;
    let (_, copies) = instance(&mut player, [8, 8], Some(top_id), &[(5, true, 0), (6, true, 0)]);
    frames(&mut [&mut server, &mut player], |sides| {
        sides[1].arrived.contains(&Arrived::Despawn(copies[0].to_bits()))
            && sides[1].world.get::<Health>(copies[1]) == Some(&Health(2))
    });
}

/// Who moves a networked entity is a choice, kept by its name in a scene and picked from a list in
/// the Inspector, beside its number and owner, which are its fields.
#[test]
fn who_moves_it_is_a_choice_by_name() {
    let world = crate::world::AbyssWorld::new();
    let networked = world.engine_component("Networked").unwrap();
    let fields: Vec<&str> =
        networked.fields.iter().map(|field| field.name.to_str().unwrap()).collect();
    assert_eq!(fields, ["id", "owner"]);

    let id = ComponentId::new(networked.id as usize);
    let choices = crate::choice::choices_of(world.bevy_world(), id);
    let [choice] = &choices[..] else {
        panic!("one choice, not {choices:?}");
    };
    assert_eq!(choice.path, "movement");
    let names: Vec<&str> = choice.variants.iter().map(|variant| variant.name).collect();
    assert_eq!(names, ["Server", "Owner", "Predicted"]);
}
