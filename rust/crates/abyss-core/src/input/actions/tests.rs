//! A game's actions as `settings/input.json` says them, each frame's states worked out from the
//! devices - the strongest binding, dead zones, composites, maps of higher priority claiming what
//! they bind, maps switched off, players - and a world's actions driven by what is written into it
//! as a keyboard, mouse or gamepad would write it.

use std::sync::atomic::{AtomicU64, Ordering};

use bevy_math::Vec2;
use serde_json::{Value, json};

use super::*;
use crate::world::AbyssWorld;

/// An identity no other in any test has.
fn id() -> String {
    static NEXT: AtomicU64 = AtomicU64::new(1);
    format!("{:016x}", NEXT.fetch_add(1, Ordering::Relaxed))
}

fn bind(mut fields: Value) -> Value {
    fields["id"] = id().into();
    fields
}

fn action(name: &str, kind: &str, bindings: Vec<Value>) -> Value {
    json!({"id": id(), "name": name, "type": kind, "bindings": bindings})
}

fn map(name: &str, priority: i32, enabled: bool, actions: Vec<Value>) -> Value {
    json!({"id": id(), "name": name, "priority": priority, "enabled": enabled, "actions": actions})
}

fn file(maps: Vec<Value>) -> String {
    json!({"abyssInput": 1, "maps": maps}).to_string()
}

fn set(maps: Vec<Value>) -> ActionSet {
    ActionSet::parse(&file(maps)).unwrap()
}

fn using(maps: Vec<Value>) -> InputActions {
    let mut actions = InputActions::default();
    actions.use_set(set(maps));
    actions
}

fn refusal(maps: Vec<Value>) -> String {
    match ActionSet::parse(&file(maps)) {
        Err(AbyssError::InvalidInputActions(why)) => why,
        other => panic!("not refused as input actions: {other:?}"),
    }
}

/// One action in one map, bound as `bindings` say.
fn only(kind: &str, bindings: Vec<Value>) -> Vec<Value> {
    vec![map("Player", 0, true, vec![action("Act", kind, bindings)])]
}

fn keys(held: &[Key]) -> Devices {
    let mut devices = Devices::default();
    for &key in held {
        crate::input::set(&mut devices.keys, key);
    }
    devices
}

fn pad(buttons: &[(PadButton, f32)], axes: &[(PadAxis, f32)]) -> PadReading {
    let mut reading = PadReading::default();
    for &(button, value) in buttons {
        reading.buttons[button as usize] = value;
    }
    for &(axis, value) in axes {
        reading.axes[axis as usize] = value;
    }
    reading
}

fn pads(readings: Vec<PadReading>) -> Devices {
    Devices { pads: readings, ..Devices::default() }
}

/// Every action of player zero's after one frame of `devices`, a tenth of a second on.
fn step(actions: &mut InputActions, devices: &Devices) -> Vec<ActionState> {
    actions.advance(devices, 0.1);
    actions.states(0).unwrap().to_vec()
}

fn close(a: f32, b: f32) -> bool {
    (a - b).abs() < 1e-5
}

#[test]
fn every_key_is_numbered_as_its_place_and_found_by_its_name() {
    for (number, key) in Key::ALL.iter().enumerate() {
        assert_eq!(*key as usize, number);
        assert_eq!(Key::named(&format!("{key:?}")), Some(*key));
        assert_eq!(Key::from_bevy(key.to_bevy()), Some(*key), "{key:?} goes to Bevy and back");
    }
    assert_eq!(Key::named("Spcae"), None);
}

#[test]
fn every_gamepad_button_and_axis_is_numbered_as_its_place() {
    for (number, button) in PadButton::ALL.iter().enumerate() {
        assert_eq!(*button as usize, number);
        assert_eq!(PadButton::from_number(number as u32), Some(*button));
    }
    for (number, axis) in PadAxis::ALL.iter().enumerate() {
        assert_eq!(*axis as usize, number);
        assert_eq!(PadAxis::from_number(number as u32), Some(*axis));
    }
    assert_eq!(PadButton::from_number(PAD_BUTTON_COUNT as u32), None);
    assert_eq!(PadAxis::from_number(PAD_AXIS_COUNT as u32), None);
    // The shoulders are Bevy's first triggers and the triggers its second.
    assert_eq!(PadButton::LeftShoulder.to_bevy(), GamepadButton::LeftTrigger);
    assert_eq!(PadButton::RightTrigger.to_bevy(), GamepadButton::RightTrigger2);
}

/// Maps, actions and bindings are read in the order they are written, with what each says and
/// what each is where it says nothing.
#[test]
fn the_file_is_read_as_a_game_keeps_it() {
    let read = set(vec![
        map(
            "Player",
            0,
            true,
            vec![
                action(
                    "Jump",
                    "Button",
                    vec![bind(json!({"key": "Space"})), bind(json!({"button": "South"}))],
                ),
                action(
                    "Move",
                    "Vector2",
                    vec![
                        bind(
                            json!({"composite": {"up": {"key": "W"}, "down": {"key": "S"}, "left": {"key": "A"}, "right": {"key": "D"}}}),
                        ),
                        bind(json!({"stick": "Left", "invertY": true})),
                    ],
                ),
            ],
        ),
        json!({"id": id(), "name": "UI", "actions": [action("Scroll", "Axis", vec![bind(json!({"axis": "RightStickY", "deadzone": 0.25, "scale": 2.0, "invert": true}))])]}),
    ]);

    assert_eq!(read.maps().len(), 2);
    assert_eq!(read.maps()[0].name, "Player");
    assert_eq!(read.maps()[0].actions, 0..2);
    assert_eq!(read.maps()[1].actions, 2..3);
    assert_eq!(read.maps()[1].priority, 0, "zero where it says nothing");
    assert!(read.maps()[1].enabled, "on where it says nothing");

    let names: Vec<&str> = read.actions().iter().map(|action| action.name.as_str()).collect();
    assert_eq!(names, ["Jump", "Move", "Scroll"]);
    assert_eq!(read.actions()[1].kind, ActionType::Vector2);
    assert_eq!(read.actions()[2].map, 1);

    let jump = &read.actions()[0].bindings;
    assert_eq!(jump[0].input, BindingInput::Single(Source::Key(Key::Space)));
    assert_eq!(jump[1].input, BindingInput::Single(Source::Button(PadButton::South)));
    assert_eq!((jump[0].deadzone, jump[0].scale), (0.0, 1.0));

    let movement = &read.actions()[1].bindings;
    assert_eq!(
        movement[0].input,
        BindingInput::Vector {
            up: Source::Key(Key::W),
            down: Source::Key(Key::S),
            left: Source::Key(Key::A),
            right: Source::Key(Key::D),
        }
    );
    assert_eq!(movement[1].deadzone, STICK_DEADZONE, "a stick's where it says none");
    assert!(movement[1].invert_y && !movement[1].invert_x);

    let scroll = &read.actions()[2].bindings[0];
    assert_eq!((scroll.deadzone, scroll.scale, scroll.invert_x), (0.25, 2.0, true));
}

#[test]
fn a_file_that_is_not_one_is_refused_saying_why() {
    assert!(matches!(ActionSet::parse("{"), Err(AbyssError::InvalidInputActions(_))));
    assert!(ActionSet::parse(&file(vec![])).is_ok(), "no maps in a list of them is a file");
    let no_maps = match ActionSet::parse("{}") {
        Err(AbyssError::InvalidInputActions(why)) => why,
        other => panic!("{other:?}"),
    };
    assert!(no_maps.contains("no maps"), "{no_maps}");

    let cases: Vec<(Vec<Value>, &str)> = vec![
        (vec![json!({"name": "Player"})], "no identity"),
        (vec![json!({"id": "12", "name": "Player"})], "no identity"),
        (vec![json!({"id": id()})], "no name"),
        (
            vec![map("Player", 0, true, vec![]), map("Player", 1, true, vec![])],
            "two maps are called Player",
        ),
        (
            vec![map(
                "Player",
                0,
                true,
                vec![action("Jump", "Button", vec![]), action("Jump", "Button", vec![])],
            )],
            "two actions called Jump",
        ),
        (only("Trigger", vec![]), "Trigger: Button, Axis or Vector2"),
        (only("Button", vec![bind(json!({"key": "Spcae"}))]), "no key Spcae"),
        (only("Button", vec![bind(json!({"button": "A"}))]), "no button A"),
        (only("Button", vec![bind(json!({}))]), "names nothing"),
        (only("Button", vec![bind(json!({"key": "Space", "button": "South"}))]), "more than one"),
        (only("Vector2", vec![bind(json!({"key": "Space"}))]), "wants two"),
        (only("Button", vec![bind(json!({"stick": "Left"}))]), "wants one"),
        (
            only(
                "Button",
                vec![bind(
                    json!({"composite": {"negative": {"key": "A"}, "positive": {"key": "D"}}}),
                )],
            ),
            "a button takes none",
        ),
        (
            only(
                "Axis",
                vec![bind(
                    json!({"composite": {"negative": {"stick": "Left"}, "positive": {"key": "D"}}}),
                )],
            ),
            "not a key, mouse button or gamepad button",
        ),
        (
            only("Axis", vec![bind(json!({"composite": {"positive": {"key": "D"}}}))]),
            "has no negative",
        ),
        (only("Axis", vec![bind(json!({"axis": "LeftStickX", "deadzone": 1.0}))]), "dead zone"),
        (only("Axis", vec![bind(json!({"axis": "LeftStickX", "scale": "big"}))]), "scale"),
        (
            only("Axis", vec![bind(json!({"axis": "LeftStickX", "invertX": true}))]),
            "invert, not invertX",
        ),
        (
            only("Vector2", vec![bind(json!({"stick": "Left", "invert": true}))]),
            "invertX and invertY, not invert",
        ),
    ];
    for (maps, expected) in cases {
        let why = refusal(maps);
        assert!(why.contains(expected), "{why:?} does not say {expected:?}");
    }

    // An identity given twice, anywhere in the file.
    let twice = id();
    let why = refusal(vec![json!({"id": twice, "name": "Player", "actions": [
        {"id": twice, "name": "Jump", "type": "Button"}
    ]})]);
    assert!(why.contains("which another has"), "{why}");
}

