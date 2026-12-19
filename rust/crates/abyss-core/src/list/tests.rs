//! Lists' tests: a header made room in, set, sized and copied; and a world's lists added, spawned,
//! given by commands, written, taken off and put back, kept by a snapshot, duplicated, cloned and
//! moved onto a component built again.

use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;

use super::*;
use crate::command::{CommandHeader, apply, reserve};
use crate::layout::{DeclaredField, FieldKind};
use crate::world::AbyssWorld;

/// An item of two fields, `Wait` and `Steps`, eight bytes in all.
const ITEM: u32 = 8;

fn waypoint_fields() -> Vec<DeclaredField> {
    vec![
        DeclaredField { name: "Wait".into(), offset: 0, kind: FieldKind::F32, count: 1 },
        DeclaredField { name: "Steps".into(), offset: 4, kind: FieldKind::I32, count: 1 },
    ]
}

/// One item's bytes.
fn item(wait: f32, steps: i32) -> Vec<u8> {
    [wait.to_ne_bytes(), steps.to_ne_bytes()].concat()
}

/// Items' bytes.
fn items(of: &[(f32, i32)]) -> Vec<u8> {
    of.iter().flat_map(|&(wait, steps)| item(wait, steps)).collect()
}

/// Items read back out of bytes.
fn read(bytes: &[u8]) -> Vec<(f32, i32)> {
    bytes
        .chunks(ITEM as usize)
        .map(|item| {
            (
                f32::from_ne_bytes(item[0..4].try_into().unwrap()),
                i32::from_ne_bytes(item[4..8].try_into().unwrap()),
            )
        })
        .collect()
}

/// A world with a list of waypoints declared, and an entity carrying an empty one.
fn world() -> (AbyssWorld, u32, u64) {
    let mut world = AbyssWorld::new();
    let path = world.register_list("Path", ITEM, 4, &waypoint_fields()).unwrap();
    let entity = world.bevy_world_mut().spawn_empty().id().to_bits();
    assert!(world.add_component(entity, path).unwrap());
    (world, path, entity)
}

fn held(world: &AbyssWorld, entity: u64, path: u32) -> Vec<(f32, i32)> {
    let mut out = vec![0u8; 64 * ITEM as usize];
    let count = world.read_list(entity, path, &mut out).unwrap();
    read(&out[..count as usize * ITEM as usize])
}

/// A header made room in keeps what it holds, twice as much room each time it needs more; set,
/// it holds as many items as it is given; sized up, each new item copies the last, or the start
/// where it held none; and its copy is a list of its own.
#[test]
fn a_header_grows_keeps_its_items_and_copies_into_one_of_its_own() {
    let mut header = ListHeader::empty(ITEM, 4);
    assert_eq!((header.count(), header.capacity, header.data.is_null()), (0, 0, true));

    header.resize(1, &item(0.5, 2)).unwrap();
    assert_eq!(read(header.items()), [(0.5, 2)], "the start where it held none");
    assert_eq!(header.capacity, 4, "room for four the first time");

    header.resize(6, &item(9.0, 9)).unwrap();
    assert_eq!(read(header.items()), vec![(0.5, 2); 6], "each new one a copy of the last");
    assert_eq!(header.capacity, 8, "twice as much room");

    header.set(&items(&[(1.0, 1), (2.0, 2), (3.0, 3)])).unwrap();
    assert_eq!(read(header.items()), [(1.0, 1), (2.0, 2), (3.0, 3)]);
    assert!(matches!(header.set(&[0; 5]), Err(AbyssError::InvalidLayout { .. })));

    let mut copy = header.copy();
    assert_ne!(copy.data, header.data);
    copy.items_mut()[0] = 0;
    copy.resize(1, &[]).unwrap();
    assert_eq!(read(header.items()), [(1.0, 1), (2.0, 2), (3.0, 3)], "the copy is its own");

    // A `len` written past the room is read as the room.
    header.len = 99;
    assert_eq!(header.count(), header.capacity);

    header.free();
    copy.free();
    assert_eq!((header.count(), header.data.is_null()), (0, true));
}

