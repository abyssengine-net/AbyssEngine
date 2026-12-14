//! Replication: a server's entities copied to its players, kept as the server has them.
//!
//! An entity is copied when it has [`Networked`] and was built as a prefab's instance, which
//! [`NetPrefab`] records ([`crate::world::AbyssWorld::instance_built`]) - a player builds its copy
//! of the same prefab - or was placed in a scene, which a player has loaded too: its copy is the
//! player's own entity of the same scene with the same id there (`SceneEntityId`). What is copied of it is its `Networked`, its Transform, and each component the
//! game marked to be ([`Network::replicate`](super::Network::replicate)), on the instance's top
//! entity alone.
//!
//! # How it crosses
//!
//! As the server sends, at most [`RATE`] times a second, it compares each copied entity's values with
//! what each player has, as far as the player said, and sends the player what differs as a
//! snapshot on [`STATE`](super::STATE), a channel of its own that may lose one and reads only the
//! newest. A player says which snapshot it read last with what it sends the server
//! ([`OWNED`](super::OWNED)), and the server takes it to have what that snapshot carried. Until it
//! does, each snapshot carries again, as it is now, whatever the server sent since: a snapshot lost is
//! made good by the next, and nothing waits for one sent again, as it would on a reliable channel. A
//! player that joins has nothing, so it is sent everything; an entity that does not change costs
//! nothing. Comparing needs nothing of the world's change ticks, which a C# system's writes do not
//! set.
//!
//! So a value is copied as it is, not each time it changed: one that changes twice between two
//! snapshots crosses once, as the newer. What must arrive every time is a message.
//!
//! A component copied for prediction only crosses to the player that predicts the entity alone
//! ([`Networked::predicted_by`]), not to the others, who are neither sent it nor told it went: what
//! a player was sent of an entity it no longer predicts is forgotten, and sent again should it
//! predict the entity again.
//!
//! What a player must have in order - the scenes the server has loaded, the places whose entities
//! it despawned - crosses on [`REPLICATION`](super::REPLICATION), reliable and in order.
//!
//! A snapshot is packed in bits, each number in as few as it needs (`wire`): what an entity that
//! moved costs is its number, which values, and its Transform in 18 bytes. A message on
//! `REPLICATION` is entries, a kind byte each and what that kind carries, numbers little-endian:
//!
//! | Kind | Carries |
//! | --- | --- |
//! | [`GONE`] | a place in a scene whose entity the server despawned: the key of the scene's path and the entity's id in it (`u64`s) |
//! | [`SCENES`] | the scenes the server has loaded: how many (`u32`), and each one's path inside the assets, its length (`u32`) and its UTF-8 |
//! | [`KEYS`] | the keys of the components the server copies, in the order it first did: how many (`u32`), and each (`u64`) |
//!
//! A value is kept as its component's key and bytes: a C# component's as they are, but for each
//! field naming an entity, which crosses as that entity's `Networked` id, 0 for one not networked;
//! and a Transform as ten `f32`s - translation, rotation, scale - as Bevy's layout of it is the
//! compiler's to choose. A player names the entity it has for that id, and, where it has not built
//! it yet, writes the value again once it has.
//!
//! # On a player
//!
//! A player cannot build an instance here, as C# builds prefabs (`Prefabs.cs`), so an entity the
//! server spawned is told the C# as a [`SPAWN`](super::SPAWN) batch entry, and the C# answers with the
//! entity it made ([`Replication::bind`]). Its values are written once the instance is built - at
//! once where the prefab has loaded - and what changed in between is kept for it. An entity the
//! server despawned is told the C# as a [`DESPAWN`](super::DESPAWN) entry, which despawns it as a
//! command would, an instance not yet built among them. An entity placed in a scene is found
//! among the player's own once its scene has loaded, nothing built, and is despawned the same way.
//! A place whose entity the server despawned is told a player that joins later too, and the
//! player's own there is despawned once its scene has it: a pickup taken stays taken.
//!
//! # Scenes
//!
//! The server says which scenes it has loaded - their files, `.scene`, by their paths inside the
//! assets - as they change, and to a player that joins. A player hands the list to the C# as a
//! [`SCENES_TOLD`](super::SCENES_TOLD) batch entry, which loads the scenes it lacks and unloads those
//! the server no longer has, so the players are in the server's levels.
//!
//! # Spawned ahead
//!
//! An instance a player's press spawns, such as a thrown ball, is made in that player's game at
//! once, and made the server's copy as the server's comes: see [`ahead`].
//!
//! # Moved by its owner
//!
//! An entity whose [`Networked::movement`] is [`NetMovement::Owner`] is moved by its owner: the owner's copy keeps
//! the Transform the owner gives it, and sends it to the server as it sends, at most [`RATE`] times
//! a second, on [`OWNED`](super::OWNED), a channel of its own where only the newest is read, after
//! the number of the snapshot it read last and its clock, packed as a snapshot is. The server takes it for an entity the sender owns alone: it shows the entity [`DELAY`]
//! behind the owner, by the owner's clock, smoothed as a player shows a copy, and copies the newest
//! to everyone else at once, so the others see it no later than a copy of the server's own.
//!
//! # Smoothed
//!
//! A copy's Transform is not written as it arrives but kept, stamped with the server's time, and the
//! copy is shown [`DELAY`] behind the server, between the two Transforms that time falls between:
//! moving smoothly whatever the rate it arrives at, as long as no more than that late. The server's
//! clock is read off the stamps, as the earliest each could have arrived, drifting slowly later.
//! Other values are written as they arrive.

use std::borrow::Cow;
use std::collections::hash_map::Entry;
use std::collections::{HashMap, HashSet, VecDeque};
use std::time::Duration;

use abyss_net::link::ClientId;
use bevy_ecs::component::{Component, ComponentId};
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::query::{With, Without};
use bevy_ecs::reflect::ReflectComponent;
use bevy_ecs::world::{Mut, World};
use bevy_math::{Quat, Vec3};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use super::Reader;
use crate::engine::Transform;
use crate::scene::{InScene, Scene};

/// Marks an entity a server copies to its players, with what the server says of it: an instance of
/// a prefab, built while the game plays.
#[repr(C)]
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default)]
pub struct Networked {
    /// The server's number for it, the same in every copy of the game: given as the server first
    /// sends it, 0 until then.
    pub id: u64,
    /// The player it belongs to, by the server's number for them; 0 for none.
    pub owner: u64,
    /// Who moves it.
    pub movement: NetMovement,
}

/// Who moves a [`Networked`] entity, and so whose Transform of it every copy follows. One byte, as
/// `NetMovement` is in C#.
#[repr(u8)]
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq, Eq, Hash)]
#[reflect(Default, PartialEq)]
pub enum NetMovement {
    /// The server: its owner's copy is where the server has it, like every other.
    #[default]
    Server = 0,
    /// Its owner: the owner's copy's Transform is the one every copy follows, sent to the server
    /// and passed on.
    Owner = 1,
    /// The server, and its owner's game ahead of it: the owner's copy moves at once by the
    /// owner's inputs, run by the systems the game marked predicted, and is put where the server
    /// has it as the server's state of each step comes back, its steps since run again (see
    /// [`super::prediction`]).
    Predicted = 2,
}

impl NetMovement {
    /// The movement a byte names; the server's for one it does not.
    #[must_use]
    pub fn of(byte: u8) -> Self {
        match byte {
            1 => Self::Owner,
            2 => Self::Predicted,
            _ => Self::Server,
        }
    }
}

impl Networked {
    /// Whether player `player`, by the server's number, moves this entity itself: it owns it and
    /// its owner moves it.
    #[must_use]
    pub fn moved_by(&self, player: u64) -> bool {
        self.movement == NetMovement::Owner && self.owner == player && player != 0
    }

    /// Whether player `player`'s game predicts this entity: it owns it and its movement is
    /// predicted.
    #[must_use]
    pub fn predicted_by(&self, player: u64) -> bool {
        self.movement == NetMovement::Predicted && self.owner == player && player != 0
    }
}

/// Marks a player's copy that its game predicts ([`Networked::predicted_by`]): what a system the
/// game marked predicted sees alone on a player's machine ([`crate::chunk::Query::set_predicted`]),
/// and what its steps are kept of and run again for. The engine's to put on and take off, as the
/// copy's `Networked` says.
#[derive(Component, Clone, Copy, Debug, Default)]
pub struct Predicting;

/// The prefab an entity is an instance of, by its identity's two halves: what a player builds its
/// copy from.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub struct NetPrefab(pub [u64; 2]);

