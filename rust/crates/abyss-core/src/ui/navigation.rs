//! Moving between a document's elements with keys and a gamepad, pressing them, and modal
//! documents.
//!
//! # The UI map moves focus
//!
//! Bevy moves focus by Tab and by directions computed from where elements are drawn
//! (bevy_input_focus 0.20.1, `src/tab_navigation.rs`; bevy_ui 0.20.1,
//! `src/auto_directional_navigation.rs:107-232`), and lets a focused control handle its own keys
//! (Enter and Space press a button, the arrows move a slider), but reads no gamepad and moves
//! focus by no arrow key (bevy_input_focus 0.20.1, `src/lib.rs:342-360`). The engine moves it
//! with the Input System's UI map instead (`crate::input::actions`): Navigate goes to the element
//! in that direction, or the one an element names for it ([`UiNavigation`]); Submit presses what
//! has focus; and Cancel goes to a modal document. So a gamepad's stick and South button work a
//! menu like the arrows and Enter, and rebinding the map rebinds the menus. Keys a control handles
//! itself stay with it: Enter on a button, the arrows on a slider and every key on a text field go
//! to the control, not also to Navigate and Submit. While a text field has focus, the keyboard
//! belongs to the UI map alone, so typing into it reaches none of the game's other maps
//! ([`give_keys_to_field`]).
//!
//! # Modal
//!
//! A document whose UI Document has Modal ticked holds what is under it while it is the topmost
//! modal one: focus stays inside it, as Bevy's modal tab group keeps Tab
//! (`src/tab_navigation.rs:273-300`), and so do its arrows and stick; what is under it cannot be
//! picked; the UI map is on and the game's other maps are off until it goes, so the game does not
//! move behind its pause menu; and the UI map's Cancel goes to the document. Bevy's modal group
//! keeps neither clicks nor directions in, and directions ignore what is drawn above what
//! (`src/auto_directional_navigation.rs:53-78`), which is why the engine handles the rest.
//!
//! # Focus first
//!
//! A modal document, and one with an element ticked [`UiFocusFirst`], focuses that element, or
//! its first focusable one, when shown, so a gamepad can press it at once. The focus ring shows
//! where a gamepad was used last, as `:focus-visible` defines it: when it showed as the document
//! appeared (a menu opened from a menu by keys), and once a key or a stick moves focus.
//!
//! # A panel in the world
//!
//! A document on a panel takes no focus when shown, and a direction or Tab with nothing focused
//! goes to the screen's documents; an engaged panel holds keys and a gamepad like a modal
//! document, within its own elements, until it is released (`super::panel`).
//!
//! [`UiNavigation`]: super::controls::UiNavigation
//! [`UiFocusFirst`]: super::controls::UiFocusFirst

use bevy_camera::visibility::InheritedVisibility;
use bevy_ecs::prelude::*;
use bevy_input::ButtonInput;
use bevy_input::keyboard::{KeyCode, KeyboardInput};
use bevy_input_focus::directional_navigation::{
    DirectionalNavigationError, DirectionalNavigationMap, FocusableArea,
};
use bevy_input_focus::navigator::find_best_candidate;
use bevy_input_focus::tab_navigation::{NavAction, TabGroup, TabNavigation};
use bevy_input_focus::{FocusCause, FocusGained, FocusedInput, InputFocus, InputFocusVisible};
use bevy_math::{CompassOctant, Rect, Vec2};
use bevy_picking::Pickable;
use bevy_time::{Real, Time};
use bevy_ui::auto_directional_navigation::{AutoDirectionalNavigation, AutoDirectionalNavigator};
use bevy_ui::{CalculatedClip, ComputedNode, ComputedUiTargetCamera, UiGlobalTransform};
use bevy_ui_widgets::{
    Button, Checkbox, ScrollArea, ScrollIntoView, SetSliderValue, Slider, SliderValueChange,
    ToggleChecked,
};

use super::controls::{
    TypedInto, UiFocusFirst, UiNavigation, UiNumberField, UiTextField, focusable,
};
use super::document::{DocumentPart, DocumentRoot, UiDocument, UiEvent, UiEvents, ui_event_kind};
use super::dropdown::{DropdownKey, DropdownKeys, UiDropdown, UiDropdownOption};
use crate::input::actions::{InputActions, action_flags, device_kind};

/// The map whose actions move focus and press, as the Input System names it.
pub const UI_MAP: &str = "UI";

/// How far a stick goes before it is a direction.
const NAVIGATE_POINT: f32 = 0.5;

/// How long a direction is held before it moves again, and then how often, in seconds.
const REPEAT_AFTER: f64 = 0.4;
const REPEAT_EVERY: f64 = 0.1;

