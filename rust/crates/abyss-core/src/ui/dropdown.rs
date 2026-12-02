//! A dropdown: a field showing which option is selected, which opens a list of them to pick
//! another from and closes on the pick.
//!
//! # Its parts, the document's own
//!
//! Like a slider's, its parts are elements of the document, styled by its sheets: the field, a
//! [`UiDropdown`], saying which option is selected and where its list opens; a
//! [`UiDropdownLabel`] under it, whose text the engine sets to the selected option's; and a
//! [`UiDropdownList`], hidden until the dropdown opens, holding the [`UiDropdownOption`]s in
//! child order. An option's label is its own text or the first text under it, so each can be
//! localized separately. The value is the selected option's index, from zero, kept as a toggle's
//! or a slider's is (`super::controls::value_of`).
//!
//! # Opening
//!
//! On a computer the list opens under the field, flipped above it where the screen has no room
//! below; on a phone it opens in the middle of the screen over a backdrop that dims the rest, as a
//! browser's `select` does on each ([`UiDropdownOpens`]). The list is drawn over everything, other
//! documents included, and not clipped by a scroll view it is in. It closes on a pick, on a press
//! anywhere else or on the backdrop, on the UI map's Cancel, and when focus leaves it. While open,
//! the dropdown has the class `open`, its list `under` or `centered`, which sheets style by, and
//! the backdrop the class `dropdown-backdrop`; the selected option is `:checked`.
//!
//! # Placed after layout
//!
//! A list is placed where it opens once documents are laid out, by a translation, its drawn
//! position updated in the same frame, as Bevy's popover places one (bevy_ui_widgets 0.20.1,
//! `src/popover.rs:96-305`): the same math, on the engine's own component, since Bevy's `Popover`
//! is reflected and would be saved in the document's file.
//!
//! # Keys, a gamepad and the pointer
//!
//! Submit opens it with focus on the selected option, Up and Down move through the options, Submit
//! picks one and Cancel closes it unchanged (`super::navigation`); while closed, Left and Right
//! step it to the previous or next option. A click on the field opens or closes it, and on an
//! option picks it. Each pick by the player is reported as [`ui_event_kind::CHANGED`] with the
//! option's index; one by game code is not, since the code knows.
//!
//! [`ui_event_kind::CHANGED`]: super::document::ui_event_kind::CHANGED

use bevy_camera::visibility::Visibility;
use bevy_ecs::prelude::*;
use bevy_input_focus::tab_navigation::{TabGroup, TabIndex};
use bevy_input_focus::{FocusCause, InputFocus, InputFocusVisible};
use bevy_math::{Affine2, Rect, Vec2};
use bevy_picking::events::{PointerClick, PointerPress};
use bevy_picking::pointer::PointerButton;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_ui::widget::Text;
use bevy_ui::{
    ComputedNode, ComputedUiRenderTargetInfo, GlobalZIndex, InlineDirection, Node, OverrideClip,
    PositionType, UiGlobalTransform, UiTransform, Val, Val2,
};

use bevy_flair::style::components::{StyleActiveBlocks, StyleData, StyleVars, TypeName};

use super::document::{DocumentPart, UiEvent, UiEvents, ui_event_kind};
use super::style::{StateClasses, UiClasses, set_state_class};
use crate::hint::Tooltip;
use crate::{AbyssError, AbyssResult};

/// A dropdown: the field that says which of its options is picked and opens its list.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiDropdown {
    /// Which option is picked, by its place among them from zero.
    #[reflect(@Tooltip("Which option is picked, by its place among the options from 0."))]
    pub picked: u32,
    /// Where its list opens.
    #[reflect(@Tooltip("Where its list opens: under the field, in the middle of the screen, or as the screen suits, centered on a phone or a tablet."))]
    pub opens: UiDropdownOpens,
}

