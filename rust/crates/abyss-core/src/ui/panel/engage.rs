//! Keys and a gamepad on a panel in the world: the panel in front engaged, focus in it, and let go.
//!
//! # The panel in front
//!
//! The panel the middle of the screen looks at, from the camera drawing the screen; or, where it
//! looks at none, the panel seen whose middle is drawn nearest the middle of the screen - facing the
//! camera, and not behind something drawn in front of it unless it is on top of all. So in a game
//! seen through the player's eyes it is the one looked at, and in one seen over the player's
//! shoulder the one before them.
//!
//! # Engaged
//!
//! Submit with nothing focused engages the panel in front, and a game engages one from its code, as
//! a player uses a terminal they walked up to: its first element is given focus - the one ticked
//! Focus First, or else its first that can have it - the UI map is on and the game's others off, so
//! the player stands still while they use it, and a direction or Tab moves focus round that panel
//! alone, as a modal document holds a menu on the screen. Cancel lets go of it, its document hearing
//! Cancel as its own, focus given back to what had it before, and the maps put back. A modal
//! document shown, the panel or its document going or hidden, or focus given to an element of
//! another document - a click on the screen, or the game's code - lets go of it too.
//!
//! The mouse needs none of it: a click on a panel's element gives that element focus as a click on
//! the screen's does, and the game's maps are left as they are.

use bevy_camera::visibility::InheritedVisibility;
use bevy_ecs::prelude::*;
use bevy_input_focus::{FocusCause, InputFocus, InputFocusVisible};
use bevy_math::Vec2;
use bevy_transform::components::GlobalTransform;

use super::{PanelParts, UiPanel, blocked, met, screen_camera};
use crate::input::actions::InputActions;
use crate::ui::document::{
    DocumentPart, DocumentRoot, UiDocument, UiEvent, UiEvents, ui_event_kind,
};
use crate::ui::navigation::{self, MapsHeld};

/// The panel keys and a gamepad are in, where one is engaged; see the module's notes.
#[derive(Resource, Default, Debug)]
pub(crate) struct PanelEngaged(Option<Engagement>);

impl PanelEngaged {
    /// The root of the engaged panel's document.
    pub(crate) fn root(&self) -> Option<Entity> {
        self.0.as_ref().map(|engagement| engagement.root)
    }
}

/// A panel engaged, and what engaging it changed.
#[derive(Clone, Debug)]
struct Engagement {
    panel: Entity,
    root: Entity,
    maps: MapsHeld,
    /// The set of actions they were switched in, by how many times one was put in use; see
    /// [`let_go`].
    uses: u64,
    /// What had focus before, which has it again as the panel is let go of.
    before: Option<Entity>,
}

/// The panel in front of the player, which Submit engages; see the module's notes.
pub fn in_front(world: &mut World) -> Option<Entity> {
    let (camera, eye) = screen_camera(world)?;
    let size = camera.logical_viewport_size()?;
    let middle = size / 2.0;

    // What the middle of the screen looks at.
    if let Ok(ray) = camera.viewport_to_world(&eye, middle) {
        let (origin, direction) = (ray.origin, *ray.direction);
        if let Some(met) = met(world, origin, direction, None)
            && (met.on_top || met.flat || !blocked(world, origin, direction, met.distance))
        {
            return Some(met.panel);
        }
    }

    // Else the one seen nearest the middle of the screen.
    let mut query = world.query_filtered::<
        (Entity, &UiPanel, &GlobalTransform, Option<&InheritedVisibility>),
        With<PanelParts>,
    >();
    let seen: Vec<(Entity, GlobalTransform, bool)> = query
        .iter(world)
        .filter(|(_, _, _, shown)| shown.is_none_or(|shown| shown.get()))
        .map(|(panel, shown, placed, _)| (panel, *placed, shown.always_on_top || shown.flat))
        .collect();
    let from = eye.translation();
    let mut best: Option<(Entity, f32)> = None;
    for (panel, placed, over_all) in seen {
        let at = placed.translation();
        let normal = placed.affine().transform_vector3(bevy_math::Vec3::Z).normalize_or_zero();
        if (at - from).dot(normal) >= 0.0 {
            continue;
        }
        let Ok(drawn) = camera.world_to_viewport(&eye, at) else {
            continue;
        };
        if !(Vec2::ZERO.cmple(drawn).all() && drawn.cmple(size).all()) {
            continue;
        }
        let distance = (at - from).length();
        let direction = (at - from) / distance;
        if !over_all && blocked(world, from, direction, distance) {
            continue;
        }
        let off = drawn.distance(middle);
        if best.is_none_or(|(_, nearest)| off < nearest) {
            best = Some((panel, off));
        }
    }
    best.map(|(panel, _)| panel)
}

/// The panel engaged, where one is.
pub fn engaged(world: &World) -> Option<Entity> {
    world.get_resource::<PanelEngaged>()?.0.as_ref().map(|engagement| engagement.panel)
}

