//! Keyboard and mouse state, as one flat snapshot a frame reads once.
//!
//! Bevy holds input as `ButtonInput<KeyCode>` (a pair of `HashSet`s), a few resources and the
//! primary window, none of which can cross a C ABI, and asking per question would put an FFI call
//! on every `if (input.IsDown(Key.W))`. So the engine flattens it into [`InputState`], a
//! `#[repr(C)]` struct of bitsets and floats filled once and read by C# as ordinary fields: one
//! crossing per frame for every question, like everything else here.
//!
//! `KeyCode` is Bevy's, `#[non_exhaustive]`, with discriminants nobody promises to keep, so a
//! bitset indexed by them would be an ABI a Bevy upgrade could silently renumber. [`Key`] is the
//! engine's own, with explicit discriminants that are part of its ABI, and the mapping is a match
//! this repository owns and rechecks on every Bevy upgrade.
//!
//! Three streams sit beside the snapshot. Typing has an order, repeats, and can produce characters
//! with no key press (dead keys, input methods), so [`TextStream`] reports the characters typed, in
//! order, each once; a shortcut asks the snapshot whether Ctrl and S are down, a name field asks
//! the stream what was typed. [`FileDropStream`] reports files dragged onto a window, in order,
//! each once, which an editor copies into its project. Most of what a game reads is an action
//! (Jump, Move) bound to keys, buttons and gamepads alike; see [`actions`], the only place
//! gamepads are read. The fingers on a touch screen are [`touch`]'s, and a gamepad's motors [`rumble`]'s.
//!
//! # In a fixed step
//!
//! A fixed step reads what went down and up since the step before began, not this frame
//! ([`capture_for_step`], [`StepInput`]; an action's the same way, [`actions`]): a frame may take
//! no step or several, so a press read as the frame's would be missed by a step a frame later and
//! seen twice by two steps in one frame.

use bevy_ecs::message::{MessageCursor, Messages};
use bevy_ecs::resource::Resource;
use bevy_ecs::system::{Local, Query, Res, ResMut};
use bevy_ecs::world::World;
use bevy_input::mouse::{MouseScrollPixelsPerLine, MouseScrollUnit, MouseWheel};
use bevy_math::Vec2;

use crate::error::{AbyssError, AbyssResult};

pub mod actions;
pub mod rumble;
pub mod touch;

/// Writes [`Key`] and all that names keys with it from one table - each key, its number where a
/// group of them starts, and Bevy's `KeyCode` for it: the enum, [`Key::ALL`], [`Key::name`],
/// [`Key::from_bevy`] and [`Key::to_bevy`].
macro_rules! keys {
    ($($key:ident $(= $number:literal)? => $bevy:ident,)*) => {
        /// A key, as AbyssEngine names it.
        ///
        /// # The discriminants are the ABI
        ///
        /// They are dense from zero because they index a bitset, and they are written out rather
        /// than derived because C# has the same list. **Appending is the only safe change**:
        /// renumbering an existing key would make an old build and a new one disagree about what a
        /// player pressed.
        #[repr(u32)]
        #[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord)]
        #[allow(missing_docs, reason = "a hundred key names document themselves")]
        pub enum Key {
            $($key $(= $number)?,)*
        }

        impl Key {
            /// Every key, in the order of its number: `Key::ALL[n] as usize == n`.
            pub const ALL: [Key; KEY_COUNT] = [$(Key::$key,)*];

            /// What the key is called, as files and C# write it: `Space`, `W`, `ArrowUp`.
            pub const fn name(self) -> &'static str {
                match self {
                    $(Key::$key => stringify!($key),)*
                }
            }

            /// The engine's key a Bevy `KeyCode` corresponds to, or `None` for one the engine does
            /// not name.
            ///
            /// # Why unnamed keys are dropped rather than assigned
            ///
            /// `KeyCode` has around 190 variants, most of them media keys, international layout
            /// keys and F13 upwards. Naming all of them would be a larger ABI to keep stable for
            /// the sake of keys no caller has asked for. A key that is not named is simply not
            /// reported - which is the same outcome as a keyboard that does not have it.
            pub fn from_bevy(code: bevy_input::keyboard::KeyCode) -> Option<Self> {
                use bevy_input::keyboard::KeyCode as B;

                Some(match code {
                    $(B::$bevy => Self::$key,)*
                    _ => return None,
                })
            }

            /// The Bevy `KeyCode` this key is: the other way from [`from_bevy`](Self::from_bevy),
            /// which is what a key written into the world as though it was pressed is written as.
            pub fn to_bevy(self) -> bevy_input::keyboard::KeyCode {
                use bevy_input::keyboard::KeyCode as B;

                match self {
                    $(Self::$key => B::$bevy,)*
                }
            }
        }
    };
}