#[test]
fn an_action_of_one_name_may_be_in_two_maps() {
    let read = set(vec![
        map("Player", 0, true, vec![action("Cancel", "Button", vec![])]),
        map("UI", 0, true, vec![action("Cancel", "Button", vec![])]),
    ]);
    assert_eq!(read.actions().len(), 2);
}

/// Pressed the frame it goes down, held while it is, released the frame it comes up, and how
/// long it was held kept on that frame.
#[test]
fn a_button_is_pressed_held_and_released_and_says_how_long() {
    let mut actions = using(only("Button", vec![bind(json!({"key": "Space"}))]));
    let up = keys(&[]);
    let down = keys(&[Key::Space]);

    let pressed = step(&mut actions, &down)[0];
    assert_eq!(pressed.flags, action_flags::HELD | action_flags::PRESSED);
    assert_eq!((pressed.x, pressed.held_for), (1.0, 0.0));

    let held = step(&mut actions, &down)[0];
    assert_eq!(held.flags, action_flags::HELD);
    assert!(close(held.held_for, 0.1));
    let held = step(&mut actions, &down)[0];
    assert!(close(held.held_for, 0.2));
    assert!(close(held.held_before, 0.1), "what it was the frame before");

    let released = step(&mut actions, &up)[0];
    assert_eq!(released.flags, action_flags::RELEASED);
    assert_eq!(released.x, 0.0);
    assert!(close(released.held_for, 0.3), "the hold's length on the frame it ends");
    assert!(close(released.held_before, 0.2));

    let after = step(&mut actions, &up)[0];
    assert_eq!(after, ActionState::default());
}

/// Player zero's actions as a fixed step beginning now reads them.
fn stepped(actions: &mut InputActions) -> Vec<ActionState> {
    actions.begin_step();
    actions.step_states(0).unwrap().to_vec()
}

/// A step reads what went down since the step before began: a press made in a frame that took no
/// step is the next step's, and of two steps in one frame only the first takes it.
#[test]
fn a_step_takes_each_press_once_whatever_the_frames() {
    let mut actions = using(only("Button", vec![bind(json!({"key": "Space"}))]));
    let (up, down) = (keys(&[]), keys(&[Key::Space]));

    step(&mut actions, &up);
    assert_eq!(stepped(&mut actions)[0].flags, 0);

    // Pressed in a frame of no step, held in the next, which takes one.
    step(&mut actions, &down);
    step(&mut actions, &down);
    assert_eq!(stepped(&mut actions)[0].flags, action_flags::HELD | action_flags::PRESSED);

    // Two steps in one frame: the second sees it held, not pressed again.
    step(&mut actions, &down);
    assert_eq!(stepped(&mut actions)[0].flags, action_flags::HELD);
    assert_eq!(stepped(&mut actions)[0].flags, action_flags::HELD);

    // Let go of and pressed again between two steps: both, and held.
    step(&mut actions, &up);
    step(&mut actions, &down);
    let again = stepped(&mut actions)[0];
    assert_eq!(again.flags, action_flags::HELD | action_flags::PRESSED | action_flags::RELEASED);
    assert_eq!(again.held_before, 0.0, "held anew");
}

/// A tap between two steps - down and up again in frames that took none - is a press and a release
/// to the next step, held for as long as it was; and a hold crosses a time in the one step that
/// sees it reach it.
#[test]
fn a_step_sees_a_tap_between_steps_and_a_hold_cross_its_time() {
    let mut actions = using(only("Button", vec![bind(json!({"key": "Space"}))]));
    let (up, down) = (keys(&[]), keys(&[Key::Space]));

    step(&mut actions, &down);
    step(&mut actions, &down);
    step(&mut actions, &up);
    let tap = stepped(&mut actions)[0];
    assert_eq!(tap.flags, action_flags::PRESSED | action_flags::RELEASED);
    assert!(close(tap.held_for, 0.2), "held two frames: {tap:?}");
    assert_eq!(stepped(&mut actions)[0], ActionState::default(), "taken once");

    // Held across steps: each step's hold is the step before's and more.
    step(&mut actions, &down);
    let first = stepped(&mut actions)[0];
    step(&mut actions, &down);
    step(&mut actions, &down);
    let second = stepped(&mut actions)[0];
    assert!(close(second.held_for, 0.2) && close(second.held_before, first.held_for));
    assert_eq!(second.flags, action_flags::HELD);
}

/// A trigger is held past halfway, and its value is how far it is pressed.
#[test]
fn a_button_is_held_past_the_press_point() {
    let mut actions = using(only("Button", vec![bind(json!({"button": "RightTrigger"}))]));

    let light = step(&mut actions, &pads(vec![pad(&[(PadButton::RightTrigger, 0.4)], &[])]))[0];
    assert_eq!((light.x, light.flags), (0.4, 0));

    let firm = step(&mut actions, &pads(vec![pad(&[(PadButton::RightTrigger, 0.6)], &[])]))[0];
    assert_eq!((firm.x, firm.flags), (0.6, action_flags::HELD | action_flags::PRESSED));
}

/// Of a stick and two keys, the one furthest from zero, whichever way.
#[test]
fn an_axis_reads_its_strongest_binding() {
    let mut actions = using(only(
        "Axis",
        vec![
            bind(json!({"composite": {"negative": {"key": "A"}, "positive": {"key": "D"}}})),
            bind(json!({"axis": "LeftStickX", "deadzone": 0.0})),
        ],
    ));

    let mut devices = pads(vec![pad(&[], &[(PadAxis::LeftStickX, -0.6)])]);
    assert_eq!(step(&mut actions, &devices)[0].x, -0.6);

    crate::input::set(&mut devices.keys, Key::D);
    assert_eq!(step(&mut actions, &devices)[0].x, 1.0, "D is further than the stick");

    crate::input::set(&mut devices.keys, Key::A);
    let both = step(&mut actions, &devices)[0];
    assert_eq!(both.x, -0.6, "A and D together are zero, and the stick is stronger");
    assert_ne!(both.flags & action_flags::HELD, 0);
}

/// Four keys at a diagonal are a vector one long, as a stick at its edge is.
#[test]
fn a_composite_s_diagonal_is_one_long() {
    let mut actions = using(only(
        "Vector2",
        vec![bind(
            json!({"composite": {"up": {"key": "W"}, "down": {"key": "S"}, "left": {"key": "A"}, "right": {"key": "D"}}}),
        )],
    ));

    let state = step(&mut actions, &keys(&[Key::W, Key::D]))[0];
    assert!(
        close(state.x, std::f32::consts::FRAC_1_SQRT_2) && close(state.y, state.x),
        "{state:?}"
    );

    let state = step(&mut actions, &keys(&[Key::S]))[0];
    assert_eq!((state.x, state.y), (0.0, -1.0), "down is negative");
}

/// Of four keys and a stick, the longer, whichever is written first.
#[test]
fn a_vector_reads_its_longest_binding() {
    let mut actions = using(only(
        "Vector2",
        vec![
            bind(
                json!({"composite": {"up": {"key": "W"}, "down": {"key": "S"}, "left": {"key": "A"}, "right": {"key": "D"}}}),
            ),
            bind(json!({"stick": "Left", "deadzone": 0.0})),
        ],
    ));

    let mut devices = keys(&[Key::W]);
    devices.pads.push(pad(&[], &[(PadAxis::LeftStickX, 0.3)]));
    let state = step(&mut actions, &devices)[0];
    assert_eq!((state.x, state.y), (0.0, 1.0), "W is longer than the stick");

    let devices = pads(vec![pad(&[], &[(PadAxis::LeftStickX, -0.5)])]);
    let state = step(&mut actions, &devices)[0];
    assert_eq!((state.x, state.y), (-0.5, 0.0), "and the stick than no key");
}

/// Inside the dead zone a stick reads zero; past it, the zone's edge is zero and the stick's
/// edge one, and at a corner it is still one long.
#[test]
fn a_stick_s_dead_zone_is_taken_out_and_the_rest_scaled() {
    let mut actions = using(only("Vector2", vec![bind(json!({"stick": "Left"}))]));
    let at = |x: f32, y: f32| {
        pads(vec![pad(&[], &[(PadAxis::LeftStickX, x), (PadAxis::LeftStickY, y)])])
    };

    let rest = step(&mut actions, &at(0.15, 0.1))[0];
    assert_eq!((rest.x, rest.y, rest.flags), (0.0, 0.0, 0));

    let half = step(&mut actions, &at(0.6, 0.0))[0];
    assert!(close(half.x, 0.5), "{half:?}");

    let edge = step(&mut actions, &at(0.0, 1.0))[0];
    assert!(close(edge.y, 1.0), "{edge:?}");

    let corner = step(&mut actions, &at(1.0, 1.0))[0];
    assert!(close(Vec2::new(corner.x, corner.y).length(), 1.0), "{corner:?}");
}

/// The pad's arrows are a stick too.
#[test]
fn the_pad_s_arrows_are_a_stick() {
    let mut actions = using(only("Vector2", vec![bind(json!({"stick": "DPad"}))]));
    let state = step(&mut actions, &pads(vec![pad(&[(PadButton::DPadLeft, 1.0)], &[])]))[0];
    assert_eq!((state.x, state.y), (-1.0, 0.0));
}

/// Of two pads, the one pressed furthest.
#[test]
fn every_gamepad_drives_player_nought() {
    let mut actions = using(only("Button", vec![bind(json!({"button": "South"}))]));
    let devices = pads(vec![pad(&[], &[]), pad(&[(PadButton::South, 1.0)], &[])]);
    assert_eq!(step(&mut actions, &devices)[0].x, 1.0);
}

/// The mouse moving up is positive, as a stick pushed away is; a binding turns either way over and
/// scales it.
#[test]
fn the_mouse_moving_up_is_positive_and_a_binding_turns_and_scales_it() {
    let mut actions = using(vec![map(
        "Player",
        0,
        true,
        vec![
            action("Look", "Vector2", vec![bind(json!({"mouse": "Motion"}))]),
            action(
                "Turned",
                "Vector2",
                vec![bind(
                    json!({"mouse": "Motion", "invertX": true, "invertY": true, "scale": 0.5}),
                )],
            ),
        ],
    )]);
    let devices = Devices { motion: Vec2::new(4.0, -2.0), ..Devices::default() };

    let states = step(&mut actions, &devices);
    assert_eq!((states[0].x, states[0].y), (4.0, 2.0), "Bevy's -2 is two upwards");
    assert_eq!((states[1].x, states[1].y), (-2.0, -1.0));
}

