//! Lists: components declared from C# that each hold a list of items, as many as an entity needs.
//!
//! # Why a list is a component of its own
//!
//! A component declared from C# is plain data: Bevy keeps its bytes in its tables, and a spawn, a
//! command buffer, a scene and a snapshot copy them as they are (see [`crate::component`]). A list
//! cannot be a field of one. Its items live somewhere else, and a field pointing at them would be
//! copied with the rest — into a second entity by a plain assignment in C#, which is all it takes —
//! and freed twice when both go.
//!
//! So a list is the whole component. Bevy keeps a [`ListHeader`] in the entity's row, and the
//! items in memory the header owns: freed by a drop Bevy runs when the component goes
//! ([`drop_list`]), copied by a clone Bevy runs when an entity is cloned ([`clone_list`]). C# never
//! holds a header as a value. It reaches one through a view over the row, which it cannot keep, and
//! the engine writes every header a new entity gets: an empty one, which owns nothing and so can be
//! copied into any number of them.
//!
//! # What C# may do to a header
//!
//! Read its items and write them; and write `len` where the items it counts are there, which is
//! what adding one inside the room it has is. Anything that needs more room asks the engine,
//! [`ListHeader::reserve`], which only ever touches the one header: so a system running on several
//! threads can grow the lists of its own rows on each of them.
//!
//! # Which components are lists
//!
//! [`Lists`], a resource, says, and what an item of each is: its size, its alignment, its fields
//! and what a new one starts as. A resource, so that what is given only a Bevy world — a snapshot,
//! [`crate::snapshot`] — can ask.

use core::alloc::Layout;
use core::ptr::NonNull;
use std::alloc;
use std::collections::HashMap;

use bevy_ecs::component::{ComponentCloneBehavior, ComponentDescriptor, ComponentId, StorageType};
use bevy_ecs::entity::{ComponentCloneCtx, SourceComponent};
use bevy_ecs::resource::Resource;
use bevy_ecs::world::World;
use bevy_ptr::{OwningPtr, Ptr};

use crate::error::{AbyssError, AbyssResult};
use crate::layout::FieldDescriptor;

/// One entity's list as Bevy keeps it in the entity's row: where its items are, how many it holds,
/// how many it has room for, and how big and how aligned an item is.
///
/// Laid out for C#, which reads it in place (`ListHeader` in `Abyss.Core`). `data` is null while
/// there is no room; otherwise it was allocated here with room for `capacity` items, and the first
/// `len` of them are values.
#[repr(C)]
#[derive(Debug, PartialEq, Eq)]
pub struct ListHeader {
    /// Where the items are, or null while there is no room.
    pub data: *mut u8,
    /// How many items the list holds.
    pub len: u32,
    /// How many it has room for.
    pub capacity: u32,
    /// How big one item is, in bytes; never zero.
    pub item_size: u32,
    /// How aligned one item is.
    pub item_align: u32,
}

/// The fewest items a list makes room for the first time it needs any.
const FIRST_ROOM: u32 = 4;

impl ListHeader {
    /// A list holding nothing, with no room: owning nothing, so any number of copies of it are each
    /// a list of their own.
    pub const fn empty(item_size: u32, item_align: u32) -> Self {
        Self { data: core::ptr::null_mut(), len: 0, capacity: 0, item_size, item_align }
    }

    /// How many items it holds, never more than it has room for, whatever was written to `len`.
    pub fn count(&self) -> u32 {
        self.len.min(self.capacity)
    }

    /// The bytes of the items it holds.
    pub fn items(&self) -> &[u8] {
        let length = self.count() as usize * self.item_size as usize;
        if length == 0 {
            return &[];
        }

        // SAFETY: a list with room was allocated here for `capacity` items, and `count` is no more
        // than that; the items are plain data, any bytes of which are a value.
        unsafe { core::slice::from_raw_parts(self.data, length) }
    }

    /// The bytes of the items it holds, to write.
    pub fn items_mut(&mut self) -> &mut [u8] {
        let length = self.count() as usize * self.item_size as usize;
        if length == 0 {
            return &mut [];
        }

        // SAFETY: as in `items`, and the header is borrowed mutably.
        unsafe { core::slice::from_raw_parts_mut(self.data, length) }
    }

    /// The layout of room for `capacity` items.
    fn room(&self, capacity: u32) -> AbyssResult<Layout> {
        (capacity as usize)
            .checked_mul(self.item_size as usize)
            .and_then(|size| Layout::from_size_align(size, self.item_align as usize).ok())
            .ok_or(AbyssError::InvalidLayout { size: self.item_size, align: self.item_align })
    }

