//! Keyboard and mouse state, as one flat snapshot a frame reads once.
//!
//! # Why a snapshot rather than an API
//!
//! Bevy holds input as `ButtonInput<KeyCode>` — a pair of `HashSet`s — plus a handful of
//! resources and the primary window. None of that can cross a C ABI, and asking across the
//! boundary per question would put an FFI call on `if (input.IsDown(Key.W))`, which is the
//! per-item cost this engine exists to avoid.
//!
//! So the engine flattens all of it into [`InputState`]: a `#[repr(C)]` struct of bitsets and
//! floats, filled once and read by C# as ordinary fields. A frame pays **one** crossing for
//! every question it will ask, which is the same shape as everything else here — cross once,
//! then work in your own language.
//!
//! # Why the engine declares its own key enum
//!
//! `KeyCode` is Bevy's, `#[non_exhaustive]`, and its discriminants are not a contract anybody has
//! promised to keep. A bitset indexed by them would be an ABI that a Bevy upgrade could silently
//! renumber, and the failure would be every key in a game meaning a different key.
//!
//! [`Key`] is the engine's own, with explicit discriminants that are part of its ABI. Mapping one
//! to the other is a match this repository owns and a Bevy upgrade re-checks, which is the same
//! arrangement every other upstream invariant here has.
//!
//! # Text is a stream, and it is next door
//!
//! Typing is not a state snapshot. It has an order, it repeats, and a dead key or an input method
//! can produce a character with no key press at all — so "which keys are down" loses exactly the
//! part a text field needs. [`TextStream`] is the other mechanism: the characters that were typed,
//! in the order they were typed, read once and advanced past.
//!
//! The two are read together and answer different questions. A shortcut asks the snapshot whether
//! Control and S are down; a name field asks the stream what was typed. Neither can answer the
//! other's question, which is why there are two of them rather than one bigger struct.
//!
//! # So is a file dragged in from the desktop
//!
//! [`FileDropStream`] is the third: files dragged over a window and let go of there, in order,
//! each once. An editor copies them into its project.
//!
//! # Actions are next door too
//!
//! What a game reads is mostly not a key but an action — Jump, Move — bound to keys, buttons and
//! gamepads alike: see [`actions`]. Gamepads are read there and only there.
//!
//! # What it does not carry
//!
//! **Gamepads and touch.** Gamepads are read as actions; `bevy_input` has touch and nothing has
//! asked for it yet.

use bevy_ecs::world::World;

pub mod actions;

/// A key, as AbyssEngine names it.
///
/// # The discriminants are the ABI
///
/// They are dense from zero because they index a bitset, and they are written out rather than
/// derived because C# has the same list. **Appending is the only safe change**: renumbering an
/// existing key would make an old build and a new one disagree about what a player pressed.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord)]
#[allow(missing_docs, reason = "a hundred key names document themselves")]
pub enum Key {
    A = 0,
    B,
    C,
    D,
    E,
    F,
    G,
    H,
    I,
    J,
    K,
    L,
    M,
    N,
    O,
    P,
    Q,
    R,
    S,
    T,
    U,
    V,
    W,
    X,
    Y,
    Z,

    Digit0 = 26,
    Digit1,
    Digit2,
    Digit3,
    Digit4,
    Digit5,
    Digit6,
    Digit7,
    Digit8,
    Digit9,

    F1 = 36,
    F2,
    F3,
    F4,
    F5,
    F6,
    F7,
    F8,
    F9,
    F10,
    F11,
    F12,

    ArrowLeft = 48,
    ArrowRight,
    ArrowUp,
    ArrowDown,

    ShiftLeft = 52,
    ShiftRight,
    ControlLeft,
    ControlRight,
    AltLeft,
    AltRight,
    SuperLeft,
    SuperRight,

    Space = 60,
    Enter,
    Escape,
    Tab,
    Backspace,
    Delete,
    Insert,
    Home,
    End,
    PageUp,
    PageDown,

    Minus = 71,
    Equal,
    BracketLeft,
    BracketRight,
    Backslash,
    Semicolon,
    Quote,
    Comma,
    Period,
    Slash,
    Backquote,

    Numpad0 = 82,
    Numpad1,
    Numpad2,
    Numpad3,
    Numpad4,
    Numpad5,
    Numpad6,
    Numpad7,
    Numpad8,
    Numpad9,

    NumpadAdd = 92,
    NumpadSubtract,
    NumpadMultiply,
    NumpadDivide,
    NumpadDecimal,
    NumpadEnter,

    CapsLock = 98,
    NumLock,
    ScrollLock,
    PrintScreen,
    Pause,
}

/// How many keys [`Key`] names, and therefore how much of the bitset is used.
pub const KEY_COUNT: usize = Key::Pause as usize + 1;

impl Key {
    /// Every key, in the order of its number: `Key::ALL[n] as usize == n`.
    pub const ALL: [Key; KEY_COUNT] = [
        Key::A,
        Key::B,
        Key::C,
        Key::D,
        Key::E,
        Key::F,
        Key::G,
        Key::H,
        Key::I,
        Key::J,
        Key::K,
        Key::L,
        Key::M,
        Key::N,
        Key::O,
        Key::P,
        Key::Q,
        Key::R,
        Key::S,
        Key::T,
        Key::U,
        Key::V,
        Key::W,
        Key::X,
        Key::Y,
        Key::Z,
        Key::Digit0,
        Key::Digit1,
        Key::Digit2,
        Key::Digit3,
        Key::Digit4,
        Key::Digit5,
        Key::Digit6,
        Key::Digit7,
        Key::Digit8,
        Key::Digit9,
        Key::F1,
        Key::F2,
        Key::F3,
        Key::F4,
        Key::F5,
        Key::F6,
        Key::F7,
        Key::F8,
        Key::F9,
        Key::F10,
        Key::F11,
        Key::F12,
        Key::ArrowLeft,
        Key::ArrowRight,
        Key::ArrowUp,
        Key::ArrowDown,
        Key::ShiftLeft,
        Key::ShiftRight,
        Key::ControlLeft,
        Key::ControlRight,
        Key::AltLeft,
        Key::AltRight,
        Key::SuperLeft,
        Key::SuperRight,
        Key::Space,
        Key::Enter,
        Key::Escape,
        Key::Tab,
        Key::Backspace,
        Key::Delete,
        Key::Insert,
        Key::Home,
        Key::End,
        Key::PageUp,
        Key::PageDown,
        Key::Minus,
        Key::Equal,
        Key::BracketLeft,
        Key::BracketRight,
        Key::Backslash,
        Key::Semicolon,
        Key::Quote,
        Key::Comma,
        Key::Period,
        Key::Slash,
        Key::Backquote,
        Key::Numpad0,
        Key::Numpad1,
        Key::Numpad2,
        Key::Numpad3,
        Key::Numpad4,
        Key::Numpad5,
        Key::Numpad6,
        Key::Numpad7,
        Key::Numpad8,
        Key::Numpad9,
        Key::NumpadAdd,
        Key::NumpadSubtract,
        Key::NumpadMultiply,
        Key::NumpadDivide,
        Key::NumpadDecimal,
        Key::NumpadEnter,
        Key::CapsLock,
        Key::NumLock,
        Key::ScrollLock,
        Key::PrintScreen,
        Key::Pause,
    ];

    /// The key `name` names as this enum writes it — `Space`, `W`, `ArrowUp` — or `None`.
    pub fn named(name: &str) -> Option<Self> {
        Self::ALL.iter().copied().find(|key| format!("{key:?}") == name)
    }
}

