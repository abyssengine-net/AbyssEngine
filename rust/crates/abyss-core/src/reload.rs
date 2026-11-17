//! A component registered again, and every value it held moved onto it by field name.
//!
//! # Why
//!
//! An editor builds a game's C# again while the game is open, and what that build declares is
//! registered again: a component declared from C# has no Rust type, so Bevy gives every
//! registration an id of its own, and nothing moves a value from one to the other by itself. So a
//! value follows its field's name across a rebuild: one moved or retyped keeps what it held, and
//! one renamed keeps it if it says what it was called, with `[FormerlySerializedAs]`; see
//! [`FieldMapping::between`].
//!
//! # How a value moves
//!
//! Field by field, by name. A field of the same kind is copied, as many elements as both have. One
//! whose kind changed is converted through a double — an integer keeping the whole part, or the
//! largest or smallest it can hold past those, and a flag being on for anything but zero — which
//! is what writing that number into the field from an inspector would do. A field the new component
//! does not have, by its name or by a name one of its fields had before, is dropped, and named; one
//! only the new component has starts at zero, which is where a C# component's every field starts.
//!
//! **A text is no number**, and moves only as a text: onto a text as itself, onto a field of bytes,
//! which a fixed text is, as its UTF-8, cut short at a character where the room ends and the rest
//! zero; and a field of bytes onto a text as the text its bytes say up to their first zero. Onto
//! anything else it is dropped.
//!
//! **Every entity that carries it**, switched off or not: they are found by walking the world's
//! entities rather than with a query, which would pass over the ones Bevy's `Disabled` hides.
//!
//! Only between components declared from C#, which are plain data by contract: a value of a Rust
//! type is not bytes to be copied, and a Rust type is never registered twice anyway.
//!
//! # And from one component name to another
//!
//! A component renamed in the code is registered under its new name, and says the old one, as a
//! renamed field does (`Abyss.Core.FormerlySerializedAsAttribute`, which can be on a component's
//! struct). Which old component moves onto which new one is the C# side's to work out, from what
//! the new build's types say; a move is the same move either way. What changes is the name: once a
//! component has been moved away from, or its code no longer declares it, its name finds nothing
//! (`AbyssWorld::forget_declared_name`), so a scene naming it looks for what says it was called
//! that.
//!
//! # And a component no code declares any more
//!
//! Kept where it is, holding what it held, until the code declares it again
//! ([`AbyssWorld::undeclare_component`]), so what it held is not lost while its code is gone. Only
//! its name is let go of; a move off it later carries its values onto the component declared in its
//! place, as any move does.

use core::alloc::Layout;
use std::sync::Mutex;

use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;

use crate::layout::{FieldDescriptor, FieldKind};
use crate::world::AbyssWorld;
use crate::{AbyssError, AbyssResult};

/// Where each field of one component is in another of the same name: what a move does, worked
/// out from the two field tables alone.
#[derive(Debug, Clone, PartialEq, Eq, Default)]
pub struct FieldMapping {
    /// Each value that moves, one element at a time: its offset in the old component, its offset
    /// in the new one, and what kind of value it is there.
    pub offsets: Vec<(u32, u32, FieldKind)>,
    /// Fields the old component had and the new one does not, by name: what a move loses.
    pub dropped: Vec<String>,
    /// Fields both have, of another kind now, by name: what a move converts.
    pub converted: Vec<String>,
    /// Fields found under a name they had before, old name first: what a move carries across a
    /// rename.
    pub renamed: Vec<(String, String)>,
    /// Each text carried onto bytes, or bytes onto a text: a field whose kind changed between the
    /// two, which no number carries; see the module's *How a value moves*.
    texts: Vec<TextCarry>,
}

/// One text a move carries between a text and a field of bytes.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum TextCarry {
    /// The text whose handle is at `at` in the old value, written as its UTF-8 into the `room`
    /// bytes at `to` in the new one.
    IntoRoom { at: u32, to: u32, room: u32 },
    /// The `room` bytes at `at` in the old value, up to their first zero, made a text whose handle
    /// is written at `to` in the new one.
    FromRoom { at: u32, room: u32, to: u32 },
}

impl FieldMapping {
    /// Pairs two field tables by name, and by the name a field had before where its own is gone.
    ///
    /// # A name first, and an old name only for a name that is gone
    ///
    /// `renamed` is what the new component's `[FormerlySerializedAs]` says its fields were called,
    /// as pairs of an old name and the field that has it now. A field the new component still has
    /// by its own name keeps its own value, and only one it no longer has is looked for under an
    /// old name, into a field nothing else went into. Moving twice is then the same as moving once:
    /// after the first move the old name is gone from both, and a field given the old name back,
    /// which the attribute says nothing about, is its own field again.
    pub fn between(
        from: &[FieldDescriptor],
        to: &[FieldDescriptor],
        renamed: &[(String, String)],
    ) -> Self {
        let mut mapping = Self::default();
        let mut taken = vec![false; to.len()];
        let mut unmatched = Vec::new();

        for old in from {
            match to.iter().position(|new| new.name == old.name) {
                Some(at) => {
                    taken[at] = true;
                    mapping.pair(old, &to[at]);
                }
                None => unmatched.push(old),
            }
        }

        for old in unmatched {
            let name = old.name.to_string_lossy();
            let now = renamed.iter().find_map(|(was, now)| (*was == *name).then_some(now.as_str()));
            let found = now.and_then(|now| {
                to.iter().position(|new| new.name.to_str().is_ok_and(|new| new == now))
            });

            match found {
                Some(at) if !taken[at] => {
                    taken[at] = true;
                    mapping.renamed.push((name.into_owned(), to[at].name.to_string_lossy().into()));
                    mapping.pair(old, &to[at]);
                }
                _ => mapping.dropped.push(name.into_owned()),
            }
        }

        mapping
    }

