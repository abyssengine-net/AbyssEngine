//! Sorting groups: a character of several sprites sorted as one among the rest, its sprites among
//! themselves; two groups of one key kept apart; groups inside groups, and one sorted at the root;
//! which groups each sprite is drawn in, worked out as the hierarchy changes and not otherwise; and
//! Bevy's 2D phase sorted by them.

use bevy_app::App;
use bevy_core_pipeline::core_2d::Transparent2d;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::prelude::*;
use bevy_ecs::system::RunSystemOnce;
use bevy_math::FloatOrd;
use bevy_render::render_phase::{DrawFunctionId, PhaseItemExtraIndex, SortedRenderPhase};
use bevy_render::render_resource::CachedRenderPipelineId;
use bevy_render::sync_world::MainEntity;
use bevy_sprite::Sprite;
use bevy_transform::components::{GlobalTransform, Transform};

use super::{GroupMembers, SortingGroup, draw_order, group_key};
use crate::sprite::sorting::render::ExtractedKeys;
use crate::sprite::sorting::{SortAxis, SortingLayer, SortingLayers, SortingOrder};

/// Characters, the layer every sprite here is on.
const CHARACTERS: u32 = 3;

/// Default and Characters, sorted on Y: the lower drawn over the higher.
fn layers() -> SortingLayers {
    let named = |id: u32, name: &str| SortingLayer { id, name: name.to_owned() };
    SortingLayers::new(vec![named(0, "Default"), named(CHARACTERS, "Characters")], SortAxis::Y)
        .unwrap()
}

fn at(x: f32, y: f32) -> GlobalTransform {
    GlobalTransform::from(Transform::from_xyz(x, y, 0.0))
}

fn on(order: i32) -> SortingOrder {
    SortingOrder { layer: CHARACTERS, order }
}

fn group(order: i32) -> SortingGroup {
    SortingGroup { layer: CHARACTERS, order, sort_at_root: false }
}

/// A world sorted on Y.
fn world() -> World {
    let mut world = World::new();
    world.insert_resource(layers());
    world
}

/// A character standing at `y`: an entity there, grouped by `grouped`, with a body on Order 0 at its
/// feet and a weapon on Order 2 held higher up.
fn character(world: &mut World, x: f32, y: f32, grouped: Option<SortingGroup>) -> [Entity; 3] {
    let root = world.spawn(at(x, y)).id();
    if let Some(grouped) = grouped {
        world.entity_mut(root).insert(grouped);
    }
    let body = world.spawn((Sprite::default(), on(0), at(x, y), ChildOf(root))).id();
    let weapon = world.spawn((Sprite::default(), on(2), at(x + 4.0, y + 20.0), ChildOf(root))).id();
    [root, body, weapon]
}

/// `sprites` in the order they are drawn, first drawn first.
fn drawn(world: &World, sprites: &[Entity]) -> Vec<Entity> {
    let mut placed: Vec<_> =
        sprites.iter().map(|&sprite| (draw_order(world, sprite).unwrap(), sprite)).collect();
    placed.sort_by(|a, b| a.0.compare(&b.0));
    placed.into_iter().map(|(_, sprite)| sprite).collect()
}