/// The modal document holding what is under it, and what it held.
#[derive(Resource, Default, Debug)]
pub(crate) struct ModalHold {
    pub(crate) root: Option<Entity>,
    /// The maps it switched.
    maps: MapsHeld,
    /// The set of actions it switched them in, by how many times one was put in use: a set put in
    /// use since put every map back as its file says, which it holds again.
    uses: u64,
    /// The observer of the element Tab took focus into it at, which stops that Tab there; see
    /// [`tab_into_modal`].
    tabbed: Option<Entity>,
}

/// What holding the game for the UI map switched, to be put back: the maps switched off, by their
/// places in the set, and the UI map's, and whether it was on before.
#[derive(Clone, Default, Debug)]
pub(crate) struct MapsHeld {
    off: Vec<u32>,
    ui: Option<u32>,
    ui_was_on: bool,
}

/// Holds the game for the UI map: the UI map on and the game's others off, the first player's.
pub(crate) fn hold_maps(actions: &mut InputActions) -> MapsHeld {
    let maps = actions.set().maps().len() as u32;
    let Some(ui) =
        actions.set().maps().iter().position(|map| map.name == UI_MAP).map(|at| at as u32)
    else {
        return MapsHeld::default();
    };
    let mut held = MapsHeld {
        off: Vec::new(),
        ui: Some(ui),
        ui_was_on: actions.map_enabled(0, ui).unwrap_or(false),
    };
    let _ = actions.set_map_enabled(0, ui, true);
    for map in (0..maps).filter(|&map| map != ui) {
        if actions.map_enabled(0, map).unwrap_or(false) {
            let _ = actions.set_map_enabled(0, map, false);
            held.off.push(map);
        }
    }
    held
}

/// Puts back what [`hold_maps`] switched.
pub(crate) fn give_maps_back(actions: &mut InputActions, held: &MapsHeld) {
    for &map in &held.off {
        let _ = actions.set_map_enabled(0, map, true);
    }
    if let Some(ui) = held.ui
        && !held.ui_was_on
    {
        let _ = actions.set_map_enabled(0, ui, false);
    }
}

/// Whether the UI map's action `name` was pressed this frame, the first player's.
pub(crate) fn ui_pressed(actions: &mut InputActions, name: &str) -> bool {
    let at = {
        let set = actions.set();
        let Some(map) = set.maps().iter().find(|map| map.name == UI_MAP) else {
            return false;
        };
        map.actions.clone().find(|&at| set.actions()[at].name == name)
    };
    let Some(at) = at else {
        return false;
    };
    actions
        .states(0)
        .ok()
        .and_then(|states| states.get(at).copied())
        .is_some_and(|state| state.flags & action_flags::PRESSED != 0)
}

/// An element under a modal document, as it was before it was held: its own `Pickable`, where it
/// had one, and whether directions went to it.
#[derive(Component, Clone, Copy, Debug)]
pub(crate) struct HeldUnderModal {
    pickable: Option<Pickable>,
    navigable: bool,
}

/// A document readied for focus.
#[derive(Component, Clone, Copy, Debug)]
pub(crate) struct NavigationReady;

/// A direction held, and when it moves again.
#[derive(Default)]
pub(crate) struct Repeat {
    toward: Option<CompassOctant>,
    next: f64,
}

/// Whether `toward` moves this frame, `now` seconds in: as it is first pushed, or turned to another
/// direction, then again after [`REPEAT_AFTER`] and every [`REPEAT_EVERY`] while it is held.
fn repeats(repeat: &mut Repeat, toward: Option<CompassOctant>, now: f64) -> bool {
    let fire = match toward {
        Some(direction) if repeat.toward != Some(direction) => {
            repeat.next = now + REPEAT_AFTER;
            true
        }
        Some(_) if now >= repeat.next => {
            repeat.next = now + REPEAT_EVERY;
            true
        }
        _ => false,
    };
    repeat.toward = toward;
    fire
}

/// Readies a document shown under `root` for focus: a Tab group of its own, modal where its UI
/// Document is ticked so; directions to each of its elements that can have focus, and between those
/// its elements name; and focus on its first element, where it takes it.
pub(crate) fn prepare(world: &mut World, root: Entity, owner: Entity, parts: &[Entity]) {
    // Once: a document is shown as it is built and again as its class is made.
    if world.entity(root).contains::<NavigationReady>() {
        return;
    }
    world.entity_mut(root).insert(NavigationReady);
    let (modal, order) =
        world.get::<UiDocument>(owner).map_or((false, 0), |shown| (shown.modal, shown.sort_order));
    // A panel's a modal group too: Tab from nothing never goes into a panel in the world, and from
    // an element on one goes round that panel alone (bevy_input_focus 0.20.1,
    // `src/tab_navigation.rs:263-304`).
    let panel = world.entity(owner).contains::<super::panel::UiPanel>();
    world.entity_mut(root).insert(TabGroup { order, modal: modal || panel });
    directions(world, parts);

    // Focus on the element ticked to have it first, or for a modal one its first that can; none
    // on a panel in the world, which a player engages (`super::panel`).
    if panel {
        return;
    }
    if let Some(first) = first_of(world, root, modal) {
        give_focus(world, first);
    }
}