    /// Makes room for at least `wanted` items, twice as many as it had where that is more, and keeps
    /// what it holds.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidLayout`] for room past what an allocation can be.
    pub fn reserve(&mut self, wanted: u32) -> AbyssResult<()> {
        if wanted <= self.capacity {
            return Ok(());
        }

        let capacity = wanted.max(self.capacity.saturating_mul(2)).max(FIRST_ROOM);
        let layout = self.room(capacity)?;

        let data = if self.data.is_null() {
            // SAFETY: `item_size` is never zero (`register`), so `layout` has a size.
            unsafe { alloc::alloc(layout) }
        } else {
            // SAFETY: `data` was allocated here with the room of `self.capacity` items, and the new
            // size is that of `layout`, which `room` built for the same alignment.
            unsafe { alloc::realloc(self.data, self.room(self.capacity)?, layout.size()) }
        };

        self.data =
            NonNull::new(data).unwrap_or_else(|| alloc::handle_alloc_error(layout)).as_ptr();
        self.capacity = capacity;
        Ok(())
    }

    /// Holds `bytes` instead of what it held: as many items as they are.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidLayout`] for bytes that are not whole items.
    pub fn set(&mut self, bytes: &[u8]) -> AbyssResult<()> {
        let size = self.item_size as usize;
        if !bytes.len().is_multiple_of(size) {
            return Err(AbyssError::InvalidLayout {
                size: bytes.len() as u32,
                align: self.item_size,
            });
        }

        let count = u32::try_from(bytes.len() / size)
            .map_err(|_| AbyssError::InvalidLayout { size: u32::MAX, align: self.item_size })?;
        self.len = self.count();
        self.reserve(count)?;
        self.len = count;
        self.items_mut().copy_from_slice(bytes);
        Ok(())
    }

    /// Holds `count` items: those past it let go of, and each new one a copy of the last it held,
    /// or `start` for a list that held none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidLayout`] for room past what an allocation can be.
    pub fn resize(&mut self, count: u32, start: &[u8]) -> AbyssResult<()> {
        let held = self.count();
        if count <= held {
            self.len = count;
            return Ok(());
        }

        self.len = held;
        self.reserve(count)?;

        let size = self.item_size as usize;
        let mut last = vec![0u8; size];
        if held > 0 {
            last.copy_from_slice(&self.items()[(held as usize - 1) * size..]);
        } else {
            let given = start.len().min(size);
            last[..given].copy_from_slice(&start[..given]);
        }

        self.len = count;
        let items = self.items_mut();
        for at in held as usize..count as usize {
            items[at * size..(at + 1) * size].copy_from_slice(&last);
        }

        Ok(())
    }

    /// A list of its own holding the same items.
    pub fn copy(&self) -> Self {
        let mut copy = Self::empty(self.item_size, self.item_align);
        // Room for what it holds was made once, so it can be made again.
        copy.set(self.items()).expect("room for items a list already holds");
        copy
    }

    /// Lets go of its items and its room, and holds nothing.
    pub fn free(&mut self) {
        if !self.data.is_null()
            && let Ok(layout) = self.room(self.capacity)
        {
            // SAFETY: `data` was allocated here with this layout and is let go of once: it is null
            // afterwards.
            unsafe { alloc::dealloc(self.data, layout) };
        }

        self.data = core::ptr::null_mut();
        self.len = 0;
        self.capacity = 0;
    }

    /// Its bytes, as a row of a list component holds them.
    pub fn as_bytes(&self) -> &[u8] {
        // SAFETY: a `#[repr(C)]` struct of a pointer and four `u32`s, with no padding inside it on
        // either width of pointer, read as the bytes it is.
        unsafe {
            core::slice::from_raw_parts((self as *const Self).cast::<u8>(), size_of::<Self>())
        }
    }
}

/// Lets go of a list component's items as Bevy lets go of the component: taken off, its entity
/// despawned, written over, or its world dropped.
///
/// # Safety
///
/// `value` points at a list component's header, which Bevy hands over to be dropped.
unsafe fn drop_list(value: OwningPtr<'_>) {
    // SAFETY: the caller hands over a header, aligned as its layout says, to be dropped.
    let mut header = unsafe { value.read::<ListHeader>() };
    header.free();
}

/// Gives an entity Bevy clones a list of its own holding the same items.
fn clone_list(source: &SourceComponent, context: &mut ComponentCloneCtx) {
    // SAFETY: Bevy runs this only for a component registered with it, a list, whose value is a
    // header.
    let header = unsafe { source.ptr().deref::<ListHeader>() };
    let copy = header.copy();

    // SAFETY: `copy` is a header of the same component, and its items are its own: the clone owns
    // them from here, and nothing frees `copy`, which has no drop.
    unsafe { context.write_target_component_ptr(Ptr::from(&copy)) };
}

/// What one item of a list component is.
#[derive(Debug, Clone)]
pub struct Item {
    /// How big one is, in bytes; never zero.
    pub size: u32,
    /// How aligned one is.
    pub align: u32,
    /// Where its fields are.
    pub fields: Vec<FieldDescriptor>,
    /// What a new one starts as: zero, or what its declaration's field initializers say.
    pub start: Box<[u8]>,
}

impl Item {
    /// A list of this item holding nothing.
    pub fn empty(&self) -> ListHeader {
        ListHeader::empty(self.size, self.align)
    }
}

/// Every list component a world has, by id, with what one item of each is.
#[derive(Resource, Debug, Default)]
pub struct Lists {
    items: HashMap<ComponentId, Item>,
    /// The engine's own list of a model's blend shapes' weights, once registered; see
    /// [`crate::shapes`].
    pub(crate) blend_shapes: Option<ComponentId>,
}