keys! {
    A = 0 => KeyA,
    B => KeyB,
    C => KeyC,
    D => KeyD,
    E => KeyE,
    F => KeyF,
    G => KeyG,
    H => KeyH,
    I => KeyI,
    J => KeyJ,
    K => KeyK,
    L => KeyL,
    M => KeyM,
    N => KeyN,
    O => KeyO,
    P => KeyP,
    Q => KeyQ,
    R => KeyR,
    S => KeyS,
    T => KeyT,
    U => KeyU,
    V => KeyV,
    W => KeyW,
    X => KeyX,
    Y => KeyY,
    Z => KeyZ,

    Digit0 = 26 => Digit0,
    Digit1 => Digit1,
    Digit2 => Digit2,
    Digit3 => Digit3,
    Digit4 => Digit4,
    Digit5 => Digit5,
    Digit6 => Digit6,
    Digit7 => Digit7,
    Digit8 => Digit8,
    Digit9 => Digit9,

    F1 = 36 => F1,
    F2 => F2,
    F3 => F3,
    F4 => F4,
    F5 => F5,
    F6 => F6,
    F7 => F7,
    F8 => F8,
    F9 => F9,
    F10 => F10,
    F11 => F11,
    F12 => F12,

    ArrowLeft = 48 => ArrowLeft,
    ArrowRight => ArrowRight,
    ArrowUp => ArrowUp,
    ArrowDown => ArrowDown,

    ShiftLeft = 52 => ShiftLeft,
    ShiftRight => ShiftRight,
    ControlLeft => ControlLeft,
    ControlRight => ControlRight,
    AltLeft => AltLeft,
    AltRight => AltRight,
    SuperLeft => SuperLeft,
    SuperRight => SuperRight,

    Space = 60 => Space,
    Enter => Enter,
    Escape => Escape,
    Tab => Tab,
    Backspace => Backspace,
    Delete => Delete,
    Insert => Insert,
    Home => Home,
    End => End,
    PageUp => PageUp,
    PageDown => PageDown,

    Minus = 71 => Minus,
    Equal => Equal,
    BracketLeft => BracketLeft,
    BracketRight => BracketRight,
    Backslash => Backslash,
    Semicolon => Semicolon,
    Quote => Quote,
    Comma => Comma,
    Period => Period,
    Slash => Slash,
    Backquote => Backquote,

    Numpad0 = 82 => Numpad0,
    Numpad1 => Numpad1,
    Numpad2 => Numpad2,
    Numpad3 => Numpad3,
    Numpad4 => Numpad4,
    Numpad5 => Numpad5,
    Numpad6 => Numpad6,
    Numpad7 => Numpad7,
    Numpad8 => Numpad8,
    Numpad9 => Numpad9,

    NumpadAdd = 92 => NumpadAdd,
    NumpadSubtract => NumpadSubtract,
    NumpadMultiply => NumpadMultiply,
    NumpadDivide => NumpadDivide,
    NumpadDecimal => NumpadDecimal,
    NumpadEnter => NumpadEnter,

    CapsLock = 98 => CapsLock,
    NumLock => NumLock,
    ScrollLock => ScrollLock,
    PrintScreen => PrintScreen,
    Pause => Pause,
}

/// How many keys [`Key`] names, and therefore how much of the bitset is used.
pub const KEY_COUNT: usize = Key::Pause as usize + 1;

