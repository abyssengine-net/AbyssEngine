//! The project's sorting layers as `settings/sorting.json` says them, each sprite's key, the
//! component every sprite brings, what is said of a layer the list does not have, and Bevy's 2D
//! phase sorted again by the keys.

use bevy_app::App;
use bevy_core_pipeline::core_2d::Transparent2d;
use bevy_ecs::prelude::*;
use bevy_ecs::system::RunSystemOnce;
use bevy_math::FloatOrd;
use bevy_render::render_phase::{DrawFunctionId, PhaseItemExtraIndex, SortedRenderPhase};
use bevy_render::render_resource::CachedRenderPipelineId;
use bevy_render::sync_world::MainEntity;
use bevy_sprite::Sprite;
use bevy_transform::components::{GlobalTransform, Transform};

use super::GroupMembers;
use super::SortingGroup;
use super::render::ExtractedKeys;
use super::{
    DEFAULT_LAYER, DrawKey, SortAxis, SortingLayer, SortingLayers, SortingOrder, draw_key,
    say_unknown_layers,
};
use crate::error::AbyssError;

/// Default, Background, Characters and Foreground, in that order, sorted on `axis`.
fn layers(axis: SortAxis) -> SortingLayers {
    let named = |id: u32, name: &str| SortingLayer { id, name: name.to_owned() };
    SortingLayers::new(
        vec![
            named(0, "Default"),
            named(7, "Background"),
            named(3, "Characters"),
            named(9, "Foreground"),
        ],
        axis,
    )
    .unwrap()
}

fn at(x: f32, y: f32, z: f32) -> GlobalTransform {
    GlobalTransform::from(Transform::from_xyz(x, y, z))
}

fn refusal(json: &str) -> String {
    match SortingLayers::parse(json) {
        Err(AbyssError::InvalidSortingLayers(why)) => why,
        other => panic!("{json} was not refused as sorting layers: {other:?}"),
    }
}