/// An action is an amount on the frames the mouse moved it, and not where a stick did, as a view
/// turned by the one turns by it and by the other at a speed; a step reads the mouse's amounts
/// summed as one.
#[test]
fn an_action_is_an_amount_where_the_mouse_moved_it() {
    let mut actions = using(only(
        "Vector2",
        vec![bind(json!({"mouse": "Motion"})), bind(json!({"stick": "Right", "deadzone": 0.0}))],
    ));
    let amount = |state: ActionState| state.flags & action_flags::AMOUNT != 0;
    let stick = |x: f32| pads(vec![pad(&[], &[(PadAxis::RightStickX, x)])]);

    let moved = Devices { motion: Vec2::new(4.0, 0.0), ..Devices::default() };
    assert!(amount(step(&mut actions, &moved)[0]), "the mouse moved it");

    let pushed = step(&mut actions, &stick(0.5))[0];
    assert_eq!((pushed.x, amount(pushed)), (0.5, false), "a stick is where it is");

    let mut both = stick(0.9);
    both.motion = Vec2::new(0.3, 0.0);
    let both = step(&mut actions, &both)[0];
    assert_eq!((both.x, amount(both)), (0.9, false), "the stick is the stronger");

    stepped(&mut actions);
    step(&mut actions, &moved);
    step(&mut actions, &moved);
    let summed = stepped(&mut actions)[0];
    assert_eq!((summed.x, amount(summed)), (8.0, true), "two frames' amounts, as one");
    step(&mut actions, &Devices::default());
    let still = stepped(&mut actions)[0];
    assert_eq!((still.x, amount(still)), (0.0, false), "nothing moved since");
}

#[test]
fn the_cursor_s_position_is_where_it_is_in_the_window() {
    let mut actions = using(only("Vector2", vec![bind(json!({"mouse": "Position"}))]));

    let inside = Devices { cursor: Some(Vec2::new(30.0, 40.0)), ..Devices::default() };
    let state = step(&mut actions, &inside)[0];
    assert_eq!((state.x, state.y), (30.0, 40.0));

    let outside = step(&mut actions, &Devices::default())[0];
    assert_eq!((outside.x, outside.y, outside.flags), (0.0, 0.0, action_flags::RELEASED));
}

#[test]
fn a_mouse_button_drives_a_button() {
    let mut actions = using(only("Button", vec![bind(json!({"mouse": "Right"}))]));
    let devices = Devices { mouse: mouse_button::RIGHT, ..Devices::default() };
    assert_eq!(step(&mut actions, &devices)[0].x, 1.0);
    let left = Devices { mouse: mouse_button::LEFT, ..Devices::default() };
    assert_eq!(step(&mut actions, &left)[0].x, 0.0);
}

/// A menu's map above the game's claims Escape while it is on, pressed or not, and gives it back
/// when it goes off.
#[test]
fn a_map_of_higher_priority_claims_what_it_binds() {
    let mut actions = using(vec![
        map(
            "Player",
            0,
            true,
            vec![action("Pause", "Button", vec![bind(json!({"key": "Escape"}))])],
        ),
        map("UI", 10, true, vec![action("Cancel", "Button", vec![bind(json!({"key": "Escape"}))])]),
    ]);
    let escape = keys(&[Key::Escape]);

    let states = step(&mut actions, &escape);
    assert_eq!(states[0].flags, 0, "Pause is claimed");
    assert_eq!(states[1].flags, action_flags::HELD | action_flags::PRESSED);

    actions.set_map_enabled(0, 1, false).unwrap();
    let states = step(&mut actions, &escape);
    assert_eq!(states[0].flags, action_flags::HELD | action_flags::PRESSED, "given back");
    assert_eq!(states[1].flags, action_flags::RELEASED, "Cancel comes up as its map goes off");
}

/// A button held as its map is switched on is neither held nor pressed until it is let go: the key
/// that opened a menu, whose map a modal document switches on and the game's off, is no press of
/// the menu's Close, and the key that closed it none of the game's Inventory, which would open it
/// again - as long as it is held. Let go of and pressed again, it is a press.
#[test]
fn a_button_held_as_its_map_is_switched_on_waits_to_be_let_go() {
    let mut actions = using(vec![
        map(
            "Player",
            0,
            true,
            vec![action("Inventory", "Button", vec![bind(json!({"key": "E"}))])],
        ),
        map("UI", 10, false, vec![action("Close", "Button", vec![bind(json!({"key": "E"}))])]),
    ]);
    let (held, none) = (keys(&[Key::E]), keys(&[]));
    let pressed = action_flags::HELD | action_flags::PRESSED;
    assert_eq!(step(&mut actions, &held)[0].flags, pressed, "it opens");

    actions.set_map_enabled(0, 1, true).unwrap();
    actions.set_map_enabled(0, 0, false).unwrap();
    let states = step(&mut actions, &held);
    assert_eq!(states[1].flags, 0, "the menu's Close waits for E to be let go");
    assert_eq!(states[0].flags, action_flags::RELEASED, "Inventory comes up as its map goes off");
    assert_eq!(step(&mut actions, &held)[1].flags, 0, "however long it is held");
    assert_eq!(step(&mut actions, &none)[1].flags, 0);
    assert_eq!(step(&mut actions, &held)[1].flags, pressed, "pressed again, it closes");

    actions.set_map_enabled(0, 0, true).unwrap();
    actions.set_map_enabled(0, 1, false).unwrap();
    assert_eq!(step(&mut actions, &held)[0].flags, 0, "the game's Inventory waits too");
    assert_eq!(step(&mut actions, &none)[0].flags, 0);
    assert_eq!(step(&mut actions, &held)[0].flags, pressed);

    // A map switched on with nothing held reads its buttons at once.
    actions.set_map_enabled(0, 1, true).unwrap();
    step(&mut actions, &none);
    assert_eq!(step(&mut actions, &held)[1].flags, pressed, "nothing held as it came on");
}

/// Maps of one priority share a key; the order they are written in changes nothing.
#[test]
fn maps_of_one_priority_share() {
    let mut actions = using(vec![
        map(
            "Player",
            3,
            true,
            vec![action("Pause", "Button", vec![bind(json!({"key": "Escape"}))])],
        ),
        map("UI", 3, true, vec![action("Cancel", "Button", vec![bind(json!({"key": "Escape"}))])]),
    ]);
    let states = step(&mut actions, &keys(&[Key::Escape]));
    assert_eq!((states[0].x, states[1].x), (1.0, 1.0));
}

/// A map below one that is off is claimed by nothing, whatever its priority: the higher map must
/// be on to claim.
#[test]
fn a_map_switched_off_claims_nothing() {
    let mut actions = using(vec![
        map(
            "Player",
            0,
            true,
            vec![action("Pause", "Button", vec![bind(json!({"key": "Escape"}))])],
        ),
        map(
            "UI",
            10,
            false,
            vec![action("Cancel", "Button", vec![bind(json!({"key": "Escape"}))])],
        ),
    ]);
    let states = step(&mut actions, &keys(&[Key::Escape]));
    assert_eq!((states[0].x, states[1].x), (1.0, 0.0));
    assert!(!actions.map_enabled(0, 1).unwrap());
}

/// While a text field has the keyboard, its keys reach the map that hears it alone, a key held
/// coming up in the others, and the mouse reaches every map; taken back, a key still held stays
/// from the others until it is let go of and pressed anew, and the map that heard it keeps it held.
#[test]
fn a_text_field_s_keys_reach_its_map_alone() {
    let mut actions = using(vec![
        map(
            "Player",
            0,
            true,
            vec![
                action("Jump", "Button", vec![bind(json!({"key": "Space"}))]),
                action("Fire", "Button", vec![bind(json!({"mouse": "Left"}))]),
            ],
        ),
        map("UI", 10, true, vec![action("Submit", "Button", vec![bind(json!({"key": "Enter"}))])]),
    ]);
    let held = |pressed: &[Key], mouse: u32| Devices { mouse, ..keys(pressed) };
    let both = held(&[Key::Space, Key::Enter], 0);
    assert_eq!(step(&mut actions, &both)[0].flags, action_flags::HELD | action_flags::PRESSED);

    actions.set_typing(true, Some(1));
    let states = step(&mut actions, &held(&[Key::Space, Key::Enter], mouse_button::LEFT));
    assert_eq!(states[0].flags, action_flags::RELEASED, "the game's key comes up");
    assert_eq!(
        states[1].flags,
        action_flags::HELD | action_flags::PRESSED,
        "the mouse is the game's"
    );
    assert_eq!(states[2].flags, action_flags::HELD, "the field's map keeps it");
    assert_eq!(step(&mut actions, &both)[0].x, 0.0, "typed, not the game's");

    actions.set_typing(false, Some(1));
    let states = step(&mut actions, &both);
    assert_eq!((states[0].flags, states[2].flags), (0, action_flags::HELD), "held back");
    step(&mut actions, &keys(&[]));
    let states = step(&mut actions, &both);
    assert_eq!(states[0].flags, action_flags::HELD | action_flags::PRESSED, "pressed anew");

    actions.set_typing(true, Some(1));
    step(&mut actions, &keys(&[]));
    actions.set_typing(false, Some(1));
    let states = step(&mut actions, &keys(&[Key::Space]));
    assert_eq!(states[0].flags, action_flags::HELD | action_flags::PRESSED, "pressed as it let go");
}

