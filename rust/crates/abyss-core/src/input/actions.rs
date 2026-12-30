//! Input actions: what a player does (Move, Jump, Look), each bound to the keys, buttons and sticks
//! that do it, and read as one value a frame.
//!
//! A game asks whether Jump was pressed, not whether Space or a gamepad's South button was. Its
//! actions are listed in maps (`settings/input.json`, see [`ActionSet::parse`]), each a
//! [`ActionType::Button`], [`ActionType::Axis`] or [`ActionType::Vector2`] with the bindings that
//! drive it. Once a frame, in `PreUpdate` after Bevy reads the devices, every action of every
//! player is resolved into an [`ActionState`]: its value, whether it is held, whether it went down
//! or up this frame, and how long it has been held. A frame's code reads them all in one crossing,
//! as it reads [`super::InputState`].
//!
//! A fixed step reads them as of the step before instead ([`InputActions::step_states`]): pressed
//! if the action went down in any frame since that step began, released if it came up, held and
//! valued as it is now, but for a value the mouse's motion or wheel gives, which is how far they
//! went since that step began. A frame may take no step or several, so a step reading the frame's would
//! miss a press made in a frame that took none, and two steps in one frame would both take it.
//!
//! An action reads all its bindings and keeps the strongest: for a button the furthest pressed, for
//! an axis the furthest from zero either way, for a vector the longest. So a stick and WASD both
//! drive Move without knowing about each other.
//!
//! # Maps and priority
//!
//! Each player has each map enabled or disabled (a menu's map enabled while the menu is open), and
//! a disabled map's actions read zero from the next frame, so an action held as its map turns off
//! is released. When two enabled maps bind the same key, the higher-priority map claims it: the
//! lower one's binding reads zero while the higher map is enabled, whether or not the key is down.
//! So a menu's Cancel on Escape keeps the game's Pause on Escape from firing behind it, regardless
//! of which is read first. Maps of equal priority share. A composite gives up only the claimed
//! parts: a menu claiming the arrow keys leaves WASD moving.
//!
//! While a text field has focus, the keyboard reaches only the UI map, whose Up and Down leave the
//! field and whose Submit and Cancel it handles; other maps read no keys, so a W typed into a name
//! is a letter, not a step. The mouse and gamepads reach every map as usual. A key still held when
//! the field loses focus (the Enter that sent a chat line) stays hidden from other maps until
//! released and pressed again. See [`InputActions::set_typing`].
//!
//! # Players and devices
//!
//! Every state belongs to a player, numbered from zero. Player zero reads every keyboard, mouse and
//! gamepad; later players read nothing until devices can be assigned to players. Each has its own
//! enabled maps. Gamepad face buttons are named by position ([`PadButton::South`] is A on one
//! maker's pad and Cross on another's), since position is what all pads share, as in Bevy
//! (`GamepadButton`, bevy_input 0.20.1, `src/gamepad.rs:581`).
//!
//! Every value's `y` is positive upward: a stick pushed away, `W`, the mouse moved toward the top
//! of the screen. Bevy's mouse motion is positive downward, like screen pixels, and is flipped
//! here; [`super::InputState::motion_y`] keeps Bevy's. Only the cursor position is in window pixels
//! from the top left, since that is what it is for.

use bevy_app::{App, PreUpdate};
use bevy_ecs::message::MessageCursor;
use bevy_ecs::prelude::*;
use bevy_input::gamepad::{Gamepad, GamepadAxis, GamepadButton};
use bevy_input::keyboard::KeyCode;
use bevy_input::mouse::{
    AccumulatedMouseMotion, MouseButton, MouseScrollPixelsPerLine, MouseScrollUnit, MouseWheel,
};
use bevy_input::{ButtonInput, InputSystems};
use bevy_math::Vec2;
use serde_json::{Map, Value};

use super::{KEY_WORDS, Key, mouse_button};
use crate::error::{AbyssError, AbyssResult};

#[cfg(test)]
mod tests;

/// How many players a game can have.
pub const MAX_PLAYERS: u32 = 8;

/// How far a button action's value must go for it to be held: a gamepad's trigger halfway down.
pub const PRESS_POINT: f32 = 0.5;

/// The dead zone a gamepad's stick or axis has where its binding says none: how far it must move
/// from the middle before it reads anything, so a stick that does not quite come back to rest does
/// not walk a character away.
pub const STICK_DEADZONE: f32 = 0.2;

/// What an action's value is.
#[repr(u32)]
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ActionType {
    /// Pressed or not, with how far between zero and one: a key, a trigger.
    Button = 0,
    /// One number, negative one to one: a wheel, a stick's one direction, two keys for less and
    /// more.
    Axis = 1,
    /// Two numbers: a stick, four keys, the mouse's motion.
    Vector2 = 2,
}

/// A gamepad's button, by where it is on the pad rather than what it is labeled.
///
/// # The discriminants are the ABI
///
/// C# has the same list. Appending is the only safe change.
#[repr(u32)]
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[allow(missing_docs, reason = "the names say where each is")]
pub enum PadButton {
    South = 0,
    East = 1,
    West = 2,
    North = 3,
    LeftShoulder = 4,
    RightShoulder = 5,
    LeftTrigger = 6,
    RightTrigger = 7,
    Select = 8,
    Start = 9,
    LeftStickPress = 10,
    RightStickPress = 11,
    DPadUp = 12,
    DPadDown = 13,
    DPadLeft = 14,
    DPadRight = 15,
}

/// How many [`PadButton`]s there are.
pub const PAD_BUTTON_COUNT: usize = PadButton::DPadRight as usize + 1;

impl PadButton {
    /// Every button, in the order of its number.
    pub const ALL: [PadButton; PAD_BUTTON_COUNT] = [
        PadButton::South,
        PadButton::East,
        PadButton::West,
        PadButton::North,
        PadButton::LeftShoulder,
        PadButton::RightShoulder,
        PadButton::LeftTrigger,
        PadButton::RightTrigger,
        PadButton::Select,
        PadButton::Start,
        PadButton::LeftStickPress,
        PadButton::RightStickPress,
        PadButton::DPadUp,
        PadButton::DPadDown,
        PadButton::DPadLeft,
        PadButton::DPadRight,
    ];

    /// The button `name` names as this enum writes it, or `None`.
    pub fn named(name: &str) -> Option<Self> {
        Self::ALL.iter().copied().find(|button| format!("{button:?}") == name)
    }

    /// The button numbered `number`, or `None`.
    pub fn from_number(number: u32) -> Option<Self> {
        Self::ALL.get(number as usize).copied()
    }

    /// Bevy's name for it. The shoulders are Bevy's first triggers and the triggers its second
    /// (bevy_input 0.20.1, `src/gamepad.rs:596-603`).
    pub fn to_bevy(self) -> GamepadButton {
        match self {
            Self::South => GamepadButton::South,
            Self::East => GamepadButton::East,
            Self::West => GamepadButton::West,
            Self::North => GamepadButton::North,
            Self::LeftShoulder => GamepadButton::LeftTrigger,
            Self::RightShoulder => GamepadButton::RightTrigger,
            Self::LeftTrigger => GamepadButton::LeftTrigger2,
            Self::RightTrigger => GamepadButton::RightTrigger2,
            Self::Select => GamepadButton::Select,
            Self::Start => GamepadButton::Start,
            Self::LeftStickPress => GamepadButton::LeftThumb,
            Self::RightStickPress => GamepadButton::RightThumb,
            Self::DPadUp => GamepadButton::DPadUp,
            Self::DPadDown => GamepadButton::DPadDown,
            Self::DPadLeft => GamepadButton::DPadLeft,
            Self::DPadRight => GamepadButton::DPadRight,
        }
    }
}

/// One direction of a gamepad's stick, negative one to one, up and right positive.
///
/// The triggers are not here: they are buttons, [`PadButton::LeftTrigger`] and
/// [`PadButton::RightTrigger`], whose value goes from zero to one.
#[repr(u32)]
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[allow(missing_docs, reason = "the names say which each is")]
pub enum PadAxis {
    LeftStickX = 0,
    LeftStickY = 1,
    RightStickX = 2,
    RightStickY = 3,
}

/// How many [`PadAxis`] there are.
pub const PAD_AXIS_COUNT: usize = PadAxis::RightStickY as usize + 1;

impl PadAxis {
    /// Every axis, in the order of its number.
    pub const ALL: [PadAxis; PAD_AXIS_COUNT] =
        [PadAxis::LeftStickX, PadAxis::LeftStickY, PadAxis::RightStickX, PadAxis::RightStickY];

    /// The axis `name` names as this enum writes it, or `None`.
    pub fn named(name: &str) -> Option<Self> {
        Self::ALL.iter().copied().find(|axis| format!("{axis:?}") == name)
    }

    /// The axis numbered `number`, or `None`.
    pub fn from_number(number: u32) -> Option<Self> {
        Self::ALL.get(number as usize).copied()
    }

    /// Bevy's name for it.
    pub fn to_bevy(self) -> GamepadAxis {
        match self {
            Self::LeftStickX => GamepadAxis::LeftStickX,
            Self::LeftStickY => GamepadAxis::LeftStickY,
            Self::RightStickX => GamepadAxis::RightStickX,
            Self::RightStickY => GamepadAxis::RightStickY,
        }
    }
}

/// Both directions of a stick at once.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum PadStick {
    /// The left stick.
    Left,
    /// The right stick.
    Right,
    /// The four arrows of the pad, as a stick that is only ever at its middle, its edge or a
    /// diagonal.
    DPad,
}

/// What of the mouse a binding reads.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum MouseInput {
    /// The left button.
    Left,
    /// The right button.
    Right,
    /// The middle button, usually the wheel.
    Middle,
    /// The back button, where a mouse has one.
    Back,
    /// The forward button, where a mouse has one.
    Forward,
    /// How far it moved this frame, up positive.
    Motion,
    /// How far its wheel turned this frame, in lines: a trackpad's pixels are counted as lines too.
    Scroll,
    /// Where the cursor is in the window, in its pixels from the top left; zero outside it.
    Position,
}

impl MouseInput {
    const ALL: [MouseInput; 8] = [
        MouseInput::Left,
        MouseInput::Right,
        MouseInput::Middle,
        MouseInput::Back,
        MouseInput::Forward,
        MouseInput::Motion,
        MouseInput::Scroll,
        MouseInput::Position,
    ];

