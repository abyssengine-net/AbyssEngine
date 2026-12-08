//! Replication: a server's entities copied to its players, kept as the server has them.
//!
//! An entity is copied when it has [`Networked`] and was built as a prefab's instance, which
//! [`NetPrefab`] records ([`crate::world::AbyssWorld::instance_built`]): a player builds its copy of
//! the same prefab. What is copied of it is its `Networked`, its Transform, and each component the
//! game marked to be ([`Network::replicate`](super::Network::replicate)), on the instance's top
//! entity alone.
//!
//! # How it crosses
//!
//! As the server sends, at most [`RATE`] times a second, it compares each copied entity's values with
//! those it last sent and sends what changed, as one message on [`REPLICATION`](super::REPLICATION),
//! a reliable ordered channel of its own, to every player that has the rest; a player that joins is
//! sent everything first. Comparing needs nothing of the world's change ticks, which a C# system's
//! writes do not set.
//!
//! A message is entries, a kind byte each, numbers little-endian:
//!
//! | Kind | Carries |
//! | --- | --- |
//! | [`SPAWNED`] | the entity's number (`u64`), its prefab (two `u64`s), how many values (`u32`), the values |
//! | [`CHANGED`] | the entity's number, how many values, the values |
//! | [`REMOVED`] | the entity's number, the component's key (`u64`) |
//! | [`DESPAWNED`] | the entity's number |
//!
//! A value is its component's key (`u64`), its length (`u32`) and its bytes: a C# component's as
//! they are, and a Transform as ten `f32`s - translation, rotation, scale - as Bevy's layout of it
//! is the compiler's to choose.
//!
//! # On a player
//!
//! A player cannot build an instance here, as C# builds prefabs (`Prefabs.cs`), so an entity the
//! server spawned is told the C# as a [`SPAWN`](super::SPAWN) batch entry, and the C# answers with the
//! entity it made ([`Replication::bind`]). Its values are written once the instance is built - at
//! once where the prefab has loaded - and what changed in between is kept for it. An entity the
//! server despawned is told the C# as a [`DESPAWN`](super::DESPAWN) entry, which despawns it as a
//! command would, an instance not yet built among them.

use std::collections::{HashMap, HashSet};
use std::time::Duration;

use abyss_net::link::ClientId;
use bevy_ecs::component::{Component, ComponentId};
use bevy_ecs::entity::Entity;
use bevy_ecs::reflect::ReflectComponent;
use bevy_ecs::world::World;
use bevy_math::{Quat, Vec3};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use super::Reader;
use crate::engine::Transform;
use crate::layout::FieldKind;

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
}

crate::describe_layout!(Networked {
    id: FieldKind::U64 => 1,
    owner: FieldKind::U64 => 1,
});

/// The prefab an entity is an instance of, by its identity's two halves: what a player builds its
/// copy from.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub struct NetPrefab(pub [u64; 2]);

/// How many times a second, at most, a server sends what changed.
pub const RATE: f64 = 60.0;

/// An entity the server spawned, with everything copied of it.
pub const SPAWNED: u8 = 1;
/// What changed of an entity.
pub const CHANGED: u8 = 2;
/// A component an entity no longer has.
pub const REMOVED: u8 = 3;
/// An entity the server despawned.
pub const DESPAWNED: u8 = 4;

/// The key of a [`Networked`]'s value.
pub const NETWORKED_KEY: u64 = 1;
/// The key of a Transform's value.
pub const TRANSFORM_KEY: u64 = 2;

/// A component copied: the key it crosses under, the same in every copy of the game, and where it
/// is in this one.
#[derive(Clone, Copy, Debug)]
struct Copied {
    key: u64,
    id: ComponentId,
    size: usize,
}

/// An entity's values, each its component's key and bytes.
type Values = Vec<(u64, Vec<u8>)>;

/// What a server last sent of an entity.
struct Sent {
    prefab: [u64; 2],
    values: Values,
}

