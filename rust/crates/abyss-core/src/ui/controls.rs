//! A document's controls besides its buttons: a toggle, a slider, a scroll view and a text field
//! (Bevy's own, from `bevy_ui_widgets` and `bevy_text`), each reported to the document's class
//! as it changes.
//!
//! # Bevy's, changing themselves
//!
//! Bevy's controls report what they would change to and leave the change to the program
//! (bevy_ui_widgets 0.20.1, `src/lib.rs:13-21`): a pressed checkbox sends `ValueChange<bool>`, a
//! dragged slider `ValueChange<f32>`. Each has a Bevy observer that applies the change
//! (`src/checkbox.rs:280-286`, `src/slider.rs:737-741`), which the engine adds, so a toggle
//! toggles and a slider slides; and the engine reports the same changes to the document's class:
//!
//! - a toggle (Bevy's `Checkbox`, `Checked` while on) sends [`ui_event_kind::TOGGLED`] with one
//!   or zero;
//! - a slider (`Slider`, with its `SliderValue`, `SliderRange` and `SliderStep`, and a
//!   `SliderThumb` under it) sends [`ui_event_kind::CHANGED`] with its value at every step while
//!   dragged, and [`ui_event_kind::CHANGE_ENDED`] once more when released, or for a key. A press
//!   on its track moves the thumb there, and a drag continues from there: the engine starts a
//!   slider's `track_click` at `Snap`, where Bevy's default `Drag` moves the thumb by how far the
//!   pointer goes from wherever it was pressed (`src/slider.rs:60-71`);
//! - a text field (a [`UiTextField`], which the engine gives Bevy's `EditableText` when the
//!   document is shown) sends [`ui_event_kind::TEXT_CHANGED`] as its text changes, and is
//!   submitted by the UI map's Submit (`crate::ui::navigation`). Its caret is drawn in its text's
//!   color, where Bevy draws one only for a field with a `TextCursorStyle` (bevy_text 0.20.1,
//!   `src/cursor.rs:9-42`), and in its own dark gray; its whole text is selected when a key or a
//!   gamepad focuses it, or a click selects nothing, so typing replaces it
//!   (bevy_ui_widgets 0.20.1, `src/text_input.rs:676-713`);
//! - a scroll view is Bevy's `ScrollArea` over a node whose overflow scrolls: the wheel scrolls
//!   it (`src/scrollarea.rs:21-49`), and focus moved inside it is scrolled into view.
//!
//! # The thumb, placed
//!
//! Bevy's slider leaves positioning its thumb to the program (`src/slider.rs:85-91`): the engine
//! sets it at the value's fraction along its parent, as `left` from 0 to 100 percent (or
//! `bottom`, for a vertical slider), so a thumb in a rail as long as the track minus the thumb's
//! own width moves with the value, as in Bevy's own example.
//!
//! [`ui_event_kind::TOGGLED`]: super::document::ui_event_kind::TOGGLED
//! [`ui_event_kind::CHANGED`]: super::document::ui_event_kind::CHANGED
//! [`ui_event_kind::CHANGE_ENDED`]: super::document::ui_event_kind::CHANGE_ENDED
//! [`ui_event_kind::TEXT_CHANGED`]: super::document::ui_event_kind::TEXT_CHANGED

use bevy_app::App;
use bevy_color::{Alpha, Color};
use bevy_ecs::prelude::*;
use bevy_input_focus::FocusLost;
use bevy_input_focus::tab_navigation::TabIndex;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_text::{
    EditableText, EditableTextFilter, FontCx, LayoutCx, TextColor, TextCursorStyle, TextEdit,
    TextEditChange,
};
use bevy_ui::{Node, Val};
use bevy_ui_widgets::{
    Checkbox, ScrollArea, SelectAllOnFocus, Slider, SliderOrientation, SliderRange, SliderStep,
    SliderThumb, SliderValue, TrackClick, ValueChange,
};

use super::document::{DocumentPart, UiEvent, UiEvents, ui_event_kind};
use super::entry::{self as entry};
pub use super::entry::{UiNumberContent, UiTextContent};
use crate::hint::{EntitySlot, Tooltip};
use crate::localization::system::SystemNumbers;
use crate::{AbyssError, AbyssResult};

/// A text field or a number field: what the player types into.
pub(crate) type TypedInto = Or<(With<UiTextField>, With<UiNumberField>)>;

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
    /// What it takes, and the keyboard a phone shows for it.
    #[reflect(@Tooltip("What it takes, and the keyboard a phone shows for it."))]
    pub content: UiTextContent,
    /// Whether it shows a bullet for each character, as a password field does. The game still reads
    /// what was typed.
    #[reflect(@Tooltip("Shows a dot for each character typed. The game still reads the text."))]
    pub password: bool,
}

