//! The pointer the interface is picked with, fed from what the game has of the mouse; the focus let
//! go of when the game has no keyboard; and how big the interface is drawn.
//!
//! # One pointer, the game's
//!
//! Bevy's own input for its mouse pointer is left out (`crate::ui`): it reads the window as it
//! comes, so every click on the editor would be the game's. The engine feeds the pointer itself:
//! moved to where the cursor is in the game's picture, pressed and let go as the game's mouse
//! buttons are, and scrolled by its wheel - all as the input gate lets them through, so a click on
//! an editor panel never reaches the game's buttons and the click that gave the Game panel its
//! focus is held back as the game's keys are (`crate::input::actions`). Its target is what the
//! game's cameras draw to: the Game panel's image in the editor, the primary window in a game on
//! its own. The position is in that target's logical pixels, which is what the UI picking backend
//! expects and multiplies by the camera's scale itself (bevy_ui 0.19.1,
//! `src/picking_backend.rs:132-133`).
//!
//! It is Bevy's mouse pointer, `PointerId::Mouse`, which that input would have spawned
//! (bevy_picking 0.19.1, `src/input.rs:98`, `:116-117`): what Bevy works out for the mouse alone -
//! whether an element is hovered, which a sheet's `:hover` reads (`src/hover.rs:392`) - is worked
//! out for the game's pointer.
//!
//! # The left button, over a document
//!
//! Bevy's controls are pressed by any button of the mouse: a button clicks and a toggle turns for
//! a right click as for a left one (bevy_ui_widgets 0.19.1, `src/button.rs:58-98`,
//! `src/checkbox.rs:61-77`). A player expects only the left to press one, so the right and middle
//! buttons are not fed while the pointer is over a shown document's element, as Bevy last found it
//! (bevy_picking 0.19.1, `src/hover.rs:60`) - neither their press nor its letting go. Over the
//! game's world they are, for what a game picks there.
//!
//! # A reference resolution
//!
//! A game's interface is laid out for a reference resolution - 1920 by 1080 unless the project says
//! otherwise - and drawn bigger or smaller with the screen, so a menu takes the same share of a
//! 720p screen as of a 4K one. Between matching the width and matching the height the scale is
//! blended on a logarithmic scale, as such scalers blend it: half-way between doubling and halving
//! is unchanged. It is Bevy's `UiScale`, which every root's scale is multiplied by (bevy_ui 0.19.1,
//! `src/update.rs:159`), worked out from the size of what the first shown document's camera draws.

use bevy_camera::{Camera, NormalizedRenderTarget, RenderTarget};
use bevy_ecs::prelude::*;
use bevy_input::mouse::MouseScrollUnit;
use bevy_input::touch::TouchPhase;
use bevy_math::Vec2;
use bevy_picking::hover::HoverMap;
use bevy_picking::pointer::{
    Location, PointerAction, PointerButton, PointerId, PointerInput, PointerLocation,
};
use bevy_ui::{UiScale, UiTargetCamera};
use bevy_window::{PrimaryWindow, WindowRef};

use super::document::{DocumentPart, DocumentRoot};
use crate::engine::EngineOwned;
use crate::input::actions::InputActions;
use crate::input::mouse_button;

/// The id of the pointer the engine feeds the interface: Bevy's mouse pointer's.
pub const POINTER: PointerId = PointerId::Mouse;

/// Where the engine's pointer was put last, and what it held.
#[derive(Resource, Default)]
pub(crate) struct Fed {
    at: Option<Vec2>,
    held: u32,
    /// The buttons held whose press was not fed, over a document; see the module's notes.
    kept_back: u32,
    target: Option<NormalizedRenderTarget>,
    spawned: bool,
}