/// Where a dropdown's list opens.
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Default, Clone)]
pub enum UiDropdownOpens {
    /// In the middle of the screen on a touch screen, else under the field: see
    /// [`UiTouch`](super::style::UiTouch).
    #[default]
    Auto,
    /// Under the field, or above it where the screen has no room below.
    UnderTheField,
    /// In the middle of the screen, over a backdrop.
    Centered,
}

/// A dropdown's list: what opens, holding its options.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiDropdownList;

/// What says a dropdown's picked option: its text is made the option's.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiDropdownLabel;

/// One of a dropdown's options: its words are its own text, or the first text under it.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiDropdownOption;

/// An open dropdown: its list, where it opened, and what the list was before.
#[derive(Component, Clone, Copy, Debug)]
pub(crate) struct DropdownOpen {
    list: Entity,
    centered: bool,
    backdrop: Option<Entity>,
    /// The list's own least width and translation, given back as it closes.
    min_width: Val,
    translation: Val2,
}

/// The backdrop behind a list open in the middle of the screen; a press on it closes the dropdown.
#[derive(Component, Clone, Copy, Debug)]
pub(crate) struct DropdownBackdrop;

/// A dropdown the editor's canvas holds open, to style its list: open with nothing focused, and
/// kept so by neither focus leaving it nor a press elsewhere (`super::canvas`).
#[derive(Component, Clone, Copy, Debug)]
pub(crate) struct HeldOpen;

/// What a dropdown hears from the keys and a gamepad, as the UI map moves them
/// (`super::navigation`).
#[derive(EntityEvent, Clone, Copy, Debug)]
pub(crate) struct DropdownKey {
    /// The dropdown, or the option with focus.
    pub entity: Entity,
    pub key: DropdownKeys,
}

/// What a key does to a dropdown.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum DropdownKeys {
    /// Submit on the dropdown: it opens.
    Open,
    /// Left or Right on the dropdown, closed: the option before or after is picked.
    Step(i32),
    /// Up or Down on an option: focus to the option before or after.
    Move(i32),
    /// Submit on an option: it is picked, and the dropdown closes.
    Pick,
    /// Cancel on an option: the dropdown closes as it was.
    Cancel,
}

/// The order a list open under its field is drawn in, over every document; a backdrop just under
/// it.
const LIST_ORDER: i32 = i32::MAX - 1;
const BACKDROP_ORDER: i32 = i32::MAX - 2;

/// How far below or above its field a list opens, and how near the screen's edge it may go, in
/// logical pixels.
const GAP: f32 = 4.0;
const MARGIN: f32 = 8.0;

/// Adds the dropdown to a world with an interface.
pub(crate) fn install(app: &mut bevy_app::App) {
    app.register_type::<UiDropdown>();
    app.register_type::<UiDropdownOpens>();
    app.register_type::<UiDropdownList>();
    app.register_type::<UiDropdownLabel>();
    app.register_type::<UiDropdownOption>();
    app.register_type_data::<UiDropdownOpens, ReflectDefault>();
    app.add_observer(heard_click);
    app.add_observer(heard_press_elsewhere);
    app.add_observer(heard_key);
}

/// A dropdown's parts: its list, its label, and its options in order.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub(crate) struct Parts {
    pub list: Option<Entity>,
    pub label: Option<Entity>,
    pub options: Vec<Entity>,
}

/// The parts under `dropdown`, in the order they are under it: not inside an option, nor another
/// dropdown.
pub(crate) fn parts(world: &World, dropdown: Entity) -> Parts {
    let mut parts = Parts::default();
    let mut stack: Vec<Entity> = children_of(world, dropdown).into_iter().rev().collect();
    while let Some(at) = stack.pop() {
        let Ok(found) = world.get_entity(at) else {
            continue;
        };
        if found.contains::<UiDropdown>() || found.contains::<DropdownBackdrop>() {
            continue;
        }
        if found.contains::<UiDropdownList>() && parts.list.is_none() {
            parts.list = Some(at);
        }
        if found.contains::<UiDropdownLabel>() && parts.label.is_none() {
            parts.label = Some(at);
        }
        if found.contains::<UiDropdownOption>() {
            parts.options.push(at);
            continue;
        }
        stack.extend(children_of(world, at).into_iter().rev());
    }
    parts
}

