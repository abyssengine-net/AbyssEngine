//! Interface built in code mirrored where the game asks, as the language reads right to left.

use bevy_color::Color;
use bevy_text::{Justify, TextLayout};
use bevy_ui::{BorderColor, BorderRadius, InlineDirection, Node, UiRect, Val, widget::Text};

use super::*;
use crate::world::{AbyssWorld, WorldSetup};

/// A world reading English and Arabic, English shown.
fn world() -> AbyssWorld {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.update_bevy().unwrap();
    world.localization().unwrap().configure(&["en", "ar"], "en", true).unwrap();
    world
}

fn frames(world: &mut AbyssWorld, count: usize) {
    for _ in 0..count {
        world.update_bevy().unwrap();
    }
}

fn node(world: &AbyssWorld, entity: Entity) -> Node {
    world.bevy_world().get::<Node>(entity).unwrap().clone()
}

const RED: Color = Color::srgb(1.0, 0.0, 0.0);
const BLUE: Color = Color::srgb(0.0, 0.0, 1.0);

/// A tree the game built under a [`UiMirror`] is mirrored in Arabic, every node of it: laid out right
/// to left, its sides changing places, its text aligned left aligned right, while its borders and
/// rounded corners stay as drawn; one spawned under it while Arabic is shown is mirrored as it is
/// found; a tree with none is left as it is. Back in English each is as it was, but for what the
/// game's code set since, which stays as it set it.
#[test]
fn a_tree_built_in_code_is_mirrored_where_the_game_asks() {
    let mut world = world();
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn((Node::default(), UiMirror)).id();
    let icon = bevy
        .spawn((
            Node {
                left: Val::Px(5.0),
                margin: UiRect { left: Val::Px(10.0), ..Default::default() },
                padding: UiRect { right: Val::Px(4.0), ..Default::default() },
                border: UiRect { left: Val::Px(2.0), ..Default::default() },
                border_radius: BorderRadius {
                    bottom_left: Val::Px(6.0).into(),
                    ..Default::default()
                },
                ..Node::default()
            },
            BorderColor { left: RED, right: BLUE, ..BorderColor::all(Color::BLACK) },
            ChildOf(root),
        ))
        .id();
    let label = bevy
        .spawn((Node::default(), Text::new("a"), TextLayout::justify(Justify::Left), ChildOf(root)))
        .id();
    let plain = bevy
        .spawn(Node {
            margin: UiRect { left: Val::Px(10.0), ..Default::default() },
            ..Node::default()
        })
        .id();
    frames(&mut world, 2);
    assert_eq!(node(&world, icon).margin.left, Val::Px(10.0), "English as it is");

    world.localization().unwrap().set_language("ar").unwrap();
    frames(&mut world, 2);
    let bevy = world.bevy_world();
    assert_eq!(node(&world, root).direction, InlineDirection::Rtl);
    let mirrored = node(&world, icon);
    assert_eq!(mirrored.direction, InlineDirection::Rtl);
    assert_eq!((mirrored.left, mirrored.right), (Val::Auto, Val::Px(5.0)));
    assert_eq!((mirrored.margin.left, mirrored.margin.right), (Val::Px(0.0), Val::Px(10.0)));
    assert_eq!((mirrored.padding.left, mirrored.padding.right), (Val::Px(4.0), Val::Px(0.0)));
    assert_eq!((mirrored.border.left, mirrored.border.right), (Val::Px(2.0), Val::Px(0.0)));
    let radius = mirrored.border_radius;
    assert_eq!(
        (radius.bottom_left, radius.bottom_right),
        (Val::Px(6.0).into(), bevy_ui::CornerRadius::from((Val::Px(0.0), Val::Px(0.0))))
    );
    let color = bevy.get::<BorderColor>(icon).unwrap();
    assert_eq!((color.left, color.right), (RED, BLUE));
    assert_eq!(bevy.get::<TextLayout>(label).unwrap().justify, Justify::Right);
    assert_eq!(node(&world, plain).margin.left, Val::Px(10.0), "no mirror asked for");
    assert_eq!(node(&world, plain).direction, InlineDirection::Ltr);

    // Spawned under it while Arabic is shown; and a value the game sets on a mirrored node.
    let later = world
        .bevy_world_mut()
        .spawn((
            Node {
                padding: UiRect { left: Val::Px(6.0), ..Default::default() },
                ..Node::default()
            },
            ChildOf(root),
        ))
        .id();
    world.bevy_world_mut().get_mut::<Node>(icon).unwrap().margin.right = Val::Px(20.0);
    frames(&mut world, 2);
    assert_eq!(node(&world, later).padding.right, Val::Px(6.0));

    world.localization().unwrap().set_language("en").unwrap();
    frames(&mut world, 2);
    let back = node(&world, icon);
    assert_eq!(back.direction, InlineDirection::Ltr);
    assert_eq!((back.left, back.right), (Val::Px(5.0), Val::Auto));
    assert_eq!(
        (back.margin.left, back.margin.right),
        (Val::Px(10.0), Val::Px(20.0)),
        "the game's set stays"
    );
    assert_eq!(back.padding.right, Val::Px(4.0));
    assert_eq!(back.border_radius.bottom_left, Val::Px(6.0).into());
    let color = world.bevy_world().get::<BorderColor>(icon).unwrap();
    assert_eq!((color.left, color.right), (RED, BLUE));
    assert_eq!(world.bevy_world().get::<TextLayout>(label).unwrap().justify, Justify::Left);
    assert_eq!(node(&world, later).padding.left, Val::Px(6.0));
    assert!(world.bevy_world().get::<Mirrored>(icon).is_none());
}