/// Moves, presses, lets go of and scrolls the engine's pointer as the game's mouse does; see the
/// module's notes. The pointer is spawned where nothing has spawned Bevy's already.
#[allow(
    clippy::too_many_arguments,
    reason = "one parameter for each thing the pointer is fed from"
)]
pub(crate) fn feed(
    mut commands: Commands,
    pointers: Query<&PointerId>,
    mut locations: Query<(&PointerId, &mut PointerLocation)>,
    actions: Option<Res<InputActions>>,
    view: Option<Res<crate::render::GameView>>,
    primary: Query<Entity, With<PrimaryWindow>>,
    hovered: Option<Res<HoverMap>>,
    parts: Query<(), With<DocumentPart>>,
    route: Option<Res<super::panel::PanelRoute>>,
    mut fed: ResMut<Fed>,
    mut inputs: MessageWriter<PointerInput>,
) {
    let Some(actions) = actions else {
        return;
    };
    if !fed.spawned {
        if !pointers.iter().any(|pointer| *pointer == POINTER) {
            commands.spawn((POINTER, EngineOwned));
        }
        fed.spawned = true;
    }

    let screen = match view.as_ref().and_then(|view| view.target()) {
        Some(image) => RenderTarget::Image(image.clone()).normalize(None),
        None => RenderTarget::Window(WindowRef::Primary).normalize(primary.single().ok()),
    };
    // On a panel's picture where the cursor's ray meets one; see `super::panel`.
    let panel = route.as_ref().and_then(|route| route.on.clone());
    let Some(target) = panel.as_ref().map(|(_, target, _)| target.clone()).or(screen) else {
        return;
    };
    if fed.target.as_ref() != Some(&target) {
        // Somewhere else to draw: whatever the pointer was over, it is over nothing now.
        if fed.at.is_some() {
            let location = Location {
                target: fed.target.clone().unwrap_or(target.clone()),
                position: Vec2::ZERO,
            };
            inputs.write(PointerInput::new(POINTER, location, PointerAction::Cancel));
        }
        fed.at = None;
        fed.held = 0;
        fed.kept_back = 0;
        fed.target = Some(target.clone());
    }

    let devices = actions.game_devices();
    let at = devices.cursor.map(|cursor| panel.as_ref().map_or(cursor, |(_, _, on)| *on));
    let location = |position: Vec2| Location { target: target.clone(), position };

    match (fed.at, at) {
        (_, Some(now)) if fed.at != Some(now) => {
            let delta = fed.at.map_or(Vec2::ZERO, |was| now - was);
            inputs.write(PointerInput::new(POINTER, location(now), PointerAction::Move { delta }));
        }
        (Some(was), None) => {
            // Out of the picture, a finger lifted, or the mouse no longer the game's: let go of what
            // it held there, and put it nowhere, so what it was over is no longer hovered. A cancel
            // alone empties what it is over for its frame only (bevy_picking 0.19.1,
            // `src/hover.rs:152-166`); the frames after, it would be found where it was left.
            release(&mut inputs, location(was), fed.held & !fed.kept_back, 0);
            fed.held = 0;
            fed.kept_back = 0;
            inputs.write(PointerInput::new(POINTER, location(was), PointerAction::Cancel));
            for (id, mut place) in &mut locations {
                if *id == POINTER {
                    place.location = None;
                }
            }
        }
        _ => {}
    }
    fed.at = at;

    let Some(now) = at else {
        return;
    };
    let held = devices.mouse & (mouse_button::LEFT | mouse_button::RIGHT | mouse_button::MIDDLE);
    let over_document = hovered
        .as_ref()
        .and_then(|hovered| hovered.get(&POINTER))
        .is_some_and(|hits| hits.keys().any(|&hit| parts.contains(hit)));
    for (bit, button) in buttons() {
        if held & bit != 0 && fed.held & bit == 0 {
            if button != PointerButton::Primary && over_document {
                fed.kept_back |= bit;
            } else {
                let press = PointerAction::Press(button);
                inputs.write(PointerInput::new(POINTER, location(now), press));
            }
        }
    }
    release(&mut inputs, location(now), fed.held & !fed.kept_back, held);
    fed.held = held;
    fed.kept_back &= held;

    let scroll = devices.scroll;
    if scroll != Vec2::ZERO {
        let action = PointerAction::Scroll {
            unit: MouseScrollUnit::Line,
            x: scroll.x,
            y: scroll.y,
            phase: TouchPhase::Moved,
        };
        inputs.write(PointerInput::new(POINTER, location(now), action));
    }
}

/// The mouse buttons the pointer has, by the engine's bit for each.
fn buttons() -> [(u32, PointerButton); 3] {
    [
        (mouse_button::LEFT, PointerButton::Primary),
        (mouse_button::RIGHT, PointerButton::Secondary),
        (mouse_button::MIDDLE, PointerButton::Middle),
    ]
}

