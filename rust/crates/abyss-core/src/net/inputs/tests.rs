use bevy_ecs::component::Component;

use super::*;

/// A player's controls, as a game's C# input component would hold them.
#[repr(C)]
#[derive(Component, Clone, Copy, Debug, Default, PartialEq)]
struct Steer {
    x: f32,
    y: f32,
}

/// A player's aim at an entity: a field naming one, as an `EntityRef` does, by its bits.
#[repr(C)]
#[derive(Component, Clone, Copy, Debug, Default, PartialEq)]
struct Aim {
    strength: u64,
    target: u64,
}

/// Where in `Aim` the entity it names is.
const AIM_TARGET: usize = 8;

/// Too much for an input.
#[repr(C)]
#[derive(Component, Clone, Copy)]
struct Huge([u8; MOST_INPUT_BYTES + 1]);

/// A batch setting `component` to `value`'s bytes, as C# hands one over.
fn batch_of(component: ComponentId, value: &[u8]) -> Vec<u8> {
    let mut batch = Vec::new();
    batch.extend_from_slice(&(component.index() as u32).to_le_bytes());
    batch.extend_from_slice(&(value.len() as u32).to_le_bytes());
    batch.extend_from_slice(value);
    batch
}

/// A batch setting `component` to `steer`.
fn batch(component: ComponentId, steer: Steer) -> Vec<u8> {
    batch_of(component, &[steer.x.to_le_bytes(), steer.y.to_le_bytes()].concat())
}

fn networked(owner: u64) -> Networked {
    Networked { id: owner + 100, owner, ..Networked::default() }
}

/// No entity is named on this side.
fn none(_: u64) -> Option<Entity> {
    None
}

/// A world with `Steer` an input under key 7, in `inputs`.
fn steering() -> (World, ComponentId, Inputs) {
    let mut world = World::new();
    let steer = world.register_component::<Steer>();
    let mut inputs = Inputs::default();
    inputs.kind(&mut world, steer, 7, Vec::new()).unwrap();
    (world, steer, inputs)
}

#[test]
fn a_step_s_input_goes_to_the_entities_this_player_controls() {
    let (mut world, steer, mut inputs) = steering();
    let mine = world.spawn(Steer::default()).id();
    let owned = world.spawn((Steer::default(), networked(5))).id();
    let nobodys = world.spawn((Steer::default(), networked(0))).id();
    let theirs = world.spawn((Steer { x: 9.0, y: 9.0 }, networked(6))).id();
    let without = world.spawn(networked(5)).id();

    let set = Steer { x: 0.5, y: -1.0 };
    inputs.commit(&mut world, 40, 5, &batch(steer, set), none).unwrap();
    assert_eq!(inputs.step(), 40);
    let read = |world: &World, entity| *world.get::<Steer>(entity).unwrap();
    assert_eq!(read(&world, mine), set, "not networked: this player's");
    assert_eq!(read(&world, owned), set, "owned by this player");
    assert_eq!(read(&world, nobodys), Steer::default(), "owned by nobody");
    assert_eq!(read(&world, theirs), Steer::default(), "another player's reads zero");
    assert!(world.get::<Steer>(without).is_none(), "nothing added");

    inputs.commit(&mut world, 41, 5, &[], none).unwrap();
    assert_eq!(read(&world, mine), Steer::default(), "a step that set none reads zero");
    assert_eq!(read(&world, owned), Steer::default());

    let later = world.spawn((Steer::default(), networked(5))).id();
    inputs.commit(&mut world, 42, 5, &batch(steer, set), none).unwrap();
    assert_eq!(read(&world, later), set, "an entity spawned since takes it");

    inputs.kind(&mut world, steer, 0, Vec::new()).unwrap();
    inputs.commit(&mut world, 43, 5, &[], none).unwrap();
    assert_eq!(read(&world, later), set, "no longer an input");
}

#[test]
fn alone_every_entity_takes_the_input() {
    let (mut world, steer, mut inputs) = steering();
    let placed = world.spawn((Steer::default(), networked(0))).id();
    let plain = world.spawn(Steer::default()).id();

    let set = Steer { x: 1.0, y: 0.0 };
    inputs.commit(&mut world, 1, 0, &batch(steer, set), none).unwrap();
    assert_eq!(*world.get::<Steer>(placed).unwrap(), set, "no player's: owned by nobody, as it is");
    assert_eq!(*world.get::<Steer>(plain).unwrap(), set);
}

