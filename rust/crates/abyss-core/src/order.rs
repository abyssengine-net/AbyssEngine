//! Where an entity is among its siblings, and putting it somewhere else.
//!
//! # The hierarchy, on Bevy's
//!
//! The hierarchy is arranged by dragging: an entity dragged onto another becomes its child, and
//! one dragged up or down is put in another place among its siblings. An entity moved keeps where
//! it is in the world: its transform is worked out afresh against its new parent's, so that its
//! position, rotation and scale in the world stay as they were.
//!
//! Bevy has both halves for a child. Its parent's [`Children`] is an ordered list, and
//! `insert_child` puts an entity at a place in it, moving one already there
//! (bevy_ecs 0.20.1, `src/hierarchy.rs:298-300`, and `src/relationship/related_methods.rs:87-122`);
//! and `set_parent_in_place` keeps what Bevy draws an entity at by working out its transform
//! against its new parent's (bevy_transform 0.20.1, `src/commands.rs:46-66`), with
//! `GlobalTransform::reparented_to` (`src/components/global_transform.rs:185-193`). [`place`] does
//! the same sum, from the transforms themselves rather than from what Bevy last propagated, so two
//! moves in one frame are each worked out from where the other left the entity.
//!
//! # A move there and back is no move
//!
//! A transform is single precision, and the sum is not exact in it: done in single precision, as
//! `reparented_to` does it, through an inverse and a decomposition, it gave a scale of 1 back as
//! 0.99999976 after five moves out from under a turned parent and back. So [`place`] does it in
//! double precision, from unit rotations, which gives the nearest single-precision answer there is -
//! a scale of 1 under a turned parent of scale 1 is 1. That is not enough for a move back, which
//! starts from where the first move left the entity, rounded to single precision; so while an
//! entity stays where it is in the world, each parent it has been under gives it back the transform
//! it had there, and a move among its own siblings leaves its transform alone.
//!
//! # What Bevy has no order for
//!
//! An entity with no parent is in no list, so nothing says which of two comes first; Bevy lists
//! entities in whatever order its tables hold them, which changes as components come and go. They
//! are arranged by dragging as a parent's children are, so the engine keeps an order for them:
//! [`RootOrder`], on every entity with no parent that has been put in its place - by a move, or
//! by a load, which puts a scene's in the order its file lists them ([`order_roots`]). One that has
//! none comes after every one that has, by index, which is the order they were made in unless an
//! index was used twice. Like the order of a parent's children, it is what the file's own order
//! says, so a scene does not write it: it is the engine's to keep, and marked as what Bevy or a
//! plugin works out ([`crate::computed`]), which is what leaves it out of a scene and of the
//! inspector's normal view.
//!
//! The engine's own entities have no order and are never moved: they are nobody's to arrange.

use std::collections::HashMap;

use bevy_ecs::hierarchy::{ChildOf, Children};
use bevy_ecs::prelude::{Component, Entity, Resource, World};
use bevy_ecs::reflect::ReflectComponent;
use bevy_math::{DAffine3, DQuat};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_transform::components::Transform;

use crate::computed::ReflectComputed;
use crate::{AbyssError, AbyssResult};

/// Where an entity with no parent comes among the others that have none: the lower first.
///
/// See the module docs. The engine keeps it, and gives every one a place from zero whenever one
/// of them moves, so it is a position rather than a key.
#[derive(Component, Clone, Copy, Debug, Default, PartialEq, Eq, Reflect)]
#[reflect(Component, Default, Computed)]
pub struct RootOrder {
    /// Its place, from zero.
    pub index: u32,
}

/// Where an entity is: under which parent, and before which of its siblings.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Placement {
    /// Its parent, or `None` for an entity with none.
    pub parent: Option<Entity>,
    /// The sibling it comes before, or `None` for the last.
    pub before: Option<Entity>,
}

/// What each entity moved has had under the parents it has been under, while it has stayed where
/// it is in the world; see the module docs.
#[derive(Resource, Default)]
struct Moved(HashMap<Entity, Remembered>);

struct Remembered {
    /// Where the entity was in the world when it was last moved; anywhere else, it has moved since,
    /// and what is remembered no longer puts it there.
    world: DAffine3,
    /// Each parent it has been under since, where that parent was in the world then, and the
    /// transform the entity had under it.
    under: Vec<(Option<Entity>, DAffine3, Transform)>,
}

