//! A text given a width is as tall as its text wrapped at that width, however its parent asks.

use bevy_ecs::prelude::*;
use bevy_math::Vec2;
use bevy_text::TextFont;
use bevy_ui::widget::Text;
use bevy_ui::{AlignItems, ComputedNode, FlexDirection, JustifyContent, Node, Val};

use super::Settled;
use crate::world::{AbyssWorld, WorldSetup};

const LABEL: &str = "Field of view: 70°";

fn world() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

/// A screen centering what is in it, with a row of a button, a label 296 pixels wide and a button,
/// as wide as its content; and the label's text again, with no width, which fits in one line.
fn menu(world: &mut AbyssWorld) -> (Entity, Entity, Entity) {
    let bevy = world.bevy_world_mut();
    let screen = bevy
        .spawn(Node {
            width: Val::Px(1920.0),
            height: Val::Px(1080.0),
            flex_direction: FlexDirection::Column,
            justify_content: JustifyContent::Center,
            align_items: AlignItems::Center,
            ..Node::default()
        })
        .id();
    let row = bevy
        .spawn((
            Node {
                flex_direction: FlexDirection::Row,
                align_items: AlignItems::Center,
                column_gap: Val::Px(10.0),
                ..Node::default()
            },
            ChildOf(screen),
        ))
        .id();
    let button = Node { width: Val::Px(52.0), height: Val::Px(52.0), ..Node::default() };
    bevy.spawn((button.clone(), ChildOf(row)));
    let label = bevy
        .spawn((
            Node { width: Val::Px(296.0), ..Node::default() },
            Text::new(LABEL),
            TextFont::from_font_size(24.0),
            ChildOf(row),
        ))
        .id();
    bevy.spawn((button, ChildOf(row)));
    let free = bevy
        .spawn((Node::default(), Text::new(LABEL), TextFont::from_font_size(24.0), ChildOf(screen)))
        .id();
    (row, label, free)
}

fn size(world: &AbyssWorld, entity: Entity) -> Vec2 {
    world.bevy_world().get::<ComputedNode>(entity).unwrap().size()
}

/// The row asks the label its least width, at which Bevy would say it is a word a line tall: it is
/// one line tall, the row as tall as its buttons.
#[test]
fn a_label_of_a_fixed_width_in_a_row_is_one_line_tall() {
    let mut world = world();
    let (row, label, free) = menu(&mut world);
    for _ in 0..3 {
        world.update_bevy().unwrap();
    }

    let line = size(&world, free).y;
    assert!(line > 20.0 && line < 40.0, "one line of 24 pixel text: {line}");
    assert_eq!(size(&world, label), Vec2::new(296.0, line));
    assert_eq!(size(&world, row).y, 52.0);
    assert!(world.bevy_world().get::<Settled>(label).is_some());
    assert!(world.bevy_world().get::<Settled>(free).is_none(), "Bevy's own, with no width");
}

/// A text whose width stops being settled is measured as Bevy measures it again; one given a width
/// is the engine's, and a text too long for its width wraps in it.
#[test]
fn a_text_is_the_engines_while_its_width_is_settled() {
    let mut world = world();
    let (_, label, free) = menu(&mut world);
    for _ in 0..3 {
        world.update_bevy().unwrap();
    }
    let line = size(&world, free).y;

    world.bevy_world_mut().get_mut::<Node>(label).unwrap().width = Val::Auto;
    world.bevy_world_mut().get_mut::<Node>(free).unwrap().width = Val::Px(60.0);
    for _ in 0..3 {
        world.update_bevy().unwrap();
    }
    assert!(world.bevy_world().get::<Settled>(label).is_none());
    assert_eq!(size(&world, label).y, line, "its own width, one line");
    assert!(world.bevy_world().get::<Settled>(free).is_some());
    assert_eq!(size(&world, free).x, 60.0);
    assert!(size(&world, free).y >= line * 2.0, "wrapped in 60 pixels: {}", size(&world, free).y);
}
