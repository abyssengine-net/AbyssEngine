//! The ids the registry gives out, and how long what they name is kept.
//!
//! # An id is 64 bits, its kind in the top byte
//!
//! **Ids are never given out twice.** A game that copies a material for every projectile it fires
//! goes through ids at the rate it fires, and an id given out again would let a number a script
//! kept from before quietly name somebody else's surface. With the serial in the low 56 bits a
//! world would have to make a million assets a second for two thousand years to run out, so the
//! counter simply counts and nothing has to be recycled, generation-stamped or checked.
//!
//! **The kind is in the top byte**, so a caller holding a number cannot pass a mesh where a
//! texture goes and have it quietly work. A kind
//! starts at one, so **zero is never an id**, and is what an empty texture slot holds - a zeroed
//! [`MaterialSpec`](super::MaterialSpec) names no textures, rather than naming the first mesh.
//!
//! # Released, and then gone
//!
//! **Each load is a hold, counted.** Two loads of one path give one id, and the world keeps it
//! until both have been released: a level that loads a mesh and a script that loads the same one
//! each let go of their own, and neither takes the other's away. [`Held::hold`] is a second load,
//! [`Held::release`] gives one back, and the id is let go of when the last is.
//!
//! The registry's handle is what keeps an id meaning something, and [`Held::release`] is the
//! world letting go of it - **not** the asset going. Bevy counts strong handles: an entity drawn
//! with a material holds one, a material using an image holds one, and the asset stays while any
//! of them does. So releasing a material a cube is drawn with leaves the cube as it was, and the
//! surface goes when the cube does. That is the same rule a Bevy game lives by, and the one a
//! level streamed out needs: the level lets go of what it loaded, and what something else still
//! uses stays.
//!
//! **The id follows the asset rather than the release.** While anything holds what a released id
//! names, the id still names it, and everything a caller can do with an id still works - which is
//! what lets an inspector show the surface of an entity whose script already let go of it. Once
//! nothing does, [`Held::retire`] drops the registry's handle and the id is refused from then on,
//! with an error saying it was released rather than that it never existed.
//!
//! **Whether anything else holds it is read off the handle itself.** A strong handle is an `Arc`
//! (bevy_asset 0.19.1, `src/handle.rs:134-141`), and every handle the engine hands to a component
//! is a clone of the registry's, so a count of one means the registry's is the last. The asset is
//! dropped by Bevy when that last one goes (`src/handle.rs:96-103` sends the drop, and
//! `src/assets.rs:573-590` removes the asset).
//!
//! **The handle is dropped at a frame's edge, not at the release.** A script that copies a
//! material, records the copy going onto an entity and releases it in the same breath is the
//! ordinary case, and the command that puts it on the entity has not run yet; dropping the handle
//! at once would free the surface a moment before the entity took it. [`Held::retire`] runs when a
//! frame is ticked over, after every command buffer has been applied.

use std::sync::Arc;

use bevy_asset::{Asset, AssetId, Handle};
use bevy_platform::collections::HashMap;

use crate::error::{AbyssError, AbyssResult};

/// How far up an id its kind starts.
pub const KIND_SHIFT: u32 = 56;

/// The bits of an id below its kind: its number among ids of that kind.
const SERIAL: u64 = (1 << KIND_SHIFT) - 1;

/// Which kind of asset an id names, which is what its top byte says.
///
/// Matched one for one by the C# side, which builds no ids of its own and only reads the kind to
/// say what an id is.
#[repr(u8)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum AssetKind {
    /// Geometry: a `Mesh`.
    Mesh = 1,
    /// A surface: a `StandardMaterial`.
    Material = 2,
    /// Pixels: an `Image`.
    Image = 3,
    /// A surface drawn by a game's own shader: a [`crate::shading::ShaderMaterial`]. A material id
    /// too, of the other type a material can be.
    ShaderMaterial = 4,
    /// A game's shader, read out of its `shaders` folder: a `Shader`.
    Shader = 5,
    /// A model's clip: an `AnimationClip`; see [`crate::animation`]. Not 6, which is the prefab's,
    /// an id C# gives out itself.
    Clip = 7,
    /// A sound clip: an [`AudioClip`](crate::audio::AudioClip); see [`crate::audio`].
    Audio = 8,
}