/// Two characters, the goblin lower and so in front. Each sprite on its own, every weapon on Order
/// 2 comes after every body on Order 0, the knight's over the goblin; grouped, each character is
/// drawn whole, the one in front after the other, its weapon over its body.
#[test]
fn a_group_is_drawn_as_one_and_its_sprites_among_themselves() {
    let mut world = world();
    let [_, knight_body, knight_sword] = character(&mut world, 0.0, 0.0, None);
    let [_, goblin_body, goblin_club] = character(&mut world, 10.0, -10.0, None);
    let all = [knight_body, knight_sword, goblin_body, goblin_club];
    assert_eq!(drawn(&world, &all), [knight_body, goblin_body, knight_sword, goblin_club]);

    let mut world = self::world();
    let [_, knight_body, knight_sword] = character(&mut world, 0.0, 0.0, Some(group(0)));
    let [goblin, goblin_body, goblin_club] = character(&mut world, 10.0, -10.0, Some(group(0)));
    let all = [knight_body, knight_sword, goblin_body, goblin_club];
    assert_eq!(drawn(&world, &all), [knight_body, knight_sword, goblin_body, goblin_club]);
    let order = draw_order(&world, goblin_club).unwrap();
    assert_eq!(order.groups, [(group_key(&layers(), &group(0), Some(&at(10.0, -10.0))), goblin)]);
    assert_eq!(order.own, layers().key(on(2), &at(14.0, 10.0)));

    // A group's own order outranks where it stands.
    world.entity_mut(goblin).insert(group(-1));
    assert_eq!(drawn(&world, &all), [goblin_body, goblin_club, knight_body, knight_sword]);

    // Two groups of one key, standing level: one drawn whole, then the other.
    world.entity_mut(goblin).insert(group(0)).insert(at(10.0, 0.0));
    let order = drawn(&world, &all);
    let knight_first = order[0] == knight_body;
    let expected = if knight_first {
        [knight_body, knight_sword, goblin_body, goblin_club]
    } else {
        [goblin_body, goblin_club, knight_body, knight_sword]
    };
    assert_eq!(order, expected, "neither's sprites come between the other's");

    // A sprite carrying a group itself is drawn in it.
    world.entity_mut(goblin_body).insert(group(5));
    assert_eq!(draw_order(&world, goblin_body).unwrap().groups.len(), 2);
}

/// A rider grouped inside a horse's group is drawn whole within the horse, the horse with all on it
/// sorted against the rest; sorted at the root, the rider leaves the horse's group and sorts against
/// the rest by its own order.
#[test]
fn groups_nest_and_one_sorted_at_the_root_leaves_those_above_it() {
    let mut world = world();
    let horse = world.spawn((at(0.0, 0.0), group(0))).id();
    let horse_body = world.spawn((Sprite::default(), on(0), at(0.0, 0.0), ChildOf(horse))).id();
    let rider = world.spawn((at(0.0, 30.0), group(1), ChildOf(horse))).id();
    let rider_body = world.spawn((Sprite::default(), on(0), at(0.0, 30.0), ChildOf(rider))).id();
    let lance = world.spawn((Sprite::default(), on(3), at(9.0, 40.0), ChildOf(rider))).id();
    let tree = world.spawn((Sprite::default(), on(1), at(-20.0, -5.0))).id();
    let all = [horse_body, rider_body, lance, tree];

    assert_eq!(drawn(&world, &all), [horse_body, rider_body, lance, tree]);
    assert_eq!(draw_order(&world, lance).unwrap().groups.len(), 2, "the horse's, then the rider's");

    world.entity_mut(rider).insert(SortingGroup {
        layer: CHARACTERS,
        order: 2,
        sort_at_root: true,
    });
    assert_eq!(drawn(&world, &all), [horse_body, tree, rider_body, lance]);
    assert_eq!(draw_order(&world, lance).unwrap().groups.len(), 1, "the rider's alone");
    assert!(draw_order(&world, horse).is_none(), "no sprite");
}

fn members(app: &App) -> &GroupMembers {
    app.world().resource::<GroupMembers>()
}

