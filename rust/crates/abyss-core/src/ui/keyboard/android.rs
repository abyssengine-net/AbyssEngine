//! Android's keyboard kept in step with the field that has focus; see the module's notes.
//!
//! The keyboard's text is GameActivity's (`GameTextInput`, androidx.games games-activity 4.4.0),
//! read and written through android-activity (0.6.1, `src/lib.rs:1087-1110`). It is read each
//! frame, and it changed where it says otherwise than it said the frame before: a text the engine
//! gives it may come back as it is, later, or never, so what the engine gave it is no sign the
//! player typed. Its spans count Java's UTF-16 units, as a Java `String`'s indices do.
//!
//! What the activity tells as it happens comes on its UI thread and is kept for the game's next
//! frame (`AbyssActivity.abyssKeyboard` and `abyssEditorAction`,
//! `dotnet/build/android/AbyssActivity.java`): how far up the keyboard reaches, and its action key
//! (Done) pressed, which submits the field and closes the keyboard.

use std::ffi::c_void;
use std::sync::atomic::{AtomicBool, AtomicU32, AtomicU64, Ordering};

use bevy_android::android_activity::input::{
    ImeOptions, InputType, TextInputAction, TextInputState, TextSpan,
};
use bevy_ecs::prelude::*;
use bevy_input_focus::InputFocus;
use bevy_picking::events::PointerPress;
use bevy_text::EditableText;
use bevy_window::{PrimaryWindow, Window};
use jni::{JValue, jni_sig, jni_str};

use super::ScreenKeyboard;
use crate::ui::controls::{
    self, TypedInto, UiNumberContent, UiNumberField, UiTextContent, UiTextField,
};

/// How far up from the bottom of the game's view the keyboard reaches, in its pixels, where it is
/// sliding to and how far along, as the activity last told: kept as one value, so a frame never
/// reads one of them from a newer telling than the others ([`told`]).
static COVERED: AtomicU64 = AtomicU64::new(told(0, 0, 1.0));

/// How far up the keyboard reaches and where it slides to, each in 16 bits, then how far along its
/// slide it is, as one value for [`COVERED`].
const fn told(covered: i32, to: i32, progress: f32) -> u64 {
    (height(covered) << 48) | (height(to) << 32) | progress.to_bits() as u64
}

/// A height in pixels as 16 bits: none below none, and no more than 16 bits hold.
const fn height(pixels: i32) -> u64 {
    if pixels < 0 {
        0
    } else if pixels > 0xFFFF {
        0xFFFF
    } else {
        pixels as u64
    }
}

/// How far up the keyboard reaches now, where it slides to, and how far along: [`told`] undone.
fn heard(covered: u64) -> (f32, f32, f32) {
    ((covered >> 48) as f32, ((covered >> 32) & 0xFFFF) as f32, f32::from_bits(covered as u32))
}

/// How many times the keyboard's action key has been pressed.
static ACTIONS: AtomicU32 = AtomicU32::new(0);

/// A field was pressed while the keyboard was closed, and the keyboard is shown again for it.
static REOPEN: AtomicBool = AtomicBool::new(false);

/// `AbyssActivity.abyssKeyboard`, its static native method: how far up from the bottom of the
/// game's view the keyboard reaches, in its pixels, 0 as it closes; where it is sliding to; and how
/// far along its slide it is, along its own curve, 1 while it is still.
#[unsafe(no_mangle)]
pub extern "system" fn Java_net_abyssengine_AbyssActivity_abyssKeyboard(
    _env: *mut c_void,
    _class: *mut c_void,
    covered: i32,
    to: i32,
    progress: f32,
) {
    COVERED.store(told(covered, to, progress), Ordering::Relaxed);
}

/// `AbyssActivity.abyssEditorAction`, its static native method: the keyboard's action key pressed.
#[unsafe(no_mangle)]
pub extern "system" fn Java_net_abyssengine_AbyssActivity_abyssEditorAction(
    _env: *mut c_void,
    _class: *mut c_void,
    _action: i32,
) {
    ACTIONS.fetch_add(1, Ordering::Relaxed);
}

pub(super) fn install(app: &mut bevy_app::App) {
    app.add_systems(bevy_app::First, measure);
    // After Bevy turns the input method on or off for what has focus, which shows or hides the
    // keyboard (bevy_ui_widgets 0.20.1, `src/text_input.rs:773-790`).
    app.add_systems(bevy_app::PreUpdate, mirror.after(bevy_ui_widgets::ImeSystems::HandleEvents));
    app.add_observer(show_again);
}

