//! Texts' tests: made, shared and read; let go of when nothing holds them, never before the round
//! they were made in is over; held by components, lists' items and kept copies.

use std::collections::HashSet;

use super::*;
use crate::component::ComponentSpec;
use crate::error::AbyssError;
use crate::layout::{DeclaredField, FieldKind};
use crate::world::AbyssWorld;

/// Made, a text reads as itself; made again, it is the same handle; empty is zero, and reads empty.
#[test]
fn a_text_is_made_once_and_read() {
    let mut store = Store::default();
    let hello = store.make("hello");
    assert_ne!(hello, 0);
    assert_eq!(store.make("hello"), hello);
    assert_eq!(store.read(hello), Some("hello"));
    assert_eq!(store.make(""), 0);
    assert_eq!(store.read(0), Some(""));
    assert_eq!(store.read(hello + 1), None, "a slot never made");
    assert_eq!(store.len(), 1);
}

/// A sweep lets go of what nothing holds that was made before its round, and keeps what is held,
/// pinned or made in it; a slot made again is a generation on, so the old handle reads as gone.
#[test]
fn a_sweep_lets_go_of_what_nothing_holds() {
    let mut store = Store::default();
    let (held, pinned, loose) = (store.make("held"), store.make("pinned"), store.make("loose"));
    assert!(store.pin(pinned));

    assert_eq!(store.sweep(&HashSet::from([held])), 0, "all made in this round");
    let made_since = store.make("made since");
    assert_eq!(store.sweep(&HashSet::from([held])), 1);
    assert_eq!((store.read(loose), store.read(held)), (None, Some("held")));
    assert_eq!((store.read(pinned), store.read(made_since)), (Some("pinned"), Some("made since")));

    store.unpin(pinned);
    store.sweep(&HashSet::new());
    assert_eq!(store.read(pinned), None);
    let again = store.make("again");
    let old = [held, pinned, loose, made_since];
    assert!(!old.contains(&again), "a slot made again is a generation on");
    assert!(old.iter().all(|&text| store.read(text).is_none()), "old handles to reused slots");
    assert_eq!(store.read(again), Some("again"));
}

/// A component and a list holding a text, in a world.
fn world() -> (AbyssWorld, u32, u32, u64) {
    let mut world = AbyssWorld::new();
    let sign = world
        .register_component_described(
            &ComponentSpec::new("Sign", 16, 8),
            &[
                DeclaredField { name: "Size".into(), offset: 0, kind: FieldKind::F32, count: 1 },
                DeclaredField {
                    name: "Caption".into(),
                    offset: 8,
                    kind: FieldKind::Text,
                    count: 1,
                },
            ],
        )
        .unwrap();
    let lines = world
        .register_list(
            "Lines",
            8,
            8,
            &[DeclaredField { name: "Line".into(), offset: 0, kind: FieldKind::Text, count: 1 }],
        )
        .unwrap();
    let entity = world.bevy_world_mut().spawn_empty().id().to_bits();
    world.add_component(entity, sign).unwrap();
    world.add_component(entity, lines).unwrap();
    (world, sign, lines, entity)
}

/// Frames until a sweep is due and has run.
fn sweep(world: &mut AbyssWorld) {
    for _ in 0..FRAMES_BEFORE_SWEEP {
        world.tick();
    }
}

fn caption(world: &AbyssWorld, entity: u64, sign: u32) -> u64 {
    let mut bytes = [0u8; 16];
    world.read_component(entity, sign, &mut bytes).unwrap();
    u64::from_ne_bytes(bytes[8..16].try_into().unwrap())
}