/// A composite gives up only the parts a map above claims, and a stick claimed claims its axes.
#[test]
fn a_composite_gives_up_only_the_parts_claimed() {
    let mut actions = using(vec![
        map(
            "Player",
            0,
            true,
            vec![
                action(
                    "Move",
                    "Vector2",
                    vec![bind(
                        json!({"composite": {"up": {"key": "W"}, "down": {"key": "S"}, "left": {"key": "A"}, "right": {"key": "D"}}}),
                    )],
                ),
                action("Turn", "Axis", vec![bind(json!({"axis": "LeftStickX", "deadzone": 0.0}))]),
            ],
        ),
        map(
            "Menu",
            1,
            true,
            vec![
                action("Up", "Button", vec![bind(json!({"key": "W"}))]),
                action(
                    "Navigate",
                    "Vector2",
                    vec![bind(json!({"stick": "Left", "deadzone": 0.0}))],
                ),
            ],
        ),
    ]);
    let mut devices = keys(&[Key::W, Key::D]);
    devices.pads.push(pad(&[], &[(PadAxis::LeftStickX, 0.7)]));

    let states = step(&mut actions, &devices);
    assert_eq!((states[0].x, states[0].y), (1.0, 0.0), "D moves and W is the menu's");
    assert_eq!(states[1].x, 0.0, "the stick claims its X axis");
    assert_eq!(states[3].x, 0.7);
}

/// A player after the first reads no devices yet, and has its own maps on and off.
#[test]
fn a_later_player_reads_nothing_and_has_its_own_maps() {
    let mut actions = using(only("Button", vec![bind(json!({"key": "Space"}))]));

    actions.set_map_enabled(2, 0, false).unwrap();
    assert!(!actions.map_enabled(2, 0).unwrap());
    assert!(actions.map_enabled(0, 0).unwrap(), "player zero's is its own");
    assert!(actions.map_enabled(1, 0).unwrap(), "a player between is made as the file says");

    actions.advance(&keys(&[Key::Space]), 0.1);
    assert_eq!(actions.states(0).unwrap()[0].x, 1.0);
    assert_eq!(actions.states(1).unwrap()[0].x, 0.0);
    assert_eq!(actions.states(2).unwrap()[0].x, 0.0);
}

#[test]
fn a_player_or_map_there_is_not_is_refused() {
    let mut actions = using(only("Button", vec![]));
    assert!(matches!(actions.states(MAX_PLAYERS), Err(AbyssError::InvalidInputActions(_))));
    assert!(actions.states(MAX_PLAYERS - 1).is_ok());
    assert!(matches!(actions.map_enabled(0, 1), Err(AbyssError::InvalidInputActions(_))));
    assert!(matches!(actions.set_map_enabled(0, 1, true), Err(AbyssError::InvalidInputActions(_))));
}

/// New actions start every player again: maps as the file says and nothing held.
#[test]
fn new_actions_start_every_player_again() {
    let maps = only("Button", vec![bind(json!({"key": "Space"}))]);
    let mut actions = using(maps.clone());
    actions.set_map_enabled(0, 0, false).unwrap();
    actions.states(3).unwrap();

    actions.use_set(set(maps));
    assert!(actions.map_enabled(0, 0).unwrap());
    let state = step(&mut actions, &keys(&[Key::Space]))[0];
    assert_eq!(state.flags, action_flags::HELD | action_flags::PRESSED);
}

#[test]
fn a_world_has_no_actions_until_it_is_told() {
    let mut world = AbyssWorld::new();
    world.update_bevy().unwrap();
    let actions = world.bevy_world_mut().resource_mut::<InputActions>().into_inner();
    assert!(actions.states(0).unwrap().is_empty());
}

fn world_using(maps: Vec<Value>) -> AbyssWorld {
    let mut world = AbyssWorld::new();
    world.bevy_world_mut().resource_mut::<InputActions>().use_set(set(maps));
    world
}

fn states(world: &mut AbyssWorld) -> Vec<ActionState> {
    world.bevy_world_mut().resource_mut::<InputActions>().states(0).unwrap().to_vec()
}

fn frame(world: &mut AbyssWorld) -> Vec<ActionState> {
    world.update_bevy().unwrap();
    states(world)
}

/// A key written into a world as a keyboard would write it moves its action on the next frame,
/// and stays held until it is written coming up.
#[test]
fn a_world_s_actions_move_with_the_keys_written_into_it() {
    let mut world = world_using(only("Button", vec![bind(json!({"key": "Space"}))]));

    inject_key(world.bevy_world_mut(), Key::Space, true);
    assert_eq!(states(&mut world)[0].flags, 0, "not before the frame");
    assert_eq!(frame(&mut world)[0].flags, action_flags::HELD | action_flags::PRESSED);
    assert_eq!(frame(&mut world)[0].flags, action_flags::HELD);

    inject_key(world.bevy_world_mut(), Key::Space, false);
    assert_eq!(frame(&mut world)[0].flags, action_flags::RELEASED);
}

/// In a world, a fixed step beginning takes what went down since the step before, its keys and its
/// actions alike: a press of a frame that took no step reaches the next, once.
#[test]
fn a_world_s_steps_take_each_press_once() {
    let mut world = world_using(only("Button", vec![bind(json!({"key": "Space"}))]));
    let begin_step = |world: &mut AbyssWorld| {
        world.bevy_world_mut().run_schedule(bevy_app::FixedFirst);
        let keys = crate::input::capture_for_step(world.bevy_world_mut());
        let actions =
            world.bevy_world_mut().resource_mut::<InputActions>().step_states(0).unwrap()[0];
        (keys.pressed(Key::Space), keys.held(Key::Space), actions.flags)
    };

    inject_key(world.bevy_world_mut(), Key::Space, true);
    frame(&mut world);
    frame(&mut world);
    let pressed = action_flags::HELD | action_flags::PRESSED;
    assert_eq!(begin_step(&mut world), (true, true, pressed), "pressed two frames ago");
    assert_eq!(begin_step(&mut world), (false, true, action_flags::HELD), "taken once");

    inject_key(world.bevy_world_mut(), Key::Space, false);
    frame(&mut world);
    let state = crate::input::capture_for_step(world.bevy_world_mut());
    assert!(!state.released(Key::Space), "not before its step begins");
    assert_eq!(begin_step(&mut world), (false, false, action_flags::RELEASED));
}

#[test]
fn a_step_reads_how_far_the_mouse_went_since_the_step_before() {
    let mut world = world_using(vec![map(
        "Player",
        0,
        true,
        vec![
            action("Look", "Vector2", vec![bind(json!({"mouse": "Motion"}))]),
            action(
                "Move",
                "Vector2",
                vec![
                    bind(json!({"mouse": "Motion"})),
                    bind(
                        json!({"composite": {"up": {"key": "W"}, "down": {"key": "S"}, "left": {"key": "A"}, "right": {"key": "D"}}}),
                    ),
                ],
            ),
        ],
    )]);
    let step = |world: &mut AbyssWorld| {
        crate::input::begin_step(world.bevy_world_mut());
        let mut actions = world.bevy_world_mut().resource_mut::<InputActions>();
        let states = actions.step_states(0).unwrap();
        [(states[0].x, states[0].y), (states[1].x, states[1].y)]
    };

    inject_mouse_motion(world.bevy_world_mut(), Vec2::new(3.0, 1.0));
    frame(&mut world);
    inject_mouse_motion(world.bevy_world_mut(), Vec2::new(2.0, 4.0));
    frame(&mut world);
    frame(&mut world);
    assert_eq!(
        step(&mut world),
        [(5.0, -5.0); 2],
        "every frame's since the step before, up positive"
    );
    assert_eq!(step(&mut world), [(0.0, 0.0); 2], "taken once");

    inject_mouse_motion(world.bevy_world_mut(), Vec2::new(1.0, 0.0));
    frame(&mut world);
    inject_key(world.bevy_world_mut(), Key::W, true);
    frame(&mut world);
    assert_eq!(step(&mut world), [(1.0, 0.0), (0.0, 1.0)], "a key held now is where it is");
}

#[test]
fn a_world_s_actions_move_with_the_mouse_written_into_it() {
    let mut world = world_using(vec![map(
        "Player",
        0,
        true,
        vec![
            action("Click", "Button", vec![bind(json!({"mouse": "Left"}))]),
            action("Look", "Vector2", vec![bind(json!({"mouse": "Motion"}))]),
            action("Scroll", "Vector2", vec![bind(json!({"mouse": "Scroll"}))]),
        ],
    )]);

    inject_mouse_button(world.bevy_world_mut(), mouse_button::LEFT, true).unwrap();
    inject_mouse_motion(world.bevy_world_mut(), Vec2::new(3.0, 5.0));
    inject_mouse_motion(world.bevy_world_mut(), Vec2::new(1.0, 0.0));
    inject_scroll(world.bevy_world_mut(), Vec2::new(0.0, -2.0));
    let states = frame(&mut world);
    assert_eq!(states[0].x, 1.0);
    assert_eq!((states[1].x, states[1].y), (4.0, -5.0), "summed, and down is negative");
    assert_eq!((states[2].x, states[2].y), (0.0, -2.0));

    let states = frame(&mut world);
    assert_eq!(states[1].flags, action_flags::RELEASED, "the mouse is still");

    assert!(inject_mouse_button(world.bevy_world_mut(), 3, true).is_err(), "two buttons' bits");
}

/// A trackpad's turn of the wheel, in its window's physical pixels, is counted in lines as a
/// wheel's is: made logical, then a hundred to a line, as Bevy counts them. A frame with turns of
/// both counts each in its own unit.
#[test]
fn a_trackpad_s_pixels_are_counted_as_lines() {
    use bevy_input::mouse::{MouseScrollUnit, MouseWheel};
    let mut world = world_using(only("Vector2", vec![bind(json!({"mouse": "Scroll"}))]));
    let mut window = bevy_window::Window::default();
    window.resolution.set_scale_factor(2.0);
    let window = world.bevy_world_mut().spawn((window, bevy_window::PrimaryWindow)).id();
    let phase = bevy_input::touch::TouchPhase::Moved;
    let turn = |unit, y| MouseWheel { unit, x: 0.0, y, window, phase };

    world.bevy_world_mut().write_message(turn(MouseScrollUnit::Pixel, -200.0));
    let states = frame(&mut world);
    assert_eq!((states[0].x, states[0].y), (0.0, -1.0), "200 pixels at twice the density");

    world.bevy_world_mut().write_message(turn(MouseScrollUnit::Pixel, 100.0));
    world.bevy_world_mut().write_message(turn(MouseScrollUnit::Line, 1.0));
    assert_eq!(frame(&mut world)[0].y, 1.5, "each in its own unit");
}

