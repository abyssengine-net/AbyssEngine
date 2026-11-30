//! A phone's on-screen keyboard: shown for the text or number field that has focus, of the kind
//! its field takes, and the interface moved up above it while it covers that field.
//!
//! # Shown and typed into
//!
//! Bevy turns the window's input method on while a field has focus (bevy_ui_widgets 0.20.1,
//! `src/text_input.rs:624-650`), which on a phone is what shows its keyboard: winit asks Android's
//! GameActivity to show it (winit 0.30.13, `src/platform_impl/android/mod.rs:918-924`). On Android
//! what the keyboard types does not come back as keys: GameActivity's keyboard edits a text of its
//! own, and winit drops the event that says it changed (`:476`). So the engine keeps that text and
//! the field's the same (`android`, built for Android alone): what the keyboard changes is given to
//! the field, and what changes the field otherwise - a hardware keyboard's key, the game's code, an
//! edit the field refuses - is given back to the keyboard, which so sees the field's own text, for
//! its suggestions and its capitals.
//!
//! # Moved up above it
//!
//! While the keyboard covers the field that has focus, what is in every document drawn on the
//! screen is moved up together, just far enough to show the field above it, and back as the
//! keyboard closes or focus leaves. A document's root stays: it is the screen the document is drawn
//! on, as a page's root element is in a browser, whose background covers the whole page, so the
//! root's background still covers what a keyboard split in two leaves uncovered beside it, and
//! nothing is guessed from what an element looks like. It is moved after Bevy lays the interface
//! out, on the transforms Bevy works out again for every node each frame (bevy_ui 0.20.1,
//! `src/layout/mod.rs:215-292`), so a frame never adds to the last one's. Not a world-space panel
//! (`super::panel`), whose texture would not come into view for it, nor a document that follows an
//! entity (`super::follow`), which would leave the entity: a game moves those itself, by
//! [`ScreenKeyboard`].
//!
//! # Kept open
//!
//! A press on nothing that takes focus lets go of it, as Bevy has it (bevy_input_focus 0.20.1,
//! `src/lib.rs:299-312`), which closes a keyboard. On a phone a press on a document keeps a text or
//! number field's focus instead, as a native app keeps its keyboard open, so a finger landing just
//! beside a field does not close it ([`PressKeepsField`]). The keyboard closes with its Done key,
//! the system's Back, a press on another control, or one on the game outside every document.

use bevy_ecs::prelude::*;
use bevy_input_focus::{AcquireFocus, InputFocus};
use bevy_ui::{ComputedNode, UiGlobalTransform};
use bevy_window::{PrimaryWindow, Window};

use super::controls::TypedInto;
use super::document::{DocumentPart, DocumentRoot};
use super::follow::UiFollow;
use super::panel::UiPanel;

#[cfg(target_os = "android")]
mod android;

/// How far up from the bottom of the screen the on-screen keyboard reaches, in logical pixels, as
/// [`crate::display::SafeArea`]'s are: none while none is shown, and where the platform has none.
#[derive(Resource, Clone, Copy, Debug, Default, PartialEq)]
pub struct ScreenKeyboard {
    /// From the bottom edge.
    pub bottom: f32,
}

/// Whether a press on a document where nothing takes focus keeps a text or number field's focus:
/// on a phone, as a native app keeps its keyboard open; on a desktop a click away lets go of it, as
/// a browser does.
#[derive(Resource, Clone, Copy, Debug, PartialEq, Eq)]
pub struct PressKeepsField(pub bool);

#[allow(clippy::derivable_impls, reason = "true on a phone, which a derive would not say")]
impl Default for PressKeepsField {
    fn default() -> Self {
        Self(cfg!(any(target_os = "android", target_os = "ios")))
    }
}

/// How far above the keyboard a field moved up to show it ends, in logical pixels.
const ABOVE: f32 = 12.0;

/// Adds the keyboard to a world with an interface.
pub(crate) fn install(app: &mut bevy_app::App) {
    app.init_resource::<ScreenKeyboard>();
    app.init_resource::<PressKeepsField>();
    app.add_observer(keep_field_on_press);
    // After Bevy lays the interface out, and before it clips what it laid out (bevy_ui 0.20.1,
    // `src/lib.rs:158-205`); after an element is turned about its own origin, which the move
    // carries with the rest (`super::origin`).
    app.add_systems(
        bevy_app::PostUpdate,
        move_up
            .after(bevy_ui::UiSystems::Layout)
            .after(super::origin::shift)
            .before(bevy_ui::UiSystems::PostLayout),
    );
    #[cfg(target_os = "android")]
    android::install(app);
}

/// Moves every document drawn on the screen up as far as the field that has focus needs to show
/// above the keyboard; see the module's notes.
#[allow(clippy::too_many_arguments, reason = "one parameter for each thing moving up reads")]
#[allow(clippy::type_complexity, reason = "what a document's owner keeps where it is")]
pub(crate) fn move_up(
    keyboard: Res<ScreenKeyboard>,
    focus: Option<Res<InputFocus>>,
    fields: Query<(&DocumentPart, &ComputedNode), TypedInto>,
    roots: Query<(Entity, &DocumentRoot)>,
    kept: Query<(), Or<(With<UiPanel>, With<UiFollow>)>>,
    windows: Query<&Window, With<PrimaryWindow>>,
    children: Query<&Children>,
    mut transforms: Query<&mut UiGlobalTransform>,
) {
    if keyboard.bottom <= 0.0 {
        return;
    }
    let Some(field) = focus.and_then(|focus| focus.get()) else {
        return;
    };
    let (Ok((part, node)), Ok(window), Ok(at)) =
        (fields.get(field), windows.single(), transforms.get(field))
    else {
        return;
    };
    if roots.get(part.root).is_ok_and(|(_, shown)| kept.contains(shown.owner)) {
        return;
    }
    let scale = window.scale_factor();
    let keyboard_top = window.physical_height() as f32 - keyboard.bottom * scale;
    let half = node.size().y / 2.0;
    let (top, bottom) = (at.translation.y - half, at.translation.y + half);
    // Not past the top of the screen, for a field taller than the room the keyboard leaves.
    let by = (bottom + ABOVE * scale - keyboard_top).min(top).max(0.0);
    if by <= 0.0 {
        return;
    }
    for (root, shown) in &roots {
        if kept.contains(shown.owner) {
            continue;
        }
        for node in children.iter_descendants(root) {
            if let Ok(mut transform) = transforms.get_mut(node) {
                let mut moved = transform.affine();
                moved.translation.y -= by;
                *transform = moved.into();
            }
        }
    }
}

/// Keeps a text or number field's focus as a press on a document comes up to the document's root
/// with nothing on the way taking focus: from there it would go on to the window, which lets go of
/// focus (bevy_input_focus 0.20.1, `src/lib.rs:299-312`). Where [`PressKeepsField`] says so alone.
fn keep_field_on_press(
    mut press: On<AcquireFocus>,
    kept: Res<PressKeepsField>,
    roots: Query<(), With<DocumentRoot>>,
    focus: Res<InputFocus>,
    fields: Query<(), TypedInto>,
) {
    if kept.0
        && roots.contains(press.focused_entity)
        && focus.get().is_some_and(|field| fields.contains(field))
    {
        press.propagate(false);
    }
}