/// Lets go of each button held in `was` and not in `now`.
fn release(inputs: &mut MessageWriter<PointerInput>, location: Location, was: u32, now: u32) {
    for (bit, button) in buttons() {
        if was & bit != 0 && now & bit == 0 {
            inputs.write(PointerInput::new(
                POINTER,
                location.clone(),
                PointerAction::Release(button),
            ));
        }
    }
}

/// Lets go of the interface's focus while the game has no keyboard, so a key typed into an editor
/// panel never presses the button the game's player clicked last; and gives it back as the game
/// has the keyboard again, where nothing took it meanwhile and the element is still there, so a
/// look at the Scene panel does not lose a player's place in a menu.
pub(crate) fn unfocus(
    actions: Option<Res<InputActions>>,
    mut focus: ResMut<bevy_input_focus::InputFocus>,
    mut kept: Local<Option<Entity>>,
    parts: Query<(), With<super::document::DocumentPart>>,
) {
    if actions.is_some_and(|actions| !actions.gate().keyboard_mouse) {
        if let Some(element) = focus.get() {
            *kept = Some(element);
            focus.clear();
        }
    } else if let Some(element) = kept.take()
        && focus.get().is_none()
        && parts.contains(element)
    {
        focus.set(element, bevy_input_focus::FocusCause::Navigated);
    }
}

/// Whether the game has the keyboard: what Bevy hands the focused element of a document, Tab
/// included, it hands only then, so a key typed into an editor panel is never the game's.
pub(crate) fn game_has_keyboard(actions: Option<Res<InputActions>>) -> bool {
    actions.is_none_or(|actions| actions.gate().keyboard_mouse)
}

/// The resolution a game's interface is laid out for; see the module's notes.
#[derive(Resource, Clone, Copy, Debug, PartialEq)]
pub struct UiReference {
    /// How big a screen the interface is laid out for, in pixels.
    pub size: Vec2,
    /// How far towards matching the height the scale is: zero matches the width, one the
    /// height.
    pub match_height: f32,
    /// Whether the interface is scaled at all; off, it is drawn at the window's own scale.
    pub on: bool,
}

impl Default for UiReference {
    fn default() -> Self {
        Self { size: Vec2::new(1920.0, 1080.0), match_height: 1.0, on: true }
    }
}

impl UiReference {
    /// Laid out for a screen `width` by `height` pixels big, matching its height by `match_height`
    /// (zero its width, one its height), and scaled at all only where `on`.
    pub fn new(width: f32, height: f32, match_height: f32, on: bool) -> Self {
        Self { size: Vec2::new(width, height), match_height, on }
    }

    /// The scale an interface is drawn at on a target `size` logical pixels big.
    pub fn scale_for(&self, size: Vec2) -> f32 {
        if !self.on || size.x <= 0.0 || size.y <= 0.0 || self.size.x <= 0.0 || self.size.y <= 0.0 {
            return 1.0;
        }
        let width = (size.x / self.size.x).log2();
        let height = (size.y / self.size.y).log2();
        let blend = self.match_height.clamp(0.0, 1.0);
        (width + (height - width) * blend).exp2()
    }
}

/// Draws the interface at the reference resolution's scale for what the first shown document's
/// camera draws to.
pub(crate) fn scale(
    reference: Res<UiReference>,
    roots: Query<&UiTargetCamera, With<DocumentRoot>>,
    cameras: Query<&Camera, Without<super::panel::PanelCamera>>,
    mut scale: ResMut<UiScale>,
) {
    // A panel's camera lays its own out (see `super::panel`): only the screen's say.
    let size = roots
        .iter()
        .find_map(|target| cameras.get(target.0).ok().and_then(Camera::logical_target_size));
    let wanted = size.map_or(1.0, |size| reference.scale_for(size));
    if (scale.0 - wanted).abs() > 1e-5 {
        scale.0 = wanted;
    }
}

/// Where the pointer is over the game's picture, in its documents' units - the reference
/// resolution's, before [`UiScale`] draws them bigger or smaller - so an element put there
/// ([`super::document::move_to`]) is under it; `None` while the mouse is not the game's or is off
/// its picture.
pub fn position(world: &World) -> Option<Vec2> {
    let cursor = world.get_resource::<InputActions>()?.game_devices().cursor?;
    let scale = world.get_resource::<UiScale>().map_or(1.0, |scale| scale.0);
    Some(cursor / scale)
}