/// Marks, on a server, an instance its owner's game spawned ahead of it ([`ahead`]): the player, and
/// which of that player's spawns it was, which the player finds its own by.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub struct NetAhead {
    /// The player who spawned it, by the server's number for them.
    pub owner: u64,
    /// Which of their spawns it was.
    pub made: Made,
}

/// Which of a player's spawns of a prefab an instance is: the same in the player's game and on its
/// server, as both take the step with the same inputs.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub struct Made {
    /// The step it was spawned in, by the number the player and the server share.
    pub step: u64,
    /// How many of the prefab the player spawned in that step before it.
    pub nth: u32,
}

/// How many times a second, at most, a server sends what changed.
pub const RATE: f64 = 60.0;

/// How far behind the server a player shows a copy's Transform, in seconds: room for a few updates
/// to arrive late, or one to be sent again.
pub const DELAY: f64 = 0.1;

/// How many Transforms a player keeps of a copy at most.
const SAMPLES: usize = 64;

/// A place in a scene whose entity the server despawned.
pub const GONE: u8 = 6;
/// The scenes the server has loaded.
pub const SCENES: u8 = 7;
/// The session's component keys a snapshot names its values by.
pub const KEYS: u8 = 8;

/// Where a [`GONE`] place is: in a scene, or under a networked entity.
const IN_SCENE: u8 = 0;
const UNDER: u8 = 1;

/// The key of a [`Networked`]'s value.
pub const NETWORKED_KEY: u64 = 1;
/// The key of a Transform's value.
pub const TRANSFORM_KEY: u64 = 2;

/// A component copied: the key it crosses under, the same in every copy of the game, where it is in
/// this one, where in its bytes each field naming an entity is, and whether only the player that
/// predicts an entity is sent it.
#[derive(Clone, Debug)]
struct Copied {
    key: u64,
    id: ComponentId,
    size: usize,
    entities: Vec<usize>,
    /// Sent only to the player that predicts the entity ([`Networked::predicted_by`]): what that
    /// player's game runs its steps again from, such as a velocity, which no other needs. It is
    /// never checked against the player's own (`super::prediction`).
    prediction_only: bool,
}

/// An entity's values, each its component's key and bytes.
pub(super) type Values = Vec<(u64, Vec<u8>)>;

/// Where an entity comes from, the same in every copy of the game: what a player finds or builds
/// its copy by.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
struct Origin {
    kind: Kind,
    /// A prefab's identity, by its two halves; or what the place is under, and the place.
    key: [u64; 2],
    /// Which of its owner's spawns an instance is, where its owner's game spawned it ahead and it is
    /// still theirs: what the owner finds the one it made by.
    ahead: Option<Made>,
}

impl Origin {
    /// Where an entity comes from that no one spawned ahead.
    fn of(kind: Kind, key: [u64; 2]) -> Self {
        Self { kind, key, ahead: None }
    }
}

/// How a player has its copy of an entity.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
enum Kind {
    /// Built, as an instance of a prefab.
    Prefab,
    /// Its own, placed in a scene it loaded too: the key of the scene's path, and of the place
    /// ([`place_key`]) from the scene's top down.
    Scene,
    /// Its own, a part of a copy of the networked entity above it: that entity's number, and the key
    /// of the place under it.
    Under,
}

/// What a snapshot carried of one entity, which a player that read it has.
#[derive(Clone, Debug, PartialEq)]
enum Carried {
    /// The entity, where it comes from, and every value it has.
    Spawned(u64, Origin, Values),
    /// Values of an entity the player has.
    Changed(u64, Values),
    /// A component taken off an entity the player has, by its key.
    Removed(u64, u64),
    /// An entity gone.
    Despawned(u64),
}

impl Carried {
    /// The entity's number.
    fn id(&self) -> u64 {
        match self {
            Carried::Spawned(id, ..)
            | Carried::Changed(id, _)
            | Carried::Removed(id, _)
            | Carried::Despawned(id) => *id,
        }
    }
}

/// What a server knows one player has of its entities, and what it sent the player since.
#[derive(Default)]
struct View {
    /// The number of the last snapshot sent.
    sent: u64,
    /// The newest snapshot the player said it read.
    read: u64,
    /// The player's entities as of that snapshot, by their numbers: where each comes from, and
    /// its values.
    known: HashMap<u64, (Origin, Values)>,
    /// What each snapshot sent since carried, oldest first, with its number. Each carries again what
    /// those before it did, as it was then, so the newest says what is still on its way.
    flight: VecDeque<(u64, Vec<Carried>)>,
    /// The entities with something new for the player that did not fit a snapshot, each with how
    /// many snapshots it has waited.
    waiting: HashMap<u64, u32>,
}

/// How many bytes a snapshot takes at most, but for what it must carry again: about seven packets.
/// A connection sends no more than its frame's bytes and drops an unreliable message larger than
/// what is left (`abyss_net`'s unreliable channel), so a level of many entities reaches a player
/// that joins over a few snapshots instead of never.
pub const BUDGET: usize = 8 * 1024;

/// How many snapshots a server keeps the contents of, unread: a player that reads none of a second's
/// is answered as it reads the next.
const FLIGHT: usize = 64;

/// An entity the server spawned that a player has not built yet: the entity the C# made for it once
/// it says, and the values to write as it is built.
struct Pending {
    origin: Origin,
    entity: Option<Entity>,
    told: bool,
    values: Values,
}

/// What one server or player keeps while it plays.
#[derive(Default)]
struct Session {
    /// The server's number for the next entity.
    next_id: u64,
    /// The server's entities copied as it last compared, by their numbers, with where each comes
    /// from.
    present: HashMap<u64, Origin>,
    /// What each player has, as far as the server knows, and what it sent the player since.
    views: HashMap<ClientId, View>,
    /// Owners the server gave entities, written as the entity has its `Networked`.
    owners: Vec<(Entity, u64)>,
    /// When the server last compared, by the network's clock.
    compared: Option<Duration>,
    /// The values of each entity a player predicts as the server's last fixed step left them, by
    /// its number: what the server sends of it, as the player checks its own of that step by them.
    stepped: HashMap<u64, Values>,

    /// What arrived for a player on the reliable channel, to read into the world.
    arrived: Vec<abyss_net::Bytes>,
    /// The snapshots that arrived for a player, to read into the world.
    snapshots: Vec<abyss_net::Bytes>,
    /// The newest snapshot a player read.
    read: u64,
    /// Whether a player read a snapshot it has not said it read.
    unsaid: bool,
    /// A player's entities built, by the server's numbers.
    live: HashMap<u64, Entity>,
    /// A player's entities spawned and not built yet.
    pending: HashMap<u64, Pending>,
    /// The server's time of what is being read.
    stamp: f64,
    /// The player's clock less the server's, in seconds, as the stamps say; none until one came.
    offset: Option<f64>,
    /// The server's time and step of each snapshot a player read: what the moment its copies show
    /// is read off ([`super::rewind`]).
    moments: super::rewind::Moments,
    /// The moment of the server a player's copies were last shown at, as a step's number and how
    /// far toward the next; none before its first snapshot.
    shown: Option<f64>,
    /// Each copy's Transforms, oldest first, each with the server's time of it.
    samples: HashMap<u64, VecDeque<(f64, Transform)>>,
    /// The server's entities copied, by their numbers.
    entities: HashMap<u64, Entity>,
    /// What players sent of the entities they move, by who sent it, to read into the world next.
    moves: Vec<(ClientId, abyss_net::Bytes)>,
    /// The server's clock less each player's, in seconds, as their moves' stamps say.
    clocks: HashMap<ClientId, f64>,
    /// Each entity a player moves: who, and its Transforms, oldest first, each with its owner's time.
    moved: HashMap<u64, (ClientId, VecDeque<(f64, Transform)>)>,
    /// The newest Transform each entity a player moves came with: what the server copies of it.
    newest: HashMap<u64, Transform>,
    /// This player's own number, as its server gave it.
    me: u64,
    /// Values a player wrote naming an entity it has not built yet, as they crossed, by the copy
    /// and the component's key: written again as it is built.
    unresolved: HashMap<(Entity, u64), Vec<u8>>,
    /// The places whose entities the server despawned, in scenes or under its entities: what a
    /// server tells a player that joins, and a player despawns its own at.
    gone: HashSet<Origin>,
    /// The scenes a server last said it has loaded, by their paths inside the assets.
    scenes: Vec<String>,
    /// The keys of the components a server copies, in the order it first did, which a snapshot
    /// names values by after `Networked` and Transform (`wire::dictionary`): a server's, only ever
    /// added to, or those a player was told.
    keys: Vec<u64>,
    /// How many of the keys a server told its players.
    keys_told: usize,
    /// The server's step the newest snapshot a player read is of: after which of its fixed steps
    /// the server compared. 0 for none.
    step: u64,
    /// Whether a player read a snapshot of a newer step than it was last asked of
    /// ([`Replication::heard`]).
    step_new: bool,
    /// The server's values of each copy this player predicts as of [`Session::step`], as every
    /// snapshot read says, by the copy's number: what its prediction is checked against, and put
    /// back to where it is wrong, rather than written as they arrive.
    heard: HashMap<u64, Values>,