/// A number field: a number the player types, which the game reads as a number, never as text to
/// parse. It is written as the player's system writes numbers, and is kept in its range as the
/// player finishes with it: Enter, or focus leaving it.
#[derive(Component, Reflect, Clone, Debug, Default, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct UiNumberField {
    /// The number it holds: the one it shows as its document is shown, then each the player types
    /// that is in its range.
    #[reflect(@Tooltip("The number it shows as the document is shown; the player types over it."))]
    pub value: f64,
    /// Whole numbers, or numbers with a fraction.
    #[reflect(@Tooltip("Whole numbers, or numbers with a fraction."))]
    pub content: UiNumberContent,
    /// The smallest number it takes; none for no limit. At zero or above, no minus is typed.
    #[reflect(@Tooltip("The smallest number it takes."))]
    pub min: Option<f64>,
    /// The largest number it takes; none for no limit.
    #[reflect(@Tooltip("The largest number it takes."))]
    pub max: Option<f64>,
}

/// The element that has focus as its document is shown, where the document takes it: what a
/// gamepad presses at once.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiFocusFirst;

/// Where an arrow or a stick goes from an element, to another element of its document, where the
/// guess from where they are drawn is wrong.
///
/// Each names its element by the entity's bits, 0 for the guess, as an entity slot does: a document's
/// file keeps the element's id there, which a load gives the element built for it, so two elements
/// of one name are two, and one renamed is still the one named. A direction to an element of another
/// document, or to none, is the guess.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiNavigation {
    /// Where Up goes: an element, by its bits; 0 for the guess.
    #[reflect(@EntitySlot)]
    pub up: u64,
    /// Where Down goes.
    #[reflect(@EntitySlot)]
    pub down: u64,
    /// Where Left goes.
    #[reflect(@EntitySlot)]
    pub left: u64,
    /// Where Right goes.
    #[reflect(@EntitySlot)]
    pub right: u64,
}

/// The text a text field said the last time it was heard, so a caret moved is no change.
/// Where its caret was too, as byte offsets of its anchor and its end in what its editor shows, so
/// an edit the field does not take puts back both.
///
/// A password field's editor shows only bullets, so this is where its text is: what it holds is
/// worked out from this and the editor after each edit ([`entry::unmasked`]), and text given it
/// whole, by the game's code or a phone's keyboard, waits in `given` to be heard as its text.
#[derive(Component, Clone, Debug, Default)]
pub(crate) struct HeardText {
    text: String,
    selection: (usize, usize),
    given: Option<String>,
}

/// Adds the controls to a world with an interface: Bevy's own made able to be kept in a document,
/// changing themselves, and heard.
pub(crate) fn install(app: &mut App) {
    // Bevy's controls have defaults their reflection does not say (bevy_ui_widgets 0.20.1,
    // `src/checkbox.rs:40-44`, `src/slider.rs:105-145`, `src/scrollarea.rs:20-23`), so neither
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
    app.register_type::<UiNumberField>();
    app.register_type::<UiFocusFirst>();
    app.register_type::<UiNavigation>();
    if !app.world().contains_resource::<SystemNumbers>() {
        app.insert_resource(crate::localization::system::system_numbers());
    }

    app.add_observer(bevy_ui_widgets::checkbox_self_update);
    app.add_observer(bevy_ui_widgets::slider_self_update);
    app.add_observer(heard_toggle);
    app.add_observer(heard_slide);
    app.add_observer(heard_text);
    app.add_observer(finish_on_focus_lost);
    app.add_observer(snap_to_a_press);
    // After what animates a thumb's rail, as the documents are placed (`crate::ui`); a caret after
    // the sheets color its text, which they do before the documents are placed.
    app.add_systems(
        bevy_app::PostUpdate,
        (
            place_thumbs.after(crate::animation::AnimatorsSettled),
            color_carets.after(crate::animation::AnimatorsSettled),
            // Before Bevy applies what is typed, which hears the editor's text changed
            // (bevy_text 0.20.1, `src/lib.rs:139-144`), so a field shows its text as its settings
            // say before it is drawn.
            follow_text_settings
                .after(crate::animation::AnimatorsSettled)
                .before(bevy_text::EditableTextSystems),
            // After a dropdown follows its focus, which takes the world (`super::dropdown`).
            no_copying_passwords
                .after(super::dropdown::follow)
                .after(follow_text_settings)
                .before(bevy_text::EditableTextSystems),
        )
            // Before a panel is made again, which takes the world (`super::panel`).
            .before(super::panel::make)
            .before(bevy_ui::UiSystems::Prepare),
    );
    // After Bevy has scrolled each field to show its caret, both as it is typed into and as its
    // layout is read, which is before anything is drawn (bevy_ui 0.20.1, `src/lib.rs:279-294`).
    app.add_systems(
        bevy_app::PostUpdate,
        one_line_in_the_middle.after(bevy_ui::widget::update_editable_text_layout),
    );
    // After Bevy turns the input method on for the field that has focus, and before it reads what
    // the method composed (bevy_ui_widgets 0.20.1, `src/text_input.rs:773-790`); before a panel is
    // engaged by a key, which reads the whole world. On a phone the input method is what shows the
    // keyboard, so it stays on there.
    #[cfg(not(any(target_os = "android", target_os = "ios")))]
    app.add_systems(
        bevy_app::PreUpdate,
        no_input_method
            .after(bevy_ui_widgets::ImeSystems::ToggleWindowIMEInput)
            .before(bevy_ui_widgets::ImeSystems::HandleEvents)
            .before(super::panel::engage_by_keys),
    );
}