    /// Carries one old field into one new one, as many elements as both have; a text only onto a
    /// text or a field of bytes, and onto a text only a text or a field of bytes, as it is no number
    /// to convert.
    fn pair(&mut self, old: &FieldDescriptor, new: &FieldDescriptor) {
        if new.kind != old.kind && (new.kind == FieldKind::Text || old.kind == FieldKind::Text) {
            let name = old.name.to_string_lossy().into_owned();
            match (old.kind, new.kind) {
                (FieldKind::Text, FieldKind::U8) => {
                    self.texts.push(TextCarry::IntoRoom {
                        at: old.offset,
                        to: new.offset,
                        room: new.count,
                    });
                    self.converted.push(name);
                }
                (FieldKind::U8, FieldKind::Text) => {
                    self.texts.push(TextCarry::FromRoom {
                        at: old.offset,
                        room: old.count,
                        to: new.offset,
                    });
                    self.converted.push(name);
                }
                _ => self.dropped.push(name),
            }
            return;
        }

        if new.kind != old.kind {
            self.converted.push(old.name.to_string_lossy().into_owned());
        }

        for element in 0..old.count.min(new.count) {
            self.offsets.push((
                old.offset + element * old.kind.size(),
                new.offset + element * new.kind.size(),
                new.kind,
            ));
        }
    }

    /// As JSON for the boundary:
    /// `{"offsets":[[0,4,0]],"dropped":["height"],"converted":["speed"],"renamed":[["hp","health"]]}`,
    /// a kind as its number.
    pub fn to_json(&self) -> String {
        let offsets: Vec<[u32; 3]> =
            self.offsets.iter().map(|&(from, to, kind)| [from, to, kind as u32]).collect();

        serde_json::json!({
            "offsets": offsets,
            "dropped": self.dropped,
            "converted": self.converted,
            "renamed": self.renamed,
        })
        .to_string()
    }

    /// The new component's value, made from the old one's over `start`: what a new value of it
    /// starts as, which a field the old one has not keeps. A text it carries is read from and made
    /// in `texts`, the world's.
    fn carry(
        &self,
        from: &[FieldDescriptor],
        old: &[u8],
        start: &[u8],
        texts: &Mutex<crate::text::Store>,
    ) -> Vec<u8> {
        let mut new = start.to_vec();

        for &(at, to, kind) in &self.offsets {
            let Some(was) = kind_at(from, at) else { continue };
            let (at, to) = (at as usize, to as usize);
            let (was_size, size) = (was.size() as usize, kind.size() as usize);

            if at + was_size > old.len() || to + size > new.len() {
                continue;
            }

            if was == kind {
                new[to..to + size].copy_from_slice(&old[at..at + size]);
            } else {
                encode(kind, decode(was, &old[at..at + was_size]), &mut new[to..to + size]);
            }
        }

        for &carried in &self.texts {
            match carried {
                TextCarry::IntoRoom { at, to, room } => {
                    let (at, to, room) = (at as usize, to as usize, room as usize);
                    let (Some(handle), Some(into)) = (
                        old.get(at..at + 8).and_then(|bytes| <[u8; 8]>::try_from(bytes).ok()),
                        new.get_mut(to..to + room),
                    ) else {
                        continue;
                    };

                    let store = crate::text::lock(texts);
                    let text = store.read(u64::from_ne_bytes(handle)).unwrap_or_default();
                    let mut end = text.len().min(room);
                    while !text.is_char_boundary(end) {
                        end -= 1;
                    }

                    into.fill(0);
                    into[..end].copy_from_slice(&text.as_bytes()[..end]);
                }
                TextCarry::FromRoom { at, room, to } => {
                    let (at, room, to) = (at as usize, room as usize, to as usize);
                    let (Some(bytes), Some(into)) =
                        (old.get(at..at + room), new.get_mut(to..to + 8))
                    else {
                        continue;
                    };

                    let said =
                        bytes.iter().position(|&byte| byte == 0).map_or(bytes, |end| &bytes[..end]);
                    let made = crate::text::lock(texts).make(&String::from_utf8_lossy(said));
                    into.copy_from_slice(&made.to_ne_bytes());
                }
            }
        }

        new
    }
}

/// Renames as they cross the boundary: a line each, the old name and the new one with a tab
/// between. A field's name cannot hold either, being a C# identifier or a path of them. A line
/// without both is no rename, and is passed over.
pub fn renames_from(text: &str) -> Vec<(String, String)> {
    text.lines()
        .filter_map(|line| line.split_once('\t'))
        .filter(|(was, now)| !was.is_empty() && !now.is_empty())
        .map(|(was, now)| (was.to_owned(), now.to_owned()))
        .collect()
}