/// Registers [`RootOrder`], so the inspector can show it and a snapshot keep it.
pub fn install(app: &mut bevy_app::App) {
    app.register_type::<RootOrder>();
    app.init_resource::<Moved>();
}

/// The entities with no parent, the engine's own left out, in their order: by [`RootOrder`], and
/// then by index for those that have none.
pub fn roots(world: &World) -> Vec<Entity> {
    let mut found: Vec<(u32, u32, Entity)> = world
        .iter_entities()
        .filter(|entity| !entity.contains::<ChildOf>() && !crate::inspect::is_engine(entity))
        .map(|entity| {
            let order = entity.get::<RootOrder>().map_or(u32::MAX, |order| order.index);
            (order, entity.id().index().index(), entity.id())
        })
        .collect();

    found.sort_unstable_by_key(|&(order, index, _)| (order, index));
    found.into_iter().map(|(_, _, entity)| entity).collect()
}

/// Where every entity comes among its siblings, from zero: a child's place in its parent's
/// [`Children`], and one with no parent its place in [`roots`]. The engine's own entities with no
/// parent are not in it.
pub fn positions(world: &World) -> HashMap<Entity, u32> {
    let mut places = HashMap::new();

    for (at, root) in roots(world).into_iter().enumerate() {
        places.insert(root, at as u32);
    }

    for entity in world.iter_entities() {
        if let Some(children) = entity.get::<Children>() {
            for (at, &child) in children.iter().enumerate() {
                places.insert(child, at as u32);
            }
        }
    }

    places
}

/// Where an entity is now; `None` for one that is not there.
pub fn placement(world: &World, entity: Entity) -> Option<Placement> {
    let found = world.get_entity(entity).ok()?;
    let parent = found.get::<ChildOf>().map(ChildOf::parent);

    let siblings: Vec<Entity> = match parent {
        Some(parent) => world
            .get::<Children>(parent)
            .map(|children| children.iter().copied().collect())
            .unwrap_or_default(),
        None => roots(world),
    };

    let before = siblings
        .iter()
        .position(|&sibling| sibling == entity)
        .and_then(|at| siblings.get(at + 1).copied());

    Some(Placement { parent, before })
}

/// Puts an entity under `parent`, or among the entities with no parent for `None`, before
/// `before`, or last for `None`; and with `keep_world`, keeps where it is in the world by working
/// its transform out against its new parent's. Returns where it was.
///
/// A child is put in its parent's [`Children`]; an entity with no parent is given its place in
/// [`RootOrder`], and so is every other one, from zero. One put under a parent loses its
/// [`RootOrder`], which means nothing there.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity, a parent or a sibling that is not there, and
/// [`AbyssError::InvalidPlacement`] for a place it cannot go: under itself or anything under it,
/// before itself or an entity that is not a sibling there, or an entity the engine owns, moved or
/// moved under.
pub fn place(
    world: &mut World,
    entity: Entity,
    parent: Option<Entity>,
    before: Option<Entity>,
    keep_world: bool,
) -> AbyssResult<Placement> {
    let was = placement(world, entity).ok_or(AbyssError::EntityNotFound(entity.to_bits()))?;
    refuse_what_cannot_be(world, entity, parent, before)?;

    // Worked out before anything moves, against the transforms as they are.
    let local = if keep_world { kept(world, entity, was.parent, parent) } else { None };

    match parent {
        Some(parent) => {
            let siblings: Vec<Entity> = world
                .get::<Children>(parent)
                .map(|children| children.iter().copied().filter(|&child| child != entity).collect())
                .unwrap_or_default();
            let at = before
                .and_then(|before| siblings.iter().position(|&sibling| sibling == before))
                .unwrap_or(siblings.len());

            world.entity_mut(parent).insert_child(at, entity);
            world.entity_mut(entity).remove::<RootOrder>();
        }
        None => {
            world.entity_mut(entity).remove::<ChildOf>();

            let mut order: Vec<Entity> =
                roots(world).into_iter().filter(|&root| root != entity).collect();
            let at = before
                .and_then(|before| order.iter().position(|&root| root == before))
                .unwrap_or(order.len());
            order.insert(at, entity);
            number(world, &order);
        }
    }

    if let Some(local) = local
        && let Some(mut transform) = world.get_mut::<Transform>(entity)
    {
        *transform = local;
        settle(world, entity);
    }

    Ok(was)
}