/// Turns the window's input method off while a field that takes no letters has focus - a number
/// field, a Digits or Phone field - so a Chinese or Japanese one composes none into it, as a
/// browser does for a number input. Its digits are typed as keys. A password field has it off too,
/// as the system's own password fields do: what it composes would show before it is hidden.
#[cfg(not(any(target_os = "android", target_os = "ios")))]
fn no_input_method(
    focus: Option<Res<bevy_input_focus::InputFocus>>,
    fields: Query<(Option<&UiTextField>, Has<UiNumberField>)>,
    mut windows: Query<&mut bevy_window::Window, With<bevy_window::PrimaryWindow>>,
) {
    let Some(Ok((text, number))) = focus.and_then(|focus| focus.get()).map(|at| fields.get(at))
    else {
        return;
    };
    let off = number
        || text.is_some_and(|field| {
            field.password || matches!(field.content, UiTextContent::Digits | UiTextContent::Phone)
        });
    if off
        && let Ok(mut window) = windows.single_mut()
        && window.ime_enabled
    {
        window.ime_enabled = false;
    }
}

/// Whether `entity` is an element focus can be on: a button, a toggle, a slider, a text or number
/// field, or a dropdown.
pub(crate) fn focusable(world: &World, entity: Entity) -> bool {
    world.get_entity(entity).is_ok_and(|found| {
        found.contains::<bevy_ui_widgets::Button>()
            || found.contains::<Checkbox>()
            || found.contains::<Slider>()
            || found.contains::<UiTextField>()
            || found.contains::<UiNumberField>()
            || found.contains::<super::dropdown::UiDropdown>()
    })
}

/// What a text or number field takes as a whole, beyond each character its filter lets in.
#[derive(Clone, Copy)]
enum Takes {
    Text(UiTextContent),
    Number(UiNumberContent, bool),
}

impl Takes {
    fn of(text: Option<&UiTextField>, number: Option<&UiNumberField>) -> Option<Self> {
        match (text, number) {
            (Some(field), _) => Some(Self::Text(field.content)),
            (None, Some(field)) => Some(Self::Number(field.content, signed(field))),
            (None, None) => None,
        }
    }

    fn text(self, text: &str) -> bool {
        match self {
            Self::Text(content) => entry::takes_text(content, text),
            Self::Number(content, signed) => entry::takes_number_text(content, signed, text),
        }
    }
}

/// Whether a number field takes a number below zero, and so a minus.
pub(crate) fn signed(field: &UiNumberField) -> bool {
    field.min.is_none_or(|min| min < 0.0)
}

/// `value` as a number field keeps it: whole for an Integer field, and in its range.
fn kept_in(field: &UiNumberField, value: f64) -> f64 {
    let mut kept = match field.content {
        UiNumberContent::Integer => value.trunc(),
        UiNumberContent::Decimal => value,
    };
    // Not `clamp`, which panics where a document says a minimum above its maximum.
    if let Some(min) = field.min {
        kept = kept.max(min);
    }
    if let Some(max) = field.max {
        kept = kept.min(max);
    }
    kept
}

/// Whether a number field takes `value` as it is typed, before it is finished with.
fn in_range(field: &UiNumberField, value: f64) -> bool {
    field.min.is_none_or(|min| value >= min) && field.max.is_none_or(|max| value <= max)
}