/// The kind of value at an offset in a field table, if a field's element starts there.
fn kind_at(fields: &[FieldDescriptor], offset: u32) -> Option<FieldKind> {
    fields.iter().find_map(|field| {
        let inside = offset >= field.offset && offset < field.offset + field.size();
        (inside && (offset - field.offset).is_multiple_of(field.kind.size())).then_some(field.kind)
    })
}

/// One value, as a double.
fn decode(kind: FieldKind, bytes: &[u8]) -> f64 {
    let two = || <[u8; 2]>::try_from(&bytes[..2]).unwrap_or_default();
    let four = || <[u8; 4]>::try_from(&bytes[..4]).unwrap_or_default();
    let eight = || <[u8; 8]>::try_from(&bytes[..8]).unwrap_or_default();

    match kind {
        FieldKind::F32 => f64::from(f32::from_ne_bytes(four())),
        FieldKind::F64 => f64::from_ne_bytes(eight()),
        FieldKind::I32 => f64::from(i32::from_ne_bytes(four())),
        FieldKind::U32 => f64::from(u32::from_ne_bytes(four())),
        FieldKind::I64 => i64::from_ne_bytes(eight()) as f64,
        FieldKind::U64 => u64::from_ne_bytes(eight()) as f64,
        FieldKind::U8 => f64::from(bytes[0]),
        FieldKind::I8 => f64::from(bytes[0].cast_signed()),
        FieldKind::I16 => f64::from(i16::from_ne_bytes(two())),
        FieldKind::U16 => f64::from(u16::from_ne_bytes(two())),
        FieldKind::Bool => f64::from(u8::from(bytes[0] != 0)),
        // A declared component holds no entity (`crate::layout::validate_fields`), and a text is
        // carried as a text, never as a number (`FieldMapping::pair`).
        FieldKind::Entity | FieldKind::Text => 0.0,
    }
}

/// One value, written as a kind holds it. `as` from a double truncates and saturates, so an integer
/// keeps the whole part, or the largest or smallest it can hold, and a NaN is zero.
fn encode(kind: FieldKind, value: f64, into: &mut [u8]) {
    match kind {
        FieldKind::F32 => into.copy_from_slice(&(value as f32).to_ne_bytes()),
        FieldKind::F64 => into.copy_from_slice(&value.to_ne_bytes()),
        FieldKind::I32 => into.copy_from_slice(&(value as i32).to_ne_bytes()),
        FieldKind::U32 => into.copy_from_slice(&(value as u32).to_ne_bytes()),
        FieldKind::I64 => into.copy_from_slice(&(value as i64).to_ne_bytes()),
        FieldKind::U64 => into.copy_from_slice(&(value as u64).to_ne_bytes()),
        FieldKind::U8 => into[0] = value as u8,
        FieldKind::I8 => into[0] = (value as i8).cast_unsigned(),
        FieldKind::I16 => into.copy_from_slice(&(value as i16).to_ne_bytes()),
        FieldKind::U16 => into.copy_from_slice(&(value as u16).to_ne_bytes()),
        FieldKind::Bool => into[0] = u8::from(value != 0.0),
        // Never written; and a declared component holds none. A text is never converted.
        FieldKind::Entity | FieldKind::Text => {}
    }
}

impl AbyssWorld {
    /// How a move from one declared component to another would carry each field; see the
    /// module's *How a value moves*. Between two lists, how each item's fields are carried; from
    /// or to a list from a component that is none, nothing, as only what [`items_from_fields`]
    /// reads is carried.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotPlainData`] unless both were declared from C#.
    pub fn component_mapping(
        &self,
        from: u32,
        to: u32,
        renamed: &[(String, String)],
    ) -> AbyssResult<FieldMapping> {
        for component in [from, to] {
            if !self.is_declared(component) {
                return Err(AbyssError::ComponentNotPlainData(component));
            }
        }

        match (self.list_item(from), self.list_item(to)) {
            (None, None) => {
                Ok(FieldMapping::between(self.fields_of(from), self.fields_of(to), renamed))
            }
            (Some(from), Some(to)) => Ok(FieldMapping::between(&from.fields, &to.fields, renamed)),
            _ => Ok(FieldMapping::default()),
        }
    }

    /// Whether a component was declared from C#: plain data, or a list.
    fn is_declared(&self, component: u32) -> bool {
        self.is_plain_data_component(component) || self.is_list(component)
    }