/// Puts `entities`, each with no parent, after every other entity with no parent, in the order
/// given: what a load does with a scene's, in the order its file lists them.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for one that is not there, and [`AbyssError::InvalidPlacement`]
/// for one with a parent, or the engine's own. Nothing is ordered then.
pub fn order_roots(world: &mut World, entities: &[Entity]) -> AbyssResult<()> {
    for &entity in entities {
        let found =
            world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

        if found.contains::<ChildOf>() {
            return Err(AbyssError::InvalidPlacement(format!(
                "entity {} has a parent, so it has no place among the entities with none",
                entity.to_bits()
            )));
        }

        if crate::inspect::is_engine(&found) {
            return Err(owned(entity));
        }
    }

    let mut order: Vec<Entity> =
        roots(world).into_iter().filter(|root| !entities.contains(root)).collect();
    order.extend_from_slice(entities);
    number(world, &order);
    Ok(())
}

/// `entities` in the order a hierarchy lists them: depth first, each entity's children after it
/// in their order, from the entities with no parent in theirs. One under the engine's own, which
/// that walk does not reach, comes after the rest, by index.
pub fn depth_first(world: &World, entities: &[Entity]) -> Vec<Entity> {
    let wanted: std::collections::HashSet<Entity> = entities.iter().copied().collect();
    let mut ordered = Vec::with_capacity(entities.len());
    let mut stack: Vec<Entity> = roots(world).into_iter().rev().collect();
    let mut seen = std::collections::HashSet::new();

    while let Some(entity) = stack.pop() {
        if !seen.insert(entity) {
            continue;
        }

        if wanted.contains(&entity) {
            ordered.push(entity);
        }

        if let Some(children) = world.get::<Children>(entity) {
            stack.extend(children.iter().rev().copied());
        }
    }

    let mut rest: Vec<Entity> =
        entities.iter().copied().filter(|entity| !seen.contains(entity)).collect();
    rest.sort_unstable_by_key(|entity| entity.index());
    rest.dedup();
    ordered.extend(rest);
    ordered
}

/// Gives each of `order` its place from zero.
fn number(world: &mut World, order: &[Entity]) {
    for (at, &root) in order.iter().enumerate() {
        let index = at as u32;
        let mut found = world.entity_mut(root);

        // Only where it changes, so a move marks as changed only what it moved.
        if found.get::<RootOrder>().is_none_or(|order| order.index != index) {
            found.insert(RootOrder { index });
        }
    }
}

/// Refuses a place the entity cannot go; see [`place`].
fn refuse_what_cannot_be(
    world: &World,
    entity: Entity,
    parent: Option<Entity>,
    before: Option<Entity>,
) -> AbyssResult<()> {
    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    if crate::inspect::is_engine(&found) {
        return Err(owned(entity));
    }

    if let Some(parent) = parent {
        let above =
            world.get_entity(parent).map_err(|_| AbyssError::EntityNotFound(parent.to_bits()))?;
        if crate::inspect::is_engine(&above) {
            return Err(owned(parent));
        }

        // Up from the parent: the entity itself on the way means it would be its own ancestor.
        // Bounded by the number of entities, so a chain that somehow looped would stop.
        let mut at = Some(parent);
        for _ in 0..=world.entities().len() {
            let Some(step) = at else {
                break;
            };

            if step == entity {
                return Err(AbyssError::InvalidPlacement(format!(
                    "entity {} cannot go under itself, or under anything under it",
                    entity.to_bits()
                )));
            }

            at = world.get::<ChildOf>(step).map(ChildOf::parent);
        }
    }

    if let Some(before) = before {
        let beside =
            world.get_entity(before).map_err(|_| AbyssError::EntityNotFound(before.to_bits()))?;

        if before == entity {
            return Err(AbyssError::InvalidPlacement(format!(
                "entity {} cannot go before itself",
                entity.to_bits()
            )));
        }

        let under = beside.get::<ChildOf>().map(ChildOf::parent);
        if under != parent || (parent.is_none() && crate::inspect::is_engine(&beside)) {
            return Err(AbyssError::InvalidPlacement(format!(
                "entity {} is not among the siblings entity {} is going to",
                before.to_bits(),
                entity.to_bits()
            )));
        }
    }

    Ok(())
}

fn owned(entity: Entity) -> AbyssError {
    AbyssError::InvalidPlacement(format!(
        "entity {} is the engine's own, which nobody arranges",
        entity.to_bits()
    ))
}