/// Words of 64 bits in each key bitset.
///
/// Sized with room to append: [`KEY_COUNT`] is a little over a hundred and this holds 128. A key
/// added past that is an ABI change on both sides rather than a recompile, which is the point of
/// having the headroom.
pub const KEY_WORDS: usize = 2;

// Both of these are knowable at compile time, so they are checked there rather than by a test: a
// key appended past the end of the bitset should fail the build, not a test run somebody might
// not have got to yet.
const _: () = assert!(KEY_COUNT <= KEY_WORDS * 64, "a key would index past the bitset");
const _: () = assert!(
    KEY_WORDS * 64 - KEY_COUNT >= 16,
    "no room left to append a key without widening the bitset, which is an ABI change",
);

impl Key {
    /// The engine's key a Bevy `KeyCode` corresponds to, or `None` for one the engine does not
    /// name.
    ///
    /// # Why unnamed keys are dropped rather than assigned
    ///
    /// `KeyCode` has around 190 variants, most of them media keys, international layout keys and
    /// F13 upwards. Naming all of them would be a larger ABI to keep stable for the sake of keys
    /// no caller has asked for. A key that is not named is simply not reported — which is the
    /// same outcome as a keyboard that does not have it.
    pub fn from_bevy(code: bevy_input::keyboard::KeyCode) -> Option<Self> {
        use bevy_input::keyboard::KeyCode as B;

        Some(match code {
            B::KeyA => Self::A,
            B::KeyB => Self::B,
            B::KeyC => Self::C,
            B::KeyD => Self::D,
            B::KeyE => Self::E,
            B::KeyF => Self::F,
            B::KeyG => Self::G,
            B::KeyH => Self::H,
            B::KeyI => Self::I,
            B::KeyJ => Self::J,
            B::KeyK => Self::K,
            B::KeyL => Self::L,
            B::KeyM => Self::M,
            B::KeyN => Self::N,
            B::KeyO => Self::O,
            B::KeyP => Self::P,
            B::KeyQ => Self::Q,
            B::KeyR => Self::R,
            B::KeyS => Self::S,
            B::KeyT => Self::T,
            B::KeyU => Self::U,
            B::KeyV => Self::V,
            B::KeyW => Self::W,
            B::KeyX => Self::X,
            B::KeyY => Self::Y,
            B::KeyZ => Self::Z,

            B::Digit0 => Self::Digit0,
            B::Digit1 => Self::Digit1,
            B::Digit2 => Self::Digit2,
            B::Digit3 => Self::Digit3,
            B::Digit4 => Self::Digit4,
            B::Digit5 => Self::Digit5,
            B::Digit6 => Self::Digit6,
            B::Digit7 => Self::Digit7,
            B::Digit8 => Self::Digit8,
            B::Digit9 => Self::Digit9,

            B::F1 => Self::F1,
            B::F2 => Self::F2,
            B::F3 => Self::F3,
            B::F4 => Self::F4,
            B::F5 => Self::F5,
            B::F6 => Self::F6,
            B::F7 => Self::F7,
            B::F8 => Self::F8,
            B::F9 => Self::F9,
            B::F10 => Self::F10,
            B::F11 => Self::F11,
            B::F12 => Self::F12,

            B::ArrowLeft => Self::ArrowLeft,
            B::ArrowRight => Self::ArrowRight,
            B::ArrowUp => Self::ArrowUp,
            B::ArrowDown => Self::ArrowDown,

            B::ShiftLeft => Self::ShiftLeft,
            B::ShiftRight => Self::ShiftRight,
            B::ControlLeft => Self::ControlLeft,
            B::ControlRight => Self::ControlRight,
            B::AltLeft => Self::AltLeft,
            B::AltRight => Self::AltRight,
            B::SuperLeft => Self::SuperLeft,
            B::SuperRight => Self::SuperRight,

            B::Space => Self::Space,
            B::Enter => Self::Enter,
            B::Escape => Self::Escape,
            B::Tab => Self::Tab,
            B::Backspace => Self::Backspace,
            B::Delete => Self::Delete,
            B::Insert => Self::Insert,
            B::Home => Self::Home,
            B::End => Self::End,
            B::PageUp => Self::PageUp,
            B::PageDown => Self::PageDown,

            B::Minus => Self::Minus,
            B::Equal => Self::Equal,
            B::BracketLeft => Self::BracketLeft,
            B::BracketRight => Self::BracketRight,
            B::Backslash => Self::Backslash,
            B::Semicolon => Self::Semicolon,
            B::Quote => Self::Quote,
            B::Comma => Self::Comma,
            B::Period => Self::Period,
            B::Slash => Self::Slash,
            B::Backquote => Self::Backquote,

            B::Numpad0 => Self::Numpad0,
            B::Numpad1 => Self::Numpad1,
            B::Numpad2 => Self::Numpad2,
            B::Numpad3 => Self::Numpad3,
            B::Numpad4 => Self::Numpad4,
            B::Numpad5 => Self::Numpad5,
            B::Numpad6 => Self::Numpad6,
            B::Numpad7 => Self::Numpad7,
            B::Numpad8 => Self::Numpad8,
            B::Numpad9 => Self::Numpad9,

            B::NumpadAdd => Self::NumpadAdd,
            B::NumpadSubtract => Self::NumpadSubtract,
            B::NumpadMultiply => Self::NumpadMultiply,
            B::NumpadDivide => Self::NumpadDivide,
            B::NumpadDecimal => Self::NumpadDecimal,
            B::NumpadEnter => Self::NumpadEnter,

            B::CapsLock => Self::CapsLock,
            B::NumLock => Self::NumLock,
            B::ScrollLock => Self::ScrollLock,
            B::PrintScreen => Self::PrintScreen,
            B::Pause => Self::Pause,

            _ => return None,
        })
    }