    /// Moves every entity's `from` onto `to`, field by field by name, and takes `from` off: what
    /// becomes of a component when the code that declares it is built again. Returns how many
    /// entities carried it.
    ///
    /// **The name `from` was found by finds it no longer.** The code that declared it declares `to`
    /// now, under the same name, which then finds `to`; or under another, saying that `from`'s name
    /// was its old one. Either way a scene naming it is read into `to`, and a component no code
    /// declares is not put on anything. See [`AbyssWorld::forget_declared_name`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotPlainData`] unless both were declared from C#.
    pub fn move_component(
        &mut self,
        from: u32,
        to: u32,
        renamed: &[(String, String)],
    ) -> AbyssResult<u32> {
        let mapping = self.component_mapping(from, to, renamed)?;
        if from == to {
            return Ok(0);
        }

        // Listed where it was, rather than after everything registered since.
        self.take_place(to, from);
        self.forget_declared_name(from);

        if self.is_list(from) || self.is_list(to) {
            return self.move_list(from, to, &mapping, renamed);
        }

        let old_fields = self.fields_of(from).to_vec();
        let texts = self.text_store();

        // A field the old value has not starts as a new value of `to` does, its declaration's
        // initializer, as a scene load and Add Component start it, rather than at zero: a component
        // kept from a scene while no code declared it holds only what the file wrote, and a file
        // leaves out what a load gives.
        let mut start = vec![0u8; self.component_size(to).unwrap_or(0) as usize];
        self.start_value(to, &mut start)?;

        let world = self.try_bevy_world_mut()?;
        let (from, to) = (ComponentId::new(from as usize), ComponentId::new(to as usize));

        let old_size = world.components().get_info(from).map_or(0, |info| info.layout().size());
        let layout: Layout =
            world.components().get_info(to).map_or_else(Layout::new::<()>, |info| info.layout());
        start.resize(layout.size(), 0);

        let carriers = carrying(world, from);
        for &entity in &carriers {
            let mut found = world.entity_mut(entity);

            let old = match found.get_by_id(from) {
                // SAFETY: the pointer is to the entity's value of `from`, which is `old_size`
                // bytes of plain data, and it is copied before anything changes the entity.
                Ok(value) => unsafe {
                    core::slice::from_raw_parts(value.as_ptr(), old_size).to_vec()
                },
                Err(_) => continue,
            };

            let value = crate::world::ZeroedValue::holding(
                layout,
                &mapping.carry(&old_fields, &old, &start, &texts),
            );

            found.remove_by_id(from);

            // SAFETY: `value` is a value of `to`'s layout, and `to` was declared from C#, so any
            // bytes of its layout are a value of it.
            unsafe { found.insert_by_id(to, value.owning_ptr()) };
        }

        self.invalidate();
        Ok(carriers.len() as u32)
    }

    /// Takes a component off every entity that carries it, switched off or not: what becomes of a
    /// component the code that declared it no longer does. Returns how many carried it.
    ///
    /// Its name finds nothing afterwards, as after a move: a scene naming it says so rather than
    /// putting back a component no code declares, and the list a component is added from leaves it
    /// out.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotPlainData`] unless it was declared from C#.
    pub fn strip_component(&mut self, component: u32) -> AbyssResult<u32> {
        if !self.is_declared(component) {
            return Err(AbyssError::ComponentNotPlainData(component));
        }

        self.forget_declared_name(component);

        let world = self.try_bevy_world_mut()?;
        let id = ComponentId::new(component as usize);

        let carriers = carrying(world, id);
        for &entity in &carriers {
            world.entity_mut(entity).remove_by_id(id);
        }

        self.invalidate();
        Ok(carriers.len() as u32)
    }

    /// Stops a component declared from C# being found by its name, and leaves it on every entity
    /// that carries it, with what it holds: a component the code that declared it no longer does,
    /// kept until the code does again. Returns how many carry it.
    ///
    /// What [`strip_component`](Self::strip_component) does to the name, without taking anything
    /// off: a scene naming it finds nothing by the name, the list a component is added from leaves
    /// it out, and it is still called what it was by its id. A move off it later carries its values
    /// onto the component declared in its place.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotPlainData`] unless it was declared from C#.
    pub fn undeclare_component(&mut self, component: u32) -> AbyssResult<u32> {
        if !self.is_declared(component) {
            return Err(AbyssError::ComponentNotPlainData(component));
        }

        self.forget_declared_name(component);
        self.invalidate();

        let world = self.try_bevy_world_mut()?;
        Ok(carrying(world, ComponentId::new(component as usize)).len() as u32)
    }

    /// A declared component's field table, empty for one declared without one.
    fn fields_of(&self, component: u32) -> &[FieldDescriptor] {
        self.component_fields(component).unwrap_or_default()
    }