#[test]
fn an_input_is_small_and_a_value_its_size() {
    let (mut world, steer, mut inputs) = steering();
    let huge = world.register_component::<Huge>();
    assert!(inputs.kind(&mut world, huge, 9, Vec::new()).is_err());

    let entity = world.spawn(Steer { x: 3.0, y: 3.0 }).id();
    let mut short = batch(steer, Steer::default());
    short.truncate(short.len() - 1);
    assert!(inputs.commit(&mut world, 1, 0, &short, none).is_err(), "cut short");

    let wrong = batch_of(steer, &1f32.to_le_bytes());
    assert!(inputs.commit(&mut world, 1, 0, &wrong, none).is_err(), "not its size");
    assert_eq!(*world.get::<Steer>(entity).unwrap(), Steer { x: 3.0, y: 3.0 }, "nothing written");
    assert_eq!(inputs.step(), 0);
}

/// A player keeps its steps' inputs and sends the newest with the seven before it; a server that
/// took none of them yet writes each into the entity the player owns at its own step of the same
/// number, and the player sends nothing again until it keeps another.
#[test]
fn a_player_s_steps_cross_to_its_server() {
    let (player, steer, mut sent) = steering();
    for step in 1..=10 {
        sent.keep(&player, step, 1, None, &batch(steer, Steer { x: step as f32, y: 0.0 }));
    }
    let datagram = sent.steps_out().unwrap();
    assert_eq!(datagram[..8], 10u64.to_le_bytes(), "the newest step");
    assert_eq!(datagram[8], 1, "of the first numbering");
    assert_eq!(datagram[9], SENT_STEPS as u8, "and the seven before it");
    assert!(sent.steps_out().is_none(), "nothing new kept");

    let (mut server, _, mut taken) = steering();
    let theirs = server.spawn((Steer::default(), networked(3))).id();
    let hosts = server.spawn((Steer::default(), networked(1))).id();
    taken.commit(&mut server, 2, 1, &[], none).unwrap();
    taken.arrived(3, &datagram);
    for step in 3..=10 {
        taken.commit(&mut server, step, 1, &[], none).unwrap();
        let read = *server.get::<Steer>(theirs).unwrap();
        assert_eq!(read, Steer { x: step as f32, y: 0.0 }, "step {step}");
        assert_eq!(*server.get::<Steer>(hosts).unwrap(), Steer::default(), "the host set none");
    }
}

/// A step whose inputs never came takes the player's last again; inputs that come after their step
/// was taken, or far ahead of it, are passed over, as is what is no datagram of inputs.
#[test]
fn a_step_whose_inputs_never_came_takes_the_last_again() {
    let (mut server, steer, mut taken) = steering();
    let theirs = server.spawn((Steer::default(), networked(3))).id();
    let read = |server: &World| server.get::<Steer>(theirs).unwrap().x;

    let (player, _, mut sent) = steering();
    sent.keep(&player, 1, 1, None, &batch(steer, Steer { x: 1.0, y: 0.0 }));
    taken.arrived(3, &sent.steps_out().unwrap());
    taken.commit(&mut server, 1, 0, &[], none).unwrap();
    assert_eq!(read(&server), 1.0);
    taken.commit(&mut server, 2, 0, &[], none).unwrap();
    assert_eq!(read(&server), 1.0, "the last again");

    let (player, _, mut late) = steering();
    late.keep(&player, 2, 1, None, &batch(steer, Steer { x: 2.0, y: 0.0 }));
    late.keep(&player, 3, 1, None, &batch(steer, Steer { x: 3.0, y: 0.0 }));
    taken.arrived(3, &late.steps_out().unwrap());
    let far = 3 + MOST_AHEAD + 1;
    late.keep(&player, far, 1, None, &batch(steer, Steer { x: 9.0, y: 0.0 }));
    taken.arrived(3, &late.steps_out().unwrap());
    taken.arrived(3, &[1, 2, 3]);
    taken.commit(&mut server, 3, 0, &[], none).unwrap();
    assert_eq!(read(&server), 3.0, "step 2's came too late, step 3's in time");
    taken.commit(&mut server, far, 0, &[], none).unwrap();
    assert_eq!(read(&server), 3.0, "too far ahead to be kept");

    taken.left(3);
    taken.commit(&mut server, far + 1, 0, &[], none).unwrap();
    assert_eq!(read(&server), 0.0, "a player that left sets nothing");
}