/// Which groups each sprite is drawn in is worked out as the frame reparents something, adds,
/// changes or takes away a group, or adds a sprite — and on no other frame.
#[test]
fn which_groups_each_sprite_is_in_is_worked_out_as_the_hierarchy_changes() {
    let mut app = App::new();
    crate::sprite::sorting::install(&mut app);
    let registry = app.world().resource::<AppTypeRegistry>().read();
    let registered = registry.get(std::any::TypeId::of::<SortingGroup>());
    assert!(
        registered.is_some_and(|known| known.data::<ReflectComponent>().is_some()),
        "a component the editor and a scene find by reflection"
    );
    drop(registry);
    let outer = app.world_mut().spawn((group(0), at(0.0, 0.0))).id();
    let inner = app.world_mut().spawn((group(1), at(0.0, 0.0), ChildOf(outer))).id();
    let sprite = app.world_mut().spawn((Sprite::default(), ChildOf(inner))).id();
    let alone = app.world_mut().spawn(Sprite::default()).id();
    app.update();
    assert_eq!(members(&app).groups(sprite), Some((inner, &[outer, inner][..])));
    assert_eq!(members(&app).groups(alone), None);

    let worked = app.world().resource_ref::<GroupMembers>().last_changed();
    app.update();
    assert_eq!(
        app.world().resource_ref::<GroupMembers>().last_changed(),
        worked,
        "nothing changed"
    );

    // The inner group sorted at the root.
    app.world_mut().entity_mut(inner).insert(SortingGroup { sort_at_root: true, ..group(1) });
    app.update();
    assert_eq!(members(&app).groups(sprite), Some((inner, &[inner][..])));

    // Moved out of both, and back into the outer one alone.
    app.world_mut().entity_mut(sprite).remove::<ChildOf>();
    app.update();
    assert_eq!(members(&app).groups(sprite), None);
    app.world_mut().entity_mut(sprite).insert(ChildOf(outer));
    app.update();
    assert_eq!(members(&app).groups(sprite), Some((outer, &[outer][..])));

    // The group taken away; a sprite added under the inner one.
    app.world_mut().entity_mut(outer).remove::<SortingGroup>();
    app.update();
    assert_eq!(members(&app).groups(sprite), None);
    let added = app.world_mut().spawn((Sprite::default(), ChildOf(inner))).id();
    app.update();
    assert_eq!(members(&app).groups(added), Some((inner, &[inner][..])));
    app.world_mut().entity_mut(added).despawn();
    app.update();
    assert_eq!(members(&app).groups(added), None);
}

/// The render world takes each sprite's key and its groups' from the main world as Bevy hands it
/// over, each group by where it stands: the one in front drawn after the other, whichever it is.
#[test]
fn the_render_world_takes_each_groups_key_where_it_stands() {
    let mut app = App::new();
    crate::sprite::sorting::install(&mut app);
    app.insert_resource(layers());
    let world = app.world_mut();
    let [knight, knight_body, knight_sword] = character(world, 0.0, -10.0, Some(group(0)));
    let [goblin, goblin_body, goblin_club] = character(world, 10.0, 0.0, Some(group(0)));
    app.update();

    let mut main = bevy_render::MainWorld::default();
    std::mem::swap(&mut *main, app.world_mut());
    let mut render = World::new();
    render.insert_resource(main);
    render.init_resource::<ExtractedKeys>();
    let drawn = |render: &mut World| {
        render.run_system_once(crate::sprite::sorting::render::extract_keys).unwrap();
        let mut phase = SortedRenderPhase::<Transparent2d>::default();
        for (at, entity) in [knight_body, knight_sword, goblin_body, goblin_club].iter().enumerate()
        {
            phase.add_retained(item(at as u32, *entity, 0.0));
        }
        render.resource::<ExtractedKeys>().sort(&mut phase);
        phase.items.values().map(|item| item.entity.1.id()).collect::<Vec<Entity>>()
    };
    assert_eq!(drawn(&mut render), [goblin_body, goblin_club, knight_body, knight_sword]);

    // The two swapped: the goblin in front now.
    let mut main = render.resource_mut::<bevy_render::MainWorld>();
    main.entity_mut(knight).insert(at(0.0, 0.0));
    main.entity_mut(goblin).insert(at(10.0, -10.0));
    assert_eq!(drawn(&mut render), [knight_body, knight_sword, goblin_body, goblin_club]);
}

/// An item of Bevy's 2D phase for `entity`, at `z`.
fn item(at: u32, entity: Entity, z: f32) -> Transparent2d {
    Transparent2d {
        sort_key: FloatOrd(z),
        entity: (Entity::from_raw_u32(at).unwrap(), MainEntity::from(entity)),
        pipeline: CachedRenderPipelineId::INVALID,
        draw_function: DrawFunctionId(0),
        batch_range: 0..0,
        extracted_index: 0,
        extra_index: PhaseItemExtraIndex::None,
        indexed: true,
    }
}