/// Directions to each of `parts` that can have focus, and between those of them their names say:
/// what a document shown is readied with, and a template's instance made in one, which is part of
/// that document's Tab group and takes no focus of its own (`super::template`).
pub(crate) fn directions(world: &mut World, parts: &[Entity]) {
    for &part in parts {
        if focusable(world, part) {
            world.entity_mut(part).insert(AutoDirectionalNavigation::default());
        }
    }

    // The directions an element names, by its document's names.
    let named = |world: &World, name: &str| {
        (!name.is_empty())
            .then(|| {
                parts.iter().copied().find(|&part| {
                    world.get::<bevy_ecs::name::Name>(part).is_some_and(|its| its.as_str() == name)
                })
            })
            .flatten()
    };
    let mut edges = Vec::new();
    for &part in parts {
        let Some(navigation) = world.get::<UiNavigation>(part) else {
            continue;
        };
        for (toward, name) in [
            (CompassOctant::North, &navigation.up),
            (CompassOctant::South, &navigation.down),
            (CompassOctant::West, &navigation.left),
            (CompassOctant::East, &navigation.right),
        ] {
            if let Some(to) = named(world, name) {
                edges.push((part, to, toward));
            }
        }
    }
    if !edges.is_empty()
        && let Some(mut map) = world.get_resource_mut::<DirectionalNavigationMap>()
    {
        for (from, to, toward) in edges {
            map.add_edge(from, to, toward);
        }
    }
}

/// The element of the document under `root` focus goes to first: the one ticked to have it first,
/// or, where `any`, its first that can have it.
pub(crate) fn first_of(world: &World, root: Entity, any: bool) -> Option<Entity> {
    let ordered = in_order(world, root);
    ordered
        .iter()
        .copied()
        .find(|&part| world.entity(part).contains::<UiFocusFirst>() && focusable(world, part))
        .or_else(|| {
            any.then(|| ordered.iter().copied().find(|&part| focusable(world, part))).flatten()
        })
}

/// Gives `element` the focus, its ring shown where a gamepad was used last, and kept where it
/// showed: a menu opened from one the keys moved through shows where its focus went, as a browser
/// shows focus a page moves once a key showed it (Selectors Level 4, `:focus-visible`). A click
/// hides it (bevy_input_focus 0.20.1, `src/pointer_focus.rs:29-51`).
pub(crate) fn give_focus(world: &mut World, element: Entity) {
    let pad = world
        .get_resource::<InputActions>()
        .is_some_and(|actions| actions.device(0).kind == device_kind::GAMEPAD);
    if let Some(mut focus) = world.get_resource_mut::<InputFocus>() {
        focus.set(element, FocusCause::Navigated);
    }
    if let Some(mut visible) = world.get_resource_mut::<InputFocusVisible>() {
        visible.0 |= pad;
    }
}

/// `root` and what is under it, each before what is under it and in the order its document has
/// them: the order "first" means.
fn in_order(world: &World, root: Entity) -> Vec<Entity> {
    let mut ordered = Vec::new();
    let mut stack = vec![root];
    while let Some(at) = stack.pop() {
        ordered.push(at);
        if let Some(children) = world.get::<Children>(at) {
            stack.extend(children.iter().rev());
        }
    }
    ordered
}

/// Takes Tab into the modal document where nothing of it has focus (after a click on nothing, which
/// clears the focus; bevy_input_focus 0.20.1, `src/pointer_focus.rs:29-51` and
/// `src/lib.rs:299-312`) before Bevy hears it. Bevy's Tab looks only through groups that are not
/// modal while nothing has focus (`src/tab_navigation.rs:263-304`), so it would find nothing and
/// say so in the log. Focus goes to the modal document's first element, or its last for Shift+Tab,
/// and that Tab goes no further than it ([`stop_tab`]), as Bevy would move on from it.
pub(crate) fn tab_into_modal(
    mut commands: Commands,
    mut hold: ResMut<ModalHold>,
    keys: Option<Res<ButtonInput<KeyCode>>>,
    tabs: TabNavigation,
    parts: Query<&DocumentPart>,
    mut focus: ResMut<InputFocus>,
    mut visible: ResMut<InputFocusVisible>,
) {
    // A Tab that never reached its element, as one taken while the game had not the keyboard.
    if let Some(stale) = hold.tabbed.take() {
        commands.entity(stale).despawn();
    }
    let (Some(root), Some(keys)) = (hold.root, keys) else {
        return;
    };
    let inside = |element: Entity| parts.get(element).is_ok_and(|part| part.root == root);
    if !keys.just_pressed(KeyCode::Tab) || focus.get().is_some_and(inside) {
        return;
    }
    let back = keys.pressed(KeyCode::ShiftLeft) || keys.pressed(KeyCode::ShiftRight);
    let end = if back { NavAction::Last } else { NavAction::First };
    if let Ok(element) = tabs.initialize(root, end) {
        focus.set(element, FocusCause::Navigated);
        visible.0 = true;
        hold.tabbed = Some(commands.spawn(Observer::new(stop_tab).with_entity(element)).id());
    }
}

