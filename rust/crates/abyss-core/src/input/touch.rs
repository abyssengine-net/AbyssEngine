//! The fingers on a touch screen, as the game reads them: each its own, with where it is, where it
//! came down and how far it moved.
//!
//! Read from Bevy's `TouchInput` messages rather than its `Touches`: a finger's movement there is
//! measured from where it was as the last message came (bevy_input 0.20.1, `src/touch.rs:453-456`),
//! so a finger held still keeps the last frame it moved in as its movement, and `Touches` does not
//! say which window a finger is on, which an editor's Game panel needs. The first finger also stays
//! the mouse, as [`super::actions`] makes it, so the interface is tapped and dragged as it is
//! clicked.
//!
//! # In a fixed step
//!
//! A fixed step reads the fingers as they did since the step before began ([`GameTouches::step`]):
//! one that came down or lifted in any frame since says so to the step after, once, and how far one
//! moved is the frames' movements together, as [`super::StepInput`] gathers the keyboard and mouse.

use bevy_ecs::entity::Entity;
use bevy_ecs::message::{MessageCursor, Messages};
use bevy_ecs::query::With;
use bevy_ecs::resource::Resource;
use bevy_ecs::system::{Local, Query, Res, ResMut};
use bevy_input::touch::{TouchInput, TouchPhase};
use bevy_math::Vec2;

use super::actions::InputActions;

/// Bits in [`TouchReading::flags`].
pub mod touch_flags {
    /// It came down this frame; in a fixed step, since the step before.
    pub const PRESSED: u32 = 1 << 0;
    /// It lifted this frame, its last in the list; in a fixed step, since the step before.
    pub const RELEASED: u32 = 1 << 1;
    /// The system took it rather than it lifting, as a phone does for a call: [`RELEASED`] too.
    pub const CANCELED: u32 = 1 << 2;
}

/// One finger on the game's picture, as the game reads it.
///
/// `#[repr(C)]`, so C# mirrors it (`Abyss.Core.Touch`) and reads a frame's fingers in one copy.
/// Positions are in the game's logical pixels from its picture's top left, as the cursor's are.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq)]
pub struct TouchReading {
    /// The finger's number, the same from when it comes down until it lifts.
    pub id: u64,
    /// Where it is.
    pub position: [f32; 2],
    /// Where it came down.
    pub start: [f32; 2],
    /// How far it moved this frame; in a fixed step, since the step before.
    pub delta: [f32; 2],
    /// See [`touch_flags`].
    pub flags: u32,
    /// Nothing: so the size is a multiple of the `u64`'s alignment on every platform.
    pub reserved: u32,
}

const _: () = assert!(size_of::<TouchReading>() == 40, "C# reads a touch as 40 bytes");

/// A finger the game was given as it came down, until it lifts.
#[derive(Clone, Copy, Debug)]
struct Finger {
    id: u64,
    /// Where it is, in the game's logical pixels.
    at: Vec2,
    /// Where it came down.
    start: Vec2,
    /// Where it was as the frame began.
    before: Vec2,
    flags: u32,
}

/// The fingers the game reads: this frame's, and its fixed steps'.
#[derive(Resource, Default)]
pub struct GameTouches {
    fingers: Vec<Finger>,
    /// This frame's, in the order they came down.
    frame: Vec<TouchReading>,
    /// Gathered from the frames since the last step began.
    since: Vec<TouchReading>,
    /// What the step running, or the last one taken, sees.
    step: Vec<TouchReading>,
}

impl GameTouches {
    /// The fingers on the game's picture this frame, and those that lifted this frame, in the
    /// order they came down.
    pub fn frame(&self) -> &[TouchReading] {
        &self.frame
    }

    /// The fingers as the fixed step running, or the last one taken, reads them: those that came
    /// down, moved or lifted since the step before began, and those held.
    pub fn step(&self) -> &[TouchReading] {
        &self.step
    }

