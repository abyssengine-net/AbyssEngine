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
        side.network.replicate(&side.world, health, HEALTH, Vec::new());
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
        Some(&Networked { id, owner: 0, owner_moves: false })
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
        side.network.replicate(&side.world, aim, 0xA1, vec![0]);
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
    let mine = Networked { id: 0, owner: me, owner_moves: true };
    let ours = server.world.spawn((mine, NetPrefab([1, 0]), Transform::default())).id();
    let nobodys = Networked { owner_moves: true, ..Networked::default() };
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

/// The server shows an entity a player moves a little behind the player, gliding between the
/// Transforms that came: a jump on the owner's copy is a glide on the server, ending where the
/// owner put it.
#[test]
fn a_server_glides_what_an_owner_moves() {
    let (mut server, mut player) = joined();
    let me = player.network.player();
    let glider = Networked { id: 0, owner: me, owner_moves: true };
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
    assert!(seen.windows(2).all(|pair| pair[1] >= pair[0]), "it went back: {seen:?}");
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
