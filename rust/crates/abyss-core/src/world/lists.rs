//! What a world does with list components: registering one, and reading, writing and sizing an
//! entity's list. See [`crate::list`] for what a list is.

use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;

use super::AbyssWorld;
use crate::error::{AbyssError, AbyssResult};
use crate::list::{Item, ListHeader};

impl AbyssWorld {
    /// Registers a list component declared from C#, called `name`, whose items are `item_size`
    /// bytes aligned to `item_align` with `fields` in each, and returns its id.
    ///
    /// Found by its name as any component declared from C# is, and listed with them; never plain
    /// data, so nothing makes one from bytes it is given. What a new item starts as is zero until
    /// [`set_component_start`](Self::set_component_start) says otherwise.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidFieldTable`] if the fields do not fit an item, and
    /// [`AbyssError::InvalidLayout`] for an item of no size or one whose size is not a multiple of
    /// its alignment.
    pub fn register_list(
        &mut self,
        name: &str,
        item_size: u32,
        item_align: u32,
        fields: &[crate::layout::DeclaredField],
    ) -> AbyssResult<u32> {
        crate::layout::validate_fields(fields, item_size)?;
        let table = self.intern_fields(fields)?;

        let world = self.try_bevy_world_mut()?;
        // The resource that says which components are lists is held on an entity of its own; it is
        // the engine's, not the game's.
        let first = world.get_resource::<crate::list::Lists>().is_none();
        let item = Item {
            size: item_size,
            align: item_align,
            fields: table,
            start: vec![0; item_size as usize].into(),
        };
        let id = crate::list::register(world, name, item)?.index() as u32;
        if first {
            self.count_as_internal(1);
        }

        let table = self.list_item(id).map(|item| item.fields.clone()).unwrap_or_default();
        self.hold_texts(id, &table, true);

        self.dynamic_names.insert(name.to_owned(), id);
        Ok(id)
    }

    /// Whether a component is a list.
    pub fn is_list(&self, component: u32) -> bool {
        self.try_bevy_world()
            .is_ok_and(|world| crate::list::is_list(world, ComponentId::new(component as usize)))
    }

    /// What one item of a list component is; `None` for one that is no list.
    pub fn list_item(&self, component: u32) -> Option<&Item> {
        crate::list::item_of(self.try_bevy_world().ok()?, ComponentId::new(component as usize))
    }

    /// Says what a new item of a list component starts as: one item's bytes.
    pub(crate) fn set_list_start(&mut self, component: u32, start: &[u8]) -> AbyssResult<()> {
        let world = self.try_bevy_world_mut()?;
        let mut lists = world.resource_mut::<crate::list::Lists>();
        let item = lists
            .item_mut(ComponentId::new(component as usize))
            .ok_or(AbyssError::ComponentNotAList(component))?;
        if start.len() != item.size as usize {
            return Err(AbyssError::InvalidLayout { size: start.len() as u32, align: item.size });
        }

        item.start = start.into();
        Ok(())
    }

    /// How many items an entity's list holds.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotAList`], [`AbyssError::EntityNotFound`] or
    /// [`AbyssError::ComponentNotPresent`].
    pub fn list_len(&self, entity: u64, component: u32) -> AbyssResult<u32> {
        let (entity, id) = list_target(entity, component)?;
        Ok(crate::list::header(self.try_bevy_world()?, entity, id)?.count())
    }

    /// Copies an entity's list's items into `out`, as many as it has room for, and returns how
    /// many the list holds.
    ///
    /// # Errors
    ///
    /// As [`list_len`](Self::list_len).
    pub fn read_list(&self, entity: u64, component: u32, out: &mut [u8]) -> AbyssResult<u32> {
        let (entity, id) = list_target(entity, component)?;
        let header = crate::list::header(self.try_bevy_world()?, entity, id)?;
        let items = header.items();
        let copied = items.len().min(out.len());
        out[..copied].copy_from_slice(&items[..copied]);
        Ok(header.count())
    }

    /// Writes `bytes` into an entity's list's items, `offset` bytes in: one field of one item, or
    /// several whole items. Marks the list changed.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ListOutOfRange`] for a write past the items the list holds, and as
    /// [`list_len`](Self::list_len).
    pub fn write_list(
        &mut self,
        entity: u64,
        component: u32,
        offset: u32,
        bytes: &[u8],
    ) -> AbyssResult<()> {
        let (entity, id) = list_target(entity, component)?;
        let header = crate::list::header_mut(self.try_bevy_world_mut()?, entity, id)?;
        let items = header.items_mut();
        let start = offset as usize;
        let end = start.checked_add(bytes.len()).filter(|&end| end <= items.len()).ok_or(
            AbyssError::ListOutOfRange {
                component,
                end: offset.saturating_add(bytes.len() as u32),
                held: items.len() as u32,
            },
        )?;
        items[start..end].copy_from_slice(bytes);
        Ok(())
    }

    /// Gives an entity's list `bytes` as its items, as many as they are, in place of what it held.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidLayout`] for bytes that are not whole items, and as
    /// [`list_len`](Self::list_len).
    pub fn set_list(&mut self, entity: u64, component: u32, bytes: &[u8]) -> AbyssResult<()> {
        let (entity, id) = list_target(entity, component)?;
        crate::list::header_mut(self.try_bevy_world_mut()?, entity, id)?.set(bytes)
    }

    /// Makes an entity's list hold `count` items: those past it let go of, and each new one a copy
    /// of the last it held, or a new item as its declaration starts one where it held none.
    ///
    /// # Errors
    ///
    /// As [`list_len`](Self::list_len).
    pub fn resize_list(&mut self, entity: u64, component: u32, count: u32) -> AbyssResult<()> {
        let (entity, id) = list_target(entity, component)?;
        let world = self.try_bevy_world_mut()?;
        let start = crate::list::item_of(world, id)
            .ok_or(AbyssError::ComponentNotAList(component))?
            .start
            .clone();
        crate::list::header_mut(world, entity, id)?.resize(count, &start)
    }

    /// Where an entity's list's header is in Bevy's storage, for C# to read and write its items in
    /// place; marked changed, as anything handed out to write is. Stale after the next structural
    /// change, as a chunk's pointers are: see [`invalidate`](Self::invalidate).
    ///
    /// # Errors
    ///
    /// As [`list_len`](Self::list_len).
    pub fn list_pointer(&mut self, entity: u64, component: u32) -> AbyssResult<*mut ListHeader> {
        let (entity, id) = list_target(entity, component)?;
        Ok(crate::list::header_mut(self.try_bevy_world_mut()?, entity, id)? as *mut ListHeader)
    }

    /// A field table with each name interned: what a declared component's and a list's item's
    /// fields are kept as.
    pub(crate) fn intern_fields(
        &self,
        fields: &[crate::layout::DeclaredField],
    ) -> AbyssResult<Vec<crate::layout::FieldDescriptor>> {
        fields
            .iter()
            .map(|field| {
                Ok(crate::layout::FieldDescriptor {
                    name: crate::reflect::try_intern_name(&field.name).ok_or_else(|| {
                        AbyssError::InvalidFieldTable(format!(
                            "field name `{}` contains a NUL",
                            field.name
                        ))
                    })?,
                    offset: field.offset,
                    kind: field.kind,
                    count: field.count,
                })
            })
            .collect()
    }
}

/// The entity and the component a list call names.
fn list_target(entity: u64, component: u32) -> AbyssResult<(Entity, ComponentId)> {
    let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
    Ok((entity, ComponentId::new(component as usize)))
}