/// A field naming an entity crosses as that entity's `Networked` id, and names on the server its
/// entity of that id; one not networked, or not on the server, crosses as none.
#[test]
fn an_entity_named_crosses_as_its_networked_id() {
    let mut player = World::new();
    let aim = player.register_component::<Aim>();
    let mut sent = Inputs::default();
    sent.kind(&mut player, aim, 7, vec![AIM_TARGET]).unwrap();
    let target = player.spawn(Networked { id: 77, owner: 0, ..Networked::default() }).id();
    let plain = player.spawn_empty().id();
    let aimed = |target: Entity| Aim { strength: 2, target: target.to_bits() };
    let bytes = |aim: Aim| [aim.strength.to_le_bytes(), aim.target.to_le_bytes()].concat();
    sent.keep(&player, 1, 1, None, &batch_of(aim, &bytes(aimed(target))));
    sent.keep(&player, 2, 1, None, &batch_of(aim, &bytes(aimed(plain))));
    let datagram = sent.steps_out().unwrap();

    let mut server = World::new();
    let aim = server.register_component::<Aim>();
    let mut taken = Inputs::default();
    taken.kind(&mut server, aim, 7, vec![AIM_TARGET]).unwrap();
    let theirs = server.spawn((Aim::default(), networked(3))).id();
    let found = server.spawn_empty().id();
    taken.arrived(3, &datagram);
    let named = |id: u64| (id == 77).then_some(found);
    taken.commit(&mut server, 1, 0, &[], named).unwrap();
    assert_eq!(*server.get::<Aim>(theirs).unwrap(), aimed(found));
    taken.commit(&mut server, 2, 0, &[], named).unwrap();
    assert_eq!(*server.get::<Aim>(theirs).unwrap(), Aim { strength: 2, target: 0 });
}

/// The server measures how early each player's inputs come: the least margin since it last asked,
/// between the newest step a datagram carries and the next it takes.
#[test]
fn a_server_measures_how_early_inputs_came() {
    let (player, steer, mut sent) = steering();
    let (mut server, _, mut taken) = steering();
    taken.commit(&mut server, 10, 0, &[], none).unwrap();
    assert_eq!(taken.margin(3), None);

    sent.keep(&player, 15, 1, None, &batch(steer, Steer::default()));
    taken.arrived(3, &sent.steps_out().unwrap());
    sent.keep(&player, 13, 1, None, &batch(steer, Steer::default()));
    taken.arrived(3, &sent.steps_out().unwrap());
    sent.keep(&player, 14, 1, None, &batch(steer, Steer::default()));
    taken.arrived(3, &sent.steps_out().unwrap());
    assert_eq!(taken.margin(3), Some((13, 1, 2)), "the least: step 13 came two steps early");
    assert_eq!(taken.margin(3), None, "said");

    sent.keep(&player, 9, 1, None, &batch(steer, Steer::default()));
    taken.arrived(3, &sent.steps_out().unwrap());
    assert_eq!(taken.margin(3), Some((9, 1, -2)), "late");
}

/// A step numbered again, as a player's clock is set back, takes the place of those numbered after
/// it; a datagram holds no more than about a datagram's worth, the newest step always.
#[test]
fn a_step_numbered_again_and_a_datagram_s_worth() {
    let (player, steer, mut sent) = steering();
    for step in [5, 6, 7, 6] {
        sent.keep(&player, step, 1, None, &batch(steer, Steer { x: step as f32, y: 0.0 }));
    }
    let datagram = sent.steps_out().unwrap();
    assert_eq!(datagram[..8], 6u64.to_le_bytes());
    assert_eq!(datagram[9], 2, "steps 6 and 5");

    let mut world = World::new();
    let mut inputs = Inputs::default();
    let mut kinds = Vec::new();
    macro_rules! big {
        ($($name:ident)*) => {$(
            #[repr(C)]
            #[derive(Component, Clone, Copy)]
            struct $name([u8; 200]);
            let kind = world.register_component::<$name>();
            inputs.kind(&mut world, kind, kind.index() as u64 + 1, Vec::new()).unwrap();
            kinds.push(kind);
        )*};
    }
    big!(A B C D E);
    let set = |kinds: &[ComponentId]| -> Vec<u8> {
        kinds.iter().flat_map(|&kind| batch_of(kind, &[1; 200])).collect()
    };
    for step in 1..=8 {
        inputs.keep(&world, step, 1, None, &set(&kinds[..3]));
    }
    let datagram = inputs.steps_out().unwrap();
    assert!(datagram.len() <= MOST_SENT_BYTES, "{}", datagram.len());
    assert_eq!(datagram[9], 1, "one step of three inputs of 200 bytes fills it");

    inputs.keep(&world, 9, 1, None, &set(&kinds));
    let datagram = inputs.steps_out().unwrap();
    assert!(datagram.len() > MOST_SENT_BYTES);
    assert_eq!(datagram[9], 1, "the newest, however large");

    let theirs = world.spawn((E([0; 200]), networked(3))).id();
    inputs.arrived(3, &datagram);
    inputs.commit(&mut world, 9, 0, &[], none).unwrap();
    assert_eq!(world.get::<E>(theirs).unwrap().0, [1; 200], "a server takes it");
}