    fn named(name: &str) -> Option<Self> {
        Self::ALL.iter().copied().find(|input| format!("{input:?}") == name)
    }

    /// Its bit in [`mouse_button`], for a button.
    fn bit(self) -> Option<u32> {
        match self {
            Self::Left => Some(mouse_button::LEFT),
            Self::Right => Some(mouse_button::RIGHT),
            Self::Middle => Some(mouse_button::MIDDLE),
            Self::Back => Some(mouse_button::BACK),
            Self::Forward => Some(mouse_button::FORWARD),
            Self::Motion | Self::Scroll | Self::Position => None,
        }
    }
}

/// One thing on a device that a binding reads.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Source {
    /// A key, zero or one.
    Key(Key),
    /// A mouse button, zero or one, or the mouse's motion, wheel or position.
    Mouse(MouseInput),
    /// A gamepad's button, zero to one: a trigger goes between.
    Button(PadButton),
    /// One direction of a gamepad's stick.
    Axis(PadAxis),
    /// A gamepad's stick, both directions.
    Stick(PadStick),
}

impl Source {
    /// Whether it is two numbers rather than one.
    pub fn is_vector(self) -> bool {
        matches!(
            self,
            Self::Stick(_)
                | Self::Mouse(MouseInput::Motion | MouseInput::Scroll | MouseInput::Position)
        )
    }

    /// Whether it reads how far something went this frame rather than where it is: the mouse's
    /// motion and wheel, which a fixed step reads summed since the step before.
    fn is_amount(self) -> bool {
        matches!(self, Self::Mouse(MouseInput::Motion | MouseInput::Scroll))
    }

    /// Whether it is something pressed, zero to one, which is what a composite is made of.
    fn is_pressed(self) -> bool {
        match self {
            Self::Key(_) | Self::Button(_) => true,
            Self::Mouse(input) => input.bit().is_some(),
            Self::Axis(_) | Self::Stick(_) => false,
        }
    }

    /// The controls it reads, which are what a map claims: a stick is its two axes, so a map that
    /// binds the left stick claims `LeftStickX` from a map below it too.
    fn controls(self) -> Controls {
        match self {
            Self::Key(key) => Controls::one(key as u32),
            Self::Mouse(input) => Controls::one(MOUSE + input as u32),
            Self::Button(button) => Controls::one(PAD_BUTTONS + button as u32),
            Self::Axis(axis) => Controls::one(PAD_AXES + axis as u32),
            Self::Stick(PadStick::Left) => Controls::two(
                PAD_AXES + PadAxis::LeftStickX as u32,
                PAD_AXES + PadAxis::LeftStickY as u32,
            ),
            Self::Stick(PadStick::Right) => Controls::two(
                PAD_AXES + PadAxis::RightStickX as u32,
                PAD_AXES + PadAxis::RightStickY as u32,
            ),
            Self::Stick(PadStick::DPad) => Controls {
                numbers: [
                    PAD_BUTTONS + PadButton::DPadUp as u32,
                    PAD_BUTTONS + PadButton::DPadDown as u32,
                    PAD_BUTTONS + PadButton::DPadLeft as u32,
                    PAD_BUTTONS + PadButton::DPadRight as u32,
                ],
                count: 4,
            },
        }
    }
}

/// Where each kind of control is numbered from, in a [`Claims`]: keys from zero.
const MOUSE: u32 = 128;
const PAD_BUTTONS: u32 = 160;
const PAD_AXES: u32 = 192;
const CONTROL_WORDS: usize = 4;

const _: () = assert!(super::KEY_COUNT as u32 <= MOUSE, "a key would be numbered as the mouse");
const _: () = assert!(MOUSE + MouseInput::ALL.len() as u32 <= PAD_BUTTONS, "the mouse overlaps");
const _: () = assert!(PAD_BUTTONS + PAD_BUTTON_COUNT as u32 <= PAD_AXES, "buttons overlap");
const _: () = assert!(PAD_AXES + PAD_AXIS_COUNT as u32 <= CONTROL_WORDS as u32 * 64, "too many");

/// The controls one source reads, numbered as [`Claims`] numbers them.
#[derive(Clone, Copy)]
struct Controls {
    numbers: [u32; 4],
    count: usize,
}

impl Controls {
    fn one(number: u32) -> Self {
        Self { numbers: [number, 0, 0, 0], count: 1 }
    }

    fn two(first: u32, second: u32) -> Self {
        Self { numbers: [first, second, 0, 0], count: 2 }
    }

    fn iter(&self) -> impl Iterator<Item = u32> + '_ {
        self.numbers[..self.count].iter().copied()
    }
}

/// The controls the maps above have claimed.
#[derive(Clone, Copy, Default)]
struct Claims([u64; CONTROL_WORDS]);

impl Claims {
    fn claim(&mut self, source: Source) {
        for number in source.controls().iter() {
            self.0[number as usize / 64] |= 1 << (number % 64);
        }
    }

    /// Whether any control `source` reads is claimed.
    fn any(&self, source: Source) -> bool {
        source
            .controls()
            .iter()
            .any(|number| self.0[number as usize / 64] & (1 << (number % 64)) != 0)
    }
}

/// What a binding reads.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum BindingInput {
    /// One source, read as it is.
    Single(Source),
    /// Two pressed sources as an axis: the positive less the negative.
    Axis {
        /// What makes it negative: `A` of `A`/`D`.
        negative: Source,
        /// What makes it positive.
        positive: Source,
    },
    /// Four pressed sources as a vector, at most one long: `WASD`.
    Vector {
        /// Up, `W`.
        up: Source,
        /// Down, `S`.
        down: Source,
        /// Left, `A`.
        left: Source,
        /// Right, `D`.
        right: Source,
    },
}

impl BindingInput {
    /// Every source it reads.
    fn sources(&self) -> impl Iterator<Item = Source> {
        let (sources, count) = match *self {
            Self::Single(source) => ([source; 4], 1),
            Self::Axis { negative, positive } => ([negative, positive, negative, positive], 2),
            Self::Vector { up, down, left, right } => ([up, down, left, right], 4),
        };
        sources.into_iter().take(count)
    }
}

/// One way of driving an action, and what is done to its value.
#[derive(Clone, Debug, PartialEq)]
pub struct Binding {
    /// Its identity, which stays with it as the file is edited.
    pub id: u64,
    /// What it reads.
    pub input: BindingInput,
    /// How far from zero it must go before it reads anything, zero to below one; past that it
    /// is scaled back up so the dead zone's edge reads zero and the stick's edge one. A vector's
    /// is its length.
    pub deadzone: f32,
    /// Whether the value, or a vector's `x`, is turned the other way.
    pub invert_x: bool,
    /// Whether a vector's `y` is turned the other way.
    pub invert_y: bool,
    /// What the value is multiplied by, last.
    pub scale: f32,
}

impl Binding {
    /// Its value from `devices`, reading `input` - its own, or a player's in its place - a control
    /// the maps above have claimed reading zero.
    fn value(&self, input: &BindingInput, devices: &Devices, claims: &Claims) -> Vec2 {
        let pressed = |source: Source| {
            if claims.any(source) { 0.0 } else { devices.read(source).x.clamp(0.0, 1.0) }
        };
        let raw = match *input {
            BindingInput::Single(source) => {
                if claims.any(source) {
                    Vec2::ZERO
                } else {
                    devices.read(source)
                }
            }
            BindingInput::Axis { negative, positive } => {
                Vec2::new(pressed(positive) - pressed(negative), 0.0)
            }
            BindingInput::Vector { up, down, left, right } => {
                Vec2::new(pressed(right) - pressed(left), pressed(up) - pressed(down))
                    .clamp_length_max(1.0)
            }
        };

        let mut value = deadzoned(raw, self.deadzone);
        if self.invert_x {
            value.x = -value.x;
        }
        if self.invert_y {
            value.y = -value.y;
        }
        value * self.scale
    }
}

/// `value` with a dead zone of `deadzone` taken out of its length, and what is left scaled so the
/// zone's edge is zero and one is still one.
fn deadzoned(value: Vec2, deadzone: f32) -> Vec2 {
    if deadzone <= 0.0 {
        return value;
    }
    let length = value.length();
    if length <= deadzone {
        return Vec2::ZERO;
    }
    value * ((length - deadzone) / (1.0 - deadzone) / length)
}

/// One action: what a game asks about.
#[derive(Clone, Debug, PartialEq)]
pub struct Action {
    /// Its identity, which stays with it as it is renamed and moved.
    pub id: u64,
    /// What it is called, which code finds it by: unique in its map.
    pub name: String,
    /// What its value is.
    pub kind: ActionType,
    /// The map it is in, by its place in [`ActionSet::maps`].
    pub map: usize,
    /// What drives it.
    pub bindings: Vec<Binding>,
}

/// A map of actions, switched on and off as a whole.
#[derive(Clone, Debug, PartialEq)]
pub struct ActionMap {
    /// Its identity, which stays with it as it is renamed and moved.
    pub id: u64,
    /// What it is called: unique among the maps.
    pub name: String,
    /// Which of two maps that bind one key has it: the higher.
    pub priority: i32,
    /// Whether a player starts with it on.
    pub enabled: bool,
    /// Its actions, by their places in [`ActionSet::actions`].
    pub actions: std::ops::Range<usize>,
}

/// A game's actions, as `settings/input.json` says them.
#[derive(Clone, Debug, Default, PartialEq)]
pub struct ActionSet {
    maps: Vec<ActionMap>,
    actions: Vec<Action>,
    /// The maps by priority, highest first, each priority's in the order they are written.
    levels: Vec<Vec<usize>>,
}

impl ActionSet {
    /// Its maps, as they are written.
    pub fn maps(&self) -> &[ActionMap] {
        &self.maps
    }

    /// Every map's actions, one map's after another's, as they are written: an action's place in
    /// this is how a frame's states are read.
    pub fn actions(&self) -> &[Action] {
        &self.actions
    }