    /// [`move_component`](Self::move_component) where either is a list. Between two lists, each
    /// item is carried as a value is between two components; onto a list from a component that is
    /// none, the items are what [`items_from_fields`] reads, which is what a component kept from a
    /// scene while no code declared the list holds; and off a list onto one that is none, its
    /// items are let go of, and it starts as a new one does.
    fn move_list(
        &mut self,
        from: u32,
        to: u32,
        mapping: &FieldMapping,
        renamed: &[(String, String)],
    ) -> AbyssResult<u32> {
        let old_fields = self.fields_of(from).to_vec();
        let texts = self.text_store();
        let mut start = vec![0u8; self.component_size(to).unwrap_or(0) as usize];
        if !self.is_list(to) {
            self.start_value(to, &mut start)?;
        }

        let (from_item, to_item) = (self.list_item(from).cloned(), self.list_item(to).cloned());
        let world = self.try_bevy_world_mut()?;
        let (from_id, to_id) = (ComponentId::new(from as usize), ComponentId::new(to as usize));
        let old_size = world.components().get_info(from_id).map_or(0, |info| info.layout().size());
        let layout: Layout =
            world.components().get_info(to_id).map_or_else(Layout::new::<()>, |info| info.layout());

        let carriers = carrying(world, from_id);
        for &entity in &carriers {
            let items = match (&from_item, &to_item) {
                (Some(was), Some(now)) => {
                    let old = crate::list::header(world, entity, from_id)?.items().to_vec();
                    let size = (was.size as usize).max(1);
                    Some(
                        old.chunks(size)
                            .flat_map(|item| mapping.carry(&was.fields, item, &now.start, &texts))
                            .collect::<Vec<u8>>(),
                    )
                }
                (None, Some(now)) => {
                    let found = world.entity(entity);
                    let old = match found.get_by_id(from_id) {
                        // SAFETY: the pointer is to the entity's value of `from`, plain data
                        // `old_size` bytes long, copied before anything changes the entity.
                        Ok(value) => unsafe {
                            core::slice::from_raw_parts(value.as_ptr(), old_size).to_vec()
                        },
                        Err(_) => continue,
                    };
                    Some(items_from_fields(&old_fields, &old, now, renamed, &texts))
                }
                _ => None,
            };

            world.entity_mut(entity).remove_by_id(from_id);

            match (items, &to_item) {
                (Some(items), Some(now)) => {
                    let mut header = now.empty();
                    header.set(&items)?;
                    crate::list::insert(world, entity, to_id, header)?;
                }
                _ => {
                    let value = crate::world::ZeroedValue::holding(layout, &start);
                    // SAFETY: `value` is a value of `to`'s layout, and `to` was declared from C#
                    // as plain data, so any bytes of its layout are a value of it.
                    unsafe { world.entity_mut(entity).insert_by_id(to_id, value.owning_ptr()) };
                }
            }
        }

        self.invalidate();
        Ok(carriers.len() as u32)
    }
}

/// A list's items, read from a plain component's fields named as a scene names a list's: `Count`
/// for how many, and `[0].Position` for the first item's `Position`. An item's field none of them
/// names starts as a new item does, and a field of the component named otherwise is passed over.
fn items_from_fields(
    from: &[FieldDescriptor],
    old: &[u8],
    item: &crate::list::Item,
    renamed: &[(String, String)],
    texts: &Mutex<crate::text::Store>,
) -> Vec<u8> {
    let count = from
        .iter()
        .find(|field| field.name.to_bytes() == b"Count")
        .and_then(|field| {
            let at = field.offset as usize;
            old.get(at..at + field.kind.size() as usize).map(|bytes| decode(field.kind, bytes))
        })
        .filter(|count| count.is_finite() && *count > 0.0)
        .map_or(0, |count| count.min(f64::from(u16::MAX)) as usize);

    let mut items = Vec::with_capacity(count * item.size as usize);
    for at in 0..count {
        let prefix = format!("[{at}].");
        let own: Vec<FieldDescriptor> = from
            .iter()
            .filter_map(|field| {
                let name = field.name.to_str().ok()?.strip_prefix(&prefix)?;
                Some(FieldDescriptor { name: crate::reflect::try_intern_name(name)?, ..*field })
            })
            .collect();
        let mapping = FieldMapping::between(&own, &item.fields, renamed);
        items.extend(mapping.carry(&own, old, &item.start, texts));
    }

    items
}

/// Every entity that carries a component, whether or not a query would see it.
fn carrying(world: &bevy_ecs::world::World, component: ComponentId) -> Vec<Entity> {
    world
        .iter_entities()
        .filter(|found| found.contains_id(component))
        .map(|found| found.id())
        .collect()
}

#[cfg(test)]
mod tests {
    use bevy_ecs::entity_disabling::Disabled;

    use super::*;
    use crate::ComponentSpec;
    use crate::layout::DeclaredField;

    /// An sbyte, a short and a ushort are carried as the numbers they are, and one past an end is
    /// that end.
    #[test]
    fn small_whole_numbers_are_carried_as_they_are() {
        let through = |kind: FieldKind, value: f64| {
            let mut bytes = vec![0u8; kind.size() as usize];
            encode(kind, value, &mut bytes);
            (decode(kind, &bytes), bytes)
        };

        assert_eq!(through(FieldKind::I8, -5.0), (-5.0, (-5i8).to_ne_bytes().to_vec()));
        assert_eq!(through(FieldKind::I16, -1234.0), (-1234.0, (-1234i16).to_ne_bytes().to_vec()));
        assert_eq!(through(FieldKind::U16, 60000.0), (60000.0, 60000u16.to_ne_bytes().to_vec()));
        assert_eq!(through(FieldKind::I8, 300.0).0, 127.0);
        assert_eq!(through(FieldKind::I16, -1e9).0, -32768.0);
        assert_eq!(through(FieldKind::U16, -1.0).0, 0.0);
    }

    fn field(name: &str, offset: u32, kind: FieldKind, count: u32) -> DeclaredField {
        DeclaredField { name: name.to_string(), offset, kind, count }
    }

    /// `Wobble` as a game first declared it: a height, a speed and a phase, all floats.
    fn first(world: &mut AbyssWorld) -> u32 {
        world
            .register_component_described(
                &ComponentSpec::new("Wobble", 12, 4),
                &[
                    field("height", 0, FieldKind::F32, 1),
                    field("speed", 4, FieldKind::F32, 1),
                    field("phase", 8, FieldKind::F32, 1),
                ],
            )
            .unwrap()
    }

