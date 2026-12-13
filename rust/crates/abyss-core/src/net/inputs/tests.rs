use bevy_ecs::component::Component;

use super::*;

/// A player's controls, as a game's C# input component would hold them.
#[repr(C)]
#[derive(Component, Clone, Copy, Debug, Default, PartialEq)]
struct Steer {
    x: f32,
    y: f32,
}

/// Too much for an input.
#[repr(C)]
#[derive(Component, Clone, Copy)]
struct Huge([u8; MOST_INPUT_BYTES + 1]);

/// A batch setting `component` to `steer`, as C# hands one over.
fn batch(component: ComponentId, steer: Steer) -> Vec<u8> {
    let mut batch = Vec::new();
    batch.extend_from_slice(&(component.index() as u32).to_le_bytes());
    batch.extend_from_slice(&8u32.to_le_bytes());
    batch.extend_from_slice(&steer.x.to_le_bytes());
    batch.extend_from_slice(&steer.y.to_le_bytes());
    batch
}

fn networked(owner: u64) -> Networked {
    Networked { id: owner + 100, owner, owner_moves: false }
}

#[test]
fn a_step_s_input_goes_to_the_entities_this_player_controls() {
    let mut world = World::new();
    let steer = world.register_component::<Steer>();
    let mine = world.spawn(Steer::default()).id();
    let owned = world.spawn((Steer::default(), networked(5))).id();
    let nobodys = world.spawn((Steer::default(), networked(0))).id();
    let theirs = world.spawn((Steer { x: 9.0, y: 9.0 }, networked(6))).id();
    let without = world.spawn(networked(5)).id();

    let mut inputs = Inputs::default();
    inputs.kind(&mut world, steer, 7).unwrap();
    let set = Steer { x: 0.5, y: -1.0 };
    inputs.commit(&mut world, 40, 5, &batch(steer, set)).unwrap();
    assert_eq!(inputs.step(), 40);
    let read = |world: &World, entity| *world.get::<Steer>(entity).unwrap();
    assert_eq!(read(&world, mine), set, "not networked: this player's");
    assert_eq!(read(&world, owned), set, "owned by this player");
    assert_eq!(read(&world, nobodys), Steer::default(), "owned by nobody");
    assert_eq!(read(&world, theirs), Steer::default(), "another player's reads zero");
    assert!(world.get::<Steer>(without).is_none(), "nothing added");

    inputs.commit(&mut world, 41, 5, &[]).unwrap();
    assert_eq!(read(&world, mine), Steer::default(), "a step that set none reads zero");
    assert_eq!(read(&world, owned), Steer::default());

    let later = world.spawn((Steer::default(), networked(5))).id();
    inputs.commit(&mut world, 42, 5, &batch(steer, set)).unwrap();
    assert_eq!(read(&world, later), set, "an entity spawned since takes it");

    inputs.kind(&mut world, steer, 0).unwrap();
    inputs.commit(&mut world, 43, 5, &[]).unwrap();
    assert_eq!(read(&world, later), set, "no longer an input");
}

#[test]
fn alone_every_entity_takes_the_input() {
    let mut world = World::new();
    let steer = world.register_component::<Steer>();
    let placed = world.spawn((Steer::default(), networked(0))).id();
    let plain = world.spawn(Steer::default()).id();

    let mut inputs = Inputs::default();
    inputs.kind(&mut world, steer, 7).unwrap();
    let set = Steer { x: 1.0, y: 0.0 };
    inputs.commit(&mut world, 1, 0, &batch(steer, set)).unwrap();
    assert_eq!(*world.get::<Steer>(placed).unwrap(), set, "no player's: owned by nobody, as it is");
    assert_eq!(*world.get::<Steer>(plain).unwrap(), set);
}

#[test]
fn an_input_is_small_and_a_value_its_size() {
    let mut world = World::new();
    let huge = world.register_component::<Huge>();
    let steer = world.register_component::<Steer>();
    let mut inputs = Inputs::default();
    assert!(inputs.kind(&mut world, huge, 7).is_err());

    inputs.kind(&mut world, steer, 8).unwrap();
    let entity = world.spawn(Steer { x: 3.0, y: 3.0 }).id();
    let mut short = batch(steer, Steer::default());
    short.truncate(short.len() - 1);
    assert!(inputs.commit(&mut world, 1, 0, &short).is_err(), "cut short");

    let mut wrong = Vec::new();
    wrong.extend_from_slice(&(steer.index() as u32).to_le_bytes());
    wrong.extend_from_slice(&4u32.to_le_bytes());
    wrong.extend_from_slice(&1f32.to_le_bytes());
    assert!(inputs.commit(&mut world, 1, 0, &wrong).is_err(), "not its size");
    assert_eq!(*world.get::<Steer>(entity).unwrap(), Steer { x: 3.0, y: 3.0 }, "nothing written");
    assert_eq!(inputs.step(), 0);
}