/// What a component's field and a list's item hold lives on; a text nothing holds goes two sweeps
/// after it was made; the engine counts the texts' resource as its own.
#[test]
fn a_text_lives_while_a_component_or_an_item_holds_it() {
    let (mut world, sign, lines, entity) = world();
    let (held, line, loose) =
        (world.make_text("Exit"), world.make_text("Hello there"), world.make_text("Gone soon"));
    world.write_component(entity, sign, 8, &held.to_ne_bytes()).unwrap();
    world.set_list(entity, lines, &line.to_ne_bytes()).unwrap();

    sweep(&mut world);
    world.make_text("a frame's");
    sweep(&mut world);

    assert_eq!(world.text_of(caption(&world, entity, sign)).unwrap(), "Exit");
    assert_eq!(world.text_of(line).unwrap(), "Hello there");
    assert!(matches!(world.text_of(loose), Err(AbyssError::TextGone(_))));
    assert_eq!(world.entity_count(), 1);
}

/// A snapshot and a component taken off hold the texts they keep: the old text reads after the
/// component was given another and sweeps ran, and is the component's again once put back.
#[test]
fn a_kept_copy_holds_its_texts() {
    let (mut world, sign, _, entity) = world();
    let first = world.make_text("First");
    world.write_component(entity, sign, 8, &first.to_ne_bytes()).unwrap();

    let mut snapshot = world.snapshot(&[]).unwrap();
    let second = world.make_text("Second");
    world.write_component(entity, sign, 8, &second.to_ne_bytes()).unwrap();
    for _ in 0..3 {
        world.make_text("busy");
        sweep(&mut world);
    }
    assert_eq!(world.text_of(first).unwrap(), "First", "the snapshot holds it");

    world.restore(&mut snapshot).unwrap();
    assert_eq!(caption(&world, entity, sign), first);
    drop(snapshot);
    for _ in 0..3 {
        world.make_text("busy");
        sweep(&mut world);
    }
    assert!(matches!(world.text_of(second), Err(AbyssError::TextGone(_))));
    assert_eq!(world.text_of(first).unwrap(), "First", "the component holds it");

    world.take_components(entity, &[sign], 4).unwrap();
    for _ in 0..3 {
        world.make_text("busy");
        sweep(&mut world);
    }
    assert_eq!(world.text_of(first).unwrap(), "First", "what is kept to put back holds it");
    world.restore_components(entity, 4).unwrap();
    assert_eq!(caption(&world, entity, sign), first);
}

/// A rebuild carries a text onto a text, and drops one whose field is a number now.
#[test]
fn a_text_is_carried_only_onto_a_text() {
    let (mut world, sign, _, entity) = world();
    let text = world.make_text("Kept");
    world.write_component(entity, sign, 8, &text.to_ne_bytes()).unwrap();

    let again = world
        .register_component_described(
            &ComponentSpec::new("Sign", 16, 8),
            &[
                DeclaredField {
                    name: "Caption".into(),
                    offset: 0,
                    kind: FieldKind::Text,
                    count: 1,
                },
                DeclaredField { name: "Size".into(), offset: 8, kind: FieldKind::Text, count: 1 },
            ],
        )
        .unwrap();
    let mapping = world.component_mapping(sign, again, &[]).unwrap();
    assert_eq!(mapping.dropped, ["Size"]);
    world.move_component(sign, again, &[]).unwrap();
    let mut bytes = [0u8; 16];
    world.read_component(entity, again, &mut bytes).unwrap();
    assert_eq!(u64::from_ne_bytes(bytes[0..8].try_into().unwrap()), text);
}

