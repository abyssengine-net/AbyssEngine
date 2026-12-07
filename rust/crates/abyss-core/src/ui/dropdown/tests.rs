//! A dropdown shown in a document: its label, opening under its field or in the middle of the
//! screen, the keys and the pointer, its options set from code, and the classes a sheet draws it by.

use bevy_camera::visibility::Visibility;
use bevy_camera::{Camera, Camera2d};
use bevy_flair::style::components::ClassList;
use bevy_input_focus::InputFocus;
use bevy_math::Vec2;
use bevy_ui::widget::Text;
use bevy_ui::{
    ComputedNode, FlexDirection, GlobalZIndex, Node, PositionType, UiGlobalTransform, Val,
};
use serde_json::json;

use super::*;
use crate::input::Key;
use crate::input::actions::{ActionSet, InputActions, inject_key, inject_mouse_button};
use crate::ui::controls::{ValueKind, set_value, value_of};
use crate::ui::{UiDocument, UiEvents, UiStyleSheets, UiTouch, show};
use crate::world::{AbyssWorld, WorldSetup};

/// The UI map as a game that says nothing has it: Navigate on the arrows, Submit on Enter, Cancel on
/// Escape.
fn actions() -> ActionSet {
    let id = |n: u64| format!("{n:016x}");
    let file = json!({"abyssInput": 1, "maps": [
        {"id": id(4), "name": "UI", "priority": 10, "enabled": false, "actions": [
            {"id": id(5), "name": "Navigate", "type": "Vector2", "bindings": [
                {"id": id(6), "composite": {"up": {"key": "ArrowUp"}, "down": {"key": "ArrowDown"}, "left": {"key": "ArrowLeft"}, "right": {"key": "ArrowRight"}}},
            ]},
            {"id": id(9), "name": "Submit", "type": "Button", "bindings": [{"id": id(10), "key": "Enter"}]},
            {"id": id(12), "name": "Cancel", "type": "Button", "bindings": [{"id": id(13), "key": "Escape"}]},
        ]},
    ]});
    ActionSet::parse(&file.to_string()).unwrap()
}

/// A shown document's dropdown and its parts.
struct Shown {
    root: Entity,
    other: Entity,
    dropdown: Entity,
    label: Entity,
    list: Entity,
    options: [Entity; 3],
}

/// A world with a 1280 by 720 window and a camera drawing it, reading files from `folder` where it is
/// given, and a document shown: a dropdown 200 by 40 at `at` - options A, B and C, B picked, opening
/// as `opens` says - and a button beside it. Modal, so the UI map is on and the keys move focus in it.
fn shown(
    folder: Option<&std::path::Path>,
    at: Vec2,
    opens: UiDropdownOpens,
    sheets: &[&str],
) -> (AbyssWorld, Shown) {
    shown_as(folder, at, opens, sheets, true)
}