    /// And as it declares it after an edit: the speed moved first and made a whole number, the
    /// phase gone, a count of bobs new, and the height where it was.
    fn second(world: &mut AbyssWorld) -> u32 {
        world
            .register_component_described(
                &ComponentSpec::new("Wobble", 16, 4),
                &[
                    field("speed", 0, FieldKind::I32, 1),
                    field("height", 4, FieldKind::F32, 1),
                    field("bobs", 8, FieldKind::U64, 1),
                ],
            )
            .unwrap()
    }

    fn spawn(world: &mut AbyssWorld, component: u32, values: [f32; 3]) -> Entity {
        let bytes: Vec<u8> = values.iter().flat_map(|value| value.to_ne_bytes()).collect();
        let layout = Layout::from_size_align(12, 4).unwrap();
        let value = crate::world::ZeroedValue::holding(layout, &bytes);

        let bevy = world.bevy_world_mut();
        let mut spawned = bevy.spawn_empty();
        // SAFETY: a value of the declared component's layout, which is plain data.
        unsafe { spawned.insert_by_id(ComponentId::new(component as usize), value.owning_ptr()) };
        spawned.id()
    }

    fn read(world: &AbyssWorld, entity: Entity, component: u32) -> Vec<u8> {
        let mut bytes = vec![0u8; 16];
        let written = world.read_component(entity.to_bits(), component, &mut bytes).unwrap();
        bytes.truncate(written as usize);
        bytes
    }

    #[test]
    fn a_value_follows_its_field_s_name() {
        let mut world = AbyssWorld::new();
        let was = first(&mut world);
        let entity = spawn(&mut world, was, [0.25, 2.75, 1.5]);
        let now = second(&mut world);
        assert_ne!(was, now, "a second registration is a second component");

        assert_eq!(world.move_component(was, now, &[]).unwrap(), 1);

        let bytes = read(&world, entity, now);
        assert_eq!(i32::from_ne_bytes(bytes[0..4].try_into().unwrap()), 2, "converted, as typed");
        assert_eq!(f32::from_ne_bytes(bytes[4..8].try_into().unwrap()), 0.25, "moved, as it was");
        assert_eq!(u64::from_ne_bytes(bytes[8..16].try_into().unwrap()), 0, "new, from zero");

        let bevy = world.bevy_world();
        assert!(!bevy.entity(entity).contains_id(ComponentId::new(was as usize)), "taken off");
    }

    /// A field only the new component has starts as a new value of it does, its declaration's
    /// initializer, not at zero: a component kept from a scene while no code declared it holds only
    /// what the file wrote, and a file leaves out what a load gives.
    #[test]
    fn a_field_the_old_value_has_not_starts_as_a_new_one_does() {
        let mut world = AbyssWorld::new();
        let was = first(&mut world);
        let entity = spawn(&mut world, was, [0.25, 2.75, 1.5]);
        let now = second(&mut world);
        let start =
            [9i32.to_ne_bytes().as_slice(), &4.5f32.to_ne_bytes(), &7u64.to_ne_bytes()].concat();
        world.set_component_start(now, &start).unwrap();

        world.move_component(was, now, &[]).unwrap();

        let bytes = read(&world, entity, now);
        assert_eq!(i32::from_ne_bytes(bytes[0..4].try_into().unwrap()), 2, "the old value's");
        assert_eq!(f32::from_ne_bytes(bytes[4..8].try_into().unwrap()), 0.25, "the old value's");
        assert_eq!(u64::from_ne_bytes(bytes[8..16].try_into().unwrap()), 7, "as a new one starts");
    }

    /// The sample's `Wobble`, listed above `Orbit` before its scripts were built again, and there
    /// still after two rebuilds — rather than after everything registered since.
    #[test]
    fn a_component_loaded_again_is_listed_where_the_one_it_replaced_was() {
        let mut world = AbyssWorld::new();
        let was = first(&mut world);
        let orbit = world
            .register_component_described(
                &ComponentSpec::new("Orbit", 4, 4),
                &[field("radius", 0, FieldKind::F32, 1)],
            )
            .unwrap();

        let entity = spawn(&mut world, was, [0.25, 2.75, 1.5]);
        let radius = crate::world::ZeroedValue::holding(Layout::new::<f32>(), &2f32.to_ne_bytes());
        // SAFETY: a value of the declared component's layout, which is plain data.
        unsafe {
            world
                .bevy_world_mut()
                .entity_mut(entity)
                .insert_by_id(ComponentId::new(orbit as usize), radius.owning_ptr());
        }

        let listed = |world: &AbyssWorld| world.components_of(entity.to_bits()).unwrap();
        assert_eq!(listed(&world), [was, orbit]);

        let now = second(&mut world);
        world.move_component(was, now, &[]).unwrap();
        assert!(now > orbit, "registered after it");
        assert_eq!(listed(&world), [now, orbit], "and listed where the first was");

        let again = renamed(&mut world);
        world.move_component(now, again, &[]).unwrap();
        assert_eq!(listed(&world), [again, orbit], "however many times it is built again");
    }

