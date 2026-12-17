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
//! # Across the network
//!
//! Every machine numbers the steps alike: a server as it takes them, and a player as its clock says
//! ([`Clock`](super::clock::Clock)), ahead of the server by as long as its inputs take to reach it,
//! and a little more. A player keeps each step's inputs as they cross, and sends the newest with up
//! to [`SENT_STEPS`] - 1 before it, as many as fit [`MOST_SENT_BYTES`], on
//! [`STEPS`](super::STEPS): a datagram lost is made good by the next. A server keeps each player's
//! for the steps it has not taken, and at its own step of the same number writes them into the
//! entities that player owns; where a player's never came, late or lost, it takes its last again.
//!
//! Inputs cross under the numbering of the steps they were set in
//! ([`Clock::numbering`](super::clock::Clock::numbering)). Steps numbered again, back, are numbers
//! the player already sent other inputs for: a server that has a newer numbering's inputs lets go of
//! the older one's from the first step the newer one sent on, and passes over what still comes of
//! the older one, so it never takes inputs set before others it took.
//!
//! On a player's machine, an entity another player owns reads zero.
//!
//! Each step's inputs cross with how far behind it the player's screen showed the server as they
//! were set, which a server checks the player's shots by ([`super::rewind`]); where they never came,
//! the last that did says it for the step after it.
//!
//! # What is committed
//!
//! The batch C# hands over is entries, numbers little-endian: the component's number (`u32`), the
//! length (`u32`) and the bytes of the value, as long as the component is.
//!
//! # How they cross
//!
//! A step's inputs are entries: each kind's key (`u64`), the value's length (`u16`) and its bytes,
//! each field naming an entity crossing as that entity's `Networked` id, 0 for one not networked. A
//! datagram of them is the newest step's number (`u64`), the numbering of the steps (`u8`), how many
//! steps it carries (`u8`), and each step, newest first: how many steps before the newest it is
//! (`u8`), how many steps before it the player's screen showed the server, in 256ths of a step
//! (`u16`, [`UNSEEN`] for none), its length (`u16`) and its entries.

use std::collections::{BTreeMap, HashMap, VecDeque};

use abyss_net::link::ClientId;
use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;
use bevy_ecs::query::{QueryBuilder, QueryState};
use bevy_ecs::world::World;

use super::replication::{Networked, number_at};
use crate::error::{AbyssError, AbyssResult};

#[cfg(test)]
mod tests;

/// The most bytes an input may hold: a step's inputs cross to the server several times over, in
/// one datagram with the steps before, so each must be small.
pub const MOST_INPUT_BYTES: usize = 256;

/// The most steps a datagram of inputs carries: the newest, and those before it, each of which
/// crosses that many times.
pub const SENT_STEPS: usize = 8;

/// The most bytes of steps a datagram of inputs carries, past which the steps before the newest
/// are left out: one datagram's worth, with room for what the connection adds to it.
pub const MOST_SENT_BYTES: usize = 1000;

/// How many steps ahead of its own a server keeps a player's inputs: a player further ahead has a
/// clock gone wrong, which the server's next word sets again.
pub const MOST_AHEAD: u64 = 120;

/// How far behind a step a player's screen showed the server as its inputs were set, where it
/// showed none of it yet: as the inputs cross.
pub const UNSEEN: u16 = u16::MAX;

/// How far behind a step, in steps, a player's screen showed the server, as the inputs cross: in
/// 256ths of a step, [`UNSEEN`] for none, as near as fits.
#[must_use]
pub fn lag_bits(lag: Option<f64>) -> u16 {
    match lag.filter(|lag| lag.is_finite()) {
        Some(lag) => (lag * 256.0).round().clamp(0.0, f64::from(UNSEEN - 1)) as u16,
        None => UNSEEN,
    }
}

/// How far behind a step, in steps, the bits [`lag_bits`] made say a player's screen showed the
/// server; none for [`UNSEEN`].
#[must_use]
pub fn lag_of(bits: u16) -> Option<f64> {
    (bits != UNSEEN).then(|| f64::from(bits) / 256.0)
}