/// Readies a document's controls as it is shown: each text or number field given Bevy's editor,
/// starting with its text and refusing what it does not take; and each element focus can be on
/// given a place in the Tab order.
pub(crate) fn prepare(world: &mut World, parts: &[Entity]) {
    let system = world.get_resource::<SystemNumbers>().copied().unwrap_or_default();
    for &part in parts {
        if !world.entity(part).contains::<EditableText>()
            && let Some((text, max_characters, filter)) = field_start(world, part, system)
        {
            let password = world.get::<UiTextField>(part).is_some_and(|field| field.password);
            let mut editable =
                EditableText::new(&if password { entry::masked(&text) } else { text.clone() });
            if max_characters > 0 {
                editable.max_characters = Some(max_characters as usize);
            }
            editable.cursor_width = CARET_WIDTH;
            let caret =
                caret_of(world.get::<TextColor>(part).map_or(Color::WHITE, |color| color.0));
            world.entity_mut(part).insert((
                // What Bevy hands what is typed to (bevy_ui_widgets 0.20.1,
                // `src/text_input.rs:114-130`).
                bevy_ui_widgets::TextInput,
                editable,
                filter,
                HeardText { text, selection: (0, 0), given: None },
                caret,
                SelectAllOnFocus,
            ));
        }
        if focusable(world, part) && !world.entity(part).contains::<TabIndex>() {
            world.entity_mut(part).insert(TabIndex(0));
        }
        if world.entity(part).contains::<Slider>() {
            world.entity_mut(part).insert(SliderThumbPlaced::default());
        }
    }
    super::dropdown::prepare(world, parts);
}

/// What a text or number field starts with as its document is shown: its text, how many characters
/// it takes, and the filter that refuses the rest. None for an element that is neither.
fn field_start(
    world: &mut World,
    part: Entity,
    system: SystemNumbers,
) -> Option<(String, u32, EditableTextFilter)> {
    if let Some(field) = world.get::<UiTextField>(part) {
        return Some((field.value.clone(), field.max_characters, text_filter(field)));
    }
    let field = world.get::<UiNumberField>(part)?.clone();
    let value = if field.value.is_finite() { kept_in(&field, field.value) } else { 0.0 };
    if value != field.value {
        world.get_mut::<UiNumberField>(part)?.value = value;
    }
    let (content, signed) = (field.content, signed(&field));
    let filter = EditableTextFilter::new(move |c| entry::takes_number_char(content, signed, c));
    Some((entry::write_number(content, value, system), 0, filter))
}

/// What a text field refuses as it is typed: what its Content does not take, and in a password
/// field the bullet it shows, which would read as a character it already held.
fn text_filter(field: &UiTextField) -> EditableTextFilter {
    let (content, password) = (field.content, field.password);
    EditableTextFilter::new(move |c| {
        entry::takes_char(content, c) && !(password && c == entry::MASK)
    })
}

/// What a text or number field holds: its editor's text, or a password field's own, which its
/// editor shows as bullets.
pub(crate) fn field_text(found: EntityRef<'_>) -> Option<String> {
    if found.get::<UiTextField>().is_some_and(|field| field.password)
        && let Some(heard) = found.get::<HeardText>()
    {
        return Some(heard.given.clone().unwrap_or_else(|| heard.text.clone()));
    }
    found.get::<EditableText>().map(text_of)
}

/// Has a text field hold `text`, its caret at its end: a password field shows it as bullets.
pub(crate) fn give_field_text(found: &mut EntityWorldMut<'_>, text: &str) {
    let password = found.get::<UiTextField>().is_some_and(|field| field.password);
    if password && let Some(mut heard) = found.get_mut::<HeardText>() {
        heard.given = Some(text.to_owned());
    }
    if let Some(mut editable) = found.get_mut::<EditableText>() {
        set_field_text(
            &mut editable,
            &if password { entry::masked(text) } else { text.to_owned() },
        );
    }
}

/// Has a text field hold `text` with its caret at `selection`, byte offsets in `text`, as a
/// phone's keyboard gives them: a password field shows it as bullets, its caret between the same
/// characters. The Android keyboard's and a browser's, and their tests' anywhere.
#[cfg(any(target_os = "android", target_arch = "wasm32", test))]
pub(crate) fn put_field_text(
    world: &mut World,
    field: Entity,
    text: &str,
    selection: (usize, usize),
) {
    let password = world.get::<UiTextField>(field).is_some_and(|field| field.password);
    let (shown, selection) = if password {
        let at =
            |byte: usize| text[..byte.min(text.len())].chars().count() * entry::MASK.len_utf8();
        (entry::masked(text), (at(selection.0), at(selection.1)))
    } else {
        (text.to_owned(), selection)
    };
    if password && let Some(mut heard) = world.get_mut::<HeardText>(field) {
        heard.given = Some(text.to_owned());
    }
    world.resource_scope(|world, mut fonts: Mut<FontCx>| {
        world.resource_scope(|world, mut layouts: Mut<LayoutCx>| {
            if let Some(mut editable) = world.get_mut::<EditableText>(field) {
                put_text(&mut editable, &shown, selection, (&mut fonts, &mut layouts));
            }
        });
    });
}

