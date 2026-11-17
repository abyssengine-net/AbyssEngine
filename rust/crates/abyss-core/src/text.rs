//! Texts: strings a component declared from C# holds by a handle, the engine keeping the string.
//!
//! # Why a handle
//!
//! A component declared from C# is plain data, its bytes copied as they are by spawns, commands,
//! scenes and snapshots (see [`crate::component`]). A string is not plain data, and a C# string is
//! the garbage collector's. So a text field holds a [`handle`](TextHandle), eight bytes, and the
//! engine keeps the text. A text never changes once made, so a handle copied into a second
//! component, which a plain assignment in C# does, shares a text both can read and neither can
//! change: setting a component's text is making another and putting its handle there.
//!
//! # How long a text lives
//!
//! While a component, a list's item or a kept copy of either holds its handle, and through the
//! round of the sweep it was made in. At a frame's edge ([`crate::world::AbyssWorld::tick`]) the
//! engine looks through every field its field tables say holds a text, and lets go of each text
//! nothing holds that was made before the last sweep: a text made this frame and put in a component
//! by a command applied as the frame ends is held by then. A handle kept anywhere else, a C#
//! field or a static, is not held, and reads as gone once its text is let go of.
//!
//! What the engine keeps of a component apart from the world — Play's snapshot, a component taken
//! off for an undo, entities taken or kept for a delete, a duplicate or a paste — [`Pinned`]s the
//! texts it holds until it is dropped, so what is put back reads them.
//!
//! # A handle never names another text
//!
//! A handle is a slot and its generation. A slot let go of and made again is a generation on, so
//! an old handle to it reads as gone rather than as the text made there since. Zero is no text, a
//! component's start where nothing gives it one, and reads as empty. Equal texts share a handle:
//! making one that is held already gives that one's.

use std::collections::HashMap;
use std::sync::{Arc, Mutex, MutexGuard, PoisonError};

use bevy_ecs::component::ComponentId;
use bevy_ecs::resource::Resource;
use bevy_ecs::world::World;

/// A text's handle, as a component's field holds it: its slot and one more in the low 32 bits,
/// its generation in the high 32; zero for no text.
pub type TextHandle = u64;

/// A world's store, shared by the world, its [`Texts`] resource and what [`Pinned`]s its texts.
pub type SharedStore = Arc<Mutex<Store>>;

/// The store, locked; a lock a panic left poisoned is taken all the same, the store being whole
/// between any two of its calls.
pub fn lock(store: &Mutex<Store>) -> MutexGuard<'_, Store> {
    store.lock().unwrap_or_else(PoisonError::into_inner)
}

/// How many texts may be made between sweeps before one is due at the next frame's edge, so a
/// game making a text every frame sweeps every so often rather than every frame.
const MADE_BEFORE_SWEEP: u32 = 64;

/// How many frames may pass with texts made before a sweep is due whatever their number.
const FRAMES_BEFORE_SWEEP: u32 = 60;

/// One text the store holds, or a slot free for the next.
#[derive(Debug, Default)]
struct Slot {
    text: Option<Arc<str>>,
    generation: u32,
    /// How many kept copies hold it; see [`Pinned`].
    pins: u32,
    /// The sweep round it was last made in.
    made: u64,
}

/// Every text a world holds.
#[derive(Debug, Default)]
pub struct Store {
    slots: Vec<Slot>,
    free: Vec<u32>,
    by_text: HashMap<Arc<str>, u32>,
    /// The sweep round now: one more each sweep.
    round: u64,
    /// Texts made since the last sweep.
    made: u32,
    /// Frames since the last sweep, while texts have been made.
    frames: u32,
    /// How many sweeps have let go of a text: what a reader remembering texts by handle watches.
    swept: u64,
}

impl Store {
    /// A handle to `text`: the one it has if it is held, or a new one; zero for an empty text.
    pub fn make(&mut self, text: &str) -> TextHandle {
        if text.is_empty() {
            return 0;
        }

        self.made = self.made.saturating_add(1);
        if let Some(&at) = self.by_text.get(text) {
            let slot = &mut self.slots[at as usize];
            slot.made = self.round;
            return handle(at, slot.generation);
        }

        let text: Arc<str> = Arc::from(text);
        let at = self.free.pop().unwrap_or_else(|| {
            self.slots.push(Slot::default());
            (self.slots.len() - 1) as u32
        });
        let slot = &mut self.slots[at as usize];
        slot.text = Some(text.clone());
        slot.made = self.round;
        self.by_text.insert(text, at);
        handle(at, slot.generation)
    }