/// Registered, a list is found by its name, can be added and is never plain data; added, it is
/// empty; its items are set, written, sized and read; and what is past them is refused, as a
/// write of its bytes as a component is.
#[test]
fn a_list_is_added_empty_and_its_items_are_set_written_and_sized() {
    let (mut world, path, entity) = world();
    assert_eq!(world.component_by_name("Path"), Some(path));
    let traits = world.component_traits(path).unwrap();
    assert_ne!(traits & crate::inspect::COMPONENT_IS_LIST, 0);
    assert_ne!(traits & crate::inspect::COMPONENT_CAN_BE_ADDED, 0);
    assert_eq!(traits & crate::inspect::COMPONENT_IS_PLAIN_DATA, 0);
    assert!(world.component_fields(path).is_none(), "its items' fields are the item's");
    assert_eq!(world.list_item(path).unwrap().fields.len(), 2);

    assert_eq!(world.list_len(entity, path).unwrap(), 0);
    assert!(!world.add_component(entity, path).unwrap(), "carried already");

    world.set_list(entity, path, &items(&[(1.0, 1), (2.0, 2)])).unwrap();
    world.write_list(entity, path, ITEM + 4, &7i32.to_ne_bytes()).unwrap();
    assert_eq!(held(&world, entity, path), [(1.0, 1), (2.0, 7)]);

    world.set_component_start(path, &item(0.25, 4)).unwrap();
    world.resize_list(entity, path, 3).unwrap();
    assert_eq!(held(&world, entity, path), [(1.0, 1), (2.0, 7), (2.0, 7)]);
    world.resize_list(entity, path, 0).unwrap();
    world.resize_list(entity, path, 1).unwrap();
    assert_eq!(held(&world, entity, path), [(0.25, 4)], "a new item as it starts");

    assert!(matches!(
        world.write_list(entity, path, ITEM, &[0; 4]),
        Err(AbyssError::ListOutOfRange { end: 12, held: 8, .. })
    ));
    assert!(matches!(
        world.write_component(entity, path, 0, &[0; 4]),
        Err(AbyssError::ComponentNotWritable(_))
    ));
    let plain = world.register_component(&crate::component::ComponentSpec::new("Speed", 4, 4));
    assert!(matches!(
        world.list_len(entity, plain.unwrap()),
        Err(AbyssError::ComponentNotAList(_))
    ));
    assert_eq!(world.entity_count(), 1, "the resource saying which are lists is the engine's");
}

/// Spawned with a list, each entity has an empty one of its own; a command buffer's spawn gives
/// one empty whatever bytes it sent for it, its add leaves a list an entity has as it is, and its
/// set gives one its items.
#[test]
fn spawns_and_commands_give_each_entity_an_empty_list_of_its_own() {
    let (mut world, path, _) = world();
    let spawned = world.spawn_batch(&[path], 3).unwrap();
    world.set_list(spawned[0].to_bits(), path, &items(&[(1.0, 1)])).unwrap();
    assert_eq!(held(&world, spawned[0].to_bits(), path), [(1.0, 1)]);
    assert!(held(&world, spawned[1].to_bits(), path).is_empty());

    let archetype = world.register_archetype(&[path]).unwrap();
    let spec = world.archetypes().get(archetype).unwrap().clone();
    let ids = reserve(&world, 1);
    let (offsets, total) = spec.column_offsets(1);
    let mut data = vec![0xFFu8; total];
    data[..8].copy_from_slice(&ids[0].to_ne_bytes());
    assert_eq!(offsets[0], 8);
    let headers = [CommandHeader { kind: 0, archetype, count: 1, data_offset: 0 }];
    // SAFETY: `data` holds the payload the header describes; the list's bytes are not read.
    unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();
    assert!(held(&world, ids[0], path).is_empty(), "the bytes sent for a list are passed over");

    // Add the list to one that has it, holding an item, and to one that has none.
    let bare = world.bevy_world_mut().spawn_empty().id().to_bits();
    let (_, total) = spec.column_offsets(2);
    let mut data = vec![0xFFu8; total];
    data[..8].copy_from_slice(&spawned[0].to_bits().to_ne_bytes());
    data[8..16].copy_from_slice(&bare.to_ne_bytes());
    let headers = [CommandHeader { kind: 2, archetype, count: 2, data_offset: 0 }];
    // SAFETY: as above.
    let outcome = unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();
    assert_eq!(outcome.added, 2);
    assert_eq!(held(&world, spawned[0].to_bits(), path), [(1.0, 1)], "kept as it was");
    assert!(held(&world, bare, path).is_empty());

    // Set the list of one, and of one that has gone, which is passed over.
    let given = items(&[(5.0, 5), (6.0, 6)]);
    let mut data = Vec::new();
    data.extend(bare.to_ne_bytes());
    data.extend(2u64.to_ne_bytes());
    data.extend(&given);
    let gone = spawned[2];
    world.despawn(gone);
    let at = data.len() as u32;
    data.extend(gone.to_bits().to_ne_bytes());
    data.extend(1u64.to_ne_bytes());
    data.extend(item(9.0, 9));
    let headers = [
        CommandHeader { kind: 12, archetype: path, count: 1, data_offset: 0 },
        CommandHeader { kind: 12, archetype: path, count: 1, data_offset: at },
    ];
    // SAFETY: as above.
    let outcome = unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();
    assert_eq!(outcome.added, 1);
    assert_eq!(held(&world, bare, path), [(5.0, 5), (6.0, 6)]);

    // A set that says more items than it carries is refused whole.
    let short = [CommandHeader { kind: 12, archetype: path, count: 1, data_offset: 0 }];
    // SAFETY: the buffer is shorter than the header says, which pass 1 refuses before reading it.
    let refused = unsafe { apply(&mut world, &short, data.as_ptr(), 24) };
    assert!(matches!(refused, Err(AbyssError::CommandOutOfBounds { .. })));
}