/// A rebuild carries a text onto a field of bytes, as a fixed text's room is, as its UTF-8 cut short
/// at a character where the room ends, the rest zero; and the bytes back onto a text, as what they
/// say up to their first zero.
#[test]
fn a_text_and_a_fixed_texts_bytes_are_carried_onto_each_other() {
    let (mut world, sign, _, entity) = world();
    let text = world.make_text("Gate ждёт");
    world.write_component(entity, sign, 8, &text.to_ne_bytes()).unwrap();

    let declared = |kind: FieldKind, count: u32| {
        [
            DeclaredField { name: "Size".into(), offset: 0, kind: FieldKind::F32, count: 1 },
            DeclaredField { name: "Caption".into(), offset: 8, kind, count },
        ]
    };
    let fixed = world
        .register_component_described(
            &ComponentSpec::new("Sign", 16, 8),
            &declared(FieldKind::U8, 8),
        )
        .unwrap();
    let mapping = world.component_mapping(sign, fixed, &[]).unwrap();
    assert_eq!(
        (mapping.dropped.len(), mapping.converted.as_slice()),
        (0, ["Caption".to_string()].as_slice())
    );
    world.move_component(sign, fixed, &[]).unwrap();
    let mut bytes = [0u8; 16];
    world.read_component(entity, fixed, &mut bytes).unwrap();
    assert_eq!(&bytes[8..16], "Gate ж\0".as_bytes(), "cut where the next character would not fit");

    let shared = world
        .register_component_described(
            &ComponentSpec::new("Sign", 16, 8),
            &declared(FieldKind::Text, 1),
        )
        .unwrap();
    world.move_component(fixed, shared, &[]).unwrap();
    world.read_component(entity, shared, &mut bytes).unwrap();
    assert_eq!(
        world.text_of(u64::from_ne_bytes(bytes[8..16].try_into().unwrap())).unwrap(),
        "Gate ж"
    );
}

/// Made on several threads at once through the world's store, equal texts share one handle and
/// each reads as itself, with no world borrowed; the store outlives the world while it is held.
#[test]
fn texts_are_made_on_several_threads() {
    let world = AbyssWorld::new();
    let store = world.text_store();
    let made: Vec<Vec<TextHandle>> = std::thread::scope(|scope| {
        let threads: Vec<_> = (0..8)
            .map(|_| {
                let store = store.clone();
                scope.spawn(move || {
                    (0..200).map(|at| lock(&store).make(&format!("line {}", at % 50))).collect()
                })
            })
            .collect();
        threads.into_iter().map(|thread| thread.join().unwrap()).collect()
    });

    assert!(made.windows(2).all(|pair| pair[0] == pair[1]), "equal texts share a handle");
    assert_eq!(lock(&store).len(), 50);
    assert_eq!(world.text_of(made[0][7]).unwrap(), "line 7");
    drop(world);
    assert_eq!(lock(&store).read(made[0][7]), Some("line 7"));
}

/// Where no component holds texts, nothing holds any: what was made goes at the sweep after it.
#[test]
fn a_world_whose_components_hold_no_texts_lets_go_of_them() {
    let mut world = AbyssWorld::new();
    let made = world.make_text("nobody's");
    sweep(&mut world);
    assert_eq!(world.text_of(made).unwrap(), "nobody's", "made in the round swept");
    world.make_text("another");
    sweep(&mut world);
    assert!(matches!(world.text_of(made), Err(AbyssError::TextGone(_))));
    assert_eq!(world.texts_swept(), 1);
}

/// A kept copy dropped holds its text no more: a snapshot let go of without being put back, the
/// text only it held goes at the sweeps after.
#[test]
fn a_kept_copy_lets_go_as_it_is_dropped() {
    let (mut world, sign, _, entity) = world();
    let first = world.make_text("First");
    world.write_component(entity, sign, 8, &first.to_ne_bytes()).unwrap();
    let snapshot = world.snapshot(&[]).unwrap();
    let second = world.make_text("Second");
    world.write_component(entity, sign, 8, &second.to_ne_bytes()).unwrap();
    drop(snapshot);
    for _ in 0..2 {
        world.make_text("busy");
        sweep(&mut world);
    }

    assert!(matches!(world.text_of(first), Err(AbyssError::TextGone(_))));
    assert_eq!(world.text_of(second).unwrap(), "Second");
}

/// A sweep is due once 64 texts were made since the last, or 60 frames passed with any made, and
/// never while none were.
#[test]
fn a_sweep_is_due_after_many_texts_or_many_frames() {
    let mut store = Store::default();
    assert!((0..1000).all(|_| !store.due()), "none made");

    for at in 0..MADE_BEFORE_SWEEP - 1 {
        store.make(&format!("text {at}"));
    }
    assert!(!store.due());
    store.make("one more");
    assert!(store.due());
    store.sweep(&HashSet::new());

    store.make("alone");
    assert!((1..FRAMES_BEFORE_SWEEP).all(|_| !store.due()));
    assert!(store.due());
}