/// The transform that keeps `entity` where it is in the world, moving from under `from` to under
/// `to`, or `None` for one with no transform: the one it had under `to`, if it has been there
/// since it was last anywhere else in the world, and otherwise worked out.
fn kept(
    world: &mut World,
    entity: Entity,
    from: Option<Entity>,
    to: Option<Entity>,
) -> Option<Transform> {
    let has = *world.get::<Transform>(entity)?;
    let placed = in_world(world, Some(entity));
    let here = in_world(world, from);
    let there = in_world(world, to);

    let mut moved = world.get_resource_or_init::<Moved>();
    let remembered =
        moved.0.entry(entity).or_insert_with(|| Remembered { world: placed, under: Vec::new() });

    // Moved since, or edited: what it had elsewhere would put it somewhere else now.
    if remembered.world != placed {
        remembered.world = placed;
        remembered.under.clear();
    }

    remembered.under.retain(|&(parent, _, _)| parent != from);
    remembered.under.push((from, here, has));

    let had = remembered
        .under
        .iter()
        .find(|&&(parent, was, _)| parent == to && was == there)
        .map(|&(_, _, transform)| transform);

    // Bevy's own sum (`reparented_to`), in double precision: exact for a transform without shear,
    // but for the rounding to single precision at the end.
    Some(had.unwrap_or_else(|| {
        let (scale, rotation, translation) =
            (there.inverse() * placed).to_scale_rotation_translation();
        Transform {
            translation: translation.as_vec3(),
            rotation: rotation.as_quat(),
            scale: scale.as_vec3(),
        }
    }))
}

/// Remembers where `entity` is in the world now it has moved, which is what it is to stay at for
/// what it had elsewhere to be given back; and forgets the entities that are gone.
fn settle(world: &mut World, entity: Entity) {
    let placed = in_world(world, Some(entity));
    let gone: Vec<Entity> = world
        .get_resource::<Moved>()
        .map(|moved| moved.0.keys().copied().filter(|&e| world.get_entity(e).is_err()).collect())
        .unwrap_or_default();

    let Some(mut moved) = world.get_resource_mut::<Moved>() else {
        return;
    };

    for entity in gone {
        moved.0.remove(&entity);
    }

    if let Some(remembered) = moved.0.get_mut(&entity) {
        remembered.world = placed;
    }
}

/// Where an entity is in the world, from its transform and every one above it: what Bevy's
/// propagation would make its `GlobalTransform`, in double precision, each rotation made a unit
/// one. The identity for `None`, and a missing transform counts as the identity.
fn in_world(world: &World, entity: Option<Entity>) -> DAffine3 {
    let mut chain = Vec::new();
    let mut at = entity;

    for _ in 0..=world.entities().len() {
        let Some(step) = at else {
            break;
        };

        chain.push(world.get::<Transform>(step).map_or(DAffine3::IDENTITY, precisely));
        at = world.get::<ChildOf>(step).map(ChildOf::parent);
    }

    chain.iter().rev().fold(DAffine3::IDENTITY, |above, local| above * *local)
}

/// A transform in double precision. Its rotation is made a unit one, which single precision holds
/// only to within a rounding: a scale worked out from one that is not comes out a little off 1.
fn precisely(transform: &Transform) -> DAffine3 {
    let rotation = transform.rotation.as_dquat();
    let unit = if rotation.length_squared() > 0.0 { rotation.normalize() } else { DQuat::IDENTITY };

    DAffine3::from_scale_rotation_translation(
        transform.scale.as_dvec3(),
        unit,
        transform.translation.as_dvec3(),
    )
}

#[cfg(test)]
mod tests {
    use bevy_math::{Quat, Vec3};

    use super::*;

    fn children(world: &World, parent: Entity) -> Vec<Entity> {
        world
            .get::<Children>(parent)
            .map(|children| children.iter().copied().collect())
            .unwrap_or_default()
    }