    /// A spawn ahead asked for, until the C# says which entity it made for it.
    asked: Option<ahead::Asked>,
    /// A server's instances spawned ahead and not built yet, each with its mark.
    marking: Vec<(Entity, NetAhead)>,
    /// A player's instances spawned ahead that are not the server's copies yet.
    stand_ins: Vec<ahead::StandIn>,
    /// How many stand-ins a player made: what the next is numbered by.
    stand_ins_made: u64,
    /// The stand-ins that became the server's copies since this was last asked: each one's number
    /// as a stand-in, and the server's.
    adopted: Vec<(u64, u64)>,
}

/// A server's entities copied, as they are now: each one's number, where it comes from, and its
/// values; and when, in seconds of the server's clock, after which of its fixed steps.
pub(super) struct Gathered {
    entities: Vec<(u64, Origin, Values)>,
    now: f64,
    step: u64,
}

/// What is copied, and what each side keeps of it while it plays.
#[derive(Default)]
pub(super) struct Replication {
    copied: Vec<Copied>,
    session: Session,
}

impl Replication {
    /// Copies `component`, under `key`, from now on, its fields naming an entity at the byte
    /// offsets `entities`, to every player, or where `prediction_only` to the player that predicts
    /// the entity alone; with a `key` of 0, no longer. Registered again, it is copied as it now
    /// says.
    pub(super) fn copy(
        &mut self,
        world: &World,
        component: ComponentId,
        key: u64,
        entities: Vec<usize>,
        prediction_only: bool,
    ) {
        self.copied.retain(|existing| existing.id != component);
        if key == 0 {
            return;
        }
        if let Some(info) = world.components().get_info(component) {
            let size = info.layout().size();
            let entities = entities.into_iter().filter(|at| at + 8 <= size).collect();
            self.copied.push(Copied { key, id: component, size, entities, prediction_only });
        }
    }

    /// The keys of the components copied only to the player that predicts an entity: what a
    /// prediction is not checked by.
    pub(super) fn prediction_only(&self) -> Vec<u64> {
        self.copied
            .iter()
            .filter(|copied| copied.prediction_only)
            .map(|copied| copied.key)
            .collect()
    }

    /// The entity of this copy of the game that the server's number `id` names: a server's own, or
    /// a player's copy once built; none for 0, or for one not copied.
    pub(super) fn entity_of(&self, id: u64) -> Option<Entity> {
        let session = &self.session;
        session.entities.get(&id).or_else(|| session.live.get(&id)).copied()
    }

    /// The moment of the server a player's copies were last shown at: the number of one of its
    /// steps and how far toward the next; none before its first snapshot. See [`super::rewind`].
    pub(super) fn shown(&self) -> Option<f64> {
        self.session.shown
    }

    /// The Transform a server copies of its entity `id` where it is not the entity's own: the
    /// newest its owner sent of one a player moves.
    pub(super) fn sent_of(&self, id: u64) -> Option<Transform> {
        self.session.newest.get(&id).copied()
    }

    /// Forgets the session: what was sent, built and waiting.
    pub(super) fn end(&mut self) {
        self.session = Session::default();
    }

    /// Gives `entity` to `owner` as the server next compares, or as it is built.
    pub(super) fn own(&mut self, entity: Entity, owner: u64) {
        self.session.owners.retain(|(already, _)| *already != entity);
        self.session.owners.push((entity, owner));
    }

    /// Whether a server is to compare now, `now` by the network's clock: [`RATE`] times a second at
    /// most.
    pub(super) fn due(&mut self, now: Duration) -> bool {
        let due = self
            .session
            .compared
            .is_none_or(|compared| (now - compared).as_secs_f64() >= 1.0 / RATE - 1e-4);
        if due {
            self.session.compared = Some(now);
        }
        due
    }

    /// A server's look at what it copies, `now` by the network's clock and after its fixed step
    /// `step`: each entity as it is now, one a player predicts as that step left it
    /// ([`Self::keep_stepped`]), and what every player that has the rest is to be told
    /// reliably - the places whose entities it despawned since, and the scenes it has, where they
    /// changed - empty where there is nothing.
    pub(super) fn gather(
        &mut self,
        world: &mut World,
        now: Duration,
        step: u64,
    ) -> (Gathered, Vec<u8>) {
        let session = &mut self.session;
        session.owners.retain(|&(entity, owner)| {
            if let Some(mut networked) = world.get_mut::<Networked>(entity) {
                networked.owner = owner;
                return false;
            }
            // Kept while the entity is still to be built too: an instance of a prefab that is
            // loading has its id reserved, not spawned, until the prefab loads (`crate::command`,
            // `reserve`). Forgotten once the id names nothing.
            world.entities().get(entity).is_ok()
        });
        // The same for an instance spawned ahead, marked as it is built.
        session.marking.retain(|(entity, _)| world.entities().get(*entity).is_ok());

        // Every networked entity numbered first, so one under another is found by that one's.
        let mut numbered: Vec<Mut<Networked>> = Vec::new();
        for networked in world.query::<&mut Networked>().iter_mut(world) {
            numbered.push(networked);
        }
        for networked in &mut numbered {
            if networked.id == 0 {
                session.next_id += 1;
                networked.id = session.next_id;
            } else {
                session.next_id = session.next_id.max(networked.id);
            }
        }
        drop(numbered);

        let mut origins: Vec<(Entity, Origin)> = world
            .query_filtered::<(Entity, &NetPrefab), With<Networked>>()
            .iter(world)
            .map(|(entity, prefab)| (entity, Origin::of(Kind::Prefab, prefab.0)))
            .collect();
        origins.extend(identify(world));

        let mut found: Vec<(Entity, Networked, Origin)> = Vec::with_capacity(origins.len());
        for (entity, mut origin) in origins {
            let Some(&networked) = world.get::<Networked>(entity) else {
                continue;
            };
            // Its mark goes while it is its spawner's: given to another, it is no stand-in of theirs.
            origin.ahead = world
                .get::<NetAhead>(entity)
                .filter(|ahead| ahead.owner == networked.owner)
                .map(|ahead| ahead.made);
            found.push((entity, networked, origin));
            session.entities.insert(networked.id, entity);
        }
        // A place with an entity again - its scene loaded again - is no longer gone.
        for (_, _, origin) in &found {
            session.gone.remove(origin);
        }

        let mut entities = Vec::with_capacity(found.len());
        for (entity, networked, origin) in found {
            let stepped = self.session.stepped.get(&networked.id).filter(|_| predicted(networked));
            let mut values = match stepped {
                // As its step left it, whose it is now.
                Some(stepped) => {
                    let mut values = stepped.clone();
                    if let Some(value) = values.iter_mut().find(|(key, _)| *key == NETWORKED_KEY) {
                        value.1 = networked_bytes(networked);
                    }
                    values
                }
                None => self.copied_values(world, entity, networked),
            };
            // An entity a player moves is copied where its owner has it now, not where the server
            // shows it, a little behind.
            if let Some(newest) = self.session.newest.get(&networked.id)
                && let Some(value) = values.iter_mut().find(|(key, _)| *key == TRANSFORM_KEY)
            {
                value.1 = transform_bytes(newest);
            }
            entities.push((networked.id, origin, values));
        }

        let session = &mut self.session;
        let seen: HashSet<u64> = entities.iter().map(|(id, _, _)| *id).collect();
        session.entities.retain(|id, _| seen.contains(id));
        let mut told = Vec::new();
        let gone = &mut session.gone;
        // A place emptied stays so for every player: told as well as its entity despawned, for a
        // player whose snapshots of the entity were lost has its own there. A part of an entity
        // despawned whole goes with it, and is no place emptied.
        session.present.retain(|id, origin| {
            let kept = seen.contains(id);
            let emptied = match origin.kind {
                Kind::Prefab => false,
                Kind::Scene => true,
                Kind::Under => seen.contains(&origin.key[0]),
            };
            if !kept && emptied && gone.insert(*origin) {
                put_gone(&mut told, *origin);
            }
            kept
        });
        gone.retain(|place| place.kind != Kind::Under || seen.contains(&place.key[0]));
        for (id, origin, _) in &entities {
            session.present.insert(*id, *origin);
        }

        let scenes = loaded_scenes(world);
        if scenes != session.scenes {
            put_scenes(&mut told, &scenes);
            session.scenes = scenes;
        }
        for copied in &self.copied {
            if !session.keys.contains(&copied.key) {
                session.keys.push(copied.key);
            }
        }
        if session.keys.len() > session.keys_told {
            put_keys(&mut told, &session.keys);
            session.keys_told = session.keys.len();
        }
        (Gathered { entities, now: now.as_secs_f64(), step }, told)
    }