/// As [`shown`], the document modal or not: not, and the UI map stays off, as a game that never
/// turns it on has it.
fn shown_as(
    folder: Option<&std::path::Path>,
    at: Vec2,
    opens: UiDropdownOpens,
    sheets: &[&str],
    modal: bool,
) -> (AbyssWorld, Shown) {
    let mut abyss =
        AbyssWorld::with(&WorldSetup::assets(folder.map(|folder| folder.to_str().unwrap())))
            .unwrap();
    abyss.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
    abyss.update_bevy().unwrap();
    let bevy = abyss.bevy_world_mut();
    bevy.resource_mut::<InputActions>().use_set(actions());
    let window = bevy_window::Window::default();
    let size = Vec2::new(window.resolution.width(), window.resolution.height());
    bevy.spawn((window, bevy_window::PrimaryWindow));
    let mut camera = Camera::default();
    camera.computed.target_info =
        Some(bevy_camera::RenderTargetInfo { physical_size: size.as_uvec2(), scale_factor: 1.0 });
    bevy.spawn((Camera2d, camera));

    let root = bevy
        .spawn(Node {
            width: Val::Percent(100.0),
            height: Val::Percent(100.0),
            flex_direction: FlexDirection::Column,
            ..Node::default()
        })
        .id();
    if !sheets.is_empty() {
        let sheets = sheets.iter().map(|path| (*path).to_owned()).collect();
        bevy.entity_mut(root).insert(UiStyleSheets { sheets });
    }
    let dropdown = bevy
        .spawn((
            Node {
                position_type: PositionType::Absolute,
                left: Val::Px(at.x),
                top: Val::Px(at.y),
                width: Val::Px(200.0),
                height: Val::Px(40.0),
                ..Node::default()
            },
            UiDropdown { picked: 1, opens },
            UiClasses("dropdown".into()),
            ChildOf(root),
        ))
        .id();
    let label =
        bevy.spawn((Node::default(), Text::new("words"), UiDropdownLabel, ChildOf(dropdown))).id();
    let list = bevy
        .spawn((
            Node {
                position_type: PositionType::Absolute,
                flex_direction: FlexDirection::Column,
                ..Node::default()
            },
            UiDropdownList,
            UiClasses("dropdown-list".into()),
            ChildOf(dropdown),
        ))
        .id();
    let option = |bevy: &mut World, words: &str| {
        bevy.spawn((
            Node { width: Val::Px(120.0), height: Val::Px(30.0), ..Node::default() },
            Text::new(words),
            UiDropdownOption,
            UiClasses("dropdown-option".into()),
            ChildOf(list),
        ))
        .id()
    };
    let options = [option(bevy, "A"), option(bevy, "B"), option(bevy, "C")];
    let other = bevy
        .spawn((
            Node { width: Val::Px(100.0), height: Val::Px(40.0), ..Node::default() },
            bevy_ui_widgets::Button,
            ChildOf(root),
        ))
        .id();
    let owner = bevy.spawn(UiDocument { document: [1, 1], modal, ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    frames(&mut abyss, 3);
    (abyss, Shown { root, other, dropdown, label, list, options })
}

fn frames(world: &mut AbyssWorld, count: usize) {
    for _ in 0..count {
        world.update_bevy().unwrap();
    }
}

/// A key pressed and let go of, a frame each.
fn tap(world: &mut AbyssWorld, key: Key) {
    inject_key(world.bevy_world_mut(), key, true);
    frames(world, 1);
    inject_key(world.bevy_world_mut(), key, false);
    frames(world, 1);
}

fn events(world: &mut AbyssWorld) -> Vec<(Entity, u32, f32)> {
    let mut heard = world.bevy_world_mut().resource_mut::<UiEvents>();
    heard
        .take()
        .iter()
        .map(|event| (Entity::from_bits(event.entity), event.kind, event.value))
        .collect()
}

fn focus(world: &AbyssWorld) -> Option<Entity> {
    world.bevy_world().resource::<InputFocus>().get()
}

fn classes(world: &AbyssWorld, entity: Entity) -> String {
    world.bevy_world().get::<ClassList>(entity).map(|list| format!("{list:?}")).unwrap_or_default()
}

fn has_class(world: &AbyssWorld, entity: Entity, class: &'static str) -> bool {
    world.bevy_world().get::<ClassList>(entity).is_some_and(|list| list.contains(class))
}

/// Where `entity` is drawn, its box in logical pixels.
fn drawn(world: &AbyssWorld, entity: Entity) -> bevy_math::Rect {
    let bevy = world.bevy_world();
    let node = bevy.get::<ComputedNode>(entity).unwrap();
    let global = bevy.get::<UiGlobalTransform>(entity).unwrap();
    bevy_math::Rect::from_center_size(
        global.translation * node.inverse_scale_factor,
        node.size() * node.inverse_scale_factor,
    )
}

/// How big the screen is in the interface's own pixels: the window's laid out for the reference
/// resolution, 1920 by 1080 (`crate::ui::pointer`).
fn screen(world: &AbyssWorld, entity: Entity) -> Vec2 {
    world.bevy_world().get::<bevy_ui::ComputedUiRenderTargetInfo>(entity).unwrap().logical_size()
}

/// A point of the interface where it is in the window, as the cursor is given.
fn in_window(world: &AbyssWorld, at: Vec2) -> Vec2 {
    at * world.bevy_world().resource::<bevy_ui::UiScale>().0
}

fn visible(world: &AbyssWorld, entity: Entity) -> bool {
    world.bevy_world().get::<Visibility>(entity) != Some(&Visibility::Hidden)
}

/// A dropdown says its picked option in its label, that option alone checked, its list hidden; its
/// value is the option's place, set from code to another, unheard, and kept among its options.
#[test]
fn a_dropdown_says_its_picked_option() {
    let (mut world, shown) =
        shown(None, Vec2::new(100.0, 100.0), UiDropdownOpens::UnderTheField, &[]);
    let bevy = world.bevy_world();
    assert_eq!(bevy.get::<Text>(shown.label).unwrap().0, "B");
    assert!(!visible(&world, shown.list), "its list hidden until it opens");
    let checked: Vec<bool> = shown
        .options
        .iter()
        .map(|&option| bevy.get::<bevy_ui::Checked>(option).is_some())
        .collect();
    assert_eq!(checked, [false, true, false]);
    assert_eq!(value_of(bevy, shown.dropdown).unwrap(), (ValueKind::Dropdown, 1.0));

    assert_eq!(
        set_value(world.bevy_world_mut(), shown.dropdown, 2.0).unwrap(),
        ValueKind::Dropdown
    );
    frames(&mut world, 1);
    assert_eq!(world.bevy_world().get::<Text>(shown.label).unwrap().0, "C");
    set_value(world.bevy_world_mut(), shown.dropdown, 9.0).unwrap();
    assert_eq!(
        value_of(world.bevy_world(), shown.dropdown).unwrap().1,
        2.0,
        "the last where there are fewer"
    );
    assert!(events(&mut world).is_empty(), "code's own change is not heard");

    // An option's words changed - a language changed, say - are what the label says.
    world.bevy_world_mut().get_mut::<Text>(shown.options[2]).unwrap().0 = "Ce".into();
    frames(&mut world, 1);
    assert_eq!(world.bevy_world().get::<Text>(shown.label).unwrap().0, "Ce");
}

/// Opened, a dropdown's list is shown under its field the frame it opens, as wide as it at the least,
/// over every document and every clip; the dropdown is `open` and its list `under`; focus is on the
/// picked option. Closed, all of it is as it was.
#[test]
fn a_dropdown_opens_under_its_field() {
    let (mut world, shown) = shown(None, Vec2::new(100.0, 100.0), UiDropdownOpens::Auto, &[]);
    open(world.bevy_world_mut(), shown.dropdown, false).unwrap();
    frames(&mut world, 1);
    let first_frame = drawn(&world, shown.list);
    frames(&mut world, 1);
    assert!(
        (first_frame.center() - drawn(&world, shown.list).center()).length() < 0.5,
        "drawn where it opens the frame it opens: {first_frame:?}"
    );
    assert!(visible(&world, shown.list));
    assert!(
        world.bevy_world().get::<OverrideClip>(shown.list).is_some(),
        "over a scroll view it is in"
    );
    assert!(has_class(&world, shown.dropdown, "open"), "{}", classes(&world, shown.dropdown));
    assert!(has_class(&world, shown.list, "under") && !has_class(&world, shown.list, "centered"));
    assert_eq!(world.bevy_world().get::<GlobalZIndex>(shown.list), Some(&GlobalZIndex(LIST_ORDER)));
    assert_eq!(focus(&world), Some(shown.options[1]));

    let field = drawn(&world, shown.dropdown);
    let list = drawn(&world, shown.list);
    assert!((list.min.y - (field.max.y + GAP)).abs() < 0.5, "under it: {list:?} {field:?}");
    assert!((list.min.x - field.min.x).abs() < 0.5, "its start at the field's: {list:?} {field:?}");
    assert!(list.width() >= field.width() - 0.5, "as wide as the field at the least: {list:?}");
    let first = drawn(&world, shown.options[0]);
    assert!((first.min.y - list.min.y).abs() < 0.5, "its options moved with it: {first:?}");

    close(world.bevy_world_mut(), shown.dropdown, true).unwrap();
    frames(&mut world, 2);
    assert!(!visible(&world, shown.list));
    assert!(!has_class(&world, shown.dropdown, "open") && !has_class(&world, shown.list, "under"));
    assert!(world.bevy_world().get::<GlobalZIndex>(shown.list).is_none());
    assert!(world.bevy_world().get::<OverrideClip>(shown.list).is_none());
    assert_eq!(world.bevy_world().get::<Node>(shown.list).unwrap().min_width, Val::Auto);
    assert_eq!(
        world.bevy_world().get::<UiTransform>(shown.list).unwrap().translation,
        Val2::ZERO,
        "where it was"
    );
    assert_eq!(focus(&world), Some(shown.dropdown));
    assert!(is_open(world.bevy_world(), shown.dropdown).is_ok_and(|open| !open));
    assert!(is_open(world.bevy_world(), shown.other).is_err(), "a button is no dropdown");
}

/// A dropdown near the bottom of the screen opens its list above it; one near its right edge keeps its
/// list on the screen.
#[test]
fn a_list_with_no_room_below_opens_above() {
    let (mut world, shown) =
        shown(None, Vec2::new(1800.0, 1030.0), UiDropdownOpens::UnderTheField, &[]);
    open(world.bevy_world_mut(), shown.dropdown, false).unwrap();
    frames(&mut world, 2);
    let field = drawn(&world, shown.dropdown);
    let list = drawn(&world, shown.list);
    let screen = screen(&world, shown.dropdown);
    assert!((list.max.y - (field.min.y - GAP)).abs() < 0.5, "above it: {list:?} {field:?}");
    assert!(list.max.x <= screen.x - MARGIN + 0.5, "on the screen: {list:?} {screen:?}");
}

/// A right-to-left dropdown's list wider than its field opens from the field's right edge, its end at
/// the field's end.
#[test]
fn a_right_to_left_list_opens_from_the_fields_right() {
    let (mut world, shown) =
        shown(None, Vec2::new(600.0, 100.0), UiDropdownOpens::UnderTheField, &[]);
    world.bevy_world_mut().get_mut::<Node>(shown.options[0]).unwrap().width = Val::Px(320.0);
    world.bevy_world_mut().get_mut::<Node>(shown.dropdown).unwrap().direction =
        InlineDirection::Rtl;
    frames(&mut world, 1);
    open(world.bevy_world_mut(), shown.dropdown, false).unwrap();
    frames(&mut world, 2);
    let field = drawn(&world, shown.dropdown);
    let list = drawn(&world, shown.list);
    assert!(list.width() > field.width() + 50.0, "wider than its field: {list:?} {field:?}");
    assert!((list.max.x - field.max.x).abs() < 0.5, "its end at the field's: {list:?} {field:?}");
}

/// A dropdown that opens centered, or as the screen suits on a touch screen, shows its list in the
/// middle of the screen over a backdrop across it, the list `centered`; a press on the backdrop's
/// place closes it, and the backdrop goes.
#[test]
fn a_dropdown_on_a_touch_screen_opens_in_the_middle() {
    let (mut world, shown) = shown(None, Vec2::new(100.0, 100.0), UiDropdownOpens::Auto, &[]);
    world.bevy_world_mut().insert_resource(UiTouch(true));
    frames(&mut world, 2);
    open(world.bevy_world_mut(), shown.dropdown, false).unwrap();
    frames(&mut world, 2);
    assert!(has_class(&world, shown.list, "centered") && !has_class(&world, shown.list, "under"));
    let list = drawn(&world, shown.list);
    let screen = screen(&world, shown.dropdown);
    assert!((list.center() - screen / 2.0).length() < 0.5, "in the middle: {list:?} {screen:?}");
    let mut backdrops = world.bevy_world_mut().query_filtered::<Entity, With<DropdownBackdrop>>();
    let backdrop = backdrops.single(world.bevy_world()).unwrap();
    let over = drawn(&world, backdrop);
    assert!(
        over.min.length() < 0.5 && (over.max - screen).length() < 0.5,
        "across the screen: {over:?}"
    );
    assert!(has_class(&world, backdrop, "dropdown-backdrop"));

    close(world.bevy_world_mut(), shown.dropdown, true).unwrap();
    frames(&mut world, 1);
    assert!(world.bevy_world().get_entity(backdrop).is_err(), "the backdrop goes");

    // Told to open centered, it does so on any screen.
    world.bevy_world_mut().insert_resource(UiTouch(false));
    world.bevy_world_mut().get_mut::<UiDropdown>(shown.dropdown).unwrap().opens =
        UiDropdownOpens::Centered;
    open(world.bevy_world_mut(), shown.dropdown, false).unwrap();
    frames(&mut world, 2);
    assert!(has_class(&world, shown.list, "centered"));
}

/// Every shown document's top has the class `touch` while the game is on a touch screen, one shown
/// after too, which code asking sees, and which a class code gives the top keeps; and not once it is
/// not.
#[test]
fn a_touch_screens_documents_have_the_class_touch() {
    use crate::ui::style::{ClassChange, change_class};

    let (mut world, shown) = shown(None, Vec2::new(100.0, 100.0), UiDropdownOpens::Auto, &[]);
    assert!(!has_class(&world, shown.root, "touch"));
    world.bevy_world_mut().insert_resource(UiTouch(true));
    frames(&mut world, 2);
    assert!(has_class(&world, shown.root, "touch"), "{}", classes(&world, shown.root));
    assert!(!has_class(&world, shown.dropdown, "touch"), "its top alone");
    assert!(change_class(world.bevy_world_mut(), shown.root, "touch", ClassChange::Has).unwrap());
    change_class(world.bevy_world_mut(), shown.root, "menu", ClassChange::Add).unwrap();
    frames(&mut world, 2);
    assert!(
        has_class(&world, shown.root, "menu") && has_class(&world, shown.root, "touch"),
        "{}",
        classes(&world, shown.root)
    );

    let bevy = world.bevy_world_mut();
    let later = bevy.spawn(Node::default()).id();
    let owner = bevy.spawn(UiDocument { document: [2, 2], ..UiDocument::default() }).id();
    show(bevy, later, owner).unwrap();
    frames(&mut world, 3);
    assert!(has_class(&world, later, "touch"), "shown after: {}", classes(&world, later));
    world.bevy_world_mut().insert_resource(UiTouch(false));
    frames(&mut world, 2);
    assert!(!has_class(&world, shown.root, "touch"));
}

/// The keys: Left and Right step a closed dropdown, heard; Submit opens it with the ring shown, Down
/// and Up move along its options, Submit picks one, heard, and closes it, focus back on it; Cancel
/// closes it as it was, heard by no modal document.
#[test]
fn the_keys_step_open_move_pick_and_cancel() {
    let (mut world, shown) =
        shown(None, Vec2::new(100.0, 100.0), UiDropdownOpens::UnderTheField, &[]);
    world
        .bevy_world_mut()
        .resource_mut::<InputFocus>()
        .set(shown.dropdown, bevy_input_focus::FocusCause::Navigated);
    tap(&mut world, Key::ArrowRight);
    assert_eq!(events(&mut world), [(shown.dropdown, ui_event_kind::CHANGED, 2.0)]);
    tap(&mut world, Key::ArrowRight);
    assert!(events(&mut world).is_empty(), "none past the last");
    tap(&mut world, Key::ArrowLeft);
    tap(&mut world, Key::ArrowLeft);
    assert_eq!(world.bevy_world().get::<UiDropdown>(shown.dropdown).unwrap().picked, 0);
    events(&mut world);

    tap(&mut world, Key::Enter);
    assert!(is_open(world.bevy_world(), shown.dropdown).unwrap());
    assert_eq!(focus(&world), Some(shown.options[0]));
    assert!(world.bevy_world().resource::<bevy_input_focus::InputFocusVisible>().0, "its ring");
    tap(&mut world, Key::ArrowDown);
    tap(&mut world, Key::ArrowDown);
    assert_eq!(focus(&world), Some(shown.options[2]));
    tap(&mut world, Key::ArrowUp);
    assert_eq!(focus(&world), Some(shown.options[1]));
    tap(&mut world, Key::Enter);
    assert!(!is_open(world.bevy_world(), shown.dropdown).unwrap());
    assert_eq!(world.bevy_world().get::<UiDropdown>(shown.dropdown).unwrap().picked, 1);
    assert_eq!(events(&mut world), [(shown.dropdown, ui_event_kind::CHANGED, 1.0)]);
    assert_eq!(focus(&world), Some(shown.dropdown));

    tap(&mut world, Key::Enter);
    tap(&mut world, Key::ArrowDown);
    tap(&mut world, Key::Escape);
    assert!(!is_open(world.bevy_world(), shown.dropdown).unwrap());
    assert_eq!(
        world.bevy_world().get::<UiDropdown>(shown.dropdown).unwrap().picked,
        1,
        "as it was"
    );
    assert!(events(&mut world).is_empty());
    assert_eq!(focus(&world), Some(shown.dropdown));
}

/// An open dropdown closes as focus leaves it for something else, and focus given to one of a
/// closed dropdown's options goes to the dropdown.
#[test]
fn a_dropdown_closes_as_focus_leaves_it() {
    let (mut world, shown) =
        shown(None, Vec2::new(100.0, 100.0), UiDropdownOpens::UnderTheField, &[]);
    open(world.bevy_world_mut(), shown.dropdown, false).unwrap();
    frames(&mut world, 1);
    world
        .bevy_world_mut()
        .resource_mut::<InputFocus>()
        .set(shown.other, bevy_input_focus::FocusCause::Navigated);
    frames(&mut world, 1);
    assert!(!is_open(world.bevy_world(), shown.dropdown).unwrap());
    assert_eq!(focus(&world), Some(shown.other), "focus left where it went");

    world
        .bevy_world_mut()
        .resource_mut::<InputFocus>()
        .set(shown.options[0], bevy_input_focus::FocusCause::Navigated);
    frames(&mut world, 1);
    assert_eq!(focus(&world), Some(shown.dropdown));
}

/// With the UI map off, as in a document that is not modal in a game that never turns the map on, a
/// dropdown that has focus hears its own keys, as a list on a web page does: the arrows step its pick,
/// Enter opens it, Up and Down move along its list, Enter picks, and Escape closes it as it was.
#[test]
fn a_dropdown_hears_its_own_keys_with_the_ui_map_off() {
    let (mut world, shown) =
        shown_as(None, Vec2::new(100.0, 100.0), UiDropdownOpens::UnderTheField, &[], false);
    {
        let mut actions = world.bevy_world_mut().resource_mut::<InputActions>();
        let ui = actions.set().maps().iter().position(|map| map.name == "UI").unwrap() as u32;
        assert!(!actions.map_enabled(0, ui).unwrap(), "off");
    }
    world
        .bevy_world_mut()
        .resource_mut::<InputFocus>()
        .set(shown.dropdown, bevy_input_focus::FocusCause::Navigated);
    tap(&mut world, Key::ArrowDown);
    assert_eq!(events(&mut world), [(shown.dropdown, ui_event_kind::CHANGED, 2.0)]);
    tap(&mut world, Key::ArrowUp);
    tap(&mut world, Key::ArrowLeft);
    assert_eq!(world.bevy_world().get::<UiDropdown>(shown.dropdown).unwrap().picked, 0);
    tap(&mut world, Key::ArrowRight);
    assert_eq!(world.bevy_world().get::<UiDropdown>(shown.dropdown).unwrap().picked, 1);
    events(&mut world);

    tap(&mut world, Key::Enter);
    assert!(is_open(world.bevy_world(), shown.dropdown).unwrap(), "opened");
    assert_eq!(focus(&world), Some(shown.options[1]), "on its pick");
    tap(&mut world, Key::ArrowDown);
    assert_eq!(focus(&world), Some(shown.options[2]));
    tap(&mut world, Key::ArrowUp);
    tap(&mut world, Key::ArrowUp);
    assert_eq!(focus(&world), Some(shown.options[0]));
    tap(&mut world, Key::Enter);
    assert!(!is_open(world.bevy_world(), shown.dropdown).unwrap());
    assert_eq!(events(&mut world), [(shown.dropdown, ui_event_kind::CHANGED, 0.0)]);
    assert_eq!(focus(&world), Some(shown.dropdown));

    tap(&mut world, Key::Space);
    assert!(is_open(world.bevy_world(), shown.dropdown).unwrap(), "Space opens it too");
    tap(&mut world, Key::ArrowDown);
    tap(&mut world, Key::Escape);
    assert!(!is_open(world.bevy_world(), shown.dropdown).unwrap());
    assert_eq!(
        world.bevy_world().get::<UiDropdown>(shown.dropdown).unwrap().picked,
        0,
        "as it was"
    );
    assert!(events(&mut world).is_empty());
    assert_eq!(focus(&world), Some(shown.dropdown));
}

/// With the UI map off, an arrow held on a dropdown goes on stepping its pick, and one held in its
/// open list goes on moving: once as it is pressed, again after a moment, as a key held does.
#[test]
fn an_arrow_held_goes_on_with_the_ui_map_off() {
    let (mut world, shown) =
        shown_as(None, Vec2::new(100.0, 100.0), UiDropdownOpens::UnderTheField, &[], false);
    // Each frame a twentieth of a second, so a test counts frames, not a busy machine's time.
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(
        std::time::Duration::from_millis(50),
    ));
    world
        .bevy_world_mut()
        .resource_mut::<InputFocus>()
        .set(shown.dropdown, bevy_input_focus::FocusCause::Navigated);
    let picked =
        |world: &AbyssWorld| world.bevy_world().get::<UiDropdown>(shown.dropdown).unwrap().picked;
    tap(&mut world, Key::ArrowLeft);
    assert_eq!(picked(&world), 0);

    inject_key(world.bevy_world_mut(), Key::ArrowRight, true);
    frames(&mut world, 1);
    assert_eq!(picked(&world), 1, "at once");
    frames(&mut world, 6);
    assert_eq!(picked(&world), 1, "not again within 0.4 seconds");
    frames(&mut world, 3);
    assert_eq!(picked(&world), 2, "again, as it is held");
    inject_key(world.bevy_world_mut(), Key::ArrowRight, false);
    frames(&mut world, 1);

    tap(&mut world, Key::Enter);
    assert_eq!(focus(&world), Some(shown.options[2]), "open on its pick");
    inject_key(world.bevy_world_mut(), Key::ArrowUp, true);
    frames(&mut world, 1);
    assert_eq!(focus(&world), Some(shown.options[1]), "at once");
    frames(&mut world, 6);
    assert_eq!(focus(&world), Some(shown.options[1]), "not again within 0.4 seconds");
    frames(&mut world, 3);
    assert_eq!(focus(&world), Some(shown.options[0]), "again, as it is held");
    inject_key(world.bevy_world_mut(), Key::ArrowUp, false);
    frames(&mut world, 1);
    assert!(is_open(world.bevy_world(), shown.dropdown).unwrap(), "still open");
}

/// The pointer: a click on the field opens the dropdown, one on an option picks it, heard, and closes
/// it; a click on the field closes an open one; a press anywhere else closes it.
#[test]
fn the_pointer_opens_picks_and_closes() {
    let (mut world, shown) =
        shown(None, Vec2::new(100.0, 100.0), UiDropdownOpens::UnderTheField, &[]);
    let click = |world: &mut AbyssWorld, at: Vec2| {
        let mut windows = world
            .bevy_world_mut()
            .query_filtered::<&mut bevy_window::Window, With<bevy_window::PrimaryWindow>>();
        let at = in_window(world, at);
        windows.single_mut(world.bevy_world_mut()).unwrap().set_cursor_position(Some(at));
        frames(world, 3);
        for down in [true, false] {
            inject_mouse_button(world.bevy_world_mut(), crate::input::mouse_button::LEFT, down)
                .unwrap();
            frames(world, 2);
        }
    };
    let field = drawn(&world, shown.dropdown);
    click(&mut world, field.center());
    assert!(is_open(world.bevy_world(), shown.dropdown).unwrap(), "opened");
    assert!(
        !world.bevy_world().resource::<bevy_input_focus::InputFocusVisible>().0,
        "no ring for a click"
    );
    let third = drawn(&world, shown.options[2]);
    click(&mut world, third.center());
    assert!(!is_open(world.bevy_world(), shown.dropdown).unwrap(), "closed on the pick");
    assert_eq!(world.bevy_world().get::<UiDropdown>(shown.dropdown).unwrap().picked, 2);
    assert_eq!(events(&mut world), [(shown.dropdown, ui_event_kind::CHANGED, 2.0)]);
    assert_eq!(world.bevy_world().get::<Text>(shown.label).unwrap().0, "C");

    click(&mut world, field.center());
    click(&mut world, field.center());
    assert!(!is_open(world.bevy_world(), shown.dropdown).unwrap(), "the field closes it again");

    click(&mut world, field.center());
    click(&mut world, Vec2::new(1400.0, 900.0));
    assert!(!is_open(world.bevy_world(), shown.dropdown).unwrap(), "a press elsewhere closes it");
    assert_eq!(world.bevy_world().get::<UiDropdown>(shown.dropdown).unwrap().picked, 2);
}

/// A press on the field's label let go of on the field beside it - as a sheet that moves the label
/// leaves a pointer held still - opens the dropdown as a click on the field does; pressed on the
/// field and let go of on an option, it stays open, nothing picked.
#[test]
fn a_press_and_a_release_on_two_parts_of_the_field_open_it() {
    let (mut world, shown) =
        shown(None, Vec2::new(100.0, 100.0), UiDropdownOpens::UnderTheField, &[]);
    let press = |world: &mut AbyssWorld, at: Vec2, down: bool| {
        let mut windows = world
            .bevy_world_mut()
            .query_filtered::<&mut bevy_window::Window, With<bevy_window::PrimaryWindow>>();
        let at = in_window(world, at);
        windows.single_mut(world.bevy_world_mut()).unwrap().set_cursor_position(Some(at));
        frames(world, 3);
        inject_mouse_button(world.bevy_world_mut(), crate::input::mouse_button::LEFT, down)
            .unwrap();
        frames(world, 2);
    };
    let label = drawn(&world, shown.label);
    let field = drawn(&world, shown.dropdown);
    let beside = Vec2::new(field.max.x - 10.0, field.center().y);
    assert!(!label.contains(beside), "beside the label");

    press(&mut world, label.center(), true);
    press(&mut world, beside, false);
    assert!(is_open(world.bevy_world(), shown.dropdown).unwrap(), "opened");

    let third = drawn(&world, shown.options[2]);
    press(&mut world, beside, true);
    press(&mut world, third.center(), false);
    assert!(is_open(world.bevy_world(), shown.dropdown).unwrap(), "still open");
    assert_eq!(world.bevy_world().get::<UiDropdown>(shown.dropdown).unwrap().picked, 1);
}

/// Options set from code: each said, a copy of the first made for each more, the rest taken away, the
/// option picked kept where it still is, else the last; a localized option's text let go of.
#[test]
fn options_are_set_from_code() {
    let (mut world, shown) =
        shown(None, Vec2::new(100.0, 100.0), UiDropdownOpens::UnderTheField, &[]);
    world.bevy_world_mut().entity_mut(shown.options[0]).insert(
        crate::ui::localized::LocalizedText {
            table: "00000000000000000000000000000001".into(),
            entry: 3,
            name: "Menu.Low".into(),
        },
    );
    set_options(world.bevy_world_mut(), shown.dropdown, &["Low", "Medium", "High", "Ultra"])
        .unwrap();
    frames(&mut world, 2);
    assert_eq!(
        options(world.bevy_world(), shown.dropdown).unwrap(),
        ["Low", "Medium", "High", "Ultra"]
    );
    assert!(
        world.bevy_world().get::<crate::ui::localized::LocalizedText>(shown.options[0]).is_none()
    );
    assert_eq!(world.bevy_world().get::<Text>(shown.label).unwrap().0, "Medium");
    let made = parts(world.bevy_world(), shown.dropdown).options;
    assert!(has_class(&world, made[3], "dropdown-option"), "a copy of the first");
    assert!(world.bevy_world().get::<crate::ui::DocumentPart>(made[3]).is_some());

    set_value(world.bevy_world_mut(), shown.dropdown, 3.0).unwrap();
    set_options(world.bevy_world_mut(), shown.dropdown, &["Low", "Medium", "High"]).unwrap();
    assert_eq!(
        world.bevy_world().get::<UiDropdown>(shown.dropdown).unwrap().picked,
        2,
        "the last, where it was past them"
    );

    set_options(world.bevy_world_mut(), shown.dropdown, &["Only"]).unwrap();
    frames(&mut world, 1);
    assert_eq!(options(world.bevy_world(), shown.dropdown).unwrap(), ["Only"]);
    assert_eq!(world.bevy_world().get::<UiDropdown>(shown.dropdown).unwrap().picked, 0);
    assert_eq!(world.bevy_world().get::<Text>(shown.label).unwrap().0, "Only");
    assert!(world.bevy_world().get_entity(made[3]).is_err());

    set_options(world.bevy_world_mut(), shown.dropdown, &[]).unwrap();
    set_options(world.bevy_world_mut(), shown.dropdown, &["Again"]).unwrap();
    frames(&mut world, 1);
    assert_eq!(options(world.bevy_world(), shown.dropdown).unwrap(), ["Again"]);
    assert!(
        set_options(world.bevy_world_mut(), shown.other, &["x"]).is_err(),
        "a button is no dropdown"
    );

    // Made while it is open, an option is one the keys reach.
    open(world.bevy_world_mut(), shown.dropdown, false).unwrap();
    set_options(world.bevy_world_mut(), shown.dropdown, &["One", "Two"]).unwrap();
    let made = parts(world.bevy_world(), shown.dropdown).options;
    assert!(made.iter().all(|&option| world.bevy_world().get::<TabIndex>(option).is_some()));
    close(world.bevy_world_mut(), shown.dropdown, true).unwrap();

    // A dropdown inside another keeps its options to itself.
    let bevy = world.bevy_world_mut();
    let inner = bevy.spawn((Node::default(), UiDropdown::default(), ChildOf(shown.dropdown))).id();
    let list = bevy.spawn((Node::default(), UiDropdownList, ChildOf(inner))).id();
    bevy.spawn((Node::default(), Text::new("Inner"), UiDropdownOption, ChildOf(list)));
    assert_eq!(options(world.bevy_world(), shown.dropdown).unwrap(), ["One", "Two"]);
    assert_eq!(options(world.bevy_world(), inner).unwrap(), ["Inner"]);
}

/// A sheet draws an open dropdown by its classes, the backdrop the engine makes included; and the
/// list it shows stays shown as the sheet's rules change what it draws.
#[test]
fn a_sheet_draws_an_open_dropdown_by_its_classes() {
    let folder = std::env::temp_dir().join(format!("abyss-dropdown-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("ui")).unwrap();
    let css = ".dropdown.open { height: 44px; } .dropdown-list.centered { width: 300px; } \
               .dropdown-backdrop { background-color: #ff0000; } .dropdown-option:checked { height: 34px; }";
    std::fs::write(folder.join("ui/menu.css"), css).unwrap();
    let (mut world, shown) =
        shown(Some(&folder), Vec2::new(100.0, 100.0), UiDropdownOpens::Centered, &["ui/menu.css"]);
    let mut composed = false;
    for _ in 0..300 {
        frames(&mut world, 1);
        if world
            .bevy_world()
            .get::<Node>(shown.options[1])
            .is_some_and(|node| node.height == Val::Px(34.0))
        {
            composed = true;
            break;
        }
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    assert!(composed, "the picked option is :checked");

    open(world.bevy_world_mut(), shown.dropdown, false).unwrap();
    frames(&mut world, 3);
    assert_eq!(world.bevy_world().get::<Node>(shown.dropdown).unwrap().height, Val::Px(44.0));
    assert_eq!(world.bevy_world().get::<Node>(shown.list).unwrap().width, Val::Px(300.0));
    let mut backdrops = world.bevy_world_mut().query_filtered::<Entity, With<DropdownBackdrop>>();
    let backdrop = backdrops.single(world.bevy_world()).unwrap();
    let red = bevy_color::Color::srgb(1.0, 0.0, 0.0);
    assert_eq!(
        world.bevy_world().get::<bevy_ui::BackgroundColor>(backdrop).map(|color| color.0),
        Some(red)
    );
    assert!(visible(&world, shown.list), "shown while the sheet's rules change it");
    let _ = std::fs::remove_dir_all(folder);
}