/// The inputs a game has, and what was last committed of them.
#[derive(Default)]
pub struct Inputs {
    kinds: Vec<Kind>,
    /// The number of the step last committed; 0 before the first.
    step: u64,
    /// The entities of a kind and the player each belongs to, none for one not networked, kept
    /// between commits so a step allocates nothing.
    held: Vec<(Entity, Option<u64>)>,
    /// A value as this copy of the game holds it, made between commits so a step allocates nothing.
    value: Vec<u8>,
    /// This player's steps' inputs as they cross, oldest first, each with its step and how far
    /// behind it the player's screen showed the server ([`lag_bits`]).
    kept: VecDeque<(u64, u16, Vec<u8>)>,
    /// The numbering of the steps last kept, as they cross.
    numbering: u8,
    /// Whether a step was kept that the server has not been sent.
    unsent: bool,
    /// What each player sent a server, by player.
    players: HashMap<ClientId, Player>,
}

/// One kind of input: a component of the game's.
struct Kind {
    /// The component.
    id: ComponentId,
    /// The key it crosses under, the same in every copy of the game.
    key: u64,
    /// Its size in bytes, which a value must be.
    size: usize,
    /// Where in its bytes each field naming an entity is.
    entities: Vec<usize>,
    /// Zeros, its size: what it reads in a step that set none.
    zero: Vec<u8>,
    /// The entities holding it and their `Networked`, as a query kept between steps.
    query: QueryState<(Entity, Option<&'static Networked>)>,
}

/// What a server has of one player's inputs.
struct Player {
    /// The inputs of the steps the server has not taken, as they crossed, by step, each with how
    /// far behind it the player's screen showed the server ([`lag_bits`]).
    ahead: BTreeMap<u64, (u16, Vec<u8>)>,
    /// The inputs of the step last taken, as they crossed: taken again for a step whose own never
    /// came.
    last: Vec<u8>,
    /// How far behind the step last taken the player's screen showed the server, as the inputs
    /// that came last said ([`lag_bits`]).
    lag: u16,
    /// The least margin the player's inputs of its newest numbering arrived with since the server
    /// last said, the newest step of those that arrived with it, and that numbering; see
    /// [`Inputs::margin`].
    margin: Option<(u64, u8, i64)>,
    /// The newest numbering of the steps the player's inputs came in; none before the first.
    numbering: Option<u8>,
}

impl Default for Player {
    fn default() -> Self {
        Self {
            ahead: BTreeMap::new(),
            last: Vec::new(),
            lag: UNSEEN,
            margin: None,
            numbering: None,
        }
    }
}

impl Player {
    /// Takes step `step`'s inputs as the last, where they came, and lets go of those before it.
    fn take(&mut self, step: u64) {
        while let Some(entry) = self.ahead.first_entry()
            && *entry.key() < step
        {
            entry.remove();
        }
        if let Some((lag, crossed)) = self.ahead.remove(&step) {
            self.last = crossed;
            self.lag = lag;
        }
    }
}

impl Inputs {
    /// Makes `component` an input, under `key`, the same in every copy of the game, its fields
    /// naming an entity at the byte offsets `entities`; with a `key` of 0, no longer.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidChoice`] for a component of more than [`MOST_INPUT_BYTES`], or one the
    /// world does not have, which is left no input.
    pub fn kind(
        &mut self,
        world: &mut World,
        component: ComponentId,
        key: u64,
        entities: Vec<usize>,
    ) -> AbyssResult<()> {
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
        let entities = entities.into_iter().filter(|at| at + 8 <= size).collect();
        let query = QueryBuilder::new(world).with_id(component).build();
        self.kinds.push(Kind { id: component, key, size, entities, zero: vec![0; size], query });
        Ok(())
    }

    /// Whether the game has any inputs.
    pub fn any(&self) -> bool {
        !self.kinds.is_empty()
    }

    /// The number of the step whose inputs were last committed; 0 before the first.
    pub fn step(&self) -> u64 {
        self.step
    }

    /// Commits step `step`'s inputs, which `batch` holds as the module's notes say: each written
    /// into its component on every entity player `me` controls, zero where the batch has none of
    /// it; on a server, each player's that crossed for the step on every entity that player owns,
    /// an entity they name found by `named`; and zero on every other entity.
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
        named: impl Fn(u64) -> Option<Entity>,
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
        for player in self.players.values_mut() {
            player.take(step);
        }
        for kind in &mut self.kinds {
            let set = entries(batch)
                .flatten()
                .find(|(component, _)| *component as usize == kind.id.index())
                .map(|(_, value)| value);
            self.held.clear();
            self.held.extend(
                kind.query
                    .iter(world)
                    .map(|(entity, networked)| (entity, networked.map(|n| n.owner))),
            );
            for &(entity, owner) in &self.held {
                let value = match owner {
                    None => set.unwrap_or(kind.zero.as_slice()),
                    Some(owner) if owner == me => set.unwrap_or(kind.zero.as_slice()),
                    Some(owner) => {
                        let crossed = self.players.get(&owner).map(|player| player.last.as_slice());
                        match crossed.and_then(|crossed| value_in(crossed, kind.key)) {
                            Some(value) if value.len() == kind.size => {
                                self.value.clear();
                                self.value.extend_from_slice(value);
                                for &at in &kind.entities {
                                    let id = number_at(&self.value, at).unwrap_or(0);
                                    let local = named(id).map_or(0, Entity::to_bits);
                                    self.value[at..at + 8].copy_from_slice(&local.to_le_bytes());
                                }
                                self.value.as_slice()
                            }
                            _ => kind.zero.as_slice(),
                        }
                    }
                };
                crate::snapshot::put_bytes(world, entity, kind.id, value);
            }
        }
        Ok(())
    }