/// Steps numbered back, as a first round trip measured too long sets a player's clock far ahead and
/// the server's margin sets it back, are numbers the player sent other inputs for: the server takes
/// the newer numbering's from the first step it sent on, passes over a datagram of the older one
/// that comes after, and never takes inputs set before others it took.
#[test]
fn steps_numbered_back_never_take_inputs_set_before_others() {
    let (player, steer, mut sent) = steering();
    let (mut server, _, mut taken) = steering();
    let theirs = server.spawn((Steer::default(), networked(3))).id();
    taken.commit(&mut server, 2, 0, &[], none).unwrap();

    let mut pressed = 0.0;
    let mut stale = Vec::new();
    for step in 30..=35 {
        pressed += 1.0;
        sent.keep(&player, step, 1, None, &batch(steer, Steer { x: pressed, y: 0.0 }));
        stale = sent.steps_out().unwrap();
        taken.arrived(3, &stale);
    }

    let mut read = Vec::new();
    for step in 5..=40 {
        pressed += 1.0;
        sent.keep(&player, step, 2, None, &batch(steer, Steer { x: pressed, y: 0.0 }));
        taken.arrived(3, &sent.steps_out().unwrap());
        if step == 32 {
            taken.arrived(3, &stale);
        }
        taken.commit(&mut server, step - 2, 0, &[], none).unwrap();
        read.push(server.get::<Steer>(theirs).unwrap().x);
    }
    assert!(read.windows(2).all(|two| two[1] >= two[0]), "in order: {read:?}");
    assert_eq!(read.last(), Some(&(pressed - 2.0)), "step 38's, as numbered again: {read:?}");
}

/// How far behind each step a player's screen showed the server crosses with the step's inputs, and
/// is the server's for the step it takes; where a step's inputs never came, the last that did says
/// it, as the player's screen went on as its steps did.
#[test]
fn how_far_behind_a_player_saw_crosses_with_its_inputs() {
    let (player, steer, mut sent) = steering();
    sent.keep(&player, 1, 1, None, &batch(steer, Steer::default()));
    sent.keep(&player, 2, 1, Some(12.5), &batch(steer, Steer::default()));
    sent.keep(&player, 3, 1, Some(30.0), &batch(steer, Steer::default()));
    let (mut server, _, mut taken) = steering();
    taken.arrived(3, &sent.steps_out().unwrap());
    assert_eq!(taken.lag(3), None, "nothing taken yet");
    taken.commit(&mut server, 1, 0, &[], none).unwrap();
    assert_eq!(taken.lag(3), None, "step 1's player had seen nothing of the server");
    taken.commit(&mut server, 2, 0, &[], none).unwrap();
    assert_eq!(taken.lag(3), Some(12.5));
    taken.commit(&mut server, 3, 0, &[], none).unwrap();
    assert_eq!(taken.lag(3), Some(30.0));
    taken.commit(&mut server, 4, 0, &[], none).unwrap();
    assert_eq!(taken.lag(3), Some(30.0), "step 4's never came: step 3's says it");
    assert_eq!(taken.lag(5), None, "a player that sent nothing");
}

/// How far behind crosses in 256ths of a step, as near as fits, and none as none.
#[test]
fn how_far_behind_crosses_in_256ths_of_a_step() {
    assert_eq!(lag_of(lag_bits(Some(3.25))), Some(3.25));
    assert_eq!(lag_of(lag_bits(Some(3.3))), Some(845.0 / 256.0), "the nearest 256th");
    assert_eq!(lag_bits(Some(-2.0)), 0, "ahead of the server is the server's now");
    assert_eq!(lag_bits(Some(1.0e9)), UNSEEN - 1, "further back than fits, as far as fits");
    assert_eq!(lag_bits(None), UNSEEN);
    assert_eq!(lag_bits(Some(f64::NAN)), UNSEEN);
    assert_eq!(lag_of(UNSEEN), None);
}