    #[test]
    fn the_mapping_says_what_moves_what_is_converted_and_what_is_dropped() {
        let mut world = AbyssWorld::new();
        let (was, now) = (first(&mut world), second(&mut world));

        let mapping = world.component_mapping(was, now, &[]).unwrap();

        assert_eq!(mapping.offsets, [(0, 4, FieldKind::F32), (4, 0, FieldKind::I32)]);
        assert_eq!(mapping.dropped, ["phase"]);
        assert_eq!(mapping.converted, ["speed"]);
        assert_eq!(
            mapping.to_json(),
            r#"{"converted":["speed"],"dropped":["phase"],"offsets":[[0,4,0],[4,0,2]],"renamed":[]}"#
        );
    }

    /// Wobble with its height renamed: `[FormerlySerializedAs("height")] float lift`.
    fn renamed(world: &mut AbyssWorld) -> u32 {
        world
            .register_component_described(
                &ComponentSpec::new("Wobble", 12, 4),
                &[
                    field("lift", 0, FieldKind::F32, 1),
                    field("speed", 4, FieldKind::F32, 1),
                    field("phase", 8, FieldKind::F32, 1),
                ],
            )
            .unwrap()
    }

    fn height_is_lift() -> Vec<(String, String)> {
        vec![("height".to_owned(), "lift".to_owned())]
    }

    #[test]
    fn a_field_renamed_keeps_its_value_when_it_says_what_it_was_called() {
        let mut world = AbyssWorld::new();
        let was = first(&mut world);
        let entity = spawn(&mut world, was, [0.25, 2.75, 1.5]);
        let now = renamed(&mut world);

        let mapping = world.component_mapping(was, now, &height_is_lift()).unwrap();
        assert_eq!(mapping.renamed, [("height".to_owned(), "lift".to_owned())]);
        assert!(mapping.dropped.is_empty(), "{:?}", mapping.dropped);

        assert_eq!(world.move_component(was, now, &height_is_lift()).unwrap(), 1);
        assert_eq!(f32::from_ne_bytes(read(&world, entity, now)[0..4].try_into().unwrap()), 0.25);

        // And without saying so, it starts again.
        let other = first(&mut world);
        let fresh = spawn(&mut world, other, [0.5, 1.0, 1.0]);
        let again = renamed(&mut world);
        assert_eq!(world.component_mapping(other, again, &[]).unwrap().dropped, ["height"]);
        world.move_component(other, again, &[]).unwrap();
        assert_eq!(f32::from_ne_bytes(read(&world, fresh, again)[0..4].try_into().unwrap()), 0.0);
    }

    /// A field still there by its own name keeps its own value, and an old name fills only a field
    /// nothing else went into — so moving from the renamed component to itself, as a second build
    /// with nothing changed does, changes nothing.
    #[test]
    fn a_name_that_is_still_there_is_its_own_field_first() {
        let mut world = AbyssWorld::new();
        let was = renamed(&mut world);
        let entity = spawn(&mut world, was, [0.75, 2.0, 1.0]);
        let now = renamed(&mut world);

        let mapping = world.component_mapping(was, now, &height_is_lift()).unwrap();
        assert!(mapping.renamed.is_empty(), "lift is lift: {:?}", mapping.renamed);

        world.move_component(was, now, &height_is_lift()).unwrap();
        assert_eq!(f32::from_ne_bytes(read(&world, entity, now)[0..4].try_into().unwrap()), 0.75);

        // An old component with both names: each goes to its own, and the old one is dropped.
        let both = world
            .register_component_described(
                &ComponentSpec::new("Wobble", 8, 4),
                &[field("height", 0, FieldKind::F32, 1), field("lift", 4, FieldKind::F32, 1)],
            )
            .unwrap();
        let mapping = world.component_mapping(both, now, &height_is_lift()).unwrap();
        assert_eq!(mapping.dropped, ["height"], "lift was taken by its own name");
        assert!(mapping.renamed.is_empty());

        // And a new field given the old name back is its own field: the height goes to it, and
        // the lift that says it was called height starts again.
        let original = first(&mut world);
        let held = spawn(&mut world, original, [0.5, 1.0, 1.0]);
        let given_back = world
            .register_component_described(
                &ComponentSpec::new("Wobble", 8, 4),
                &[field("height", 0, FieldKind::F32, 1), field("lift", 4, FieldKind::F32, 1)],
            )
            .unwrap();
        world.move_component(original, given_back, &height_is_lift()).unwrap();
        let bytes = read(&world, held, given_back);
        assert_eq!(f32::from_ne_bytes(bytes[0..4].try_into().unwrap()), 0.5, "height is height");
        assert_eq!(f32::from_ne_bytes(bytes[4..8].try_into().unwrap()), 0.0, "and lift is new");
    }

    #[test]
    fn renames_cross_the_boundary_as_lines_of_two_names() {
        assert_eq!(
            renames_from("height\tlift\nspin\trate\n"),
            [("height".to_owned(), "lift".to_owned()), ("spin".to_owned(), "rate".to_owned()),]
        );
        assert!(renames_from("").is_empty());
        assert!(renames_from("half a line\n").is_empty(), "a line without both names is no rename");
    }