    /// What a player that joins is told reliably first: the places whose entities the server
    /// despawned, and the scenes it has; empty where there are none.
    pub(super) fn welcome(&self) -> Vec<u8> {
        let mut message = Vec::new();
        for &place in &self.session.gone {
            put_gone(&mut message, place);
        }
        if !self.session.scenes.is_empty() {
            put_scenes(&mut message, &self.session.scenes);
        }
        if !self.session.keys.is_empty() {
            put_keys(&mut message, &self.session.keys);
        }
        message
    }

    /// The players a server copies to, of `connected`: those it had, and those that joined, each
    /// with nothing yet. Those that left are forgotten.
    pub(super) fn audience(&mut self, connected: &[ClientId]) -> (Vec<ClientId>, Vec<ClientId>) {
        let views = &mut self.session.views;
        views.retain(|player, _| connected.contains(player));
        let mut joined = Vec::new();
        let mut have = Vec::new();
        for &player in connected {
            match views.entry(player) {
                Entry::Occupied(_) => have.push(player),
                Entry::Vacant(vacant) => {
                    vacant.insert(View::default());
                    joined.push(player);
                }
            }
        }
        (have, joined)
    }

    /// The snapshot for `player` of what `gathered` says: each entity it lacks whole, what differs
    /// of each it has, what was taken away, and again whatever the server sent it that it has not
    /// said it read; empty where there is nothing to say.
    pub(super) fn snapshot(&mut self, player: ClientId, gathered: &Gathered) -> Vec<u8> {
        let only = self.prediction_only();
        let Some(view) = self.session.views.get_mut(&player) else {
            return Vec::new();
        };
        let mut spawning = HashSet::new();
        let mut touched = HashSet::new();
        let mut despawning = HashSet::new();
        if let Some((_, carried)) = view.flight.back() {
            for carried in carried {
                match carried {
                    Carried::Spawned(id, _, _) => {
                        spawning.insert(*id);
                    }
                    Carried::Changed(id, values) => {
                        touched.extend(values.iter().map(|(key, _)| (*id, *key)));
                    }
                    Carried::Removed(id, key) => {
                        touched.insert((*id, *key));
                    }
                    Carried::Despawned(id) => {
                        despawning.insert(*id);
                    }
                }
            }
        }

        // What is on its way goes again, as the player may have read it: `must`. What is new
        // waits where there is no room for it, by entity: `fresh`.
        let mut must = Vec::new();
        let mut fresh: HashMap<u64, Vec<Carried>> = HashMap::new();
        // What the player had that only the player predicting an entity is sent, of one it no
        // longer predicts: not taken away, as the server has it still, but forgotten, so it is
        // sent again should the player predict the entity again.
        let mut unsent: Vec<(u64, u64)> = Vec::new();
        for (id, origin, values) in &gathered.entities {
            let predicts = networked_of(values).is_some_and(|n| n.predicted_by(player));
            let values: Cow<Values> = if predicts || only.is_empty() {
                Cow::Borrowed(values)
            } else {
                Cow::Owned(values.iter().filter(|(key, _)| !only.contains(key)).cloned().collect())
            };
            let values: &Values = &values;
            let Some((_, known)) = view.known.get(id) else {
                let spawned = Carried::Spawned(*id, *origin, values.clone());
                if spawning.contains(id) {
                    must.push(spawned);
                } else {
                    fresh.entry(*id).or_default().push(spawned);
                }
                continue;
            };
            let (again, new): (Values, Values) = values
                .iter()
                .filter(|(key, bytes)| {
                    touched.contains(&(*id, *key))
                        || known
                            .iter()
                            .find(|(had, _)| had == key)
                            .is_none_or(|(_, was)| was != bytes)
                })
                .cloned()
                .partition(|(key, _)| touched.contains(&(*id, *key)));
            if !again.is_empty() {
                must.push(Carried::Changed(*id, again));
            }
            if !new.is_empty() {
                fresh.entry(*id).or_default().push(Carried::Changed(*id, new));
            }
            for (key, _) in known {
                if !values.iter().any(|(has, _)| has == key) {
                    if !predicts && only.contains(key) {
                        unsent.push((*id, *key));
                        continue;
                    }
                    let removed = Carried::Removed(*id, *key);
                    if touched.contains(&(*id, *key)) {
                        must.push(removed);
                    } else {
                        fresh.entry(*id).or_default().push(removed);
                    }
                }
            }
        }
        for (id, key) in unsent {
            if let Some((_, known)) = view.known.get_mut(&id) {
                known.retain(|(has, _)| *has != key);
            }
        }
        let present: HashSet<u64> = gathered.entities.iter().map(|(id, _, _)| *id).collect();
        for &id in view.known.keys().filter(|id| !present.contains(id)) {
            if despawning.contains(&id) {
                must.push(Carried::Despawned(id));
            } else {
                fresh.entry(id).or_default().push(Carried::Despawned(id));
            }
        }
        // Spawned and gone before the player said it had it: it may have it.
        for &id in
            spawning.iter().filter(|id| !present.contains(id) && !view.known.contains_key(id))
        {
            must.push(Carried::Despawned(id));
        }

        // The rest of the room for what is new, the entities that waited longest first, and those
        // that do not fit wait for the next snapshot. An entity is sent whole or not at all, and one
        // larger than the room still goes where nothing else does.
        let keys = wire::dictionary(&self.session.keys);
        let mut room = BUDGET * 8;
        room = room.saturating_sub(must.iter().map(|carried| wire::cost(&keys, carried)).sum());
        let mut waiting: Vec<(u64, u32, Vec<Carried>, usize)> = fresh
            .into_iter()
            .map(|(id, carried)| {
                let waited = view.waiting.get(&id).copied().unwrap_or(0) + 1;
                let cost = carried.iter().map(|carried| wire::cost(&keys, carried)).sum();
                (id, waited, carried, cost)
            })
            .collect();
        // What the player predicts or spawned ahead first, whatever waited longer: a prediction is
        // checked against each snapshot as a whole, so one that left it out would be wrong of it,
        // and a stand-in a snapshot of its step leaves out is taken for one never made.
        let mut predicts = false;
        let first: HashSet<u64> = gathered
            .entities
            .iter()
            .filter(|(_, origin, values)| {
                networked_of(values).is_some_and(|n| {
                    predicts |= n.predicted_by(player);
                    n.predicted_by(player) || (origin.ahead.is_some() && n.owner == player)
                })
            })
            .map(|(id, _, _)| *id)
            .collect();
        waiting.sort_unstable_by(|a, b| {
            let later = |id: &u64| !first.contains(id);
            later(&a.0).cmp(&later(&b.0)).then(b.1.cmp(&a.1)).then(a.0.cmp(&b.0))
        });
        let mut carried = must;
        let mut still = HashMap::new();
        for (id, waited, entries, cost) in waiting {
            if cost <= room || carried.is_empty() {
                room = room.saturating_sub(cost);
                carried.extend(entries);
            } else {
                still.insert(id, waited);
            }
        }
        view.waiting = still;
        // A player that predicts is sent one each time, changed or not: that nothing changed on
        // the server is what tells it a step it predicted moving was wrong.
        if carried.is_empty() && !predicts {
            return Vec::new();
        }

        view.sent += 1;
        let message = wire::snapshot(view.sent, gathered.now, gathered.step, &keys, &carried);
        view.flight.push_back((view.sent, carried));
        if view.flight.len() > FLIGHT {
            view.flight.pop_front();
        }
        message
    }