/// Where a text field's caret is, as byte offsets in what it holds: a password field's caret is
/// between the same characters of its own text as of the bullets its editor shows. The Android
/// keyboard's and a browser's, and their tests' anywhere.
#[cfg(any(target_os = "android", target_arch = "wasm32", test))]
pub(crate) fn field_selection(found: EntityRef<'_>) -> Option<(usize, usize)> {
    let editable = found.get::<EditableText>()?;
    let (anchor, focus) = selection_of(editable);
    if !found.get::<UiTextField>().is_some_and(|field| field.password) {
        return Some((anchor, focus));
    }
    let text = field_text(found)?;
    let at = |byte: usize| byte_of(&text, byte / entry::MASK.len_utf8());
    Some((at(anchor), at(focus)))
}

/// Whether a text field shows a bullet for each character, as a password field does.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and [`AbyssError::InvalidUiRequest`]
/// for one that is no text field.
pub fn password_of(world: &World, entity: Entity) -> AbyssResult<bool> {
    Ok(text_field_or_refused(world, entity)?.password)
}

/// Has a text field show a bullet for each character, or its text again, as a show-password button
/// does. What it holds stays as it is, and its class hears no change.
///
/// # Errors
///
/// As [`password_of`].
pub fn set_password(world: &mut World, entity: Entity, password: bool) -> AbyssResult<()> {
    if text_field_or_refused(world, entity)?.password != password
        && let Some(mut field) = world.get_mut::<UiTextField>(entity)
    {
        field.password = password;
    }
    Ok(())
}

fn text_field_or_refused(world: &World, entity: Entity) -> AbyssResult<&UiTextField> {
    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    found.get::<UiTextField>().ok_or_else(|| {
        AbyssError::InvalidUiRequest(format!("entity {} is no text field", entity.to_bits()))
    })
}

/// What a value an element holds is: a toggle's, a slider's, a dropdown's or a number field's.
/// `#[repr(u32)]`.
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
    /// A number field: its number.
    Number = 4,
}

/// The value `entity` holds - a toggle's, one or zero, a slider's, a dropdown's picked option's
/// place, or a number field's number - and what holds it.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone.
pub fn value_of(world: &World, entity: Entity) -> AbyssResult<(ValueKind, f64)> {
    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    Ok(if found.contains::<Checkbox>() {
        (ValueKind::Toggle, if found.contains::<bevy_ui::Checked>() { 1.0 } else { 0.0 })
    } else if let Some(value) = found.get::<SliderValue>() {
        (ValueKind::Slider, f64::from(value.0))
    } else if let Some(dropdown) = found.get::<super::dropdown::UiDropdown>() {
        (ValueKind::Dropdown, f64::from(dropdown.picked))
    } else if let Some(field) = found.get::<UiNumberField>() {
        (ValueKind::Number, field.value)
    } else {
        (ValueKind::None, 0.0)
    })
}

/// Sets the value `entity` holds: a toggle on for anything but zero, a slider to `value` kept in
/// its range, a dropdown to its option at `value`'s place, the last where it has fewer, a number
/// field to `value` kept as it keeps one (a value that is no number left out). What its class hears
/// is not told: the code that set it knows. An element with no value is left as it is.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone.
pub fn set_value(world: &mut World, entity: Entity, value: f64) -> AbyssResult<ValueKind> {
    let (kind, _) = value_of(world, entity)?;
    match kind {
        ValueKind::Dropdown => {
            super::dropdown::pick(world, entity, value.round().max(0.0) as u32, false);
        }
        ValueKind::Number if value.is_finite() => show_number(world, entity, value, false),
        ValueKind::Toggle if value != 0.0 => {
            world.entity_mut(entity).insert(bevy_ui::Checked);
        }
        ValueKind::Toggle => {
            world.entity_mut(entity).remove::<bevy_ui::Checked>();
        }
        ValueKind::Slider => {
            let mut found = world.entity_mut(entity);
            let range = found.get::<SliderRange>().copied().unwrap_or_default();
            found.insert(SliderValue(range.clamp(value as f32)));
        }
        ValueKind::Number | ValueKind::None => {}
    }
    Ok(kind)
}