/// The list is read as `settings/sorting.json` holds it, each layer's place its rank and its name
/// found; the axis Y where it says so and Z where it says nothing.
#[test]
fn the_list_is_read_as_the_project_keeps_it() {
    let read = SortingLayers::parse(
        r#"{"layers": [{"id": 0, "name": "Default"}, {"id": 7, "name": "Background"}, {"id": 3, "name": "Characters"}], "axis": "Y"}"#,
    )
    .unwrap();

    assert_eq!(read.axis(), SortAxis::Y);
    assert_eq!(read.layers().iter().map(|layer| layer.id).collect::<Vec<_>>(), [0, 7, 3]);
    assert_eq!(
        (read.rank(0), read.rank(7), read.rank(3), read.rank(4)),
        (Some(0), Some(1), Some(2), None)
    );
    assert_eq!(read.named("Characters"), Some(3));
    assert_eq!(read.named("characters"), None, "matched exactly");

    let plain = SortingLayers::parse(r#"{"layers": [{"id": 0, "name": "Default"}]}"#).unwrap();
    assert_eq!(plain.axis(), SortAxis::Z);
    assert_eq!(plain, SortingLayers::default());
}

/// A list is refused, saying why, with Default not first, two layers of one identity or name, a
/// layer with no name, an axis that is neither Z nor Y, or text that is no list.
#[test]
fn a_list_that_is_not_one_is_refused_saying_why() {
    assert!(refusal(r#"{"layers": [{"id": 4, "name": "Default"}]}"#).contains("not Default"));
    assert!(refusal(r#"{"layers": []}"#).contains("not Default"));
    assert!(
        refusal(r#"{"layers": [{"id": 0, "name": "Default"}, {"id": 2, "name": "A"}, {"id": 2, "name": "B"}]}"#)
            .contains("two layers are 2")
    );
    assert!(
        refusal(r#"{"layers": [{"id": 0, "name": "Default"}, {"id": 1, "name": "A"}, {"id": 2, "name": "A"}]}"#)
            .contains("two layers are called A")
    );
    assert!(
        refusal(r#"{"layers": [{"id": 0, "name": "Default"}, {"id": 1, "name": "  "}]}"#)
            .contains("layer 1 has no name")
    );
    assert!(
        refusal(r#"{"layers": [{"id": 0, "name": "Default"}], "axis": "X"}"#)
            .contains("cannot be read")
    );
    assert!(refusal("[]").contains("cannot be read"));
}

/// A sprite's key is its layer's place in the list, its order, and its Z - or, on Y, its height
/// the other way up; a layer the list does not have is Default's place.
#[test]
fn a_sprites_key_is_its_layers_place_its_order_and_the_axis() {
    let on = |layer: u32, order: i32| SortingOrder { layer, order };
    let z = layers(SortAxis::Z);
    assert_eq!(
        z.key(on(9, -2), &at(1.0, 2.0, 3.0)),
        DrawKey { rank: 3, order: -2, tie: 3.0, lift: 0 }
    );
    assert_eq!(
        z.key(on(42, 5), &at(1.0, 2.0, 3.0)),
        DrawKey { rank: 0, order: 5, tie: 3.0, lift: 0 },
        "no such layer"
    );

    let y = layers(SortAxis::Y);
    assert_eq!(
        y.key(on(3, 0), &at(1.0, 2.0, 3.0)),
        DrawKey { rank: 2, order: 0, tie: -2.0, lift: 0 }
    );
}

/// A later layer is drawn over an earlier one whatever their orders, a higher order over a lower
/// one on a layer whatever the tie, and the tie decides the rest.
#[test]
fn a_layer_outranks_an_order_which_outranks_the_axis() {
    let key = |rank: u32, order: i32, tie: f32| DrawKey { rank, order, tie, lift: 0 };
    let mut keys = vec![
        key(2, -100, 0.0),
        key(1, 100, 50.0),
        key(1, 3, 50.0),
        key(1, 3, -50.0),
        key(0, 0, 1000.0),
        DrawKey::plain(-1.0),
    ];
    keys.sort_by(DrawKey::compare);
    assert_eq!(
        keys,
        [
            key(0, 0, -1.0),
            key(0, 0, 1000.0),
            key(1, 3, -50.0),
            key(1, 3, 50.0),
            key(1, 100, 50.0),
            key(2, -100, 0.0)
        ]
    );
}

/// Every sprite brings its order, Default and zero, and keeps one given; the key of an entity
/// with a sprite follows the world's list, and one with none has none.
#[test]
fn every_sprite_brings_its_order() {
    let mut app = App::new();
    crate::render::enable_assets(&mut app, None);
    super::install(&mut app);

    let world = app.world_mut();
    let plain = world.spawn((Sprite::default(), at(0.0, 0.0, 4.0))).id();
    let ordered = world.spawn((Sprite::default(), SortingOrder { layer: 3, order: 2 })).id();
    let bare = world.spawn(Transform::default()).id();
    app.update();

    let world = app.world_mut();
    assert_eq!(world.get::<SortingOrder>(plain), Some(&SortingOrder::default()));
    assert_eq!(world.get::<SortingOrder>(ordered), Some(&SortingOrder { layer: 3, order: 2 }));
    assert_eq!(draw_key(world, plain), Some(DrawKey { rank: 0, order: 0, tie: 4.0, lift: 0 }));
    assert_eq!(
        draw_key(world, ordered),
        Some(DrawKey { rank: 0, order: 2, tie: 0.0, lift: 0 }),
        "Default alone"
    );
    assert_eq!(draw_key(world, bare), None);

    world.insert_resource(layers(SortAxis::Z));
    assert_eq!(draw_key(world, ordered), Some(DrawKey { rank: 2, order: 2, tie: 0.0, lift: 0 }));
    assert_eq!(SortingOrder::default().layer, DEFAULT_LAYER);
}

/// A layer the list does not have is said once, as a sprite comes to name it, and again for
/// another, but not as the sprite changes again; a list changed is looked through again, and the
/// layers sprites are on that it no longer has are said.
#[test]
fn a_layer_the_list_does_not_have_is_said_once() {
    crate::log::install();
    // What this test's own sprites and groups can say: the log is the process's, and tests running
    // beside this one say the same of theirs.
    let ours = |message: &str| {
        [
            "A sprite is on sorting layer 55,",
            "A sprite is on sorting layer 56,",
            "A sprite is on sorting layer 3,",
            "A sprite is on sorting layer 9,",
            "A sorting group is on sorting layer 57,",
            "A sorting group is on sorting layer 7,",
        ]
        .iter()
        .any(|start| message.starts_with(start))
    };
    let said_since = |from: u64| {
        let mut found = Vec::new();
        let mut after = from;
        while let Some((sequence, message)) =
            crate::log::read_after(after, |entry, _| (entry.sequence, entry.message.clone()))
        {
            after = sequence;
            if message.contains("which the project's list does not have") && ours(&message) {
                found.push(message);
            }
        }
        found
    };

    let mut world = World::new();
    world.insert_resource(layers(SortAxis::Z));
    let mut schedule = Schedule::default();
    schedule.add_systems(say_unknown_layers);

    let from = crate::log::latest();
    let lost = world.spawn(SortingOrder { layer: 55, order: 0 }).id();
    world.spawn(SortingOrder { layer: 3, order: 0 });
    schedule.run(&mut world);
    world.get_mut::<SortingOrder>(lost).unwrap().order = 4;
    schedule.run(&mut world);
    world.spawn(SortingOrder { layer: 56, order: 0 });
    schedule.run(&mut world);

    let said = said_since(from);
    assert_eq!(said.len(), 2, "{said:?}");
    assert!(said[0].contains("sorting layer 55") && said[0].contains("Default"), "{}", said[0]);
    assert!(said[1].contains("sorting layer 56"), "{}", said[1]);

    // Characters and Foreground taken off the list while sprites are on them, which no sprite
    // changing says.
    let from = crate::log::latest();
    world.spawn(SortingOrder { layer: 9, order: 0 });
    schedule.run(&mut world);
    assert!(said_since(from).is_empty(), "on the list");
    let named = |id: u32, name: &str| SortingLayer { id, name: name.to_owned() };
    world.insert_resource(SortingLayers::new(vec![named(0, "Default")], SortAxis::Z).unwrap());
    schedule.run(&mut world);
    let said = said_since(from);
    assert_eq!(said.len(), 2, "{said:?}");
    assert!(said.iter().any(|line| line.contains("sorting layer 3")), "{said:?}");
    assert!(said.iter().any(|line| line.contains("sorting layer 9")), "{said:?}");

    // A sorting group on a layer the list does not have, said as it comes to name it, and as the
    // list is changed to leave its layer out.
    let from = crate::log::latest();
    world.spawn(SortingGroup { layer: 57, ..SortingGroup::default() });
    schedule.run(&mut world);
    let said = said_since(from);
    assert_eq!(said.len(), 1, "{said:?}");
    assert!(said[0].starts_with("A sorting group is on sorting layer 57"), "{}", said[0]);
    let from = crate::log::latest();
    world.insert_resource(layers(SortAxis::Z));
    world.spawn(SortingGroup { layer: 7, ..SortingGroup::default() });
    schedule.run(&mut world);
    assert!(said_since(from).is_empty(), "Background on the list, 57 said already");
    let from = crate::log::latest();
    world.insert_resource(SortingLayers::new(vec![named(0, "Default")], SortAxis::Z).unwrap());
    schedule.run(&mut world);
    let said = said_since(from);
    assert_eq!(said.len(), 1, "{said:?}");
    assert!(said[0].starts_with("A sorting group is on sorting layer 7"), "{}", said[0]);
}

/// A sprite and a flat particle emitter's mesh are drawn by their layer and order; what else carries
/// one is not.
#[test]
fn sprites_and_flat_particles_are_sorted() {
    let mut world = World::new();
    let sprite = world
        .spawn((bevy_sprite::Sprite::default(), SortingOrder::default(), GlobalTransform::IDENTITY))
        .id();
    let particles = world
        .spawn((
            crate::particles::draw::ParticleSurface { trails: false, of: Entity::PLACEHOLDER },
            SortingOrder { layer: 1, order: 2 },
            GlobalTransform::IDENTITY,
        ))
        .id();
    world.spawn((SortingOrder::default(), GlobalTransform::IDENTITY));

    let mut sorted = world.query_filtered::<Entity, (With<SortingOrder>, super::Sorted)>();
    let mut found: Vec<Entity> = sorted.iter(&world).collect();
    let mut expected = vec![sprite, particles];
    found.sort();
    expected.sort();
    assert_eq!(found, expected);
}

/// An item of Bevy's 2D phase for `entity`, at `z`.
fn item(entity: u32, z: f32) -> Transparent2d {
    Transparent2d {
        sort_key: FloatOrd(z),
        entity: (Entity::from_raw_u32(entity).unwrap(), MainEntity::from(main(entity))),
        pipeline: CachedRenderPipelineId::INVALID,
        draw_function: DrawFunctionId(0),
        batch_range: 0..0,
        extracted_index: 0,
        extra_index: PhaseItemExtraIndex::None,
        indexed: true,
    }
}

/// The main world's entity a test's item stands for.
fn main(entity: u32) -> Entity {
    Entity::from_raw_u32(entity + 1000).unwrap()
}

fn drawn(phase: &SortedRenderPhase<Transparent2d>) -> Vec<u32> {
    phase.items.values().map(|item| item.entity.0.index_u32()).collect()
}

/// Of one layer, one order and one Z, a flat particle emitter's trails are drawn over a sprite and
/// its particles over its trails, whatever order Bevy had them in, though every key is Default and
/// zero on Z; lifted in no other way, a later Z is still drawn over an earlier one.
#[test]
fn a_flat_emitters_trails_and_particles_are_drawn_over_a_sprite_they_tie_with() {
    let z = layers(SortAxis::Z);
    let sprites = [
        (main(1), SortingOrder::default(), at(0.0, 0.0, 0.0)),
        (main(2), SortingOrder::default(), at(0.0, 0.0, 0.0)),
        (main(3), SortingOrder::default(), at(0.0, 0.0, 0.0)),
        (main(4), SortingOrder::default(), at(0.0, 0.0, -1.0)),
    ];
    let none = GroupMembers::default();
    let mut keys = ExtractedKeys::default();
    keys.fill(&z, sprites.iter().map(|(entity, order, at)| (*entity, order, at)), &none, |_| None);
    keys.lift(main(2), super::PARTICLES_LIFT);
    keys.lift(main(3), super::TRAILS_LIFT);
    keys.lift(main(4), super::PARTICLES_LIFT);

    // 1 a sprite, 2 the particles, 3 their trails, 4 another emitter's particles further back.
    let mut phase = SortedRenderPhase::<Transparent2d>::default();
    for (entity, z) in [(4, -1.0), (2, 0.0), (3, 0.0), (1, 0.0)] {
        phase.add_retained(item(entity, z));
    }
    keys.sort(&mut phase);
    assert_eq!(drawn(&phase), [4, 1, 3, 2]);

    let surface =
        |trails| crate::particles::draw::ParticleSurface { trails, of: Entity::PLACEHOLDER };
    assert_eq!((super::lift_of(&surface(true)), super::lift_of(&surface(false))), (1, 2));
}

/// Bevy's 2D phase, sorted by Z, is sorted again by the keys: a later layer over an earlier one, a
/// higher order over a lower one, and what is not a sprite at Default and zero by its Z; what has
/// one key stays in Bevy's order. Left as it is while every sprite is Default and zero on Z.
#[test]
fn bevys_2d_phase_is_sorted_again_by_the_keys() {
    let z = layers(SortAxis::Z);
    let on = |layer: u32, order: i32| SortingOrder { layer, order };
    let sprites = [
        (main(1), on(9, 0), at(0.0, 0.0, -5.0)),
        (main(2), on(3, 1), at(0.0, 0.0, 9.0)),
        (main(3), on(3, 1), at(0.0, 0.0, 9.0)),
        (main(4), on(0, 0), at(0.0, 0.0, 2.0)),
    ];
    let none = GroupMembers::default();
    let mut keys = ExtractedKeys::default();
    keys.fill(&z, sprites.iter().map(|(entity, order, at)| (*entity, order, at)), &none, |_| None);

    // As Bevy sorted them, by Z; 5 is a 2D mesh, at 3.
    let mut phase = SortedRenderPhase::<Transparent2d>::default();
    for (entity, z) in [(1, -5.0), (4, 2.0), (5, 3.0), (3, 9.0), (2, 9.0)] {
        phase.add_retained(item(entity, z));
    }

    keys.sort(&mut phase);
    assert_eq!(drawn(&phase), [4, 5, 3, 2, 1], "Default by Z, then Characters, then Foreground");

    // Every sprite Default and zero: Bevy's order, even where it would sort otherwise.
    let plain = [(main(1), SortingOrder::default(), at(0.0, 0.0, 9.0))];
    keys.fill(&z, plain.iter().map(|(entity, order, at)| (*entity, order, at)), &none, |_| None);
    let mut phase = SortedRenderPhase::<Transparent2d>::default();
    for (entity, z) in [(1, 9.0), (5, 3.0)] {
        phase.add_retained(item(entity, z));
    }
    keys.sort(&mut phase);
    assert_eq!(drawn(&phase), [1, 5], "nothing to change");

    // On Default, an order alone sorts: the higher over the lower, whatever their Z.
    let ordered = [
        (main(1), SortingOrder { layer: 0, order: 2 }, at(0.0, 0.0, -9.0)),
        (main(2), SortingOrder::default(), at(0.0, 0.0, 9.0)),
    ];
    keys.fill(&z, ordered.iter().map(|(entity, order, at)| (*entity, order, at)), &none, |_| None);
    let mut phase = SortedRenderPhase::<Transparent2d>::default();
    for (entity, z) in [(1, -9.0), (2, 9.0)] {
        phase.add_retained(item(entity, z));
    }
    keys.sort(&mut phase);
    assert_eq!(drawn(&phase), [2, 1], "an order on Default");

    // On Y, the lower is drawn over the higher.
    let y = layers(SortAxis::Y);
    let standing = [
        (main(1), SortingOrder::default(), at(0.0, -10.0, 0.0)),
        (main(2), SortingOrder::default(), at(0.0, 30.0, 0.0)),
    ];
    keys.fill(&y, standing.iter().map(|(entity, order, at)| (*entity, order, at)), &none, |_| None);
    let mut phase = SortedRenderPhase::<Transparent2d>::default();
    for (entity, z) in [(1, 0.0), (2, 0.0)] {
        phase.add_retained(item(entity, z));
    }
    keys.sort(&mut phase);
    assert_eq!(drawn(&phase), [2, 1]);
}

/// A drawing of the editor's own in 2D comes after everything a scene draws, a sprite on the last
/// layer at the highest order and one in a group included, wherever Bevy had it; and Bevy's order is
/// sorted again for it though every sprite is Default and zero on Z.
#[test]
fn the_editors_drawings_in_2d_come_after_everything() {
    let z = layers(SortAxis::Z);
    let sprites = [
        (main(1), SortingOrder { layer: 9, order: i32::MAX - 1 }, at(0.0, 0.0, 50.0)),
        (main(2), SortingOrder::default(), at(0.0, 0.0, 0.0)),
    ];
    let none = GroupMembers::default();
    let mut keys = ExtractedKeys::default();
    keys.fill(&z, sprites.iter().map(|(entity, order, at)| (*entity, order, at)), &none, |_| None);
    keys.over_all(main(5), -3.0);

    let mut phase = SortedRenderPhase::<Transparent2d>::default();
    for (entity, z) in [(5, -3.0), (2, 0.0), (1, 50.0)] {
        phase.add_retained(item(entity, z));
    }
    keys.sort(&mut phase);
    assert_eq!(drawn(&phase), [2, 1, 5]);

    let plain = [(main(2), SortingOrder::default(), at(0.0, 0.0, 9.0))];
    keys.fill(&z, plain.iter().map(|(entity, order, at)| (*entity, order, at)), &none, |_| None);
    keys.over_all(main(5), 0.0);
    let mut phase = SortedRenderPhase::<Transparent2d>::default();
    for (entity, z) in [(5, 0.0), (2, 9.0)] {
        phase.add_retained(item(entity, z));
    }
    keys.sort(&mut phase);
    assert_eq!(drawn(&phase), [2, 5], "sorted though every sprite is plain");
}

/// The order is added once, however often the sprites are: asked again, nothing panics and nothing
/// is added twice.
#[test]
fn the_order_is_added_once() {
    let mut app = App::new();
    crate::render::enable_assets(&mut app, None);
    super::install(&mut app);
    super::install(&mut app);
    let sprite = app.world_mut().spawn(Sprite::default()).id();
    app.world_mut().run_system_once(|orders: Query<&SortingOrder>| orders.iter().count()).unwrap();
    assert!(app.world().get::<SortingOrder>(sprite).is_some());
}