fn children_of(world: &World, entity: Entity) -> Vec<Entity> {
    world.get::<Children>(entity).map(|children| children.iter().collect()).unwrap_or_default()
}

/// The dropdown an option, or anything under one, belongs to: the nearest above it.
pub(crate) fn dropdown_of(world: &World, entity: Entity) -> Option<Entity> {
    let mut at = Some(entity);
    for _ in 0..world.entities().len() {
        let entity = at?;
        if world.get::<UiDropdown>(entity).is_some() {
            return Some(entity);
        }
        at = world.get::<ChildOf>(entity).map(ChildOf::parent);
    }
    None
}

/// An option's words: its own text, or the first text under it; nothing where it has none.
pub(crate) fn words_of(world: &World, option: Entity) -> String {
    let mut stack = vec![option];
    while let Some(at) = stack.pop() {
        if let Some(text) = world.get::<Text>(at) {
            return text.0.clone();
        }
        stack.extend(children_of(world, at).into_iter().rev());
    }
    String::new()
}

/// The words of each of `dropdown`'s options, in order.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and [`AbyssError::InvalidUiRequest`]
/// for one that is no dropdown.
pub fn options(world: &World, dropdown: Entity) -> AbyssResult<Vec<String>> {
    dropdown_or_refused(world, dropdown)?;
    Ok(parts(world, dropdown).options.iter().map(|&option| words_of(world, option)).collect())
}

fn dropdown_or_refused(world: &World, dropdown: Entity) -> AbyssResult<()> {
    let found =
        world.get_entity(dropdown).map_err(|_| AbyssError::EntityNotFound(dropdown.to_bits()))?;
    if found.contains::<UiDropdown>() {
        Ok(())
    } else {
        Err(AbyssError::InvalidUiRequest(format!(
            "entity {} is no dropdown, so it has no options and does not open",
            dropdown.to_bits()
        )))
    }
}

/// Gives `dropdown` these options in this order: each it has already says its word, and one more is
/// made for each word past them, a copy of its first option, the rest taken away. Each says what it
/// is given now, its localized text, where it had one, let go of. The option picked is kept where
/// it still is, else the last.
///
/// # Errors
///
/// As [`options`], and [`AbyssError::InvalidUiRequest`] for a dropdown with no list to put them in.
pub fn set_options(world: &mut World, dropdown: Entity, words: &[&str]) -> AbyssResult<()> {
    dropdown_or_refused(world, dropdown)?;
    let parts = parts(world, dropdown);
    let Some(list) = parts.list else {
        return Err(AbyssError::InvalidUiRequest(format!(
            "dropdown {} has no list to put its options in",
            dropdown.to_bits()
        )));
    };
    let open = world.get::<DropdownOpen>(dropdown).is_some();
    let mut options = parts.options;
    for &extra in options.iter().skip(words.len()) {
        world.entity_mut(extra).despawn();
    }
    options.truncate(words.len());

    while options.len() < words.len() {
        let made = match options.first() {
            Some(&first) => world.entity_mut(first).clone_and_spawn_with_opt_out(|builder| {
                builder.linked_cloning(true);
                // What flair keeps of an element it styles is made afresh for the copy, as for
                // any element it meets: copied, its StyleData would say what type the element is
                // as the copy's TypeName says it again, which it refuses (bevy_flair_style 0.8.1,
                // `src/components.rs:383-398`).
                builder.deny::<(
                    bevy_ui::Checked,
                    TabIndex,
                    StyleData,
                    TypeName,
                    StyleVars,
                    StyleActiveBlocks,
                )>();
            }),
            None => world
                .spawn((
                    Node::default(),
                    Text::default(),
                    UiDropdownOption,
                    UiClasses("dropdown-option".to_owned()),
                    ChildOf(list),
                ))
                .id(),
        };
        if let Some(part) = world.get::<DocumentPart>(dropdown).copied() {
            for each in super::document::tree(world, made) {
                world.entity_mut(each).insert(part);
            }
        }
        if open {
            world.entity_mut(made).insert(TabIndex(0));
        }
        options.push(made);
    }

    for (&option, &word) in options.iter().zip(words) {
        say(world, option, word);
    }

    let count = u32::try_from(options.len()).unwrap_or(u32::MAX);
    if let Some(mut held) = world.get_mut::<UiDropdown>(dropdown)
        && count > 0
        && held.picked >= count
    {
        held.picked = count - 1;
    }
    Ok(())
}