/// Has a number field hold `value`, kept as it keeps one, and say it as the system writes it; its
/// class told where `heard` and the number changed, as it is as the player finishes with it.
fn show_number(world: &mut World, entity: Entity, value: f64, heard: bool) {
    let system = world.get_resource::<SystemNumbers>().copied().unwrap_or_default();
    let Ok(mut found) = world.get_entity_mut(entity) else {
        return;
    };
    let Some(field) = found.get::<UiNumberField>().cloned() else {
        return;
    };
    let number = kept_in(&field, value);
    let text = entry::write_number(field.content, number, system);
    if let Some(mut editable) = found.get_mut::<EditableText>()
        && text_of(&editable) != text
    {
        set_field_text(&mut editable, &text);
    }
    if let Some(mut said) = found.get_mut::<HeardText>() {
        said.text = text;
    }
    if number != field.value {
        if let Some(mut held) = found.get_mut::<UiNumberField>() {
            held.value = number;
        }
        if heard && found.contains::<DocumentPart>() {
            world.resource_mut::<UiEvents>().push(UiEvent {
                entity: entity.to_bits(),
                kind: ui_event_kind::CHANGED,
                value: number as f32,
            });
        }
    }
}

/// Finishes a number field the player is done with: what it says read as a number, or the number
/// it held where it says none (empty, a minus alone), kept in its range and written again as the
/// system writes it, so "007" is 7 and a number below its minimum its minimum.
pub(crate) fn finish_number(world: &mut World, entity: Entity) {
    let Some(field) = world.get::<UiNumberField>(entity).cloned() else {
        return;
    };
    let typed = world
        .get::<EditableText>(entity)
        .and_then(|editable| entry::read_number(field.content, &text_of(editable)));
    show_number(world, entity, typed.unwrap_or(field.value), true);
}

/// Submits a text or number field: a number field finished with first, so what it is submitted
/// with is in its range, then its class told. The UI map's Submit, and a phone keyboard's action
/// key.
pub(crate) fn submit_field(world: &mut World, entity: Entity) {
    finish_number(world, entity);
    if world.get::<DocumentPart>(entity).is_some() {
        world.resource_mut::<UiEvents>().push(UiEvent {
            entity: entity.to_bits(),
            kind: ui_event_kind::SUBMITTED,
            value: 0.0,
        });
        super::sound::play_moment(world, entity, super::sound::Moment::Submit);
    }
}

/// Finishes a number field focus leaves.
fn finish_on_focus_lost(
    lost: On<FocusLost>,
    fields: Query<(), With<UiNumberField>>,
    mut commands: Commands,
) {
    let entity = lost.entity;
    if fields.contains(entity) {
        commands.queue(move |world: &mut World| finish_number(world, entity));
    }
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
    mut commands: Commands,
) {
    if !sliders.contains(change.source) {
        return;
    }
    let entity = change.source.to_bits();
    events.push(UiEvent { entity, kind: ui_event_kind::CHANGED, value: change.value });
    if change.is_final {
        events.push(UiEvent { entity, kind: ui_event_kind::CHANGE_ENDED, value: change.value });
    }
    // Its tick, as the player moves it (`super::sound`).
    let (slider, value) = (change.source, change.value);
    commands.queue(move |world: &mut World| super::sound::slid(world, slider, value));
}