    /// The actions `json` says, as `settings/input.json` holds them:
    ///
    /// ```json
    /// {"abyssInput": 1, "maps": [{"id": "6a1f...", "name": "Player", "priority": 0, "enabled": true,
    ///   "actions": [{"id": "...", "name": "Jump", "type": "Button", "bindings": [
    ///     {"id": "...", "key": "Space"}, {"id": "...", "button": "South"}]}]}]}
    /// ```
    ///
    /// A binding names one of `key` (as [`Key`] writes it), `mouse` (as [`MouseInput`] does),
    /// `button` ([`PadButton`]), `axis` ([`PadAxis`]), `stick` (`Left`, `Right`, `DPad`), or
    /// `composite`: `{"negative": ..., "positive": ...}` for an axis, `{"up": ..., "down": ...,
    /// "left": ..., "right": ...}` for a vector, each part a key, mouse button or gamepad button
    /// named as a binding names it. A button action takes one number, an axis one number or a
    /// composite of two, a vector two numbers or a composite of four. A binding may set `deadzone`
    /// (default [`STICK_DEADZONE`] for a stick or axis, zero otherwise), `scale`, and `invert` for
    /// one number or `invertX` and `invertY` for two. A map's priority defaults to zero and it is
    /// enabled by default.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for invalid text, saying where and why.
    pub fn parse(json: &str) -> AbyssResult<Self> {
        let root: Value = serde_json::from_str(json).map_err(|why| {
            AbyssError::InvalidInputActions(format!("the input actions cannot be read: {why}"))
        })?;
        Self::from_value(&root).map_err(|why| {
            AbyssError::InvalidInputActions(format!("the input actions cannot be used: {why}"))
        })
    }

    fn from_value(root: &Value) -> Result<Self, String> {
        let written = root
            .get("maps")
            .and_then(Value::as_array)
            .ok_or_else(|| "they have no maps".to_owned())?;

        let mut set = Self::default();
        let mut ids = bevy_platform::collections::HashSet::new();
        let mut identity = |object: &Map<String, Value>, what: &str| -> Result<u64, String> {
            let id = object
                .get("id")
                .and_then(Value::as_str)
                .and_then(crate::sprite::sheet::parse_id)
                .ok_or_else(|| format!("{what} has no identity of sixteen hexadecimal digits"))?;
            if !ids.insert(id) {
                return Err(format!("{what} has the identity {id:016x}, which another has"));
            }
            Ok(id)
        };

        for (at, map) in written.iter().enumerate() {
            let map = map.as_object().ok_or_else(|| format!("map {} is no object", at + 1))?;
            let name = named(map, &format!("map {}", at + 1))?;
            if set.maps.iter().any(|other| other.name == name) {
                return Err(format!("two maps are called {name}"));
            }
            let id = identity(map, &name)?;
            let priority = match map.get("priority") {
                None => 0,
                Some(value) => value
                    .as_i64()
                    .and_then(|number| i32::try_from(number).ok())
                    .ok_or_else(|| format!("{name}'s priority is no whole number"))?,
            };
            let enabled = flag(map, "enabled", true, &name)?;

            let start = set.actions.len();
            let index = set.maps.len();
            let actions = match map.get("actions") {
                None => &Vec::new(),
                Some(actions) => {
                    actions.as_array().ok_or_else(|| format!("{name}'s actions are no list"))?
                }
            };
            for (place, action) in actions.iter().enumerate() {
                let what = format!("{name}'s action {}", place + 1);
                let action = action.as_object().ok_or_else(|| format!("{what} is no object"))?;
                let action_name = named(action, &what)?;
                let what = format!("{name}/{action_name}");
                if set.actions[start..].iter().any(|other| other.name == action_name) {
                    return Err(format!("{name} has two actions called {action_name}"));
                }
                let action_id = identity(action, &what)?;
                let kind = match action.get("type").and_then(Value::as_str) {
                    Some("Button") => ActionType::Button,
                    Some("Axis") => ActionType::Axis,
                    Some("Vector2") => ActionType::Vector2,
                    Some(other) => {
                        return Err(format!("{what} is a {other}: Button, Axis or Vector2"));
                    }
                    None => return Err(format!("{what} does not say its type")),
                };
                let mut bindings = Vec::new();
                if let Some(written) = action.get("bindings") {
                    let written = written
                        .as_array()
                        .ok_or_else(|| format!("{what}'s bindings are no list"))?;
                    for (place, binding) in written.iter().enumerate() {
                        let at = format!("{what}'s binding {}", place + 1);
                        let binding =
                            binding.as_object().ok_or_else(|| format!("{at} is no object"))?;
                        let id = identity(binding, &at)?;
                        bindings.push(read_binding(binding, id, kind, &at)?);
                    }
                }
                set.actions.push(Action {
                    id: action_id,
                    name: action_name,
                    kind,
                    map: index,
                    bindings,
                });
            }

            set.maps.push(ActionMap {
                id,
                name,
                priority,
                enabled,
                actions: start..set.actions.len(),
            });
        }

        let mut priorities: Vec<i32> = set.maps.iter().map(|map| map.priority).collect();
        priorities.sort_unstable_by(|a, b| b.cmp(a));
        priorities.dedup();
        set.levels = priorities
            .into_iter()
            .map(|priority| {
                (0..set.maps.len()).filter(|&map| set.maps[map].priority == priority).collect()
            })
            .collect();
        Ok(set)
    }
}

/// An object's name, which must have more than spaces in it.
fn named(object: &Map<String, Value>, what: &str) -> Result<String, String> {
    match object.get("name").and_then(Value::as_str) {
        Some(name) if !name.trim().is_empty() => Ok(name.to_owned()),
        _ => Err(format!("{what} has no name")),
    }
}

/// An object's `key`, `fallback` where it has none.
fn flag(
    object: &Map<String, Value>,
    key: &str,
    fallback: bool,
    what: &str,
) -> Result<bool, String> {
    match object.get(key) {
        None => Ok(fallback),
        Some(value) => {
            value.as_bool().ok_or_else(|| format!("{what}'s {key} is not true or false"))
        }
    }
}

/// The source an object names: one of `key`, `mouse`, `button`, `axis` and `stick`, or `None` for
/// one that names none of them.
fn source_of(object: &Map<String, Value>, what: &str) -> Result<Option<Source>, String> {
    let mut found = None;
    for kind in ["key", "mouse", "button", "axis", "stick"] {
        let Some(value) = object.get(kind) else {
            continue;
        };
        if found.is_some() {
            return Err(format!("{what} names more than one thing to read"));
        }
        let name = value.as_str().ok_or_else(|| format!("{what}'s {kind} is no name"))?;
        let source = match kind {
            "key" => Key::named(name).map(Source::Key),
            "mouse" => MouseInput::named(name).map(Source::Mouse),
            "button" => PadButton::named(name).map(Source::Button),
            "axis" => PadAxis::named(name).map(Source::Axis),
            _ => match name {
                "Left" => Some(Source::Stick(PadStick::Left)),
                "Right" => Some(Source::Stick(PadStick::Right)),
                "DPad" => Some(Source::Stick(PadStick::DPad)),
                _ => None,
            },
        };
        found = Some(source.ok_or_else(|| format!("{what} names no {kind} {name}"))?);
    }
    Ok(found)
}

/// A composite's part `key`: something pressed.
fn part(composite: &Map<String, Value>, key: &str, what: &str) -> Result<Source, String> {
    let at = format!("{what}'s {key}");
    let object = composite
        .get(key)
        .and_then(Value::as_object)
        .ok_or_else(|| format!("{what} has no {key}"))?;
    match source_of(object, &at)? {
        Some(source) if source.is_pressed() => Ok(source),
        Some(_) => Err(format!("{at} is not a key, mouse button or gamepad button")),
        None => Err(format!("{at} names nothing to read")),
    }
}

fn read_binding(
    object: &Map<String, Value>,
    id: u64,
    kind: ActionType,
    what: &str,
) -> Result<Binding, String> {
    let single = source_of(object, what)?;
    let input = match (single, object.get("composite")) {
        (Some(_), Some(_)) => return Err(format!("{what} names more than one thing to read")),
        (None, None) => return Err(format!("{what} names nothing to read")),
        (Some(source), None) => {
            let fits = match kind {
                ActionType::Button | ActionType::Axis => !source.is_vector(),
                ActionType::Vector2 => source.is_vector(),
            };
            if !fits {
                let (reads, wants) =
                    if source.is_vector() { ("two numbers", "one") } else { ("one number", "two") };
                return Err(format!("{what} reads {reads}, and its action wants {wants}"));
            }
            BindingInput::Single(source)
        }
        (None, Some(composite)) => {
            let composite =
                composite.as_object().ok_or_else(|| format!("{what}'s composite is no object"))?;
            match kind {
                ActionType::Button => {
                    return Err(format!("{what} is a composite, and a button takes none"));
                }
                ActionType::Axis => BindingInput::Axis {
                    negative: part(composite, "negative", what)?,
                    positive: part(composite, "positive", what)?,
                },
                ActionType::Vector2 => BindingInput::Vector {
                    up: part(composite, "up", what)?,
                    down: part(composite, "down", what)?,
                    left: part(composite, "left", what)?,
                    right: part(composite, "right", what)?,
                },
            }
        }
    };

    let stick = matches!(input, BindingInput::Single(Source::Axis(_) | Source::Stick(_)));
    let deadzone = match object.get("deadzone") {
        None if stick => STICK_DEADZONE,
        None => 0.0,
        Some(value) => match value.as_f64() {
            Some(number) if (0.0..1.0).contains(&number) => number as f32,
            _ => return Err(format!("{what}'s dead zone is not from zero to below one")),
        },
    };
    let scale = match object.get("scale") {
        None => 1.0,
        Some(value) => match value.as_f64() {
            Some(number) if number.is_finite() => number as f32,
            _ => return Err(format!("{what}'s scale is no number")),
        },
    };
    let (invert_x, invert_y) = if kind == ActionType::Vector2 {
        if object.contains_key("invert") {
            return Err(format!("{what} reads two numbers: invertX and invertY, not invert"));
        }
        (flag(object, "invertX", false, what)?, flag(object, "invertY", false, what)?)
    } else {
        if object.contains_key("invertX") || object.contains_key("invertY") {
            return Err(format!("{what} reads one number: invert, not invertX or invertY"));
        }
        (flag(object, "invert", false, what)?, false)
    };

    Ok(Binding { id, input, deadzone, invert_x, invert_y, scale })
}

