//! A click is a press and a release inside the same control, wherever in it each lands.
//!
//! Bevy clicks an element only where the pointer is let go of over the very element it was
//! pressed on (bevy_picking 0.20.1, `src/events.rs:1091-1113`), and a control's label, icon or
//! knob is an element of its own over the control. Pressed on a button's label and let go of on
//! the button around it, the button was pressed - its `:active` look and sound - and never
//! clicked. A sheet that grows a button under the pointer as it is hovered or pressed, lifts a
//! card or stretches a switch's knob moves what is under a pointer held still, so a player lost
//! clicks without moving the mouse. A browser clicks the nearest element holding both (UI Events,
//! the `click` event).
//!
//! So the engine keeps, for each press, the controls it came up through - a button, a checkbox, a
//! dropdown's field - and a release that comes up through one of them, where Bevy clicked nothing,
//! clicks it as its own click would: the button activated, the checkbox flipped, the dropdown
//! opened or closed. Where Bevy clicked something, the click is that element's, as its handler took
//! it: an option of a dropdown picked, not its dropdown toggled as well. Pressed on one control and
//! let go of on another, neither is clicked, as in a browser; nor is a dropdown let go of over its
//! own list, whose options are picked by their own clicks.

use bevy_app::App;
use bevy_ecs::entity::EntityHashSet;
use bevy_ecs::prelude::*;
use bevy_picking::events::{PointerClick, PointerDragEnd, PointerPress, PointerRelease};
use bevy_picking::pointer::{PointerButton, PointerId};
use bevy_platform::collections::HashMap;
use bevy_ui::{Checked, InteractionDisabled};
use bevy_ui_widgets::{Activate, ActivateOnPress, Button, Checkbox, ValueChange};

use super::dropdown::{self, UiDropdown, UiDropdownList};

/// A pointer button's press, from its press to its release.
#[derive(Default)]
struct Gesture {
    /// The controls the press came up through.
    controls: EntityHashSet,
    /// Whether Bevy clicked anything as the button was let go of.
    clicked: bool,
    /// Whether the button has been let go of, so its next press is another gesture's. A press comes
    /// up from each element under the pointer, so it is not the first press heard that starts one.
    ended: bool,
}

/// The gesture of each pointer's button.
#[derive(Resource, Default)]
pub(crate) struct Gestures(HashMap<(PointerId, PointerButton), Gesture>);

impl Gestures {
    /// Forgets the controls the primary button's press of `pointer` came up through, so its release
    /// clicks none: a scroll area took the press (`super::drag_scroll`).
    pub(crate) fn forget(&mut self, pointer: PointerId) {
        if let Some(gesture) = self.0.get_mut(&(pointer, PointerButton::Primary)) {
            gesture.controls.clear();
        }
    }
}

/// What a press can click: a button, a checkbox and a dropdown's field.
type Control = Or<(With<Button>, With<Checkbox>, With<UiDropdown>)>;

pub(crate) fn install(app: &mut App) {
    app.init_resource::<Gestures>();
    app.add_observer(pressed);
    app.add_observer(clicked);
    app.add_observer(released);
    app.add_observer(dragged);
}

/// Keeps each control a press comes up through; the first press after a release starts a new
/// gesture, forgetting the last one's.
fn pressed(press: On<PointerPress>, controls: Query<(), Control>, mut gestures: ResMut<Gestures>) {
    let gesture = gestures.0.entry((press.pointer.id, press.button)).or_default();
    if gesture.ended {
        *gesture = Gesture::default();
    }
    if controls.contains(press.entity) {
        gesture.controls.insert(press.entity);
    }
}

/// Ends the gesture of a press dragged off and let go of over nothing, which no release reaches.
fn dragged(end: On<PointerDragEnd>, mut gestures: ResMut<Gestures>) {
    if let Some(gesture) = gestures.0.get_mut(&(end.pointer.id, end.button)) {
        gesture.ended = true;
    }
}

/// Notes that Bevy clicked something, which it says before the release that comes with it.
fn clicked(click: On<PointerClick>, mut gestures: ResMut<Gestures>) {
    if let Some(gesture) = gestures.0.get_mut(&(click.pointer.id, click.button)) {
        gesture.clicked = true;
    }
}

/// Clicks a control the release comes up through where the press came up through it and Bevy
/// clicked nothing; once, however many elements under the pointer the release comes from.
#[allow(
    clippy::type_complexity,
    clippy::too_many_arguments,
    reason = "each kind of control, as its own click reads it"
)]
fn released(
    release: On<PointerRelease>,
    buttons: Query<Has<InteractionDisabled>, (With<Button>, Without<ActivateOnPress>)>,
    checkboxes: Query<
        (Has<InteractionDisabled>, Has<Checked>),
        (With<Checkbox>, Without<ActivateOnPress>),
    >,
    dropdowns: Query<(), (With<UiDropdown>, Without<InteractionDisabled>)>,
    lists: Query<(), With<UiDropdownList>>,
    parents: Query<&ChildOf>,
    mut gestures: ResMut<Gestures>,
    mut commands: Commands,
) {
    let control = release.entity;
    let Some(gesture) = gestures.0.get_mut(&(release.pointer.id, release.button)) else {
        return;
    };
    gesture.ended = true;
    if gesture.clicked || !gesture.controls.remove(&control) {
        return;
    }
    if let Ok(disabled) = buttons.get(control) {
        if !disabled {
            commands.trigger(Activate { entity: control });
        }
    } else if let Ok((disabled, checked)) = checkboxes.get(control) {
        if !disabled {
            commands.trigger(ValueChange { source: control, value: !checked, is_final: true });
        }
    } else if dropdowns.contains(control)
        && release.button == PointerButton::Primary
        && !in_list(release.original_event_target(), control, &lists, &parents)
    {
        commands.queue(move |world: &mut World| dropdown::toggle(world, control));
    }
}

/// Whether `element`, under the dropdown `control`, is in its list rather than its field.
fn in_list(
    element: Entity,
    control: Entity,
    lists: &Query<(), With<UiDropdownList>>,
    parents: &Query<&ChildOf>,
) -> bool {
    let mut at = element;
    while at != control {
        if lists.contains(at) {
            return true;
        }
        let Ok(parent) = parents.get(at) else {
            return false;
        };
        at = parent.parent();
    }
    false
}