/// Stops the Tab that took focus into a modal document at the element it went to, before Bevy's
/// Tab, which hears it at the window, moves it on. It watches that element alone: an element's
/// observers run after every global one (bevy_ecs 0.20.1, `src/event/trigger.rs:191-208`), and a
/// text field's global one lets every Tab on (bevy_ui_widgets 0.20.1, `src/text_input.rs:258-263`),
/// so a stop among the global ones held or not by the order of their entities.
fn stop_tab(
    mut heard: On<FocusedInput<KeyboardInput>>,
    mut hold: ResMut<ModalHold>,
    mut commands: Commands,
) {
    if heard.input.key_code == KeyCode::Tab && heard.input.state.is_pressed() {
        heard.propagate(false);
        hold.tabbed = None;
        commands.entity(heard.observer()).despawn();
    }
}

/// Forgets the directions an element of a document going named, as it goes.
pub(crate) fn forget_directions(
    gone: On<Remove<DocumentPart>>,
    map: Option<ResMut<DirectionalNavigationMap>>,
) {
    if let Some(mut map) = map {
        map.remove(gone.entity);
    }
}

/// Holds what is under the topmost modal document while it is shown, and lets it go as it goes:
/// the UI map on and the game's others off, and every element of every other document out of reach
/// of a click and a direction.
#[allow(clippy::type_complexity, reason = "each query is one kind of thing held")]
pub(crate) fn hold_for_modal(
    mut commands: Commands,
    mut hold: ResMut<ModalHold>,
    mut actions: Option<ResMut<InputActions>>,
    roots: Query<(Entity, &DocumentRoot)>,
    owners: Query<&UiDocument>,
    free: Query<
        (Entity, &DocumentPart, Option<&Pickable>, Has<AutoDirectionalNavigation>),
        Without<HeldUnderModal>,
    >,
    held: Query<(Entity, &HeldUnderModal, &DocumentPart)>,
) {
    let top = roots
        .iter()
        .filter_map(|(root, shown)| {
            owners
                .get(shown.owner)
                .ok()
                .filter(|owner| owner.modal)
                .map(|owner| (owner.sort_order, root))
        })
        .max_by_key(|&(order, root)| (order, root.index()))
        .map(|(_, root)| root);

    if top != hold.root {
        // What the one before held, let go of: the new topmost's own above all, which a modal
        // document over it held - what stays under the new topmost stays held.
        for (element, was, part) in &held {
            if top.is_some_and(|top| part.root != top) {
                continue;
            }
            let mut found = commands.entity(element);
            found.remove::<HeldUnderModal>();
            match was.pickable {
                Some(pickable) => found.insert(pickable),
                None => found.remove::<Pickable>(),
            };
            if was.navigable {
                found.insert(AutoDirectionalNavigation::default());
            }
        }
        if let Some(actions) = actions.as_mut() {
            // Not where a set was put in use since, which put the maps back as its file says.
            if hold.root.is_some() && actions.uses() == hold.uses {
                give_maps_back(actions, &hold.maps);
            }
            hold.maps = if top.is_some() { hold_maps(actions) } else { MapsHeld::default() };
            hold.uses = actions.uses();
        }
        hold.root = top;
    } else if top.is_some()
        && let Some(actions) = actions.as_mut()
        && actions.uses() != hold.uses
    {
        // The game's actions put in use again under it - as Play starts, or a game adds a map -
        // every map as the file says: held again, and that what is given back as it goes.
        hold.maps = hold_maps(actions);
        hold.uses = actions.uses();
    }

    // What is under it, held: any shown since, too.
    if let Some(top) = top {
        for (element, part, pickable, navigable) in &free {
            if part.root == top {
                continue;
            }
            let mut found = commands.entity(element);
            found.insert((
                HeldUnderModal { pickable: pickable.copied(), navigable },
                Pickable::IGNORE,
            ));
            if navigable {
                found.remove::<AutoDirectionalNavigation>();
            }
        }
    }
}

