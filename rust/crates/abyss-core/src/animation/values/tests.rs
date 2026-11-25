//! A curve's value written into one of Bevy's values on what is under its animator: what a name
//! finds, what a clip writes as it plays, what it goes back to as it stops and over what a sheet
//! wrote; and an animator on Unscaled Time playing while the game is held, and faster or slower
//! than the game.

use core::time::Duration;

use bevy_color::Color;
use bevy_ecs::component::Component;
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::name::Name;
use bevy_ecs::prelude::{IntoScheduleConfigs, Query, With};
use bevy_ui::widget::ImageNode;
use bevy_ui::{BackgroundColor, BorderColor, Node, UiTransform, Val, ZIndex};

use super::{Leaf, Part, find};
use crate::animation::{Animator, AnimatorsSettled};
use crate::game::GameMode;
use crate::model::animation::LengthUnit;
use crate::world::{AbyssWorld, WorldSetup};

/// A frame of the clocks: a tenth of a second.
const FRAME: Duration = Duration::from_millis(100);

/// A world reading `ui/fade.anim`, `fade`, and `ui/other.anim`, a second clip of a curve alone,
/// from a folder of its own, its clocks moving a tenth of a second a frame.
fn project(name: &str, fade: &serde_json::Value) -> AbyssWorld {
    let root = std::env::temp_dir().join(format!("abyss-curves-{name}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("ui")).unwrap();
    std::fs::write(root.join("ui/fade.anim"), fade.to_string()).unwrap();
    let other = serde_json::json!({
        "abyssClip": 1,
        "loop": true,
        "curves": [ { "path": "Panel", "field": "UiTransform.scale.x", "keys": [{ "time": 0, "value": 1 }, { "time": 2, "value": 2 }] } ],
    });
    std::fs::write(root.join("ui/other.anim"), other.to_string()).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    world
}

/// A menu: `Menu`, its animator, red behind; `Panel` under it, red; `Title` under that.
fn menu(world: &mut AbyssWorld, animator: Animator) -> (Entity, Entity, Entity) {
    let red = BackgroundColor(Color::srgb(1.0, 0.0, 0.0));
    let bevy = world.bevy_world_mut();
    let menu = bevy.spawn((Name::new("Menu"), Node::default(), red, animator)).id();
    let panel = bevy.spawn((Name::new("Panel"), Node::default(), red, ChildOf(menu))).id();
    let title = bevy.spawn((Name::new("Title"), Node::default(), ChildOf(panel))).id();
    (menu, panel, title)
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

/// How far into the first clip it plays the animator `entity` is.
fn clip_time(world: &AbyssWorld, entity: Entity) -> f32 {
    world.animator_state(entity.to_bits()).unwrap()[0].time
}

fn background(world: &AbyssWorld, entity: Entity) -> Color {
    world.bevy_world().get::<BackgroundColor>(entity).unwrap().0
}

/// A field finds a number, a color's part, a length or an angle, a name at a time, the one value of
/// a tuple struct gone into without its `0`; anything else is refused, saying why. What it finds is
/// read, written and given a curve's value as what it is.
#[test]
fn a_name_finds_a_number_a_colors_part_a_length_or_an_angle() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let element = world
        .bevy_world_mut()
        .spawn((
            Node { width: Val::Px(10.0), ..Node::default() },
            BackgroundColor(Color::srgb(1.0, 0.0, 0.0)),
            BorderColor::default(),
            bevy_text::TextColor::default(),
            ImageNode::default(),
            ZIndex(0),
        ))
        .id();
    let leaf =
        |world: &AbyssWorld, field: &str| find(world.bevy_world(), field).map(|place| place.leaf);
    assert_eq!(leaf(&world, "UiTransform.translation.x"), Ok(Leaf::Length));
    assert_eq!(leaf(&world, "UiTransform.scale.y"), Ok(Leaf::Number));
    assert_eq!(leaf(&world, "UiTransform.rotation"), Ok(Leaf::Angle));
    assert_eq!(
        leaf(&world, "BackgroundColor.a"),
        Ok(Leaf::Color(Part::Alpha)),
        "into its one value"
    );
    assert_eq!(leaf(&world, "TextColor.0.r"), Ok(Leaf::Color(Part::Red)), "or by its 0");
    assert_eq!(leaf(&world, "BorderColor.top.g"), Ok(Leaf::Color(Part::Green)));
    assert_eq!(leaf(&world, "BorderColor.left.b"), Ok(Leaf::Color(Part::Blue)));
    assert_eq!(leaf(&world, "BorderColor.a"), Ok(Leaf::Border(Part::Alpha)), "every side");
    assert_eq!(leaf(&world, "Node.width"), Ok(Leaf::Length));
    assert_eq!(leaf(&world, "Node.flex_grow"), Ok(Leaf::Number));
    assert_eq!(leaf(&world, "ZIndex.0"), Ok(Leaf::Number));
    assert_eq!(leaf(&world, "ImageNode.flip_x"), Ok(Leaf::Number), "a flag");
    let key = |world: &AbyssWorld, field: &str| find(world.bevy_world(), field).unwrap().key;
    assert_eq!(
        key(&world, "TextColor.r"),
        key(&world, "TextColor.0.a"),
        "one color's parts share it"
    );
    assert_ne!(key(&world, "BorderColor.top.r"), key(&world, "BorderColor.left.r"));
    for refused in [
        "BackgroundColor",
        "BackgroundColor.0",
        "BackgroundColor.x",
        "BackgroundColor.a.b",
        "Node.nothing",
        "Node.display",
        "UiTransform.translation.x.y",
        "Nothing.x",
    ] {
        assert!(leaf(&world, refused).is_err(), "{refused}");
    }

    let place = |world: &AbyssWorld, field: &str| find(world.bevy_world(), field).unwrap();
    let alpha = place(&world, "BackgroundColor.a");
    let red = alpha.read(world.bevy_world(), element).unwrap();
    let faded = alpha.with(red, 0.25, LengthUnit::Px);
    assert!(alpha.write(world.bevy_world_mut(), element, faded));
    assert_eq!(background(&world, element), Color::srgba(1.0, 0.0, 0.0, 0.25), "the rest kept");

    let width = place(&world, "Node.width");
    let held = width.read(world.bevy_world(), element).unwrap();
    assert!(width.write(
        world.bevy_world_mut(),
        element,
        width.with(held, 50.0, LengthUnit::Percent)
    ));
    assert_eq!(world.bevy_world().get::<Node>(element).unwrap().width, Val::Percent(50.0));

    let turn = place(&world, "UiTransform.rotation");
    let held = turn.read(world.bevy_world(), element).unwrap();
    assert!(turn.write(world.bevy_world_mut(), element, turn.with(held, 90.0, LengthUnit::Px)));
    let turned = world.bevy_world().get::<UiTransform>(element).unwrap().rotation;
    assert!((turned.as_degrees() - 90.0).abs() < 1e-3, "{turned:?}");

    let order = place(&world, "ZIndex.0");
    let held = order.read(world.bevy_world(), element).unwrap();
    assert!(order.write(world.bevy_world_mut(), element, order.with(held, 2.6, LengthUnit::Px)));
    assert_eq!(world.bevy_world().get::<ZIndex>(element).unwrap().0, 3, "rounded");
    let flip = place(&world, "ImageNode.flip_x");
    let held = flip.read(world.bevy_world(), element).unwrap();
    assert!(flip.write(world.bevy_world_mut(), element, flip.with(held, 0.7, LengthUnit::Px)));
    assert!(world.bevy_world().get::<ImageNode>(element).unwrap().flip_x, "on from a half");

    // Every side of a border given a part, each side's own color kept.
    world.bevy_world_mut().get_mut::<BorderColor>(element).unwrap().left =
        Color::srgb(0.0, 1.0, 0.0);
    let border = place(&world, "BorderColor.a");
    let held = border.read(world.bevy_world(), element).unwrap();
    assert!(border.write(world.bevy_world_mut(), element, border.with(held, 0.5, LengthUnit::Px)));
    let sides = *world.bevy_world().get::<BorderColor>(element).unwrap();
    for side in [sides.top, sides.right, sides.bottom, sides.left] {
        assert_eq!(bevy_color::Srgba::from(side).alpha, 0.5);
    }
    assert_eq!(sides.left, Color::srgba(0.0, 1.0, 0.0, 0.5));

    let bare = world.bevy_world_mut().spawn(Name::new("Bare")).id();
    assert!(alpha.read(world.bevy_world(), bare).is_none(), "nothing where it carries none");
    assert!(!alpha.write(world.bevy_world_mut(), bare, faded));
}

/// A `Transform`'s rotation is found whole, as a rotation a clip's turns write; a quaternion's parts
/// are refused, saying a rotation is keyed by its angles; and what a curve of one of its angles
/// would start from is that angle as the inspector reads it, in degrees.
#[test]
fn a_rotation_is_found_whole_and_its_angles_read_as_the_inspector_reads_them() {
    use crate::animation::rotation::from_degrees;

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let turned = from_degrees([10.0, 20.0, 30.0]);
    let lid = world
        .bevy_world_mut()
        .spawn(bevy_transform::components::Transform::from_rotation(turned))
        .id();

    let place = find(world.bevy_world(), "Transform.rotation").unwrap();
    assert_eq!(place.leaf, Leaf::Turn);
    assert_eq!(place.read(world.bevy_world(), lid), Some(super::Held::Turn(turned)));
    for refused in ["Transform.rotation.w", "Transform.rotation.x"] {
        let why = find(world.bevy_world(), refused).err().unwrap();
        assert!(why.contains("keyed by its angles"), "{why}");
    }

    for (axis, want) in [("x", 10.0), ("y", 20.0), ("z", 30.0)] {
        let field = format!("Transform.rotation.{axis}");
        let (value, unit) = super::shown(world.bevy_world(), lid, &field).unwrap().unwrap();
        assert!((value - want).abs() < 1e-3, "{field}: {value}");
        assert_eq!(unit, LengthUnit::Px);
    }
    let bare = world.bevy_world_mut().spawn(Name::new("Bare")).id();
    assert_eq!(super::shown(world.bevy_world(), bare, "Transform.rotation.y"), Ok(None));
}

/// A clip's curves write what is under its animator by their paths — a color's part, a length in
/// the curve's unit, a move and a turn after layout — and the animator's own where they name none;
/// a path naming nothing is left alone.
#[test]
fn a_clips_curves_write_what_is_under_its_animator_by_their_paths() {
    let fade = serde_json::json!({
        "abyssClip": 1,
        "curves": [
            { "path": "Panel", "field": "BackgroundColor.a", "keys": [{ "time": 0, "value": 0 }, { "time": 1, "value": 1 }] },
            { "path": "Panel", "field": "Node.width", "unit": "%", "keys": [{ "time": 0, "value": 50 }, { "time": 1, "value": 100 }] },
            { "path": "Panel/Title", "field": "UiTransform.translation.x", "keys": [{ "time": 0, "value": -100 }, { "time": 1, "value": 0 }] },
            { "path": "Panel/Title", "field": "UiTransform.rotation", "keys": [{ "time": 0, "value": 0 }, { "time": 1, "value": 90 }] },
            { "path": "Nobody", "field": "BackgroundColor.a", "keys": [{ "time": 0, "value": 0 }] },
            { "field": "BackgroundColor.g", "keys": [{ "time": 0, "value": 0.5 }] },
        ],
    });
    let mut world = project("paths", &fade);
    let (menu, panel, title) = menu(&mut world, Animator::default());
    let clip = world.load_clip("ui/fade.anim").unwrap();
    world.play_clip(menu.to_bits(), clip, 0.0, None).unwrap();
    for _ in 0..4 {
        frame(&mut world);
    }

    let time = clip_time(&world, menu);
    assert!(time > 0.1 && time < 0.9, "{time}");
    let near = |a: f32, b: f32| (a - b).abs() < 1e-4;
    let shown = bevy_color::Srgba::from(background(&world, panel));
    assert!(near(shown.alpha, time) && near(shown.red, 1.0), "{shown:?} at {time}");
    let node = world.bevy_world().get::<Node>(panel).unwrap();
    assert!(
        matches!(node.width, Val::Percent(width) if near(width, 50.0 + (50.0 * time))),
        "{:?}",
        node.width
    );
    let moved = world.bevy_world().get::<UiTransform>(title).unwrap();
    assert!(matches!(moved.translation.x, Val::Px(x) if near(x, -100.0 + (100.0 * time))));
    assert!((moved.rotation.as_degrees() - (90.0 * time)).abs() < 1e-2);
    assert_eq!(background(&world, menu), Color::srgb(1.0, 0.5, 0.0), "the animator's own");
}

/// A marker for what stands for a stylesheet in a test: what writes an element's color after the
/// clips do, in the same frame.
#[derive(Component)]
struct Styled;

/// What a clip wrote goes back as it stops to what is underneath: what was there as it began, or
/// what something else wrote since, as a sheet's state does. Written over by something else after
/// the clip stopped, it is left to that. And what a sheet writes over a clip's value in the frame is
/// written over again before it is laid out, kept as what is underneath.
#[test]
fn what_a_clip_wrote_goes_back_to_what_is_underneath() {
    let fade = serde_json::json!({
        "abyssClip": 1,
        "loop": true,
        "curves": [ { "path": "Panel", "field": "BackgroundColor.a", "keys": [{ "time": 0, "value": 0.2 }, { "time": 1, "value": 0.8 }] } ],
    });
    let mut world = project("underneath", &fade);
    let (menu, panel, _) = menu(&mut world, Animator::default());
    let clip = world.load_clip("ui/fade.anim").unwrap();
    world.play_clip(menu.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);
    let alpha = |world: &AbyssWorld| bevy_color::Srgba::from(background(world, panel)).alpha;
    assert!((0.2..0.8).contains(&alpha(&world)), "written: {}", alpha(&world));

    // Hovered: the sheet makes it blue, and the clip goes on fading what is blue.
    let blue = Color::srgb(0.0, 0.0, 1.0);
    world.bevy_world_mut().get_mut::<BackgroundColor>(panel).unwrap().0 = blue;
    frame(&mut world);
    let shown = bevy_color::Srgba::from(background(&world, panel));
    assert!(shown.blue == 1.0 && shown.red == 0.0 && shown.alpha < 0.8, "{shown:?}");

    world.stop_clips(menu.to_bits()).unwrap();
    frame(&mut world);
    assert_eq!(background(&world, panel), blue, "what the sheet said");

    world.play_clip(menu.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);
    world.stop_clips(menu.to_bits()).unwrap();
    let green = Color::srgb(0.0, 1.0, 0.0);
    world.bevy_world_mut().get_mut::<BackgroundColor>(panel).unwrap().0 = green;
    frame(&mut world);
    assert_eq!(background(&world, panel), green, "what wrote after the clip did is left");

    // A sheet writing in the frame, after the clips: the clip's value is put back over it.
    world.bevy_world_mut().entity_mut(panel).insert(Styled);
    world.bevy_world_mut().resource_mut::<bevy_ecs::schedule::Schedules>().add_systems(
        bevy_app::PostUpdate,
        (|mut styled: Query<&mut BackgroundColor, With<Styled>>| {
            for mut color in &mut styled {
                color.0 = Color::srgb(0.0, 0.0, 1.0);
            }
        })
        .after(AnimatorsSettled)
        .before(crate::animation::hold_curves),
    );
    world.play_clip(menu.to_bits(), clip, 0.0, None).unwrap();
    frame(&mut world);
    frame(&mut world);
    let shown = bevy_color::Srgba::from(background(&world, panel));
    assert!(shown.blue == 1.0 && shown.alpha > 0.2 && shown.alpha < 0.8, "{shown:?}");
}

/// An animator on Unscaled Time plays on while the game is held, its clips and their fades moving
/// on by real time, where one on the game's clock stands still; and at its own pace whatever the
/// game's time scale.
#[test]
fn an_animator_on_unscaled_time_plays_while_the_game_is_held() {
    let fade = serde_json::json!({
        "abyssClip": 1,
        "loop": true,
        "curves": [ { "path": "Panel", "field": "BackgroundColor.a", "keys": [{ "time": 0, "value": 0 }, { "time": 5, "value": 1 }] } ],
    });
    let mut world = project("unscaled", &fade);
    let (real, ..) = menu(&mut world, Animator { unscaled_time: true, ..Animator::default() });
    let (game, ..) = menu(&mut world, Animator::default());
    let clip = world.load_clip("ui/fade.anim").unwrap();
    let other = world.load_clip("ui/other.anim").unwrap();
    for animator in [real, game] {
        world.play_clip(animator.to_bits(), clip, 0.0, None).unwrap();
    }
    frame(&mut world);
    frame(&mut world);
    let (real_at, game_at) = (clip_time(&world, real), clip_time(&world, game));
    assert!((real_at - game_at).abs() < 1e-5, "together while the game plays");

    world.set_game_mode(GameMode::Paused).unwrap();
    frame(&mut world);
    frame(&mut world);
    frame(&mut world);
    assert!(
        (clip_time(&world, real) - (real_at + 0.3)).abs() < 1e-4,
        "{}",
        clip_time(&world, real)
    );
    assert!((clip_time(&world, game) - game_at).abs() < 1e-6, "held");

    // A fade, held: a quarter of 0.4 s each frame, two frames.
    world.play_clip(real.to_bits(), other, 0.4, None).unwrap();
    frame(&mut world);
    frame(&mut world);
    let states = world.animator_state(real.to_bits()).unwrap();
    let faded = states.iter().find(|state| state.clip == other).unwrap().weight;
    assert!((faded - 0.5).abs() < 0.02, "{faded} {states:?}");

    world.set_game_mode(GameMode::Playing).unwrap();
    frame(&mut world);
    world
        .bevy_world_mut()
        .resource_mut::<bevy_time::Time<bevy_time::Virtual>>()
        .set_relative_speed(2.0);
    let (real_at, game_at) = (clip_time(&world, real), clip_time(&world, game));
    frame(&mut world);
    let real_moved = clip_time(&world, real) - real_at;
    let game_moved = clip_time(&world, game) - game_at;
    assert!((game_moved - 0.2).abs() < 1e-4, "twice as fast: {game_moved}");
    assert!((real_moved - 0.1).abs() < 1e-4, "its own pace: {real_moved}");
}