    /// Hands what was gathered to the step beginning: a step after it in the same frame sees the
    /// fingers still held, none of them come down or moved.
    pub(super) fn begin_step(&mut self) {
        self.step = core::mem::take(&mut self.since);
        self.since.extend(
            self.step
                .iter()
                .filter(|touch| touch.flags & touch_flags::RELEASED == 0)
                .map(|touch| TouchReading { delta: [0.0; 2], flags: 0, ..*touch }),
        );
    }

    /// Adds this frame's fingers to what the next step sees.
    fn gather(&mut self) {
        for touch in &self.frame {
            match self.since.iter_mut().find(|gathered| gathered.id == touch.id) {
                Some(gathered) => {
                    gathered.position = touch.position;
                    gathered.delta[0] += touch.delta[0];
                    gathered.delta[1] += touch.delta[1];
                    gathered.flags |= touch.flags;
                }
                None => self.since.push(*touch),
            }
        }
    }

    /// Lets go of every finger, as a world whose game stops: none is read again until it comes down again.
    pub fn clear(&mut self) {
        self.fingers.clear();
        self.frame.clear();
        self.since.clear();
        self.step.clear();
    }
}

/// Reads the frame's fingers out of Bevy's touch messages into [`GameTouches`].
///
/// A finger is the game's from the moment it comes down where the game has the mouse - for a game
/// an editor plays, on its Game panel's picture while the panel has it - until it lifts, wherever
/// it moves meanwhile, beyond the picture's edges too.
pub(crate) fn read_touches(
    mut touches: ResMut<GameTouches>,
    messages: Option<Res<Messages<TouchInput>>>,
    actions: Option<Res<InputActions>>,
    primary: Query<Entity, With<bevy_window::PrimaryWindow>>,
    mut cursor: Local<MessageCursor<TouchInput>>,
) {
    let touches = &mut *touches;
    touches.fingers.retain(|finger| finger.flags & touch_flags::RELEASED == 0);
    for finger in &mut touches.fingers {
        finger.before = finger.at;
        finger.flags = 0;
    }

    let gate = actions.map(|actions| actions.gate()).unwrap_or_default();
    let shown = gate.picture.and_then(|picture| picture.window).or_else(|| primary.single().ok());
    if let Some(messages) = messages {
        for message in cursor.read(&messages) {
            let place = |at: Vec2| match gate.picture {
                Some(picture) => picture.map(at),
                None => at,
            };
            let held = touches.fingers.iter_mut().find(|finger| finger.id == message.id);
            match (message.phase, held) {
                (TouchPhase::Started, held) => {
                    let on_picture = gate
                        .picture
                        .is_none_or(|picture| picture.place(message.position).is_some());
                    let on_window = gate.picture.is_none() || shown == Some(message.window);
                    if !gate.keyboard_mouse || !on_picture || !on_window {
                        continue;
                    }
                    let at = place(message.position);
                    let finger = Finger {
                        id: message.id,
                        at,
                        start: at,
                        before: at,
                        flags: touch_flags::PRESSED,
                    };
                    match held {
                        // A number the system gave again before its finger's lift was heard.
                        Some(held) => *held = finger,
                        None => touches.fingers.push(finger),
                    }
                }
                (TouchPhase::Moved, Some(held)) => held.at = place(message.position),
                (TouchPhase::Ended, Some(held)) => {
                    held.at = place(message.position);
                    held.flags |= touch_flags::RELEASED;
                }
                (TouchPhase::Canceled, Some(held)) => {
                    held.at = place(message.position);
                    held.flags |= touch_flags::RELEASED | touch_flags::CANCELED;
                }
                // Not the game's: it came down elsewhere, or while the game had no mouse.
                (_, None) => {}
            }
        }
    }

    touches.frame.clear();
    touches.frame.extend(touches.fingers.iter().map(|finger| TouchReading {
        id: finger.id,
        position: finger.at.to_array(),
        start: finger.start.to_array(),
        delta: (finger.at - finger.before).to_array(),
        flags: finger.flags,
        reserved: 0,
    }));
    touches.gather();
}

#[cfg(test)]
mod tests;