    /// The Bevy `KeyCode` this key is: the other way from [`from_bevy`](Self::from_bevy), which is
    /// what a key written into the world as though it was pressed is written as.
    pub fn to_bevy(self) -> bevy_input::keyboard::KeyCode {
        use bevy_input::keyboard::KeyCode as B;

        match self {
            Self::A => B::KeyA,
            Self::B => B::KeyB,
            Self::C => B::KeyC,
            Self::D => B::KeyD,
            Self::E => B::KeyE,
            Self::F => B::KeyF,
            Self::G => B::KeyG,
            Self::H => B::KeyH,
            Self::I => B::KeyI,
            Self::J => B::KeyJ,
            Self::K => B::KeyK,
            Self::L => B::KeyL,
            Self::M => B::KeyM,
            Self::N => B::KeyN,
            Self::O => B::KeyO,
            Self::P => B::KeyP,
            Self::Q => B::KeyQ,
            Self::R => B::KeyR,
            Self::S => B::KeyS,
            Self::T => B::KeyT,
            Self::U => B::KeyU,
            Self::V => B::KeyV,
            Self::W => B::KeyW,
            Self::X => B::KeyX,
            Self::Y => B::KeyY,
            Self::Z => B::KeyZ,

            Self::Digit0 => B::Digit0,
            Self::Digit1 => B::Digit1,
            Self::Digit2 => B::Digit2,
            Self::Digit3 => B::Digit3,
            Self::Digit4 => B::Digit4,
            Self::Digit5 => B::Digit5,
            Self::Digit6 => B::Digit6,
            Self::Digit7 => B::Digit7,
            Self::Digit8 => B::Digit8,
            Self::Digit9 => B::Digit9,

            Self::F1 => B::F1,
            Self::F2 => B::F2,
            Self::F3 => B::F3,
            Self::F4 => B::F4,
            Self::F5 => B::F5,
            Self::F6 => B::F6,
            Self::F7 => B::F7,
            Self::F8 => B::F8,
            Self::F9 => B::F9,
            Self::F10 => B::F10,
            Self::F11 => B::F11,
            Self::F12 => B::F12,

            Self::ArrowLeft => B::ArrowLeft,
            Self::ArrowRight => B::ArrowRight,
            Self::ArrowUp => B::ArrowUp,
            Self::ArrowDown => B::ArrowDown,

            Self::ShiftLeft => B::ShiftLeft,
            Self::ShiftRight => B::ShiftRight,
            Self::ControlLeft => B::ControlLeft,
            Self::ControlRight => B::ControlRight,
            Self::AltLeft => B::AltLeft,
            Self::AltRight => B::AltRight,
            Self::SuperLeft => B::SuperLeft,
            Self::SuperRight => B::SuperRight,

            Self::Space => B::Space,
            Self::Enter => B::Enter,
            Self::Escape => B::Escape,
            Self::Tab => B::Tab,
            Self::Backspace => B::Backspace,
            Self::Delete => B::Delete,
            Self::Insert => B::Insert,
            Self::Home => B::Home,
            Self::End => B::End,
            Self::PageUp => B::PageUp,
            Self::PageDown => B::PageDown,

            Self::Minus => B::Minus,
            Self::Equal => B::Equal,
            Self::BracketLeft => B::BracketLeft,
            Self::BracketRight => B::BracketRight,
            Self::Backslash => B::Backslash,
            Self::Semicolon => B::Semicolon,
            Self::Quote => B::Quote,
            Self::Comma => B::Comma,
            Self::Period => B::Period,
            Self::Slash => B::Slash,
            Self::Backquote => B::Backquote,

            Self::Numpad0 => B::Numpad0,
            Self::Numpad1 => B::Numpad1,
            Self::Numpad2 => B::Numpad2,
            Self::Numpad3 => B::Numpad3,
            Self::Numpad4 => B::Numpad4,
            Self::Numpad5 => B::Numpad5,
            Self::Numpad6 => B::Numpad6,
            Self::Numpad7 => B::Numpad7,
            Self::Numpad8 => B::Numpad8,
            Self::Numpad9 => B::Numpad9,

            Self::NumpadAdd => B::NumpadAdd,
            Self::NumpadSubtract => B::NumpadSubtract,
            Self::NumpadMultiply => B::NumpadMultiply,
            Self::NumpadDivide => B::NumpadDivide,
            Self::NumpadDecimal => B::NumpadDecimal,
            Self::NumpadEnter => B::NumpadEnter,

            Self::CapsLock => B::CapsLock,
            Self::NumLock => B::NumLock,
            Self::ScrollLock => B::ScrollLock,
            Self::PrintScreen => B::PrintScreen,
            Self::Pause => B::Pause,
        }
    }
}

/// Mouse button bits, as they appear in [`InputState`]'s mouse fields.
pub mod mouse_button {
    /// The left button.
    pub const LEFT: u32 = 1 << 0;
    /// The right button.
    pub const RIGHT: u32 = 1 << 1;
    /// The middle button, usually the wheel.
    pub const MIDDLE: u32 = 1 << 2;
    /// The back button, where a mouse has one.
    pub const BACK: u32 = 1 << 3;
    /// The forward button, where a mouse has one.
    pub const FORWARD: u32 = 1 << 4;
}

/// Bits in [`InputState::flags`].
pub mod flags {
    /// The cursor is inside the window, so the cursor position means something.
    pub const CURSOR_IN_WINDOW: u32 = 1 << 0;
    /// A window exists at all. Without one there is no input and every field is zero.
    pub const WINDOWED: u32 = 1 << 1;
}

/// Everything the engine knows about the keyboard and mouse this frame.
///
/// `#[repr(C)]`, so C# mirrors it and reads its fields directly. The three key bitsets are indexed
/// by [`Key`]'s discriminant: word `k / 64`, bit `k % 64`.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq)]
pub struct InputState {
    /// Keys currently down.
    pub keys_held: [u64; KEY_WORDS],
    /// Keys that went down this frame.
    pub keys_pressed: [u64; KEY_WORDS],
    /// Keys that came up this frame.
    pub keys_released: [u64; KEY_WORDS],
    /// Mouse buttons currently down; see [`mouse_button`].
    pub mouse_held: u32,
    /// Mouse buttons that went down this frame.
    pub mouse_pressed: u32,
    /// Mouse buttons that came up this frame.
    pub mouse_released: u32,
    /// See [`flags`].
    pub flags: u32,
    /// Cursor x in logical pixels from the window's top left, when it is inside one.
    pub cursor_x: f32,
    /// Cursor y in logical pixels from the window's top left.
    pub cursor_y: f32,
    /// How far the mouse moved this frame, which is not the same as the cursor's change in
    /// position: it keeps accumulating when the cursor is locked or off the edge of the screen.
    pub motion_x: f32,
    /// Vertical mouse movement this frame.
    pub motion_y: f32,
    /// Horizontal scroll this frame.
    pub scroll_x: f32,
    /// Vertical scroll this frame.
    pub scroll_y: f32,
    /// 0 when the scroll deltas are in lines, 1 when they are in pixels.
    ///
    /// Not a detail to ignore: a mouse wheel reports lines and a trackpad reports pixels, so a
    /// game that treats them alike scrolls either imperceptibly or absurdly fast depending on the
    /// hardware.
    pub scroll_unit: u32,
}

impl InputState {
    /// Whether a key is currently down.
    pub fn held(&self, key: Key) -> bool {
        bit(&self.keys_held, key)
    }

    /// Whether a key went down this frame.
    pub fn pressed(&self, key: Key) -> bool {
        bit(&self.keys_pressed, key)
    }

    /// Whether a key came up this frame.
    pub fn released(&self, key: Key) -> bool {
        bit(&self.keys_released, key)
    }
}

fn bit(words: &[u64; KEY_WORDS], key: Key) -> bool {
    let index = key as usize;
    words[index / 64] & (1 << (index % 64)) != 0
}

fn set(words: &mut [u64; KEY_WORDS], key: Key) {
    let index = key as usize;
    words[index / 64] |= 1 << (index % 64);
}

/// Reads the current input state out of the world.
///
/// Everything is zero on a world with no window, which is the truth rather than an error: a
/// headless world has a keyboard in the sense that the operating system does, and no way to know
/// anything about it.
pub fn capture(world: &mut World) -> InputState {
    use bevy_input::ButtonInput;
    use bevy_input::keyboard::KeyCode;
    use bevy_input::mouse::{AccumulatedMouseMotion, AccumulatedMouseScroll, MouseScrollUnit};

    let mut state = InputState::default();

    let Some(keys) = world.get_resource::<ButtonInput<KeyCode>>() else {
        return state;
    };

    // Iterating what is pressed rather than asking about every key: a keyboard has a handful of
    // keys down at once, and `get_pressed` is the set Bevy already maintains.
    for code in keys.get_pressed() {
        if let Some(key) = Key::from_bevy(*code) {
            set(&mut state.keys_held, key);
        }
    }
    for code in keys.get_just_pressed() {
        if let Some(key) = Key::from_bevy(*code) {
            set(&mut state.keys_pressed, key);
        }
    }
    for code in keys.get_just_released() {
        if let Some(key) = Key::from_bevy(*code) {
            set(&mut state.keys_released, key);
        }
    }

    if let Some(buttons) = world.get_resource::<ButtonInput<bevy_input::mouse::MouseButton>>() {
        state.mouse_held = mouse_bits(buttons.get_pressed());
        state.mouse_pressed = mouse_bits(buttons.get_just_pressed());
        state.mouse_released = mouse_bits(buttons.get_just_released());
    }

    if let Some(motion) = world.get_resource::<AccumulatedMouseMotion>() {
        state.motion_x = motion.delta.x;
        state.motion_y = motion.delta.y;
    }

    if let Some(scroll) = world.get_resource::<AccumulatedMouseScroll>() {
        state.scroll_x = scroll.delta.x;
        state.scroll_y = scroll.delta.y;
        // Exhaustive on purpose rather than with a catch-all: if Bevy adds a third unit, this
        // stops compiling and somebody decides what it means, instead of it quietly arriving as
        // "lines" and scrolling wrongly on whatever hardware produces it.
        state.scroll_unit = match scroll.unit {
            MouseScrollUnit::Line => 0,
            MouseScrollUnit::Pixel => 1,
        };
    }

    let mut windows = world
        .query_filtered::<&bevy_window::Window, bevy_ecs::prelude::With<bevy_window::PrimaryWindow>>(
        );

    if let Ok(window) = windows.single(world) {
        state.flags |= flags::WINDOWED;

        if let Some(cursor) = window.cursor_position() {
            state.flags |= flags::CURSOR_IN_WINDOW;
            state.cursor_x = cursor.x;
            state.cursor_y = cursor.y;
        }
    }

    state
}

