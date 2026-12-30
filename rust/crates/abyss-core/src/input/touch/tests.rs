//! The fingers the game reads, written into a world as a touch screen would write them.

use bevy_input::touch::TouchPhase;

use super::*;
use crate::input::actions::{GamePicture, InputGate, inject_touch};
use crate::world::AbyssWorld;

use touch_flags::{CANCELED, PRESSED, RELEASED};

/// A finger as a test compares it: its number, where it is and came down, how far it moved, and
/// whether it came down or lifted.
type Read = (u64, [f32; 2], [f32; 2], [f32; 2], u32);

fn touch(world: &mut AbyssWorld, finger: u64, phase: TouchPhase, x: f32, y: f32) {
    inject_touch(world.bevy_world_mut(), finger, phase, Vec2::new(x, y));
}

/// Each finger as a frame reads it.
fn frame(world: &mut AbyssWorld) -> Vec<Read> {
    world.update_bevy().unwrap();
    read(world.bevy_world().resource::<GameTouches>().frame())
}

fn read(touches: &[TouchReading]) -> Vec<Read> {
    touches
        .iter()
        .map(|touch| (touch.id, touch.position, touch.start, touch.delta, touch.flags))
        .collect()
}

fn step(world: &mut AbyssWorld) -> Vec<Read> {
    crate::input::begin_step(world.bevy_world_mut());
    read(world.bevy_world().resource::<GameTouches>().step())
}

/// Each finger is read in the order it came down, with where it came down and how far it moved
/// that frame - none in a frame it held still, which Bevy's own touches would give its last
/// frame's movement for - and is read the frame it lifts, then no more.
#[test]
fn each_finger_is_read_with_where_it_came_down_and_how_far_it_moved() {
    let mut world = AbyssWorld::new();
    touch(&mut world, 3, TouchPhase::Started, 40.0, 30.0);
    assert_eq!(frame(&mut world), [(3, [40.0, 30.0], [40.0, 30.0], [0.0, 0.0], PRESSED)]);

    touch(&mut world, 4, TouchPhase::Started, 90.0, 10.0);
    touch(&mut world, 3, TouchPhase::Moved, 50.0, 35.0);
    assert_eq!(
        frame(&mut world),
        [
            (3, [50.0, 35.0], [40.0, 30.0], [10.0, 5.0], 0),
            (4, [90.0, 10.0], [90.0, 10.0], [0.0, 0.0], PRESSED)
        ]
    );
    assert_eq!(
        frame(&mut world),
        [
            (3, [50.0, 35.0], [40.0, 30.0], [0.0, 0.0], 0),
            (4, [90.0, 10.0], [90.0, 10.0], [0.0, 0.0], 0)
        ],
        "held still"
    );

    touch(&mut world, 3, TouchPhase::Ended, 55.0, 35.0);
    touch(&mut world, 4, TouchPhase::Canceled, 90.0, 10.0);
    assert_eq!(
        frame(&mut world),
        [
            (3, [55.0, 35.0], [40.0, 30.0], [5.0, 0.0], RELEASED),
            (4, [90.0, 10.0], [90.0, 10.0], [0.0, 0.0], RELEASED | CANCELED)
        ]
    );
    assert_eq!(frame(&mut world), []);

    // Touched and lifted within one frame: that frame both.
    touch(&mut world, 5, TouchPhase::Started, 70.0, 60.0);
    touch(&mut world, 5, TouchPhase::Ended, 72.0, 60.0);
    assert_eq!(
        frame(&mut world),
        [(5, [72.0, 60.0], [70.0, 60.0], [2.0, 0.0], PRESSED | RELEASED)]
    );
    assert_eq!(frame(&mut world), []);
}

/// A fixed step reads the fingers as they did since the step before began: one that came down or
/// lifted in a frame no step began in says so to the step after, its movement the frames' together,
/// and a second step in a frame sees the fingers held, none come down or moved.
#[test]
fn a_fixed_step_reads_the_fingers_since_the_step_before() {
    let mut world = AbyssWorld::new();
    touch(&mut world, 1, TouchPhase::Started, 0.0, 0.0);
    frame(&mut world);
    touch(&mut world, 1, TouchPhase::Moved, 10.0, 0.0);
    frame(&mut world);
    assert_eq!(step(&mut world), [(1, [10.0, 0.0], [0.0, 0.0], [10.0, 0.0], PRESSED)]);
    assert_eq!(step(&mut world), [(1, [10.0, 0.0], [0.0, 0.0], [0.0, 0.0], 0)], "a second step");

    touch(&mut world, 1, TouchPhase::Moved, 11.0, 0.0);
    frame(&mut world);
    touch(&mut world, 1, TouchPhase::Ended, 12.0, 0.0);
    frame(&mut world);
    frame(&mut world);
    assert_eq!(step(&mut world), [(1, [12.0, 0.0], [0.0, 0.0], [2.0, 0.0], RELEASED)]);
    assert_eq!(step(&mut world), []);
}

/// A game an editor plays reads a finger that came down on its Game panel's picture while the panel
/// has the mouse, in the game's pixels, until it lifts, dragged beyond the picture's edges too; a
/// finger that came down off the picture, or while the panel has no mouse, is the editor's alone.
#[test]
fn a_finger_is_the_game_s_where_it_came_down_on_its_picture() {
    let mut world = AbyssWorld::new();
    // The test's world has no window, so its fingers are on none: the placeholder.
    let picture = GamePicture {
        window: Some(Entity::PLACEHOLDER),
        min: Vec2::new(100.0, 100.0),
        size: Vec2::new(200.0, 100.0),
        game: Vec2::new(400.0, 200.0),
    };
    let gate = |keyboard_mouse| InputGate {
        keyboard_mouse,
        pads: true,
        picture: Some(picture),
        cursor: false,
    };
    world.bevy_world_mut().resource_mut::<InputActions>().set_gate(gate(true));

    touch(&mut world, 1, TouchPhase::Started, 50.0, 50.0);
    touch(&mut world, 2, TouchPhase::Started, 150.0, 120.0);
    assert_eq!(frame(&mut world), [(2, [100.0, 40.0], [100.0, 40.0], [0.0, 0.0], PRESSED)]);
    touch(&mut world, 2, TouchPhase::Moved, 350.0, 120.0);
    assert_eq!(
        frame(&mut world),
        [(2, [500.0, 40.0], [100.0, 40.0], [400.0, 0.0], 0)],
        "beyond its edge"
    );

    world.bevy_world_mut().resource_mut::<InputActions>().set_gate(gate(false));
    touch(&mut world, 3, TouchPhase::Started, 150.0, 120.0);
    touch(&mut world, 2, TouchPhase::Ended, 150.0, 120.0);
    assert_eq!(frame(&mut world), [(2, [100.0, 40.0], [100.0, 40.0], [-400.0, 0.0], RELEASED)]);
    touch(&mut world, 3, TouchPhase::Ended, 150.0, 120.0);
    assert_eq!(frame(&mut world), []);
}
