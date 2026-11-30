//! iOS's keyboard, of the kind the field that has focus takes; see the module's notes.
//!
//! winit's view of the game takes keys without saying which keyboard it wants; the engine's patch of
//! winit shows the keyboard for a hidden text field of its own instead, of the kind set, with a bar
//! with Done above a pad that has no return key, and tells the keyboard's height as it slides,
//! followed along UIKit's own curve (`rust/patches/README.md`).
//! The return key and Done come as Enter with no key under it ([`super::is_screen_return`]), which
//! submits the field and closes the keyboard, as Android's Done does.

use std::sync::atomic::{AtomicBool, Ordering};

use bevy_ecs::prelude::*;
use bevy_input::keyboard::KeyboardInput;
use bevy_input_focus::InputFocus;
use bevy_picking::events::PointerPress;
use bevy_window::PrimaryWindow;
use winit::platform::ios::{ScreenKeyboard as Shown, WindowExtIOS};

use super::{Keys, ScreenKeyboard, is_screen_return, keys_for};
use crate::ui::controls::{self, TypedInto};

/// The return key or Done pressed for a field: the keyboard is closed as [`keep`] next runs.
static CLOSE: AtomicBool = AtomicBool::new(false);

/// A field pressed while the keyboard was closed: it is shown again as [`keep`] next runs.
static REOPEN: AtomicBool = AtomicBool::new(false);

pub(super) fn install(app: &mut bevy_app::App) {
    // After Bevy turns the input method on or off for what has focus (bevy_ui_widgets 0.20.1,
    // `src/text_input.rs:773-790`), which bevy_winit hands winit, so showing the keyboard, at the
    // end of the frame: the kind is told to the view before.
    app.add_systems(
        bevy_app::PreUpdate,
        (submit_on_return, keep).chain().after(bevy_ui_widgets::ImeSystems::HandleEvents),
    );
    app.add_observer(show_again);
}

/// Submits the field that has focus as the keyboard's return key, or Done, is pressed for it, and
/// has the keyboard closed; it keeps focus, as a field the player closed the keyboard over does.
fn submit_on_return(
    mut keys: MessageReader<KeyboardInput>,
    focus: Option<Res<InputFocus>>,
    fields: Query<(), TypedInto>,
    mut commands: Commands,
) {
    let field = focus.and_then(|focus| focus.get()).filter(|&field| fields.contains(field));
    for input in keys.read() {
        if let Some(field) = field
            && input.state.is_pressed()
            && is_screen_return(input)
        {
            commands.queue(move |world: &mut World| controls::submit_field(world, field));
            CLOSE.store(true, Ordering::Relaxed);
        }
    }
}

/// Tells winit's window the keys the field that has focus takes, closes the keyboard or shows it
/// again as asked, and reads how far up it reaches: on the main thread, as an exclusive system
/// runs, where Bevy keeps winit's windows (bevy_winit 0.20.1, `WINIT_WINDOWS`).
fn keep(world: &mut World, mut told: Local<Option<Keys>>) {
    let Some(primary) = world
        .try_query_filtered::<Entity, With<PrimaryWindow>>()
        .and_then(|mut windows| windows.iter(world).next())
    else {
        return;
    };
    let keys = world
        .get_resource::<InputFocus>()
        .and_then(InputFocus::get)
        .and_then(|field| keys_for(world, field));
    let close = CLOSE.swap(false, Ordering::Relaxed);
    let reopen = REOPEN.swap(false, Ordering::Relaxed);
    let height = bevy_winit::WINIT_WINDOWS.with_borrow(|windows| {
        let window = windows.get_window(primary)?;
        // Before the keyboard is shown for the field, which reads it; one shown already changes.
        if let Some(keys) = keys
            && *told != Some(keys)
        {
            window.set_screen_keyboard(shown(keys));
            *told = Some(keys);
        }
        if close {
            window.set_ime_allowed(false);
        } else if reopen && keys.is_some() {
            window.set_ime_allowed(true);
        }
        Some(window.screen_keyboard_height())
    });
    if let Some(height) = height
        && let Some(mut keyboard) = world.get_resource_mut::<ScreenKeyboard>()
    {
        // In points, which are Bevy's logical pixels on iOS: UIKit's scale is the window's. The
        // patch follows the keyboard's slide along UIKit's own curve, which iOS gives as a duration
        // and a curve rather than as frames.
        keyboard.set_if_neq(ScreenKeyboard {
            bottom: height.now as f32,
            to: height.to as f32,
            progress: height.progress as f32,
        });
    }
}

/// The keyboard the patch of winit shows for keys.
fn shown(keys: Keys) -> Shown {
    match keys {
        Keys::Text => Shown::Text,
        Keys::Digits => Shown::Number,
        Keys::Decimal => Shown::Decimal,
        Keys::Signed => Shown::NumbersAndPunctuation,
        Keys::Phone => Shown::Phone,
        Keys::Email => Shown::Email,
        Keys::Url => Shown::Url,
        Keys::Password => Shown::Password,
        Keys::Pin => Shown::Pin,
    }
}

/// Shows the keyboard again for a field pressed while it is closed, as [`keep`] next runs: one the
/// player closed keeps focus, and Bevy turns the input method on only as focus comes (bevy_winit
/// 0.20.1, `src/system.rs:532-534`).
fn show_again(
    press: On<PointerPress>,
    fields: Query<(), TypedInto>,
    keyboard: Res<ScreenKeyboard>,
) {
    if fields.contains(press.event_target()) && keyboard.bottom <= 0.0 {
        REOPEN.store(true, Ordering::Relaxed);
    }
}