/// [`capture`], as the game has the keyboard and the mouse: a game on its own all of them, its
/// cursor in its window, so the same; a game an editor plays in its Game panel only while that panel
/// has them, as the [`actions::InputGate`] says, and nothing of them otherwise — not the keys typed
/// into the editor's fields — its cursor where it is over the game's picture, in the game's logical
/// pixels, read from the window the picture is in.
pub fn capture_for_game(world: &mut World) -> InputState {
    let gate = world
        .get_resource::<actions::InputActions>()
        .map(actions::InputActions::gate)
        .unwrap_or_default();
    let mut state = capture(world);
    if !gate.keyboard_mouse {
        return InputState { flags: state.flags & flags::WINDOWED, ..InputState::default() };
    }

    if let Some(picture) = gate.picture {
        let mut windows = world.query::<(
            bevy_ecs::entity::Entity,
            &bevy_window::Window,
            bevy_ecs::query::Has<bevy_window::PrimaryWindow>,
        )>();
        let cursor = windows
            .iter(world)
            .find(|(entity, _, primary)| picture.window.map_or(*primary, |shown| *entity == shown))
            .and_then(|(_, window, _)| window.cursor_position())
            .and_then(|cursor| picture.place(cursor));
        match cursor {
            Some(at) => {
                state.flags |= flags::CURSOR_IN_WINDOW;
                (state.cursor_x, state.cursor_y) = (at.x, at.y);
            }
            None => {
                state.flags &= !flags::CURSOR_IN_WINDOW;
                (state.cursor_x, state.cursor_y) = (0.0, 0.0);
            }
        }
    }

    state
}

/// Whether the game has the keyboard: a game on its own always, one an editor plays only while its
/// Game panel has it; see [`capture_for_game`].
pub fn game_has_keyboard(world: &World) -> bool {
    world
        .get_resource::<actions::InputActions>()
        .is_none_or(|actions| actions.gate().keyboard_mouse)
}

fn mouse_bits<'a>(buttons: impl Iterator<Item = &'a bevy_input::mouse::MouseButton>) -> u32 {
    use bevy_input::mouse::MouseButton as B;

    let mut bits = 0;
    for button in buttons {
        bits |= match button {
            B::Left => mouse_button::LEFT,
            B::Right => mouse_button::RIGHT,
            B::Middle => mouse_button::MIDDLE,
            B::Back => mouse_button::BACK,
            B::Forward => mouse_button::FORWARD,
            // An extra button on a gaming mouse. Nothing sensible to map it to, and inventing a
            // bit per `Other(n)` would make the ABI depend on how many buttons a mouse has.
            B::Other(_) => 0,
        };
    }

    bits
}

/// The characters somebody typed, in the order they typed them.
///
/// # Why this is not part of [`InputState`]
///
/// A snapshot answers "what is true now"; typing is a sequence of things that happened. Two
/// characters typed between one frame and the next are two characters, and a struct of bitsets can
/// only say that a key is down. The distinction is not academic: at sixty frames a second a fast
/// typist regularly produces two characters in one frame, and a text field built on the snapshot
/// silently drops the second.
///
/// # A cursor rather than a per-frame buffer
///
/// The stream holds a position in Bevy's message buffer and advances past what it has handed out,
/// so every character is reported exactly once no matter how often it is read. A reader that skips
/// a frame therefore gets both frames' characters on the next call rather than losing one.
///
/// **That is not unlimited.** Bevy double-buffers messages and drops what nobody read within two
/// frames, so a reader that stops for three frames loses characters. Reading once a frame — which
/// is what a frame loop does — never sees that edge.
///
/// # Control characters are left out, deliberately
///
/// Enter, Tab and Backspace arrive through the key path in [`InputState`], where a text field has
/// to handle them anyway: they move a cursor and delete things rather than inserting anything. A
/// platform that also reports them as text — Windows reports Enter as `\r` — would then have a
/// field insert a newline into a name every time somebody pressed Enter to confirm it.
///
/// So this carries what can be *inserted*, and the key path carries what can be *done*. Nothing is
/// lost, because a caller that wants to know whether Enter was pressed is already asking the
/// snapshot.
///
/// # A shortcut's letter is left out, for the same reason
///
/// Windows reports a character for Ctrl+A as well as the keys — the layout's letter, `ф` on a
/// Russian keyboard — and a shortcut is something to *do*. Reported as text, it went into
/// whatever field had focus: Ctrl+A selected a search box's contents and its own letter replaced
/// them.
///
/// So a character that arrives while Ctrl or the Super key is held, and Alt is not, is not text.
/// Alt is the exception because Windows reports AltGr as Ctrl and Alt together, and AltGr is how
/// half of Europe types `@`, `€` and `ł`.
///
/// **What was held is judged from the messages, in order, rather than from the snapshot**, which
/// is the whole reason it is decided here. The snapshot says what is held at the end of a frame,
/// and a shortcut typed quickly enough — or by a machine — goes down and comes up inside one; the
/// only record of whether Ctrl was down when the letter was typed is the order of the messages.
/// Anything that could leave that record wrong across frames — focus going elsewhere with Ctrl
/// held, whose release is then never seen — is corrected at the end of every read from what Bevy
/// says is held, which it clears when focus is lost (bevy_input 0.19.1, `src/keyboard.rs:199`).
#[derive(Default)]
pub struct TextStream {
    cursor: bevy_ecs::message::MessageCursor<bevy_input::keyboard::KeyboardInput>,
    characters: Vec<u32>,
    held: u8,
}

/// The keys that decide whether a character is text, one bit each.
const MODIFIERS: [(bevy_input::keyboard::KeyCode, u8); 6] = {
    use bevy_input::keyboard::KeyCode;
    [
        (KeyCode::ControlLeft, 1 << 0),
        (KeyCode::ControlRight, 1 << 1),
        (KeyCode::SuperLeft, 1 << 2),
        (KeyCode::SuperRight, 1 << 3),
        (KeyCode::AltLeft, 1 << 4),
        (KeyCode::AltRight, 1 << 5),
    ]
};

/// Ctrl or Super, either side.
const SHORTCUT: u8 = 0b00_1111;

/// Alt, either side.
const ALT: u8 = 0b11_0000;

/// This key's bit in [`MODIFIERS`], or zero for a key that is not one of them.
fn modifier(code: bevy_input::keyboard::KeyCode) -> u8 {
    MODIFIERS.iter().find(|(key, _)| *key == code).map_or(0, |(_, bit)| *bit)
}