impl AssetKind {
    /// The kind an id says it is, or `None` for a number that is not an id at all.
    pub fn of(id: u64) -> Option<Self> {
        match id >> KIND_SHIFT {
            1 => Some(Self::Mesh),
            2 => Some(Self::Material),
            3 => Some(Self::Image),
            4 => Some(Self::ShaderMaterial),
            5 => Some(Self::Shader),
            7 => Some(Self::Clip),
            8 => Some(Self::Audio),
            _ => None,
        }
    }

    /// The first id of this kind.
    pub const fn first(self) -> u64 {
        (self as u64) << KIND_SHIFT
    }

    /// What the kind is called in a message.
    pub const fn name(self) -> &'static str {
        match self {
            Self::Mesh => "mesh",
            Self::Material => "material",
            Self::Image => "image",
            Self::ShaderMaterial => "shader material",
            Self::Shader => "shader",
            Self::Clip => "clip",
            Self::Audio => "sound clip",
        }
    }
}

/// An id as a person reads it: `material 3`, rather than the 64-bit number it is.
pub fn named(id: u64) -> String {
    match AssetKind::of(id) {
        Some(kind) => format!("{} {}", kind.name(), id & SERIAL),
        None => format!("{id:#x}, which is not an asset id"),
    }
}

/// Every asset of one kind the registry gave an id to, and whether it still holds each.
#[derive(Debug)]
pub struct Held<A: Asset> {
    kind: AssetKind,
    /// The serial the next id gets. It only ever goes up.
    next: u64,
    slots: HashMap<u64, Slot<A>>,
    /// The reverse map, so a component carrying a handle can be reported as the id C# knows.
    ids: HashMap<AssetId<A>, u64>,
    /// Ids let go of and not yet seen to be unused, which is all [`retire`](Self::retire) visits.
    released: Vec<u64>,
}

#[derive(Debug)]
struct Slot<A: Asset> {
    handle: Handle<A>,
    /// How many loads the world keeps this for: one for each, and none once every one is released.
    holds: u32,
}

impl<A: Asset> Held<A> {
    /// An empty list of one kind.
    pub fn new(kind: AssetKind) -> Self {
        Self {
            kind,
            next: 0,
            slots: HashMap::default(),
            ids: HashMap::default(),
            released: Vec::new(),
        }
    }

    /// Keeps a handle and gives back the id it is known by from now on.
    pub fn insert(&mut self, handle: Handle<A>) -> u64 {
        let id = self.kind.first() | self.next;
        self.next += 1;

        self.ids.insert(handle.id(), id);
        self.slots.insert(id, Slot { handle, holds: 1 });
        id
    }

    /// The handle an id names, for as long as anything holds what it names.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetReleased`] for an id released and since gone, and
    /// [`AbyssError::AssetNotFound`] for one this list never gave out.
    pub fn handle(&self, id: u64) -> AbyssResult<Handle<A>> {
        self.slots.get(&id).map(|slot| slot.handle.clone()).ok_or_else(|| self.missing(id))
    }

    /// Whether an id names something here now.
    pub fn contains(&self, id: u64) -> bool {
        self.slots.contains_key(&id)
    }

    /// Whether an id was given out here and has since gone, as opposed to never having been.
    pub fn gone(&self, id: u64) -> bool {
        AssetKind::of(id) == Some(self.kind) && id & SERIAL < self.next && !self.contains(id)
    }

    /// The error for an id that names nothing here: which of the two it is matters to whoever
    /// kept the number, since one is a lifetime they misjudged and the other is a wrong number.
    pub fn missing(&self, id: u64) -> AbyssError {
        if self.gone(id) { AbyssError::AssetReleased(id) } else { AbyssError::AssetNotFound(id) }
    }

    /// The id a handle is known by, if this list gave it one.
    pub fn id_of(&self, asset: AssetId<A>) -> Option<u64> {
        self.ids.get(&asset).copied()
    }

