//! A list dragged by a finger and by the mouse: its content follows past the slop, nothing it
//! carried is clicked, a quick one flings it on, a press catches it, and what drags itself or
//! scrolls the other way keeps the drag.

use std::time::Duration;

use bevy_camera::{Camera, Camera2d};
use bevy_input::touch::TouchPhase;
use bevy_input_focus::tab_navigation::TabIndex;
use bevy_math::Vec2;
use bevy_ui::{FlexDirection, Overflow, PositionType, Val};
use bevy_ui_widgets::{Activate, Button, Checkbox, ValueChange};

use super::*;
use crate::input::actions::{inject_mouse_button, inject_touch};
use crate::ui::{UiDocument, show};
use crate::world::{AbyssWorld, WorldSetup};

/// What was clicked: each button activated and each checkbox flipped.
#[derive(Resource, Default)]
struct Clicked(Vec<Entity>);

fn frames(world: &mut AbyssWorld, count: usize) {
    for _ in 0..count {
        world.update_bevy().unwrap();
    }
}

/// A world with a 1280 by 720 window and a camera drawing it, each frame 16 milliseconds by the
/// clock, and a document shown: a list 300 by 200 at 100, 100 that scrolls down, holding ten rows
/// 100 tall - each a button but the second, a checkbox, and the third, a row 300 wide that scrolls
/// across, holding three buttons 200 wide. The interface is laid out for 1920 by 1080, so it is
/// drawn at two thirds of its size, and the slop's 8 pixels of the window are 12 of its own.
fn a_list() -> (AbyssWorld, Entity, Vec<Entity>) {
    let mut abyss = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let app = abyss.app_mut().unwrap();
    app.add_plugins(bevy_camera::CameraPlugin);
    app.insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(Duration::from_millis(16)));
    abyss.update_bevy().unwrap();
    let bevy = abyss.bevy_world_mut();
    // The game's input in use, which the engine feeds its pointer through (`crate::ui::pointer`).
    let actions = crate::input::actions::ActionSet::parse(r#"{"abyssInput": 1, "maps": []}"#);
    bevy.resource_mut::<crate::input::actions::InputActions>().use_set(actions.unwrap());
    let window = bevy_window::Window::default();
    let size = Vec2::new(window.resolution.width(), window.resolution.height());
    bevy.spawn((window, bevy_window::PrimaryWindow));
    let mut camera = Camera::default();
    camera.computed.target_info =
        Some(bevy_camera::RenderTargetInfo { physical_size: size.as_uvec2(), scale_factor: 1.0 });
    bevy.spawn((Camera2d, camera));
    bevy.init_resource::<Clicked>();
    bevy.add_observer(|activate: On<Activate>, mut clicked: ResMut<Clicked>| {
        clicked.0.push(activate.entity);
    });
    bevy.add_observer(|change: On<ValueChange<bool>>, mut clicked: ResMut<Clicked>| {
        clicked.0.push(change.source);
    });

    let root = bevy
        .spawn(Node { width: Val::Percent(100.0), height: Val::Percent(100.0), ..Node::default() })
        .id();
    let list = bevy
        .spawn((
            Node {
                position_type: PositionType::Absolute,
                left: Val::Px(100.0),
                top: Val::Px(100.0),
                width: Val::Px(300.0),
                height: Val::Px(200.0),
                flex_direction: FlexDirection::Column,
                overflow: Overflow::scroll_y(),
                ..Node::default()
            },
            ScrollArea,
            ChildOf(root),
        ))
        .id();
    let row = Node {
        width: Val::Percent(100.0),
        height: Val::Px(100.0),
        flex_shrink: 0.0,
        ..Node::default()
    };
    let mut rows = Vec::new();
    for index in 0..10 {
        let entity = match index {
            1 => bevy.spawn((row.clone(), Checkbox, TabIndex(0), ChildOf(list))).id(),
            2 => {
                let across = Node { overflow: Overflow::scroll_x(), ..row.clone() };
                let across = bevy.spawn((across, ScrollArea, ChildOf(list))).id();
                for _ in 0..3 {
                    let wide = Node {
                        width: Val::Px(200.0),
                        height: Val::Percent(100.0),
                        flex_shrink: 0.0,
                        ..Node::default()
                    };
                    bevy.spawn((wide, Button, TabIndex(0), ChildOf(across)));
                }
                across
            }
            _ => bevy.spawn((row.clone(), Button, TabIndex(0), ChildOf(list))).id(),
        };
        rows.push(entity);
    }
    let owner =
        bevy.spawn(UiDocument { document: [1, 1], modal: true, ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    frames(&mut abyss, 3);
    (abyss, list, rows)
}

/// Where a point of the interface is in the window: the interface is laid out for 1920 by 1080.
fn on_screen(world: &AbyssWorld, at: Vec2) -> Vec2 {
    at * world.bevy_world().resource::<bevy_ui::UiScale>().0
}

/// A finger touching, moving to or lifting at `at`, a point of the interface, for a frame.
fn finger(world: &mut AbyssWorld, phase: TouchPhase, at: Vec2) {
    let at = on_screen(world, at);
    inject_touch(world.bevy_world_mut(), 1, phase, at);
    frames(world, 1);
}

/// A finger touching at `from` and moving by `step` each frame, `steps` times.
fn drag(world: &mut AbyssWorld, from: Vec2, step: Vec2, steps: u32) -> Vec2 {
    finger(world, TouchPhase::Started, from);
    let mut at = from;
    for _ in 0..steps {
        at += step;
        finger(world, TouchPhase::Moved, at);
    }
    at
}

fn tap(world: &mut AbyssWorld, at: Vec2) {
    finger(world, TouchPhase::Started, at);
    finger(world, TouchPhase::Ended, at);
    frames(world, 2);
}

fn scrolled(world: &AbyssWorld, list: Entity) -> Vec2 {
    world.bevy_world().get::<ScrollPosition>(list).unwrap().0
}

fn clicked(world: &mut AbyssWorld) -> Vec<Entity> {
    std::mem::take(&mut world.bevy_world_mut().resource_mut::<Clicked>().0)
}

fn pressed(world: &mut AbyssWorld) -> Vec<Entity> {
    let mut pressed = world.bevy_world_mut().query_filtered::<Entity, With<Pressed>>();
    pressed.iter(world.bevy_world()).collect()
}

/// A finger pressed on a row and moved up drags the list: once it has gone past the slop, the
/// content moves as far as it does, and no further than the end. The row it pressed is not clicked
/// and no longer looks pressed; a tap on a row afterwards clicks it and scrolls nothing.
#[test]
fn a_finger_drags_a_list_and_clicks_nothing_it_carried() {
    let (mut world, list, rows) = a_list();
    // The second step of 10 goes past the slop, and the 18 after it move the content.
    let at = drag(&mut world, Vec2::new(250.0, 150.0), Vec2::new(0.0, -10.0), 20);
    assert!(pressed(&mut world).is_empty(), "let go of as the list took it");
    frames(&mut world, 5);
    finger(&mut world, TouchPhase::Ended, at);
    frames(&mut world, 3);
    assert!((scrolled(&world, list).y - 180.0).abs() < 0.01, "{}", scrolled(&world, list));
    assert_eq!(clicked(&mut world), [], "held still before it was let go: no fling, no click");

    tap(&mut world, Vec2::new(250.0, 250.0));
    assert_eq!(clicked(&mut world), [rows[3]], "the fourth row, now under 250");
    assert!((scrolled(&world, list).y - 180.0).abs() < 0.01);

    world.bevy_world_mut().get_mut::<ScrollPosition>(list).unwrap().0.y = 700.0;
    frames(&mut world, 2);
    let at = drag(&mut world, Vec2::new(250.0, 290.0), Vec2::new(0.0, -10.0), 20);
    frames(&mut world, 5);
    finger(&mut world, TouchPhase::Ended, at);
    frames(&mut world, 3);
    let end = scrollbar::range_of(world.bevy_world().get::<ComputedNode>(list).unwrap()).y;
    assert_eq!(scrolled(&world, list).y, end, "to its end and no further");
    assert_eq!(clicked(&mut world), []);
}

/// A checkbox carried by a drag is not flipped, though a checkbox flips on any click Bevy makes
/// of a press and its release (bevy_ui_widgets 0.20.1, `src/checkbox.rs:67-83`).
#[test]
fn a_checkbox_carried_by_a_drag_is_not_flipped() {
    let (mut world, list, rows) = a_list();
    // The third step of 5 goes past the slop, and the 5 after it move the content.
    let at = drag(&mut world, Vec2::new(250.0, 250.0), Vec2::new(0.0, -5.0), 8);
    frames(&mut world, 5);
    finger(&mut world, TouchPhase::Ended, at);
    frames(&mut world, 3);
    assert!((scrolled(&world, list).y - 25.0).abs() < 0.01, "{}", scrolled(&world, list));
    assert_eq!(clicked(&mut world), [], "the checkbox under the finger all along");

    tap(&mut world, Vec2::new(250.0, 250.0));
    assert_eq!(clicked(&mut world), [rows[1]], "tapped, it flips");
}

/// A press that moves less than the slop is the row's: it is clicked and the list does not move.
#[test]
fn a_press_moved_less_than_the_slop_is_a_tap() {
    let (mut world, list, rows) = a_list();
    let at = drag(&mut world, Vec2::new(250.0, 150.0), Vec2::new(1.5, -1.5), 4);
    finger(&mut world, TouchPhase::Ended, at);
    frames(&mut world, 2);
    assert_eq!(scrolled(&world, list), Vec2::ZERO);
    assert_eq!(clicked(&mut world), [rows[0]]);
}

/// Let go of while moving, the list goes on at the finger's speed and slows as a phone's does, by
/// the clock, until it stops: 20 pixels a frame of 16 milliseconds is 1250 a second, which goes on
/// for 1250 / (1000 x ln(1 / 0.998)) = 624 pixels, less the bit under the speed it stops at.
#[test]
fn a_list_let_go_of_while_moving_is_flung_and_slows_to_a_stop() {
    let (mut world, list, _) = a_list();
    let at = drag(&mut world, Vec2::new(250.0, 280.0), Vec2::new(0.0, -20.0), 6);
    let let_go = scrolled(&world, list).y;
    assert!((let_go - 100.0).abs() < 0.01, "five steps past the slop: {let_go}");
    finger(&mut world, TouchPhase::Ended, at);

    let mut steps = Vec::new();
    let mut was = let_go;
    for frame in 0..40 {
        if frame > 0 {
            frames(&mut world, 1);
        }
        let now = scrolled(&world, list).y;
        steps.push(now - was);
        was = now;
    }
    assert!(steps[0] > 15.0 && steps[0] < 20.0, "the finger's speed at first: {steps:?}");
    assert!(steps.windows(2).all(|pair| pair[1] < pair[0]), "slowing: {steps:?}");
    frames(&mut world, 200);
    assert!(world.bevy_world().get::<Flung>(list).is_none(), "stopped");
    let went = scrolled(&world, list).y - let_go;
    assert!((went - 619.0).abs() < 10.0, "{went}");
}

/// A list hidden while it is dragged or flung stays where it was, and is shown again there: hidden,
/// it is laid out with no size, which would clamp it back to its start.
#[test]
fn a_list_hidden_while_dragged_or_flung_is_shown_again_where_it_was() {
    let (mut world, list, _) = a_list();
    let hide = |world: &mut AbyssWorld, hidden: bool| {
        world.bevy_world_mut().get_mut::<Node>(list).unwrap().display =
            if hidden { bevy_ui::Display::None } else { bevy_ui::Display::Flex };
    };
    let at = drag(&mut world, Vec2::new(250.0, 280.0), Vec2::new(0.0, -10.0), 10);
    hide(&mut world, true);
    // Dragged on once more before the layout hides it.
    let mut at = at + Vec2::new(0.0, -10.0);
    finger(&mut world, TouchPhase::Moved, at);
    let hidden = scrolled(&world, list).y;
    assert!((hidden - 90.0).abs() < 0.01, "{hidden}");
    for _ in 0..5 {
        at.y -= 10.0;
        finger(&mut world, TouchPhase::Moved, at);
    }
    finger(&mut world, TouchPhase::Ended, at);
    frames(&mut world, 10);
    assert_eq!(scrolled(&world, list).y, hidden, "left where it was hidden");
    hide(&mut world, false);
    frames(&mut world, 3);
    assert_eq!(scrolled(&world, list).y, hidden, "shown there");

    let at = drag(&mut world, Vec2::new(250.0, 280.0), Vec2::new(0.0, -20.0), 6);
    finger(&mut world, TouchPhase::Ended, at);
    frames(&mut world, 3);
    hide(&mut world, true);
    // Flung on once more before the layout hides it.
    frames(&mut world, 1);
    let hidden = scrolled(&world, list).y;
    frames(&mut world, 10);
    assert!(world.bevy_world().get::<Flung>(list).is_none(), "stopped");
    assert_eq!(scrolled(&world, list).y, hidden);
    hide(&mut world, false);
    frames(&mut world, 3);
    assert_eq!(scrolled(&world, list).y, hidden);
}

/// A press on a list flung fast catches it: the list stops where it is, and the row it carried under
/// the finger is not clicked. Scrolled by anything else - the wheel, focus, the game - one stops too.
#[test]
fn a_press_catches_a_flung_list_and_clicks_nothing() {
    let (mut world, list, _) = a_list();
    let at = drag(&mut world, Vec2::new(250.0, 280.0), Vec2::new(0.0, -20.0), 6);
    finger(&mut world, TouchPhase::Ended, at);
    frames(&mut world, 3);
    finger(&mut world, TouchPhase::Started, Vec2::new(250.0, 150.0));
    let caught = scrolled(&world, list).y;
    frames(&mut world, 3);
    finger(&mut world, TouchPhase::Ended, Vec2::new(250.0, 150.0));
    frames(&mut world, 10);
    assert!((scrolled(&world, list).y - caught).abs() < 0.01, "stopped where it was caught");
    assert_eq!(clicked(&mut world), []);

    let at = drag(&mut world, Vec2::new(250.0, 150.0), Vec2::new(0.0, 10.0), 6);
    finger(&mut world, TouchPhase::Ended, at);
    frames(&mut world, 2);
    assert!(world.bevy_world().get::<Flung>(list).is_some(), "flung back up");
    world.bevy_world_mut().get_mut::<ScrollPosition>(list).unwrap().0.y += 30.0;
    frames(&mut world, 1);
    assert!(world.bevy_world().get::<Flung>(list).is_none(), "the game scrolled it");
}

/// The innermost list that scrolls the way the finger moves most takes the drag: across the row
/// that scrolls across, it scrolls; down it, the list around it does.
#[test]
fn the_innermost_list_that_scrolls_the_way_the_finger_moves_takes_it() {
    let (mut world, list, rows) = a_list();
    world.bevy_world_mut().get_mut::<ScrollPosition>(list).unwrap().0.y = 150.0;
    frames(&mut world, 2);
    let across = rows[2];
    // The row across is at 200 to 300 in the list, shown at 150 to 250 scrolled 150.
    let at = drag(&mut world, Vec2::new(300.0, 200.0), Vec2::new(-10.0, 1.0), 11);
    frames(&mut world, 5);
    finger(&mut world, TouchPhase::Ended, at);
    frames(&mut world, 2);
    // The second step of 10 goes past the slop, and the 9 after it move the content.
    assert!((scrolled(&world, across).x - 90.0).abs() < 0.01, "{}", scrolled(&world, across));
    assert!((scrolled(&world, list).y - 150.0).abs() < 0.01, "{}", scrolled(&world, list));

    let at = drag(&mut world, Vec2::new(300.0, 200.0), Vec2::new(1.0, 10.0), 11);
    frames(&mut world, 5);
    finger(&mut world, TouchPhase::Ended, at);
    frames(&mut world, 2);
    assert!((scrolled(&world, list).y - 60.0).abs() < 0.01, "{}", scrolled(&world, list));
    assert!((scrolled(&world, across).x - 90.0).abs() < 0.01, "{}", scrolled(&world, across));
    assert_eq!(clicked(&mut world), []);
}

/// A drag pressed on a slider is the slider's, not the list's around it.
#[test]
fn a_drag_on_a_slider_in_a_list_is_the_sliders() {
    let (mut world, list, rows) = a_list();
    world
        .bevy_world_mut()
        .entity_mut(rows[0])
        .remove::<Button>()
        .insert(bevy_ui_widgets::Slider::default());
    frames(&mut world, 2);
    let at = drag(&mut world, Vec2::new(250.0, 150.0), Vec2::new(0.0, -10.0), 10);
    frames(&mut world, 5);
    finger(&mut world, TouchPhase::Ended, at);
    frames(&mut world, 2);
    assert_eq!(scrolled(&world, list), Vec2::ZERO);
}

/// Puts the cursor at `at`, a point of the interface, for a frame.
fn point_at(world: &mut AbyssWorld, at: Vec2) {
    let at = on_screen(world, at);
    let mut windows = world
        .bevy_world_mut()
        .query_filtered::<&mut bevy_window::Window, With<bevy_window::PrimaryWindow>>();
    windows.single_mut(world.bevy_world_mut()).unwrap().set_cursor_position(Some(at));
    frames(world, 1);
}

/// The mouse drags a list as a finger does, so the Game panel tries it as a phone would.
#[test]
fn the_mouse_drags_a_list_as_a_finger_does() {
    let (mut world, list, _) = a_list();
    point_at(&mut world, Vec2::new(250.0, 250.0));
    inject_mouse_button(world.bevy_world_mut(), crate::input::mouse_button::LEFT, true).unwrap();
    frames(&mut world, 1);
    for step in 1..=11 {
        point_at(&mut world, Vec2::new(250.0, 250.0 - 10.0 * step as f32));
    }
    frames(&mut world, 5);
    inject_mouse_button(world.bevy_world_mut(), crate::input::mouse_button::LEFT, false).unwrap();
    frames(&mut world, 2);
    assert!((scrolled(&world, list).y - 90.0).abs() < 0.01, "{}", scrolled(&world, list));
    assert_eq!(clicked(&mut world), []);
}

/// A press on a row half scrolled out of the list focuses it and leaves the list where it is, so a
/// finger starting a drag on it does not see the list jump. The first row has focus already, as a
/// modal document gives its first element.
#[test]
fn a_press_leaves_a_list_where_it_is() {
    let (mut world, list, rows) = a_list();
    // Shown 150 to 350 of the list: the fourth row, 300 to 400, half of it at the bottom.
    world.bevy_world_mut().get_mut::<ScrollPosition>(list).unwrap().0.y = 150.0;
    frames(&mut world, 2);
    finger(&mut world, TouchPhase::Started, Vec2::new(250.0, 270.0));
    frames(&mut world, 3);
    assert_eq!(
        world.bevy_world().resource::<bevy_input_focus::InputFocus>().get(),
        Some(rows[3]),
        "focused"
    );
    assert!((scrolled(&world, list).y - 150.0).abs() < 0.01, "{}", scrolled(&world, list));
    finger(&mut world, TouchPhase::Ended, Vec2::new(250.0, 270.0));
    frames(&mut world, 2);
    assert_eq!(clicked(&mut world), [rows[3]]);
    assert!((scrolled(&world, list).y - 150.0).abs() < 0.01, "{}", scrolled(&world, list));
}
