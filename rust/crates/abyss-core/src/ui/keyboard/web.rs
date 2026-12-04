//! A phone's keyboard in a browser, for the field that has focus; see the module's notes.
//!
//! A browser shows its keyboard only for a field of the page's, and a game draws into a canvas, for
//! which winit's input method does nothing (winit 0.30.13, `src/platform_impl/web/window.rs:332-334`).
//! So the page keeps a field of its own, hidden (`abyss-web.js`, the `abyssKeyboard` functions), and
//! this keeps it and the field that has focus saying the same, as Android's keyboard is kept
//! (`android`): what the keyboard changes is given to the field, and what changes the field
//! otherwise is given back to the page's. Its Done submits the field and closes the keyboard.
//!
//! iOS's Safari shows a keyboard only for a field focused as a finger lifts, in the page's own
//! handler of it, and the game hears of the finger at its next frame. So the page is told where the
//! game's fields are on it, and of which kind each is, as they move, and focuses its own as a finger
//! lifts on one; a field focused by the game's code alone opens the keyboard where the browser lets
//! it. How far up the keyboard reaches is how much of the canvas the browser's visual viewport
//! leaves below it.
//!
//! On a touch screen alone ([`UiTouch`]): a desktop's browser types into the canvas, as it does a
//! hardware keyboard's keys.

use bevy_ecs::prelude::*;
use bevy_input_focus::InputFocus;
use bevy_text::EditableText;
use bevy_ui::{ComputedNode, UiGlobalTransform};
use bevy_window::{PrimaryWindow, Window};

use super::{ScreenKeyboard, bytes_at, keys_for, page_rect, units_at};
use crate::ui::controls::{self, TypedInto};
use crate::ui::document::{DocumentPart, DocumentRoot};
use crate::ui::panel::UiPanel;
use crate::ui::style::UiTouch;

/// The page's keyboard, from `abyss-web.js`. A page older than the functions has none: each call
/// fails, and the game types as a desktop's does.
mod page {
    use wasm_bindgen::prelude::{JsValue, wasm_bindgen};

    #[wasm_bindgen]
    extern "C" {
        /// Where the game's fields are on the canvas, four numbers each, and their keys' names,
        /// one a line.
        #[wasm_bindgen(catch, js_name = abyssKeyboardFields)]
        pub fn fields(rects: Vec<f64>, kinds: &str) -> Result<(), JsValue>;
        /// Focuses the page's field for keys of `kind`, saying `text`, its selection in UTF-16 units.
        #[wasm_bindgen(catch, js_name = abyssKeyboardFocus)]
        pub fn focus(kind: &str, text: &str, start: u32, end: u32) -> Result<(), JsValue>;
        /// Lets go of the page's field, which closes the keyboard.
        #[wasm_bindgen(catch, js_name = abyssKeyboardBlur)]
        pub fn blur() -> Result<(), JsValue>;
        /// What the page's field says.
        #[wasm_bindgen(catch, js_name = abyssKeyboardText)]
        pub fn text() -> Result<String, JsValue>;
        /// Its selection's start and end in UTF-16 units, how many times Done was pressed, and how
        /// far up the keyboard reaches over the canvas, in the page's pixels.
        #[wasm_bindgen(catch, js_name = abyssKeyboardState)]
        pub fn state() -> Result<Vec<f64>, JsValue>;
        /// Has the page's field say `text`, its selection in UTF-16 units.
        #[wasm_bindgen(catch, js_name = abyssKeyboardWrite)]
        pub fn write(text: &str, start: u32, end: u32) -> Result<(), JsValue>;
    }
}

pub(super) fn install(app: &mut bevy_app::App) {
    app.add_systems(bevy_app::First, measure);
    // After Bevy moves focus for what was pressed (bevy_ui_widgets 0.20.1, `src/text_input.rs`).
    app.add_systems(bevy_app::PreUpdate, mirror.after(bevy_ui_widgets::ImeSystems::HandleEvents));
    // Once the documents are laid out and moved up above the keyboard (`super::move_up`).
    app.add_systems(bevy_app::PostUpdate, tell_fields.after(bevy_ui::UiSystems::PostLayout));
}

/// How far up the keyboard reaches, in logical pixels, which are the page's: at once, as a browser
/// tells nothing of its slide.
fn measure(touch: Res<UiTouch>, mut keyboard: ResMut<ScreenKeyboard>) {
    if !touch.0 {
        return;
    }
    let covered = page::state().ok().and_then(|state| state.get(3).copied()).unwrap_or(0.0) as f32;
    keyboard.set_if_neq(ScreenKeyboard { bottom: covered, to: covered, progress: 1.0 });
}

/// What a field or the page's says: its text, and its selection's byte offsets, anchor then end.
#[derive(Clone, Debug, PartialEq, Eq)]
struct Said {
    text: String,
    selection: (usize, usize),
}

/// The field the keyboard types into, what the page's said the last time it was read, what the
/// field was last made to say, and how many times Done had been pressed.
#[derive(Default)]
struct Mirror {
    field: Option<Entity>,
    read: Option<Said>,
    told: Option<Said>,
    actions: f64,
}