/// Taken off, a list is kept with its items and put back holding them, an undo and a redo over;
/// a snapshot keeps its items, says when they change, and puts them back, on an entity that went
/// too; a duplicate's list is a copy of its own, and so is a clone's.
#[test]
fn a_list_is_kept_put_back_and_copied_whole() {
    let (mut world, path, entity) = world();
    world.set_list(entity, path, &items(&[(1.0, 1), (2.0, 2)])).unwrap();

    assert_eq!(world.take_components(entity, &[path], 7).unwrap(), 1);
    assert!(world.list_len(entity, path).is_err());
    assert_eq!(world.restore_components(entity, 7).unwrap(), 1);
    assert_eq!(held(&world, entity, path), [(1.0, 1), (2.0, 2)]);
    world.take_components(entity, &[path], 7).unwrap();
    world.restore_components(entity, 7).unwrap();
    assert_eq!(held(&world, entity, path), [(1.0, 1), (2.0, 2)], "and again");

    let other = world.bevy_world_mut().spawn_empty().id().to_bits();
    world.add_component(other, path).unwrap();
    world.set_list(other, path, &items(&[(8.0, 8)])).unwrap();
    let mut snapshot = world.snapshot(&[]).unwrap();
    assert!(!world.snapshot_changed(&mut snapshot).unwrap());
    world.write_list(entity, path, 0, &3.0f32.to_ne_bytes()).unwrap();
    assert!(world.snapshot_changed(&mut snapshot).unwrap());
    let said = snapshot.changed(world.bevy_world()).unwrap();
    assert!(said.starts_with("Path on"), "{said}");
    world.resize_list(entity, path, 5).unwrap();
    world.despawn(Entity::from_bits(other));
    let restored = world.restore(&mut snapshot).unwrap();
    assert_eq!(held(&world, entity, path), [(1.0, 1), (2.0, 2)]);
    let (_, back) = restored.respawned[0];
    assert_eq!(held(&world, back.to_bits(), path), [(8.0, 8)]);

    world.keep_entities(entity, 9).unwrap();
    let (_, copy) = world.put_back_entities(9).unwrap()[0];
    world.write_list(copy, path, 0, &4.0f32.to_ne_bytes()).unwrap();
    assert_eq!(held(&world, copy, path), [(4.0, 1), (2.0, 2)]);
    assert_eq!(held(&world, entity, path), [(1.0, 1), (2.0, 2)], "the duplicate is its own");
    assert!(world.taken_unkept(9).is_empty(), "nothing went unkept");

    let bevy = world.bevy_world_mut();
    let cloned = bevy.spawn_empty().id();
    bevy.entity_mut(Entity::from_bits(entity)).clone_with_opt_out(cloned, |_| {});
    world.write_list(cloned.to_bits(), path, 0, &6.0f32.to_ne_bytes()).unwrap();
    assert_eq!(held(&world, cloned.to_bits(), path), [(6.0, 1), (2.0, 2)]);
    assert_eq!(held(&world, entity, path), [(1.0, 1), (2.0, 2)], "the clone is its own");
}