/// How far up the keyboard reaches and where it slides to, in logical pixels, and how far along.
fn measure(windows: Query<&Window, With<PrimaryWindow>>, mut keyboard: ResMut<ScreenKeyboard>) {
    let scale = windows.single().map_or(1.0, |window| window.scale_factor()).max(f32::EPSILON);
    let (covered, to, progress) = heard(COVERED.load(Ordering::Relaxed));
    keyboard.set_if_neq(ScreenKeyboard { bottom: covered / scale, to: to / scale, progress });
}

/// What a field or the keyboard says: its text, and its caret's byte offsets, anchor then end.
#[derive(Clone, Debug, PartialEq, Eq)]
struct Said {
    text: String,
    selection: (usize, usize),
}

/// The field the keyboard types into, what the keyboard said the last time it was read, what the
/// field was last made to say, and how many times the action key had been pressed.
#[derive(Default)]
struct Mirror {
    field: Option<Entity>,
    read: Option<Said>,
    told: Option<Said>,
    actions: u32,
}

/// Keeps the keyboard and the field that has focus saying the same; see the module's notes.
fn mirror(world: &mut World, mut mirror: Local<Mirror>) {
    let Some(app) = bevy_android::ANDROID_APP.get() else {
        return;
    };
    let focused = world
        .get_resource::<InputFocus>()
        .and_then(InputFocus::get)
        .filter(|&at| world.get::<EditableText>(at).is_some() && input_type(world, at).is_some());
    let reopen = REOPEN.swap(false, Ordering::Relaxed);
    if focused != mirror.field {
        *mirror = Mirror {
            field: focused,
            read: Some(said_by(&app.text_input_state())),
            told: None,
            actions: ACTIONS.load(Ordering::Relaxed),
        };
        if let Some(field) = focused {
            ask_for(app, world, field);
        }
        tell_field_focused(focused.is_some());
    }
    let Some(field) = focused else {
        return;
    };
    if reopen {
        // A keyboard shown again starts from GameActivity's editor of its own, which has
        // forgotten the field's kind: told it again first, and the field's text with it.
        ask_for(app, world, field);
        mirror.told = None;
        app.show_soft_input(false);
    }

    let actions = ACTIONS.load(Ordering::Relaxed);
    if actions != mirror.actions {
        mirror.actions = actions;
        controls::submit_field(world, field);
        app.hide_soft_input(false);
    }

    let Some(ours) = said_by_field(world, field) else {
        return;
    };
    let theirs = said_by(&app.text_input_state());
    if mirror.read.as_ref() != Some(&theirs) {
        // The player typed: the field says it, where it takes it; what it does not take is put
        // back next frame, as the field then says otherwise than it was made to.
        mirror.read = Some(theirs.clone());
        if theirs != ours && !too_long(world, field, &theirs.text) {
            put(world, field, &theirs);
        }
        mirror.told = Some(theirs);
    } else if mirror.told.as_ref() != Some(&ours) {
        app.set_text_input_state(TextInputState {
            selection: TextSpan {
                start: units_at(&ours.text, ours.selection.0),
                end: units_at(&ours.text, ours.selection.1),
            },
            text: ours.text.clone(),
            compose_region: None,
        });
        mirror.told = Some(ours);
    }
}

/// Tells the activity whether a field has focus, so it goes on describing the field to the input
/// method while the keyboard is hidden. GameActivity describes no field then, and restarts the
/// input as it hides the keyboard, so the keyboard would turn into its letters as it closes and
/// open as them before the field's kind came, moving the documents twice (`AbyssActivity`'s
/// `FieldSurfaceView`).
fn tell_field_focused(focused: bool) {
    let _ = crate::android::with_activity(|env, activity| {
        env.call_method(
            activity,
            jni_str!("abyssFieldFocused"),
            jni_sig!("(Z)V"),
            &[JValue::Bool(focused)],
        )?
        .v()
    });
}