/// Bits in [`ActionState::flags`].
pub mod action_flags {
    /// It is held: a button pressed past [`super::PRESS_POINT`], an axis or vector off zero.
    pub const HELD: u32 = 1 << 0;
    /// It went from not held to held this frame.
    pub const PRESSED: u32 = 1 << 1;
    /// It went from held to not held this frame.
    pub const RELEASED: u32 = 1 << 2;
    /// Its value is an amount, how far the mouse moved or its wheel turned this frame (in a fixed
    /// step, since the step before), not a position such as a stick's: code turning a view by it
    /// turns by the amount, and by a stick's value times the frame's seconds.
    pub const AMOUNT: u32 = 1 << 3;
}

/// One action of one player's, this frame.
///
/// `#[repr(C)]`, so C# mirrors it and reads a frame's at once.
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct ActionState {
    /// Its value: a button's how far pressed, an axis's, a vector's `x`.
    pub x: f32,
    /// A vector's `y`, up positive; zero for the rest.
    pub y: f32,
    /// Seconds since it was pressed, by the game's clock: zero the frame it is pressed, and on
    /// the frame it is let go, how long it was held.
    pub held_for: f32,
    /// What `held_for` was the frame before: zero where it was not held. A hold crosses a time
    /// on the one frame `held_for` reaches it and this has not, which is how code asks for
    /// something done once after holding for half a second.
    pub held_before: f32,
    /// See [`action_flags`].
    pub flags: u32,
}

/// What every device says this frame: what an action reads.
#[derive(Clone, Debug, Default)]
pub struct Devices {
    /// Keys held, by [`Key`]'s number.
    pub keys: [u64; KEY_WORDS],
    /// Mouse buttons held; see [`mouse_button`].
    pub mouse: u32,
    /// How far the mouse moved, as Bevy says it: down positive.
    pub motion: Vec2,
    /// How far the wheel turned, in lines.
    pub scroll: Vec2,
    /// Where the cursor is in the window, when it is in one.
    pub cursor: Option<Vec2>,
    /// Every gamepad's buttons and sticks.
    pub pads: Vec<PadReading>,
}

/// What one gamepad says.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct PadReading {
    /// Each [`PadButton`], by its number, zero to one.
    pub buttons: [f32; PAD_BUTTON_COUNT],
    /// Each [`PadAxis`], by its number, negative one to one.
    pub axes: [f32; PAD_AXIS_COUNT],
    /// Its maker's number, as USB numbers them, or zero where it does not say: what tells an
    /// Xbox pad from a PlayStation one.
    pub vendor: u16,
}

impl Devices {
    /// What `source` reads, as [`Source`] says.
    ///
    /// A gamepad's is the one pressed furthest of every pad's, so a player with two pads uses
    /// either.
    pub fn read(&self, source: Source) -> Vec2 {
        let held = |bit: bool| Vec2::new(if bit { 1.0 } else { 0.0 }, 0.0);
        match source {
            Source::Key(key) => held(super::bit(&self.keys, key)),
            Source::Mouse(MouseInput::Motion) => Vec2::new(self.motion.x, -self.motion.y),
            Source::Mouse(MouseInput::Scroll) => self.scroll,
            Source::Mouse(MouseInput::Position) => self.cursor.unwrap_or(Vec2::ZERO),
            Source::Mouse(button) => held(button.bit().is_some_and(|bit| self.mouse & bit != 0)),
            Source::Button(button) => Vec2::new(
                self.pads.iter().map(|pad| pad.buttons[button as usize]).fold(0.0, f32::max),
                0.0,
            ),
            Source::Axis(axis) => Vec2::new(
                self.pads
                    .iter()
                    .map(|pad| pad.axes[axis as usize])
                    .fold(0.0, |best, value| if value.abs() > best.abs() { value } else { best }),
                0.0,
            ),
            Source::Stick(stick) => self
                .pads
                .iter()
                .map(|pad| {
                    let (x, y) = match stick {
                        PadStick::Left => (
                            pad.axes[PadAxis::LeftStickX as usize],
                            pad.axes[PadAxis::LeftStickY as usize],
                        ),
                        PadStick::Right => (
                            pad.axes[PadAxis::RightStickX as usize],
                            pad.axes[PadAxis::RightStickY as usize],
                        ),
                        PadStick::DPad => (
                            pad.buttons[PadButton::DPadRight as usize]
                                - pad.buttons[PadButton::DPadLeft as usize],
                            pad.buttons[PadButton::DPadUp as usize]
                                - pad.buttons[PadButton::DPadDown as usize],
                        ),
                    };
                    // A stick at its corner reads each direction whole, which is longer than
                    // one; an action reads at most one, as a composite's diagonal is.
                    Vec2::new(x, y).clamp_length_max(1.0)
                })
                .fold(Vec2::ZERO, |best, value| {
                    if value.length_squared() > best.length_squared() { value } else { best }
                }),
        }
    }
}

/// What one player reads in place of one of the game's bindings, or of one part of a composite: a
/// key the player chose. Kept by the binding's identity, so the game's actions can change round it.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Override {
    /// The binding's identity.
    pub binding: u64,
    /// The composite's part, by its place - `negative`, `positive`, or `up`, `down`, `left`,
    /// `right` - or `None` for a binding of one source.
    pub part: Option<u8>,
    /// What it reads instead.
    pub source: Source,
}

/// The names of a composite's parts, in their places.
const AXIS_PARTS: [&str; 2] = ["negative", "positive"];
const VECTOR_PARTS: [&str; 4] = ["up", "down", "left", "right"];

/// `input` with `source` in `part`'s place, or in place of its one source; `None` where that does
/// not fit it: a part of a binding of one source, no part of a composite, a stick in a part, or a
/// source of the wrong shape for `kind`.
fn overridden(
    input: BindingInput,
    kind: ActionType,
    part: Option<u8>,
    source: Source,
) -> Option<BindingInput> {
    match (input, part) {
        (BindingInput::Single(_), None) => {
            let fits = match kind {
                ActionType::Button | ActionType::Axis => !source.is_vector(),
                ActionType::Vector2 => source.is_vector(),
            };
            fits.then_some(BindingInput::Single(source))
        }
        (BindingInput::Axis { negative, positive }, Some(at)) if source.is_pressed() => match at {
            0 => Some(BindingInput::Axis { negative: source, positive }),
            1 => Some(BindingInput::Axis { negative, positive: source }),
            _ => None,
        },
        (BindingInput::Vector { up, down, left, right }, Some(at)) if source.is_pressed() => {
            match at {
                0 => Some(BindingInput::Vector { up: source, down, left, right }),
                1 => Some(BindingInput::Vector { up, down: source, left, right }),
                2 => Some(BindingInput::Vector { up, down, left: source, right }),
                3 => Some(BindingInput::Vector { up, down, left, right: source }),
                _ => None,
            }
        }
        _ => None,
    }
}

/// One player's maps on and off, its bindings of its own and its actions this frame.
#[derive(Clone, Debug, PartialEq)]
struct PlayerState {
    enabled: Vec<bool>,
    states: Vec<ActionState>,
    /// Each action as the fixed step running, or the last one taken, sees it: see
    /// [`PlayerState::begin_step`].
    stepped: Vec<ActionState>,
    /// What each action did in the frames since the last step began.
    since: Vec<SinceStep>,
    /// Whether each action's value this frame is an amount ([`Source::is_amount`]).
    amounts: Vec<bool>,
    /// Each button switched on with its map while it was held: neither held nor pressed until it
    /// is let go, so a key that opened a menu is not taken by the menu's map as a press of its own,
    /// nor the key that closed it by the game's.
    waiting: Vec<bool>,
    overrides: Vec<Override>,
}

/// What an action did in the frames since the last fixed step began.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
struct SinceStep {
    /// It went down in one of them.
    pressed: bool,
    /// It came up in one of them, last after being held this long.
    released: Option<f32>,
    /// Its values summed over those whose value was an amount ([`Source::is_amount`]).
    moved: Vec2,
}

impl PlayerState {
    fn new(set: &ActionSet) -> Self {
        Self {
            enabled: set.maps.iter().map(|map| map.enabled).collect(),
            states: vec![ActionState::default(); set.actions.len()],
            stepped: vec![ActionState::default(); set.actions.len()],
            since: vec![SinceStep::default(); set.actions.len()],
            amounts: vec![false; set.actions.len()],
            waiting: vec![false; set.actions.len()],
            overrides: Vec::new(),
        }
    }

    /// Gathers what this frame's states say went down and up, and the amounts they read, into what
    /// the next step sees.
    fn gather(&mut self) {
        for ((state, since), &amount) in self.states.iter().zip(&mut self.since).zip(&self.amounts)
        {
            if amount {
                since.moved += Vec2::new(state.x, state.y);
            }
            if state.flags & action_flags::PRESSED != 0 {
                since.pressed = true;
            }
            if state.flags & action_flags::RELEASED != 0 {
                since.released = Some(state.held_for);
            }
        }
    }

    /// Each action as a step beginning sees it: its value, and whether it is held, as it is now, but
    /// where its value is an amount, or zero, the amounts it read since the step before summed;
    /// pressed or released if it went down or up in any frame since the step before began; held
    /// for as long as it is, or was where it came up since; and held before for as long as the step
    /// before saw, where it has been held ever since.
    fn begin_step(&mut self) {
        for (((state, since), stepped), &amount) in
            self.states.iter().zip(&mut self.since).zip(&mut self.stepped).zip(&self.amounts)
        {
            let since = core::mem::take(since);
            let now = Vec2::new(state.x, state.y);
            let summed = amount || now == Vec2::ZERO;
            let value = if summed { since.moved } else { now };
            let held = state.flags & action_flags::HELD != 0;
            let mut flags = if held { action_flags::HELD } else { 0 };
            if summed && value != Vec2::ZERO {
                flags |= action_flags::AMOUNT;
            }
            if since.pressed {
                flags |= action_flags::PRESSED;
            }
            if since.released.is_some() {
                flags |= action_flags::RELEASED;
            }
            let held_for = match since.released {
                _ if held => state.held_for,
                Some(was) => was,
                None => 0.0,
            };
            let kept_held = stepped.flags & action_flags::HELD != 0 && since.released.is_none();
            let held_before = if kept_held { stepped.held_for } else { 0.0 };
            *stepped = ActionState { x: value.x, y: value.y, held_for, held_before, flags };
        }
    }