/// Reset, a list is emptied where it is, as a new one starts, and an undo fills it again with what
/// it held, a redo and an undo over.
#[test]
fn a_reset_list_is_emptied_and_an_undo_fills_it_again() {
    let (mut world, path, entity) = world();
    world.set_list(entity, path, &items(&[(1.0, 1), (2.0, 2)])).unwrap();

    for _ in 0..2 {
        assert_eq!(world.reset_components(entity, &[path], 7).unwrap(), 1);
        assert_eq!(world.list_len(entity, path).unwrap(), 0, "carried, and empty");

        assert_eq!(world.undo_reset(entity, 7).unwrap(), 1);
        assert_eq!(held(&world, entity, path), [(1.0, 1), (2.0, 2)]);
    }
}

/// Built again with a field added and one renamed, a list's items are carried item by item; one
/// kept from a scene while no code declared it, as \`Count\` and \`[0].Wait\`, becomes the list again;
/// and one declared a component now starts as one.
#[test]
fn a_list_moves_onto_the_one_built_again() {
    let (mut world, path, entity) = world();
    world.set_list(entity, path, &items(&[(1.5, 3), (2.5, 4)])).unwrap();

    let again = world
        .register_list(
            "Path",
            12,
            4,
            &[
                DeclaredField { name: "Label".into(), offset: 0, kind: FieldKind::U32, count: 1 },
                DeclaredField { name: "Wait".into(), offset: 4, kind: FieldKind::F32, count: 1 },
                DeclaredField { name: "Count".into(), offset: 8, kind: FieldKind::I32, count: 1 },
            ],
        )
        .unwrap();
    world
        .set_component_start(again, &[[7u8, 0, 0, 0], 0f32.to_ne_bytes(), [0; 4]].concat())
        .unwrap();
    let renamed = [("Steps".to_owned(), "Count".to_owned())];
    let mapping = world.component_mapping(path, again, &renamed).unwrap();
    assert_eq!(mapping.renamed, renamed);
    assert_eq!(world.move_component(path, again, &renamed).unwrap(), 1);
    let mut out = [0u8; 24];
    assert_eq!(world.read_list(entity, again, &mut out).unwrap(), 2);
    let word = |at: usize| u32::from_ne_bytes(out[at..at + 4].try_into().unwrap());
    assert_eq!((word(0), f32::from_bits(word(4)), word(8)), (7, 1.5, 3));
    assert_eq!((word(12), f32::from_bits(word(16)), word(20)), (7, 2.5, 4));
    assert_eq!(world.component_by_name("Path"), Some(again));

    // Kept from a scene as numbers, the way a list's fields are named there.
    let mut kept = AbyssWorld::new();
    let stand_in = kept
        .register_component_described(
            &crate::component::ComponentSpec::new("Path", 24, 8),
            &[
                DeclaredField { name: "Count".into(), offset: 0, kind: FieldKind::F64, count: 1 },
                DeclaredField {
                    name: "[0].Wait".into(),
                    offset: 8,
                    kind: FieldKind::F64,
                    count: 1,
                },
                DeclaredField {
                    name: "[1].Steps".into(),
                    offset: 16,
                    kind: FieldKind::F64,
                    count: 1,
                },
            ],
        )
        .unwrap();
    let held_entity = kept.bevy_world_mut().spawn_empty().id().to_bits();
    kept.add_component(held_entity, stand_in).unwrap();
    let values = [2.0f64.to_ne_bytes(), 0.75f64.to_ne_bytes(), 6.0f64.to_ne_bytes()].concat();
    kept.write_component(held_entity, stand_in, 0, &values).unwrap();
    kept.undeclare_component(stand_in).unwrap();
    let declared = kept.register_list("Path", ITEM, 4, &waypoint_fields()).unwrap();
    kept.set_component_start(declared, &item(0.0, 1)).unwrap();
    kept.move_component(stand_in, declared, &[]).unwrap();
    assert_eq!(held(&kept, held_entity, declared), [(0.75, 1), (0.0, 6)]);

    // And off a list onto a component that is none.
    let plain = kept
        .register_component_described(&crate::component::ComponentSpec::new("Path", 4, 4), &[])
        .unwrap();
    kept.move_component(declared, plain, &[]).unwrap();
    let found = kept.bevy_world().entity(Entity::from_bits(held_entity));
    assert!(found.contains_id(ComponentId::new(plain as usize)));
    assert!(!found.contains_id(ComponentId::new(declared as usize)));
}