/// Has an option say `word`: its own text, or the first under it, its localized text let go of.
fn say(world: &mut World, option: Entity, word: &str) {
    let mut stack = vec![option];
    while let Some(at) = stack.pop() {
        if world.get::<Text>(at).is_some() {
            let mut found = world.entity_mut(at);
            found.remove::<super::localized::LocalizedText>();
            if let Some(mut text) = found.get_mut::<Text>()
                && text.0 != word
            {
                word.clone_into(&mut text.0);
            }
            return;
        }
        stack.extend(children_of(world, at).into_iter().rev());
    }
    world.entity_mut(option).insert(Text::new(word));
}

/// Whether `dropdown`'s list is open.
///
/// # Errors
///
/// As [`options`].
pub fn is_open(world: &World, dropdown: Entity) -> AbyssResult<bool> {
    dropdown_or_refused(world, dropdown)?;
    Ok(world.get::<DropdownOpen>(dropdown).is_some())
}

/// Opens `dropdown`'s list where [`UiDropdown::opens`] says, focus on the picked option, the ring
/// shown where `by_keys`. One open already, or with no list, is left as it is.
///
/// # Errors
///
/// As [`options`].
pub fn open(world: &mut World, dropdown: Entity, by_keys: bool) -> AbyssResult<()> {
    dropdown_or_refused(world, dropdown)?;
    if world.get::<DropdownOpen>(dropdown).is_some() {
        return Ok(());
    }
    let parts = parts(world, dropdown);
    let Some(list) = parts.list else {
        return Ok(());
    };
    let held = world.get::<UiDropdown>(dropdown).copied().unwrap_or_default();
    let centered = match held.opens {
        UiDropdownOpens::Auto => on_touch_screen(world, dropdown),
        UiDropdownOpens::UnderTheField => false,
        UiDropdownOpens::Centered => true,
    };

    // As wide as its field at the least, under it.
    let field_width = world
        .get::<ComputedNode>(dropdown)
        .map(|node| node.size().x * node.inverse_scale_factor)
        .unwrap_or_default();
    let (min_width, translation) = world
        .get::<Node>(list)
        .map(|node| node.min_width)
        .zip(world.get::<UiTransform>(list).map(|transform| transform.translation))
        .unwrap_or((Val::Auto, Val2::ZERO));
    let mut found = world.entity_mut(list);
    found.insert((
        Visibility::Inherited,
        GlobalZIndex(LIST_ORDER),
        OverrideClip,
        TabGroup::modal(),
    ));
    if !centered && let Some(mut node) = found.get_mut::<Node>() {
        node.min_width = Val::Px(field_width);
    }
    set_state_class(world, list, StateClasses::UNDER, !centered);
    set_state_class(world, list, StateClasses::CENTERED, centered);
    for &option in &parts.options {
        world.entity_mut(option).insert(TabIndex(0));
    }

    let backdrop = centered.then(|| {
        let screen = world
            .get::<ComputedUiRenderTargetInfo>(dropdown)
            .map(ComputedUiRenderTargetInfo::logical_size)
            .unwrap_or_default();
        world
            .spawn((
                Node {
                    position_type: PositionType::Absolute,
                    width: Val::Px(screen.x),
                    height: Val::Px(screen.y),
                    ..Node::default()
                },
                UiClasses("dropdown-backdrop".to_owned()),
                DropdownBackdrop,
                GlobalZIndex(BACKDROP_ORDER),
                OverrideClip,
                ChildOf(dropdown),
            ))
            .id()
    });

    set_state_class(world, dropdown, StateClasses::OPEN, true);
    world.entity_mut(dropdown).insert(DropdownOpen {
        list,
        centered,
        backdrop,
        min_width,
        translation,
    });

    let picked = parts.options.get(held.picked as usize).or(parts.options.first()).copied();
    if let Some(option) = picked {
        world.resource_mut::<InputFocus>().set(option, FocusCause::Navigated);
    }
    world.resource_mut::<InputFocusVisible>().0 = by_keys;
    Ok(())
}