/// Gives the keyboard to a text field while it has focus, so what is typed into it is not the
/// game's too: its keys reach the UI map alone (`crate::input::actions`). Run before the actions
/// are worked out, so they hear focus as the frame before left it, after whatever gave or took it
/// then - a click, Tab, a direction, the game's code.
pub(crate) fn give_keys_to_field(
    focus: Option<Res<InputFocus>>,
    fields: Query<(), TypedInto>,
    actions: Option<ResMut<InputActions>>,
) {
    let Some(mut actions) = actions else {
        return;
    };
    let typing = focus.and_then(|focus| focus.get()).is_some_and(|at| fields.contains(at));
    let map = actions.set().maps().iter().position(|map| map.name == UI_MAP).map(|at| at as u32);
    if actions.typing() != (typing, map) {
        actions.set_typing(typing, map);
    }
}

/// What a focused element is, for what Navigate and Submit do to it.
#[derive(Clone, Copy, PartialEq, Eq)]
enum Kind {
    Button,
    Toggle,
    Slider,
    Field,
    /// A dropdown, open or closed.
    Dropdown,
    /// An option of an open dropdown's list.
    Option,
    Other,
}

/// Moves focus, presses and cancels by the UI map: see the module's notes.
#[allow(clippy::too_many_arguments, reason = "one parameter for each thing navigating reads")]
#[allow(clippy::type_complexity, reason = "what an element is, read at once")]
pub(crate) fn drive(
    mut commands: Commands,
    actions: Option<ResMut<InputActions>>,
    keys: Option<Res<ButtonInput<KeyCode>>>,
    time: Res<Time<Real>>,
    mut navigator: AutoDirectionalNavigator,
    mut visible: ResMut<InputFocusVisible>,
    (hold, engaged): (Res<ModalHold>, Option<Res<super::panel::PanelEngaged>>),
    kinds: Query<(
        &DocumentPart,
        Has<Button>,
        Has<Checkbox>,
        Has<Slider>,
        Has<UiTextField>,
        Has<UiNumberField>,
        Has<UiDropdown>,
        Has<UiDropdownOption>,
    )>,
    first: Query<(Has<UiFocusFirst>, Has<AutoDirectionalNavigation>)>,
    (roots, panels): (Query<(Entity, &DocumentRoot)>, Query<(), With<super::panel::UiPanel>>),
    children: Query<&Children>,
    areas: Query<Area, With<AutoDirectionalNavigation>>,
    parents: Query<&'static ChildOf>,
    clippers: Query<&'static bevy_ui::Node>,
    mut events: ResMut<UiEvents>,
    (mut repeat, mut arrows_held): (Local<Repeat>, Local<Repeat>),
) {
    let Some(mut actions) = actions else {
        return;
    };
    let (navigate, submit, cancel, ui_map) = {
        let set = actions.set();
        let Some(ui_map) = set.maps().iter().position(|map| map.name == UI_MAP) else {
            return;
        };
        let map = &set.maps()[ui_map];
        let at = |name: &str| map.actions.clone().find(|&at| set.actions()[at].name == name);
        (at("Navigate"), at("Submit"), at("Cancel"), ui_map)
    };
    let map_on = actions.map_enabled(0, ui_map as u32).unwrap_or(false);
    let pad = actions.device(0).kind == device_kind::GAMEPAD;
    let Ok(states) = actions.states(0) else {
        return;
    };
    let read = |at: Option<usize>| at.and_then(|at| states.get(at).copied()).unwrap_or_default();
    let (navigate, submit, cancel) = (read(navigate), read(submit), read(cancel));
    let held = |key: KeyCode| keys.as_ref().is_some_and(|keys| keys.pressed(key));
    let pressed = |key: KeyCode| keys.as_ref().is_some_and(|keys| keys.just_pressed(key));

    // What has focus, where it is in reach: in the modal document while one is shown, and in the
    // panel's while one is engaged (`super::panel`).
    let reach = hold.root.or_else(|| engaged.as_ref().and_then(|engaged| engaged.root()));
    let focused = navigator.input_focus().and_then(|element| {
        let (part, button, toggle, slider, field, number, dropdown, option) =
            kinds.get(element).ok()?;
        (reach.is_none_or(|root| part.root == root)).then_some((
            element,
            if button {
                Kind::Button
            } else if toggle {
                Kind::Toggle
            } else if slider {
                Kind::Slider
            } else if field || number {
                Kind::Field
            } else if dropdown {
                Kind::Dropdown
            } else if option {
                Kind::Option
            } else {
                Kind::Other
            },
        ))
    });

    // A direction, as it is first pushed and then again while it is held.
    let toward = (navigate.x.hypot(navigate.y) >= NAVIGATE_POINT).then(|| {
        if navigate.x.abs() > navigate.y.abs() {
            if navigate.x > 0.0 { CompassOctant::East } else { CompassOctant::West }
        } else if navigate.y > 0.0 {
            CompassOctant::North
        } else {
            CompassOctant::South
        }
    });
    let now = time.elapsed_secs_f64();
    let fire = repeats(&mut repeat, toward, now);

    // The arrow keys alone, held as a direction is: the one just pressed, else the one held on.
    let arrows = [
        (KeyCode::ArrowUp, CompassOctant::North),
        (KeyCode::ArrowDown, CompassOctant::South),
        (KeyCode::ArrowLeft, CompassOctant::West),
        (KeyCode::ArrowRight, CompassOctant::East),
    ];
    let arrow = arrows
        .iter()
        .find(|&&(key, _)| pressed(key))
        .or_else(|| {
            arrows
                .iter()
                .find(|&&(key, direction)| held(key) && arrows_held.toward == Some(direction))
        })
        .or_else(|| arrows.iter().find(|&&(key, _)| held(key)))
        .map(|&(_, direction)| direction);
    let arrow = repeats(&mut arrows_held, arrow, now).then_some(arrow).flatten();

    if fire && let Some(direction) = toward {
        let across = matches!(direction, CompassOctant::East | CompassOctant::West);
        match focused {
            None => {
                // Nothing has focus: the first element of what is in reach gets it - on the
                // screen, not on a panel in the world but one engaged (`super::panel`).
                let scope: Vec<Entity> = reach.map_or_else(
                    || {
                        roots
                            .iter()
                            .filter(|(_, root)| !panels.contains(root.owner))
                            .map(|(root, _)| root)
                            .collect()
                    },
                    |root| vec![root],
                );
                let mut chosen = None;
                for root in scope {
                    let mut stack = vec![root];
                    let mut found = None;
                    while let Some(at) = stack.pop() {
                        if let Ok((ticked, navigable)) = first.get(at)
                            && navigable
                        {
                            if ticked {
                                found = Some(at);
                                break;
                            }
                            found.get_or_insert(at);
                        }
                        if let Ok(below) = children.get(at) {
                            stack.extend(below.iter().rev());
                        }
                    }
                    if found.is_some() {
                        chosen = found;
                        break;
                    }
                }
                if let Some(element) = chosen {
                    navigator
                        .manual_directional_navigation
                        .focus
                        .set(element, FocusCause::Navigated);
                    visible.0 = true;
                }
            }
            // A slider across: its own keys move it, and a stick or another key steps it.
            Some((element, Kind::Slider)) if across => {
                if pad || !(held(KeyCode::ArrowLeft) || held(KeyCode::ArrowRight)) {
                    let step = if direction == CompassOctant::East { 1.0 } else { -1.0 };
                    commands.trigger(SetSliderValue {
                        entity: element,
                        change: SliderValueChange::RelativeStep(step),
                    });
                }
                visible.0 = true;
            }
            // A dropdown across steps to the option before or after; and in its open list Up and
            // Down move along the options, and nothing leaves it but a pick or Cancel.
            Some((element, Kind::Dropdown)) if across => {
                let step = if direction == CompassOctant::East { 1 } else { -1 };
                commands.trigger(DropdownKey { entity: element, key: DropdownKeys::Step(step) });
                visible.0 = true;
            }
            Some((element, Kind::Option)) => {
                if !across {
                    let step = if direction == CompassOctant::South { 1 } else { -1 };
                    commands
                        .trigger(DropdownKey { entity: element, key: DropdownKeys::Move(step) });
                }
                visible.0 = true;
            }
            // A text field keeps its keys, but for Up and Down, which leave it.
            Some((_, Kind::Field))
                if !pad && (across || !(held(KeyCode::ArrowUp) || held(KeyCode::ArrowDown))) => {}
            Some((element, _)) => {
                let around = (&areas, &parents, &clippers);
                if navigate_from(&mut navigator, element, direction, around) {
                    visible.0 = true;
                }
            }
        }
    }

    // Submit: what has focus pressed, where the control does not hear the key itself; `:active` for
    // a moment as it is, as the pointer's press gives it (`super::sound`), which a control hearing
    // its own key is given as it hears it.
    if submit.flags & action_flags::PRESSED != 0
        && let Some((element, kind)) = focused
    {
        let its_own_key = !pad
            && (pressed(KeyCode::Enter)
                || pressed(KeyCode::NumpadEnter)
                || pressed(KeyCode::Space));
        let press = move |world: &mut World| super::sound::press_briefly(world, element);
        match kind {
            Kind::Button if !its_own_key => {
                commands.queue(press);
                commands.trigger(bevy_ui_widgets::Activate { entity: element });
            }
            Kind::Toggle if !its_own_key => {
                commands.queue(press);
                commands.trigger(ToggleChecked { entity: element });
            }
            Kind::Dropdown => {
                commands.queue(press);
                commands.trigger(DropdownKey { entity: element, key: DropdownKeys::Open });
            }
            Kind::Option => {
                commands.queue(press);
                commands.trigger(DropdownKey { entity: element, key: DropdownKeys::Pick });
            }
            Kind::Field if pad || pressed(KeyCode::Enter) || pressed(KeyCode::NumpadEnter) => {
                commands.queue(move |world: &mut World| {
                    super::controls::submit_field(world, element);
                });
            }
            _ => {}
        }
    }

    // Cancel: an open dropdown's, closing it as it was; else heard by the modal document that holds
    // the rest.
    if cancel.flags & action_flags::PRESSED != 0
        && let Some((element, Kind::Option)) = focused
    {
        commands.trigger(DropdownKey { entity: element, key: DropdownKeys::Cancel });
    } else if cancel.flags & action_flags::PRESSED != 0
        && let Some(root) = hold.root
    {
        events.push(UiEvent { entity: root.to_bits(), kind: ui_event_kind::CANCELED, value: 0.0 });
    }

    // With the UI map off - a document that is not modal, in a game that does not turn the map on -
    // Navigate, Submit and Cancel are never heard, but Tab still gives a dropdown focus, which
    // would then hear nothing. So it hears its own keys, as a list on a web page does: the arrows
    // step its pick, Enter or Space opens it, and in its list Up and Down move, Enter or Space
    // picks and Escape closes it as it was; an arrow held goes on, as the map's directions do. With
    // the map on its keys are the map's, above.
    if !map_on && let Some((element, kind)) = focused {
        let confirmed =
            pressed(KeyCode::Enter) || pressed(KeyCode::NumpadEnter) || pressed(KeyCode::Space);
        let key = match (kind, arrow) {
            (Kind::Dropdown, Some(CompassOctant::West | CompassOctant::North)) => {
                Some(DropdownKeys::Step(-1))
            }
            (Kind::Dropdown, Some(CompassOctant::East | CompassOctant::South)) => {
                Some(DropdownKeys::Step(1))
            }
            (Kind::Dropdown, _) if confirmed => Some(DropdownKeys::Open),
            (Kind::Option, Some(CompassOctant::North)) => Some(DropdownKeys::Move(-1)),
            (Kind::Option, Some(CompassOctant::South)) => Some(DropdownKeys::Move(1)),
            (Kind::Option, _) if confirmed => Some(DropdownKeys::Pick),
            (Kind::Option, _) if pressed(KeyCode::Escape) => Some(DropdownKeys::Cancel),
            _ => None,
        };
        if let Some(key) = key {
            commands.trigger(DropdownKey { entity: element, key });
            visible.0 = true;
        }
    }
}