    #[test]
    fn an_entity_switched_off_moves_too() {
        let mut world = AbyssWorld::new();
        let was = first(&mut world);
        let entity = spawn(&mut world, was, [1.0, 1.0, 1.0]);
        world.bevy_world_mut().entity_mut(entity).insert(Disabled);
        let now = second(&mut world);

        assert_eq!(world.move_component(was, now, &[]).unwrap(), 1);
        assert_eq!(f32::from_ne_bytes(read(&world, entity, now)[4..8].try_into().unwrap()), 1.0);
    }

    #[test]
    fn stripping_takes_it_off_every_entity() {
        let mut world = AbyssWorld::new();
        let was = first(&mut world);
        let (one, two) = (spawn(&mut world, was, [0.0; 3]), spawn(&mut world, was, [0.0; 3]));
        world.bevy_world_mut().entity_mut(two).insert(Disabled);

        assert_eq!(world.strip_component(was).unwrap(), 2);

        let id = ComponentId::new(was as usize);
        assert!(!world.bevy_world().entity(one).contains_id(id));
        assert!(!world.bevy_world().entity(two).contains_id(id));
    }

    /// A component moved away from, or taken off, is no longer found by its name, nor listed to be
    /// added: no code declares it. A name registered again finds the new registration, and a
    /// component still says what it is called by its id.
    #[test]
    fn a_name_no_code_declares_finds_nothing() {
        let listed = |world: &AbyssWorld, name: &str| {
            world.addable_components().unwrap().iter().any(|(listed, _)| listed == name)
        };

        let mut world = AbyssWorld::new();
        let was = first(&mut world);
        let now = second(&mut world);
        world.move_component(was, now, &[]).unwrap();
        assert_eq!(world.component_by_name("Wobble"), Some(now), "registered again, by its name");

        let bob = world
            .register_component_described(
                &ComponentSpec::new("Bob", 12, 4),
                &[field("height", 0, FieldKind::F32, 1)],
            )
            .unwrap();
        world.move_component(now, bob, &[]).unwrap();
        assert_eq!(world.component_by_name("Wobble"), None, "renamed Bob");
        assert!(!listed(&world, "Wobble"));
        assert_eq!(world.component_by_name("Bob"), Some(bob));
        assert_eq!(world.component_name(now).as_deref(), Some("Wobble"), "by its id, still");

        world.strip_component(bob).unwrap();
        assert_eq!(world.component_by_name("Bob"), None, "taken out of the code");
        assert!(!listed(&world, "Bob"));
    }

    /// A component no code declares any more stays where it was, holding what it held, on hidden
    /// entities too; its name finds nothing and it is not listed to be added; and a move off it
    /// later carries its values onto what is declared in its place.
    #[test]
    fn a_component_undeclared_keeps_its_values_until_declared_again() {
        let listed = |world: &AbyssWorld, name: &str| {
            world.addable_components().unwrap().iter().any(|(listed, _)| listed == name)
        };

        let mut world = AbyssWorld::new();
        let was = first(&mut world);
        let (one, two) =
            (spawn(&mut world, was, [0.25, 2.0, 1.5]), spawn(&mut world, was, [0.5, 3.0, 1.5]));
        world.bevy_world_mut().entity_mut(two).insert(Disabled);
        let (held_one, held_two) = (read(&world, one, was), read(&world, two, was));

        assert_eq!(world.undeclare_component(was).unwrap(), 2);

        let id = ComponentId::new(was as usize);
        assert_eq!(read(&world, one, was), held_one, "what it held, kept");
        assert_eq!(read(&world, two, was), held_two, "and on a hidden entity");
        assert_eq!(world.component_by_name("Wobble"), None, "no code declares it");
        assert!(!listed(&world, "Wobble"));
        assert_eq!(world.component_name(was).as_deref(), Some("Wobble"), "by its id, still");
        assert_eq!(world.undeclare_component(was).unwrap(), 2, "saying so again changes nothing");

        let now = second(&mut world);
        assert_eq!(world.move_component(was, now, &[]).unwrap(), 2);

        for (entity, height, speed) in [(one, 0.25f32, 2i32), (two, 0.5, 3)] {
            let bytes = read(&world, entity, now);
            assert_eq!(i32::from_ne_bytes(bytes[0..4].try_into().unwrap()), speed);
            assert_eq!(f32::from_ne_bytes(bytes[4..8].try_into().unwrap()), height);
            assert!(!world.bevy_world().entity(entity).contains_id(id));
        }
    }

    #[test]
    fn a_component_not_declared_from_c_sharp_is_not_undeclared() {
        let mut world = AbyssWorld::new();
        let transform = world.component_by_name("Transform").unwrap();

        assert!(matches!(
            world.undeclare_component(transform),
            Err(AbyssError::ComponentNotPlainData(_))
        ));
        assert_eq!(world.component_by_name("Transform"), Some(transform));
    }

    #[test]
    fn only_what_c_sharp_declared_moves() {
        let mut world = AbyssWorld::new();
        let was = first(&mut world);
        let transform = world.component_by_name("Transform").unwrap();

        assert!(matches!(
            world.move_component(was, transform, &[]),
            Err(AbyssError::ComponentNotPlainData(id)) if id == transform
        ));
        assert!(matches!(
            world.strip_component(transform),
            Err(AbyssError::ComponentNotPlainData(_))
        ));
    }
}