/// Bevy's 2D phase, all at one Z, is sorted by the groups: the knight whole, then the goblin in
/// front of him whole.
#[test]
fn bevys_2d_phase_is_sorted_by_the_groups() {
    let mut app = App::new();
    crate::sprite::sorting::install(&mut app);
    app.insert_resource(layers());
    let world = app.world_mut();
    let [_, knight_body, knight_sword] = character(world, 0.0, 0.0, Some(group(0)));
    let [_, goblin_body, goblin_club] = character(world, 10.0, -10.0, Some(group(0)));
    let tree = world.spawn((Sprite::default(), on(0), at(30.0, -40.0))).id();
    app.update();

    let world = app.world_mut();
    let sprites: Vec<(Entity, SortingOrder, GlobalTransform)> = world
        .query_filtered::<(Entity, &SortingOrder, &GlobalTransform), With<Sprite>>()
        .iter(world)
        .map(|(entity, order, at)| (entity, *order, *at))
        .collect();
    let layers = layers();
    let mut keys = ExtractedKeys::default();
    keys.fill(
        &layers,
        sprites.iter().map(|(entity, order, at)| (*entity, order, at)),
        world.resource::<GroupMembers>(),
        |each| {
            let carried = world.get::<SortingGroup>(each)?;
            Some(group_key(&layers, carried, world.get::<GlobalTransform>(each)))
        },
    );

    let mut phase = SortedRenderPhase::<Transparent2d>::default();
    let order = [goblin_club, knight_sword, tree, goblin_body, knight_body];
    for (at, entity) in order.iter().enumerate() {
        phase.add_retained(item(at as u32, *entity, 0.0));
    }
    keys.sort(&mut phase);
    let drawn: Vec<Entity> = phase.items.values().map(|item| item.entity.1.id()).collect();
    assert_eq!(drawn, [knight_body, knight_sword, goblin_body, goblin_club, tree]);

    // On Z, every sprite Default and zero, a group alone changes Bevy's order: in a group of
    // Order 1, a sprite behind comes after one in front.
    let z =
        SortingLayers::new(vec![SortingLayer { id: 0, name: "Default".to_owned() }], SortAxis::Z)
            .unwrap();
    let mut app = App::new();
    crate::sprite::sorting::install(&mut app);
    let world = app.world_mut();
    let over =
        world.spawn((SortingGroup { order: 1, ..SortingGroup::default() }, at(0.0, 0.0))).id();
    let behind = world
        .spawn((
            Sprite::default(),
            GlobalTransform::from(Transform::from_xyz(0.0, 0.0, -5.0)),
            ChildOf(over),
        ))
        .id();
    let front = world
        .spawn((Sprite::default(), GlobalTransform::from(Transform::from_xyz(0.0, 0.0, 5.0))))
        .id();
    app.update();
    let world = app.world_mut();
    let plain = [
        (behind, SortingOrder::default(), GlobalTransform::default()),
        (front, SortingOrder::default(), GlobalTransform::default()),
    ];
    let mut keys = ExtractedKeys::default();
    keys.fill(
        &z,
        plain.iter().map(|(entity, order, at)| (*entity, order, at)),
        world.resource::<GroupMembers>(),
        |each| {
            let carried = world.get::<SortingGroup>(each)?;
            Some(group_key(&z, carried, world.get::<GlobalTransform>(each)))
        },
    );
    let mut phase = SortedRenderPhase::<Transparent2d>::default();
    phase.add_retained(item(0, behind, -5.0));
    phase.add_retained(item(1, front, 5.0));
    keys.sort(&mut phase);
    let drawn: Vec<Entity> = phase.items.values().map(|item| item.entity.1.id()).collect();
    assert_eq!(drawn, [front, behind]);
}