impl Lists {
    /// What one item of a list component is; `None` for a component that is no list.
    pub fn item(&self, component: ComponentId) -> Option<&Item> {
        self.items.get(&component)
    }

    /// The same, to change.
    pub fn item_mut(&mut self, component: ComponentId) -> Option<&mut Item> {
        self.items.get_mut(&component)
    }
}

/// What one item of a list component is, in a world; `None` for a component that is no list.
pub fn item_of(world: &World, component: ComponentId) -> Option<&Item> {
    world.get_resource::<Lists>()?.item(component)
}

/// Whether a component is a list.
pub fn is_list(world: &World, component: ComponentId) -> bool {
    item_of(world, component).is_some()
}

/// Registers a list component called `name` whose items are `item`, and returns its id.
///
/// # Errors
///
/// [`AbyssError::InvalidLayout`] for an item of no size, or of a size that is not a multiple of its
/// alignment.
pub fn register(world: &mut World, name: &str, item: Item) -> AbyssResult<ComponentId> {
    let invalid = AbyssError::InvalidLayout { size: item.size, align: item.align };
    let layout = Layout::from_size_align(item.size as usize, item.align as usize)
        .map_err(|_| invalid.clone())?;
    if item.size == 0 || layout.pad_to_align() != layout {
        return Err(invalid);
    }

    // SAFETY: the three obligations of `ComponentDescriptor::new_with_layout` (bevy_ecs 0.19.1,
    // `src/component/info.rs:288`): `drop_list` drops a value of exactly this layout, a header; a
    // header owns its items alone and nothing else reaches them, so it is safe to send and share
    // as Bevy's tables do; and no relationship is always valid.
    let descriptor = unsafe {
        ComponentDescriptor::new_with_layout(
            name.to_owned(),
            StorageType::Table,
            Layout::new::<ListHeader>(),
            Some(drop_list),
            true,
            false,
            ComponentCloneBehavior::Custom(clone_list),
            None,
        )
    };

    let id = world.register_component_with_descriptor(descriptor);
    let mut lists = world.get_resource_or_init::<Lists>();
    if name == crate::shapes::LIST && item.size == crate::shapes::ITEM {
        lists.blend_shapes = Some(id);
    }
    lists.items.insert(id, item);
    Ok(id)
}

/// Puts a new, empty list of a list component on an entity, unless it carries one.
///
/// # Errors
///
/// [`AbyssError::NotAComponent`] for a component that is no list.
pub(crate) fn insert_empty(
    world: &mut World,
    entity: bevy_ecs::entity::Entity,
    component: ComponentId,
) -> AbyssResult<bool> {
    let empty = item_of(world, component)
        .ok_or(AbyssError::ComponentNotAList(component.index() as u32))?
        .empty();
    insert(world, entity, component, empty)
}

/// Puts `header` on an entity as its list of `component`, unless it carries one; a header not put
/// on is let go of.
pub(crate) fn insert(
    world: &mut World,
    entity: bevy_ecs::entity::Entity,
    component: ComponentId,
    mut header: ListHeader,
) -> AbyssResult<bool> {
    let mut target =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

    if target.contains_id(component) {
        header.free();
        return Ok(false);
    }

    OwningPtr::make(header, |value| {
        // SAFETY: `value` is a header of this list component, owned and moved into the entity,
        // which owns its items from here.
        unsafe { target.insert_by_id(component, value) };
    });
    Ok(true)
}

/// An entity's list of a list component, to read.
///
/// # Errors
///
/// [`AbyssError::ComponentNotAList`], [`AbyssError::EntityNotFound`] or
/// [`AbyssError::ComponentNotPresent`].
pub fn header(
    world: &World,
    entity: bevy_ecs::entity::Entity,
    component: ComponentId,
) -> AbyssResult<&ListHeader> {
    if !is_list(world, component) {
        return Err(AbyssError::ComponentNotAList(component.index() as u32));
    }

    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let value = found.get_by_id(component).map_err(|_| AbyssError::ComponentNotPresent {
        entity: entity.to_bits(),
        component: component.index() as u32,
    })?;

    // SAFETY: a list component's value is a header.
    Ok(unsafe { value.deref::<ListHeader>() })
}

/// An entity's list of a list component, to change: marked changed, as a write through Bevy's
/// accessor is.
///
/// # Errors
///
/// As [`header`].
pub fn header_mut(
    world: &mut World,
    entity: bevy_ecs::entity::Entity,
    component: ComponentId,
) -> AbyssResult<&mut ListHeader> {
    if !is_list(world, component) {
        return Err(AbyssError::ComponentNotAList(component.index() as u32));
    }

    let found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let value = found.into_mut_by_id(component).map_err(|_| AbyssError::ComponentNotPresent {
        entity: entity.to_bits(),
        component: component.index() as u32,
    })?;

    // SAFETY: a list component's value is a header, borrowed mutably for as long as the world is.
    Ok(unsafe { value.into_inner().deref_mut::<ListHeader>() })
}

#[cfg(test)]
mod tests;