/// Whether an open `dropdown` would open elsewhere now: one that opens as the screen suits, open
/// under its field on what is now a touch screen, or centered on what is not.
pub(crate) fn opens_elsewhere(world: &World, dropdown: Entity) -> bool {
    let (Some(open), Some(held)) =
        (world.get::<DropdownOpen>(dropdown), world.get::<UiDropdown>(dropdown))
    else {
        return false;
    };
    held.opens == UiDropdownOpens::Auto && open.centered != on_touch_screen(world, dropdown)
}

/// Whether `entity` is shown as on a touch screen: its document's top has the class `touch`, as
/// [`UiTouch`](crate::ui::UiTouch) gives every shown document's, and the editor's canvas its copy's
/// as it shows a phone.
fn on_touch_screen(world: &World, entity: Entity) -> bool {
    let mut top = entity;
    for _ in 0..world.entities().len() {
        match world.get::<ChildOf>(top) {
            Some(above) => top = above.parent(),
            None => break,
        }
    }
    world
        .get::<StateClasses>(top)
        .is_some_and(|state| super::style::has_state(*state, StateClasses::TOUCH))
}

/// Closes `dropdown`'s list, focus back on the dropdown where `refocus`: as it was picked from or
/// canceled, and not as focus left it for something else.
///
/// # Errors
///
/// As [`options`].
pub fn close(world: &mut World, dropdown: Entity, refocus: bool) -> AbyssResult<()> {
    dropdown_or_refused(world, dropdown)?;
    let Some(open) = world.entity_mut(dropdown).take::<DropdownOpen>() else {
        return Ok(());
    };
    if let Ok(mut list) = world.get_entity_mut(open.list) {
        list.insert(Visibility::Hidden);
        list.remove::<(GlobalZIndex, OverrideClip, TabGroup)>();
        if let Some(mut node) = list.get_mut::<Node>() {
            node.min_width = open.min_width;
        }
        if let Some(mut transform) = list.get_mut::<UiTransform>() {
            transform.translation = open.translation;
        }
        set_state_class(world, open.list, StateClasses::UNDER, false);
        set_state_class(world, open.list, StateClasses::CENTERED, false);
    }
    for option in parts(world, dropdown).options {
        world.entity_mut(option).remove::<TabIndex>();
    }
    if let Some(backdrop) = open.backdrop
        && let Ok(found) = world.get_entity_mut(backdrop)
    {
        found.despawn();
    }
    set_state_class(world, dropdown, StateClasses::OPEN, false);
    if refocus {
        world.resource_mut::<InputFocus>().set(dropdown, FocusCause::Navigated);
    }
    Ok(())
}

/// Picks `dropdown`'s option at `place`, the last where there are fewer: heard as
/// [`ui_event_kind::CHANGED`] where it changed and `heard`, a pick by the player, with its
/// `sound-change` (`super::sound`).
pub(crate) fn pick(world: &mut World, dropdown: Entity, place: u32, heard: bool) {
    let count = u32::try_from(parts(world, dropdown).options.len()).unwrap_or(u32::MAX);
    if count == 0 {
        return;
    }
    let place = place.min(count - 1);
    let Some(mut held) = world.get_mut::<UiDropdown>(dropdown) else {
        return;
    };
    if held.picked == place {
        return;
    }
    held.picked = place;
    if heard && world.get::<DocumentPart>(dropdown).is_some() {
        world.resource_mut::<UiEvents>().push(UiEvent {
            entity: dropdown.to_bits(),
            kind: ui_event_kind::CHANGED,
            value: place as f32,
        });
        super::sound::play_moment(world, dropdown, super::sound::Moment::Change);
    }
}

