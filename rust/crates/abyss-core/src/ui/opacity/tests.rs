//! An element drawn see-through with everything under it.

use bevy_color::{Color, LinearRgba};
use bevy_ecs::entity::EntityHashMap;
use bevy_ecs::entity::EntityIndexMap;
use bevy_math::{Affine2, Rect, Vec2};
use bevy_render::sync_world::{MainEntity, MainEntityHashMap};
use bevy_sprite::BorderRect;
use bevy_ui::{
    BackgroundGradient, BorderGradient, ColorStop, Gradient, LinearGradient, Node,
    ResolvedBorderRadius,
};
use bevy_ui_render::box_shadow::{ExtractedBoxShadow, ExtractedBoxShadows};
use bevy_ui_render::ui_texture_slice_pipeline::{
    ExtractedUiTextureSlice, ExtractedUiTextureSlices,
};
use bevy_ui_render::{
    ExtractedGlyph, ExtractedUiItem, ExtractedUiNode, ExtractedUiNodes, NodeType,
};

use super::*;
use crate::ui::{UiClasses, UiDocument, UiStyleSheets, show};
use crate::world::{AbyssWorld, WorldSetup};

fn frames(world: &mut AbyssWorld, count: usize) {
    for _ in 0..count {
        world.update_bevy().unwrap();
    }
}

fn faded(world: &AbyssWorld, entity: Entity) -> Option<f32> {
    world.bevy_world().resource::<Faded>().0.get(&entity).copied()
}

/// What an element is faded by is its own opacity times every one above it, down to what has
/// none; a tree with none, or only ones at 1, is drawn as it is. One above one below 1 is the top.
#[test]
fn an_element_is_faded_by_its_own_opacity_and_those_above_it() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let bevy = world.bevy_world_mut();
    let top = bevy.spawn((Node::default(), UiOpacity { opacity: 0.5 })).id();
    let middle = bevy.spawn((Node::default(), UiOpacity { opacity: 0.4 }, ChildOf(top))).id();
    let under = bevy.spawn((Node::default(), ChildOf(middle))).id();
    let plain = bevy.spawn((Node::default(), UiOpacity::default())).id();
    let beside = bevy.spawn((Node::default(), ChildOf(plain))).id();
    frames(&mut world, 1);
    assert_eq!(faded(&world, top), Some(0.5));
    assert!((faded(&world, middle).unwrap() - 0.2).abs() < 1e-6);
    assert!((faded(&world, under).unwrap() - 0.2).abs() < 1e-6);
    assert_eq!((faded(&world, plain), faded(&world, beside)), (None, None), "at 1, as it is");

    world.bevy_world_mut().get_mut::<UiOpacity>(top).unwrap().opacity = 1.0;
    frames(&mut world, 1);
    assert_eq!((faded(&world, top), faded(&world, middle)), (None, Some(0.4)));
    assert_eq!(faded(&world, under), Some(0.4));

    world.bevy_world_mut().get_mut::<UiOpacity>(middle).unwrap().opacity = 2.0;
    frames(&mut world, 1);
    assert!(world.bevy_world().resource::<Faded>().0.is_empty(), "every one at 1 or more");
}