    /// A child goes before the sibling named, or last; and what it answers is where it was.
    #[test]
    fn a_child_goes_before_a_sibling_or_last() {
        let mut world = World::new();
        let parent = world.spawn(Transform::IDENTITY).id();
        let [a, b, c] = [(); 3].map(|()| world.spawn((Transform::IDENTITY, ChildOf(parent))).id());

        let was = place(&mut world, c, Some(parent), Some(a), false).unwrap();
        assert_eq!(was, Placement { parent: Some(parent), before: None });
        assert_eq!(children(&world, parent), [c, a, b]);

        let was = place(&mut world, a, Some(parent), None, false).unwrap();
        assert_eq!(was, Placement { parent: Some(parent), before: Some(b) });
        assert_eq!(children(&world, parent), [c, b, a]);

        // Before the one it already comes before: where it is.
        place(&mut world, c, Some(parent), Some(b), false).unwrap();
        assert_eq!(children(&world, parent), [c, b, a]);
    }

    /// Moved under another parent, and back out from under it, an entity stays where it is in the
    /// world, turned and scaled as it was; without being asked to, it keeps its transform instead.
    #[test]
    fn an_entity_moved_keeps_where_it_is_in_the_world() {
        let mut world = World::new();
        let parent = world
            .spawn(Transform {
                translation: Vec3::new(5.0, 0.0, 0.0),
                rotation: Quat::from_rotation_y(core::f32::consts::FRAC_PI_2),
                scale: Vec3::splat(2.0),
            })
            .id();
        let started = Transform {
            translation: Vec3::new(1.0, 2.0, 3.0),
            rotation: Quat::from_rotation_x(0.3),
            scale: Vec3::splat(4.0),
        };
        let entity = world.spawn(started).id();
        let placed = in_world(&world, Some(entity));

        place(&mut world, entity, Some(parent), None, true).unwrap();
        let local = *world.get::<Transform>(entity).unwrap();
        assert!(local.translation.distance(started.translation) > 1.0, "{local:?}");
        assert!(in_world(&world, Some(entity)).abs_diff_eq(placed, 1e-5));
        assert!(local.scale.abs_diff_eq(Vec3::splat(2.0), 1e-5), "{local:?}");

        place(&mut world, entity, None, None, true).unwrap();
        let back = *world.get::<Transform>(entity).unwrap();
        assert!(back.translation.abs_diff_eq(started.translation, 1e-5), "{back:?}");
        assert!(back.rotation.abs_diff_eq(started.rotation, 1e-5), "{back:?}");
        assert!(back.scale.abs_diff_eq(started.scale, 1e-5), "{back:?}");

        place(&mut world, entity, Some(parent), None, false).unwrap();
        assert_eq!(*world.get::<Transform>(entity).unwrap(), back);
    }

    /// A child moved out from under a turned, moved parent, and back under it, has the transform
    /// it had, to the last digit: what a person sees as 1 stays 1, not 0.999999.
    #[test]
    fn a_move_out_and_back_gives_back_the_transform_it_had() {
        let mut world = World::new();
        let parent = world
            .spawn(Transform {
                translation: Vec3::new(3.7, -1.25, 12.5),
                rotation: Quat::from_euler(bevy_math::EulerRot::YXZ, 0.9, -0.4, 2.1),
                scale: Vec3::ONE,
            })
            .id();
        let started = Transform {
            translation: Vec3::new(-9.0, -9.0, -0.233559),
            rotation: Quat::from_euler(bevy_math::EulerRot::YXZ, -2.158, -0.535, 0.291),
            scale: Vec3::ONE,
        };
        let child = world.spawn((started, ChildOf(parent))).id();

        for _ in 0..5 {
            place(&mut world, child, None, None, true).unwrap();
            place(&mut world, child, Some(parent), None, true).unwrap();
        }

        assert_eq!(*world.get::<Transform>(child).unwrap(), started);

        // By way of another parent, and out from under it, as well.
        let other = world
            .spawn(Transform {
                translation: Vec3::new(-0.3, 8.0, 1.0),
                rotation: Quat::from_rotation_z(1.1),
                scale: Vec3::splat(3.0),
            })
            .id();
        place(&mut world, child, None, None, true).unwrap();
        let out = *world.get::<Transform>(child).unwrap();
        place(&mut world, child, Some(other), None, true).unwrap();
        place(&mut world, child, None, None, true).unwrap();
        assert_eq!(*world.get::<Transform>(child).unwrap(), out);
        place(&mut world, child, Some(parent), None, true).unwrap();
        assert_eq!(*world.get::<Transform>(child).unwrap(), started);
    }