impl TextStream {
    /// Reads everything typed since the last call, and returns it.
    ///
    /// Unicode scalar values rather than bytes, because every caller wants characters: an
    /// interface hands them to a text field one at a time and a game appends them to a string.
    /// Handing over UTF-8 would mean both ends decoding what the platform had already decoded.
    ///
    /// Empty on a world with no window, which is every headless world.
    pub fn read(&mut self, world: &World) -> &[u32] {
        use bevy_input::ButtonState;
        use bevy_input::keyboard::KeyboardInput;

        self.characters.clear();

        let Some(messages) = world.get_resource::<bevy_ecs::message::Messages<KeyboardInput>>()
        else {
            return &self.characters;
        };

        for event in self.cursor.read(messages) {
            let bit = modifier(event.key_code);
            if bit != 0 {
                match event.state {
                    ButtonState::Pressed => self.held |= bit,
                    ButtonState::Released => self.held &= !bit,
                }

                continue;
            }

            // A key coming up produces no text. Only a press does, and a repeat is a press —
            // holding a key down to repeat a character is what everybody expects it to do.
            if event.state != ButtonState::Pressed {
                continue;
            }

            let Some(text) = &event.text else {
                continue;
            };

            // A shortcut's letter; see the type's docs.
            if self.held & SHORTCUT != 0 && self.held & ALT == 0 {
                continue;
            }

            // A single press can produce more than one character: on Windows a dead key that
            // cannot combine with what follows emits both. Iterating the string rather than taking
            // its first character is what makes an accent typed on a French keyboard come out
            // right.
            self.characters
                .extend(text.chars().filter(|character| !is_control(*character)).map(u32::from));
        }

        // What is held across frames is Bevy's to say; see the type's docs.
        if let Some(keys) =
            world.get_resource::<bevy_input::ButtonInput<bevy_input::keyboard::KeyCode>>()
        {
            self.held = MODIFIERS
                .iter()
                .filter(|(key, _)| keys.pressed(*key))
                .fold(0, |held, (_, bit)| held | bit);
        }

        &self.characters
    }

    /// What the last [`read`](Self::read) returned, without advancing.
    pub fn characters(&self) -> &[u32] {
        &self.characters
    }

    /// Lets go of what the last read gave, read for nobody: what a game that does not have the
    /// keyboard is typed nothing of.
    pub fn forget(&mut self) {
        self.characters.clear();
    }
}

/// One key going down or coming up. `#[repr(C)]`, 8 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct KeyEvent {
    /// Which key, as a [`Key`] discriminant.
    pub key: u32,
    /// One for down, zero for up.
    pub down: u32,
}

/// The keys that went down and came up since the last read, in the order they did.
///
/// # Why the snapshot is not enough
///
/// [`InputState`] says which keys moved during a frame, not in what order. Ctrl+A then a capital X
/// is Ctrl down, A down, A up, Ctrl up, Shift down, which "Ctrl, A and Shift moved" cannot tell from
/// Ctrl+Shift+A; at a script's typing speed, select-all would be lost.
///
/// The messages Bevy's keyboard path writes are in order, so the order is not reconstructed here;
/// it is kept. Same cursor arrangement as [`TextStream`]: every event exactly once, however often
/// it is read.
///
/// # What is left out
///
/// A key the engine does not name (see [`Key::from_bevy`]), and a repeat. A held key repeating is
/// not a key going down again, and every reader that wants repeats — a text field, a list being
/// scrolled — times them itself from how long the key has been down.
#[derive(Default)]
pub struct KeyStream {
    cursor: bevy_ecs::message::MessageCursor<bevy_input::keyboard::KeyboardInput>,
    events: Vec<KeyEvent>,
}

impl KeyStream {
    /// Reads every key that went down or came up since the last call, in order.
    ///
    /// Empty on a world with no window.
    pub fn read(&mut self, world: &World) -> &[KeyEvent] {
        use bevy_input::ButtonState;
        use bevy_input::keyboard::KeyboardInput;

        self.events.clear();

        let Some(messages) = world.get_resource::<bevy_ecs::message::Messages<KeyboardInput>>()
        else {
            return &self.events;
        };

        for event in self.cursor.read(messages) {
            if event.repeat {
                continue;
            }

            let Some(key) = Key::from_bevy(event.key_code) else {
                continue;
            };

            self.events.push(KeyEvent {
                key: key as u32,
                down: u32::from(event.state == ButtonState::Pressed),
            });
        }

        &self.events
    }

    /// What the last [`read`](Self::read) returned, without advancing.
    pub fn events(&self) -> &[KeyEvent] {
        &self.events
    }

    /// Lets go of what the last read gave, read for nobody, as [`TextStream::forget`].
    pub fn forget(&mut self) {
        self.events.clear();
    }
}

/// What a file dragged in from the desktop is doing. The discriminants are the ABI.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum FileDropKind {
    /// Dragged over a window, and not yet let go of.
    Hovered = 0,
    /// Let go of over a window.
    Dropped = 1,
    /// Dragged away again, or given up, with nothing dropped. It names no file.
    Canceled = 2,
}

/// One file dragged over a window or dropped on it. `#[repr(C)]`, 16 bytes, mirrored in C#.
///
/// Its path is in the bytes the read hands over beside the list, rather than in the struct, so
/// that the list is one block of fixed-size entries and the paths one block of UTF-8.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct FileDrop {
    /// A [`FileDropKind`] discriminant.
    pub kind: u32,
    /// Where its path starts in the paths read with it, in bytes.
    pub path_start: u32,
    /// How long its path is, in bytes of UTF-8; zero for a cancel.
    pub path_len: u32,
    /// Zero; room for which window it was, should anything need to ask.
    pub reserved: u32,
}

/// The files dragged in from the desktop since the last read, in the order the platform said so.
///
/// # What the platform says, and what it does not
///
/// winit reports a drag as one `HoveredFile` for each file when it comes over a window, then one
/// `DroppedFile` for each when it is let go of, or one `HoveredFileCanceled` when it leaves; Bevy
/// hands them on as [`bevy_window::FileDragAndDrop`] messages (bevy_winit 0.19.1,
/// `src/state.rs:369-379`). **None of them says where over the window**: on Windows, winit's drop
/// target is given the pointer and leaves it unread (winit 0.30.13,
/// `src/platform_impl/windows/drop_handler.rs:83`, `:109` and `:137`). So a reader knows that a
/// file is coming and which, and not what it was let go of over.
///
/// # A path that is not Unicode is left out
///
/// A path crosses to C# as UTF-8, and a Windows path can hold what UTF-8 cannot: a lone half of a
/// surrogate pair, which a program can put in a file name and nobody can type. Written lossily it
/// would name a file that does not exist, so it is left out, with a warning naming what it could.
///
/// Same cursor arrangement as [`TextStream`]: every message exactly once, however often it is read.
#[derive(Default)]
pub struct FileDropStream {
    cursor: bevy_ecs::message::MessageCursor<bevy_window::FileDragAndDrop>,
    drops: Vec<FileDrop>,
    paths: Vec<u8>,
}