    /// What `binding` of an action of `kind` reads for this player: its own, with what the player
    /// put in its place, where that still fits it.
    fn input_of(&self, binding: &Binding, kind: ActionType) -> BindingInput {
        let mut input = binding.input;
        for kept in self.overrides.iter().filter(|kept| kept.binding == binding.id) {
            if let Some(changed) = overridden(input, kind, kept.part, kept.source) {
                input = changed;
            }
        }
        input
    }

    /// This player as it is for `set`, which follows `was`: what it had of the maps and actions
    /// `set` still has, by their identities, and the rest as `set` starts them.
    fn kept(&self, was: &ActionSet, set: &ActionSet) -> Self {
        let mut player = Self::new(set);
        for (at, map) in set.maps.iter().enumerate() {
            if let Some(before) = was.maps.iter().position(|before| before.id == map.id) {
                player.enabled[at] = self.enabled[before];
            }
        }
        for (at, action) in set.actions.iter().enumerate() {
            if let Some(before) = was.actions.iter().position(|before| before.id == action.id) {
                player.states[at] = self.states[before];
                player.stepped[at] = self.stepped[before];
                player.since[at] = self.since[before];
                player.amounts[at] = self.amounts[before];
            }
        }
        // A player's own bindings, where the binding is still there and they still fit it.
        player.overrides = self
            .overrides
            .iter()
            .copied()
            .filter(|kept| {
                set.actions.iter().any(|action| {
                    action.bindings.iter().any(|binding| {
                        binding.id == kept.binding
                            && overridden(binding.input, action.kind, kept.part, kept.source)
                                .is_some()
                    })
                })
            })
            .collect();
        player
    }

    /// Moves this player on by a frame: map `typing` reads `devices`, and every other map `others`,
    /// which is `devices` but for the keys a text field keeps from them.
    fn advance(
        &mut self,
        set: &ActionSet,
        (devices, others, typing): (&Devices, &Devices, Option<usize>),
        delta: f32,
    ) {
        let mut claims = Claims::default();
        for level in &set.levels {
            for &map in level {
                let on = self.enabled[map];
                let devices = if typing == Some(map) { devices } else { others };
                for index in set.maps[map].actions.clone() {
                    let action = &set.actions[index];
                    let (value, amount) = if on {
                        strongest(action, self, devices, &claims)
                    } else {
                        (Vec2::ZERO, false)
                    };
                    self.amounts[index] = amount;
                    let mut held = match action.kind {
                        ActionType::Button => value.x >= PRESS_POINT,
                        ActionType::Axis | ActionType::Vector2 => value != Vec2::ZERO,
                    };
                    if self.waiting[index] {
                        self.waiting[index] = held;
                        held = false;
                    }
                    self.states[index] = next(self.states[index], value, held, delta);
                    if amount {
                        self.states[index].flags |= action_flags::AMOUNT;
                    }
                }
            }
            // Claimed after the level is read, so maps of one priority share.
            for &map in level {
                if self.enabled[map] {
                    for action in &set.actions[set.maps[map].actions.clone()] {
                        for binding in &action.bindings {
                            let input = self.input_of(binding, action.kind);
                            input.sources().for_each(|source| claims.claim(source));
                        }
                    }
                }
            }
        }
    }
}

/// The value of `action`'s strongest binding, as `player` has them, and whether that binding
/// reads an amount ([`Source::is_amount`]).
fn strongest(
    action: &Action,
    player: &PlayerState,
    devices: &Devices,
    claims: &Claims,
) -> (Vec2, bool) {
    let mut best = Vec2::ZERO;
    let mut amount = false;
    for binding in &action.bindings {
        let input = player.input_of(binding, action.kind);
        let value = binding.value(&input, devices, claims);
        let stronger = match action.kind {
            // A button's value is how far it is pressed, whichever way its binding turned it.
            ActionType::Button => value.x.abs() > best.x,
            ActionType::Axis => value.x.abs() > best.x.abs(),
            ActionType::Vector2 => value.length_squared() > best.length_squared(),
        };
        if stronger {
            best = match action.kind {
                ActionType::Button => Vec2::new(value.x.abs(), 0.0),
                ActionType::Axis => Vec2::new(value.x, 0.0),
                ActionType::Vector2 => value,
            };
            amount = matches!(input, BindingInput::Single(source) if source.is_amount());
        }
    }
    (best, amount)
}

/// The state after `was`, now `value` and `held`, `delta` seconds on.
fn next(was: ActionState, value: Vec2, held: bool, delta: f32) -> ActionState {
    let held_before = was.flags & action_flags::HELD != 0;
    let before = if held_before { was.held_for } else { 0.0 };
    let mut flags = 0;
    if held {
        flags |= action_flags::HELD;
        if !held_before {
            flags |= action_flags::PRESSED;
        }
    } else if held_before {
        flags |= action_flags::RELEASED;
    }
    let held_for = match (held_before, held) {
        (false, true) | (false, false) => 0.0,
        (true, _) => was.held_for + delta,
    };
    ActionState { x: value.x, y: value.y, held_for, held_before: before, flags }
}

/// What of the devices the game has. A game on its own has all of them; an editor gives the game
/// the keyboard and the mouse only while its Game panel has focus, and says where the game's
/// picture is, which the cursor's position is measured in.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct InputGate {
    /// Whether the game reads the keyboard and the mouse.
    pub keyboard_mouse: bool,
    /// Whether the game reads gamepads.
    pub pads: bool,
    /// Where the game's picture is, which the cursor's position is measured from; `None` for the
    /// whole of the primary window.
    pub picture: Option<GamePicture>,
    /// Whether the engine puts the game's cursor, locked or hidden, on the primary window itself,
    /// as a game on its own has it; an editor, which holds it in its Game panel, says no.
    pub cursor: bool,
}

impl Default for InputGate {
    /// Every device the game's, its picture the whole window and its cursor put on it: a game on
    /// its own.
    fn default() -> Self {
        Self { keyboard_mouse: true, pads: true, picture: None, cursor: true }
    }
}

/// What a game asks of the cursor: held in its window for a camera turned by the mouse, which
/// moves on by the mouse's motion while the cursor stands still, and hidden.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct GameCursor {
    /// Held where it is.
    pub locked: bool,
    /// Not shown over the game.
    pub hidden: bool,
}

/// Where a game's picture is: a rectangle of a window, in its logical pixels, and the size of the
/// game it shows, which differs where the picture is the game drawn at a size of its own and scaled
/// to fit, as an editor's Game view does for a resolution it is set to.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct GamePicture {
    /// The window it is in; `None` for the primary one.
    pub window: Option<Entity>,
    /// Its top left corner, from the window's.
    pub min: Vec2,
    /// How big it is.
    pub size: Vec2,
    /// How big the game it shows is, in the game's logical pixels: what a cursor over it is
    /// measured in.
    pub game: Vec2,
}

impl GamePicture {
    /// Where `cursor`, in the window's pixels, is in the game the picture shows, or `None` where it
    /// is outside the picture.
    pub fn place(&self, cursor: Vec2) -> Option<Vec2> {
        let at = cursor - self.min;
        (at.x >= 0.0 && at.y >= 0.0 && at.x < self.size.x && at.y < self.size.y)
            .then(|| self.map(cursor))
    }

    /// Where `cursor`, in the window's pixels, is in the game the picture shows, beyond its edges
    /// too: a finger dragged out of the picture.
    pub fn map(&self, cursor: Vec2) -> Vec2 {
        (cursor - self.min) * self.game / self.size
    }
}

/// The first key, mouse button, gamepad button or stick's direction pressed since an editor
/// started to listen for one, to bind it.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Listened {
    /// A key.
    Key(Key),
    /// A mouse button, by its bit in [`mouse_button`].
    Mouse(u32),
    /// A gamepad's button.
    Button(PadButton),
    /// One direction of a gamepad's stick pushed past halfway, and which way: one or negative one.
    Axis(PadAxis, i32),
}

/// How far a gamepad's button or stick must go to be heard by [`InputActions::listen`], and to make
/// a gamepad the device last used.
const LISTEN_POINT: f32 = 0.5;

/// How far the mouse must move in a frame, in pixels, to make it the device last used: further than
/// a hand resting on it drifts.
const MOTION_POINT: f32 = 2.0;

/// Which kind of device a player last used; see [`DeviceState`].
pub mod device_kind {
    /// None yet.
    pub const NONE: u32 = 0;
    /// The keyboard and the mouse.
    pub const KEYBOARD_MOUSE: u32 = 1;
    /// A gamepad.
    pub const GAMEPAD: u32 = 2;
}

/// The device a player last used: what a prompt names the buttons for.
///
/// `#[repr(C)]`, so C# reads it with the frame's states.
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct DeviceState {
    /// See [`device_kind`].
    pub kind: u32,
    /// A gamepad's maker's number, as USB numbers them; zero for the keyboard, or a pad that
    /// does not say.
    pub vendor: u32,
    /// One on the frame it changed.
    pub changed: u32,
}

/// What an editor listening for a binding has heard.
#[derive(Debug, Default)]
struct Listen {
    on: bool,
    /// The mouse buttons heard, as [`mouse_button`]'s bits: not those that stop the listening, as
    /// an editor's page is clicked with the left and right.
    mouse: u32,
    /// Whether every mouse button has been up since it began, so the click that began it is not
    /// what it hears.
    mouse_clear: bool,
    heard: Option<Listened>,
}