/// An element a direction can go to, as the navigator weighs it: where it is drawn, by which
/// camera, whether it is seen, and what clips it.
type Area = (
    Entity,
    &'static ComputedUiTargetCamera,
    &'static ComputedNode,
    &'static UiGlobalTransform,
    &'static InheritedVisibility,
    Option<&'static CalculatedClip>,
);

/// What [`navigate_from`] reads of the elements around: each one a direction can go to, what each
/// is under, and which of those clip what is in them.
type Around<'a, 'w, 's> = (
    &'a Query<'w, 's, Area, With<AutoDirectionalNavigation>>,
    &'a Query<'w, 's, &'static ChildOf>,
    &'a Query<'w, 's, &'static bevy_ui::Node>,
);

/// Moves focus from `from` in `direction`: to where the element names, or else to the element in
/// that direction where they are drawn, weighed as Bevy's navigator weighs them (bevy_ui 0.20.1,
/// `src/auto_directional_navigation.rs:161-261`) - but not to one scrolled wholly out of sight in a
/// scroll view `from` is not in. Bevy weighs such an element where it is scrolled to, so Up from
/// just above a list scrolled down went to an item hidden above the list's top, and the person
/// trying it found focus somewhere they could not see. Inside the scroll view it is weighed, and
/// first, so a direction goes on to the next item, which is then scrolled to, and leaves the view
/// only where none is that way.
fn navigate_from(
    navigator: &mut AutoDirectionalNavigator,
    from: Entity,
    direction: CompassOctant,
    (areas, parents, clippers): Around,
) -> bool {
    match navigator.manual_directional_navigation.navigate(direction) {
        Ok(to) => {
            navigator.manual_directional_navigation.focus.set(to, FocusCause::Navigated);
            return true;
        }
        Err(DirectionalNavigationError::NoNeighborInDirection { .. }) => {}
        Err(_) => return false,
    }
    let Ok((_, target, computed, transform, _, _)) = areas.get(from) else {
        return false;
    };
    let Some(camera) = target.get() else {
        return false;
    };
    let origin = area_of(from, computed, transform);

    // The scroll view an element is in: what nearest above it clips what is in it.
    let view_of = |element: Entity| {
        parents
            .iter_ancestors(element)
            .find(|&above| clippers.get(above).is_ok_and(|node| !node.overflow.is_visible()))
    };
    let home = view_of(from);
    let mut inside = Vec::new();
    let mut candidates = Vec::new();
    for (element, target, computed, transform, seen, clip) in areas {
        if computed.is_empty() || !seen.get() || target.get() != Some(camera) {
            continue;
        }
        let at = area_of(element, computed, transform);
        let ours = home.is_some() && view_of(element) == home;
        if ours {
            inside.push(at);
        }
        if ours || clip.is_none_or(|clip| in_sight(computed, transform, clip)) {
            candidates.push(at);
        }
    }
    // Inside its own scroll view first, as a page's spatial navigation searches its container
    // first: an item scrolled out of sight there can lie where something outside it is drawn.
    let config = &navigator.config;
    let Some(to) = find_best_candidate(&origin, direction, &inside, config)
        .or_else(|| find_best_candidate(&origin, direction, &candidates, config))
    else {
        return false;
    };
    navigator.manual_directional_navigation.focus.set(to, FocusCause::Navigated);
    true
}