impl FileDropStream {
    /// Reads every file dragged over a window or dropped on it since the last call, in order, with
    /// the bytes their paths are in.
    ///
    /// Empty on a world with no window.
    pub fn read(&mut self, world: &World) -> (&[FileDrop], &[u8]) {
        use bevy_window::FileDragAndDrop;

        self.drops.clear();
        self.paths.clear();

        let Some(messages) = world.get_resource::<bevy_ecs::message::Messages<FileDragAndDrop>>()
        else {
            return (&self.drops, &self.paths);
        };

        for message in self.cursor.read(messages) {
            let (kind, path) = match message {
                FileDragAndDrop::HoveredFile { path_buf, .. } => {
                    (FileDropKind::Hovered, Some(path_buf))
                }
                FileDragAndDrop::DroppedFile { path_buf, .. } => {
                    (FileDropKind::Dropped, Some(path_buf))
                }
                FileDragAndDrop::HoveredFileCanceled { .. } => (FileDropKind::Canceled, None),
            };

            let text = match path.map(|path| (path, path.to_str())) {
                None => "",
                Some((_, Some(text))) => text,
                Some((path, None)) => {
                    bevy_log::warn!(
                        "a file dragged in was left out: its path is not Unicode, so it cannot be \
                         named to C#: {}",
                        path.display()
                    );
                    continue;
                }
            };

            // Paths are a few hundred bytes; the block would have to pass four gigabytes in one
            // frame for these to be cut, and a drag of that many files is refused rather than cut.
            let (Ok(path_start), Ok(path_len)) =
                (u32::try_from(self.paths.len()), u32::try_from(text.len()))
            else {
                continue;
            };

            self.drops.push(FileDrop { kind: kind as u32, path_start, path_len, reserved: 0 });
            self.paths.extend_from_slice(text.as_bytes());
        }

        (&self.drops, &self.paths)
    }

    /// What the last [`read`](Self::read) returned, without advancing.
    pub fn drops(&self) -> (&[FileDrop], &[u8]) {
        (&self.drops, &self.paths)
    }
}

/// Whether a character is one the key path already reports rather than one to insert.
///
/// The C0 range and delete. Everything above is text, including the ones that are invisible —
/// a non-breaking space is a space somebody meant to type.
fn is_control(character: char) -> bool {
    let code = character as u32;
    code < 0x20 || code == 0x7f
}

#[cfg(test)]
mod tests {
    use bevy_input::ButtonState;
    use bevy_input::keyboard::{KeyCode, KeyboardInput};

    use super::*;

    /// The discriminants are the ABI, so the two ends of the range are pinned.
    #[test]
    fn the_key_numbering_is_the_one_c_sharp_has() {
        assert_eq!(Key::A as u32, 0);
        assert_eq!(Key::Z as u32, 25);
        assert_eq!(Key::Digit0 as u32, 26);
        assert_eq!(Key::Space as u32, 60);
        assert_eq!(Key::Pause as u32, 102);
        assert_eq!(KEY_COUNT, 103);
    }

    /// A bit set for one key must not read back as another, which a dense enum makes easy to get
    /// wrong across a word boundary.
    #[test]
    fn keys_do_not_collide_across_the_word_boundary() {
        let keys = [Key::A, Key::Z, Key::Space, Key::Numpad0, Key::Pause, Key::F12];

        for key in keys {
            let mut words = [0u64; KEY_WORDS];
            set(&mut words, key);

            assert!(bit(&words, key));
            for other in keys {
                if other != key {
                    assert!(!bit(&words, other), "{key:?} and {other:?} share a bit");
                }
            }
        }
    }

    /// Mapping is one-to-one: two Bevy keys must not land on one engine key.
    #[test]
    fn the_mapping_from_bevy_is_injective() {
        use bevy_input::keyboard::KeyCode;

        let codes = [
            KeyCode::KeyA,
            KeyCode::KeyZ,
            KeyCode::Digit0,
            KeyCode::Space,
            KeyCode::Enter,
            KeyCode::NumpadEnter,
            KeyCode::Numpad0,
            KeyCode::Escape,
            KeyCode::F12,
            KeyCode::ShiftLeft,
            KeyCode::ShiftRight,
            KeyCode::Pause,
        ];

        let mut seen = Vec::new();
        for code in codes {
            let key = Key::from_bevy(code).expect("these are all named");
            assert!(!seen.contains(&(key as u32)), "{code:?} collides with something");
            seen.push(key as u32);
        }

        // `Enter` and `NumpadEnter` are the pair most likely to be collapsed by accident, and a
        // game that binds them separately would never see the difference.
        assert_ne!(Key::Enter as u32, Key::NumpadEnter as u32);
    }

    /// A key the engine does not name is dropped rather than mapped onto a neighbor.
    #[test]
    fn an_unnamed_key_is_absent_rather_than_wrong() {
        assert!(Key::from_bevy(bevy_input::keyboard::KeyCode::F24).is_none());
        assert!(Key::from_bevy(bevy_input::keyboard::KeyCode::MediaPlayPause).is_none());
    }

    /// A world with no window reports nothing rather than failing.
    #[test]
    fn a_headless_world_reports_no_input() {
        let mut world = World::new();
        let state = capture(&mut world);

        assert_eq!(state, InputState::default());
        assert_eq!(state.flags & flags::WINDOWED, 0);
    }

    /// A world with keyboard messages in it hands the characters over in order.
    ///
    /// Built by writing the messages Bevy's own keyboard path writes, rather than by opening a
    /// window: the text field of a `KeyboardInput` is what the platform decoded, and what this
    /// covers is what the engine does with it afterwards.
    #[test]
    fn typing_arrives_in_the_order_it_was_typed() {
        let mut world = World::new();
        world.insert_resource(bevy_ecs::message::Messages::<KeyboardInput>::default());

        write(&mut world, "H", KeyCode::KeyH);
        write(&mut world, "i", KeyCode::KeyI);

        let mut stream = TextStream::default();
        let typed: Vec<char> =
            stream.read(&world).iter().filter_map(|code| char::from_u32(*code)).collect();

        assert_eq!(typed, vec!['H', 'i']);
    }

    /// Reading twice does not hand the same character over twice.
    ///
    /// The whole reason this keeps a cursor. A per-frame buffer that was read twice would insert
    /// everything twice, and a frame loop that read it once and a panel that read it again is not
    /// a strange thing to write.
    #[test]
    fn a_character_is_reported_exactly_once() {
        let mut world = World::new();
        world.insert_resource(bevy_ecs::message::Messages::<KeyboardInput>::default());
        write(&mut world, "a", KeyCode::KeyA);

        let mut stream = TextStream::default();
        assert_eq!(stream.read(&world).len(), 1);
        assert!(stream.read(&world).is_empty(), "the second read has nothing left");
    }

    /// Enter is a key press and not something to insert.
    ///
    /// Windows reports it as a carriage return in the same field a letter arrives in, so a field
    /// that took everything would put a newline in a name every time somebody confirmed one.
    #[test]
    fn control_characters_are_not_text() {
        let mut world = World::new();
        world.insert_resource(bevy_ecs::message::Messages::<KeyboardInput>::default());

        write(&mut world, "\r", KeyCode::Enter);
        write(&mut world, "\t", KeyCode::Tab);
        write(&mut world, "\u{8}", KeyCode::Backspace);
        write(&mut world, "x", KeyCode::KeyX);

        let mut stream = TextStream::default();
        let typed: Vec<u32> = stream.read(&world).to_vec();

        assert_eq!(typed, vec![u32::from('x')], "only the letter is insertable");
    }

    /// Letting a key up produces nothing, and holding it down produces more.
    #[test]
    fn a_release_is_not_text_and_a_repeat_is() {
        let mut world = World::new();
        world.insert_resource(bevy_ecs::message::Messages::<KeyboardInput>::default());

        press(&mut world, "z", KeyCode::KeyZ, ButtonState::Pressed, false);
        press(&mut world, "z", KeyCode::KeyZ, ButtonState::Pressed, true);
        press(&mut world, "z", KeyCode::KeyZ, ButtonState::Released, false);

        let mut stream = TextStream::default();

        assert_eq!(stream.read(&world).len(), 2, "the press and the repeat, not the release");
    }