    /// Writes the inputs `batch` holds, as committed, into `entities` alone, zero for a kind it has
    /// none of: a step's inputs again, for a replay of it ([`super::prediction`]).
    pub fn replay(&self, world: &mut World, batch: &[u8], entities: &[Entity]) {
        for kind in &self.kinds {
            let set = entries(batch)
                .flatten()
                .find(|(component, _)| *component as usize == kind.id.index())
                .map(|(_, value)| value)
                .filter(|value| value.len() == kind.size);
            let value = set.unwrap_or(kind.zero.as_slice());
            for &entity in entities {
                if world.get_entity(entity).is_ok_and(|found| found.contains_id(kind.id)) {
                    crate::snapshot::put_bytes(world, entity, kind.id, value);
                }
            }
        }
    }

    /// Keeps a player's step `step`'s inputs, which `batch` holds as committed, as they cross, to
    /// send the server: each field naming an entity as that entity's `Networked` id; with how many
    /// steps before it the player's screen showed the server, `lag`, none where it showed none of
    /// it yet; and the `numbering` of the steps it was set in. A step numbered again - its clock
    /// set back - takes the place of those numbered after it.
    pub fn keep(
        &mut self,
        world: &World,
        step: u64,
        numbering: u8,
        lag: Option<f64>,
        batch: &[u8],
    ) {
        let mut crossed = Vec::new();
        for (component, value) in entries(batch).flatten() {
            let Some(kind) = self.kinds.iter().find(|kind| kind.id.index() == component as usize)
            else {
                continue;
            };
            crossed.extend_from_slice(&kind.key.to_le_bytes());
            crossed.extend_from_slice(&(value.len() as u16).to_le_bytes());
            let at = crossed.len();
            crossed.extend_from_slice(value);
            for &offset in &kind.entities {
                let named = Entity::try_from_bits(number_at(value, offset).unwrap_or(0));
                let id = named
                    .and_then(|named| world.get::<Networked>(named))
                    .map_or(0, |networked| networked.id);
                crossed[at + offset..at + offset + 8].copy_from_slice(&id.to_le_bytes());
            }
        }
        while self.kept.back().is_some_and(|(kept, _, _)| *kept >= step) {
            self.kept.pop_back();
        }
        self.kept.push_back((step, lag_bits(lag), crossed));
        self.numbering = numbering;
        while self.kept.len() > SENT_STEPS {
            self.kept.pop_front();
        }
        self.unsent = true;
    }

    /// The datagram of inputs a player sends its server, as the module's notes say: the newest step
    /// kept, and as many before it as fit; none where nothing was kept since the last.
    pub fn steps_out(&mut self) -> Option<Vec<u8>> {
        if !std::mem::take(&mut self.unsent) {
            return None;
        }
        let &(newest, _, _) = self.kept.back()?;
        let mut datagram = Vec::with_capacity(MOST_SENT_BYTES);
        datagram.extend_from_slice(&newest.to_le_bytes());
        datagram.push(self.numbering);
        datagram.push(0);
        let mut count = 0u8;
        for (step, lag, crossed) in self.kept.iter().rev() {
            let back = newest - step;
            let fits = datagram.len() + 5 + crossed.len() <= MOST_SENT_BYTES;
            if (count > 0 && !fits) || back > u64::from(u8::MAX) {
                break;
            }
            datagram.push(back as u8);
            datagram.extend_from_slice(&lag.to_le_bytes());
            datagram.extend_from_slice(&(crossed.len() as u16).to_le_bytes());
            datagram.extend_from_slice(crossed);
            count += 1;
        }
        datagram[9] = count;
        Some(datagram)
    }