/// Where an element is and how big, as the navigator weighs it: its middle and its size in logical
/// pixels, turned as it is drawn (bevy_ui 0.20.1, `src/auto_directional_navigation.rs:217-224`,
/// `:270-280`).
fn area_of(
    element: Entity,
    computed: &ComputedNode,
    transform: &UiGlobalTransform,
) -> FocusableArea {
    let (scale, rotation, translation) = transform.to_scale_angle_translation();
    let size = computed.size() * computed.inverse_scale_factor() * scale;
    let (sin, cos) = (rotation.sin().abs(), rotation.cos().abs());
    FocusableArea {
        entity: element,
        position: translation * computed.inverse_scale_factor(),
        size: Vec2::new(size.x * cos + size.y * sin, size.x * sin + size.y * cos),
    }
}

/// Whether any of an element is inside each rectangle that clips it: its box, in the target's
/// physical pixels, taken into each clipping element's own space, as Bevy keeps a clip
/// (bevy_ui 0.20.1, `src/ui_node.rs:2776-2829`), so a clip turned with its element is met as it is
/// drawn.
fn in_sight(computed: &ComputedNode, transform: &UiGlobalTransform, clip: &CalculatedClip) -> bool {
    let Some(rects) = clip.rects() else {
        return false;
    };
    let half = computed.size() * 0.5;
    let corners =
        [Vec2::new(-1.0, -1.0), Vec2::new(1.0, -1.0), Vec2::new(1.0, 1.0), Vec2::new(-1.0, 1.0)]
            .map(|corner| transform.translation + corner * half);
    rects.iter().all(|clip| {
        let local = corners.map(|corner| clip.world_to_clip_local.transform_point2(corner));
        let drawn =
            Rect::from_corners(local[0], local[2]).union_point(local[1]).union_point(local[3]);
        !drawn.intersect(clip.rect).is_empty()
    })
}

/// Scrolls what focus moves to into view where it is inside a scroll view - by a direction, Tab or
/// the game's code - as Bevy says it gained focus; so a direction goes on from it where it can be
/// seen. Not what a press in a scroll view focused, which Bevy says it gained as any other
/// (bevy_input_focus 0.20.1, `src/tab_navigation.rs:400`): the press is on what can be seen
/// already, and may be a finger starting to drag the list, which would move under it
/// (`super::drag_scroll`). A direction goes on from it all the same.
pub(crate) fn show_focused(
    gained: On<FocusGained>,
    mut commands: Commands,
    parents: Query<&ChildOf>,
    scrolls: Query<(), With<ScrollArea>>,
    holds: Option<Res<super::drag_scroll::Holds>>,
) {
    // Heard again by everything above it, as it bubbles up; once is enough.
    let element = gained.original_event_target();
    if gained.event_target() == element
        && !holds.is_some_and(|holds| holds.pressing(element))
        && parents.iter_ancestors(element).any(|above| scrolls.contains(above))
    {
        commands.trigger(ScrollIntoView { entity: element });
    }
}