/// A step's wheel is in the unit its turns came in, not the unit of the frame it begins in: a
/// trackpad's pixels from a frame before stay pixels, and a step that saw both has all in lines.
#[test]
fn a_step_s_wheel_is_in_the_unit_its_turns_came_in() {
    use bevy_input::mouse::{MouseScrollUnit, MouseWheel};
    let mut world = world_using(only("Vector2", vec![bind(json!({"mouse": "Scroll"}))]));
    let mut window = bevy_window::Window::default();
    window.resolution.set_scale_factor(2.0);
    let window = world.bevy_world_mut().spawn((window, bevy_window::PrimaryWindow)).id();
    let phase = bevy_input::touch::TouchPhase::Moved;
    let turn = |unit, y| MouseWheel { unit, x: 0.0, y, window, phase };
    let step = |world: &mut AbyssWorld| {
        crate::input::begin_step(world.bevy_world_mut());
        let state = crate::input::capture_for_step(world.bevy_world_mut());
        (state.scroll_y, state.scroll_unit)
    };

    world.bevy_world_mut().write_message(turn(MouseScrollUnit::Pixel, 30.0));
    frame(&mut world);
    frame(&mut world);
    assert_eq!(step(&mut world), (30.0, 1), "pixels, from the frame before");

    world.bevy_world_mut().write_message(turn(MouseScrollUnit::Pixel, 100.0));
    frame(&mut world);
    world.bevy_world_mut().write_message(turn(MouseScrollUnit::Line, 2.0));
    frame(&mut world);
    assert_eq!(step(&mut world), (2.5, 0), "both, in lines");

    frame(&mut world);
    assert_eq!(step(&mut world), (0.0, 0), "none");
}

/// A gamepad connected, its buttons and sticks written, drives player zero; unplugged, it reads
/// nothing. It is the engine's own entity, not the game's.
#[test]
fn a_world_s_actions_move_with_a_gamepad_written_into_it() {
    let mut world = world_using(vec![map(
        "Player",
        0,
        true,
        vec![
            action("Jump", "Button", vec![bind(json!({"button": "South"}))]),
            action("Move", "Vector2", vec![bind(json!({"stick": "Left"}))]),
        ],
    )]);

    let gamepad = inject_pad(world.bevy_world_mut(), None);
    world.update_bevy().unwrap();
    let found = world.bevy_world().entity(gamepad);
    assert!(crate::inspect::is_engine(&found), "a gamepad is not one of the game's entities");

    inject_pad_button(world.bevy_world_mut(), gamepad, PadButton::South, 1.0);
    inject_pad_axis(world.bevy_world_mut(), gamepad, PadAxis::LeftStickX, 1.0);
    let states = frame(&mut world);
    assert_eq!(states[0].flags, action_flags::HELD | action_flags::PRESSED);
    assert!(close(states[1].x, 1.0), "{:?}", states[1]);

    inject_pad_gone(world.bevy_world_mut(), gamepad);
    let states = frame(&mut world);
    assert_eq!(states[0].flags, action_flags::RELEASED);
    assert_eq!(states[1].x, 0.0);
    let found = world.bevy_world().entity(gamepad);
    assert!(crate::inspect::is_engine(&found), "and is not when it is unplugged");
}

fn gate(keyboard_mouse: bool, pads: bool) -> InputGate {
    InputGate { keyboard_mouse, pads, picture: None, cursor: true }
}

/// With the keyboard and the mouse not the game's, a key reads nothing and a gamepad still does;
/// with gamepads not the game's either, nothing does.
#[test]
fn the_game_reads_only_the_devices_it_is_given() {
    let mut actions = using(only(
        "Button",
        vec![bind(json!({"key": "Space"})), bind(json!({"button": "South"}))],
    ));
    let mut space = keys(&[Key::Space]);
    space.motion = Vec2::new(3.0, 0.0);

    actions.set_gate(gate(false, true));
    assert_eq!(step(&mut actions, &space)[0].x, 0.0, "the keyboard is the editor's");
    let south = pads(vec![pad(&[(PadButton::South, 1.0)], &[])]);
    assert_eq!(step(&mut actions, &south)[0].x, 1.0, "a gamepad is still the game's");

    actions.set_gate(gate(false, false));
    let state = step(&mut actions, &south)[0];
    assert_eq!((state.x, state.flags), (0.0, action_flags::RELEASED), "and comes up as it goes");
    assert_eq!(actions.gate(), gate(false, false));
}

/// The mouse's motion, wheel and cursor reach the game with the keyboard, and zero does without
/// it, what was moving coming to rest.
#[test]
fn the_mouse_reaches_the_game_with_the_keyboard() {
    let mut actions = using(vec![map(
        "Player",
        0,
        true,
        vec![
            action("Look", "Vector2", vec![bind(json!({"mouse": "Motion"}))]),
            action("Scroll", "Vector2", vec![bind(json!({"mouse": "Scroll"}))]),
            action("Point", "Vector2", vec![bind(json!({"mouse": "Position"}))]),
            action("Act", "Button", vec![bind(json!({"key": "Space"}))]),
        ],
    )]);
    let mut moving = keys(&[Key::Space]);
    moving.motion = Vec2::new(3.0, 0.0);
    moving.scroll = Vec2::new(0.0, 1.0);
    moving.cursor = Some(Vec2::new(40.0, 30.0));

    let states = step(&mut actions, &moving);
    assert_eq!((states[0].x, states[1].y, states[2].x, states[3].x), (3.0, 1.0, 40.0, 1.0));

    actions.set_gate(gate(false, true));
    let states = step(&mut actions, &moving);
    for state in &states {
        assert_eq!(
            (state.x, state.y, state.flags),
            (0.0, 0.0, action_flags::RELEASED),
            "{states:?}"
        );
    }
}

/// Player zero's pointer is the cursor where the game was given it, in its picture's pixels: none
/// off the picture, none while the mouse is the editor's, and none ever for a player after zero.
#[test]
fn the_pointer_is_the_game_s_cursor_for_player_zero() {
    let mut actions = using(only("Button", vec![bind(json!({"key": "Space"}))]));
    assert_eq!(actions.pointer(0), None, "before a frame");

    let mut over = keys(&[]);
    over.cursor = Some(Vec2::new(40.0, 30.0));
    step(&mut actions, &over);
    assert_eq!(actions.pointer(0), Some(Vec2::new(40.0, 30.0)));
    assert_eq!(actions.pointer(1), None);

    step(&mut actions, &keys(&[]));
    assert_eq!(actions.pointer(0), None, "off the picture");

    actions.set_gate(gate(false, true));
    step(&mut actions, &over);
    assert_eq!(actions.pointer(0), None, "the mouse is the editor's");
}

/// A key held as the game is given the keyboard stays the editor's until it is let go of, so the
/// click or key that gave the game its focus is not the game's; pressed again, it is.
#[test]
fn a_key_held_as_the_game_is_given_the_keyboard_stays_back_until_let_go() {
    let mut actions = using(only("Button", vec![bind(json!({"key": "Space"}))]));
    let space = keys(&[Key::Space]);
    actions.set_gate(gate(false, true));
    step(&mut actions, &space);

    actions.set_gate(gate(true, true));
    assert_eq!(step(&mut actions, &space)[0].flags, 0, "held back");
    assert_eq!(step(&mut actions, &space)[0].flags, 0, "still");
    step(&mut actions, &keys(&[]));
    assert_eq!(step(&mut actions, &space)[0].flags, action_flags::HELD | action_flags::PRESSED);

    actions.set_gate(gate(false, true));
    assert_eq!(
        step(&mut actions, &space)[0].flags,
        action_flags::RELEASED,
        "the keyboard taken away"
    );
}

/// A mouse button too, and what was held comes up as the game loses the mouse.
#[test]
fn a_mouse_button_is_held_back_and_let_go_as_a_key_is() {
    let mut actions = using(only("Button", vec![bind(json!({"mouse": "Left"}))]));
    let click = Devices { mouse: mouse_button::LEFT, ..Devices::default() };
    actions.set_gate(gate(false, true));
    step(&mut actions, &click);
    actions.set_gate(gate(true, true));
    assert_eq!(step(&mut actions, &click)[0].flags, 0, "the click that gave it focus");
    step(&mut actions, &Devices::default());
    assert_eq!(step(&mut actions, &click)[0].flags, action_flags::HELD | action_flags::PRESSED);

    actions.set_gate(gate(false, true));
    assert_eq!(step(&mut actions, &click)[0].flags, action_flags::RELEASED);
}

/// The cursor is placed in the game's picture, and is in none of it outside it; over a picture of the
/// game drawn at a size of its own and scaled to fit, it is placed in the game, at that size.
#[test]
fn the_cursor_is_placed_in_the_game_s_picture() {
    let picture = GamePicture {
        window: None,
        min: Vec2::new(100.0, 50.0),
        size: Vec2::new(320.0, 200.0),
        game: Vec2::new(320.0, 200.0),
    };
    assert_eq!(picture.place(Vec2::new(100.0, 50.0)), Some(Vec2::ZERO));
    assert_eq!(picture.place(Vec2::new(419.0, 249.0)), Some(Vec2::new(319.0, 199.0)));
    assert_eq!(picture.place(Vec2::new(420.0, 100.0)), None);
    assert_eq!(picture.place(Vec2::new(99.0, 100.0)), None);
    assert_eq!(picture.place(Vec2::new(200.0, 250.0)), None);
    assert_eq!(picture.place(Vec2::new(200.0, 49.0)), None);

    let scaled = GamePicture { game: Vec2::new(1920.0, 1200.0), ..picture };
    assert_eq!(scaled.place(Vec2::new(260.0, 150.0)), Some(Vec2::new(960.0, 600.0)));
    assert_eq!(scaled.place(Vec2::new(100.0, 50.0)), Some(Vec2::ZERO));
    assert_eq!(scaled.place(Vec2::new(420.0, 100.0)), None);
}