/// Each thing extracted to draw of a faded element has its alpha multiplied - a background, a
/// glyph of its text, a box shadow and a sliced image - and what is of no faded element is drawn
/// as it is.
#[test]
fn what_is_drawn_of_a_faded_element_is_faded() {
    let faded_one = Entity::from_raw_u32(7).unwrap();
    let plain = Entity::from_raw_u32(8).unwrap();
    let mut faded = EntityHashMap::default();
    faded.insert(faded_one, 0.5);
    let color = LinearRgba::new(1.0, 0.5, 0.25, 0.8);
    // What Bevy keeps of an element: its items, each by the render entity drawing it.
    fn kept<T>(items: Vec<T>) -> (Entity, EntityIndexMap<T>) {
        let mut by = EntityIndexMap::default();
        for (at, item) in items.into_iter().enumerate() {
            by.insert(Entity::from_raw_u32(100 + at as u32).unwrap(), item);
        }
        (Entity::PLACEHOLDER, by)
    }
    let node = |item: ExtractedUiItem| ExtractedUiNode {
        z_order: 0.0,
        image: Default::default(),
        clip: None,
        item,
        transform: Affine2::IDENTITY,
    };
    let rect = || {
        node(ExtractedUiItem::Node {
            color,
            rect: Rect::default(),
            atlas_scaling: None,
            flip_x: false,
            flip_y: false,
            border_radius: ResolvedBorderRadius::ZERO,
            border: BorderRect::ZERO,
            node_type: NodeType::Rect,
        })
    };
    let glyph = || ExtractedGlyph { color, translation: Vec2::ZERO, rect: Rect::default() };
    let glyphs = |count: usize| {
        node(ExtractedUiItem::Glyphs { glyphs: (0..count).map(|_| glyph()).collect() })
    };
    let mut nodes = ExtractedUiNodes::default();
    nodes.uinodes.insert(MainEntity::from(faded_one), kept(vec![rect(), glyphs(2)]));
    nodes.uinodes.insert(MainEntity::from(plain), kept(vec![rect(), glyphs(1)]));
    let shadow = || ExtractedBoxShadow {
        stack_index: 0,
        transform: Affine2::IDENTITY,
        bounds: Vec2::ZERO,
        clip: None,
        color,
        radius: ResolvedBorderRadius::ZERO,
        blur_radius: 0.0,
        size: Vec2::ZERO,
    };
    let mut shadows = ExtractedBoxShadows { box_shadows: MainEntityHashMap::default() };
    shadows.box_shadows.insert(MainEntity::from(faded_one), kept(vec![shadow()]));
    shadows.box_shadows.insert(MainEntity::from(plain), kept(vec![shadow()]));
    let slice = || ExtractedUiTextureSlice {
        stack_index: 0,
        transform: Affine2::IDENTITY,
        rect: Rect::default(),
        atlas_rect: None,
        image: Default::default(),
        clip: None,
        color,
        image_scale_mode: Default::default(),
        flip_x: false,
        flip_y: false,
        inverse_scale_factor: 1.0,
    };
    let mut slices = ExtractedUiTextureSlices { slices: MainEntityHashMap::default() };
    slices.slices.insert(MainEntity::from(faded_one), kept(vec![slice()]));
    slices.slices.insert(MainEntity::from(plain), kept(vec![slice()]));

    fade_drawn(&faded, &mut nodes, &mut shadows, &mut slices);
    let alphas = |entity: Entity| -> Vec<f32> {
        nodes.uinodes[&MainEntity::from(entity)]
            .1
            .values()
            .flat_map(|node| match &node.item {
                ExtractedUiItem::Node { color, .. } => vec![color.alpha],
                ExtractedUiItem::Glyphs { glyphs } => {
                    glyphs.iter().map(|glyph| glyph.color.alpha).collect()
                }
            })
            .collect()
    };
    assert_eq!(alphas(faded_one), [0.4, 0.4, 0.4], "a faded background and its own glyphs");
    assert_eq!(alphas(plain), [0.8, 0.8], "of no faded element");
    let colors = |kept: &(Entity, EntityIndexMap<ExtractedUiNode>)| -> Vec<f32> {
        kept.1
            .values()
            .filter_map(|node| match &node.item {
                ExtractedUiItem::Glyphs { glyphs } => Some(glyphs[0].color.red),
                ExtractedUiItem::Node { .. } => None,
            })
            .collect()
    };
    assert_eq!(
        colors(&nodes.uinodes[&MainEntity::from(faded_one)]),
        [1.0],
        "the color itself as it is"
    );
    let shadow_alpha =
        |entity: Entity| shadows.box_shadows[&MainEntity::from(entity)].1[0].color.alpha;
    assert_eq!((shadow_alpha(faded_one), shadow_alpha(plain)), (0.4, 0.8));
    let slice_alpha = |entity: Entity| slices.slices[&MainEntity::from(entity)].1[0].color.alpha;
    assert_eq!((slice_alpha(faded_one), slice_alpha(plain)), (0.4, 0.8));
}

/// A faded element's gradients, of its background and its border, are faded for the moment Bevy
/// extracts them, unseen as a change, and given back as they were; one of no faded element is not.
#[test]
fn a_faded_elements_gradients_are_faded_and_given_back() {
    let mut world = World::new();
    let gradient = || {
        vec![Gradient::Linear(LinearGradient {
            stops: vec![
                ColorStop::auto(Color::srgba(1.0, 0.0, 0.0, 0.8)),
                ColorStop::auto(Color::WHITE),
            ],
            ..LinearGradient::default()
        })]
    };
    let faded_one = world.spawn((BackgroundGradient(gradient()), BorderGradient(gradient()))).id();
    let plain = world.spawn(BackgroundGradient(gradient())).id();
    let mut faded = Faded::default();
    faded.0.insert(faded_one, 0.5);
    world.insert_resource(faded);
    world.clear_trackers();
    let alphas = |world: &World, entity: Entity| -> Vec<f32> {
        let mut alphas = Vec::new();
        for gradients in [
            world.get::<BackgroundGradient>(entity).map(|gradient| &gradient.0),
            world.get::<BorderGradient>(entity).map(|gradient| &gradient.0),
        ]
        .into_iter()
        .flatten()
        {
            for gradient in gradients {
                if let Gradient::Linear(linear) = gradient {
                    alphas.extend(linear.stops.iter().map(|stop| stop.color.alpha()));
                }
            }
        }
        alphas
    };

    let held = fade_gradients_of(&mut world);
    assert_eq!(alphas(&world, faded_one), [0.4, 0.5, 0.4, 0.5]);
    assert_eq!(alphas(&world, plain), [0.8, 1.0], "of no faded element");
    assert!(!world.entity(faded_one).get_ref::<BackgroundGradient>().unwrap().is_changed());
    give_gradients_back(&mut world, held);
    assert_eq!(alphas(&world, faded_one), [0.8, 1.0, 0.8, 1.0]);
    assert!(!world.entity(faded_one).get_ref::<BorderGradient>().unwrap().is_changed());
}