    /// Gives back one load of an id; with the last, lets go of it: the asset stays while anything
    /// else holds it, and the id with it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetReleased`] for one every load of which was given back already, gone or
    /// not - releasing more often than loading is a script that thinks it owns something it gave
    /// away - and [`AbyssError::AssetNotFound`] for one never given out.
    pub fn release(&mut self, id: u64) -> AbyssResult<()> {
        let missing = self.missing(id);
        let slot = self.slots.get_mut(&id).ok_or(missing)?;

        if slot.holds == 0 {
            return Err(AbyssError::AssetReleased(id));
        }

        slot.holds -= 1;
        if slot.holds == 0 {
            self.released.push(id);
        }

        Ok(())
    }

    /// Whether the world still keeps an id for whoever asked for it.
    pub fn is_held(&self, id: u64) -> bool {
        self.holds_of(id) > 0
    }

    /// How many loads the world keeps an id for; none for one let go of, or not here.
    pub fn holds_of(&self, id: u64) -> u32 {
        self.slots.get(&id).map_or(0, |slot| slot.holds)
    }

    /// One more load of an id that has not gone - let go of since or not: kept until it, too, is
    /// released. Nothing for one that is not here.
    pub fn hold(&mut self, id: u64) {
        if let Some(slot) = self.slots.get_mut(&id) {
            slot.holds += 1;
        }
    }

    /// Keeps an id for good that was let go of and has not gone yet, as the engine keeps what is
    /// its own; nothing more for one already kept.
    pub fn keep(&mut self, id: u64) {
        if let Some(slot) = self.slots.get_mut(&id) {
            slot.holds = slot.holds.max(1);
        }
    }

    /// Drops every released id nothing else holds, and says which went.
    ///
    /// The registry forgets what else it kept about each - a path, a name, a description - from
    /// the list this returns.
    pub fn retire(&mut self) -> Vec<u64> {
        let Self { slots, ids, released, .. } = self;
        let mut gone = Vec::new();

        released.retain(|&id| {
            let Some(slot) = slots.get(&id) else {
                return false;
            };

            // Held again since: loaded again, or what the game let go of put back by Stop.
            if slot.holds > 0 {
                return false;
            }

            if !only_ours(&slot.handle) {
                return true;
            }

            gone.push(id);
            false
        });

        for id in &gone {
            if let Some(slot) = slots.remove(id) {
                ids.remove(&slot.handle.id());
            }
        }

        gone
    }

    /// Every id the world keeps now and for how many loads, with a handle to each so nothing can
    /// drop it meanwhile.
    pub fn holds(&self) -> Vec<(u64, Handle<A>, u32)> {
        self.slots
            .iter()
            .filter(|(_, slot)| slot.holds > 0)
            .map(|(&id, slot)| (id, slot.handle.clone(), slot.holds))
            .collect()
    }

    /// Keeps exactly the ids [`holds`](Self::holds) listed, for as many loads as it said: what was
    /// let go of since is kept again, what was loaded again since is given back, and what was asked
    /// for since is let go of.
    pub fn restore(&mut self, kept: &[(u64, Handle<A>, u32)]) {
        let kept: HashMap<u64, u32> = kept.iter().map(|&(id, _, holds)| (id, holds)).collect();

        for (&id, slot) in &mut self.slots {
            let holds = kept.get(&id).copied().unwrap_or(0);
            if slot.holds > 0 && holds == 0 {
                self.released.push(id);
            }

            slot.holds = holds;
        }
    }

    /// How many ids name something now.
    pub fn len(&self) -> usize {
        self.slots.len()
    }

    /// Whether no id names anything now.
    pub fn is_empty(&self) -> bool {
        self.slots.is_empty()
    }
}

/// Whether the registry's handle is the only strong one left, so dropping it drops the asset.
///
/// A handle by UUID holds nothing, so letting go of one is never a reason to wait.
fn only_ours<A: Asset>(handle: &Handle<A>) -> bool {
    match handle {
        Handle::Strong(strong) => Arc::strong_count(strong) == 1,
        Handle::Uuid(..) => true,
    }
}
