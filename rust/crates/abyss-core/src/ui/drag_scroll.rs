//! A scroll view dragged: pressed on what a Scroll Area holds and moved, its content follows the
//! pointer, and let go of while moving, it goes on and slows down, as a phone's list does.
//!
//! # Bevy scrolls by the wheel alone
//!
//! Bevy's `ScrollArea` scrolls by the wheel and a trackpad (bevy_ui_widgets 0.20.1,
//! `src/scrollarea.rs:25-51`), so on a phone a list moved only by its thin thumb. A finger is the
//! engine's pointer with its left button held (`crate::input::actions`), so a drag of the pointer
//! is a finger's on a phone and the mouse's elsewhere, and both scroll: the editor's Game panel
//! tries with the mouse what a phone does with a finger.
//!
//! # A press, until it moves
//!
//! A press on a button in a list may be a tap or the start of a scroll, and only its moving says
//! which. Until the pointer has moved [`SLOP`] from where it was pressed, the press is what it
//! landed on, as ever. Past it, along a way an area it is in can scroll, the drag is that area's -
//! the innermost one that scrolls the way the pointer moved most - and the content moves with the
//! pointer from there.
//!
//! The area takes the press as a phone's list takes a touch from its content: Bevy's pointer is
//! cancelled, which forgets what it pressed (bevy_picking 0.20.1, `src/events.rs:1294-1310`), so
//! the release that ends the drag clicks nothing (`:1085-1113`). A cancel is heard by nothing - the
//! cancelled pointer is over nothing for its frame (`src/hover.rs:226-244`) - so what was pressed
//! is let go of here: its `:active` look, and the click the engine would make of the release
//! (`super::click`).
//!
//! A press on what drags itself - a slider, a text field, a scrollbar - is its own.
//!
//! # Flung
//!
//! Let go of while moving, the content goes on at the pointer's speed over its last [`SAMPLED`]
//! seconds, slowing by [`DECELERATION`] each millisecond as a phone's list does, until it stops or
//! reaches an end. A press on content moving faster than [`CATCHES`] catches it: the press stops
//! it, and is the area's from the start, never a tap on what the content carried under it. Timed
//! by the clock, not the game's time, so a menu over a paused game scrolls as fast.

use bevy_app::App;
use bevy_camera::Camera;
use bevy_ecs::message::{MessageCursor, Messages};
use bevy_ecs::prelude::*;
use bevy_math::{BVec2, Vec2};
use bevy_picking::events::PointerPress;
use bevy_picking::pointer::{Location, PointerAction, PointerButton, PointerId, PointerInput};
use bevy_platform::collections::HashMap;
use bevy_time::{Real, Time};
use bevy_ui::{ComputedNode, ComputedUiTargetCamera, Node, OverflowAxis, Pressed, ScrollPosition};
use bevy_ui_widgets::{ScrollArea, Slider};

use super::click::Gestures;
use super::scrollbar::{self, Scrolling};
use super::sound::PressedWhileHeld;

#[cfg(test)]
mod tests;

/// How far the pointer moves from where it was pressed before the press is a drag of the area it
/// is in, in logical pixels of what it is on: a phone's own, about a twentieth of an inch.
pub const SLOP: f32 = 8.0;

/// How much of the pointer's last movement a fling takes its speed from, in seconds.
pub const SAMPLED: f64 = 0.1;

/// How long the pointer may rest before it is let go of and still fling, in seconds: one held
/// still first only lets go.
pub const RESTED: f64 = 0.05;

/// What a flung list's speed is multiplied by each millisecond: a phone's usual slowing.
pub const DECELERATION: f32 = 0.998;

/// The slowest a list is flung at, in its logical pixels a second: slower, it is only let go of.
pub const FLUNG: f32 = 50.0;

/// The fastest a list is flung at, in its logical pixels a second.
pub const FASTEST: f32 = 8000.0;

/// The speed a flung list stops under, in its logical pixels a second.
pub const STOPS: f32 = 10.0;

/// The speed above which a press on a flung list catches it rather than taps what it carries, in
/// its logical pixels a second.
pub const CATCHES: f32 = 100.0;