    /// One press can produce two characters, and both of them are text.
    ///
    /// A dead key that cannot combine with what follows emits the accent and then the letter. A
    /// reader that took the first character of the string would drop one of them, which is how an
    /// editor ends up unable to type in half of Europe.
    #[test]
    fn one_press_can_produce_more_than_one_character() {
        let mut world = World::new();
        world.insert_resource(bevy_ecs::message::Messages::<KeyboardInput>::default());

        write(&mut world, "^e", KeyCode::KeyE);

        let mut stream = TextStream::default();
        let typed: Vec<char> =
            stream.read(&world).iter().filter_map(|code| char::from_u32(*code)).collect();

        assert_eq!(typed, vec!['^', 'e']);
    }

    /// A shortcut's letter is not text, and the letter typed after it is.
    ///
    /// All of it in one frame, in the order a keyboard sends it, which is the case that decides
    /// where this has to be done: the snapshot says Ctrl and A both went down and up, and cannot
    /// say whether the `D` came before Ctrl was let go or after. The messages can.
    #[test]
    fn a_shortcuts_letter_is_not_text() {
        let mut world = World::new();
        world.insert_resource(bevy_ecs::message::Messages::<KeyboardInput>::default());

        press(&mut world, "", KeyCode::ControlLeft, ButtonState::Pressed, false);
        write(&mut world, "ф", KeyCode::KeyA);
        press(&mut world, "ф", KeyCode::KeyA, ButtonState::Released, false);
        press(&mut world, "", KeyCode::ControlLeft, ButtonState::Released, false);
        write(&mut world, "D", KeyCode::KeyD);

        let mut stream = TextStream::default();
        let typed: Vec<char> =
            stream.read(&world).iter().filter_map(|code| char::from_u32(*code)).collect();

        assert_eq!(typed, vec!['D']);
    }

    /// AltGr is Ctrl and Alt together on Windows, and what it types is text.
    ///
    /// The exception that keeps the rule above from taking `ł`, `€` and `@` away from everybody
    /// whose keyboard puts them behind AltGr.
    #[test]
    fn what_altgr_types_is_text() {
        let mut world = World::new();
        world.insert_resource(bevy_ecs::message::Messages::<KeyboardInput>::default());

        press(&mut world, "", KeyCode::ControlLeft, ButtonState::Pressed, false);
        press(&mut world, "", KeyCode::AltRight, ButtonState::Pressed, false);
        write(&mut world, "ł", KeyCode::KeyL);

        let mut stream = TextStream::default();
        let typed: Vec<char> =
            stream.read(&world).iter().filter_map(|code| char::from_u32(*code)).collect();

        assert_eq!(typed, vec!['ł']);
    }

    /// A Ctrl whose release was never seen does not stop everything after it being typed.
    ///
    /// Which is what focus leaving the window with Ctrl held looks like: the release goes to
    /// somebody else. Bevy clears what it says is held when that happens, and the stream takes its
    /// word for it at the end of every read.
    #[test]
    fn a_ctrl_nobody_saw_let_go_does_not_stick() {
        use bevy_input::ButtonInput;

        let mut world = World::new();
        world.insert_resource(bevy_ecs::message::Messages::<KeyboardInput>::default());
        world.insert_resource(ButtonInput::<KeyCode>::default());

        press(&mut world, "", KeyCode::ControlLeft, ButtonState::Pressed, false);
        world.resource_mut::<ButtonInput<KeyCode>>().press(KeyCode::ControlLeft);

        let mut stream = TextStream::default();
        assert!(stream.read(&world).is_empty());

        // Focus went elsewhere. No release arrives; Bevy lets go of everything instead.
        world.resource_mut::<ButtonInput<KeyCode>>().release_all();
        assert!(stream.read(&world).is_empty());

        write(&mut world, "x", KeyCode::KeyX);
        assert_eq!(stream.read(&world), &[u32::from('x')]);
    }

    /// Keys come out in the order they went down and came up, which the snapshot cannot say.
    ///
    /// The case that decided it: Ctrl+A and then at once a capital X. From the snapshot, Ctrl, A
    /// and Shift all moved in one frame, which reads exactly like Ctrl+Shift+A.
    #[test]
    fn keys_come_out_in_the_order_they_moved() {
        let mut world = World::new();
        world.insert_resource(bevy_ecs::message::Messages::<KeyboardInput>::default());

        press(&mut world, "", KeyCode::ControlLeft, ButtonState::Pressed, false);
        press(&mut world, "a", KeyCode::KeyA, ButtonState::Pressed, false);
        press(&mut world, "a", KeyCode::KeyA, ButtonState::Released, false);
        press(&mut world, "", KeyCode::ControlLeft, ButtonState::Released, false);
        press(&mut world, "", KeyCode::ShiftLeft, ButtonState::Pressed, false);

        let mut stream = KeyStream::default();
        let moved: Vec<(u32, u32)> =
            stream.read(&world).iter().map(|event| (event.key, event.down)).collect();

        assert_eq!(
            moved,
            vec![
                (Key::ControlLeft as u32, 1),
                (Key::A as u32, 1),
                (Key::A as u32, 0),
                (Key::ControlLeft as u32, 0),
                (Key::ShiftLeft as u32, 1),
            ]
        );
    }

    /// A repeat is not a key going down again, and a key the engine does not name is not a key.
    #[test]
    fn repeats_and_unnamed_keys_are_left_out() {
        let mut world = World::new();
        world.insert_resource(bevy_ecs::message::Messages::<KeyboardInput>::default());

        press(&mut world, "z", KeyCode::KeyZ, ButtonState::Pressed, false);
        press(&mut world, "z", KeyCode::KeyZ, ButtonState::Pressed, true);
        press(&mut world, "", KeyCode::F24, ButtonState::Pressed, false);

        let mut stream = KeyStream::default();

        assert_eq!(stream.read(&world), &[KeyEvent { key: Key::Z as u32, down: 1 }]);
        assert!(stream.read(&world).is_empty(), "and each is reported once");
    }

    /// A headless world has nothing to type into and says so rather than failing.
    #[test]
    fn a_world_with_no_keyboard_reports_no_text() {
        let world = World::new();
        let mut stream = TextStream::default();

        assert!(stream.read(&world).is_empty());
    }

    /// Writes one key press carrying `text`.
    fn write(world: &mut World, text: &str, code: KeyCode) {
        press(world, text, code, ButtonState::Pressed, false);
    }

