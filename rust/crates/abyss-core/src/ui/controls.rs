//! A document's controls besides its buttons: a toggle, a slider, a scroll view and a text field -
//! Bevy's own, from `bevy_ui_widgets` and `bevy_text` - each heard by the document's class as it
//! changes.
//!
//! # Bevy's, changing themselves
//!
//! Bevy's controls say what they would change to and leave the change to the program (bevy_ui_widgets
//! 0.19.1, `src/lib.rs:13-19`): a checkbox pressed says `ValueChange<bool>`, a slider dragged
//! `ValueChange<f32>`. Each has an observer of Bevy's that makes the change itself
//! (`src/checkbox.rs:274-280`, `src/slider.rs:717-721`), which the engine adds, so a toggle toggles
//! and a slider slides; and it hears the same changes, for the document's class:
//!
//! - a toggle - Bevy's `Checkbox`, `Checked` while it is on - says [`ui_event_kind::TOGGLED`] with
//!   one or zero;
//! - a slider - `Slider`, its `SliderValue`, `SliderRange` and `SliderStep`, a `SliderThumb` under
//!   it - says [`ui_event_kind::CHANGED`] with its value at every step as it is dragged, and
//!   [`ui_event_kind::CHANGE_ENDED`] once more as it is let go of, or for a key. A press on its
//!   track puts the thumb where it was pressed, and a drag goes on from there: the engine starts a
//!   slider's `track_click` at `Snap`, where Bevy's starts at `Drag`, which moves the thumb by how
//!   far the pointer goes from wherever it was pressed (`src/slider.rs:60-71`);
//! - a text field - a [`UiTextField`], which the engine gives Bevy's `EditableText` as the document
//!   is shown - says [`ui_event_kind::TEXT_CHANGED`] as its text changes, and is submitted by the
//!   UI map's Submit (`crate::ui::navigation`). Its caret is drawn in its text's color, which Bevy
//!   draws only for a field given a `TextCursorStyle` (bevy_text 0.19.1, `src/cursor.rs:8-37`), and
//!   in a dark gray of its own; and its text is all picked as a key or a gamepad gives it focus, or
//!   a click that drags out nothing, so what is typed replaces it (`src/text_input.rs:399-436`);
//! - a scroll view is Bevy's `ScrollArea` over a node whose overflow scrolls: the wheel scrolls it
//!   (`src/scrollarea.rs:21-49`), and what is moved to inside it is scrolled into view.
//!
//! # The thumb, placed
//!
//! Bevy's slider leaves where its thumb is drawn to the program (`src/slider.rs:85-91`): the
//! engine puts it at the value's place along what holds it, `left` from zero to a hundred per
//! cent - or `bottom`, for a slider that stands up - so a thumb in a rail as long as the track less
//! the thumb's own width moves with the value, as Bevy's own example has it.
//!
//! [`ui_event_kind::TOGGLED`]: super::document::ui_event_kind::TOGGLED
//! [`ui_event_kind::CHANGED`]: super::document::ui_event_kind::CHANGED
//! [`ui_event_kind::CHANGE_ENDED`]: super::document::ui_event_kind::CHANGE_ENDED
//! [`ui_event_kind::TEXT_CHANGED`]: super::document::ui_event_kind::TEXT_CHANGED

use bevy_app::App;
use bevy_color::{Alpha, Color};
use bevy_ecs::prelude::*;
use bevy_input_focus::tab_navigation::TabIndex;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_text::{EditableText, TextColor, TextCursorStyle, TextEditChange};
use bevy_ui::{Node, Val};
use bevy_ui_widgets::{
    Checkbox, ScrollArea, SelectAllOnFocus, Slider, SliderOrientation, SliderRange, SliderStep,
    SliderThumb, SliderValue, TrackClick, ValueChange,
};

use super::document::{DocumentPart, UiEvent, UiEvents, ui_event_kind};
use crate::hint::Tooltip;
use crate::{AbyssError, AbyssResult};

