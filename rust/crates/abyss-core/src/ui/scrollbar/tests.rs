//! A scrolling element's bars: where they are, what is drawn of them, their look read from a sheet,
//! and the pointer dragging a thumb and paging by a track, which what is under the bar does not
//! hear.

use bevy_camera::{Camera, Camera2d};
use bevy_color::Srgba;
use bevy_math::{Rect, Vec2};
use bevy_ui::{FlexDirection, PositionType, Val};

use super::*;
use crate::input::actions::inject_mouse_button;
use crate::ui::{UiClasses, UiDocument, UiStyleSheets, show};
use crate::world::{AbyssWorld, WorldSetup};

/// An element 100 by 200 laid out at `scale` physical pixels to a logical one, its content 100 wide
/// and `content` tall, scrolled `scrolled` down, in logical pixels.
fn laid_out(scale: f32, content: f32, scrolled: f32) -> ComputedNode {
    ComputedNode {
        size: Vec2::new(100.0, 200.0) * scale,
        content_size: Vec2::new(100.0, content) * scale,
        scroll_position: Vec2::new(0.0, scrolled) * scale,
        inverse_scale_factor: 1.0 / scale,
        ..ComputedNode::DEFAULT
    }
}

/// A bar down an element runs inside its border along its right edge, 6 pixels thick and 2 in; its
/// thumb is as long a share of it as is shown of the content, as far along as the element is
/// scrolled, at any scale, and never shorter than 24 pixels.
#[test]
fn a_thumb_is_as_long_as_the_share_shown_and_as_far_as_scrolled() {
    // 196 of track, a quarter of the content shown: 49 long, half way down its 147 of room.
    let down = bars(&laid_out(1.0, 800.0, 300.0), Overflow::scroll_y(), AUTO);
    let track = Rect::new(42.0, -98.0, 48.0, 98.0);
    let thumb = Rect::new(42.0, -24.5, 48.0, 24.5);
    assert_eq!(down, vec![Bar { axis: Axis::Down, track, thumb }]);

    let doubled = bars(&laid_out(2.0, 800.0, 300.0), Overflow::scroll_y(), AUTO);
    assert_eq!(doubled[0].thumb, Rect::new(84.0, -49.0, 96.0, 49.0), "in physical pixels");

    let long = bars(&laid_out(1.0, 100_000.0, 0.0), Overflow::scroll_y(), AUTO)[0].thumb;
    assert_eq!((long.height(), long.min.y), (SHORTEST, -98.0));
    let at_the_end = bars(&laid_out(1.0, 800.0, 600.0), Overflow::scroll_y(), AUTO)[0].thumb;
    assert_eq!(at_the_end.max.y, 98.0);
}

/// There is a bar only where there is more to scroll to: none for content that fits, an overflow
/// that clips or shows, or a width of none; `thin` and pixels as thick as they say. Scrolling both
/// ways, each bar stops short of the other's corner.
#[test]
fn a_bar_is_where_there_is_more_to_scroll_to() {
    let taller = laid_out(1.0, 800.0, 0.0);
    assert!(bars(&laid_out(1.0, 200.0, 0.0), Overflow::scroll_y(), AUTO).is_empty(), "it fits");
    assert!(bars(&taller, Overflow::clip(), AUTO).is_empty());
    assert!(bars(&taller, Overflow::visible(), AUTO).is_empty());
    let thick = |width: ScrollbarWidth| {
        bars(&taller, Overflow::scroll_y(), width.thickness()).first().map(|bar| bar.track.width())
    };
    assert_eq!(
        [ScrollbarWidth::None, ScrollbarWidth::Thin, ScrollbarWidth::Px(10.0)].map(thick),
        [None, Some(THIN), Some(10.0)]
    );

    let mut wide = taller;
    wide.content_size.x = 400.0;
    let both = bars(&wide, Overflow::scroll(), AUTO);
    assert_eq!(both.iter().map(|bar| bar.axis).collect::<Vec<_>>(), [Axis::Down, Axis::Across]);
    assert_eq!(both[0].track.max.y, 90.0, "short of the corner by a bar and its inset");
    assert_eq!(both[1].track, Rect::new(-48.0, 92.0, 40.0, 98.0));
}

/// What is drawn of a bar: its thumb, grey and half seen through, and its track under it only where
/// a sheet colors one; a held thumb more opaque.
#[test]
fn a_track_is_drawn_where_it_is_colored_and_a_held_thumb_more_opaque() {
    let shown = bars(&laid_out(1.0, 800.0, 0.0), Overflow::scroll_y(), AUTO);
    let plain = UiScrollbar::default();
    let grey = Color::srgba(0.5, 0.5, 0.5, 0.6).to_linear();
    assert_eq!(shapes(&shown, plain, false), vec![(shown[0].thumb, grey)]);
    assert!((shapes(&shown, plain, true)[0].1.alpha - 0.9).abs() < 1e-5);

    let colored = UiScrollbar {
        color: ScrollbarColor { thumb: Color::WHITE, track: Color::BLACK },
        ..UiScrollbar::default()
    };
    assert_eq!(
        shapes(&shown, colored, false),
        vec![(shown[0].track, LinearRgba::BLACK), (shown[0].thumb, LinearRgba::WHITE)]
    );
}