/// Readies a document's dropdowns as it is shown: each list hidden until its dropdown opens, as its
/// own value, beneath every rule (`super::style::prepare`).
pub(crate) fn prepare(world: &mut World, parts: &[Entity]) {
    for &part in parts {
        if world.get::<UiDropdownList>(part).is_some() {
            world.entity_mut(part).insert(Visibility::Hidden);
        }
    }
}

/// Hears a click of the pointer's primary button on a dropdown, which opens it or closes it; on an
/// option, which picks it; and on a backdrop, which closes its dropdown. What it hears it stops,
/// so a click on an option is not the dropdown's too.
fn heard_click(
    mut click: On<PointerClick>,
    dropdowns: Query<(), (With<UiDropdown>, Without<bevy_ui::InteractionDisabled>)>,
    options: Query<(), With<UiDropdownOption>>,
    backdrops: Query<&ChildOf, With<DropdownBackdrop>>,
    mut commands: Commands,
) {
    if click.button != PointerButton::Primary {
        return;
    }
    let entity = click.entity;
    if options.contains(entity) {
        click.propagate(false);
        commands.queue(move |world: &mut World| pick_option(world, entity));
    } else if let Ok(above) = backdrops.get(entity) {
        click.propagate(false);
        let dropdown = above.parent();
        commands.queue(move |world: &mut World| {
            let _ = close(world, dropdown, true);
        });
    } else if dropdowns.contains(entity) {
        click.propagate(false);
        commands.queue(move |world: &mut World| toggle(world, entity));
    }
}

/// Opens `dropdown` where it is closed, and closes it, focus back on it, where it is open: a click
/// on its field.
pub(crate) fn toggle(world: &mut World, dropdown: Entity) {
    let _ = if world.get::<DropdownOpen>(dropdown).is_some() {
        close(world, dropdown, true)
    } else {
        open(world, dropdown, false)
    };
}

/// Closes each open dropdown a press of the pointer lands outside of - its field, its list and its
/// backdrop are in it - as a modal document keeps focus in itself, and so would keep one open.
fn heard_press_elsewhere(
    press: On<PointerPress>,
    open: Query<Entity, (With<DropdownOpen>, Without<HeldOpen>)>,
    parents: Query<&ChildOf>,
    mut commands: Commands,
) {
    if press.entity != press.original_event_target() || open.is_empty() {
        return;
    }
    let mut inside = Vec::new();
    let mut at = Some(press.entity);
    while let Some(entity) = at {
        if open.contains(entity) {
            inside.push(entity);
        }
        at = parents.get(entity).ok().map(ChildOf::parent);
    }
    for dropdown in &open {
        if !inside.contains(&dropdown) {
            commands.queue(move |world: &mut World| {
                let _ = close(world, dropdown, false);
            });
        }
    }
}

/// Picks `option` and closes its dropdown, focus back on it: a click on an option, or Submit on
/// one.
pub(crate) fn pick_option(world: &mut World, option: Entity) {
    let Some(dropdown) = dropdown_of(world, option) else {
        return;
    };
    if world.get::<DropdownOpen>(dropdown).is_none() {
        return;
    }
    if let Some(place) = parts(world, dropdown).options.iter().position(|&each| each == option) {
        pick(world, dropdown, u32::try_from(place).unwrap_or(u32::MAX), true);
    }
    let _ = close(world, dropdown, true);
}