/// A text field: Bevy's `EditableText`, given to the element as its document is shown, starting
/// with this text. `EditableText` keeps an editor no file can hold, so a document keeps this.
#[derive(Component, Reflect, Clone, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiTextField {
    /// What it says as it is shown.
    #[reflect(@Tooltip("What it says as the document is shown; the player types over it."))]
    pub value: String,
    /// How many characters it takes at most; zero for no end.
    #[reflect(@Tooltip("How many characters it takes at most; zero for as many as are typed."))]
    pub max_characters: u32,
}

/// The element that has focus as its document is shown, where the document takes it: what a
/// gamepad presses at once.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiFocusFirst;

/// Where an arrow or a stick goes from an element, by the names of elements of its document, where
/// the guess from where they are drawn is wrong; empty for the guess.
#[derive(Component, Reflect, Clone, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiNavigation {
    /// Where Up goes: an element's name.
    pub up: String,
    /// Where Down goes.
    pub down: String,
    /// Where Left goes.
    pub left: String,
    /// Where Right goes.
    pub right: String,
}

/// The text a text field said the last time it was heard, so a caret moved is no change.
#[derive(Component, Clone, Debug, Default)]
pub(crate) struct HeardText(String);

/// Adds the controls to a world with an interface: Bevy's own made able to be kept in a document,
/// changing themselves, and heard.
pub(crate) fn install(app: &mut App) {
    // Bevy's controls have defaults their reflection does not say (bevy_ui_widgets 0.19.1,
    // `src/checkbox.rs:34-38`, `src/slider.rs:95-135`, `src/scrollarea.rs:16-19`), so neither
    // could be added from the inspector nor made again by a load, which starts a component from
    // its default.
    app.register_type_data::<Checkbox, ReflectDefault>();
    app.register_type_data::<Slider, ReflectDefault>();
    app.register_type_data::<SliderThumb, ReflectDefault>();
    app.register_type_data::<SliderValue, ReflectDefault>();
    app.register_type_data::<SliderRange, ReflectDefault>();
    app.register_type_data::<SliderStep, ReflectDefault>();
    app.register_type_data::<ScrollArea, ReflectDefault>();
    app.register_type::<UiTextField>();
    app.register_type::<UiFocusFirst>();
    app.register_type::<UiNavigation>();

    app.add_observer(bevy_ui_widgets::checkbox_self_update);
    app.add_observer(bevy_ui_widgets::slider_self_update);
    app.add_observer(heard_toggle);
    app.add_observer(heard_slide);
    app.add_observer(heard_text);
    app.add_observer(snap_to_a_press);
    // After what animates a thumb's rail, as the documents are placed (`crate::ui`); a caret after
    // the sheets color its text, which they do before the documents are placed.
    app.add_systems(
        bevy_app::PostUpdate,
        (
            place_thumbs.after(crate::animation::AnimatorsSettled),
            color_carets.after(crate::animation::AnimatorsSettled),
        )
            // Before a panel is made again, which takes the world (`super::panel`).
            .before(super::panel::make)
            .before(bevy_ui::UiSystems::Prepare),
    );
}

/// Whether `entity` is an element focus can be on: a button, a toggle, a slider, a text field or a
/// dropdown.
pub(crate) fn focusable(world: &World, entity: Entity) -> bool {
    world.get_entity(entity).is_ok_and(|found| {
        found.contains::<bevy_ui_widgets::Button>()
            || found.contains::<Checkbox>()
            || found.contains::<Slider>()
            || found.contains::<UiTextField>()
            || found.contains::<super::dropdown::UiDropdown>()
    })
}

/// Readies a document's controls as it is shown: each text field given Bevy's editor, starting with
/// its text; and each element focus can be on given a place in the Tab order.
pub(crate) fn prepare(world: &mut World, parts: &[Entity]) {
    for &part in parts {
        if let Some(field) = world.get::<UiTextField>(part).cloned()
            && !world.entity(part).contains::<EditableText>()
        {
            let mut editable = EditableText::new(&field.value);
            if field.max_characters > 0 {
                editable.max_characters = Some(field.max_characters as usize);
            }
            editable.cursor_width = CARET_WIDTH;
            let caret =
                caret_of(world.get::<TextColor>(part).map_or(Color::WHITE, |color| color.0));
            world.entity_mut(part).insert((
                // What Bevy hands what is typed to (bevy_ui_widgets 0.20.1, `src/text_input.rs:114-130`).
                bevy_ui_widgets::TextInput,
                editable,
                HeardText(field.value),
                caret,
                SelectAllOnFocus,
            ));
        }
        if focusable(world, part) && !world.entity(part).contains::<TabIndex>() {
            world.entity_mut(part).insert(TabIndex(0));
        }
        if world.entity(part).contains::<Slider>() {
            world.entity_mut(part).insert(SliderThumbPlaced);
        }
    }
    super::dropdown::prepare(world, parts);
}