    /// Keeps what a datagram of `player`'s inputs carried, for the steps the server has not taken
    /// and no more than [`MOST_AHEAD`] past them, and how early it arrived; what is no such datagram,
    /// or one of a numbering older than one that came, is passed over. One of a newer numbering lets
    /// go of what the older kept from the oldest step it carries on: the player numbered those
    /// steps again.
    pub fn arrived(&mut self, player: ClientId, datagram: &[u8]) {
        let (Some((newest, rest)), most) = (datagram.split_first_chunk::<8>(), self.most_bytes())
        else {
            return;
        };
        let newest = u64::from_le_bytes(*newest);
        let next = self.step + 1;
        let Some((&[numbering, count], rest)) = rest.split_first_chunk::<2>() else {
            return;
        };
        let (mut whole, mut furthest) = (0, 0);
        for (back, _, _) in carried(rest, count) {
            whole += 1;
            furthest = furthest.max(back);
        }
        if whole < count {
            return;
        }

        let arrived = self.players.entry(player).or_default();
        if let Some(last) = arrived.numbering
            && numbering != last
        {
            // Counted as the player counts, wrapping: up to half the count behind the last is older.
            if (numbering.wrapping_sub(last) as i8) < 0 {
                return;
            }
            let oldest = newest.saturating_sub(u64::from(furthest));
            arrived.ahead.retain(|&step, _| step < oldest);
            arrived.margin = None;
        }
        arrived.numbering = Some(numbering);

        for (back, lag, crossed) in carried(rest, count) {
            let Some(step) = newest.checked_sub(u64::from(back)) else {
                continue;
            };
            if (next..=next + MOST_AHEAD).contains(&step) && crossed.len() <= most {
                arrived.ahead.entry(step).or_insert_with(|| (lag, crossed.to_vec()));
            }
        }
        let margin = newest as i64 - next as i64;
        if arrived.margin.is_none_or(|(_, _, least)| margin < least) {
            arrived.margin = Some((newest, numbering, margin));
        }
    }

    /// How early `player`'s inputs arrived since this was last asked: the least margin, in steps,
    /// between the step a datagram's newest inputs were for and the next the server takes, below
    /// 0 for late; and the step of the datagram it was, and the numbering of its steps. None where
    /// none arrived.
    pub fn margin(&mut self, player: ClientId) -> Option<(u64, u8, i64)> {
        self.players.get_mut(&player)?.margin.take()
    }

    /// How many steps before the step last committed `player`'s screen showed the server as it set
    /// its inputs for it, as the inputs that came last said; none where none said.
    #[must_use]
    pub fn lag(&self, player: ClientId) -> Option<f64> {
        lag_of(self.players.get(&player)?.lag)
    }

    /// Forgets `player`, which left.
    pub fn left(&mut self, player: ClientId) {
        self.players.remove(&player);
    }

    /// Forgets what crossed and what is to: the network stopped.
    pub fn end(&mut self) {
        self.players.clear();
        self.kept.clear();
        self.unsent = false;
    }

    /// The most bytes one step's inputs can cross in: every kind's value, with its key and length.
    fn most_bytes(&self) -> usize {
        self.kinds.iter().map(|kind| 10 + kind.size).sum()
    }
}

/// The value under `key` in a step's inputs as they crossed; none where it has none, or ends inside
/// an entry.
fn value_in(crossed: &[u8], key: u64) -> Option<&[u8]> {
    let mut rest = crossed;
    loop {
        let (found, after) = rest.split_first_chunk::<8>()?;
        let (length, after) = after.split_first_chunk::<2>()?;
        let length = usize::from(u16::from_le_bytes(*length));
        let value = after.get(..length)?;
        if u64::from_le_bytes(*found) == key {
            return Some(value);
        }
        rest = &after[length..];
    }
}

/// The steps a datagram of inputs carries after its header, `count` at most: each how many steps
/// before the newest it is, how far behind it the player's screen showed the server, and its inputs
/// as they crossed; fewer where the datagram ends inside one.
fn carried(mut rest: &[u8], count: u8) -> impl Iterator<Item = (u8, u16, &[u8])> {
    (0..count).map_while(move |_| {
        let (&back, after) = rest.split_first()?;
        let (lag, after) = after.split_first_chunk::<2>()?;
        let (length, after) = after.split_first_chunk::<2>()?;
        let length = usize::from(u16::from_le_bytes(*length));
        let crossed = after.get(..length)?;
        rest = &after[length..];
        Some((back, u16::from_le_bytes(*lag), crossed))
    })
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