/// Hears what the keys and a gamepad do to a dropdown (`super::navigation`).
fn heard_key(key: On<DropdownKey>, mut commands: Commands) {
    let (entity, key) = (key.entity, key.key);
    commands.queue(move |world: &mut World| match key {
        DropdownKeys::Open => {
            let _ = open(world, entity, true);
        }
        DropdownKeys::Step(step) => {
            let picked = world.get::<UiDropdown>(entity).map_or(0, |held| held.picked);
            if let Some(place) = picked.checked_add_signed(step) {
                pick(world, entity, place, true);
            }
        }
        DropdownKeys::Move(step) => {
            let Some(dropdown) = dropdown_of(world, entity) else {
                return;
            };
            let options = parts(world, dropdown).options;
            if let Some(at) = options.iter().position(|&each| each == entity)
                && let Some(next) =
                    at.checked_add_signed(step as isize).and_then(|next| options.get(next))
            {
                world.resource_mut::<InputFocus>().set(*next, FocusCause::Navigated);
            }
        }
        DropdownKeys::Pick => pick_option(world, entity),
        DropdownKeys::Cancel => {
            if let Some(dropdown) = dropdown_of(world, entity) {
                let _ = close(world, dropdown, true);
            }
        }
    });
}

/// Keeps each dropdown of a shown document as it is: closed as focus leaves it, focus given back
/// from a closed one's option - as the game had the keyboard back, say - its picked option kept
/// among those it has, its label saying it, and that option alone `:checked`.
pub(crate) fn follow(world: &mut World) {
    let mut dropdowns = world.query_filtered::<Entity, (With<UiDropdown>, With<DocumentPart>)>();
    let dropdowns: Vec<Entity> = dropdowns.iter(world).collect();
    for dropdown in dropdowns {
        let parts = parts(world, dropdown);
        let focus = world.resource::<InputFocus>().get();
        let inside = focus.is_some_and(|focus| focus == dropdown || parts.options.contains(&focus));
        let open = world.get::<DropdownOpen>(dropdown).is_some();
        let held = world.get::<HeldOpen>(dropdown).is_some();
        if open && !inside && !held {
            let _ = close(world, dropdown, false);
        } else if !open && focus.is_some_and(|focus| parts.options.contains(&focus)) {
            world.resource_mut::<InputFocus>().set(dropdown, FocusCause::Navigated);
        }

        let Some(held) = world.get::<UiDropdown>(dropdown).copied() else {
            continue;
        };
        let Some(&picked) = parts.options.get(held.picked as usize).or(parts.options.last()) else {
            continue;
        };
        if let Some(label) = parts.label {
            let words = words_of(world, picked);
            if let Some(mut text) = world.get_mut::<Text>(label)
                && text.0 != words
            {
                text.0 = words;
            }
        }
        for &option in &parts.options {
            let checked = world.get::<bevy_ui::Checked>(option).is_some();
            if option == picked && !checked {
                world.entity_mut(option).insert(bevy_ui::Checked);
            } else if option != picked && checked {
                world.entity_mut(option).remove::<bevy_ui::Checked>();
            }
        }
    }
}