    /// A game on its own reads the keyboard and the mouse as its window has them. One an editor
    /// plays is told nothing of them while its Game panel does not have them, but that there is a
    /// window; with them, its cursor is where it is over the game's picture, in the game's pixels,
    /// and nowhere off it. The window's own snapshot is the same throughout.
    #[test]
    fn a_game_has_the_keyboard_and_the_mouse_as_its_gate_says() {
        use bevy_input::ButtonInput;
        use bevy_math::Vec2;

        let mut world = World::new();
        let mut keys = ButtonInput::<KeyCode>::default();
        keys.press(KeyCode::KeyW);
        world.insert_resource(keys);
        world.insert_resource(actions::InputActions::default());
        let mut window = bevy_window::Window::default();
        window.set_cursor_position(Some(Vec2::new(300.0, 200.0)));
        let shown = world.spawn((window, bevy_window::PrimaryWindow)).id();
        let gate = |world: &mut World, keyboard_mouse, picture| {
            world.resource_mut::<actions::InputActions>().set_gate(actions::InputGate {
                keyboard_mouse,
                pads: true,
                picture,
                cursor: false,
            });
        };

        let alone = capture_for_game(&mut world);
        assert_eq!(alone, capture(&mut world));
        assert!(bit(&alone.keys_held, Key::W));
        assert_eq!((alone.cursor_x, alone.cursor_y), (300.0, 200.0));

        gate(&mut world, false, None);
        assert_eq!(
            capture_for_game(&mut world),
            InputState { flags: flags::WINDOWED, ..InputState::default() }
        );
        assert!(bit(&capture(&mut world).keys_held, Key::W), "the window still has them");

        // A picture at (100, 50), 400 by 300, of a game 800 by 600.
        let picture = actions::GamePicture {
            window: None,
            min: Vec2::new(100.0, 50.0),
            size: Vec2::new(400.0, 300.0),
            game: Vec2::new(800.0, 600.0),
        };
        gate(&mut world, true, Some(picture));
        let open = capture_for_game(&mut world);
        assert!(bit(&open.keys_held, Key::W));
        assert_ne!(open.flags & flags::CURSOR_IN_WINDOW, 0);
        assert_eq!((open.cursor_x, open.cursor_y), (400.0, 300.0));

        world
            .get_mut::<bevy_window::Window>(shown)
            .unwrap()
            .set_cursor_position(Some(Vec2::new(50.0, 50.0)));
        let off = capture_for_game(&mut world);
        assert_eq!(off.flags & flags::CURSOR_IN_WINDOW, 0);
        assert_eq!((off.cursor_x, off.cursor_y), (0.0, 0.0));
        assert_eq!((capture(&mut world).cursor_x, capture(&mut world).cursor_y), (50.0, 50.0));
    }

    fn press(world: &mut World, text: &str, code: KeyCode, state: ButtonState, repeat: bool) {
        let window = world.spawn_empty().id();

        world.resource_mut::<bevy_ecs::message::Messages<KeyboardInput>>().write(KeyboardInput {
            key_code: code,
            logical_key: bevy_input::keyboard::Key::Character(text.into()),
            state,
            text: Some(text.into()),
            repeat,
            window,
        });
    }

    /// The snapshot's size is part of the ABI, because C# mirrors it.
    #[test]
    fn the_snapshot_is_the_size_c_sharp_expects() {
        assert_eq!(size_of::<InputState>(), 96);
        assert_eq!(align_of::<InputState>(), 8);
    }

    /// A world that can be dragged onto, as a windowed one is: Bevy's drag-and-drop messages.
    fn droppable() -> World {
        let mut world = World::new();
        world.insert_resource(bevy_ecs::message::Messages::<bevy_window::FileDragAndDrop>::default());
        world
    }

    fn drag(world: &mut World, message: bevy_window::FileDragAndDrop) {
        world
            .resource_mut::<bevy_ecs::message::Messages<bevy_window::FileDragAndDrop>>()
            .write(message);
    }

    /// What one read said, each entry as its kind and its path.
    fn said(stream: &mut FileDropStream, world: &World) -> Vec<(u32, String)> {
        let (drops, paths) = stream.read(world);
        drops
            .iter()
            .map(|drop| {
                let at = drop.path_start as usize;
                let path = &paths[at..at + drop.path_len as usize];
                (drop.kind, String::from_utf8(path.to_vec()).expect("UTF-8"))
            })
            .collect()
    }

    /// Two files dragged over, one taken away and dragged over again, then both let go of: every
    /// message in the order it came, each path whole, the cancel with none; and each once.
    #[test]
    fn files_dragged_in_come_out_in_order_with_their_paths() {
        use bevy_window::FileDragAndDrop::{DroppedFile, HoveredFile, HoveredFileCanceled};

        let mut world = droppable();
        let window = world.spawn_empty().id();
        let wall = std::path::PathBuf::from("C:/Users/Ann/Картинки/wall.png");
        let door = std::path::PathBuf::from("/home/ann/door 2.glb");

        drag(&mut world, HoveredFile { window, path_buf: wall.clone() });
        drag(&mut world, HoveredFile { window, path_buf: door.clone() });
        drag(&mut world, HoveredFileCanceled { window });
        drag(&mut world, HoveredFile { window, path_buf: wall.clone() });
        drag(&mut world, DroppedFile { window, path_buf: wall });
        drag(&mut world, DroppedFile { window, path_buf: door });

        let mut stream = FileDropStream::default();
        let hovered = FileDropKind::Hovered as u32;
        let dropped = FileDropKind::Dropped as u32;

        assert_eq!(
            said(&mut stream, &world),
            vec![
                (hovered, "C:/Users/Ann/Картинки/wall.png".to_owned()),
                (hovered, "/home/ann/door 2.glb".to_owned()),
                (FileDropKind::Canceled as u32, String::new()),
                (hovered, "C:/Users/Ann/Картинки/wall.png".to_owned()),
                (dropped, "C:/Users/Ann/Картинки/wall.png".to_owned()),
                (dropped, "/home/ann/door 2.glb".to_owned()),
            ]
        );

        assert!(said(&mut stream, &world).is_empty(), "and each is reported once");
        assert_eq!(stream.drops().0.len(), 0, "what the last read said is what drops() says");
    }

    /// The paths are one block, each entry's where the one before ended, with nothing between.
    #[test]
    fn the_paths_are_one_block_end_to_end() {
        let mut world = droppable();
        let window = world.spawn_empty().id();

        for name in ["a.png", "bb.png", "ccc.png"] {
            drag(
                &mut world,
                bevy_window::FileDragAndDrop::DroppedFile { window, path_buf: name.into() },
            );
        }

        let mut stream = FileDropStream::default();
        let (drops, paths) = stream.read(&world);

        assert_eq!(paths, b"a.pngbb.pngccc.png");
        assert_eq!(
            drops.iter().map(|drop| (drop.path_start, drop.path_len)).collect::<Vec<_>>(),
            vec![(0, 5), (5, 6), (11, 7)]
        );
        assert!(drops.iter().all(|drop| drop.reserved == 0));
    }

    /// A path UTF-8 cannot hold is left out, and the files around it are not.
    #[test]
    fn a_path_that_is_not_unicode_is_left_out() {
        #[cfg(windows)]
        let strange: std::path::PathBuf = {
            use std::os::windows::ffi::OsStringExt;
            std::ffi::OsString::from_wide(&[u16::from(b'x'), 0xD800, u16::from(b'y')]).into()
        };
        #[cfg(unix)]
        let strange: std::path::PathBuf = {
            use std::os::unix::ffi::OsStrExt;
            std::ffi::OsStr::from_bytes(b"x\xffy").into()
        };

        let mut world = droppable();
        let window = world.spawn_empty().id();

        for path in [std::path::PathBuf::from("before.png"), strange, "after.png".into()] {
            drag(&mut world, bevy_window::FileDragAndDrop::DroppedFile { window, path_buf: path });
        }

        let mut stream = FileDropStream::default();
        let dropped = FileDropKind::Dropped as u32;

        assert_eq!(
            said(&mut stream, &world),
            vec![(dropped, "before.png".to_owned()), (dropped, "after.png".to_owned())]
        );
    }

    /// A headless world has nothing to drag onto and says so rather than failing.
    #[test]
    fn a_world_with_no_window_reports_no_drops() {
        let world = World::new();
        let mut stream = FileDropStream::default();
        let (drops, paths) = stream.read(&world);

        assert!(drops.is_empty() && paths.is_empty());
    }

    /// An entry's size and its kinds' numbers are part of the ABI, because C# mirrors them.
    #[test]
    fn a_drop_is_the_size_c_sharp_expects() {
        assert_eq!(size_of::<FileDrop>(), 16);
        assert_eq!(align_of::<FileDrop>(), 4);
        assert_eq!(
            [FileDropKind::Hovered, FileDropKind::Dropped, FileDropKind::Canceled]
                .map(|k| k as u32),
            [0, 1, 2]
        );
    }
}