    /// `player` read the snapshot numbered `number`: it has what that snapshot carried, which
    /// carried again what those before it did, so the server forgets those.
    fn read_by(&mut self, player: ClientId, number: u64) {
        let Some(view) = self.session.views.get_mut(&player) else {
            return;
        };
        if number <= view.read {
            return;
        }
        let Some(at) = view.flight.iter().position(|(sent, _)| *sent == number) else {
            return;
        };
        let Some((_, carried)) = view.flight.drain(..=at).next_back() else {
            return;
        };
        view.read = number;
        for carried in carried {
            match carried {
                Carried::Spawned(id, origin, values) => {
                    view.known.insert(id, (origin, values));
                }
                Carried::Changed(id, values) => {
                    if let Some((_, known)) = view.known.get_mut(&id) {
                        merge(known, values);
                    }
                }
                Carried::Removed(id, key) => {
                    if let Some((_, known)) = view.known.get_mut(&id) {
                        known.retain(|(has, _)| *has != key);
                    }
                }
                Carried::Despawned(id) => {
                    view.known.remove(&id);
                }
            }
        }
    }

    /// Keeps a message that arrived for a player on the reliable channel, to read into the world
    /// next.
    pub(super) fn arrived(&mut self, message: abyss_net::Bytes) {
        self.session.arrived.push(message);
    }

    /// Keeps a snapshot that arrived for a player, to read into the world next.
    pub(super) fn snapshot_arrived(&mut self, message: abyss_net::Bytes) {
        self.session.snapshots.push(message);
    }

    /// A player's reading, `now` by the network's clock: what arrived written into the world, the
    /// entities to build or despawn told the C# in `batch`, and each copy moved on.
    pub(super) fn read(&mut self, world: &mut World, batch: &mut Vec<u8>, now: Duration, me: u64) {
        self.session.me = me;
        for message in std::mem::take(&mut self.session.arrived) {
            self.told(batch, &message);
        }
        let keys = wire::dictionary(&self.session.keys);
        for message in std::mem::take(&mut self.session.snapshots) {
            // One naming keys not told yet is read once they are: the server sends it again.
            let Some(snapshot) = wire::snapshot_of(&message, &keys) else {
                continue;
            };
            // The channel reads only the newest; one older still is of a session before.
            if snapshot.number <= self.session.read {
                continue;
            }
            self.session.read = snapshot.number;
            self.session.unsaid = true;
            self.clock(snapshot.time, now);
            self.session.moments.read(snapshot.time, snapshot.step);
            if snapshot.step > self.session.step {
                self.session.step = snapshot.step;
                self.session.step_new = true;
            }
            self.apply(world, batch, snapshot.carried);
        }
        self.unmade(batch);

        for (&id, pending) in &mut self.session.pending {
            if pending.told {
                continue;
            }
            pending.told = true;
            let (position, rotation) = placement(&pending.values);
            batch.push(super::SPAWN);
            batch.extend_from_slice(&id.to_le_bytes());
            batch.extend_from_slice(&pending.origin.key[0].to_le_bytes());
            batch.extend_from_slice(&pending.origin.key[1].to_le_bytes());
            for number in position.to_array().into_iter().chain(rotation.to_array()) {
                batch.extend_from_slice(&number.to_le_bytes());
            }
        }

        self.build(world);
        self.resolve(world);
        self.bury(world, batch);
        self.smooth(world, now);
    }

    /// Reads what arrived on the reliable channel: the scenes the server has, told the C# in `batch`,
    /// the places whose entities it despawned, and the session's component keys.
    fn told(&mut self, batch: &mut Vec<u8>, message: &[u8]) {
        let mut reader = Reader(message);
        while let Some(kind) = reader.byte() {
            match kind {
                SCENES => {
                    let Some(count) = reader.word() else {
                        break;
                    };
                    let mut told = Vec::with_capacity(count.min(64) as usize);
                    for _ in 0..count {
                        let Some(path) = reader.message() else {
                            break;
                        };
                        told.push(path.to_vec());
                    }
                    let mut entry = Vec::new();
                    entry.extend_from_slice(&(told.len() as u32).to_le_bytes());
                    for path in &told {
                        entry.extend_from_slice(&(path.len() as u32).to_le_bytes());
                        entry.extend_from_slice(path);
                    }
                    batch.push(super::SCENES_TOLD);
                    batch.extend_from_slice(&(entry.len() as u32).to_le_bytes());
                    batch.extend_from_slice(&entry);
                }
                GONE => {
                    let (Some(kind), Some(above), Some(place)) =
                        (reader.byte(), reader.number(), reader.number())
                    else {
                        break;
                    };
                    let kind = if kind == UNDER { Kind::Under } else { Kind::Scene };
                    self.session.gone.insert(Origin::of(kind, [above, place]));
                }
                KEYS => {
                    let Some(count) = reader.word() else {
                        break;
                    };
                    let keys: Option<Vec<u64>> = (0..count).map(|_| reader.number()).collect();
                    let Some(keys) = keys else {
                        break;
                    };
                    // Only ever added to: an older list is a part of this one.
                    if keys.len() > self.session.keys.len() {
                        self.session.keys = keys;
                    }
                }
                _ => break,
            }
        }
    }

    /// Reads what a snapshot carried into the world, the entities to despawn told the C# in
    /// `batch`.
    fn apply(&mut self, world: &mut World, batch: &mut Vec<u8>, carried: Vec<Carried>) {
        let mut dying = Vec::new();
        for carried in carried {
            match carried {
                Carried::Spawned(id, origin, values) => {
                    // Sent again until the player says it read it: every value it has, so one it
                    // lacks now is taken away. Not one copied for prediction only, of an entity
                    // this player does not predict: the server sends it none of those, so its copy
                    // keeps what its prefab gave it.
                    if let Some(&entity) = self.session.live.get(&id) {
                        let predicts =
                            networked_of(&values).is_some_and(|n| n.predicted_by(self.session.me));
                        let lacking: Vec<u64> = self
                            .copied
                            .iter()
                            .filter(|copied| predicts || !copied.prediction_only)
                            .map(|copied| copied.key)
                            .filter(|key| !values.iter().any(|(has, _)| has == key))
                            .collect();
                        for key in lacking {
                            self.remove(world, entity, key);
                        }
                        self.take(world, id, entity, values);
                    } else if let Some(pending) = self.session.pending.get_mut(&id) {
                        pending.values = values;
                    } else if let Some(stand_in) = self.stand_in_of(&origin, &values) {
                        self.adopt(world, id, origin, stand_in, values);
                    } else {
                        // One placed in a scene, or a part of a copy, is the player's own, never
                        // built for it.
                        let own = origin.kind != Kind::Prefab;
                        if own {
                            self.session.gone.remove(&origin);
                        }
                        let pending = Pending { origin, entity: None, told: own, values };
                        self.session.pending.insert(id, pending);
                    }
                }
                Carried::Changed(id, values) => {
                    if let Some(&entity) = self.session.live.get(&id) {
                        self.take(world, id, entity, values);
                    } else if let Some(pending) = self.session.pending.get_mut(&id) {
                        merge(&mut pending.values, values);
                    }
                }
                Carried::Removed(id, key) => {
                    if let Some(&entity) = self.session.live.get(&id) {
                        self.remove(world, entity, key);
                        if let Some(heard) = self.session.heard.get_mut(&id) {
                            heard.retain(|(has, _)| *has != key);
                        }
                    } else if let Some(pending) = self.session.pending.get_mut(&id) {
                        pending.values.retain(|(has, _)| *has != key);
                    }
                }
                Carried::Despawned(id) => {
                    self.session.samples.remove(&id);
                    self.session.heard.remove(&id);
                    let gone = match self.session.live.remove(&id) {
                        Some(entity) => Some(entity),
                        None => match self.session.pending.remove(&id) {
                            // Its own, not found yet - its scene not loaded, or the copy it is a
                            // part of not built: despawned once it is.
                            Some(Pending { origin, entity: None, .. })
                                if origin.kind != Kind::Prefab =>
                            {
                                self.session.gone.insert(origin);
                                None
                            }
                            Some(pending) => pending.entity,
                            None => None,
                        },
                    };
                    dying.extend(gone);
                }
            }
        }

        // A part of an entity despawned whole goes with it, and one gone already is not told.
        for &entity in &dying {
            let whole_goes = ancestors(world, entity).any(|above| dying.contains(&above));
            if !whole_goes && world.get_entity(entity).is_ok() {
                batch.push(super::DESPAWN);
                batch.extend_from_slice(&entity.to_bits().to_le_bytes());
            }
        }
    }