/// Tells the keyboard the kind of keyboard a field asks for, and Done for its action key.
fn ask_for(app: &bevy_android::android_activity::AndroidApp, world: &World, field: Entity) {
    let Some(kind) = input_type(world, field) else {
        return;
    };
    // The action key is the options' lowest bits, as Android's EditorInfo has it; the action
    // passed beside them is GameActivity's `actionId`, a label's, which a keyboard does not show
    // (games-activity 4.4.0, `setImeEditorInfoFields`).
    let done = i32::from(TextInputAction::Done) as u32;
    let options = ImeOptions::from_bits_retain(done)
        | ImeOptions::IME_FLAG_NO_FULLSCREEN
        // IME_FLAG_NO_EXTRACT_UI, as android-activity names it: no editor of the keyboard's own
        // over a game held sideways.
        | ImeOptions::IMG_FLAG_NO_EXTRACT_UI;
    app.set_ime_editor_info(kind, TextInputAction::Done, options);
}

/// The keyboard a field asks for, by what it takes; none for what is no field.
fn input_type(world: &World, field: Entity) -> Option<InputType> {
    if let Some(text) = world.get::<UiTextField>(field) {
        // A password keyboard keeps no suggestions and learns nothing typed. Android has one of
        // digits and one of text, so a password field of any other Content gets the text one.
        if text.password {
            return Some(match text.content {
                UiTextContent::Digits => {
                    InputType::TYPE_CLASS_NUMBER | InputType::TYPE_NUMBER_VARIATION_PASSWORD
                }
                _ => InputType::TYPE_CLASS_TEXT | InputType::TYPE_TEXT_VARIATION_PASSWORD,
            });
        }
        return Some(match text.content {
            UiTextContent::Text => InputType::TYPE_CLASS_TEXT,
            UiTextContent::Digits => InputType::TYPE_CLASS_NUMBER,
            UiTextContent::Phone => InputType::TYPE_CLASS_PHONE,
            UiTextContent::Email => {
                InputType::TYPE_CLASS_TEXT | InputType::TYPE_TEXT_VARIATION_EMAIL_ADDRESS
            }
            UiTextContent::Url => InputType::TYPE_CLASS_TEXT | InputType::TYPE_TEXT_VARIATION_URI,
        });
    }
    let number = world.get::<UiNumberField>(field)?;
    let mut kind = InputType::TYPE_CLASS_NUMBER;
    if controls::signed(number) {
        kind |= InputType::TYPE_NUMBER_FLAG_SIGNED;
    }
    if number.content == UiNumberContent::Decimal {
        kind |= InputType::TYPE_NUMBER_FLAG_DECIMAL;
    }
    Some(kind)
}

/// What the keyboard says, its caret in byte offsets.
fn said_by(state: &TextInputState) -> Said {
    let text = state.text.clone();
    let selection = (bytes_at(&text, state.selection.start), bytes_at(&text, state.selection.end));
    Said { text, selection }
}

/// What a field says now: a password field's own text, not the bullets it shows, as the keyboard
/// edits the text itself.
fn said_by_field(world: &World, field: Entity) -> Option<Said> {
    let found = world.get_entity(field).ok()?;
    Some(Said { text: controls::field_text(found)?, selection: controls::field_selection(found)? })
}

/// Whether `text` is longer than the field takes: what Bevy refuses of a key (bevy_text 0.20.1,
/// `src/text_edit.rs:583-604`), which a text given whole passes by.
fn too_long(world: &World, field: Entity, text: &str) -> bool {
    world
        .get::<EditableText>(field)
        .and_then(|editable| editable.max_characters)
        .is_some_and(|max| text.chars().count() > max)
}

/// Has a field say what the keyboard says, its caret where the keyboard's is.
fn put(world: &mut World, field: Entity, said: &Said) {
    controls::put_field_text(world, field, &said.text, said.selection);
}

/// The byte offset in `text` of what is `units` UTF-16 units in; its end past it.
fn bytes_at(text: &str, units: usize) -> usize {
    let mut counted = 0;
    for (at, c) in text.char_indices() {
        if counted >= units {
            return at;
        }
        counted += c.len_utf16();
    }
    text.len()
}

/// How many UTF-16 units of `text` are before its byte offset `bytes`.
fn units_at(text: &str, bytes: usize) -> usize {
    text.get(..bytes).unwrap_or(text).chars().map(char::len_utf16).sum()
}

/// Shows the keyboard again for a field pressed while it is closed, as [`mirror`] next runs: one
/// the player closed keeps focus, and Bevy turns the input method on only as focus comes
/// (bevy_winit 0.20.1, `src/system.rs:532-534`).
fn show_again(press: On<PointerPress>, fields: Query<(), TypedInto>) {
    if fields.contains(press.event_target()) && heard(COVERED.load(Ordering::Relaxed)).0 == 0.0 {
        REOPEN.store(true, Ordering::Relaxed);
    }
}