/// A world's actions and every player's states of them: nothing until a game says what its
/// actions are ([`InputActions::use_set`]).
#[derive(Resource, Debug, Default)]
pub struct InputActions {
    set: ActionSet,
    players: Vec<PlayerState>,
    gate: InputGate,
    /// Whether the keyboard and the mouse were kept from the game the frame before, which a world
    /// starts without.
    was_shut: bool,
    /// The keys and mouse buttons held as they were given to the game, which stay the editor's
    /// until they are let go of.
    held_back: ([u64; KEY_WORDS], u32),
    /// What the game reads this frame, made from what the devices say; kept to be filled again.
    gated: Devices,
    /// What is played into the game this frame ([`super::PlayedInput`]), which it reads whatever the gate says.
    played: super::Played,
    /// What the devices said the frame before, which a key going down is heard against.
    previous: Devices,
    /// Whether a text field has the keyboard, and the map that hears it then; see
    /// [`Self::set_typing`].
    typing: (bool, Option<u32>),
    /// Whether a text field had the keyboard the frame before.
    was_typing: bool,
    /// The keys held as a text field let go of the keyboard, which the maps it kept them from hear
    /// only once they are let go of and pressed anew.
    typed: [u64; KEY_WORDS],
    /// What the maps a text field keeps keys from read: what the game has, but those keys; kept to
    /// be filled again.
    keyless: Devices,
    listen: Listen,
    cursor: GameCursor,
    /// What of the game's cursor was put on the window last, which is put again only as it
    /// changes, so that nothing else's cursor is fought over.
    cursor_put: Option<GameCursor>,
    /// The device player zero last used.
    device: DeviceState,
    /// How many times a set was put in use, every player starting again; see [`Self::uses`].
    uses: u64,
}

impl InputActions {
    /// The actions in use.
    pub fn set(&self) -> &ActionSet {
        &self.set
    }

    /// Uses `set` from the next frame: every player starts again, its maps on as `set` says and
    /// nothing held.
    pub fn use_set(&mut self, set: ActionSet) {
        self.players = vec![PlayerState::new(&set)];
        self.set = set;
        self.uses += 1;
    }

    /// How many times a set was put in use by [`Self::use_set`], every player's maps put back as it
    /// says: what holds the game for the UI map reads to hold it again (`crate::ui::navigation`).
    pub fn uses(&self) -> u64 {
        self.uses
    }

    /// Changes to `set` from the next frame as a game plays, each player keeping what it had of
    /// the maps and actions `set` still has, by their identities: a map on stays on, and an action
    /// held stays held with no edge. A map or action new to it starts as `set` says.
    pub fn change_set(&mut self, set: ActionSet) {
        let was = std::mem::take(&mut self.players);
        self.players = was.iter().map(|player| player.kept(&self.set, &set)).collect();
        if self.players.is_empty() {
            self.players.push(PlayerState::new(&set));
        }
        self.set = set;
    }

    /// What of the devices the game has, from the next frame.
    pub fn set_gate(&mut self, gate: InputGate) {
        self.gate = gate;
    }

    /// What of the devices the game has.
    pub fn gate(&self) -> InputGate {
        self.gate
    }

    /// Gives the keyboard to a text field from the next frame, or takes it back: while `typing`,
    /// its keys reach map `map` alone - the UI map, whose Navigate, Submit and Cancel a field still
    /// hears - and every other map reads none, for player zero, who reads the keyboard. A key held
    /// as it is taken back stays from those maps until it is let go of.
    pub fn set_typing(&mut self, typing: bool, map: Option<u32>) {
        self.typing = (typing, map);
    }

    /// Whether a text field has the keyboard, and the map that hears it, as
    /// [`Self::set_typing`] said.
    pub fn typing(&self) -> (bool, Option<u32>) {
        self.typing
    }

    /// What of the devices the game had on the last frame, as the gate let it through: the keys and
    /// buttons it held, its cursor in its picture and the wheel. What the interface's pointer is
    /// fed from (`crate::ui`).
    pub fn game_devices(&self) -> &Devices {
        &self.gated
    }

    /// What the game asks of the cursor, from the next frame.
    pub fn set_cursor(&mut self, cursor: GameCursor) {
        self.cursor = cursor;
    }

    /// What the game asks of the cursor.
    pub fn cursor(&self) -> GameCursor {
        self.cursor
    }

    /// The device `player` last used: a key or a mouse button pressed, the mouse moved further than
    /// it drifts, or a gamepad's button or stick pushed past halfway, of what the game is given.
    /// Only player zero has devices yet.
    pub fn device(&self, player: u32) -> DeviceState {
        if player == 0 { self.device } else { DeviceState::default() }
    }

    /// Where the mouse's cursor was over the game's picture on the last frame, in the game's
    /// logical pixels from its top left, for `player`: `None` where it was off the picture, the
    /// mouse was not the game's, or for a player after zero, who reads no mouse.
    pub fn pointer(&self, player: u32) -> Option<Vec2> {
        if player == 0 { self.gated.cursor } else { None }
    }

    /// Puts `player`'s own bindings in place of the game's from the next frame, as `json` says
    /// them: `[{"binding": "6a1f...", "key": "F"}, {"binding": "...", "part": "up", "key": "I"}]`,
    /// a part for a composite's, what it reads named as the file names a binding's. They replace
    /// every one the player had.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for text that is not a list of them, a binding the
    /// actions do not have, a part its binding has not, or what does not fit it: a stick in a
    /// part, or a source of the wrong shape for its action. The player keeps what it had.
    pub fn set_overrides(&mut self, player: u32, json: &str) -> AbyssResult<()> {
        let refused = |why: String| {
            AbyssError::InvalidInputActions(format!("a player's bindings cannot be used: {why}"))
        };
        let written: Value = serde_json::from_str(json).map_err(|why| refused(why.to_string()))?;
        let list = written.as_array().ok_or_else(|| refused("they are no list".to_owned()))?;
        let mut overrides = Vec::with_capacity(list.len());
        for (at, item) in list.iter().enumerate() {
            let what = format!("binding {}", at + 1);
            let item = item.as_object().ok_or_else(|| refused(format!("{what} is no object")))?;
            let id = item
                .get("binding")
                .and_then(Value::as_str)
                .and_then(crate::sprite::sheet::parse_id)
                .ok_or_else(|| refused(format!("{what} names no binding")))?;
            let (action, binding) = self
                .set
                .actions
                .iter()
                .find_map(|action| {
                    action.bindings.iter().find(|binding| binding.id == id).map(|b| (action, b))
                })
                .ok_or_else(|| {
                    refused(format!("{what} is {id:016x}, which the actions have not"))
                })?;
            let part = match item.get("part") {
                None | Some(Value::Null) => None,
                Some(name) => {
                    let name = name
                        .as_str()
                        .ok_or_else(|| refused(format!("{what}'s part is no name")))?;
                    let parts: &[&str] = match binding.input {
                        BindingInput::Axis { .. } => &AXIS_PARTS,
                        BindingInput::Vector { .. } => &VECTOR_PARTS,
                        BindingInput::Single(_) => &[],
                    };
                    let at = parts.iter().position(|part| *part == name).ok_or_else(|| {
                        refused(format!("{what}'s binding of {} has no part {name}", action.name))
                    })?;
                    Some(at as u8)
                }
            };
            let source = source_of(item, &what)
                .map_err(refused)?
                .ok_or_else(|| refused(format!("{what} names nothing to read")))?;
            if overridden(binding.input, action.kind, part, source).is_none() {
                return Err(refused(format!("{what} does not fit {}'s binding", action.name)));
            }
            overrides.push(Override { binding: id, part, source });
        }
        self.player(player)?.overrides = overrides;
        Ok(())
    }

    /// `player`'s own bindings, in place of the game's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for a player past [`MAX_PLAYERS`].
    pub fn overrides(&mut self, player: u32) -> AbyssResult<&[Override]> {
        Ok(&self.player(player)?.overrides)
    }

    /// Starts listening for the next key, mouse button of those `mouse` has the bits of, gamepad
    /// button or stick pushed past halfway, forgetting what was heard before; or stops.
    pub fn listen(&mut self, on: bool, mouse: u32) {
        self.listen = Listen { on, mouse, mouse_clear: false, heard: None };
    }

    /// What has been heard since listening began, if anything has.
    pub fn listened(&self) -> Option<Listened> {
        self.listen.heard
    }

    /// Moves every player on by one frame of what `devices` say, `delta` seconds after the last:
    /// as much of it as the game has (see [`InputGate`]), and heard by an editor listening.
    pub fn advance(&mut self, devices: &Devices, delta: f32) {
        self.hear(devices);
        self.notice(devices);

        let mut gated = std::mem::take(&mut self.gated);
        self.gate_into(devices, &mut gated);
        let kept = self.keep_typed(&gated);
        let typing = self.typing.1.map(|map| map as usize);
        let nothing = Devices::default();
        for (index, player) in self.players.iter_mut().enumerate() {
            // Only the first player has devices until devices can be given to players.
            let read = match index {
                0 => (&gated, if kept { &self.keyless } else { &gated }, typing),
                _ => (&nothing, &nothing, None),
            };
            player.advance(&self.set, read, delta);
            player.gather();
        }
        self.gated = gated;

        self.previous.clone_from(devices);
    }

    /// A fixed step begins: what each player's actions did in the frames since the last one began
    /// becomes what this one reads ([`step_states`](Self::step_states)).
    pub fn begin_step(&mut self) {
        for player in &mut self.players {
            player.begin_step();
        }
    }

    /// `player`'s actions as the fixed step running, or the last one taken, reads them: pressed and
    /// released since the step before began, not this frame, as a frame may take no step or several;
    /// held, and their values, as they are now, but for a value the mouse's motion or wheel gives,
    /// summed since the step before began. By their places in [`ActionSet::actions`].
    ///
    /// # Errors
    ///
    /// As [`states`](Self::states).
    pub fn step_states(&mut self, player: u32) -> AbyssResult<&[ActionState]> {
        Ok(&self.player(player)?.stepped)
    }

    /// Fills `keyless` from `gated` where a text field keeps keys from the maps but the one that
    /// hears it - every key while it has the keyboard, and those held as it let go until they are -
    /// and says whether it does.
    fn keep_typed(&mut self, gated: &Devices) -> bool {
        let typing = self.typing.0;
        // Those held while the field had it, not one pressed as it let go.
        if self.was_typing && !typing {
            self.typed = self.previous.keys;
        }
        self.was_typing = typing;
        for (typed, held) in self.typed.iter_mut().zip(gated.keys) {
            *typed &= held;
        }
        if !typing && self.typed.iter().all(|&word| word == 0) {
            return false;
        }
        self.keyless.clone_from(gated);
        for (into, typed) in self.keyless.keys.iter_mut().zip(self.typed) {
            *into = if typing { 0 } else { *into & !typed };
        }
        true
    }