/// A document under a mirror is left to its document, which mirrors it as its sheet is composed:
/// mirroring gives none of its elements anything, so none is mirrored twice, and in English each is
/// as it was.
#[test]
fn a_document_under_a_mirror_is_left_to_it() {
    let mut world = world();
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn((Node::default(), UiMirror)).id();
    let top = bevy.spawn((Node::default(), ChildOf(root))).id();
    let icon = bevy
        .spawn((
            Node {
                margin: UiRect { left: Val::Px(10.0), ..Default::default() },
                ..Node::default()
            },
            ChildOf(top),
        ))
        .id();
    crate::ui::style::prepare(bevy, top, &[top, icon], None);
    frames(&mut world, 2);

    world.localization().unwrap().set_language("ar").unwrap();
    frames(&mut world, 4);
    let bevy = world.bevy_world();
    assert!(bevy.get::<Mirrored>(root).is_some());
    assert!(bevy.get::<Mirrored>(top).is_none() && bevy.get::<Mirrored>(icon).is_none());
    assert_eq!(
        (node(&world, icon).margin.left, node(&world, icon).margin.right),
        (Val::Px(0.0), Val::Px(10.0)),
        "mirrored once, by its document"
    );

    world.localization().unwrap().set_language("en").unwrap();
    frames(&mut world, 4);
    assert_eq!(
        (node(&world, icon).margin.left, node(&world, icon).margin.right),
        (Val::Px(10.0), Val::Px(0.0))
    );
}

/// A node no longer under a mirror, as its mirror is taken off, is given back what mirroring gave it.
#[test]
fn a_node_no_longer_under_a_mirror_is_given_back() {
    let mut world = world();
    world.localization().unwrap().set_language("ar").unwrap();
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn((Node::default(), UiMirror)).id();
    let icon = bevy
        .spawn((
            Node {
                margin: UiRect { left: Val::Px(10.0), ..Default::default() },
                ..Node::default()
            },
            ChildOf(root),
        ))
        .id();
    frames(&mut world, 2);
    assert_eq!(node(&world, icon).margin.right, Val::Px(10.0));

    world.bevy_world_mut().entity_mut(root).remove::<UiMirror>();
    frames(&mut world, 2);
    assert_eq!(
        (node(&world, icon).margin.left, node(&world, icon).margin.right),
        (Val::Px(10.0), Val::Px(0.0))
    );
    assert_eq!(node(&world, root).direction, InlineDirection::Ltr);
}