/// Hears a document's text or number field changed: its text, not what else Bevy says the same of
/// - its text all picked as focus comes to it, say (bevy_text 0.20.1, `src/editing.rs:365-377`).
///
/// An edit that leaves the field holding what it does not take, which its filter of one character
/// let through - a minus after a digit, a second separator - is undone, its text and caret put back
/// as they were. A field given such text by the game's code is left alone until it holds what it
/// takes. A number field's separator typed as another (`.` where the system writes `,`) is made the
/// system's, and its class is told of each number in its range typed.
///
/// A password field's editor shows bullets: what it holds is worked out from what it held and the
/// editor's text after the edit, checked as any field's text is, and shown as bullets again before
/// it is drawn.
#[allow(clippy::type_complexity, reason = "a field, as text or as a number")]
fn heard_text(
    change: On<TextEditChange>,
    mut fields: Query<
        (&mut EditableText, &mut HeardText, Option<&UiTextField>, Option<&mut UiNumberField>),
        With<DocumentPart>,
    >,
    (system, mut fonts, mut layouts): (
        Option<Res<SystemNumbers>>,
        ResMut<FontCx>,
        ResMut<LayoutCx>,
    ),
    mut events: ResMut<UiEvents>,
) {
    let entity = change.event_target();
    let Ok((mut editable, mut heard, text_field, mut number_field)) = fields.get_mut(entity) else {
        return;
    };
    let takes = Takes::of(text_field, number_field.as_deref());
    let password = text_field.is_some_and(|field| field.password);
    let shown = text_of(&editable);
    let given = heard.given.take();
    let mut now = if !password {
        shown.clone()
    } else if let Some(given) = given {
        given
    } else {
        let caret = shown[..selection_of(&editable).1.min(shown.len())].chars().count();
        entry::unmasked(&heard.text, &shown, caret)
    };
    if let Some(takes) = takes
        && !takes.text(&now)
        && takes.text(&heard.text)
    {
        let text = if password { entry::masked(&heard.text) } else { heard.text.clone() };
        let selection = heard.selection;
        put_text(&mut editable, &text, selection, (&mut fonts, &mut layouts));
        return;
    }
    if password && shown != entry::masked(&now) {
        // The caret stays between the same characters, each shown now as a bullet.
        let (anchor, focus) = selection_of(&editable);
        let at =
            |byte: usize| shown[..byte.min(shown.len())].chars().count() * entry::MASK.len_utf8();
        let selection = (at(anchor), at(focus));
        put_text(&mut editable, &entry::masked(&now), selection, (&mut fonts, &mut layouts));
    }
    let separator = system.map_or(SystemNumbers::default().separator, |system| system.separator);
    if number_field.is_some()
        && let Some(fixed) = entry::with_separator(&now, separator)
    {
        // The caret stays between the same characters, which can be of other byte lengths now.
        let (anchor, focus) = selection_of(&editable);
        let at = |byte: usize| byte_of(&fixed, now[..byte.min(now.len())].chars().count());
        let selection = (at(anchor), at(focus));
        put_text(&mut editable, &fixed, selection, (&mut fonts, &mut layouts));
        now = fixed;
    }
    heard.selection = selection_of(&editable);
    if now == heard.text {
        return;
    }
    heard.text = now;
    match number_field.as_deref_mut() {
        None => events.push(UiEvent {
            entity: entity.to_bits(),
            kind: ui_event_kind::TEXT_CHANGED,
            value: 0.0,
        }),
        Some(field) => {
            let typed = entry::read_number(field.content, &heard.text)
                .filter(|&number| in_range(field, number) && number != field.value);
            if let Some(number) = typed {
                field.value = number;
                events.push(UiEvent {
                    entity: entity.to_bits(),
                    kind: ui_event_kind::CHANGED,
                    value: number as f32,
                });
            }
        }
    }
}

/// Where a field's caret is: the byte offsets of its anchor and its end, in what it holds with any
/// text an input method is composing.
pub(crate) fn selection_of(editable: &EditableText) -> (usize, usize) {
    let selection = editable.editor.raw_selection();
    (selection.anchor().index(), selection.focus().index())
}

/// The byte offset of the character at `chars` in `text`; its end past the last.
fn byte_of(text: &str, chars: usize) -> usize {
    text.char_indices().nth(chars).map_or(text.len(), |(at, _)| at)
}

/// Has a field say `text`, its caret at `selection`'s byte offsets: what selecting a range asks of
/// Bevy's editor, its layout among it (parley 0.11.1, `src/editing/editor.rs:746-757`).
pub(crate) fn put_text(
    editable: &mut EditableText,
    text: &str,
    selection: (usize, usize),
    (fonts, layouts): (&mut FontCx, &mut LayoutCx),
) {
    editable.editor.set_text(text);
    editable.editor.driver(fonts, &mut layouts.0).select_byte_range(selection.0, selection.1);
}