    /// Worked out afresh, a scale of 1 under a turned parent of scale 1 is 1, and under one of
    /// scale 2 it is a half; out from under that parent, it is 2. Whatever the turn.
    #[test]
    fn a_scale_worked_out_is_as_exact_as_single_precision_holds_it() {
        for turn in 0..24 {
            let angle = turn as f32 * 0.37;
            let rotation = Quat::from_euler(bevy_math::EulerRot::YXZ, angle, angle * 0.7, -angle);

            for (scale, under) in [(1.0, 1.0), (2.0, 0.5)] {
                let mut world = World::new();
                let parent = world
                    .spawn(Transform {
                        translation: Vec3::new(1.5, -2.0, 0.25),
                        rotation,
                        scale: Vec3::splat(scale),
                    })
                    .id();
                let entity =
                    world.spawn(Transform::from_rotation(Quat::from_rotation_y(angle * 1.3))).id();

                place(&mut world, entity, Some(parent), None, true).unwrap();
                let local = world.get::<Transform>(entity).unwrap().scale;
                assert_eq!(local, Vec3::splat(under), "turn {turn}, scale {scale}");

                let child = world.spawn((Transform::IDENTITY, ChildOf(parent))).id();
                place(&mut world, child, None, None, true).unwrap();
                let out = world.get::<Transform>(child).unwrap().scale;
                assert_eq!(out, Vec3::splat(scale), "turn {turn}, scale {scale}");
            }
        }
    }

    /// Put before another of its siblings, an entity keeps its transform as it is: it has not gone
    /// anywhere in the world, so nothing is worked out.
    #[test]
    fn a_move_among_siblings_leaves_the_transform_alone() {
        let mut world = World::new();
        let parent = world
            .spawn(
                Transform::from_rotation(Quat::from_rotation_x(0.8)).with_scale(Vec3::splat(1.7)),
            )
            .id();
        let started = Transform {
            translation: Vec3::new(0.1, 0.2, 0.3),
            rotation: Quat::from_rotation_z(0.4),
            scale: Vec3::new(1.0, 2.0, 3.0),
        };
        let first = world.spawn((Transform::IDENTITY, ChildOf(parent))).id();
        let entity = world.spawn((started, ChildOf(parent))).id();

        place(&mut world, entity, Some(parent), Some(first), true).unwrap();
        place(&mut world, entity, Some(parent), None, true).unwrap();
        assert_eq!(children(&world, parent), [first, entity]);
        assert_eq!(*world.get::<Transform>(entity).unwrap(), started);
    }

    /// Once an entity has moved in the world, or the parent it was under has, what it had there
    /// would put it somewhere else: it is worked out again, and stays where it is.
    #[test]
    fn what_moved_in_between_is_worked_out_again() {
        let mut world = World::new();
        let parent = world
            .spawn(Transform::from_xyz(4.0, 0.0, 0.0).with_rotation(Quat::from_rotation_y(0.5)))
            .id();
        let started = Transform::from_xyz(1.0, 1.0, 1.0);
        let child = world.spawn((started, ChildOf(parent))).id();

        // The entity moved, at the top.
        place(&mut world, child, None, None, true).unwrap();
        world.get_mut::<Transform>(child).unwrap().translation.x += 2.0;
        let placed = in_world(&world, Some(child));
        place(&mut world, child, Some(parent), None, true).unwrap();
        assert!(in_world(&world, Some(child)).abs_diff_eq(placed, 1e-5));
        assert_ne!(*world.get::<Transform>(child).unwrap(), started);

        // The parent moved, while the entity was out from under it.
        world.entity_mut(child).insert(started);
        place(&mut world, child, None, None, true).unwrap();
        world.get_mut::<Transform>(parent).unwrap().translation.y = 3.0;
        let placed = in_world(&world, Some(child));
        place(&mut world, child, Some(parent), None, true).unwrap();
        assert!(in_world(&world, Some(child)).abs_diff_eq(placed, 1e-5));
        assert_ne!(*world.get::<Transform>(child).unwrap(), started);
    }