    /// What of `devices` the game has, into `gated`.
    fn gate_into(&mut self, devices: &Devices, gated: &mut Devices) {
        let open = self.gate.keyboard_mouse;
        if open && self.was_shut {
            self.held_back = (devices.keys, devices.mouse);
        }
        self.was_shut = !open;
        // A key held back is the game's again once it is let go of and pressed anew.
        for (back, held) in self.held_back.0.iter_mut().zip(devices.keys) {
            *back &= held;
        }
        self.held_back.1 &= devices.mouse;

        if open {
            for ((into, held), back) in
                gated.keys.iter_mut().zip(devices.keys).zip(self.held_back.0)
            {
                *into = held & !back;
            }
            gated.mouse = devices.mouse & !self.held_back.1;
            gated.motion = devices.motion;
            gated.scroll = devices.scroll;
            gated.cursor = devices.cursor;
        } else {
            gated.keys = [0; KEY_WORDS];
            gated.mouse = 0;
            gated.motion = Vec2::ZERO;
            gated.scroll = Vec2::ZERO;
            gated.cursor = None;
        }

        gated.pads.clear();
        if self.gate.pads {
            gated.pads.extend_from_slice(&devices.pads);
        }

        // What is played into the game is its own whatever has the real ones.
        let played = &self.played;
        for (into, held) in gated.keys.iter_mut().zip(played.keys_held) {
            *into |= held;
        }
        gated.mouse |= played.mouse_held;
        gated.motion += played.motion;
        gated.scroll += played.scroll;
    }

    /// Says what is played into the game this frame, which it reads with the devices it is given.
    pub fn set_played(&mut self, played: super::Played) {
        self.played = played;
    }

    /// Notes the device player zero used this frame, of what the game is given, against the frame
    /// before: a gamepad where one did something, else the keyboard and mouse where they did.
    fn notice(&mut self, devices: &Devices) {
        let previous = &self.previous;
        let keyboard_mouse = self.gate.keyboard_mouse
            && (devices.keys.iter().zip(previous.keys).any(|(now, was)| now & !was != 0)
                || devices.mouse & !previous.mouse != 0
                || devices.motion.length() > MOTION_POINT
                || devices.scroll != Vec2::ZERO);
        let none = PadReading::default();
        let pad = self.gate.pads.then(|| {
            devices.pads.iter().enumerate().find(|(at, pad)| {
                let before = previous.pads.get(*at).unwrap_or(&none);
                let pressed = pad
                    .buttons
                    .iter()
                    .zip(before.buttons)
                    .any(|(now, was)| *now >= LISTEN_POINT && was < LISTEN_POINT);
                let pushed = pad
                    .axes
                    .iter()
                    .zip(before.axes)
                    .any(|(now, was)| now.abs() >= LISTEN_POINT && was.abs() < LISTEN_POINT);
                pressed || pushed
            })
        });

        let was = self.device;
        let (kind, vendor) = match pad.flatten() {
            Some((_, pad)) => (device_kind::GAMEPAD, u32::from(pad.vendor)),
            None if keyboard_mouse => (device_kind::KEYBOARD_MOUSE, 0),
            None => (was.kind, was.vendor),
        };
        let changed = u32::from(kind != was.kind || vendor != was.vendor);
        self.device = DeviceState { kind, vendor, changed };
    }

    /// Listens to `devices` against the frame before, for an editor binding an action.
    fn hear(&mut self, devices: &Devices) {
        let listen = &mut self.listen;
        if !listen.on || listen.heard.is_some() {
            return;
        }
        if devices.mouse == 0 {
            listen.mouse_clear = true;
        }

        let previous = &self.previous;
        let key = Key::ALL
            .iter()
            .copied()
            .find(|&key| super::bit(&devices.keys, key) && !super::bit(&previous.keys, key));
        let went_down = devices.mouse & !previous.mouse & listen.mouse;
        let mouse = (listen.mouse_clear && went_down != 0).then(|| 1 << went_down.trailing_zeros());
        let none = PadReading::default();
        let mut button = None;
        let mut axis = None;
        for (at, pad) in devices.pads.iter().enumerate() {
            let before = previous.pads.get(at).unwrap_or(&none);
            button = button.or_else(|| {
                PadButton::ALL.iter().copied().find(|&button| {
                    pad.buttons[button as usize] >= LISTEN_POINT
                        && before.buttons[button as usize] < LISTEN_POINT
                })
            });
            axis = axis.or_else(|| {
                PadAxis::ALL.iter().copied().find_map(|axis| {
                    let (now, was) = (pad.axes[axis as usize], before.axes[axis as usize]);
                    (now.abs() >= LISTEN_POINT && was.abs() < LISTEN_POINT)
                        .then_some((axis, if now < 0.0 { -1 } else { 1 }))
                })
            });
        }

        listen.heard = key
            .map(Listened::Key)
            .or(mouse.map(Listened::Mouse))
            .or(button.map(Listened::Button))
            .or(axis.map(|(axis, sign)| Listened::Axis(axis, sign)));
    }

    /// `player`'s actions this frame, by their places in [`ActionSet::actions`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for a player past [`MAX_PLAYERS`].
    pub fn states(&mut self, player: u32) -> AbyssResult<&[ActionState]> {
        Ok(&self.player(player)?.states)
    }

    /// Whether `player` has `map` on.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for a player past [`MAX_PLAYERS`] or a map there is
    /// not.
    pub fn map_enabled(&mut self, player: u32, map: u32) -> AbyssResult<bool> {
        let maps = self.set.maps.len();
        let player = self.player(player)?;
        player.enabled.get(map as usize).copied().ok_or_else(|| no_map(map, maps))
    }

    /// Switches `map` on or off for `player` from the next frame; switched off, its actions read
    /// zero, and one held comes up. Switched on, a button of it held then is neither held nor
    /// pressed until it is let go: the key that opened a menu is no press of the menu's, and the
    /// one that closed it none of the game's. Its axes and sticks read as they are at once.
    ///
    /// # Errors
    ///
    /// As [`map_enabled`](Self::map_enabled).
    pub fn set_map_enabled(&mut self, player: u32, map: u32, enabled: bool) -> AbyssResult<()> {
        let maps = self.set.maps.len();
        let buttons: Vec<usize> = self
            .set
            .maps
            .get(map as usize)
            .map(|found| {
                found.actions.clone().filter(|&at| self.set.actions[at].kind == ActionType::Button)
            })
            .into_iter()
            .flatten()
            .collect();
        self.player(player)?;
        let at = player as usize;

        // Held now, as the devices were last read, which only the first player reads: a key pressed
        // after that, in the frame the map comes on, is a press.
        let nothing = Devices::default();
        let devices = if at == 0 { &self.gated } else { &nothing };
        let held: Vec<(usize, bool)> = buttons
            .into_iter()
            .map(|index| {
                let (value, _) = strongest(
                    &self.set.actions[index],
                    &self.players[at],
                    devices,
                    &Claims::default(),
                );
                (index, value.x >= PRESS_POINT)
            })
            .collect();

        let player = &mut self.players[at];
        let slot = player.enabled.get_mut(map as usize).ok_or_else(|| no_map(map, maps))?;
        let switched_on = enabled && !*slot;
        *slot = enabled;
        if switched_on {
            for (index, held) in held {
                player.waiting[index] = held;
            }
        }
        Ok(())
    }

    /// `player`'s state, made as the set says where it is a player not asked about before.
    fn player(&mut self, player: u32) -> AbyssResult<&mut PlayerState> {
        if player >= MAX_PLAYERS {
            return Err(AbyssError::InvalidInputActions(format!(
                "there is no player {player}: a game has up to {MAX_PLAYERS}, from zero"
            )));
        }
        while self.players.len() <= player as usize {
            self.players.push(PlayerState::new(&self.set));
        }
        Ok(&mut self.players[player as usize])
    }
}

fn no_map(map: u32, maps: usize) -> AbyssError {
    AbyssError::InvalidInputActions(format!("there is no map {map}: there are {maps}"))
}

/// Where the engine works out the frame's actions, after Bevy has read the devices.
#[derive(SystemSet, Debug, Clone, PartialEq, Eq, Hash)]
pub struct InputActionSystems;

/// Installs Bevy's input, where the world has not had it, and the actions read from it, into every
/// world: a world with no window has no devices, and has actions all the same for a test to drive.
pub(crate) fn install(app: &mut App) {
    if !app.is_plugin_added::<bevy_input::InputPlugin>() {
        app.add_plugins(bevy_input::InputPlugin);
    }
    app.init_resource::<InputActions>();
    app.add_systems(PreUpdate, evaluate.in_set(InputActionSystems).after(InputSystems));
    app.add_systems(bevy_app::Last, put_cursor);
}

/// Shows or hides the game's cursor on the primary window as it changes, where the engine puts it
/// rather than an editor, as Bevy's `CursorOptions` say it (bevy_window 0.20.1,
/// `src/window.rs:753-770`). Held, it is held by `crate::window::hold_cursors`, which holds it only
/// while the window has focus.
///
/// A window brings its `CursorOptions` with it (bevy_window 0.20.1, `src/window.rs:163`).
///
/// They are written only where they differ: `bevy_winit` hands every change of them to the
/// platform, grab and all (bevy_winit 0.20.1, `src/system.rs:597-647`), and on a phone, where
/// winit holds no cursor, letting go of it is an error in the log on every start.
fn put_cursor(
    mut actions: ResMut<InputActions>,
    mut windows: Query<&mut bevy_window::CursorOptions, With<bevy_window::PrimaryWindow>>,
) {
    let wanted = actions.cursor;
    if !actions.gate.cursor || actions.cursor_put == Some(wanted) {
        return;
    }
    let Ok(mut options) = windows.single_mut() else {
        return;
    };

    if options.visible == wanted.hidden {
        options.visible = !wanted.hidden;
    }
    actions.cursor_put = Some(wanted);
}

