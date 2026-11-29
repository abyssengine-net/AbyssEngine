//! Two Bevy components a C# system reads that no field table can describe: an entity's children,
//! a list Bevy keeps (`Children(Vec<Entity>)`), and its name (`Name`, a string).
//!
//! # Read where Bevy keeps them
//!
//! A field table is numbers at byte offsets ([`crate::reflect`]), and neither is: a `Vec` and a
//! string hold pointers to their contents, laid out as Rust lays them out, which is no contract.
//! So C# is not given their layout; a column of either holds each value where Bevy stores it, and
//! these read one from a pointer to it, through the type itself. They take no world, so a system
//! reads them on whichever thread runs it, as a list's header is grown without one
//! ([`crate::list::ListHeader::reserve`]).
//!
//! Read, never written. Children change only as their `ChildOf` does, through commands that keep
//! the hierarchy consistent, and a name through a command too
//! ([`crate::command::CommandKind::SetName`]): writing either in place would skip the hooks Bevy
//! maintains them with.

use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::Children;
use bevy_ecs::name::Name;

// An `Entity` is two `u32`s laid out as one `u64`, the bits its `to_bits` packs, which is the id
// C# knows it by (bevy_ecs 0.20.1, `src/entity/mod.rs:423-431` and `:566-568`).
const _: () = assert!(size_of::<Entity>() == 8 && align_of::<Entity>() == 8);

/// The children a `Children` value holds, in order, as the ids C# knows entities by.
///
/// # Safety
///
/// `value` must point at a `Children` in Bevy's storage that nothing changes or takes away while
/// the slice is held.
pub unsafe fn children_at<'a>(value: *const u8) -> &'a [u64] {
    // SAFETY: forwarded to the caller.
    let children: &'a [Entity] = unsafe { &*value.cast::<Children>() };
    // SAFETY: an `Entity` is eight bytes holding the bits of its id (asserted above), so a slice
    // of them is a slice of as many `u64`s.
    unsafe { core::slice::from_raw_parts(children.as_ptr().cast::<u64>(), children.len()) }
}

/// The text a `Name` value holds.
///
/// # Safety
///
/// `value` must point at a `Name` in Bevy's storage that nothing changes or takes away while the
/// text is held.
pub unsafe fn name_at<'a>(value: *const u8) -> &'a str {
    // SAFETY: forwarded to the caller.
    unsafe { &*value.cast::<Name>() }.as_str()
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::world::AbyssWorld;

    /// A parent's children are read from where Bevy keeps them, in order, as their ids; its name
    /// as its text; and the world says the same of the parent as a column does.
    #[test]
    fn children_and_a_name_are_read_where_bevy_keeps_them() {
        let mut world = AbyssWorld::new();
        let bevy = world.bevy_world_mut();
        let parent = bevy.spawn(Name::new("Squad")).id();
        let first = bevy.spawn(bevy_ecs::hierarchy::ChildOf(parent)).id();
        let second = bevy.spawn(bevy_ecs::hierarchy::ChildOf(parent)).id();

        let found = bevy.entity(parent);
        let children = found.get_ref::<Children>().unwrap();
        // SAFETY: a pointer to the parent's `Children`, which nothing changes while it is read.
        let read = unsafe { children_at((&raw const *children).cast::<u8>()) };
        assert_eq!(read, [first.to_bits(), second.to_bits()]);

        let name = found.get_ref::<Name>().unwrap();
        // SAFETY: as above.
        assert_eq!(unsafe { name_at((&raw const *name).cast::<u8>()) }, "Squad");

        assert_eq!(
            world.children_of(parent.to_bits()).unwrap(),
            [first.to_bits(), second.to_bits()]
        );
        assert!(world.children_of(first.to_bits()).unwrap().is_empty());
    }

    /// A name set by command is the entity's, none takes it away, one for an entity that has gone
    /// is passed over, and one that is not UTF-8 or reaches past the buffer is refused whole.
    #[test]
    fn a_command_names_an_entity_and_takes_its_name_away() {
        use crate::command::{CommandHeader, apply};
        use crate::error::AbyssError;

        let mut world = AbyssWorld::new();
        let named = world.bevy_world_mut().spawn_empty().id();
        let gone = world.bevy_world_mut().spawn_empty().id();
        world.bevy_world_mut().despawn(gone);

        let said = |entity: Entity, name: &[u8]| {
            let mut data = entity.to_bits().to_ne_bytes().to_vec();
            data.extend((name.len() as u64).to_ne_bytes());
            data.extend(name);
            data
        };
        // Each command's payload starts aligned, as a C# buffer reserves it.
        let mut data = said(named, "Captain".as_bytes());
        data.resize(data.len().next_multiple_of(16), 0);
        let at = data.len() as u32;
        data.extend(said(gone, b"Ghost"));
        let headers = [
            CommandHeader { kind: 13, archetype: 0, count: 1, data_offset: 0 },
            CommandHeader { kind: 13, archetype: 0, count: 1, data_offset: at },
        ];
        // SAFETY: the buffer holds what each header says.
        let outcome = unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();
        assert_eq!(outcome.added, 1);
        assert_eq!(world.entity_name(named.to_bits()).unwrap(), Some("Captain"));

        let none = said(named, b"");
        let one = [CommandHeader { kind: 13, archetype: 0, count: 1, data_offset: 0 }];
        // SAFETY: as above.
        unsafe { apply(&mut world, &one, none.as_ptr(), none.len()) }.unwrap();
        assert_eq!(world.entity_name(named.to_bits()).unwrap(), None);

        let broken = said(named, &[0xFF, 0xFE]);
        // SAFETY: as above; the bytes are refused before anything is applied.
        let refused = unsafe { apply(&mut world, &one, broken.as_ptr(), broken.len()) };
        assert!(matches!(refused, Err(AbyssError::InvalidUtf8)));
        // A buffer cut short of the name, past whose end lie bytes no UTF-8 reads: refused for
        // its length, before any of them is read.
        let cut = said(named, &[b'A', 0xFF, 0xFF]);
        // SAFETY: the buffer is shorter than the length says, which pass 1 refuses before reading
        // it.
        let short = unsafe { apply(&mut world, &one, cut.as_ptr(), 17) };
        assert!(matches!(short, Err(AbyssError::CommandOutOfBounds { .. })));
        assert_eq!(world.entity_name(named.to_bits()).unwrap(), None);
    }
}