/// Puts each open dropdown's list where it opens, and a centered one's backdrop over the screen:
/// under the field - above it where the screen has no room below - its start at the field's start,
/// kept on the screen, or in the middle of the screen. See the module's notes.
pub(crate) fn place(world: &mut World) {
    let mut open = world.query::<(Entity, &DropdownOpen)>();
    let open: Vec<(Entity, DropdownOpen)> =
        open.iter(world).map(|(entity, open)| (entity, *open)).collect();
    for (dropdown, open) in open {
        let (Some(field), Some(target), Some(global)) = (
            world.get::<ComputedNode>(dropdown),
            world.get::<ComputedUiRenderTargetInfo>(dropdown),
            world.get::<UiGlobalTransform>(dropdown),
        ) else {
            continue;
        };
        let screen = Rect { min: Vec2::ZERO, max: target.logical_size() };
        let field = Rect::from_center_size(
            global.translation * field.inverse_scale_factor,
            field.size() * field.inverse_scale_factor,
        );
        let Some(list) = world.get::<ComputedNode>(open.list) else {
            continue;
        };
        let size = list.size() * list.inverse_scale_factor;

        let rect = if open.centered {
            Rect::from_center_size(screen.center(), size)
        } else {
            let room = screen.inflate(-MARGIN);
            let below = field.max.y + GAP;
            let above = field.min.y - GAP - size.y;
            let top = if below + size.y <= room.max.y
                || field.min.y - room.min.y < room.max.y - field.max.y
            {
                below
            } else {
                above
            };
            let backwards = world
                .get::<Node>(dropdown)
                .is_some_and(|node| node.direction == InlineDirection::Rtl);
            let left = if backwards { field.max.x - size.x } else { field.min.x };
            let left = left.min(room.max.x - size.x).max(room.min.x);
            Rect::from_corners(Vec2::new(left, top), Vec2::new(left, top) + size)
        };
        move_to(world, open.list, rect);

        if let Some(backdrop) = open.backdrop {
            if let Some(mut node) = world.get_mut::<Node>(backdrop) {
                let (width, height) = (Val::Px(screen.width()), Val::Px(screen.height()));
                if node.width != width || node.height != height {
                    node.width = width;
                    node.height = height;
                }
            }
            move_to(world, backdrop, screen);
        }
    }
}

/// Moves what is drawn at `entity` so its box is `rect`, in logical pixels of its screen, by its
/// translation and, for this frame, its drawn place and what is under it: Bevy's popover's
/// arithmetic (bevy_ui_widgets 0.20.1, `src/popover.rs:236-280`).
fn move_to(world: &mut World, entity: Entity, rect: Rect) {
    let Some(parent) = world.get::<ChildOf>(entity).map(ChildOf::parent) else {
        return;
    };
    let Some(parent_matrix) =
        world.get::<UiGlobalTransform>(parent).map(|global| global.affine().matrix2)
    else {
        return;
    };
    if parent_matrix.determinant() == 0.0 {
        return;
    }
    let (Some(computed), Some(target), Some(global)) = (
        world.get::<ComputedNode>(entity).copied(),
        world.get::<ComputedUiRenderTargetInfo>(entity).copied(),
        world.get::<UiGlobalTransform>(entity).copied(),
    ) else {
        return;
    };
    let current = global.translation * computed.inverse_scale_factor;
    let physical = (rect.center() - current) * target.scale_factor();
    // A length in em by the element's font size, in rem by the root's, as Bevy lays them out.
    let em = world.get::<bevy_text::EmSize>(entity).copied().unwrap_or_default();
    let rem = world.get_resource::<bevy_text::RemSize>().copied().unwrap_or_default();
    let mut found = world.entity_mut(entity);
    if let Some(mut node) = found.get_mut::<Node>()
        && node.position_type != PositionType::Absolute
    {
        node.position_type = PositionType::Absolute;
    }
    let Some(mut transform) = found.get_mut::<UiTransform>() else {
        return;
    };
    let resolved = transform.translation.resolve(
        target.scale_factor(),
        computed.size(),
        target.physical_size().as_vec2(),
        em,
        rem,
    );
    let logical = (resolved + parent_matrix.inverse() * physical) / target.scale_factor();
    let wanted = Val2::px(logical.x, logical.y);
    if transform.translation != wanted {
        transform.translation = wanted;
    }
    if physical != Vec2::ZERO {
        if let Some(mut drawn) = world.get_mut::<UiGlobalTransform>(entity) {
            let mut affine = drawn.affine();
            affine.translation += physical;
            *drawn = affine.into();
        }
        for each in super::document::tree(world, entity).into_iter().skip(1) {
            if let Some(mut drawn) = world.get_mut::<UiGlobalTransform>(each) {
                *drawn = (drawn.affine() * Affine2::from_translation(physical)).into();
            }
        }
    }
}

#[cfg(test)]
mod tests;