/// Engages `panel`: focus on its document's first element, the UI map on and the game's others
/// off, keys and a gamepad kept in it until it is let go of; see the module's notes. Refused for
/// what is no panel made and showing a document with an element that can have focus, and while a
/// modal document is shown. Whatever panel was engaged before is let go of.
///
/// Whether `panel` is engaged.
pub fn engage(world: &mut World, panel: Entity) -> bool {
    if engaged(world) == Some(panel) {
        return true;
    }
    let made = world
        .get_entity(panel)
        .is_ok_and(|found| found.contains::<UiPanel>() && found.contains::<PanelParts>());
    if !made || modal_shown(world) {
        return false;
    }
    let Some(root) = root_of(world, panel) else {
        return false;
    };
    let Some(first) = navigation::first_of(world, root, true) else {
        return false;
    };
    release(world);

    let before = crate::ui::focused(world).filter(|&element| !part_of(world, element, root));
    let (maps, uses) = world
        .get_resource_mut::<InputActions>()
        .map(|mut actions| (navigation::hold_maps(&mut actions), actions.uses()))
        .unwrap_or_default();
    navigation::give_focus(world, first);
    // Its ring shown whatever was used last: the player engaged it by a key or a gamepad, and looks
    // for where they are on it.
    if let Some(mut visible) = world.get_resource_mut::<InputFocusVisible>() {
        visible.0 = true;
    }
    world.get_resource_or_init::<PanelEngaged>().0 =
        Some(Engagement { panel, root, maps, uses, before });
    true
}

/// Lets go of the panel engaged: the maps put back, and focus, where it is still in the panel's
/// document or on nothing, given back to what had it before. Whether one was engaged.
pub fn release(world: &mut World) -> bool {
    let Some(was) =
        world.get_resource_mut::<PanelEngaged>().and_then(|mut engaged| engaged.0.take())
    else {
        return false;
    };
    // Not where a set was put in use since, which put the maps back as its file says.
    if let Some(mut actions) = world.get_resource_mut::<InputActions>()
        && actions.uses() == was.uses
    {
        navigation::give_maps_back(&mut actions, &was.maps);
    }
    // Not where it has gone to an element of another document since.
    if element_focused(world).is_none_or(|element| part_of(world, element, was.root)) {
        let back = was.before.filter(|&element| world.get_entity(element).is_ok());
        if let Some(mut focus) = world.get_resource_mut::<InputFocus>() {
            match back {
                Some(element) => focus.set(element, FocusCause::Navigated),
                None => focus.clear(),
            }
        }
    }
    true
}

/// Lets go of the panel engaged where it can be engaged no more: a modal document shown, the panel
/// or its document gone or hidden, or focus given to an element of another document. Before a modal
/// document holds the game, so it finds the maps as the game had them. Where the game's actions were
/// put in use again, holds the game again.
pub(crate) fn let_go(world: &mut World) {
    let Some(engagement) =
        world.get_resource::<PanelEngaged>().and_then(|engaged| engaged.0.clone())
    else {
        return;
    };
    let shown = world.get_entity(engagement.panel).is_ok_and(|panel| {
        panel.contains::<UiPanel>()
            && panel.get::<InheritedVisibility>().is_none_or(|shown| shown.get())
    }) && world.get::<DocumentRoot>(engagement.root).is_some();
    let elsewhere =
        element_focused(world).is_some_and(|element| !part_of(world, element, engagement.root));
    if !shown || elsewhere || modal_shown(world) {
        release(world);
        return;
    }

    // The game's actions put in use again while it is engaged - a game adding a map - every map
    // as the file says: held again, and that what is given back as it is let go of.
    let held = world.get_resource_mut::<InputActions>().and_then(|mut actions| {
        (actions.uses() != engagement.uses)
            .then(|| (navigation::hold_maps(&mut actions), actions.uses()))
    });
    if let Some((maps, uses)) = held
        && let Some(mut engaged) = world.get_resource_mut::<PanelEngaged>()
        && let Some(engagement) = engaged.0.as_mut()
    {
        engagement.maps = maps;
        engagement.uses = uses;
    }
}

/// Engages the panel in front as the UI map's Submit is pressed with nothing focused, and lets go
/// of the one engaged as its Cancel is, which its document hears as its own Cancel. After Bevy hands
/// the keys to what has focus, so the Enter that engages a panel presses nothing on it too.
pub(crate) fn engage_by_keys(world: &mut World) {
    let Some((submit, cancel)) = world.get_resource_mut::<InputActions>().map(|mut actions| {
        (
            navigation::ui_pressed(&mut actions, "Submit"),
            navigation::ui_pressed(&mut actions, "Cancel"),
        )
    }) else {
        return;
    };
    if cancel && let Some(root) = world.get_resource::<PanelEngaged>().and_then(PanelEngaged::root)
    {
        release(world);
        if let Some(mut events) = world.get_resource_mut::<UiEvents>() {
            events.push(UiEvent {
                entity: root.to_bits(),
                kind: ui_event_kind::CANCELED,
                value: 0.0,
            });
        }
        return;
    }
    if submit
        && element_focused(world).is_none()
        && let Some(panel) = in_front(world)
    {
        engage(world, panel);
    }
}

/// The root of the document shown on `panel`, where one is.
fn root_of(world: &mut World, panel: Entity) -> Option<Entity> {
    let mut roots = world.query::<(Entity, &DocumentRoot)>();
    roots.iter(world).find(|(_, root)| root.owner == panel).map(|(root, _)| root)
}

/// The element of a document that has focus, where one has: not the window, which Bevy gives focus
/// to as the game starts (bevy_input_focus 0.20.1, `src/lib.rs:324`, `:326-334`).
fn element_focused(world: &World) -> Option<Entity> {
    crate::ui::focused(world).filter(|&element| world.get::<DocumentPart>(element).is_some())
}

/// Whether `element` is of the document under `root`.
fn part_of(world: &World, element: Entity, root: Entity) -> bool {
    world.get::<DocumentPart>(element).is_some_and(|part| part.root == root)
}

/// Whether a modal document is shown.
fn modal_shown(world: &mut World) -> bool {
    let mut roots = world.query::<&DocumentRoot>();
    let owners: Vec<Entity> = roots.iter(world).map(|root| root.owner).collect();
    owners.into_iter().any(|owner| world.get::<UiDocument>(owner).is_some_and(|shown| shown.modal))
}