/// A press of a pointer's primary button inside a scroll area, from its press to its release.
struct Hold {
    /// The areas the press is in, innermost first.
    areas: Vec<Entity>,
    /// What the press landed on and everything above it, let go of as an area takes the press.
    path: Vec<Entity>,
    /// Where it was pressed.
    from: Location,
    /// The area whose drag it is, once one has taken it.
    taken: Option<Entity>,
    /// An area it caught moving, which takes it at once.
    caught: Option<Entity>,
    /// Whether the pointer's cancel the taking wrote is still to come back, heard as the area's
    /// own rather than as the pointer going away.
    cancelling: bool,
    /// The pointer's movement since the area took it, in the area's logical pixels, as it was
    /// each time it moved, by the clock: what a fling takes its speed from.
    moved: Vec<(f64, Vec2)>,
}

/// The press of each pointer inside a scroll area.
#[derive(Resource, Default)]
pub(crate) struct Holds(HashMap<PointerId, Hold>);

impl Holds {
    /// Whether a pointer presses `element`, or something in it, inside a scroll area.
    pub(crate) fn pressing(&self, element: Entity) -> bool {
        self.0.values().any(|hold| hold.path.contains(&element))
    }
}

/// A scroll area going on after it was let go of while moving.
#[derive(Component, Clone, Copy, Debug, PartialEq)]
pub(crate) struct Flung {
    /// How fast it scrolls each way, in its logical pixels a second.
    velocity: Vec2,
    /// Where it scrolled itself to last, so another scrolling it - the wheel, focus, the game -
    /// stops it.
    at: Vec2,
}

/// What drags itself, so a press on it is its own: a slider, a text field.
type OwnDrag = Or<(With<Slider>, With<bevy_text::EditableText>)>;

/// What a scroll area is read and scrolled by.
type Area<'a> = (
    &'a Node,
    &'a ComputedNode,
    Option<&'a ComputedUiTargetCamera>,
    &'a mut ScrollPosition,
    Option<&'a Flung>,
);

pub(crate) fn install(app: &mut App) {
    app.init_resource::<Holds>();
    app.add_observer(pressed);
    // After Bevy has sent the frame's presses, which say what a press is in; before a panel is
    // engaged by keys, which takes the world.
    app.add_systems(
        bevy_app::PreUpdate,
        (follow, fling)
            .chain()
            .in_set(bevy_picking::PickingSystems::Last)
            .before(super::panel::engage_by_keys),
    );
}

/// Whether `node` scrolls each way, by its overflow.
fn scrolls(node: &Node) -> BVec2 {
    BVec2::new(node.overflow.x == OverflowAxis::Scroll, node.overflow.y == OverflowAxis::Scroll)
}

/// Whether an area scrolls each way and has more to show that way.
fn can_scroll(node: &Node, computed: &ComputedNode) -> BVec2 {
    let range = scrollbar::range_of(computed);
    scrolls(node) & BVec2::new(range.x > 0.5, range.y > 0.5)
}

/// Notes a press of the primary button inside scroll areas, which may become a drag of one, and
/// stops each it is in that was flung: one moving fast is caught, and takes the press at once.
#[allow(clippy::too_many_arguments, reason = "one parameter for each thing a press is read by")]
fn pressed(
    press: On<PointerPress>,
    parents: Query<&ChildOf>,
    areas: Query<(&Node, Option<&Flung>), With<ScrollArea>>,
    own_drags: Query<(), OwnDrag>,
    scrolling: Query<Scrolling>,
    cameras: Query<&Camera>,
    mut holds: ResMut<Holds>,
    mut commands: Commands,
) {
    // Heard again by everything above it, as it bubbles up; once is enough.
    if press.button != PointerButton::Primary || press.entity != press.original_event_target() {
        return;
    }
    holds.0.remove(&press.pointer.id);
    let path: Vec<Entity> =
        std::iter::once(press.entity).chain(parents.iter_ancestors(press.entity)).collect();
    let mut found = Vec::new();
    let mut caught = None;
    let mut own = false;
    for &element in &path {
        if let Ok((node, flung)) = areas.get(element)
            && scrolls(node).any()
        {
            if let Some(flung) = flung {
                commands.entity(element).try_remove::<Flung>();
                if caught.is_none() && flung.velocity.length() > CATCHES {
                    caught = Some(element);
                }
            }
            found.push(element);
        } else if found.is_empty() && own_drags.contains(element) {
            own = true;
        }
    }
    let on_bar = found.first() == Some(&press.entity)
        && scrollbar::bar_pressed(
            press.entity,
            press.pointer.position,
            press.hit.camera,
            &scrolling,
            &cameras,
        )
        .is_some();
    if found.is_empty() || (caught.is_none() && (own || on_bar)) {
        return;
    }
    let hold = Hold {
        areas: found,
        path,
        from: Location { target: press.pointer.target.clone(), position: press.pointer.position },
        taken: None,
        caught,
        cancelling: false,
        moved: Vec::new(),
    };
    holds.0.insert(press.pointer.id, hold);
}