    /// Tells the C# to despawn this player's own entity at each place whose entity the server
    /// despawned, once its scene or the copy it is a part of has it.
    fn bury(&mut self, world: &mut World, batch: &mut Vec<u8>) {
        if self.session.gone.is_empty() {
            return;
        }
        for (entity, origin) in identify(world) {
            let built = self.session.live.values().any(|&live| live == entity);
            if !built && self.session.gone.contains(&origin) {
                batch.push(super::DESPAWN);
                batch.extend_from_slice(&entity.to_bits().to_le_bytes());
            }
        }
    }

    /// Writes again each value that named an entity not built then, now that it may be.
    fn resolve(&mut self, world: &mut World) {
        if self.session.unresolved.is_empty() {
            return;
        }
        for ((entity, key), bytes) in std::mem::take(&mut self.session.unresolved) {
            self.write(world, entity, &[(key, bytes)]);
        }
    }

    /// The server's time is `stamp` for what follows, which arrived `now` by this player's clock.
    fn clock(&mut self, stamp: f64, now: Duration) {
        let seen = now.as_secs_f64() - stamp;
        self.session.offset = Some(match self.session.offset {
            // An earlier arrival than any is the truer: the others waited somewhere on the way.
            Some(offset) if seen >= offset => offset + (seen - offset) * 0.02,
            _ => seen,
        });
        self.session.stamp = stamp;
    }

    /// What changed of a copy built: its Transform kept to show in time, the rest written. A copy
    /// this player moves keeps the Transform it gave it, and one it predicts keeps what it
    /// predicted, the server's values heard to check it against.
    fn take(&mut self, world: &mut World, id: u64, entity: Entity, values: Values) {
        // Who moves it first, as that says where the rest goes.
        if let Some(networked) = values.iter().find(|(key, _)| *key == NETWORKED_KEY) {
            self.write(world, entity, std::slice::from_ref(networked));
        }
        let values = values.into_iter().filter(|(key, _)| *key != NETWORKED_KEY);
        if world.get::<Predicting>(entity).is_some() {
            if !self.session.heard.contains_key(&id) {
                // Predicted from now on: from where the server has it, not where it was shown, a
                // little behind.
                if let Some((_, newest)) =
                    self.session.samples.remove(&id).and_then(|mut samples| samples.pop_back())
                    && let Some(mut transform) = world.get_mut::<Transform>(entity)
                {
                    *transform = newest;
                }
                let state = self.state_of(world, entity);
                self.session.heard.insert(id, state);
            }
            let heard = self.session.heard.entry(id).or_default();
            merge(heard, values.collect());
            return;
        }
        let mut values: Values = values.collect();
        if let Some(mut heard) = self.session.heard.remove(&id) {
            // Predicted no longer: where the server has it, as what it heard last says and what
            // came now changes, since what did not change since is not sent again.
            merge(&mut heard, values);
            values = heard;
        }
        let moved_here = self.moves_here(world, entity);
        let mut rest = Values::with_capacity(values.len());
        for (key, bytes) in values {
            match (key, transform_of(&bytes)) {
                (TRANSFORM_KEY, Some(_)) if moved_here => {}
                (TRANSFORM_KEY, Some(transform)) => self.sample(id, transform),
                _ => rest.push((key, bytes)),
            }
        }
        self.write(world, entity, &rest);
    }

    /// Whether this player moves its copy `entity`: it owns it, and its owner moves it.
    fn moves_here(&self, world: &World, entity: Entity) -> bool {
        let me = self.session.me;
        world.get::<Networked>(entity).is_some_and(|networked| networked.moved_by(me))
    }

    /// What a player sends the server of replication, `now` by its clock: the newest snapshot it
    /// read (`u64`), then, where it moves copies it owns, its clock (`f64`) and each copy's number
    /// and Transform. Empty where it has read nothing new and moves nothing.
    pub(super) fn moved(&mut self, world: &World, now: Duration) -> Vec<u8> {
        let mut moves: Vec<(u64, Transform)> = self
            .session
            .live
            .iter()
            .filter(|&(_, &entity)| self.moves_here(world, entity))
            .filter_map(|(&id, &entity)| Some((id, *world.get::<Transform>(entity)?)))
            .collect();
        if moves.is_empty() && !self.session.unsaid {
            return Vec::new();
        }
        self.session.unsaid = false;
        moves.sort_unstable_by_key(|(id, _)| *id);
        let moved = (!moves.is_empty()).then_some((now.as_secs_f64(), &moves[..]));
        wire::moves(self.session.read, moved)
    }

    /// Keeps what `player` sent of the entities it moves, to read into the world next.
    pub(super) fn moves_arrived(&mut self, player: ClientId, message: abyss_net::Bytes) {
        self.session.moves.push((player, message));
    }

    /// A server's reading of what players sent, `now` by its clock: the snapshot each read last,
    /// and each Transform of an entity it moves, kept where the sender owns the entity and moves it
    /// and left out elsewhere; and each such entity shown where its owner had it [`DELAY`] ago.
    pub(super) fn take_moves(&mut self, world: &mut World, now: Duration) {
        for (player, message) in std::mem::take(&mut self.session.moves) {
            let Some((read, moved)) = wire::moves_of(&message) else {
                continue;
            };
            self.read_by(player, read);
            let Some((stamp, moved)) = moved else {
                continue;
            };
            let seen = now.as_secs_f64() - stamp;
            let clock = self.session.clocks.entry(player).or_insert(seen);
            // As a player reads the server's clock: the earliest arrival is the truer.
            *clock = if seen < *clock { seen } else { *clock + (seen - *clock) * 0.02 };

            for (id, transform) in moved {
                let Some(&entity) = self.session.entities.get(&id) else {
                    continue;
                };
                let owns = world
                    .get::<Networked>(entity)
                    .is_some_and(|networked| networked.moved_by(player));
                if !owns {
                    continue;
                }
                let (from, samples) = self.session.moved.entry(id).or_default();
                if *from != player {
                    samples.clear();
                    *from = player;
                }
                samples.push_back((stamp, transform));
                if samples.len() > SAMPLES {
                    samples.pop_front();
                }
                self.session.newest.insert(id, transform);
            }
        }
        self.glide(world, now);
    }

    /// Shows each entity a player moves where its owner had it [`DELAY`] ago, between the
    /// Transforms that came; forgetting one no longer moved by the player that sent them.
    fn glide(&mut self, world: &mut World, now: Duration) {
        let Session { entities, moved, newest, clocks, .. } = &mut self.session;
        moved.retain(|id, (from, samples)| {
            let owned = entities.get(id).copied().filter(|&entity| {
                world.get::<Networked>(entity).is_some_and(|networked| networked.moved_by(*from))
            });
            let Some(entity) = owned else {
                newest.remove(id);
                return false;
            };
            let Some(clock) = clocks.get(from) else {
                return true;
            };
            let shown = now.as_secs_f64() - clock - DELAY;
            while samples.len() >= 2 && samples[1].0 <= shown {
                samples.pop_front();
            }
            let transform = between(samples, shown);
            if world.get::<Transform>(entity).is_some_and(|current| *current != transform)
                && let Some(mut current) = world.get_mut::<Transform>(entity)
            {
                *current = transform;
            }
            true
        });
    }

    /// Keeps `transform` of the copy `id`, at the server's time of what is being read.
    fn sample(&mut self, id: u64, transform: Transform) {
        let samples = self.session.samples.entry(id).or_default();
        samples.push_back((self.session.stamp, transform));
        if samples.len() > SAMPLES {
            samples.pop_front();
        }
    }

    /// Shows each copy where the server had it [`DELAY`] ago, `now` by this player's clock.
    fn smooth(&mut self, world: &mut World, now: Duration) {
        let Some(offset) = self.session.offset else {
            return;
        };
        let shown = now.as_secs_f64() - offset - DELAY;
        self.session.shown = self.session.moments.at(shown);
        let me = self.session.me;
        let Session { live, samples, .. } = &mut self.session;
        samples.retain(|id, samples| {
            let Some(&entity) = live.get(id) else {
                return false;
            };
            // A copy this player moves is where it put it.
            if world.get::<Networked>(entity).is_some_and(|networked| networked.moved_by(me)) {
                return false;
            }
            while samples.len() >= 2 && samples[1].0 <= shown {
                samples.pop_front();
            }
            let transform = between(samples, shown);
            if world.get::<Transform>(entity).is_some_and(|current| *current != transform)
                && let Some(mut current) = world.get_mut::<Transform>(entity)
            {
                *current = transform;
            }
            true
        });
    }

