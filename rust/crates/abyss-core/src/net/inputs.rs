//! Inputs: what each player does with its controls, one value a fixed step.
//!
//! A game marks a component as holding a player's controls (`[NetInput]` in C#) and registers it
//! here ([`Network::input_kind`](super::Network::input_kind)). Its input systems, which run at the
//! start of each fixed step before its other fixed systems, set this player's value of it for the
//! step, and the step's values are committed as they end
//! ([`Network::commit_inputs`](super::Network::commit_inputs)): each written into its component on
//! every entity this player controls - one it owns ([`Networked::owner`]), and one not networked -
//! and zero where none was set this step, so a step never reads the step before's. The game's
//! fixed systems read them from there, as any component.
//!
//! An entity another player owns reads zero on this player's machine.
//!
//! # What is committed
//!
//! The batch C# hands over is entries, numbers little-endian: the component's number (`u32`), the
//! length (`u32`) and the bytes of the value, as long as the component is.

use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;
use bevy_ecs::query::{QueryBuilder, QueryState};
use bevy_ecs::world::World;

use super::replication::Networked;
use crate::error::{AbyssError, AbyssResult};

#[cfg(test)]
mod tests;

/// The most bytes an input may hold: a step's inputs cross to the server several times over, in
/// one datagram with the steps before, so each must be small.
pub const MOST_INPUT_BYTES: usize = 256;

/// The inputs a game has, and what was last committed of them.
#[derive(Default)]
pub struct Inputs {
    kinds: Vec<Kind>,
    /// The number of the step last committed; 0 before the first.
    step: u64,
    /// The entities of a kind and whether this player controls each, kept between commits so a
    /// step allocates nothing.
    held: Vec<(Entity, bool)>,
}

/// One kind of input: a component of the game's.
struct Kind {
    /// The component.
    id: ComponentId,
    /// Its size in bytes, which a value must be.
    size: usize,
    /// Zeros, its size: what it reads in a step that set none.
    zero: Vec<u8>,
    /// The entities holding it and their `Networked`, as a query kept between steps.
    query: QueryState<(Entity, Option<&'static Networked>)>,
}

impl Inputs {
    /// Makes `component` an input, under `key`, the same in every copy of the game; with a `key` of
    /// 0, no longer.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidChoice`] for a component of more than [`MOST_INPUT_BYTES`], or one the
    /// world does not have, which is left no input.
    pub fn kind(&mut self, world: &mut World, component: ComponentId, key: u64) -> AbyssResult<()> {
        self.kinds.retain(|existing| existing.id != component);
        if key == 0 {
            return Ok(());
        }
        let Some(info) = world.components().get_info(component) else {
            return Err(AbyssError::InvalidChoice(format!(
                "component {} is no component of this world's, so it is no input",
                component.index()
            )));
        };
        let size = info.layout().size();
        if size > MOST_INPUT_BYTES {
            return Err(AbyssError::InvalidChoice(format!(
                "an input holds at most {MOST_INPUT_BYTES} bytes, and {} holds {size}",
                info.name()
            )));
        }
        let query = QueryBuilder::new(world).with_id(component).build();
        self.kinds.push(Kind { id: component, size, zero: vec![0; size], query });
        Ok(())
    }

    /// The number of the step whose inputs were last committed; 0 before the first.
    pub fn step(&self) -> u64 {
        self.step
    }

    /// Commits step `step`'s inputs, which `batch` holds as the module's notes say: each written
    /// into its component on every entity player `me` controls, zero where the batch has none of it,
    /// and zero on every entity another player owns.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidChoice`] for a batch that ends inside an entry, or holds a value of an
    /// input of another size than the input's; nothing is written then.
    pub fn commit(
        &mut self,
        world: &mut World,
        step: u64,
        me: u64,
        batch: &[u8],
    ) -> AbyssResult<()> {
        for entry in entries(batch) {
            let (component, value) = entry?;
            if let Some(kind) = self.kinds.iter().find(|kind| kind.id.index() == component as usize)
                && value.len() != kind.size
            {
                return Err(AbyssError::InvalidChoice(format!(
                    "an input's value is {} bytes, as its component is, not {}",
                    kind.size,
                    value.len()
                )));
            }
        }

        self.step = step;
        for kind in &mut self.kinds {
            let set = entries(batch)
                .flatten()
                .find(|(component, _)| *component as usize == kind.id.index())
                .map(|(_, value)| value);
            self.held.clear();
            self.held.extend(
                kind.query
                    .iter(world)
                    .map(|(entity, networked)| (entity, networked.is_none_or(|n| n.owner == me))),
            );
            for &(entity, mine) in &self.held {
                let value = match set {
                    Some(value) if mine => value,
                    _ => &kind.zero,
                };
                crate::snapshot::put_bytes(world, entity, kind.id, value);
            }
        }
        Ok(())
    }
}

/// The entries in `batch`: each value's component number and bytes, and an error where it ends
/// inside one.
fn entries(batch: &[u8]) -> impl Iterator<Item = AbyssResult<(u32, &[u8])>> {
    let mut reader = super::Reader(batch);
    core::iter::from_fn(move || {
        if reader.0.is_empty() {
            return None;
        }
        let entry = reader.word().zip(reader.message());
        if entry.is_none() {
            reader.0 = &[];
        }
        Some(entry.ok_or_else(super::cut_short))
    })
}