    /// The text a handle names: empty for zero, `None` for one gone or never made.
    pub fn read(&self, text: TextHandle) -> Option<&str> {
        if text == 0 {
            return Some("");
        }

        let (at, generation) = parts(text);
        let slot = self.slots.get(at as usize)?;
        (slot.generation == generation).then_some(())?;
        slot.text.as_deref()
    }

    /// Holds a text for a kept copy; whether the handle names one.
    fn pin(&mut self, text: TextHandle) -> bool {
        let (at, generation) = parts(text);
        match self.slots.get_mut(at as usize) {
            Some(slot) if text != 0 && slot.generation == generation && slot.text.is_some() => {
                slot.pins += 1;
                true
            }
            _ => false,
        }
    }

    fn unpin(&mut self, text: TextHandle) {
        let (at, generation) = parts(text);
        if let Some(slot) = self.slots.get_mut(at as usize)
            && slot.generation == generation
        {
            slot.pins = slot.pins.saturating_sub(1);
        }
    }

    /// How many texts it holds.
    pub fn len(&self) -> usize {
        self.by_text.len()
    }

    /// Whether it holds none.
    pub fn is_empty(&self) -> bool {
        self.by_text.is_empty()
    }

    /// Whether a sweep is due at this frame's edge, counting the frame.
    fn due(&mut self) -> bool {
        if self.made == 0 {
            return false;
        }

        self.frames += 1;
        self.made >= MADE_BEFORE_SWEEP || self.frames >= FRAMES_BEFORE_SWEEP
    }

    /// Lets go of every text not in `held`, not pinned, and made before this round; starts the next.
    fn sweep(&mut self, held: &std::collections::HashSet<TextHandle>) -> usize {
        let mut let_go = 0;
        for (at, slot) in self.slots.iter_mut().enumerate() {
            let Some(text) = &slot.text else { continue };
            if slot.pins > 0
                || slot.made >= self.round
                || held.contains(&handle(at as u32, slot.generation))
            {
                continue;
            }

            self.by_text.remove(text);
            slot.text = None;
            slot.generation = slot.generation.wrapping_add(1);
            self.free.push(at as u32);
            let_go += 1;
        }

        self.round += 1;
        self.made = 0;
        self.frames = 0;
        if let_go > 0 {
            self.swept += 1;
        }
        let_go
    }

    /// How many sweeps have let go of a text: a handle read before the last of them may be gone now.
    pub fn swept(&self) -> u64 {
        self.swept
    }
}

const fn handle(at: u32, generation: u32) -> TextHandle {
    ((generation as u64) << 32) | (at as u64 + 1)
}

const fn parts(text: TextHandle) -> (u32, u32) {
    (((text & 0xFFFF_FFFF) as u32).wrapping_sub(1), (text >> 32) as u32)
}

/// A world's texts, and where its components and lists hold them.
#[derive(Resource, Debug, Default)]
pub struct Texts {
    store: SharedStore,
    /// Each component's fields holding a text, by their offsets.
    fields: HashMap<ComponentId, Vec<u32>>,
    /// Each list's item's fields holding a text, by their offsets into an item.
    items: HashMap<ComponentId, Vec<u32>>,
}

impl Texts {
    /// Where a world's components hold texts, none yet, sharing the world's store.
    pub fn sharing(store: SharedStore) -> Self {
        Self { store, fields: HashMap::new(), items: HashMap::new() }
    }