/// Follows each pointer whose press is inside a scroll area: past [`SLOP`] the area takes the
/// press, and from then on scrolls as the pointer moves; let go of, it is flung.
#[allow(clippy::too_many_arguments, reason = "one parameter for each thing a drag is read by")]
fn follow(
    mut messages: ResMut<Messages<PointerInput>>,
    mut heard: Local<MessageCursor<PointerInput>>,
    mut holds: ResMut<Holds>,
    mut areas: Query<Area, With<ScrollArea>>,
    cameras: Query<&Camera>,
    time: Option<Res<Time<Real>>>,
    mut gestures: ResMut<Gestures>,
    mut commands: Commands,
) {
    let now = time.map_or(0.0, |time| time.elapsed_secs_f64());
    let inputs: Vec<PointerInput> = heard.read(&messages).cloned().collect();
    let mut cancels = Vec::new();

    for (pointer, hold) in &mut holds.0 {
        if let (None, Some(area)) = (hold.taken, hold.caught) {
            take(*pointer, hold, area, now, &mut gestures, &mut commands);
            cancels.push(PointerInput::new(*pointer, hold.from.clone(), PointerAction::Cancel));
        }
    }

    for input in inputs {
        let Some(hold) = holds.0.get_mut(&input.pointer_id) else {
            continue;
        };
        match input.action {
            PointerAction::Move { delta } => {
                if let Some(area) = hold.taken {
                    scroll_by(area, delta, hold, now, &mut areas, &cameras);
                } else if input.location.target == hold.from.target {
                    let moved = input.location.position - hold.from.position;
                    if let Some(area) = taker(&hold.areas, moved, &areas) {
                        take(input.pointer_id, hold, area, now, &mut gestures, &mut commands);
                        cancels.push(PointerInput::new(
                            input.pointer_id,
                            input.location.clone(),
                            PointerAction::Cancel,
                        ));
                    }
                }
            }
            PointerAction::Release(PointerButton::Primary) => {
                let hold = holds.0.remove(&input.pointer_id).expect("found above");
                if let Some(area) = hold.taken {
                    let_go(area, &hold.moved, now, &mut areas, &mut commands);
                }
            }
            PointerAction::Cancel if hold.cancelling => hold.cancelling = false,
            PointerAction::Cancel => {
                holds.0.remove(&input.pointer_id);
            }
            _ => {}
        }
    }

    for cancel in cancels {
        messages.write(cancel);
    }
}

/// The area that takes a press the pointer has moved `moved` from: the innermost that scrolls the
/// way it moved most, past [`SLOP`] that way, or else the innermost that scrolls the other way, past
/// it that way; none while it has not moved so far.
fn taker(areas: &[Entity], moved: Vec2, found: &Query<Area, With<ScrollArea>>) -> Option<Entity> {
    let far = moved.abs().cmpge(Vec2::splat(SLOP));
    if !far.any() {
        return None;
    }
    let most = if moved.x.abs() > moved.y.abs() {
        BVec2::new(true, false)
    } else {
        BVec2::new(false, true)
    };
    let ways = |area: &Entity| {
        found
            .get(*area)
            .ok()
            .map_or(BVec2::FALSE, |(node, computed, ..)| can_scroll(node, computed))
    };
    areas
        .iter()
        .find(|area| (ways(area) & most & far).any())
        .or_else(|| areas.iter().find(|area| (ways(area) & far).any()))
        .copied()
}

/// Gives `area` the press of `pointer`: what it pressed let go of, the click the engine would make
/// of its release forgotten, and the area's own fling stopped. The pointer's cancel is the
/// caller's to write.
fn take(
    pointer: PointerId,
    hold: &mut Hold,
    area: Entity,
    now: f64,
    gestures: &mut Gestures,
    commands: &mut Commands,
) {
    hold.taken = Some(area);
    hold.cancelling = true;
    hold.moved = vec![(now, Vec2::ZERO)];
    for &element in &hold.path {
        if let Ok(mut entity) = commands.get_entity(element) {
            entity.try_remove::<(Pressed, PressedWhileHeld)>();
        }
    }
    if let Ok(mut entity) = commands.get_entity(area) {
        entity.try_remove::<Flung>();
    }
    gestures.forget(pointer);
}