    /// The entity the C# made for the server's entity `id`: its values are written as it is built.
    pub(super) fn bind(&mut self, world: &mut World, id: u64, entity: Entity) {
        if let Some(pending) = self.session.pending.get_mut(&id) {
            pending.entity = Some(entity);
            self.build(world);
            self.resolve(world);
        }
    }

    /// Writes the values of each entity the C# made that has been built since, and of each placed
    /// in a scene that the player's scenes have now.
    fn build(&mut self, world: &mut World) {
        if self
            .session
            .pending
            .values()
            .any(|pending| pending.origin.kind != Kind::Prefab && pending.entity.is_none())
        {
            let places: HashMap<Origin, Entity> =
                identify(world).into_iter().map(|(entity, origin)| (origin, entity)).collect();
            for pending in self.session.pending.values_mut() {
                if pending.origin.kind != Kind::Prefab && pending.entity.is_none() {
                    pending.entity = places.get(&pending.origin).copied();
                }
            }
        }

        let built: Vec<u64> = self
            .session
            .pending
            .iter()
            .filter_map(|(&id, pending)| {
                // An instance is built with its top's components, `Networked` among them; until
                // then its entity is only reserved, which the world does not have yet.
                world.get::<Networked>(pending.entity?).is_some().then_some(id)
            })
            .collect();
        for id in built {
            if let Some(Pending { entity: Some(entity), values, .. }) =
                self.session.pending.remove(&id)
            {
                self.write(world, entity, &values);
                self.session.live.insert(id, entity);
                if world.get::<Predicting>(entity).is_some() {
                    let heard = values.into_iter().filter(|(key, _)| *key != NETWORKED_KEY);
                    self.session.heard.insert(id, heard.collect());
                } else if let Some(transform) = placement_of(&values) {
                    self.sample(id, transform);
                }
            }
        }
    }

    /// The server's step the newest snapshot read is of, where one of a newer step than when this
    /// was last asked was read since: what a player's prediction is checked against.
    pub(super) fn heard(&mut self) -> Option<u64> {
        std::mem::take(&mut self.session.step_new).then_some(self.session.step)
    }

    /// The server's values of the copy `id` this player predicts, as of [`Self::heard`]'s step:
    /// its Transform and each component copied, as they cross.
    pub(super) fn heard_of(&self, id: u64) -> Option<&Values> {
        self.session.heard.get(&id)
    }

    /// The copies this player predicts, by the server's numbers, in their order, and after them its
    /// stand-ins it predicts, by their own ([`ahead`]).
    pub(super) fn predicted(&self, world: &World) -> Vec<(u64, Entity)> {
        let session = &self.session;
        let stand_ins = session.stand_ins.iter().map(|stand_in| (stand_in.number, stand_in.entity));
        let mut predicted: Vec<(u64, Entity)> = session
            .live
            .iter()
            .map(|(&id, &entity)| (id, entity))
            .chain(stand_ins)
            .filter(|&(_, entity)| world.get::<Predicting>(entity).is_some())
            .collect();
        predicted.sort_unstable_by_key(|(id, _)| *id);
        predicted
    }

    /// What a copy is of what crosses, as it is here now: its Transform and each component copied,
    /// as they cross. What a player keeps of a copy it predicts, to check against the server's.
    pub(super) fn state_of(&self, world: &World, entity: Entity) -> Values {
        let networked = world.get::<Networked>(entity).copied().unwrap_or_default();
        let mut values = self.copied_values(world, entity, networked);
        values.retain(|(key, _)| *key != NETWORKED_KEY);
        values
    }

    /// Keeps, on a server, each entity a player predicts as the fixed step just taken left it: what
    /// is sent of it until the next step ends, rather than what the frame drew since - a body drawn
    /// between two steps - which the player's own of the step would never be.
    pub(super) fn keep_stepped(&mut self, world: &mut World) {
        let found: Vec<(Entity, Networked)> = world
            .query::<(Entity, &Networked)>()
            .iter(world)
            .filter(|&(_, &networked)| networked.id != 0 && predicted(networked))
            .map(|(entity, &networked)| (entity, networked))
            .collect();
        self.session.stepped.clear();
        for (entity, networked) in found {
            let values = self.copied_values(world, entity, networked);
            self.session.stepped.insert(networked.id, values);
        }
    }

    /// Writes `values` - a copy's state, as [`Self::state_of`] gives it - on the copy `entity`.
    pub(super) fn restore(&mut self, world: &mut World, entity: Entity, values: &Values) {
        self.write(world, entity, values);
    }

    /// Each value copied of an entity of a server's: its `Networked`, its Transform, and each
    /// component copied that it has.
    fn copied_values(&self, world: &World, entity: Entity, networked: Networked) -> Values {
        let mut values = Vec::with_capacity(2 + self.copied.len());
        values.push((NETWORKED_KEY, networked_bytes(networked)));

        let found = world.entity(entity);
        if let Some(transform) = found.get::<Transform>() {
            values.push((TRANSFORM_KEY, transform_bytes(transform)));
        }
        for copied in &self.copied {
            if let Ok(value) = found.get_by_id(copied.id) {
                // SAFETY: the pointer is to a live value of this component, which is `size` bytes
                // long, and nothing writes to the world while `found` borrows it.
                let mut bytes =
                    unsafe { core::slice::from_raw_parts(value.as_ptr(), copied.size) }.to_vec();
                for &at in &copied.entities {
                    let named = number_at(&bytes, at).and_then(Entity::try_from_bits);
                    let id = named
                        .and_then(|named| world.get::<Networked>(named))
                        .map_or(0, |networked| networked.id);
                    bytes[at..at + 8].copy_from_slice(&id.to_le_bytes());
                }
                values.push((copied.key, bytes));
            }
        }
        values
    }

    /// Writes `values` on `entity`, each where this copy keeps its component; one of a size this
    /// copy's component is not - another build's - is left out.
    fn write(&mut self, world: &mut World, entity: Entity, values: &[(u64, Vec<u8>)]) {
        if world.get_entity(entity).is_err() {
            return;
        }
        for (key, bytes) in values {
            match *key {
                NETWORKED_KEY => {
                    let Some(networked) = networked_from(bytes) else {
                        continue;
                    };
                    let predicted = networked.predicted_by(self.session.me);
                    let mut found = world.entity_mut(entity);
                    found.insert(networked);
                    // Taken on and off as it changes alone: each moves the copy to another table.
                    if predicted && !found.contains::<Predicting>() {
                        found.insert(Predicting);
                    } else if !predicted && found.contains::<Predicting>() {
                        found.remove::<Predicting>();
                    }
                }
                TRANSFORM_KEY => {
                    let Some(transform) = transform_of(bytes) else {
                        continue;
                    };
                    match world.get_mut::<Transform>(entity) {
                        Some(mut current) => *current = transform,
                        None => {
                            world.entity_mut(entity).insert(transform);
                        }
                    }
                }
                key => {
                    let Some(copied) = self.copied.iter().find(|copied| copied.key == key) else {
                        continue;
                    };
                    if bytes.len() != copied.size {
                        continue;
                    }
                    let mut named = bytes.clone();
                    let mut unbuilt = false;
                    for &at in &copied.entities {
                        let id = number_at(bytes, at).unwrap_or(0);
                        let local = self.session.live.get(&id).map_or(0, |found| found.to_bits());
                        unbuilt |= id != 0 && local == 0;
                        named[at..at + 8].copy_from_slice(&local.to_le_bytes());
                    }
                    let (component, held) = (copied.id, (entity, key));
                    if unbuilt {
                        self.session.unresolved.insert(held, bytes.clone());
                    } else {
                        self.session.unresolved.remove(&held);
                    }
                    crate::snapshot::put_bytes(world, entity, component, &named);
                }
            }
        }
    }

    /// Takes the component under `key` off `entity`; never its `Networked` or Transform.
    fn remove(&self, world: &mut World, entity: Entity, key: u64) {
        let Some(copied) = self.copied.iter().find(|copied| copied.key == key) else {
            return;
        };
        if let Ok(mut found) = world.get_entity_mut(entity) {
            found.remove_by_id(copied.id);
        }
    }
}

/// The Transform `samples` say at the server's time `shown`: between the first two where it falls
/// between them, the first before it, the last after it.
fn between(samples: &VecDeque<(f64, Transform)>, shown: f64) -> Transform {
    let (from_time, from) = samples[0];
    let Some(&(to_time, to)) = samples.get(1) else {
        return from;
    };
    if shown <= from_time || to_time <= from_time {
        return from;
    }
    let along = (shown - from_time) / (to_time - from_time);
    if along >= 1.0 {
        // The newer itself: a lerp all the way along lands a rounding off it, past it at times,
        // and the next pair starts at it.
        return to;
    }
    let along = along as f32;
    Transform {
        translation: from.translation.lerp(to.translation, along),
        rotation: from.rotation.slerp(to.rotation, along),
        scale: from.scale.lerp(to.scale, along),
    }
}