/// Keeps the page's field and the one that has focus saying the same; see the module's notes.
fn mirror(world: &mut World, mut mirror: Local<Mirror>) {
    if !world.get_resource::<UiTouch>().is_some_and(|touch| touch.0) {
        return;
    }
    let focused = world
        .get_resource::<InputFocus>()
        .and_then(InputFocus::get)
        .filter(|&at| world.get::<EditableText>(at).is_some() && keys_for(world, at).is_some());
    let Ok(state) = page::state() else {
        return;
    };
    let actions = state.get(2).copied().unwrap_or(0.0);
    if focused != mirror.field {
        *mirror = Mirror { field: focused, read: None, told: None, actions };
        match focused.and_then(|field| Some((field, said_by_field(world, field)?))) {
            Some((field, ours)) => {
                let kind = keys_for(world, field).map_or("text", |keys| keys.page_name());
                let (start, end) = units_of(&ours);
                let _ = page::focus(kind, &ours.text, start, end);
                mirror.told = Some(ours);
            }
            None => {
                let _ = page::blur();
            }
        }
        return;
    }
    let Some(field) = focused else {
        return;
    };

    if actions != mirror.actions {
        mirror.actions = actions;
        controls::submit_field(world, field);
        let _ = page::blur();
    }

    let Some(ours) = said_by_field(world, field) else {
        return;
    };
    let Ok(text) = page::text() else {
        return;
    };
    let units = |at: usize| state.get(at).copied().unwrap_or(0.0).max(0.0) as usize;
    let theirs = Said { selection: (bytes_at(&text, units(0)), bytes_at(&text, units(1))), text };
    if mirror.read.as_ref() != Some(&theirs) && mirror.told.as_ref() != Some(&theirs) {
        // The player typed, or moved the page's caret: the field says it, where it takes it; what
        // it does not take is put back next frame, as the field then says otherwise than it was
        // made to.
        mirror.read = Some(theirs.clone());
        if theirs != ours && !too_long(world, field, &theirs.text) {
            controls::put_field_text(world, field, &theirs.text, theirs.selection);
        }
        mirror.told = Some(theirs);
    } else if mirror.told.as_ref() != Some(&ours) {
        let (start, end) = units_of(&ours);
        let _ = page::write(&ours.text, start, end);
        mirror.read = Some(ours.clone());
        mirror.told = Some(ours);
    }
}

/// Where the fields on the screen are and which keys each takes, told to the page as they change,
/// so it focuses its own as a finger lifts on one. Not a world-space panel's, which is drawn on a
/// texture elsewhere than its nodes say.
#[allow(clippy::type_complexity, reason = "what a field's document is drawn on")]
fn tell_fields(
    world: &mut World,
    fields: &mut QueryState<(Entity, &UiGlobalTransform, &ComputedNode, &DocumentPart), TypedInto>,
    mut told: Local<Option<(Vec<f64>, String)>>,
) {
    if !world.get_resource::<UiTouch>().is_some_and(|touch| touch.0) {
        return;
    }
    let scale = world
        .try_query_filtered::<&Window, With<PrimaryWindow>>()
        .and_then(|mut windows| windows.iter(world).next().map(Window::scale_factor))
        .unwrap_or(1.0);
    let mut rects = Vec::new();
    let mut kinds = String::new();
    for (field, transform, node, part) in fields.iter(world) {
        let on_panel = world
            .get::<DocumentRoot>(part.root)
            .is_some_and(|root| world.get::<UiPanel>(root.owner).is_some());
        let Some(keys) = keys_for(world, field).filter(|_| !on_panel && node.size().x > 0.0) else {
            continue;
        };
        rects.extend(page_rect(transform.translation, node.size(), scale));
        kinds.push_str(keys.page_name());
        kinds.push('\n');
    }
    if told.as_ref().is_some_and(|(r, k)| *r == rects && *k == kinds) {
        return;
    }
    let _ = page::fields(rects.clone(), &kinds);
    *told = Some((rects, kinds));
}

/// What a field says now: a password field's own text, not the bullets it shows.
fn said_by_field(world: &World, field: Entity) -> Option<Said> {
    let found = world.get_entity(field).ok()?;
    Some(Said { text: controls::field_text(found)?, selection: controls::field_selection(found)? })
}

/// A field's selection in the UTF-16 units the page counts.
fn units_of(said: &Said) -> (u32, u32) {
    let units = |bytes| u32::try_from(units_at(&said.text, bytes)).unwrap_or(u32::MAX);
    (units(said.selection.0), units(said.selection.1))
}

/// Whether `text` is longer than the field takes: what Bevy refuses of a key (bevy_text 0.20.1,
/// `src/text_edit.rs:583-604`), which a text given whole passes by.
fn too_long(world: &World, field: Entity, text: &str) -> bool {
    world
        .get::<EditableText>(field)
        .and_then(|editable| editable.max_characters)
        .is_some_and(|max| text.chars().count() > max)
}
