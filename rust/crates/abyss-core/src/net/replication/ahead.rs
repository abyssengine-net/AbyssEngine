//! Spawning ahead: an instance a player's press spawns - a thrown ball, a rocket, a mine put down -
//! made in that player's game at once, rather than a round trip later as the server's copy comes,
//! and made that copy as it does.
//!
//! A system the game marked predicted spawns it ([`Network::spawn`](crate::net::Network::spawn)) for
//! its owner, the same call wherever it runs. A server builds it, as ever, its owner's at once, and
//! marks it ([`NetAhead`]) with which of that player's spawns of the prefab it was ([`Made`]): the
//! step's number, which the player and its server share ([`crate::net::clock`]), and how many of the
//! prefab the player spawned in the step before it. The owner's game takes the same step with the
//! same inputs ([`crate::net::inputs`]) and builds it too: a stand-in, which it predicts as a copy of
//! its own ([`crate::net::prediction`]), kept under a number of its own past any a server gives
//! ([`STAND_IN`]). Anywhere else - another player's game, or one whose clock numbers no steps yet -
//! the spawn builds nothing, and the server's copy comes as any of its entities does.
//!
//! # Matched
//!
//! The server's copy comes with its mark while it is still its spawner's. The owner finds the
//! stand-in of the same mark and prefab, and takes it for the copy: the same entity, so nothing is
//! built again or drawn anew. What it kept of the stand-in's steps is kept of the copy from then on,
//! and the server's values are checked against it as any copy's it predicts, and put right where
//! they differ.
//!
//! # Never made
//!
//! A server sends a player what it predicts or spawned ahead before anything else that waits, so a
//! snapshot of a stand-in's step, or a later one, that comes without its copy says the server never
//! made it - the player's inputs came too late, or the server knew better - and the stand-in is
//! despawned.
//!
//! # Run again
//!
//! A correction runs the steps since the server's again. A stand-in spawned in one of them is put
//! back as it was built, out of the predicted systems' sight, until the replay's spawn of it, which
//! places it where that says rather than building another; one the replay does not spawn again is
//! despawned as the replay ends.

use bevy_ecs::entity::Entity;
use bevy_ecs::world::World;

use super::{
    Kind, Made, NetAhead, Networked, Origin, Pending, Predicting, Replication, Values, networked_of,
};

/// The first number a stand-in is kept by: one a server, numbering its entities from 1, never comes
/// to.
pub const STAND_IN: u64 = 1 << 63;

/// What a spawn ahead does in this copy of the game.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Spawn {
    /// Nothing: this is not the game of the player it is spawned for.
    Nothing,
    /// Build the instance, and say which entity it is ([`crate::net::Network::spawn_made`]).
    Make,
    /// Build nothing: a replay spawns again the stand-in it made before, to be placed where the
    /// spawn says.
    Again(Entity),
}

/// A spawn ahead asked for, waiting for the entity the C# makes for it.
pub(super) struct Asked {
    owner: u64,
    prefab: [u64; 2],
    made: Made,
}

/// An instance a player spawned ahead of its server, until the server's copy takes its place.
pub(super) struct StandIn {
    /// The number it is kept by, [`STAND_IN`] or more.
    pub(super) number: u64,
    pub(super) entity: Entity,
    prefab: [u64; 2],
    made: Made,
    /// What crosses of it as it was built; none until it is.
    born: Option<Values>,
    /// Put back as it was built, out of the predicted systems' sight, for the replay running to
    /// spawn again.
    parked: bool,
    /// Spawned again by the replay running.
    again: bool,
}

impl Replication {
    /// A server's spawn ahead of `prefab` for the player `owner`, `made` as it says: marked as it is
    /// built, once the C# says which entity it made ([`Self::spawn_made`]).
    pub(in crate::net) fn spawn_marked(&mut self, owner: u64, prefab: [u64; 2], made: Made) {
        self.session.asked = Some(Asked { owner, prefab, made });
    }

    /// This player's own spawn ahead of `prefab`, `made` as it says: the stand-in a replay spawns
    /// again; none where one is to be built, as the C# says which entity it made
    /// ([`Self::spawn_made`]).
    pub(in crate::net) fn spawn_ahead(&mut self, prefab: [u64; 2], made: Made) -> Option<Entity> {
        let session = &mut self.session;
        let parked = session.stand_ins.iter_mut().find(|stand_in| {
            stand_in.parked && !stand_in.again && stand_in.prefab == prefab && stand_in.made == made
        });
        if let Some(stand_in) = parked {
            stand_in.again = true;
            return Some(stand_in.entity);
        }
        session.asked = Some(Asked { owner: session.me, prefab, made });
        None
    }

    /// The entity the C# made for the spawn ahead last asked for: on a `server`, marked as it is
    /// built; on a player, a stand-in.
    pub(in crate::net) fn spawn_made(&mut self, entity: Entity, server: bool) {
        let session = &mut self.session;
        let Some(Asked { owner, prefab, made }) = session.asked.take() else {
            return;
        };
        if server {
            session.marking.push((entity, NetAhead { owner, made }));
            return;
        }
        let number = STAND_IN | session.stand_ins_made;
        session.stand_ins_made += 1;
        let stand_in =
            StandIn { number, entity, prefab, made, born: None, parked: false, again: false };
        session.stand_ins.push(stand_in);
    }