    /// The entities with no parent come in the order they were made until one is put in its
    /// place; then every one of them has one, and one put under a parent has none.
    #[test]
    fn the_entities_with_no_parent_are_put_in_order() {
        let mut world = World::new();
        let [a, b, c] = [(); 3].map(|()| world.spawn(Transform::IDENTITY).id());
        assert_eq!(roots(&world), [a, b, c]);

        let was = place(&mut world, c, None, Some(a), false).unwrap();
        assert_eq!(was, Placement { parent: None, before: None });
        assert_eq!(roots(&world), [c, a, b]);
        assert_eq!(world.get::<RootOrder>(b), Some(&RootOrder { index: 2 }));

        place(&mut world, a, Some(b), None, false).unwrap();
        assert_eq!(roots(&world), [c, b]);
        assert_eq!(world.get::<RootOrder>(a), None);

        let was = place(&mut world, a, None, Some(b), false).unwrap();
        assert_eq!(was, Placement { parent: Some(b), before: None });
        assert_eq!(roots(&world), [c, a, b]);

        // One made since comes after them, until it is put somewhere.
        let d = world.spawn(Transform::IDENTITY).id();
        assert_eq!(roots(&world), [c, a, b, d]);
        assert_eq!(positions(&world)[&d], 3);
    }

    /// Under itself, under what is under it, before itself or an entity that is not a sibling
    /// there, and anything of the engine's own, are refused, and nothing moves.
    #[test]
    fn a_place_an_entity_cannot_go_is_refused() {
        let mut world = World::new();
        let parent = world.spawn(Transform::IDENTITY).id();
        let child = world.spawn((Transform::IDENTITY, ChildOf(parent))).id();
        let other = world.spawn(Transform::IDENTITY).id();
        let owned = world.spawn((Transform::IDENTITY, crate::engine::EngineOwned)).id();

        let refusals = [
            place(&mut world, parent, Some(parent), None, true),
            place(&mut world, parent, Some(child), None, true),
            place(&mut world, other, None, Some(other), true),
            place(&mut world, other, Some(parent), Some(other), true),
            place(&mut world, other, None, Some(child), true),
            place(&mut world, owned, None, None, true),
            place(&mut world, other, Some(owned), None, true),
            place(&mut world, other, None, Some(owned), true),
        ];

        for (which, refused) in refusals.into_iter().enumerate() {
            assert!(
                matches!(refused, Err(AbyssError::InvalidPlacement(_))),
                "{which}: {refused:?}"
            );
        }

        let gone = world.spawn_empty().id();
        world.despawn(gone);
        assert!(matches!(
            place(&mut world, other, Some(gone), None, true),
            Err(AbyssError::EntityNotFound(_))
        ));
        assert_eq!(children(&world, parent), [child]);
        assert_eq!(roots(&world), [parent, other]);
        assert!(world.get::<RootOrder>(parent).is_none());
    }

    /// What a load does with a scene's entities with no parent: after the rest, in the file's
    /// order. One with a parent is refused, and nothing is ordered.
    #[test]
    fn a_load_puts_its_entities_after_the_rest_in_its_order() {
        let mut world = World::new();
        let [a, b] = [(); 2].map(|()| world.spawn(Transform::IDENTITY).id());
        let [c, d] = [(); 2].map(|()| world.spawn(Transform::IDENTITY).id());
        let under = world.spawn((Transform::IDENTITY, ChildOf(a))).id();

        order_roots(&mut world, &[d, c]).unwrap();
        assert_eq!(roots(&world), [a, b, d, c]);

        assert!(matches!(
            order_roots(&mut world, &[b, under]),
            Err(AbyssError::InvalidPlacement(_))
        ));
        assert_eq!(roots(&world), [a, b, d, c]);
    }

    /// A hierarchy's order: each entity followed by its children in theirs, from the entities with
    /// no parent in theirs; and only the ones asked about.
    #[test]
    fn entities_are_listed_as_a_hierarchy_lists_them() {
        let mut world = World::new();
        let [a, b] = [(); 2].map(|()| world.spawn(Transform::IDENTITY).id());
        let [a1, a2] = [(); 2].map(|()| world.spawn((Transform::IDENTITY, ChildOf(a))).id());
        let a21 = world.spawn((Transform::IDENTITY, ChildOf(a2))).id();
        place(&mut world, b, None, Some(a), false).unwrap();
        place(&mut world, a2, Some(a), Some(a1), false).unwrap();

        assert_eq!(depth_first(&world, &[a1, a21, a, b, a2]), [b, a, a2, a21, a1]);
        assert_eq!(depth_first(&world, &[a1, b]), [b, a1]);

        let places = positions(&world);
        assert_eq!(
            [places[&b], places[&a], places[&a2], places[&a1], places[&a21]],
            [0, 1, 0, 1, 0]
        );
    }
}