/// Reads the devices and moves every player's actions on by a frame.
#[allow(clippy::too_many_arguments, reason = "one parameter for each thing a frame reads")]
fn evaluate(
    mut actions: ResMut<InputActions>,
    keys: Option<Res<ButtonInput<KeyCode>>>,
    mouse: Option<Res<ButtonInput<MouseButton>>>,
    motion: Option<Res<AccumulatedMouseMotion>>,
    wheel: Option<Res<Messages<MouseWheel>>>,
    per_line: Option<Res<MouseScrollPixelsPerLine>>,
    touches: Option<Res<bevy_input::touch::Touches>>,
    windows: Query<(Entity, &bevy_window::Window, Has<bevy_window::PrimaryWindow>)>,
    pads: Query<&Gamepad>,
    time: Option<Res<bevy_time::Time>>,
    played: Option<Res<super::PlayedInput>>,
    mut devices: Local<Devices>,
    mut tapped: Local<Option<Vec2>>,
    mut turns: Local<MessageCursor<MouseWheel>>,
) {
    // Each turn of the wheel is counted in its own unit, as Bevy's `AccumulatedMouseScroll` does
    // not: it sums a frame's turns and keeps the last one's unit (bevy_input 0.20.1,
    // `src/mouse.rs:343`). Read with no players too, so none is handed the turns of frames before.
    let per_line = per_line.map_or_else(MouseScrollPixelsPerLine::default, |per_line| *per_line);
    let mut scroll = Vec2::ZERO;
    if let Some(wheel) = wheel {
        for turn in turns.read(&wheel) {
            let scale =
                windows.get(turn.window).map_or(1.0, |(_, window, _)| window.scale_factor());
            scroll += lines(turn, scale, per_line);
        }
    }
    if actions.players.is_empty() {
        return;
    }

    devices.keys = [0; KEY_WORDS];
    if let Some(keys) = keys {
        for code in keys.get_pressed() {
            if let Some(key) = Key::from_bevy(*code) {
                super::set(&mut devices.keys, key);
            }
        }
    }
    devices.mouse = mouse.map_or(0, |mouse| super::mouse_bits(mouse.get_pressed()));
    devices.motion = motion.map_or(Vec2::ZERO, |motion| motion.delta);
    devices.scroll = scroll;
    // Measured in the game's picture, in the window it is in, where an editor says where that is.
    let picture = actions.gate().picture;
    let shown = picture.and_then(|picture| picture.window);
    let window = windows
        .iter()
        .find(|(entity, _, primary)| shown.map_or(*primary, |shown| *entity == shown));
    let mut cursor = window.and_then(|(_, window, _)| window.cursor_position());
    // A finger on the screen, a phone's or a touch screen's, is the mouse where it touches: the
    // first of them held down moves the cursor and holds its left button, so the interface is
    // tapped and dragged as it is clicked; and the frame it lifts, the cursor is still where it
    // lifted, so what it held is let go of there. A tap quick enough to touch and lift within one
    // frame is held for that frame and let go of where it was the next, before any finger after it
    // is held, so it presses what it tapped too.
    if let Some(touches) = touches {
        let first = |touch: &&bevy_input::touch::Touch| touch.id();
        if let Some(at) = tapped.take() {
            cursor = Some(at);
        } else if let Some(finger) = touches.iter().min_by_key(first) {
            cursor = Some(finger.position());
            devices.mouse |= mouse_button::LEFT;
        } else if let Some(tap) = touches
            .iter_just_pressed()
            .filter(|touch| touches.just_released(touch.id()))
            .min_by_key(first)
        {
            cursor = Some(tap.position());
            devices.mouse |= mouse_button::LEFT;
            *tapped = Some(tap.position());
        } else if let Some(lifted) = touches.iter_just_released().min_by_key(first) {
            cursor = Some(lifted.position());
        }
    }
    devices.cursor = match picture {
        Some(picture) => cursor.and_then(|cursor| picture.place(cursor)),
        None => cursor,
    };

    devices.pads.clear();
    for pad in &pads {
        let mut reading = PadReading::default();
        for button in PadButton::ALL {
            let bevy = button.to_bevy();
            reading.buttons[button as usize] =
                pad.get(bevy).unwrap_or(if pad.pressed(bevy) { 1.0 } else { 0.0 });
        }
        for axis in PadAxis::ALL {
            reading.axes[axis as usize] = pad.get(axis.to_bevy()).unwrap_or(0.0);
        }
        reading.vendor = pad.vendor_id().unwrap_or(0);
        devices.pads.push(reading);
    }

    let delta = time.map_or(0.0, |time| time.delta_secs());
    actions.set_played(played.map_or_else(super::Played::default, |played| *played.frame()));
    actions.advance(&devices, delta);
}

/// How many lines a turn of the wheel scrolled, on a window of `scale` physical pixels to a logical
/// one.
///
/// A trackpad, and a wheel in a browser, report pixels, and winit hands them on as physical ones
/// (winit 0.30.13: `src/platform_impl/web/web_sys/event.rs:156`, `src/platform_impl/macos/view.rs:671`,
/// `src/platform_impl/linux/wayland/seat/pointer/mod.rs:206`): they are made logical first, so a
/// turn goes as far on a dense screen as on any other. Then they are counted by Bevy's own ratio,
/// the one its scroll areas turn lines back into pixels by (bevy_ui_widgets 0.20.1,
/// `src/scrollarea.rs:38`), so a list in the game's interface scrolls by the trackpad's pixels.
pub(super) fn lines(turn: &MouseWheel, scale: f32, per_line: MouseScrollPixelsPerLine) -> Vec2 {
    let delta = Vec2::new(turn.x, turn.y);
    // Exhaustive on purpose: a unit Bevy adds stops this compiling rather than arriving as lines.
    match turn.unit {
        MouseScrollUnit::Line => delta,
        MouseScrollUnit::Pixel => delta / scale / per_line,
    }
}

/// Writes a key going down or up into `world`, as a keyboard would: Bevy reads it on the next
/// frame, and an action on it moves then.
pub fn inject_key(world: &mut World, key: Key, down: bool) {
    let window = primary_window(world);
    world.write_message(bevy_input::keyboard::KeyboardInput {
        key_code: key.to_bevy(),
        logical_key: bevy_input::keyboard::Key::Unidentified(
            bevy_input::keyboard::NativeKey::Unidentified,
        ),
        state: state(down),
        text: None,
        repeat: false,
        window,
    });
}

/// Writes a mouse button, one of [`mouse_button`]'s bits, going down or up into `world`.
///
/// # Errors
///
/// [`AbyssError::InvalidInputActions`] for a number that is not one button's bit.
pub fn inject_mouse_button(world: &mut World, button: u32, down: bool) -> AbyssResult<()> {
    let button = match button {
        mouse_button::LEFT => MouseButton::Left,
        mouse_button::RIGHT => MouseButton::Right,
        mouse_button::MIDDLE => MouseButton::Middle,
        mouse_button::BACK => MouseButton::Back,
        mouse_button::FORWARD => MouseButton::Forward,
        other => {
            return Err(AbyssError::InvalidInputActions(format!("{other} is no mouse button")));
        }
    };
    let window = primary_window(world);
    world.write_message(bevy_input::mouse::MouseButtonInput { button, state: state(down), window });
    Ok(())
}

/// Writes the mouse moving by `delta` into `world`, down positive as the screen's pixels are.
pub fn inject_mouse_motion(world: &mut World, delta: Vec2) {
    world.write_message(bevy_input::mouse::MouseMotion { delta });
}

/// Writes a finger, `finger` its number while it is down, touching the screen at `position`,
/// moving there, or lifting there, into `world`, as a phone's screen would.
pub fn inject_touch(
    world: &mut World,
    finger: u64,
    phase: bevy_input::touch::TouchPhase,
    position: Vec2,
) {
    let window = primary_window(world);
    world.write_message(bevy_input::touch::TouchInput {
        phase,
        position,
        window,
        force: None,
        id: finger,
    });
}

/// Writes the mouse's wheel turning by `delta` lines into `world`.
pub fn inject_scroll(world: &mut World, delta: Vec2) {
    let window = primary_window(world);
    world.write_message(bevy_input::mouse::MouseWheel {
        unit: bevy_input::mouse::MouseScrollUnit::Line,
        x: delta.x,
        y: delta.y,
        window,
        phase: bevy_input::touch::TouchPhase::Moved,
    });
}

/// Connects a gamepad that is not there, as one plugged in would be: it is a pad from the next
/// frame, and its buttons and sticks are written with [`inject_pad_button`] and
/// [`inject_pad_axis`]. `vendor` is its maker's number, as USB numbers them, or none. Returns the
/// entity it is.
pub fn inject_pad(world: &mut World, vendor: Option<u16>) -> Entity {
    let pad = world.spawn_empty().id();
    world.write_message(bevy_input::gamepad::GamepadConnectionEvent::new(
        pad,
        bevy_input::gamepad::GamepadConnection::Connected {
            name: "Injected gamepad".to_owned(),
            vendor_id: vendor,
            product_id: None,
        },
    ));
    pad
}

/// Disconnects `pad`, as one unplugged would be.
pub fn inject_pad_gone(world: &mut World, pad: Entity) {
    world.write_message(bevy_input::gamepad::GamepadConnectionEvent::new(
        pad,
        bevy_input::gamepad::GamepadConnection::Disconnected,
    ));
}

/// Writes `pad`'s `button` at `value`, zero to one.
pub fn inject_pad_button(world: &mut World, pad: Entity, button: PadButton, value: f32) {
    world.write_message(bevy_input::gamepad::RawGamepadEvent::Button(
        bevy_input::gamepad::RawGamepadButtonChangedEvent::new(pad, button.to_bevy(), value),
    ));
}

/// Writes `pad`'s `axis` at `value`, negative one to one.
pub fn inject_pad_axis(world: &mut World, pad: Entity, axis: PadAxis, value: f32) {
    world.write_message(bevy_input::gamepad::RawGamepadEvent::Axis(
        bevy_input::gamepad::RawGamepadAxisChangedEvent::new(pad, axis.to_bevy(), value),
    ));
}

fn state(down: bool) -> bevy_input::ButtonState {
    if down { bevy_input::ButtonState::Pressed } else { bevy_input::ButtonState::Released }
}

/// The window a device's message is for: the primary one, or a placeholder in a world with none.
fn primary_window(world: &mut World) -> Entity {
    world
        .query_filtered::<Entity, With<bevy_window::PrimaryWindow>>()
        .single(world)
        .unwrap_or(Entity::PLACEHOLDER)
}