/// A sheet says how a bar looks by CSS's names: a thumb's color and a track's, or a thumb's alone
/// with no track; `thin`, `none` or pixels. A rule that says one leaves the other as it starts.
#[test]
fn a_sheet_says_how_a_bar_looks() {
    let folder = std::env::temp_dir().join(format!("abyss-ui-scrollbar-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("ui")).unwrap();
    std::fs::write(
        folder.join("ui/menu.css"),
        ".a { scrollbar-color: #ff000080 #0000ff; scrollbar-width: thin; }\n\
         .b { scrollbar-color: #00ff00; }\n\
         .c { scrollbar-width: 9px; }\n\
         .d { scrollbar-width: none; }\n",
    )
    .unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(folder.to_str().unwrap()))).unwrap();
    world.update_bevy().unwrap();
    let bevy = world.bevy_world_mut();
    let root =
        bevy.spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/menu.css".into()] })).id();
    let styled = ["a", "b", "c", "d"]
        .map(|class| bevy.spawn((Node::default(), UiClasses(class.into()), ChildOf(root))).id());
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    for _ in 0..800 {
        world.update_bevy().unwrap();
        if styled.iter().all(|entity| world.bevy_world().get::<UiScrollbar>(*entity).is_some()) {
            break;
        }
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    let look = |entity: Entity| {
        let look = *world.bevy_world().get::<UiScrollbar>(entity).unwrap();
        let hex = |color: Color| Srgba::from(color).to_hex();
        (hex(look.color.thumb), hex(look.color.track), look.width)
    };
    let grey = Srgba::from(ScrollbarColor::default().thumb).to_hex();
    let none = "#00000000".to_owned();
    assert_eq!(look(styled[0]), ("#FF000080".into(), "#0000FF".into(), ScrollbarWidth::Thin));
    assert_eq!(look(styled[1]), ("#00FF00".into(), none.clone(), ScrollbarWidth::Auto));
    assert_eq!(look(styled[2]), (grey.clone(), none.clone(), ScrollbarWidth::Px(9.0)));
    assert_eq!(look(styled[3]), (grey, none, ScrollbarWidth::None));
    let _ = std::fs::remove_dir_all(folder);
}

/// Who heard a press first, as it reached them: each element pressed itself.
#[derive(Resource, Default)]
struct Pressed(Vec<Entity>);

fn frames(world: &mut AbyssWorld, count: usize) {
    for _ in 0..count {
        world.update_bevy().unwrap();
    }
}

/// A world with a 1280 by 720 window and a camera drawing it, and a document shown: a list 300 by
/// 200 at 100, 100 whose overflow scrolls down, holding ten rows 100 tall, each a button. Each press
/// is heard by what it landed on.
fn a_list() -> (AbyssWorld, Entity, Vec<Entity>) {
    let mut abyss = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    abyss.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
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
    bevy.init_resource::<Pressed>();
    bevy.add_observer(|press: On<PointerPress>, mut pressed: ResMut<Pressed>| {
        if press.entity == press.original_event_target() {
            pressed.0.push(press.entity);
        }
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
            ChildOf(root),
        ))
        .id();
    let rows = (0..10)
        .map(|_| {
            bevy.spawn((
                Node {
                    width: Val::Percent(100.0),
                    height: Val::Px(100.0),
                    flex_shrink: 0.0,
                    ..Node::default()
                },
                bevy_ui_widgets::Button,
                ChildOf(list),
            ))
            .id()
        })
        .collect();
    let owner =
        bevy.spawn(UiDocument { document: [1, 1], modal: true, ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    frames(&mut abyss, 3);
    (abyss, list, rows)
}

/// Where `entity` is drawn, its box in the interface's logical pixels.
fn drawn(world: &AbyssWorld, entity: Entity) -> Rect {
    let bevy = world.bevy_world();
    let node = bevy.get::<ComputedNode>(entity).unwrap();
    let global = bevy.get::<UiGlobalTransform>(entity).unwrap();
    Rect::from_center_size(
        global.translation * node.inverse_scale_factor,
        node.size() * node.inverse_scale_factor,
    )
}

/// Where the list's thumb is drawn, in the interface's logical pixels.
fn thumb_of(world: &AbyssWorld, list: Entity) -> Rect {
    let bevy = world.bevy_world();
    let node = bevy.get::<ComputedNode>(list).unwrap();
    let global = bevy.get::<UiGlobalTransform>(list).unwrap();
    let bar = bars(node, bevy.get::<Node>(list).unwrap().overflow, AUTO)[0];
    let scale = node.inverse_scale_factor;
    Rect::from_center_size(
        (global.translation + bar.thumb.center()) * scale,
        bar.thumb.size() * scale,
    )
}

/// Puts the cursor at `at`, a point of the interface, where it is in the window, as the game's mouse
/// gives it: the interface is laid out for 1920 by 1080 (`crate::ui::pointer`).
fn point_at(world: &mut AbyssWorld, at: Vec2) {
    let at = at * world.bevy_world().resource::<bevy_ui::UiScale>().0;
    let mut windows = world
        .bevy_world_mut()
        .query_filtered::<&mut bevy_window::Window, With<bevy_window::PrimaryWindow>>();
    windows.single_mut(world.bevy_world_mut()).unwrap().set_cursor_position(Some(at));
    frames(world, 2);
}

fn hold(world: &mut AbyssWorld, down: bool) {
    inject_mouse_button(world.bevy_world_mut(), crate::input::mouse_button::LEFT, down).unwrap();
    frames(world, 2);
}

fn scrolled(world: &AbyssWorld, list: Entity) -> f32 {
    world.bevy_world().get::<ScrollPosition>(list).unwrap().y
}

/// The pointer drags a thumb: the list scrolled by as much of its content as the pointer moved of
/// the room the thumb has, and no further than its end. A press on the track below the thumb pages
/// the list down by its height, and one above it pages it up. The row under the bar hears none of
/// it; one pressed beside the bar does.
#[test]
fn the_pointer_drags_a_thumb_and_pages_by_the_track() {
    let (mut world, list, rows) = a_list();
    let thumb = thumb_of(&world, list);
    // 196 of track, a fifth shown: a thumb 39.2 long with 156.8 of room for 800 of scrolling.
    assert!((thumb.height() - 39.2).abs() < 0.5, "{thumb:?}");

    point_at(&mut world, thumb.center());
    hold(&mut world, true);
    assert!(world.bevy_world().get::<ScrollbarHeld>(list).is_some(), "taken hold of");
    for step in 1..=7 {
        point_at(&mut world, thumb.center() + Vec2::new(0.0, 7.0 * step as f32));
    }
    hold(&mut world, false);
    assert!((scrolled(&world, list) - 250.0).abs() < 2.0, "{}", scrolled(&world, list));
    assert!(world.bevy_world().get::<ScrollbarHeld>(list).is_none(), "let go");

    let edge = drawn(&world, list);
    let on_bar = |y: f32| Vec2::new(edge.max.x - INSET - AUTO / 2.0, y);
    point_at(&mut world, on_bar(edge.max.y - 8.0));
    hold(&mut world, true);
    hold(&mut world, false);
    assert!((scrolled(&world, list) - 450.0).abs() < 2.0, "paged down");
    point_at(&mut world, on_bar(edge.min.y + 8.0));
    hold(&mut world, true);
    hold(&mut world, false);
    assert!((scrolled(&world, list) - 250.0).abs() < 2.0, "paged up");

    let thumb = thumb_of(&world, list);
    point_at(&mut world, thumb.center());
    hold(&mut world, true);
    point_at(&mut world, thumb.center() + Vec2::new(0.0, 400.0));
    hold(&mut world, false);
    let end = range_of(world.bevy_world().get::<ComputedNode>(list).unwrap()).y;
    assert_eq!(scrolled(&world, list), end, "to its end and no further");
    assert!((end - 800.0).abs() < 1.0, "{end}");

    let heard = std::mem::take(&mut world.bevy_world_mut().resource_mut::<Pressed>().0);
    assert!(heard.iter().all(|entity| *entity == list), "{heard:?}");
    point_at(&mut world, Vec2::new(edge.min.x + 50.0, edge.max.y - 50.0));
    hold(&mut world, true);
    hold(&mut world, false);
    let heard = &world.bevy_world().resource::<Pressed>().0;
    assert!(heard.len() == 1 && rows.contains(&heard[0]), "beside the bar, a row: {heard:?}");
}

/// The wheel scrolls the list under the cursor by Bevy's hundred pixels a line, and a trackpad by
/// its own pixels, not a hundred times them.
#[test]
fn the_wheel_and_a_trackpad_scroll_a_list_as_far_as_they_turn() {
    use bevy_input::mouse::{MouseScrollUnit, MouseWheel};
    let (mut world, list, _) = a_list();
    world.bevy_world_mut().entity_mut(list).insert(bevy_ui_widgets::ScrollArea);
    point_at(&mut world, Vec2::new(250.0, 200.0));

    crate::input::actions::inject_scroll(world.bevy_world_mut(), Vec2::new(0.0, -1.0));
    frames(&mut world, 2);
    assert!((scrolled(&world, list) - 100.0).abs() < 0.5, "a line: {}", scrolled(&world, list));

    let mut windows =
        world.bevy_world_mut().query_filtered::<Entity, With<bevy_window::PrimaryWindow>>();
    let window = windows.single(world.bevy_world()).unwrap();
    let phase = bevy_input::touch::TouchPhase::Moved;
    let turn = MouseWheel { unit: MouseScrollUnit::Pixel, x: 0.0, y: -50.0, window, phase };
    world.bevy_world_mut().write_message(turn);
    frames(&mut world, 2);
    assert!((scrolled(&world, list) - 150.0).abs() < 0.5, "50 pixels: {}", scrolled(&world, list));
}