/// Each networked entity not built as an instance's top, with where a player finds its copy: under
/// the nearest networked entity above it, by the ids of those between, or else in its scene, by the
/// ids from the scene's top down; each id the one its document gave it (`SceneEntityId`). The ids
/// on the way tell apart the parts of two instances of one prefab, whose own ids are the same. One
/// with no id somewhere on the way - added while the game plays - or under a networked entity
/// with no number yet, is left out.
fn identify(world: &mut World) -> Vec<(Entity, Origin)> {
    let Some(id_component) = world
        .components()
        .iter_registered()
        .find(|(_, info)| {
            info.name().shortname().to_string() == "SceneEntityId" && info.layout().size() == 8
        })
        .map(|(id, _)| id)
    else {
        return Vec::new();
    };
    let candidates: Vec<Entity> = world
        .query_filtered::<Entity, (With<Networked>, Without<NetPrefab>)>()
        .iter(world)
        .collect();
    candidates
        .into_iter()
        .filter_map(|entity| {
            let mut ids = Vec::new();
            let mut at = entity;
            loop {
                let found = world.entity(at);
                let value = found.get_by_id(id_component).ok()?;
                // SAFETY: the pointer is to a live value of a component 8 bytes long, which
                // nothing writes while the world is borrowed here.
                ids.push(unsafe { value.as_ptr().cast::<u64>().read_unaligned() });
                let Some(parent) = found.get::<ChildOf>().map(ChildOf::parent) else {
                    let scene = world.entity(entity).get::<InScene>()?.scene();
                    let path = &world.get::<Scene>(scene)?.path;
                    ids.reverse();
                    let key = [fnv1a(&asset_path(path)), place_key(&ids)];
                    return Some((entity, Origin::of(Kind::Scene, key)));
                };
                if let Some(above) = world.get::<Networked>(parent) {
                    if above.id == 0 {
                        return None;
                    }
                    ids.reverse();
                    let key = [above.id, place_key(&ids)];
                    return Some((entity, Origin::of(Kind::Under, key)));
                }
                at = parent;
            }
        })
        .collect()
}

/// The key of a place: the ids from the top down, FNV-1a over their bytes.
fn place_key(ids: &[u64]) -> u64 {
    ids.iter().flat_map(|id| id.to_le_bytes()).fold(0xcbf2_9ce4_8422_2325, |hash, byte| {
        (hash ^ u64::from(byte)).wrapping_mul(0x0100_0000_01b3)
    })
}

/// The entities above `entity`, nearest first.
fn ancestors(world: &World, entity: Entity) -> impl Iterator<Item = Entity> + '_ {
    std::iter::successors(world.get::<ChildOf>(entity).map(ChildOf::parent), |&above| {
        world.get::<ChildOf>(above).map(ChildOf::parent)
    })
}

/// A scene's path as every copy of the game names it: inside the project's `assets` folder, with
/// forward slashes. A game loads a scene by that path, and an editor may name it by the whole path
/// to its file.
fn asset_path(path: &str) -> String {
    let path = path.replace('\\', "/");
    match path.rfind("/assets/") {
        Some(at) => path[at + "/assets/".len()..].to_owned(),
        None => path,
    }
}

/// The scenes a world has loaded, each by its file's path inside the assets, in order: scene files
/// alone, as an interface is kept in a scene of its own too, which each copy loads itself.
fn loaded_scenes(world: &mut World) -> Vec<String> {
    let mut scenes: Vec<String> = world
        .query::<&Scene>()
        .iter(world)
        .filter(|scene| scene.path.to_ascii_lowercase().ends_with(".scene"))
        .map(|scene| asset_path(&scene.path))
        .collect();
    scenes.sort_unstable();
    scenes.dedup();
    scenes
}

/// Writes a [`GONE`] entry.
fn put_gone(message: &mut Vec<u8>, place: Origin) {
    message.push(GONE);
    message.push(if place.kind == Kind::Under { UNDER } else { IN_SCENE });
    message.extend_from_slice(&place.key[0].to_le_bytes());
    message.extend_from_slice(&place.key[1].to_le_bytes());
}

/// Writes a [`SCENES`] entry.
fn put_scenes(message: &mut Vec<u8>, scenes: &[String]) {
    message.push(SCENES);
    message.extend_from_slice(&(scenes.len() as u32).to_le_bytes());
    for path in scenes {
        message.extend_from_slice(&(path.len() as u32).to_le_bytes());
        message.extend_from_slice(path.as_bytes());
    }
}

/// FNV-1a, 64 bits, of `text`'s UTF-8: the same in every copy of the game for the same text.
fn fnv1a(text: &str) -> u64 {
    text.bytes().fold(0xcbf2_9ce4_8422_2325, |hash, byte| {
        (hash ^ u64::from(byte)).wrapping_mul(0x0100_0000_01b3)
    })
}

/// Writes a [`KEYS`] entry: the session's keys of the components copied, in order.
fn put_keys(message: &mut Vec<u8>, keys: &[u64]) {
    message.push(KEYS);
    message.extend_from_slice(&(keys.len() as u32).to_le_bytes());
    for key in keys {
        message.extend_from_slice(&key.to_le_bytes());
    }
}

/// `newer` over `values`: each value replaced, or added.
fn merge(values: &mut Values, newer: Values) {
    for (key, bytes) in newer {
        match values.iter_mut().find(|(has, _)| *has == key) {
            Some(value) => value.1 = bytes,
            None => values.push((key, bytes)),
        }
    }
}

/// Where an entity is to be built, from its Transform's value: the origin, unturned, for none.
fn placement(values: &[(u64, Vec<u8>)]) -> (Vec3, Quat) {
    placement_of(values).map_or((Vec3::ZERO, Quat::IDENTITY), |transform| {
        (transform.translation, transform.rotation)
    })
}

/// The Transform among `values`.
fn placement_of(values: &[(u64, Vec<u8>)]) -> Option<Transform> {
    values.iter().find(|(key, _)| *key == TRANSFORM_KEY).and_then(|(_, bytes)| transform_of(bytes))
}

/// The `Networked` among `values`.
fn networked_of(values: &[(u64, Vec<u8>)]) -> Option<Networked> {
    values
        .iter()
        .find(|(key, _)| *key == NETWORKED_KEY)
        .and_then(|(_, bytes)| networked_from(bytes))
}

/// The `Networked` a value of it is, as it crosses: its number, owner and movement.
fn networked_from(bytes: &[u8]) -> Option<Networked> {
    let (id, owner, movement) = (number_at(bytes, 0)?, number_at(bytes, 8)?, *bytes.get(16)?);
    Some(Networked { id, owner, movement: NetMovement::of(movement) })
}

/// A `Networked` as it crosses: what [`networked_from`] reads.
fn networked_bytes(networked: Networked) -> Vec<u8> {
    let mut bytes = Vec::with_capacity(17);
    bytes.extend_from_slice(&networked.id.to_le_bytes());
    bytes.extend_from_slice(&networked.owner.to_le_bytes());
    bytes.push(networked.movement as u8);
    bytes
}

/// Whether a player predicts an entity marked `networked`: its owner, where it has one.
fn predicted(networked: Networked) -> bool {
    networked.movement == NetMovement::Predicted && networked.owner != 0
}

fn transform_bytes(transform: &Transform) -> Vec<u8> {
    let numbers = transform
        .translation
        .to_array()
        .into_iter()
        .chain(transform.rotation.to_array())
        .chain(transform.scale.to_array());
    numbers.flat_map(f32::to_le_bytes).collect()
}

pub(super) fn transform_of(bytes: &[u8]) -> Option<Transform> {
    if bytes.len() != 40 {
        return None;
    }
    let number =
        |at: usize| f32::from_le_bytes([bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]]);
    Some(Transform {
        translation: Vec3::new(number(0), number(4), number(8)),
        rotation: Quat::from_xyzw(number(12), number(16), number(20), number(24)),
        scale: Vec3::new(number(28), number(32), number(36)),
    })
}

pub(super) fn number_at(bytes: &[u8], at: usize) -> Option<u64> {
    Some(u64::from_le_bytes(bytes.get(at..at + 8)?.try_into().ok()?))
}

pub mod ahead;
#[cfg(test)]
mod tests;
mod wire;