/// Listening hears the first key, mouse button, gamepad button or stick's direction to go down
/// after it began - not one already held, nor the click that began it - and keeps it until it
/// begins again or stops.
#[test]
fn listening_hears_the_first_thing_pressed_after_it_began() {
    let mut actions = using(only("Button", vec![]));
    let mut held = keys(&[Key::ShiftLeft]);
    held.mouse = mouse_button::LEFT;
    step(&mut actions, &held);

    actions.listen(true, 0x1F);
    step(&mut actions, &held);
    assert_eq!(actions.listened(), None, "Shift and the click were down before");
    let mut more = keys(&[Key::ShiftLeft, Key::W]);
    more.mouse = mouse_button::LEFT;
    step(&mut actions, &more);
    assert_eq!(actions.listened(), Some(Listened::Key(Key::W)));
    step(&mut actions, &keys(&[Key::E]));
    assert_eq!(actions.listened(), Some(Listened::Key(Key::W)), "the first, kept");

    actions.listen(true, 0x1F);
    let click = Devices { mouse: mouse_button::LEFT, ..Devices::default() };
    step(&mut actions, &click);
    assert_eq!(actions.listened(), None, "the click that began it");
    step(&mut actions, &Devices::default());
    let right = Devices { mouse: mouse_button::RIGHT, ..Devices::default() };
    step(&mut actions, &right);
    assert_eq!(actions.listened(), Some(Listened::Mouse(mouse_button::RIGHT)));

    actions.listen(true, 0x1F);
    let light = pad(&[(PadButton::RightTrigger, 0.4)], &[(PadAxis::LeftStickY, -0.3)]);
    step(&mut actions, &pads(vec![light]));
    assert_eq!(actions.listened(), None, "not halfway");
    let pushed = pad(&[(PadButton::RightTrigger, 0.4)], &[(PadAxis::LeftStickY, -0.8)]);
    step(&mut actions, &pads(vec![pushed]));
    assert_eq!(actions.listened(), Some(Listened::Axis(PadAxis::LeftStickY, -1)));

    actions.listen(true, 0x1F);
    step(&mut actions, &pads(vec![pad(&[(PadButton::RightTrigger, 0.7)], &[])]));
    assert_eq!(actions.listened(), Some(Listened::Button(PadButton::RightTrigger)));

    // A button or stick held as it began is not what it hears.
    let held = pad(&[(PadButton::RightTrigger, 0.7)], &[(PadAxis::LeftStickX, 0.9)]);
    step(&mut actions, &pads(vec![held]));
    actions.listen(true, 0x1F);
    step(&mut actions, &pads(vec![held]));
    assert_eq!(actions.listened(), None, "held as it began");

    actions.listen(false, 0x1F);
    step(&mut actions, &keys(&[Key::Q]));
    assert_eq!(actions.listened(), None, "stopped");
}

/// Listening hears the devices whatever the game has of them: an editor binds a key while its
/// own panel has the keyboard.
#[test]
fn listening_hears_what_the_game_is_not_given() {
    let mut actions = using(only("Button", vec![]));
    actions.set_gate(gate(false, false));
    actions.listen(true, 0x1F);
    step(&mut actions, &keys(&[]));
    step(&mut actions, &keys(&[Key::Escape]));
    assert_eq!(actions.listened(), Some(Listened::Key(Key::Escape)));
}

/// Actions changed as a game plays keep each player's maps and what it holds, by identity: a held
/// action stays held with no edge, a map a player switched on stays on, and what is new starts as
/// the file says.
#[test]
fn a_change_keeps_what_each_player_has() {
    let jump = action("Jump", "Button", vec![bind(json!({"key": "Space"}))]);
    let player = json!({"id": id(), "name": "Player", "actions": [jump.clone()]});
    let ui = json!({"id": id(), "name": "UI", "priority": 10, "enabled": false, "actions": []});
    let mut actions = using(vec![player.clone(), ui.clone()]);
    actions.set_map_enabled(0, 1, true).unwrap();
    actions.set_map_enabled(1, 0, false).unwrap();
    let space = keys(&[Key::Space]);
    step(&mut actions, &space);

    let mut changed = player.clone();
    changed["actions"] = json!([jump, action("Crouch", "Button", vec![bind(json!({"key": "C"}))])]);
    let debug = json!({"id": id(), "name": "Debug", "enabled": false, "actions": []});
    actions.change_set(set(vec![debug, ui, changed]));

    let states = step(&mut actions, &space);
    assert_eq!(states[0].flags, action_flags::HELD, "held, with no edge");
    assert!(states[0].held_for > 0.0);
    assert_eq!(states[1].flags, 0, "Crouch, new");
    assert!(actions.map_enabled(0, 1).unwrap(), "UI on, where it moved");
    assert!(!actions.map_enabled(0, 0).unwrap(), "Debug, new, off as the file says");
    assert!(!actions.map_enabled(1, 2).unwrap(), "player 1's Player kept off");

    // Played again, every player starts as the file says.
    let unchanged = actions.set().clone();
    actions.use_set(unchanged);
    assert!(!actions.map_enabled(0, 1).unwrap());
}

/// A game on its own has its cursor hidden and shown on its window as it asks, and only as it
/// changes, so a cursor something else shows is not hidden again; held, it is held by the window
/// while the window has focus (`crate::window::hold_cursors`), not here; in an editor's world,
/// which hides the cursor in its Game panel itself, it is left alone.
#[test]
fn a_game_s_cursor_is_shown_on_its_window_as_it_changes() {
    use bevy_ecs::system::RunSystemOnce;
    use bevy_window::{CursorGrabMode, CursorOptions, PrimaryWindow, Window};

    let mut world = World::new();
    world.init_resource::<InputActions>();
    let window = world.spawn((Window::default(), PrimaryWindow)).id();
    let options = |world: &World| world.get::<CursorOptions>(window).cloned().unwrap_or_default();

    world.resource_mut::<InputActions>().set_cursor(GameCursor { locked: true, hidden: true });
    world.run_system_once(put_cursor).unwrap();
    assert_eq!(
        (options(&world).grab_mode, options(&world).visible),
        (CursorGrabMode::None, false),
        "hidden here, held by the window",
    );
    assert_eq!(
        world.resource::<InputActions>().cursor(),
        GameCursor { locked: true, hidden: true }
    );

    world.get_mut::<CursorOptions>(window).unwrap().visible = true;
    world.run_system_once(put_cursor).unwrap();
    assert!(options(&world).visible, "unchanged, so not put again");

    world.resource_mut::<InputActions>().set_cursor(GameCursor { locked: false, hidden: true });
    world.run_system_once(put_cursor).unwrap();
    assert!(!options(&world).visible);

    let mut actions = world.resource_mut::<InputActions>();
    actions.set_gate(InputGate { cursor: false, ..InputGate::default() });
    actions.set_cursor(GameCursor { locked: true, hidden: false });
    world.run_system_once(put_cursor).unwrap();
    assert!(!options(&world).visible, "an editor's to put");
}

/// A game's first cursor, free and shown, is what a window has already: its options are not
/// written, so nothing is handed to the platform, which on a phone has no cursor to let go of.
#[test]
fn a_cursor_as_the_window_has_it_is_not_written() {
    use bevy_ecs::system::RunSystemOnce;
    use bevy_window::{CursorOptions, PrimaryWindow, Window};

    let mut world = World::new();
    world.init_resource::<InputActions>();
    let window = world.spawn((Window::default(), PrimaryWindow)).id();
    let changed =
        |world: &World| world.entity(window).get_ref::<CursorOptions>().unwrap().last_changed();
    let spawned = changed(&world);
    world.increment_change_tick();

    world.run_system_once(put_cursor).unwrap();
    assert_eq!(changed(&world), spawned);
    assert_eq!(world.resource::<InputActions>().cursor(), GameCursor::default());

    world.resource_mut::<InputActions>().set_cursor(GameCursor { locked: false, hidden: true });
    world.run_system_once(put_cursor).unwrap();
    assert_ne!(changed(&world), spawned, "hidden differs, so it is written");
}

/// Listening hears the mouse buttons it is asked to and no others: none, and a key after a click
/// is what it hears; the middle and side buttons - an editor's page, clicked with the left and
/// right to stop it - and a side button is heard where a left click is not.
#[test]
fn listening_hears_only_the_mouse_buttons_asked() {
    let mut actions = using(only("Button", vec![]));
    actions.listen(true, 0);
    step(&mut actions, &Devices::default());
    let click = Devices { mouse: mouse_button::RIGHT, ..Devices::default() };
    step(&mut actions, &click);
    assert_eq!(actions.listened(), None);
    let mut both = keys(&[Key::G]);
    both.mouse = mouse_button::RIGHT;
    step(&mut actions, &both);
    assert_eq!(actions.listened(), Some(Listened::Key(Key::G)));

    let side = mouse_button::MIDDLE | mouse_button::BACK | mouse_button::FORWARD;
    actions.listen(true, side);
    step(&mut actions, &Devices::default());
    step(&mut actions, &Devices { mouse: mouse_button::LEFT, ..Devices::default() });
    assert_eq!(actions.listened(), None, "the left is the page's");
    let back = Devices { mouse: mouse_button::LEFT | mouse_button::BACK, ..Devices::default() };
    step(&mut actions, &back);
    assert_eq!(actions.listened(), Some(Listened::Mouse(mouse_button::BACK)));
}

/// Actions changed in a world told none before have a player all the same, which a frame moves on.
#[test]
fn a_change_with_no_players_yet_starts_one() {
    let mut actions = InputActions::default();
    actions.change_set(set(only("Button", vec![bind(json!({"key": "Space"}))])));
    assert_eq!(actions.players.len(), 1);
    actions.advance(&keys(&[Key::Space]), 0.1);
    assert_eq!(actions.players[0].states[0].x, 1.0);
}

/// The identity of the `at`th binding of `action` in the set in use.
fn binding_of(actions: &InputActions, action: &str, at: usize) -> String {
    let found = actions.set().actions().iter().find(|found| found.name == action).unwrap();
    format!("{:016x}", found.bindings[at].id)
}

/// A player's own binding reads in place of the game's: the key put there drives the action and
/// the game's no longer does, for that player alone; an empty list puts the game's back.
#[test]
fn a_player_s_own_binding_reads_in_place_of_the_game_s() {
    let mut actions = using(only(
        "Button",
        vec![bind(json!({"key": "Space"})), bind(json!({"button": "South"}))],
    ));
    let space = binding_of(&actions, "Act", 0);
    actions.set_overrides(0, &json!([{"binding": space, "key": "F"}]).to_string()).unwrap();
    assert_eq!(actions.overrides(0).unwrap().len(), 1);
    assert!(actions.overrides(1).unwrap().is_empty(), "player 1 has its own, none");

    assert_eq!(step(&mut actions, &keys(&[Key::Space]))[0].x, 0.0);
    assert_eq!(step(&mut actions, &keys(&[Key::F]))[0].x, 1.0);
    assert_eq!(
        step(&mut actions, &pads(vec![pad(&[(PadButton::South, 1.0)], &[])]))[0].x,
        1.0,
        "the other binding as it was"
    );

    actions.set_overrides(0, "[]").unwrap();
    assert!(actions.overrides(0).unwrap().is_empty());
    assert_eq!(step(&mut actions, &keys(&[Key::Space]))[0].x, 1.0);
}