/// What a value an element holds is: a toggle's, a slider's or a dropdown's. `#[repr(u32)]`.
#[repr(u32)]
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ValueKind {
    /// Neither: no value.
    None = 0,
    /// A toggle: one on, zero off.
    Toggle = 1,
    /// A slider: its value.
    Slider = 2,
    /// A dropdown: the place of its picked option, from zero.
    Dropdown = 3,
}

/// The value `entity` holds - a toggle's, one or zero, a slider's, or a dropdown's picked option's
/// place - and what holds it.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone.
pub fn value_of(world: &World, entity: Entity) -> AbyssResult<(ValueKind, f32)> {
    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    Ok(if found.contains::<Checkbox>() {
        (ValueKind::Toggle, if found.contains::<bevy_ui::Checked>() { 1.0 } else { 0.0 })
    } else if let Some(value) = found.get::<SliderValue>() {
        (ValueKind::Slider, value.0)
    } else if let Some(dropdown) = found.get::<super::dropdown::UiDropdown>() {
        (ValueKind::Dropdown, dropdown.picked as f32)
    } else {
        (ValueKind::None, 0.0)
    })
}

/// Sets the value `entity` holds: a toggle on for anything but zero, a slider to `value` kept in
/// its range, a dropdown to its option at `value`'s place, the last where it has fewer. What its
/// class hears is not told: the code that set it knows. An element with no value is left as it is.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone.
pub fn set_value(world: &mut World, entity: Entity, value: f32) -> AbyssResult<ValueKind> {
    let (kind, _) = value_of(world, entity)?;
    if kind == ValueKind::Dropdown {
        super::dropdown::pick(world, entity, value.round().max(0.0) as u32, false);
        return Ok(kind);
    }
    let mut found = world.entity_mut(entity);
    match kind {
        ValueKind::Toggle if value != 0.0 => {
            found.insert(bevy_ui::Checked);
        }
        ValueKind::Toggle => {
            found.remove::<bevy_ui::Checked>();
        }
        ValueKind::Slider => {
            let range = found.get::<SliderRange>().copied().unwrap_or_default();
            found.insert(SliderValue(range.clamp(value)));
        }
        ValueKind::Dropdown | ValueKind::None => {}
    }
    Ok(kind)
}

/// What a text field says now.
pub(crate) fn text_of(editable: &EditableText) -> String {
    editable.value().to_string()
}

/// Has a text field say `text`, its caret at its end.
pub(crate) fn set_field_text(editable: &mut EditableText, text: &str) {
    editable.editor.set_text(text);
    editable.queue_edit(bevy_text::TextEdit::TextEnd(false));
}

/// Hears a document's toggle turned on or off.
fn heard_toggle(
    change: On<ValueChange<bool>>,
    toggles: Query<(), (With<DocumentPart>, With<Checkbox>)>,
    mut events: ResMut<UiEvents>,
) {
    if toggles.contains(change.source) {
        events.push(UiEvent {
            entity: change.source.to_bits(),
            kind: ui_event_kind::TOGGLED,
            value: if change.value { 1.0 } else { 0.0 },
        });
    }
}

/// Hears a document's slider moved: at every step, and once more as it is let go of.
fn heard_slide(
    change: On<ValueChange<f32>>,
    sliders: Query<(), (With<DocumentPart>, With<Slider>)>,
    mut events: ResMut<UiEvents>,
) {
    if !sliders.contains(change.source) {
        return;
    }
    let entity = change.source.to_bits();
    events.push(UiEvent { entity, kind: ui_event_kind::CHANGED, value: change.value });
    if change.is_final {
        events.push(UiEvent { entity, kind: ui_event_kind::CHANGE_ENDED, value: change.value });
    }
}