    /// The store, to make and read texts.
    pub fn store(&self) -> MutexGuard<'_, Store> {
        lock(&self.store)
    }

    /// Says where a component's fields hold a text, by their offsets.
    pub fn hold_in(&mut self, component: ComponentId, offsets: Vec<u32>) {
        if offsets.is_empty() {
            self.fields.remove(&component);
        } else {
            self.fields.insert(component, offsets);
        }
    }

    /// Says where a list's item's fields hold a text, by their offsets into an item.
    pub fn hold_in_items(&mut self, component: ComponentId, offsets: Vec<u32>) {
        if offsets.is_empty() {
            self.items.remove(&component);
        } else {
            self.items.insert(component, offsets);
        }
    }

    /// Where a component's fields hold a text: empty for one whose fields hold none.
    pub fn offsets(&self, component: ComponentId) -> &[u32] {
        self.fields.get(&component).map_or(&[], Vec::as_slice)
    }
}

/// The texts a kept copy of a component or a list holds, held until the copy is dropped.
#[derive(Debug)]
pub struct Pinned {
    store: SharedStore,
    texts: Vec<TextHandle>,
}

impl Drop for Pinned {
    fn drop(&mut self) {
        let mut store = lock(&self.store);
        for &text in &self.texts {
            store.unpin(text);
        }
    }
}

/// The handle at `at` in `bytes`, if they reach that far.
fn handle_at(bytes: &[u8], at: usize) -> Option<TextHandle> {
    Some(u64::from_ne_bytes(bytes.get(at..at + 8)?.try_into().ok()?))
}

/// Pins the texts a copy of a component's value holds; `None` for one that holds none.
pub fn pin_in(world: &World, component: ComponentId, bytes: &[u8]) -> Option<Pinned> {
    let texts = world.get_resource::<Texts>()?;
    let offsets = texts.fields.get(&component)?;
    pin(texts, offsets.iter().filter_map(|&at| handle_at(bytes, at as usize)))
}

/// Pins the texts a copy of a list's items holds; `None` for one whose items hold none.
pub fn pin_in_items(world: &World, component: ComponentId, items: &[u8]) -> Option<Pinned> {
    let texts = world.get_resource::<Texts>()?;
    let offsets = texts.items.get(&component)?;
    let size = crate::list::item_of(world, component)?.size as usize;
    pin(
        texts,
        items
            .chunks(size.max(1))
            .flat_map(|item| offsets.iter().filter_map(move |&at| handle_at(item, at as usize))),
    )
}

fn pin(texts: &Texts, held: impl Iterator<Item = TextHandle>) -> Option<Pinned> {
    let mut store = texts.store();
    let pinned: Vec<TextHandle> = held.filter(|&text| store.pin(text)).collect();
    drop(store);
    (!pinned.is_empty()).then(|| Pinned { store: texts.store.clone(), texts: pinned })
}

/// At a frame's edge, lets go of the texts nothing holds, when a sweep is due; returns how many.
/// Where no component holds texts, there being no [`Texts`] resource, nothing holds any.
pub fn sweep(world: &World, store: &Mutex<Store>) -> usize {
    if !lock(store).due() {
        return 0;
    }

    let mut held = std::collections::HashSet::new();
    let Some(texts) = world.get_resource::<Texts>() else {
        return lock(store).sweep(&held);
    };

    for (&component, offsets) in &texts.fields {
        for archetype in world.archetypes().iter().filter(|archetype| archetype.contains(component))
        {
            for entity in archetype.entities() {
                let Ok(value) = world.entity(entity.id()).get_by_id(component) else { continue };
                for &at in offsets {
                    // SAFETY: the field table was checked against the component's size as it was
                    // registered, so each text field's eight bytes are inside the value; read
                    // unaligned, as a field may sit anywhere.
                    held.insert(unsafe {
                        value.as_ptr().add(at as usize).cast::<u64>().read_unaligned()
                    });
                }
            }
        }
    }

    for (&component, offsets) in &texts.items {
        for archetype in world.archetypes().iter().filter(|archetype| archetype.contains(component))
        {
            for entity in archetype.entities() {
                let Ok(header) = crate::list::header(world, entity.id(), component) else {
                    continue;
                };
                let size = header.item_size as usize;
                for item in header.items().chunks(size.max(1)) {
                    held.extend(offsets.iter().filter_map(|&at| handle_at(item, at as usize)));
                }
            }
        }
    }

    lock(store).sweep(&held)
}

#[cfg(test)]
mod tests;