impl Key {
    /// The key `name` names, as [`name`](Self::name) says it, or `None`.
    pub fn named(name: &str) -> Option<Self> {
        Self::ALL.iter().copied().find(|key| key.name() == name)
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
    /// hardware. In a fixed step, pixels only when every turn since the step before came in pixels:
    /// a step that saw both has them all in lines.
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
    use bevy_input::mouse::{AccumulatedMouseMotion, AccumulatedMouseScroll};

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
/// cursor in its window, so the same; a game an editor plays in its Game panel only while that
/// panel has them, as the [`actions::InputGate`] says, and nothing of them otherwise - not the keys
/// typed into the editor's fields - its cursor where it is over the game's picture, in the game's
/// logical pixels, read from the window the picture is in. With what is played into the game
/// ([`PlayedInput`]) whatever has them.
pub fn capture_for_game(world: &mut World) -> InputState {
    let mut state = capture_gated(world);
    if let Some(played) = world.get_resource::<PlayedInput>() {
        let played = played.frame;
        let pixels = pixels_per_line(world);
        played.add_to(&mut state, pixels);
    }
    state
}

/// [`capture_for_game`] of the real keyboard and mouse alone, before what is played into the game.
fn capture_gated(world: &mut World) -> InputState {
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

/// [`capture_for_game`] as a fixed step reads it: what went down and up, how far the mouse moved
/// and the wheel turned, since the step before began, instead of this frame; what is held, and
/// where the cursor is, as they are now.
pub fn capture_for_step(world: &mut World) -> InputState {
    let mut state = capture_for_game(world);
    let Some(steps) = world.get_resource::<StepInput>() else {
        return state;
    };
    // The real keyboard and mouse only while the game has them; what is played into it whatever has them.
    let real = if game_has_keyboard(world) { steps.step } else { Happened::default() };
    let seen = &real.with(&steps.played_step);
    state.keys_pressed = seen.keys_pressed;
    state.keys_released = seen.keys_released;
    state.mouse_pressed = seen.mouse_pressed;
    state.mouse_released = seen.mouse_released;
    (state.motion_x, state.motion_y) = (seen.motion[0], seen.motion[1]);
    let (scroll, unit) = seen.scroll.said();
    (state.scroll_x, state.scroll_y, state.scroll_unit) = (scroll.x, scroll.y, unit);
    state
}

/// The keyboard and mouse as fixed steps read them: what happened in the frames since the last step
/// began, and what the step running, or the last one, sees of it.
///
/// A frame may take no step or several, so what a frame says went down - Bevy's `just_pressed` -
/// would be missed by a step taken a frame later, and read twice by two steps in one frame. Kept
/// here instead, gathered each frame after Bevy reads the devices, and handed to a step as it
/// begins: the next step sees none of it again.
#[derive(Resource, Default)]
pub struct StepInput {
    /// Gathered from the frames since the last step began.
    since: Happened,
    /// What the step running, or the last one taken, sees.
    step: Happened,
    /// [`Self::since`] of what was played into the game ([`PlayedInput`]), kept apart: a step reads it
    /// whatever has the real keyboard and mouse.
    played_since: Happened,
    /// [`Self::step`] of what was played into the game.
    played_step: Happened,
}

/// What went down and up, and how far the mouse moved and the wheel turned, over some frames.
#[derive(Clone, Copy, Default)]
struct Happened {
    keys_pressed: [u64; KEY_WORDS],
    keys_released: [u64; KEY_WORDS],
    mouse_pressed: u32,
    mouse_released: u32,
    motion: [f32; 2],
    scroll: Scrolled,
}

impl Happened {
    /// What happened in `self` and in `other` together.
    fn with(mut self, other: &Happened) -> Happened {
        for (into, from) in self.keys_pressed.iter_mut().zip(other.keys_pressed) {
            *into |= from;
        }
        for (into, from) in self.keys_released.iter_mut().zip(other.keys_released) {
            *into |= from;
        }
        self.mouse_pressed |= other.mouse_pressed;
        self.mouse_released |= other.mouse_released;
        self.motion[0] += other.motion[0];
        self.motion[1] += other.motion[1];
        self.scroll = self.scroll.with(&other.scroll);
        self
    }

    /// Adds a frame of what was played into the game.
    fn add_played(&mut self, frame: &Played) {
        for (into, from) in self.keys_pressed.iter_mut().zip(frame.keys_pressed) {
            *into |= from;
        }
        for (into, from) in self.keys_released.iter_mut().zip(frame.keys_released) {
            *into |= from;
        }
        self.mouse_pressed |= frame.mouse_pressed;
        self.mouse_released |= frame.mouse_released;
        self.motion[0] += frame.motion.x;
        self.motion[1] += frame.motion.y;
        if frame.scroll != Vec2::ZERO {
            self.scroll.lines += frame.scroll;
            self.scroll.counted += frame.scroll;
            self.scroll.any_lines = true;
        }
    }
}

/// How far the wheel turned over some frames, kept in the unit each turn came in.
///
/// A step's state says one unit, and the frame a step begins in cannot say it for the frames before:
/// with no turn of its own, Bevy says lines (bevy_input 0.20.1, `src/mouse.rs:348`), and a
/// trackpad's pixels gathered earlier would be read as as many lines.
#[derive(Clone, Copy, Default)]
struct Scrolled {
    /// The turns that came in lines.
    lines: Vec2,
    /// The turns that came in pixels, as Bevy gives them.
    pixels: Vec2,
    /// Every turn counted in lines as the actions count them, for frames that had both.
    counted: Vec2,
    /// Whether any turn came in lines.
    any_lines: bool,
    /// Whether any turn came in pixels.
    any_pixels: bool,
}

impl Scrolled {
    /// Adds a turn of the wheel on a window of `scale` physical pixels to a logical one.
    fn add(&mut self, turn: &MouseWheel, scale: f32, per_line: MouseScrollPixelsPerLine) {
        let delta = Vec2::new(turn.x, turn.y);
        match turn.unit {
            MouseScrollUnit::Line => {
                self.lines += delta;
                self.any_lines = true;
            }
            MouseScrollUnit::Pixel => {
                self.pixels += delta;
                self.any_pixels = true;
            }
        }
        self.counted += actions::lines(turn, scale, per_line);
    }

    /// The turns of `self` and of `other` together.
    fn with(self, other: &Scrolled) -> Scrolled {
        Scrolled {
            lines: self.lines + other.lines,
            pixels: self.pixels + other.pixels,
            counted: self.counted + other.counted,
            any_lines: self.any_lines || other.any_lines,
            any_pixels: self.any_pixels || other.any_pixels,
        }
    }

    /// The turns as a state says them, with [`InputState::scroll_unit`]: in pixels when every one
    /// came in pixels, and otherwise in lines.
    fn said(&self) -> (Vec2, u32) {
        match (self.any_lines, self.any_pixels) {
            (false, true) => (self.pixels, 1),
            (true, true) => (self.counted, 0),
            (_, false) => (self.lines, 0),
        }
    }
}

/// Gathers a frame's keyboard and mouse into what the next step sees: only while the game has them,
/// so a key typed into an editor's field is no press of the game's once its Game panel has the keys.
#[allow(clippy::too_many_arguments, reason = "one parameter for each thing a frame reads")]
fn gather_for_step(
    mut steps: ResMut<StepInput>,
    keys: Option<Res<bevy_input::ButtonInput<bevy_input::keyboard::KeyCode>>>,
    buttons: Option<Res<bevy_input::ButtonInput<bevy_input::mouse::MouseButton>>>,
    motion: Option<Res<bevy_input::mouse::AccumulatedMouseMotion>>,
    wheel: Option<Res<Messages<MouseWheel>>>,
    per_line: Option<Res<MouseScrollPixelsPerLine>>,
    windows: Query<&bevy_window::Window>,
    actions: Option<Res<actions::InputActions>>,
    played: Option<Res<PlayedInput>>,
    mut turns: Local<MessageCursor<MouseWheel>>,
) {
    if let Some(played) = played {
        steps.played_since.add_played(&played.frame);
    }
    if actions.is_some_and(|actions| !actions.gate().keyboard_mouse) {
        // Passed over, so the turns made while the game had no mouse never reach a step later.
        if let Some(wheel) = wheel {
            turns.clear(&wheel);
        }
        return;
    }
    let per_line = per_line.map_or_else(MouseScrollPixelsPerLine::default, |per_line| *per_line);
    let since = &mut steps.since;
    if let Some(wheel) = wheel {
        for turn in turns.read(&wheel) {
            let scale = windows.get(turn.window).map_or(1.0, bevy_window::Window::scale_factor);
            since.scroll.add(turn, scale, per_line);
        }
    }
    if let Some(keys) = keys {
        for key in keys.get_just_pressed().filter_map(|code| Key::from_bevy(*code)) {
            set(&mut since.keys_pressed, key);
        }
        for key in keys.get_just_released().filter_map(|code| Key::from_bevy(*code)) {
            set(&mut since.keys_released, key);
        }
    }
    if let Some(buttons) = buttons {
        since.mouse_pressed |= mouse_bits(buttons.get_just_pressed());
        since.mouse_released |= mouse_bits(buttons.get_just_released());
    }
    if let Some(motion) = motion {
        since.motion[0] += motion.delta.x;
        since.motion[1] += motion.delta.y;
    }
}

impl StepInput {
    /// Hands what was gathered to the step beginning.
    fn begin(&mut self) {
        self.step = core::mem::take(&mut self.since);
        self.played_step = core::mem::take(&mut self.played_since);
    }
}

/// A fixed step begins: what the keyboard, the mouse and each player's actions did in the frames
/// since the last one began becomes what this one reads. Bevy's fixed clock does it in `FixedFirst`;
/// a step no engine's clock takes - a test's, a world's with no frame loop - calls it itself.
pub fn begin_step(world: &mut World) {
    if let Some(mut steps) = world.get_resource_mut::<StepInput>() {
        steps.begin();
    }
    if let Some(mut actions) = world.get_resource_mut::<actions::InputActions>() {
        actions.begin_step();
    }
    if let Some(mut touches) = world.get_resource_mut::<touch::GameTouches>() {
        touches.begin_step();
    }
}

/// [`begin_step`] as Bevy's fixed clock runs it.
fn begin_fixed_step(
    mut steps: ResMut<StepInput>,
    mut actions: ResMut<actions::InputActions>,
    mut touches: ResMut<touch::GameTouches>,
) {
    steps.begin();
    actions.begin_step();
    touches.begin_step();
}

/// Installs Bevy's input and the game's actions ([`actions::install`]), and what fixed steps read of
/// them, into every world.
pub(crate) fn install(app: &mut bevy_app::App) {
    use bevy_ecs::schedule::IntoScheduleConfigs;

    actions::install(app);
    app.init_resource::<StepInput>();
    app.init_resource::<PlayedInput>();
    app.init_resource::<touch::GameTouches>();
    app.init_resource::<rumble::GameRumble>();
    // Before the frame's actions are worked out, and so before all that reads them: it reads what
    // they say of who has the keys, and they say it the same before as after. What was played into
    // the game since the frame before is the frame's before either reads it. The gamepads are sent
    // what the game asked of their motors the frame before, which Bevy plays in this one's PostUpdate
    // (bevy_gilrs 0.20.1, `src/lib.rs:111`): in PostUpdate itself, the rumble would have to be
    // ordered against every exclusive system there.
    app.add_systems(
        bevy_app::PreUpdate,
        (roll_played, gather_for_step, touch::read_touches, rumble::shake_pads)
            .chain()
            .after(bevy_input::InputSystems)
            .before(actions::InputActionSystems),
    );
    app.add_systems(bevy_app::FixedFirst, begin_fixed_step);
}

/// A keyboard and mouse that are not there, which only the game reads: what an editor plays into the
/// game it plays for an AI agent, whatever has the real ones.
///
/// Written between frames, and what is held then read as the next frame begins - by the game's
/// actions ([`actions::InputActions`]), its keyboard and mouse state ([`capture_for_game`]) and its
/// fixed steps' ([`capture_for_step`]) - as a real keyboard's would be, through any gate an editor
/// keeps on the real ones. Never written into Bevy's input, so nothing else in the world reads it: not
/// an editor's own interface and shortcuts, which read the window's keys, nor the game's interface,
/// which Bevy's input drives. A key pressed and let go of between two frames is not seen: a press is
/// held for a frame at least.
#[derive(Resource, Default)]
pub struct PlayedInput {
    /// Keys held, by [`Key`]'s number.
    keys: [u64; KEY_WORDS],
    /// Mouse buttons held; see [`mouse_button`].
    mouse: u32,
    /// How far the mouse moved since the frame began, down positive.
    motion: Vec2,
    /// How far the wheel turned since the frame began, in lines.
    scroll: Vec2,
    /// What the frame reads.
    frame: Played,
}

/// What a frame reads of [`PlayedInput`].
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Played {
    /// Keys held.
    pub keys_held: [u64; KEY_WORDS],
    /// Keys that went down this frame.
    pub keys_pressed: [u64; KEY_WORDS],
    /// Keys that came up this frame.
    pub keys_released: [u64; KEY_WORDS],
    /// Mouse buttons held.
    pub mouse_held: u32,
    /// Mouse buttons that went down this frame.
    pub mouse_pressed: u32,
    /// Mouse buttons that came up this frame.
    pub mouse_released: u32,
    /// How far the mouse moved this frame, down positive.
    pub motion: Vec2,
    /// How far the wheel turned this frame, in lines.
    pub scroll: Vec2,
}

impl PlayedInput {
    /// `key` going down or up.
    pub fn key(&mut self, key: Key, down: bool) {
        let index = key as usize;
        let bit = 1u64 << (index % 64);
        if down {
            self.keys[index / 64] |= bit;
        } else {
            self.keys[index / 64] &= !bit;
        }
    }

    /// A mouse button, one of [`mouse_button`]'s bits, going down or up.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for a number that is not one button's bit.
    pub fn button(&mut self, button: u32, down: bool) -> AbyssResult<()> {
        use mouse_button::{BACK, FORWARD, LEFT, MIDDLE, RIGHT};
        if !matches!(button, LEFT | RIGHT | MIDDLE | BACK | FORWARD) {
            return Err(AbyssError::InvalidInputActions(format!("{button} is no mouse button")));
        }
        if down {
            self.mouse |= button;
        } else {
            self.mouse &= !button;
        }
        Ok(())
    }

    /// The mouse moving by `delta`, down positive as the screen's pixels are.
    pub fn moved(&mut self, delta: Vec2) {
        self.motion += delta;
    }

    /// The wheel turning by `lines`.
    pub fn scrolled(&mut self, lines: Vec2) {
        self.scroll += lines;
    }

    /// Lets go of every key and button held.
    pub fn let_go(&mut self) {
        self.keys = [0; KEY_WORDS];
        self.mouse = 0;
    }

    /// What the frame reads.
    pub fn frame(&self) -> &Played {
        &self.frame
    }

    /// A frame begins: what is held now, what went down and up since the frame before, and how far
    /// the mouse and the wheel went, is what it reads.
    fn roll(&mut self) {
        let was = self.frame;
        let mut frame = Played {
            keys_held: self.keys,
            mouse_held: self.mouse,
            mouse_pressed: self.mouse & !was.mouse_held,
            mouse_released: was.mouse_held & !self.mouse,
            motion: core::mem::take(&mut self.motion),
            scroll: core::mem::take(&mut self.scroll),
            ..Played::default()
        };
        for word in 0..KEY_WORDS {
            frame.keys_pressed[word] = self.keys[word] & !was.keys_held[word];
            frame.keys_released[word] = was.keys_held[word] & !self.keys[word];
        }
        self.frame = frame;
    }
}

impl Played {
    /// Adds what the frame reads to `state`: the wheel's lines as the state counts its turns, in
    /// pixels where they came in pixels, `pixels` to a line.
    fn add_to(&self, state: &mut InputState, pixels: f32) {
        for (into, from) in state.keys_held.iter_mut().zip(self.keys_held) {
            *into |= from;
        }
        for (into, from) in state.keys_pressed.iter_mut().zip(self.keys_pressed) {
            *into |= from;
        }
        for (into, from) in state.keys_released.iter_mut().zip(self.keys_released) {
            *into |= from;
        }
        state.mouse_held |= self.mouse_held;
        state.mouse_pressed |= self.mouse_pressed;
        state.mouse_released |= self.mouse_released;
        state.motion_x += self.motion.x;
        state.motion_y += self.motion.y;
        let scroll = if state.scroll_unit == 1 { self.scroll * pixels } else { self.scroll };
        state.scroll_x += scroll.x;
        state.scroll_y += scroll.y;
    }
}

/// [`PlayedInput::roll`] as each frame begins.
fn roll_played(mut played: ResMut<PlayedInput>) {
    played.roll();
}

/// How many of the pixels the wheel's turns come in make a line, on the primary window: Bevy's ratio,
/// in logical pixels, by the window's scale, as a trackpad's pixels are physical ones (see
/// [`actions::lines`]).
fn pixels_per_line(world: &mut World) -> f32 {
    let per_line = world.get_resource::<MouseScrollPixelsPerLine>().copied().unwrap_or_default();
    let scale = world
        .query_filtered::<&bevy_window::Window, bevy_ecs::prelude::With<bevy_window::PrimaryWindow>>()
        .iter(world)
        .next()
        .map_or(1.0, bevy_window::Window::scale_factor);
    scale * per_line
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

/// The characters someone typed, in the order typed.
///
/// # Why this is not part of [`InputState`]
///
/// A snapshot says what is true now; typing is a sequence of events. Two characters typed
/// between frames are two characters, and a bitset can only say a key is down; at sixty frames
/// a second a fast typist often produces two characters in a frame, and a text field built on the
/// snapshot would drop the second.
///
/// The stream holds a position in Bevy's message buffer and advances past what it hands out, so
/// each character is reported exactly once however often it is read, and a reader that skips a
/// frame gets both frames' characters next time. That has a limit: Bevy double-buffers messages
/// and drops what nobody read within two frames, so a reader idle for three frames loses
/// characters. Reading once a frame, as a frame loop does, never hits it.
///
/// # Control characters are left out
///
/// Enter, Tab and Backspace come through the key path in [`InputState`], where a text field must
/// handle them anyway, since they move a cursor or delete. A platform that also reports them as
/// text (Windows reports Enter as `\r`) would otherwise make a field insert a newline when Enter
/// confirms it. So this carries what can be inserted, and the key path what can be done.
///
/// # A shortcut's letter is left out too
///
/// Windows reports a character for Ctrl+A as well as the keys (the layout's letter, `ф` on a
/// Russian keyboard), and as text it would replace the focused field's selection. So a character
/// that arrives while Ctrl or Super is held, and Alt is not, is not text. Alt is excepted because
/// Windows reports AltGr as Ctrl and Alt together, and AltGr is how half of Europe types `@`, `€`
/// and `ł`.
///
/// What was held is judged from the messages in order, not from the snapshot, which says only
/// what is held at the frame's end; a quick or scripted shortcut goes down and up within one
/// frame, so only the message order records whether Ctrl was down when the letter was typed.
/// Whatever could leave that record wrong across frames (focus leaving with Ctrl held, its
/// release never seen) is corrected after every read from what Bevy says is held, which it clears
/// when focus is lost (bevy_input 0.20.1, `src/keyboard.rs:199`).
///
/// # An input method's text
///
/// What a Japanese, Chinese or Korean input method composes is not typed until it commits it, and
/// then it arrives as one message of the method's own, not as keys (winit 0.30.13,
/// `src/platform_impl/macos/view.rs:393-413`); it is typed here as any text is. What it is still
/// composing is kept per window ([`TextStream::composition`]), for an interface to show at its caret
/// as the platform's own text fields do. Keys and a method's messages are in buffers of their own,
/// so the order between them within a frame is lost: what a method commits comes first, as the key
/// that commits it is the method's, and a key typed after it is the next thing typed.
#[derive(Default)]
pub struct TextStream {
    cursor: bevy_ecs::message::MessageCursor<bevy_input::keyboard::KeyboardInput>,
    methods: bevy_ecs::message::MessageCursor<bevy_window::Ime>,
    characters: Vec<u32>,
    composing: Vec<Composition>,
    held: u8,
}

/// What an input method is composing in a window and has not typed yet: Japanese's kana before they
/// are made kanji, a Korean syllable before it is finished. See [`TextStream`].
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Composition {
    /// The window it is composed in.
    pub window: bevy_ecs::entity::Entity,
    /// What it is so far, never empty.
    pub text: String,
    /// The part of it the method's caret or its selection is on, as byte offsets into `text`; none
    /// where the method shows none.
    pub caret: Option<(usize, usize)>,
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

        // An input method's first; see the type's docs.
        if let Some(methods) = world.get_resource::<bevy_ecs::message::Messages<bevy_window::Ime>>()
        {
            for event in self.methods.read(methods) {
                match event {
                    bevy_window::Ime::Preedit { window, value, cursor } => {
                        Self::compose(&mut self.composing, *window, value, *cursor);
                    }
                    bevy_window::Ime::Commit { window, value } => {
                        Self::compose(&mut self.composing, *window, "", None);
                        self.characters.extend(
                            value
                                .chars()
                                .filter(|character| !is_control(*character))
                                .map(u32::from),
                        );
                    }
                    bevy_window::Ime::Disabled { window } => {
                        Self::compose(&mut self.composing, *window, "", None);
                    }
                    bevy_window::Ime::Enabled { .. } => {}
                }
            }
        }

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

            // A key coming up produces no text. Only a press does, and a repeat is a press -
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

    /// What an input method is composing in `window` as of the last [`read`](Self::read); none
    /// while it composes nothing there.
    pub fn composition(&self, window: bevy_ecs::entity::Entity) -> Option<&Composition> {
        self.composing.iter().find(|composing| composing.window == window)
    }

    /// Keeps `text` as what is composed in `window`, or nothing for an empty one.
    fn compose(
        composing: &mut Vec<Composition>,
        window: bevy_ecs::entity::Entity,
        text: &str,
        caret: Option<(usize, usize)>,
    ) {
        composing.retain(|kept| kept.window != window);
        if !text.is_empty() {
            composing.push(Composition { window, text: text.to_owned(), caret });
        }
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

/// The keys that went down and up since the last read, in order.
///
/// [`InputState`] says which keys changed during a frame, not in what order. Ctrl+A followed by a
/// capital X is Ctrl down, A down, A up, Ctrl up, Shift down, which "Ctrl, A and Shift changed"
/// cannot tell from Ctrl+Shift+A, so at a script's typing speed select-all would be lost. Bevy's
/// keyboard messages are in order, so the order is kept, not reconstructed, with the same cursor
/// arrangement as [`TextStream`]: every event exactly once, however often it is read.
///
/// Left out are keys the engine does not name (see [`Key::from_bevy`]) and repeats: a held key
/// repeating is not a key going down again, and readers that want repeats (a text field, a
/// scrolling list) time them from how long the key has been down.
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

/// The files dragged in from the desktop since the last read, in the order the system reported.
///
/// winit reports a drag as one `HoveredFile` per file when it enters a window, then one
/// `DroppedFile` per file on release, or one `HoveredFileCanceled` when it leaves; Bevy forwards
/// them as [`bevy_window::FileDragAndDrop`] messages (bevy_winit 0.20.1, `src/state.rs:388-398`).
/// None says where over the window: on Windows, winit's drop target receives the pointer and
/// ignores it (winit 0.30.13, `src/platform_impl/windows/drop_handler.rs:83`, `:109` and `:137`).
/// So a reader knows which files are coming, not what they were dropped on.
///
/// A path that is not valid Unicode is skipped: paths cross to C# as UTF-8, and a Windows path
/// can hold a lone surrogate, which a program can put in a file name and nobody can type. Written
/// lossily it would name a nonexistent file, so it is skipped with a warning naming what it can.
/// Same cursor arrangement as [`TextStream`]: every message exactly once, however often read.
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
/// The C0 range and delete. Everything above is text, including the ones that are invisible -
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

    /// What an input method commits is typed, before the keys of the same frame, its control
    /// characters left out; what it is composing is nothing typed, and is kept for its window until
    /// it commits it, clears it or is turned off there, each window's its own.
    #[test]
    fn an_input_methods_commit_is_typed_and_what_it_composes_is_kept_per_window() {
        use bevy_window::Ime;

        let mut world = World::new();
        world.insert_resource(bevy_ecs::message::Messages::<KeyboardInput>::default());
        world.insert_resource(bevy_ecs::message::Messages::<Ime>::default());
        let (main, panel) = (world.spawn_empty().id(), world.spawn_empty().id());
        let method = |world: &mut World, ime: Ime| {
            world.resource_mut::<bevy_ecs::message::Messages<Ime>>().write(ime);
        };
        let mut stream = TextStream::default();

        method(&mut world, Ime::Enabled { window: main });
        method(
            &mut world,
            Ime::Preedit { window: main, value: "にほん".into(), cursor: Some((9, 9)) },
        );
        method(&mut world, Ime::Preedit { window: panel, value: "ni hao".into(), cursor: None });
        assert!(stream.read(&world).is_empty(), "nothing is typed while it composes");
        assert_eq!(
            stream.composition(main),
            Some(&Composition { window: main, text: "にほん".into(), caret: Some((9, 9)) })
        );
        assert_eq!(
            stream.composition(panel).map(|composed| composed.text.as_str()),
            Some("ni hao")
        );

        method(&mut world, Ime::Preedit { window: main, value: String::new(), cursor: None });
        method(&mut world, Ime::Commit { window: main, value: "日本\n".into() });
        write(&mut world, "x", KeyCode::KeyX);
        let typed: Vec<char> =
            stream.read(&world).iter().filter_map(|code| char::from_u32(*code)).collect();
        assert_eq!(typed, vec!['日', '本', 'x']);
        assert_eq!(stream.composition(main), None);
        assert!(stream.composition(panel).is_some(), "another window's is its own");

        method(&mut world, Ime::Disabled { window: panel });
        assert!(stream.read(&world).is_empty());
        assert_eq!(stream.composition(panel), None);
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