/// An entity the server spawned that a player has not built yet: the entity the C# made for it once
/// it says, and the values to write as it is built.
struct Pending {
    prefab: [u64; 2],
    entity: Option<Entity>,
    told: bool,
    values: Values,
}

/// What one server or player keeps while it plays.
#[derive(Default)]
struct Session {
    /// The server's number for the next entity.
    next_id: u64,
    /// What the server last sent of each entity, by its number.
    sent: HashMap<u64, Sent>,
    /// The players sent everything, who are sent what changes.
    synced: HashSet<ClientId>,
    /// Owners the server gave entities, written as the entity has its `Networked`.
    owners: Vec<(Entity, u64)>,
    /// When the server last compared, by the network's clock.
    compared: Option<Duration>,

    /// What arrived for a player, to read into the world.
    arrived: Vec<abyss_net::Bytes>,
    /// A player's entities built, by the server's numbers.
    live: HashMap<u64, Entity>,
    /// A player's entities spawned and not built yet.
    pending: HashMap<u64, Pending>,
}

/// What is copied, and what each side keeps of it while it plays.
#[derive(Default)]
pub(super) struct Replication {
    copied: Vec<Copied>,
    session: Session,
}

impl Replication {
    /// Copies `component`, under `key`, from now on; with a `key` of 0, no longer. Registered
    /// again, it is copied under the newer key.
    pub(super) fn copy(&mut self, world: &World, component: ComponentId, key: u64) {
        self.copied.retain(|existing| existing.id != component);
        if key == 0 {
            return;
        }
        if let Some(info) = world.components().get_info(component) {
            self.copied.push(Copied { key, id: component, size: info.layout().size() });
        }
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

    /// A server's comparison: what changed since it last compared, for the players that have the
    /// rest, and everything, for those that join; either empty where there is nothing to say.
    pub(super) fn compare(&mut self, world: &mut World) -> (Vec<u8>, Vec<u8>) {
        let session = &mut self.session;
        session.owners.retain(|&(entity, owner)| {
            if let Some(mut networked) = world.get_mut::<Networked>(entity) {
                networked.owner = owner;
                return false;
            }
            world.get_entity(entity).is_ok()
        });

        let mut query = world.query::<(Entity, &mut Networked, &NetPrefab)>();
        let mut found: Vec<(Entity, Networked, [u64; 2])> = Vec::new();
        for (entity, mut networked, prefab) in query.iter_mut(world) {
            if networked.id == 0 {
                session.next_id += 1;
                networked.id = session.next_id;
            } else {
                session.next_id = session.next_id.max(networked.id);
            }
            found.push((entity, *networked, prefab.0));
        }

        let mut changes = Vec::new();
        let mut seen = HashSet::with_capacity(found.len());
        for (entity, networked, prefab) in found {
            seen.insert(networked.id);
            let values = self.copied_values(world, entity, networked);
            let session = &mut self.session;
            match session.sent.get_mut(&networked.id) {
                None => {
                    spawned(&mut changes, networked.id, prefab, &values);
                    session.sent.insert(networked.id, Sent { prefab, values });
                }
                Some(sent) => {
                    let changed: Values = values
                        .iter()
                        .filter(|(key, bytes)| {
                            sent.values
                                .iter()
                                .find(|(had, _)| had == key)
                                .is_none_or(|(_, was)| was != bytes)
                        })
                        .cloned()
                        .collect();
                    if !changed.is_empty() {
                        changes.push(CHANGED);
                        changes.extend_from_slice(&networked.id.to_le_bytes());
                        put_values(&mut changes, &changed);
                    }
                    for (key, _) in &sent.values {
                        if !values.iter().any(|(has, _)| has == key) {
                            changes.push(REMOVED);
                            changes.extend_from_slice(&networked.id.to_le_bytes());
                            changes.extend_from_slice(&key.to_le_bytes());
                        }
                    }
                    sent.values = values;
                }
            }
        }

        let session = &mut self.session;
        session.sent.retain(|id, _| {
            let kept = seen.contains(id);
            if !kept {
                changes.push(DESPAWNED);
                changes.extend_from_slice(&id.to_le_bytes());
            }
            kept
        });

        let mut everything = Vec::new();
        for (id, sent) in &session.sent {
            spawned(&mut everything, *id, sent.prefab, &sent.values);
        }
        (changes, everything)
    }

    /// The players a server's changes go to, of `connected`: those sent everything already. Those
    /// that left are forgotten, and those that joined are taken as sent everything now.
    pub(super) fn audience(&mut self, connected: &[ClientId]) -> (Vec<ClientId>, Vec<ClientId>) {
        let synced = &mut self.session.synced;
        synced.retain(|player| connected.contains(player));
        let mut joined = Vec::new();
        let mut have = Vec::new();
        for &player in connected {
            if synced.insert(player) {
                joined.push(player);
            } else {
                have.push(player);
            }
        }
        (have, joined)
    }

    /// Keeps a message that arrived for a player, to read into the world next.
    pub(super) fn arrived(&mut self, message: abyss_net::Bytes) {
        self.session.arrived.push(message);
    }

    /// A player's reading: what arrived written into the world, and the entities to build or
    /// despawn told the C# in `batch`.
    pub(super) fn read(&mut self, world: &mut World, batch: &mut Vec<u8>) {
        let messages = std::mem::take(&mut self.session.arrived);
        for message in &messages {
            let mut reader = Reader(message);
            while let Some(kind) = reader.byte() {
                let Some(id) = reader.number() else {
                    break;
                };
                match kind {
                    SPAWNED => {
                        let (Some(low), Some(high)) = (reader.number(), reader.number()) else {
                            break;
                        };
                        let Some(values) = read_values(&mut reader) else {
                            break;
                        };
                        if let Some(&entity) = self.session.live.get(&id) {
                            self.write(world, entity, &values);
                        } else {
                            let pending =
                                Pending { prefab: [low, high], entity: None, told: false, values };
                            self.session.pending.insert(id, pending);
                        }
                    }
                    CHANGED => {
                        let Some(values) = read_values(&mut reader) else {
                            break;
                        };
                        if let Some(&entity) = self.session.live.get(&id) {
                            self.write(world, entity, &values);
                        } else if let Some(pending) = self.session.pending.get_mut(&id) {
                            merge(&mut pending.values, values);
                        }
                    }
                    REMOVED => {
                        let Some(key) = reader.number() else {
                            break;
                        };
                        if let Some(&entity) = self.session.live.get(&id) {
                            self.remove(world, entity, key);
                        } else if let Some(pending) = self.session.pending.get_mut(&id) {
                            pending.values.retain(|(has, _)| *has != key);
                        }
                    }
                    DESPAWNED => {
                        let gone = match self.session.live.remove(&id) {
                            Some(entity) => Some(entity),
                            None => {
                                self.session.pending.remove(&id).and_then(|pending| pending.entity)
                            }
                        };
                        if let Some(entity) = gone {
                            batch.push(super::DESPAWN);
                            batch.extend_from_slice(&entity.to_bits().to_le_bytes());
                        }
                    }
                    _ => break,
                }
            }
        }

        for (&id, pending) in &mut self.session.pending {
            if pending.told {
                continue;
            }
            pending.told = true;
            let (position, rotation) = placement(&pending.values);
            batch.push(super::SPAWN);
            batch.extend_from_slice(&id.to_le_bytes());
            batch.extend_from_slice(&pending.prefab[0].to_le_bytes());
            batch.extend_from_slice(&pending.prefab[1].to_le_bytes());
            for number in position.to_array().into_iter().chain(rotation.to_array()) {
                batch.extend_from_slice(&number.to_le_bytes());
            }
        }

        self.build(world);
    }

    /// The entity the C# made for the server's entity `id`: its values are written as it is built.
    pub(super) fn bind(&mut self, world: &mut World, id: u64, entity: Entity) {
        if let Some(pending) = self.session.pending.get_mut(&id) {
            pending.entity = Some(entity);
            self.build(world);
        }
    }

    /// Writes the values of each entity the C# made that has been built since.
    fn build(&mut self, world: &mut World) {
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
            }
        }
    }

    /// Each value copied of an entity of a server's: its `Networked`, its Transform, and each
    /// component copied that it has.
    fn copied_values(&self, world: &World, entity: Entity, networked: Networked) -> Values {
        let mut values = Vec::with_capacity(2 + self.copied.len());
        let mut mine = Vec::with_capacity(16);
        mine.extend_from_slice(&networked.id.to_le_bytes());
        mine.extend_from_slice(&networked.owner.to_le_bytes());
        values.push((NETWORKED_KEY, mine));

        let found = world.entity(entity);
        if let Some(transform) = found.get::<Transform>() {
            values.push((TRANSFORM_KEY, transform_bytes(transform)));
        }
        for copied in &self.copied {
            if let Ok(value) = found.get_by_id(copied.id) {
                // SAFETY: the pointer is to a live value of this component, which is `size` bytes
                // long, and nothing writes to the world while `found` borrows it.
                let bytes = unsafe { core::slice::from_raw_parts(value.as_ptr(), copied.size) };
                values.push((copied.key, bytes.to_vec()));
            }
        }
        values
    }

    /// Writes `values` on `entity`, each where this copy keeps its component; one of a size this
    /// copy's component is not - another build's - is left out.
    fn write(&self, world: &mut World, entity: Entity, values: &[(u64, Vec<u8>)]) {
        if world.get_entity(entity).is_err() {
            return;
        }
        for (key, bytes) in values {
            match *key {
                NETWORKED_KEY => {
                    let (Some(id), Some(owner)) = (number_at(bytes, 0), number_at(bytes, 8)) else {
                        continue;
                    };
                    world.entity_mut(entity).insert(Networked { id, owner });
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
                    if bytes.len() == copied.size {
                        crate::snapshot::put_bytes(world, entity, copied.id, bytes);
                    }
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

/// Writes a [`SPAWNED`] entry.
fn spawned(message: &mut Vec<u8>, id: u64, prefab: [u64; 2], values: &[(u64, Vec<u8>)]) {
    message.push(SPAWNED);
    message.extend_from_slice(&id.to_le_bytes());
    message.extend_from_slice(&prefab[0].to_le_bytes());
    message.extend_from_slice(&prefab[1].to_le_bytes());
    put_values(message, values);
}

fn put_values(message: &mut Vec<u8>, values: &[(u64, Vec<u8>)]) {
    message.extend_from_slice(&(values.len() as u32).to_le_bytes());
    for (key, bytes) in values {
        message.extend_from_slice(&key.to_le_bytes());
        message.extend_from_slice(&(bytes.len() as u32).to_le_bytes());
        message.extend_from_slice(bytes);
    }
}

fn read_values(reader: &mut Reader<'_>) -> Option<Values> {
    let count = reader.word()?;
    let mut values = Vec::with_capacity(count.min(64) as usize);
    for _ in 0..count {
        let key = reader.number()?;
        values.push((key, reader.message()?.to_vec()));
    }
    Some(values)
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
    values
        .iter()
        .find(|(key, _)| *key == TRANSFORM_KEY)
        .and_then(|(_, bytes)| transform_of(bytes))
        .map_or((Vec3::ZERO, Quat::IDENTITY), |transform| {
            (transform.translation, transform.rotation)
        })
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

fn transform_of(bytes: &[u8]) -> Option<Transform> {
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

fn number_at(bytes: &[u8], at: usize) -> Option<u64> {
    Some(u64::from_le_bytes(bytes.get(at..at + 8)?.try_into().ok()?))
}

#[cfg(test)]
mod tests;