/// Hears a document's text field changed: its text, not what else Bevy says the same of - its
/// text all picked as focus comes to it, say (bevy_text 0.19.1, `src/editing.rs:321-333`).
fn heard_text(
    change: On<TextEditChange>,
    mut fields: Query<(&EditableText, &mut HeardText), With<DocumentPart>>,
    mut events: ResMut<UiEvents>,
) {
    let entity = change.event_target();
    let Ok((editable, mut heard)) = fields.get_mut(entity) else {
        return;
    };
    let now = text_of(editable);
    if now != heard.0 {
        heard.0 = now;
        events.push(UiEvent {
            entity: entity.to_bits(),
            kind: ui_event_kind::TEXT_CHANGED,
            value: 0.0,
        });
    }
}

/// Puts each slider's thumb where its value is along what holds it, held over its sheets as a place
/// the game's code gives an element is (`super::style::hold`): its document's sheet, made after it
/// was first placed - once the fonts it names are read - would put back the `left` it was made
/// with, and the thumb would sit at the start whatever the value.
#[allow(clippy::type_complexity, reason = "a slider, read as it changes or is first shown")]
pub(crate) fn place_thumbs(
    mut commands: Commands,
    sliders: Query<
        (Entity, &Slider, &SliderValue, &SliderRange, Option<&bevy_ui::ComputedNode>),
        Or<(Changed<SliderValue>, Added<SliderThumbPlaced>)>,
    >,
    children: Query<&Children>,
    mut thumbs: Query<&mut Node, With<SliderThumb>>,
) {
    for (slider, held, value, range, computed) in &sliders {
        let along = Val::Percent(range.thumb_position(value.0) * 100.0);
        let upright = match held.orientation {
            SliderOrientation::Vertical => true,
            SliderOrientation::Horizontal => false,
            SliderOrientation::Auto => computed.is_some_and(|node| node.size().y > node.size().x),
        };
        for below in children.iter_descendants(slider) {
            if let Ok(mut thumb) = thumbs.get_mut(below) {
                let side = if upright {
                    thumb.bottom = along;
                    "bottom"
                } else {
                    thumb.left = along;
                    "left"
                };
                commands.queue(move |world: &mut World| {
                    super::style::hold(world, below, &[side], true);
                });
            }
        }
    }
}

/// Starts a slider's track clicked at `Snap`; see the module's notes. A slider a file keeps is made
/// with this as it starts and then given what the file says, so one kept at `Drag` stays so.
fn snap_to_a_press(added: On<Add<Slider>>, mut sliders: Query<&mut Slider>) {
    if let Ok(mut slider) = sliders.get_mut(added.entity) {
        slider.track_click = TrackClick::Snap;
    }
}

/// How wide a text field's caret is, by its font's size: a sixteenth, a pixel at 16 px. Bevy's is a
/// fifth (bevy_text 0.20.1, `src/editing.rs:141-142`, `:156`), a block four pixels wide at 22.
const CARET_WIDTH: f32 = 1.0 / 16.0;

/// A text field's caret in `text`'s color, and what is picked of it under that, faint.
fn caret_of(text: Color) -> TextCursorStyle {
    TextCursorStyle {
        color: text,
        selection_color: text.with_alpha(text.alpha() * 0.35),
        unfocused_selection_color: text.with_alpha(text.alpha() * 0.15),
        selected_text_color: None,
        selection_radius: 0.0,
    }
}

/// Keeps each text field's caret in its text's color as a sheet or the game's code changes it.
#[allow(clippy::type_complexity, reason = "a field, read as its color changes")]
fn color_carets(
    mut fields: Query<(&TextColor, &mut TextCursorStyle), (With<UiTextField>, Changed<TextColor>)>,
) {
    for (color, mut caret) in &mut fields {
        caret.set_if_neq(caret_of(color.0));
    }
}

/// A slider whose thumb has been placed once, as it is shown: what places it the first time.
#[derive(Component, Clone, Copy, Debug, Default)]
pub(crate) struct SliderThumbPlaced;