/// An axis's two parts are put in place by their names, each where it is and the other as it was.
#[test]
fn a_part_of_an_axis_is_put_in_place() {
    let mut actions = using(only(
        "Axis",
        vec![bind(json!({"composite": {"negative": {"key": "A"}, "positive": {"key": "D"}}}))],
    ));
    let keys_binding = binding_of(&actions, "Act", 0);
    let negative = json!([{"binding": keys_binding, "part": "negative", "key": "J"}]);
    actions.set_overrides(0, &negative.to_string()).unwrap();
    assert_eq!(step(&mut actions, &keys(&[Key::J]))[0].x, -1.0);
    assert_eq!(step(&mut actions, &keys(&[Key::A]))[0].x, 0.0, "A is not negative any more");
    assert_eq!(step(&mut actions, &keys(&[Key::D]))[0].x, 1.0, "positive as it was");

    let positive = json!([{"binding": keys_binding, "part": "positive", "key": "L"}]);
    actions.set_overrides(0, &positive.to_string()).unwrap();
    assert_eq!(step(&mut actions, &keys(&[Key::L]))[0].x, 1.0);
    assert_eq!(step(&mut actions, &keys(&[Key::D]))[0].x, 0.0, "D is not positive any more");
    assert_eq!(step(&mut actions, &keys(&[Key::A]))[0].x, -1.0, "negative as it was");
}

/// A composite's part is put in place by its name, and the rest of it is as it was.
#[test]
fn a_part_of_a_composite_is_put_in_place() {
    let mut actions = using(only(
        "Vector2",
        vec![bind(
            json!({"composite": {"up": {"key": "W"}, "down": {"key": "S"}, "left": {"key": "A"}, "right": {"key": "D"}}}),
        )],
    ));
    let keys_binding = binding_of(&actions, "Act", 0);
    actions
        .set_overrides(0, &json!([{"binding": keys_binding, "part": "up", "key": "I"}, {"binding": keys_binding, "part": "right", "button": "DPadRight"}]).to_string())
        .unwrap();

    let state = step(&mut actions, &keys(&[Key::I]))[0];
    assert_eq!((state.x, state.y), (0.0, 1.0));
    assert_eq!(step(&mut actions, &keys(&[Key::W]))[0].y, 0.0, "W is not up any more");
    assert_eq!(step(&mut actions, &keys(&[Key::S]))[0].y, -1.0, "down as it was");
    assert_eq!(step(&mut actions, &keys(&[Key::A]))[0].x, -1.0, "left as it was");
    assert_eq!(step(&mut actions, &pads(vec![pad(&[(PadButton::DPadRight, 1.0)], &[])]))[0].x, 1.0);

    // The other two, each where it is.
    actions
        .set_overrides(0, &json!([{"binding": keys_binding, "part": "down", "key": "K"}, {"binding": keys_binding, "part": "left", "key": "J"}]).to_string())
        .unwrap();
    let state = step(&mut actions, &keys(&[Key::K]))[0];
    assert_eq!((state.x, state.y), (0.0, -1.0));
    let state = step(&mut actions, &keys(&[Key::J]))[0];
    assert_eq!((state.x, state.y), (-1.0, 0.0));
    assert_eq!(step(&mut actions, &keys(&[Key::A]))[0].x, 0.0, "A is not left any more");
    assert_eq!(step(&mut actions, &keys(&[Key::D]))[0].x, 1.0, "right as it was");
}

/// What a player put in place is what a map above claims from a map below it.
#[test]
fn a_player_s_own_key_is_claimed_as_the_game_s_is() {
    let mut actions = using(vec![
        map("Player", 0, true, vec![action("Jump", "Button", vec![bind(json!({"key": "Space"}))])]),
        map("UI", 10, true, vec![action("Submit", "Button", vec![bind(json!({"key": "Enter"}))])]),
    ]);
    let enter = binding_of(&actions, "Submit", 0);
    actions.set_overrides(0, &json!([{"binding": enter, "key": "Space"}]).to_string()).unwrap();
    let states = step(&mut actions, &keys(&[Key::Space]));
    assert_eq!((states[0].x, states[1].x), (0.0, 1.0), "Submit has Space now, and claims it");
}

/// Bindings that are not a player's own are refused, saying why, and the player keeps what it had.
#[test]
fn a_player_s_bindings_that_are_not_are_refused() {
    let mut actions = using(vec![map(
        "Player",
        0,
        true,
        vec![
            action("Jump", "Button", vec![bind(json!({"key": "Space"}))]),
            action(
                "Move",
                "Vector2",
                vec![
                    bind(
                        json!({"composite": {"up": {"key": "W"}, "down": {"key": "S"}, "left": {"key": "A"}, "right": {"key": "D"}}}),
                    ),
                    bind(json!({"stick": "Left"})),
                ],
            ),
        ],
    )]);
    let jump = binding_of(&actions, "Jump", 0);
    let keys_binding = binding_of(&actions, "Move", 0);
    let stick = binding_of(&actions, "Move", 1);
    actions.set_overrides(0, &json!([{"binding": jump, "key": "F"}]).to_string()).unwrap();

    let cases = [
        ("{", "cannot be used"),
        ("{}", "no list"),
        (&json!([{"key": "F"}]).to_string()[..], "names no binding"),
        (
            &json!([{"binding": "00000000000000ff", "key": "F"}]).to_string()[..],
            "which the actions have not",
        ),
        (&json!([{"binding": jump, "part": "up", "key": "F"}]).to_string()[..], "has no part up"),
        (
            &json!([{"binding": keys_binding, "part": "forward", "key": "F"}]).to_string()[..],
            "has no part forward",
        ),
        (
            &json!([{"binding": keys_binding, "part": "up", "stick": "Left"}]).to_string()[..],
            "does not fit Move",
        ),
        (&json!([{"binding": keys_binding, "key": "F"}]).to_string()[..], "does not fit Move"),
        (&json!([{"binding": stick, "key": "F"}]).to_string()[..], "does not fit Move"),
        (&json!([{"binding": jump, "stick": "Left"}]).to_string()[..], "does not fit Jump"),
        (&json!([{"binding": jump}]).to_string()[..], "names nothing to read"),
        (&json!([{"binding": jump, "key": "Spcae"}]).to_string()[..], "no key Spcae"),
    ];
    for (json, says) in cases {
        match actions.set_overrides(0, json) {
            Err(AbyssError::InvalidInputActions(why)) => {
                assert!(why.contains(says), "{json}: {why}")
            }
            other => panic!("{json} was not refused: {other:?}"),
        }
    }
    assert_eq!(actions.overrides(0).unwrap().len(), 1, "kept what it had");
    assert!(actions.set_overrides(MAX_PLAYERS, "[]").is_err());
}

/// Actions changed as the game plays keep a player's own bindings where theirs are still there and
/// still fit; used again, as Play does, the player starts with none.
#[test]
fn a_change_keeps_a_player_s_own_bindings_where_they_still_fit() {
    let jump = action("Jump", "Button", vec![bind(json!({"key": "Space"}))]);
    let crouch = action("Crouch", "Button", vec![bind(json!({"key": "C"}))]);
    let player = json!({"id": id(), "name": "Player", "actions": [jump.clone(), crouch.clone()]});
    let mut actions = using(vec![player.clone()]);
    let space = binding_of(&actions, "Jump", 0);
    let c = binding_of(&actions, "Crouch", 0);
    actions
        .set_overrides(
            0,
            &json!([{"binding": space, "key": "F"}, {"binding": c, "key": "X"}]).to_string(),
        )
        .unwrap();

    // Crouch taken away, Jump made a vector its key no longer fits.
    let mut changed = player.clone();
    changed["actions"] = json!([jump.clone()]);
    actions.change_set(set(vec![changed]));
    assert_eq!(actions.overrides(0).unwrap().len(), 1);
    assert_eq!(step(&mut actions, &keys(&[Key::F]))[0].x, 1.0);

    let mut vector = jump.clone();
    vector["type"] = json!("Vector2");
    vector["bindings"] = json!([{"id": vector["bindings"][0]["id"], "stick": "Left"}]);
    let mut moved = player.clone();
    moved["actions"] = json!([vector]);
    actions.change_set(set(vec![moved]));
    assert!(actions.overrides(0).unwrap().is_empty(), "a key no longer fits a vector");

    let again = actions.set().clone();
    actions.set_overrides(0, &json!([]).to_string()).unwrap();
    actions.use_set(again);
    assert!(actions.overrides(0).unwrap().is_empty());
}