/// Scrolls `area` as the pointer moved by `delta`, in pixels of what it is on, so its content moves
/// with it; and notes how far the pointer has moved, by the clock.
fn scroll_by(
    area: Entity,
    delta: Vec2,
    hold: &mut Hold,
    now: f64,
    areas: &mut Query<Area, With<ScrollArea>>,
    cameras: &Query<&Camera>,
) {
    let Ok((node, computed, target, mut position, _)) = areas.get_mut(area) else {
        return;
    };
    // Hidden, it is laid out with no size, so nothing to scroll: clamped to that, it would be shown
    // again scrolled back to its start.
    if computed.is_empty() {
        return;
    }
    let scale = target
        .and_then(ComputedUiTargetCamera::get)
        .and_then(|camera| cameras.get(camera).ok())
        .and_then(Camera::target_scaling_factor)
        .unwrap_or(1.0);
    let by = delta * scale * computed.inverse_scale_factor;
    let ways = scrolls(node);
    let range = scrollbar::range_of(computed);
    if ways.x {
        position.x = (position.x - by.x).clamp(0.0, range.x);
    }
    if ways.y {
        position.y = (position.y - by.y).clamp(0.0, range.y);
    }
    let total = hold.moved.last().map_or(Vec2::ZERO, |(_, moved)| *moved) + by;
    hold.moved.push((now, total));
    hold.moved.retain(|(when, _)| now - when <= SAMPLED);
}

/// Flings `area` at the speed the pointer moved at over its last [`SAMPLED`] seconds, where it
/// moved within [`RESTED`] of being let go of and fast enough.
fn let_go(
    area: Entity,
    moved: &[(f64, Vec2)],
    now: f64,
    areas: &mut Query<Area, With<ScrollArea>>,
    commands: &mut Commands,
) {
    let (Some(&(first, from)), Some(&(last, to))) = (moved.first(), moved.last()) else {
        return;
    };
    if now - last > RESTED || last - first < 1e-3 {
        return;
    }
    let Ok((node, _, _, position, _)) = areas.get_mut(area) else {
        return;
    };
    // The content moved with the pointer, so it scrolls the other way.
    let speed = -(to - from) / (last - first) as f32;
    let ways = scrolls(node);
    let velocity =
        Vec2::new(if ways.x { speed.x } else { 0.0 }, if ways.y { speed.y } else { 0.0 })
            .clamp_length_max(FASTEST);
    if velocity.length() >= FLUNG {
        commands.entity(area).try_insert(Flung { velocity, at: position.0 });
    }
}

/// Moves each flung area on, slowing it, by the clock; it stops at an end, under [`STOPS`], where
/// something else scrolled it, and where it can scroll no more.
fn fling(
    mut flung: Query<(Entity, &Node, &ComputedNode, &mut ScrollPosition, &mut Flung)>,
    time: Option<Res<Time<Real>>>,
    mut commands: Commands,
) {
    let seconds = time.map_or(0.0, |time| time.delta_secs());
    // The slowing as a rate a second: DECELERATION^(1000 t) = e^(rate t).
    let rate = DECELERATION.ln() * 1000.0;
    for (area, node, computed, mut position, mut going) in &mut flung {
        if position.0 != going.at {
            commands.entity(area).try_remove::<Flung>();
            continue;
        }
        if seconds <= 0.0 {
            continue;
        }
        let kept = (rate * seconds).exp();
        // How far it goes as it slows over the frame: the speed's integral.
        let travel = going.velocity * (kept - 1.0) / rate;
        let ways = can_scroll(node, computed);
        let range = scrollbar::range_of(computed);
        let mut to = position.0;
        if ways.x {
            to.x = (to.x + travel.x).clamp(0.0, range.x);
        }
        if ways.y {
            to.y = (to.y + travel.y).clamp(0.0, range.y);
        }
        going.velocity *= kept;
        // At an end, or unable to scroll that way any more - hidden, it has nothing to scroll - it
        // stops that way, where it is.
        for (way, end, reached) in [(0, range.x, to.x), (1, range.y, to.y)] {
            if !ways.test(way) || reached <= 0.0 || reached >= end {
                going.velocity[way] = 0.0;
            }
        }
        position.0 = to;
        going.at = to;
        if going.velocity.length() < STOPS {
            commands.entity(area).try_remove::<Flung>();
        }
    }
}