/// Puts each slider's thumb where its value is along what holds it, held over its sheets as a place
/// the game's code gives an element is (`super::style::hold`): its document's sheet, made after it
/// was first placed - once the fonts it names are read - would put back the `left` it was made
/// with, and the thumb would sit at the start whatever the value.
///
/// A slider of no set orientation runs up where it is laid out taller than wide, and is placed again
/// as it is laid out the other way round, the side it was placed on let go of: the editor's canvas
/// lays a document's copy out once before its sheet styles it, when a slider its sheet sizes is still
/// narrower than its rail is tall, and its thumb stood up off the rail from then on.
#[allow(
    clippy::type_complexity,
    reason = "a slider, read as it changes, is laid out or first shown"
)]
pub(crate) fn place_thumbs(
    mut commands: Commands,
    mut sliders: Query<
        (
            Entity,
            &Slider,
            Ref<SliderValue>,
            &SliderRange,
            Option<&bevy_ui::ComputedNode>,
            &mut SliderThumbPlaced,
        ),
        Or<(Changed<SliderValue>, Added<SliderThumbPlaced>, Changed<bevy_ui::ComputedNode>)>,
    >,
    children: Query<&Children>,
    mut thumbs: Query<&mut Node, With<SliderThumb>>,
) {
    for (slider, held, value, range, computed, mut placed) in &mut sliders {
        let upright = match held.orientation {
            SliderOrientation::Vertical => true,
            SliderOrientation::Horizontal => false,
            SliderOrientation::Auto => computed.is_some_and(|node| node.size().y > node.size().x),
        };
        let turned = placed.upright.is_some_and(|was| was != upright);
        if !value.is_changed() && placed.upright.is_some() && !turned {
            continue;
        }
        placed.upright = Some(upright);

        let along = Val::Percent(range.thumb_position(value.0) * 100.0);
        for below in children.iter_descendants(slider) {
            if let Ok(mut thumb) = thumbs.get_mut(below) {
                let (side, other) = if upright {
                    thumb.bottom = along;
                    ("bottom", "left")
                } else {
                    thumb.left = along;
                    ("left", "bottom")
                };
                if turned {
                    if upright {
                        thumb.left = Val::Auto;
                    } else {
                        thumb.bottom = Val::Auto;
                    }
                }
                commands.queue(move |world: &mut World| {
                    if turned {
                        super::style::release(world, below, &[other]);
                    }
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
/// fifth (bevy_text 0.20.1, `src/editing.rs:141-142`, `:168`), a block four pixels wide at 22.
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

/// Follows a text field's settings changed while it is shown, as by a show-password button or the
/// Inspector: its filter made again for what it takes, and its editor showing bullets or its text
/// as Password says, its caret between the same characters. Neither is a change of its text.
#[allow(clippy::type_complexity, reason = "a field whose settings changed")]
fn follow_text_settings(
    mut commands: Commands,
    mut fields: Query<
        (Entity, &UiTextField, &mut EditableText, &mut HeardText),
        Changed<UiTextField>,
    >,
    (mut fonts, mut layouts): (ResMut<FontCx>, ResMut<LayoutCx>),
) {
    for (entity, field, mut editable, mut heard) in &mut fields {
        commands.entity(entity).insert(text_filter(field));
        let text = heard.given.clone().unwrap_or_else(|| heard.text.clone());
        let shown = text_of(&editable);
        let wanted = if field.password { entry::masked(&text) } else { text.clone() };
        if shown == wanted {
            continue;
        }
        let (anchor, focus) = selection_of(&editable);
        let at = |byte: usize| byte_of(&wanted, shown[..byte.min(shown.len())].chars().count());
        put_text(&mut editable, &wanted, (at(anchor), at(focus)), (&mut fonts, &mut layouts));
        heard.given = Some(text);
    }
}

/// Drops copying and cutting from a password field before Bevy applies them, as a desktop's own
/// password fields ignore them: Cut leaves its text as it is (bevy_text 0.20.1,
/// `src/text_edit.rs:286-300`).
pub(crate) fn no_copying_passwords(mut fields: Query<(&UiTextField, &mut EditableText)>) {
    let clipboard = |edit: &TextEdit| matches!(edit, TextEdit::Copy | TextEdit::Cut);
    for (field, mut editable) in &mut fields {
        if field.password && editable.pending_edits.iter().any(clipboard) {
            editable.pending_edits.retain(|edit| !clipboard(edit));
        }
    }
}

/// Keeps each text or number field's caret in its text's color as a sheet or the game's code
/// changes it.
#[allow(clippy::type_complexity, reason = "a field, read as its color changes")]
fn color_carets(
    mut fields: Query<(&TextColor, &mut TextCursorStyle), (TypedInto, Changed<TextColor>)>,
) {
    for (color, mut caret) in &mut fields {
        caret.set_if_neq(caret_of(color.0));
    }
}

/// Keeps a field's one line in the middle of its box, as a browser keeps an input's, where the line
/// is taller than the box: Bevy scrolls such a line to show its caret, which it centers and then
/// moves to the nearest line's start, up or down by turns, so the text jumps at every key
/// (bevy_text 0.20.1, `src/scroll.rs:121-138`, `:261-266`). A line that fits is not scrolled.
fn one_line_in_the_middle(mut fields: Query<&mut EditableText, TypedInto>) {
    for mut editable in &mut fields {
        if editable.allow_newlines {
            continue;
        }
        let Some(line) = editable.editor.try_layout().map(|layout| layout.height()) else {
            continue;
        };
        let middle = ((line - editable.viewport.size.y) / 2.0).max(0.0);
        if editable.viewport.offset.y != middle {
            editable.viewport.offset.y = middle;
        }
    }
}

/// A slider whose thumb is placed as it is shown, and which way it was: what places it the first
/// time, and again where it is laid out the other way round.
#[derive(Component, Clone, Copy, Debug, Default)]
pub(crate) struct SliderThumbPlaced {
    /// Whether its thumb was placed up it rather than along it; none until it is placed.
    upright: Option<bool>,
}