/// The device a player last used: a key or a mouse button pressed, or the mouse moved further than
/// it drifts, is the keyboard and mouse; a gamepad's button or stick pushed past halfway is that
/// gamepad, its maker said; said changed on the frame it does; and only of what the game is given.
#[test]
fn the_device_last_used_is_the_one_that_did_something() {
    let mut actions = using(only("Button", vec![]));
    assert_eq!(actions.device(0), DeviceState::default());

    step(&mut actions, &keys(&[Key::Q]));
    assert_eq!(
        actions.device(0),
        DeviceState { kind: device_kind::KEYBOARD_MOUSE, vendor: 0, changed: 1 }
    );
    step(&mut actions, &keys(&[Key::Q]));
    assert_eq!(actions.device(0).changed, 0, "held, nothing new");

    let mut sony = pad(&[(PadButton::South, 1.0)], &[]);
    sony.vendor = 0x054c;
    step(&mut actions, &pads(vec![sony]));
    assert_eq!(
        actions.device(0),
        DeviceState { kind: device_kind::GAMEPAD, vendor: 0x054c, changed: 1 }
    );

    let drift = Devices { motion: Vec2::new(1.0, 1.0), pads: vec![sony], ..Devices::default() };
    step(&mut actions, &drift);
    assert_eq!(
        actions.device(0).kind,
        device_kind::GAMEPAD,
        "a pixel's drift is not the mouse used"
    );
    let mut typed = keys(&[Key::E]);
    typed.pads = vec![sony];
    step(&mut actions, &typed);
    assert_eq!(
        actions.device(0).kind,
        device_kind::KEYBOARD_MOUSE,
        "a pad's button held is not used again"
    );
    step(&mut actions, &drift);
    assert_eq!(actions.device(0).kind, device_kind::KEYBOARD_MOUSE, "nor is it while it is held");
    step(&mut actions, &Devices::default());
    step(&mut actions, &pads(vec![sony]));
    assert_eq!(actions.device(0).kind, device_kind::GAMEPAD, "pressed again, it is");
    let moved = Devices { motion: Vec2::new(6.0, 0.0), ..Devices::default() };
    step(&mut actions, &moved);
    assert_eq!(
        actions.device(0),
        DeviceState { kind: device_kind::KEYBOARD_MOUSE, vendor: 0, changed: 1 },
        "no maker for the keyboard and mouse"
    );

    let mut stick = pad(&[], &[(PadAxis::RightStickY, 0.7)]);
    stick.vendor = 0x045e;
    step(&mut actions, &pads(vec![stick]));
    assert_eq!((actions.device(0).kind, actions.device(0).vendor), (device_kind::GAMEPAD, 0x045e));
    step(&mut actions, &Devices { scroll: Vec2::new(0.0, 1.0), ..Devices::default() });
    assert_eq!(actions.device(0).kind, device_kind::KEYBOARD_MOUSE, "the wheel turned");
    step(&mut actions, &Devices { mouse: mouse_button::LEFT, ..Devices::default() });
    step(&mut actions, &pads(vec![stick]));
    step(&mut actions, &Devices { mouse: mouse_button::RIGHT, ..Devices::default() });
    assert_eq!(actions.device(0).kind, device_kind::KEYBOARD_MOUSE, "a button pressed");

    // Only what the game is given.
    actions.set_gate(gate(false, true));
    step(&mut actions, &pads(vec![stick]));
    step(&mut actions, &keys(&[Key::E]));
    assert_eq!(actions.device(0).kind, device_kind::GAMEPAD, "the keyboard is the editor's");
    actions.set_gate(gate(true, false));
    step(&mut actions, &Devices::default());
    step(&mut actions, &keys(&[Key::E]));
    step(&mut actions, &pads(vec![stick]));
    assert_eq!(actions.device(0).kind, device_kind::KEYBOARD_MOUSE, "and the pads too");

    assert_eq!(actions.device(1), DeviceState::default(), "no devices for player 1 yet");
}

/// A finger on the screen is the mouse's left button where it touches, the first finger of two:
/// held while it is down, the cursor following it, and let go of where it lifts.
#[test]
fn a_finger_on_the_screen_is_the_mouse_where_it_touches() {
    use bevy_input::touch::TouchPhase;

    let mut world = world_using(vec![map(
        "Player",
        0,
        true,
        vec![
            action("Click", "Button", vec![bind(json!({"mouse": "Left"}))]),
            action("Point", "Vector2", vec![bind(json!({"mouse": "Position"}))]),
        ],
    )]);

    inject_touch(world.bevy_world_mut(), 3, TouchPhase::Started, Vec2::new(40.0, 30.0));
    let states = frame(&mut world);
    assert_eq!(states[0].flags, action_flags::HELD | action_flags::PRESSED);
    assert_eq!((states[1].x, states[1].y), (40.0, 30.0));

    inject_touch(world.bevy_world_mut(), 4, TouchPhase::Started, Vec2::new(90.0, 10.0));
    inject_touch(world.bevy_world_mut(), 3, TouchPhase::Moved, Vec2::new(50.0, 35.0));
    let states = frame(&mut world);
    assert_eq!(states[0].flags, action_flags::HELD);
    assert_eq!((states[1].x, states[1].y), (50.0, 35.0), "the first finger, not the second");

    inject_touch(world.bevy_world_mut(), 4, TouchPhase::Ended, Vec2::new(90.0, 10.0));
    inject_touch(world.bevy_world_mut(), 3, TouchPhase::Ended, Vec2::new(50.0, 35.0));
    let states = frame(&mut world);
    assert_eq!(states[0].flags, action_flags::RELEASED);
    assert_eq!((states[1].x, states[1].y), (50.0, 35.0), "where it lifted");

    let states = frame(&mut world);
    assert_eq!(states[0].flags, 0);
    assert_eq!(
        world.bevy_world().resource::<InputActions>().game_devices().cursor,
        None,
        "no finger, no cursor"
    );

    // Touched and lifted within one frame: held that frame, let go of where it was the next.
    inject_touch(world.bevy_world_mut(), 5, TouchPhase::Started, Vec2::new(70.0, 60.0));
    inject_touch(world.bevy_world_mut(), 5, TouchPhase::Ended, Vec2::new(70.0, 60.0));
    let states = frame(&mut world);
    assert_eq!(states[0].flags, action_flags::HELD | action_flags::PRESSED, "a quick tap");
    assert_eq!((states[1].x, states[1].y), (70.0, 60.0));
    let states = frame(&mut world);
    assert_eq!(states[0].flags, action_flags::RELEASED);
    assert_eq!((states[1].x, states[1].y), (70.0, 60.0), "let go of where it tapped");
    frame(&mut world);
    assert_eq!(world.bevy_world().resource::<InputActions>().game_devices().cursor, None);
}

/// A key played into the game moves its action and its keyboard state on the next frame whatever has
/// the keyboard, while Bevy's keyboard, and the window's keys an editor's shortcuts read, never have it.
#[test]
fn a_key_played_reaches_the_game_alone_whatever_has_the_keyboard() {
    use bevy_input::{ButtonInput, keyboard::KeyCode};

    let mut world = world_using(only("Button", vec![bind(json!({"key": "Space"}))]));
    world.bevy_world_mut().resource_mut::<InputActions>().set_gate(gate(false, true));

    world.play_key(Key::Space as u32, true).unwrap();
    assert_eq!(states(&mut world)[0].flags, 0, "not before the frame");
    assert_eq!(frame(&mut world)[0].flags, action_flags::HELD | action_flags::PRESSED);
    let state = crate::input::capture_for_game(world.bevy_world_mut());
    assert!(state.held(Key::Space) && state.pressed(Key::Space));
    assert!(!world.bevy_world().resource::<ButtonInput<KeyCode>>().pressed(KeyCode::Space));
    assert!(world.read_window_keys().is_empty());

    assert_eq!(frame(&mut world)[0].flags, action_flags::HELD);
    let state = crate::input::capture_for_game(world.bevy_world_mut());
    assert!(state.held(Key::Space) && !state.pressed(Key::Space));

    world.play_key(Key::Space as u32, false).unwrap();
    assert_eq!(frame(&mut world)[0].flags, action_flags::RELEASED);
    let state = crate::input::capture_for_game(world.bevy_world_mut());
    assert!(state.released(Key::Space) && !state.held(Key::Space));
    assert!(world.play_key(9999, true).is_err());
}

/// A fixed step takes a press played into the game once, whatever the frames, as it takes a real one;
/// and with the keyboard not the game's.
#[test]
fn a_step_takes_a_played_press_once() {
    let mut world = world_using(only("Button", vec![bind(json!({"key": "Space"}))]));
    world.bevy_world_mut().resource_mut::<InputActions>().set_gate(gate(false, true));
    let begin_step = |world: &mut AbyssWorld| {
        world.bevy_world_mut().run_schedule(bevy_app::FixedFirst);
        let keys = crate::input::capture_for_step(world.bevy_world_mut());
        let actions =
            world.bevy_world_mut().resource_mut::<InputActions>().step_states(0).unwrap()[0];
        (keys.pressed(Key::Space), keys.held(Key::Space), actions.flags)
    };

    world.play_key(Key::Space as u32, true).unwrap();
    frame(&mut world);
    frame(&mut world);
    let pressed = action_flags::HELD | action_flags::PRESSED;
    assert_eq!(begin_step(&mut world), (true, true, pressed), "pressed two frames ago");
    assert_eq!(begin_step(&mut world), (false, true, action_flags::HELD), "taken once");

    world.let_go_of_played().unwrap();
    frame(&mut world);
    let state = crate::input::capture_for_step(world.bevy_world_mut());
    assert!(!state.released(Key::Space), "not before its step begins");
    assert_eq!(begin_step(&mut world), (false, false, action_flags::RELEASED));
}

/// The mouse played into the game moves, scrolls and clicks its actions and its state, each turn and
/// move read by one frame, with the mouse not the game's; a number that is no button is refused.
#[test]
fn the_mouse_played_reaches_the_game_alone() {
    let mut world = world_using(vec![map(
        "Player",
        0,
        true,
        vec![
            action("Look", "Vector2", vec![bind(json!({"mouse": "Motion"}))]),
            action("Scroll", "Vector2", vec![bind(json!({"mouse": "Scroll"}))]),
            action("Fire", "Button", vec![bind(json!({"mouse": "Left"}))]),
        ],
    )]);
    world.bevy_world_mut().resource_mut::<InputActions>().set_gate(gate(false, true));

    world.play_mouse_button(mouse_button::LEFT, true).unwrap();
    world.play_mouse_motion(3.0, 0.0).unwrap();
    world.play_scroll(0.0, 1.0).unwrap();
    let states = frame(&mut world);
    assert_eq!((states[0].x, states[1].y), (3.0, 1.0));
    assert_eq!(states[2].flags, action_flags::HELD | action_flags::PRESSED);
    let state = crate::input::capture_for_game(world.bevy_world_mut());
    assert_eq!(
        (state.mouse_held, state.mouse_pressed, state.motion_x, state.scroll_y),
        (mouse_button::LEFT, mouse_button::LEFT, 3.0, 1.0)
    );

    let states = frame(&mut world);
    assert_eq!((states[0].x, states[1].y, states[2].flags), (0.0, 0.0, action_flags::HELD));

    assert!(world.play_mouse_button(7, true).is_err());
    world.let_go_of_played().unwrap();
    assert_eq!(frame(&mut world)[2].flags, action_flags::RELEASED);
}