    /// An instance just built: one spawned ahead is its owner's at once, and marked on a server; a
    /// player's stand-in is predicted from then on, what crosses of it as built kept, to be put back
    /// for a replay to spawn it again.
    pub(in crate::net) fn built(&mut self, world: &mut World, entity: Entity) {
        let session = &mut self.session;
        if let Some(at) = session.marking.iter().position(|(marked, _)| *marked == entity) {
            let (_, ahead) = session.marking.swap_remove(at);
            if let Some(mut networked) = world.get_mut::<Networked>(entity) {
                networked.owner = ahead.owner;
                world.entity_mut(entity).insert(ahead);
            }
            return;
        }
        let me = session.me;
        let Some(at) = session.stand_ins.iter().position(|stand_in| stand_in.entity == entity)
        else {
            return;
        };
        let predicted = match world.get_mut::<Networked>(entity) {
            Some(mut networked) => {
                networked.owner = me;
                networked.predicted_by(me)
            }
            // No networked prefab: never the server's copy, so never born.
            None => return,
        };
        if predicted {
            world.entity_mut(entity).insert(Predicting);
        }
        let born = self.state_of(world, entity);
        self.session.stand_ins[at].born = Some(born);
    }

    /// The stand-in that the server's copy, which `origin` and `values` say, is of, where this
    /// player spawned it ahead: taken from the stand-ins.
    pub(super) fn stand_in_of(&mut self, origin: &Origin, values: &Values) -> Option<StandIn> {
        let made = origin.ahead?;
        let me = self.session.me;
        let mine = networked_of(values).is_some_and(|networked| networked.owner == me && me != 0);
        if origin.kind != Kind::Prefab || !mine {
            return None;
        }
        let stand_ins = &mut self.session.stand_ins;
        let at = stand_ins
            .iter()
            .position(|stand_in| stand_in.made == made && stand_in.prefab == origin.key)?;
        Some(stand_ins.remove(at))
    }

    /// Takes `stand_in` for the server's copy `id`, which `origin` and `values` say: the same
    /// entity, given the server's values as any copy that came is, what was kept of the stand-in's
    /// steps now kept of the copy ([`Self::take_adopted`]).
    pub(super) fn adopt(
        &mut self,
        world: &mut World,
        id: u64,
        origin: Origin,
        stand_in: StandIn,
        values: Values,
    ) {
        if stand_in.born.is_none() {
            // Not built yet, its prefab loading: written once built, as a copy told the C# is.
            let pending = Pending { origin, entity: Some(stand_in.entity), told: true, values };
            self.session.pending.insert(id, pending);
            return;
        }
        self.session.live.insert(id, stand_in.entity);
        self.session.adopted.push((stand_in.number, id));
        self.take(world, id, stand_in.entity, values);
    }

    /// The stand-ins that became the server's copies since this was last asked: each one's number
    /// as a stand-in, and the copy's.
    pub(in crate::net) fn take_adopted(&mut self) -> Vec<(u64, u64)> {
        std::mem::take(&mut self.session.adopted)
    }

    /// Despawns, told the C# in `batch`, each stand-in of the step the newest snapshot read is of,
    /// or of one before: the server's state of its step came without its copy, so the server never
    /// made it.
    pub(super) fn unmade(&mut self, batch: &mut Vec<u8>) {
        let step = self.session.step;
        self.session.stand_ins.retain(|stand_in| {
            let waits = stand_in.made.step > step;
            if !waits {
                batch.push(crate::net::DESPAWN);
                batch.extend_from_slice(&stand_in.entity.to_bits().to_le_bytes());
            }
            waits
        });
    }

    /// Puts back each stand-in spawned in the steps from the shared step `from` on as it was built,
    /// out of the predicted systems' sight, for the replay about to run them again to spawn again.
    pub(in crate::net) fn park(&mut self, world: &mut World, from: u64) {
        let mut born = Vec::new();
        for stand_in in &mut self.session.stand_ins {
            if stand_in.made.step >= from {
                stand_in.parked = true;
                stand_in.again = false;
                born.extend(stand_in.born.clone().map(|values| (stand_in.entity, values)));
            }
        }
        for (entity, values) in born {
            self.write(world, entity, &values);
            if let Ok(mut found) = world.get_entity_mut(entity) {
                found.remove::<Predicting>();
            }
        }
    }

    /// Gives each stand-in the replay spawned again in the step just taken back to the predicted
    /// systems.
    pub(in crate::net) fn unpark(&mut self, world: &mut World) {
        let me = self.session.me;
        for stand_in in &mut self.session.stand_ins {
            if !(stand_in.parked && stand_in.again) {
                continue;
            }
            stand_in.parked = false;
            stand_in.again = false;
            let predicted = stand_in.born.is_some()
                && world
                    .get::<Networked>(stand_in.entity)
                    .is_some_and(|networked| networked.predicted_by(me));
            if predicted {
                world.entity_mut(stand_in.entity).insert(Predicting);
            }
        }
    }

    /// Takes away each stand-in the replay that just ended did not spawn again: the entities, to
    /// despawn.
    pub(in crate::net) fn unspawned(&mut self) -> Vec<Entity> {
        let mut gone = Vec::new();
        self.session.stand_ins.retain(|stand_in| {
            if stand_in.parked {
                gone.push(stand_in.entity);
            }
            !stand_in.parked
        });
        gone
    }
}

#[cfg(test)]
mod tests;