/// A sheet's `opacity` fades an element, moving to its next over the transition the sheet names; an
/// element no rule fades is at 1, as on the web, so one a rule stops fading goes back to 1 over its
/// transition, and a keyframe that says only where it starts plays to 1.
#[test]
fn a_sheets_opacity_moves_over_its_transition() {
    let folder = std::env::temp_dir().join(format!("abyss-ui-opacity-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("ui")).unwrap();
    std::fs::write(
        folder.join("ui/menu.css"),
        ".panel { opacity: 0.25; transition: opacity 0.2s linear; }\n.panel.open { opacity: 1; }\n\
         .plain { transition: opacity 0.2s linear; }\n.plain.away { opacity: 0; }\n\
         @keyframes rise { from { opacity: 0; } }\n.plain.rising { animation: rise 0.3s linear; }",
    )
    .unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(folder.to_str().unwrap()))).unwrap();
    world.update_bevy().unwrap();
    let bevy = world.bevy_world_mut();
    let root =
        bevy.spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/menu.css".into()] })).id();
    let panel = bevy.spawn((Node::default(), UiClasses("panel".into()), ChildOf(root))).id();
    let plain = bevy.spawn((Node::default(), UiClasses("plain".into()), ChildOf(root))).id();
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    let opacity =
        |world: &AbyssWorld| world.bevy_world().get::<UiOpacity>(panel).map(|own| own.opacity);
    let until = |world: &mut AbyssWorld, done: &dyn Fn(&AbyssWorld) -> bool| {
        for _ in 0..800 {
            world.update_bevy().unwrap();
            if done(world) {
                return;
            }
            std::thread::sleep(std::time::Duration::from_millis(2));
        }
        panic!("it never happened");
    };
    until(&mut world, &|world| opacity(world) == Some(0.25));
    assert_eq!(faded(&world, panel), Some(0.25));
    let plain_at =
        |world: &AbyssWorld| world.bevy_world().get::<UiOpacity>(plain).map(|own| own.opacity);
    assert_eq!(plain_at(&world), Some(1.0), "no rule fades it");
    assert_eq!(faded(&world, plain), None, "drawn as it is");

    world.bevy_world_mut().entity_mut(panel).insert(UiClasses("panel open".into()));
    until(&mut world, &|world| opacity(world).is_some_and(|now| now > 0.25 && now < 1.0));
    until(&mut world, &|world| opacity(world) == Some(1.0));
    assert_eq!(faded(&world, panel), None, "drawn as it is");

    let between = |world: &AbyssWorld| plain_at(world).is_some_and(|now| now > 0.0 && now < 1.0);
    world.bevy_world_mut().entity_mut(plain).insert(UiClasses("plain away".into()));
    until(&mut world, &|world| plain_at(world) == Some(0.0));
    world.bevy_world_mut().entity_mut(plain).insert(UiClasses("plain".into()));
    until(&mut world, &between);
    until(&mut world, &|world| plain_at(world) == Some(1.0));

    world.bevy_world_mut().entity_mut(plain).insert(UiClasses("plain rising".into()));
    until(&mut world, &between);
    until(&mut world, &|world| plain_at(world) == Some(1.0));
    let _ = std::fs::remove_dir_all(folder);
}

/// An element a sheet fades is drawn faded from the frame it is first given its opacity: what is
/// faded is found once the frame's styles are in, not before.
#[test]
fn an_element_is_faded_from_its_first_frame() {
    let folder = std::env::temp_dir().join(format!("abyss-ui-first-fade-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("ui")).unwrap();
    std::fs::write(folder.join("ui/menu.css"), ".panel { opacity: 0.25; }").unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(folder.to_str().unwrap()))).unwrap();
    world.update_bevy().unwrap();
    let bevy = world.bevy_world_mut();
    let root =
        bevy.spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/menu.css".into()] })).id();
    let panel = bevy.spawn((Node::default(), UiClasses("panel".into()), ChildOf(root))).id();
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    for _ in 0..800 {
        world.update_bevy().unwrap();
        if world.bevy_world().get::<UiOpacity>(panel).is_some() {
            break;
        }
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    assert_eq!(world.bevy_world().get::<UiOpacity>(panel).map(|own| own.opacity), Some(0.25));
    assert_eq!(faded(&world, panel), Some(0.25), "in the frame it was given");
    let _ = std::fs::remove_dir_all(folder);
}
