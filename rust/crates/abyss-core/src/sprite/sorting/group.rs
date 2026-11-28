//! Sprites drawn together: a [`SortingGroup`] on an entity has everything under it - its own sprite
//! too - sort among the rest as one, by the group's layer and order, at the group's place along the
//! axis; inside, they sort among themselves as sprites always do.
//!
//! # A key of keys
//!
//! Where a sprite comes is then a [`DrawOrder`]: the key of each group it is drawn in, outermost
//! first, then its own, compared level by level. A sprite in no group has its own key alone, so it
//! sorts against a group as one sprite against another; two sprites of one group are told apart by
//! what comes after the group's level. Two groups with the same key are kept apart by which they
//! are, so neither's sprites come between the other's. Groups nest to any depth, and one marked
//! [`SortingGroup::sort_at_root`] leaves out the groups above it, sorting among everything at the
//! top as if it had no parent.
//!
//! # Worked out as the hierarchy changes
//!
//! Which groups each sprite is drawn in is kept in [`GroupMembers`], worked out again only on a
//! frame that reparents something, adds, changes or takes away a group, or adds a sprite - not
//! every frame. A sprite taken away goes with its parent or its own group, which a rebuild sees;
//! one with neither, a stand-in, leaves an entry nothing reads until the next. The groups' keys,
//! which move as they move, are taken each frame with the sprites' own. A stand-in drawing a frame
//! of another sprite for the editor (`crate::sprite::preview`) is drawn in that sprite's groups, and
//! a copy of a repeated Parallax 2D layer's sprite (`crate::parallax`) in its original's.

use std::cmp::Ordering;

use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::prelude::*;
use bevy_math::FloatOrd;
use bevy_platform::collections::HashMap;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_transform::components::GlobalTransform;

use super::{DrawKey, SortingLayers, SortingOrder};
use crate::hint::SortingLayerRef;
use crate::parallax::ParallaxCopy;
use crate::sprite::preview::FramePreview;

#[cfg(test)]
mod tests;

/// Everything under the entity carrying it - its own sprite too - drawn together: sorted among the
/// rest as one, by this layer and order, at this entity's place along the axis. See the module's
/// notes.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Debug, PartialEq)]
pub struct SortingGroup {
    /// Its sorting layer, by its identity: [`super::DEFAULT_LAYER`] for Default.
    #[reflect(@SortingLayerRef)]
    pub layer: u32,
    /// Its order in that layer.
    pub order: i32,
    /// Whether it leaves out the groups above it, sorting among everything at the top.
    pub sort_at_root: bool,
}

/// Where something comes in the order sprites are drawn, groups and all: the key of each sorting
/// group it is drawn in, outermost first, with which group it is, then its own key - compared level
/// by level, the greater drawn later, over the lesser. See the module's notes.
#[derive(Clone, Debug, PartialEq)]
pub struct DrawOrder {
    /// The groups it is drawn in, outermost first: each one's key, and which it is.
    pub groups: Vec<(DrawKey, Entity)>,
    /// Its own key.
    pub own: DrawKey,
}

impl DrawOrder {
    /// What is drawn in no group, Default and zero, at `tie` along the axis: anything that is not
    /// a sprite.
    pub fn plain(tie: f32) -> Self {
        Self { groups: Vec::new(), own: DrawKey::plain(tie) }
    }

    /// Which of two is drawn first: the lesser, under the greater.
    pub fn compare(&self, other: &Self) -> Ordering {
        compare(&self.groups, self.own, &other.groups, other.own)
    }
}

/// Which of two, each its groups' keys and its own, is drawn first: level by level, a group's key
/// and then which group it is; its own key last, before any group of the same key.
pub(crate) fn compare(
    groups: &[(DrawKey, Entity)],
    own: DrawKey,
    other_groups: &[(DrawKey, Entity)],
    other_own: DrawKey,
) -> Ordering {
    levels(groups, own).cmp(levels(other_groups, other_own))
}

/// Each level of an order, as something that sorts.
fn levels(
    groups: &[(DrawKey, Entity)],
    own: DrawKey,
) -> impl Iterator<Item = (u32, i32, FloatOrd, u8, Option<Entity>)> + '_ {
    let level = |key: DrawKey, group: Option<Entity>| {
        let (rank, order, tie, lift) = key.sortable();
        (rank, order, tie, lift, group)
    };
    groups
        .iter()
        .map(move |(key, group)| level(*key, Some(*group)))
        .chain(std::iter::once(level(own, None)))
}

/// The key a group is drawn by among what is beside it: its layer and order, where its entity is
/// along the axis.
pub(crate) fn group_key(
    layers: &SortingLayers,
    group: &SortingGroup,
    transform: Option<&GlobalTransform>,
) -> DrawKey {
    let order = SortingOrder { layer: group.layer, order: group.order };
    layers.key(order, transform.unwrap_or(&GlobalTransform::IDENTITY))
}

/// The most entities a walk up the hierarchy passes: a loop in it, which Bevy refuses, ends the
/// walk all the same.
const MOST_DEPTH: usize = 1024;

/// The groups `entity` is drawn in, outermost first: each entity from it up that carries one - it
/// too - as far as one sorted at the root. `read` gives an entity's parent, and whether that entity
/// carries a group sorted at the root, or one not, or none.
pub(crate) fn groups_of(
    entity: Entity,
    read: impl Fn(Entity) -> (Option<Entity>, Option<bool>),
) -> Vec<Entity> {
    let mut chain = Vec::new();
    let mut at = Some(entity);
    for _ in 0..MOST_DEPTH {
        let Some(here) = at else {
            break;
        };
        let (parent, group) = read(here);
        if let Some(at_root) = group {
            chain.push(here);
            if at_root {
                break;
            }
        }
        at = parent;
    }
    chain.reverse();
    chain
}

/// The key `entity`'s sprite is drawn by, groups and all, by the world's list of layers - Default
/// alone where it has none - or `None` for an entity with no sprite or no world transform.
pub fn draw_order(world: &World, entity: Entity) -> Option<DrawOrder> {
    let own = super::draw_key(world, entity)?;
    let fallback;
    let layers = match world.get_resource::<SortingLayers>() {
        Some(layers) => layers,
        None => {
            fallback = SortingLayers::default();
            &fallback
        }
    };
    let start = world.get::<ParallaxCopy>(entity).map_or(entity, |copy| copy.of);
    let chain = groups_of(start, |at| {
        (
            world.get::<ChildOf>(at).map(ChildOf::parent),
            world.get::<SortingGroup>(at).map(|group| group.sort_at_root),
        )
    });
    let groups = chain
        .into_iter()
        .filter_map(|group| {
            let carried = world.get::<SortingGroup>(group)?;
            Some((group_key(layers, carried, world.get::<GlobalTransform>(group)), group))
        })
        .collect();
    Some(DrawOrder { groups, own })
}

/// Which groups each sprite is drawn in, worked out again as the hierarchy or a group changes. See
/// the module's notes.
#[derive(Resource, Default, Debug)]
pub(crate) struct GroupMembers {
    /// The innermost group each sprite drawn in one is drawn in.
    of: HashMap<Entity, Entity>,
    /// Each innermost group's groups, outermost first, itself last.
    chains: HashMap<Entity, Vec<Entity>>,
}

impl GroupMembers {
    /// The innermost group `sprite` is drawn in, and its groups, outermost first, that one last;
    /// `None` for a sprite in no group.
    pub(crate) fn groups(&self, sprite: Entity) -> Option<(Entity, &[Entity])> {
        let innermost = *self.of.get(&sprite)?;
        Some((innermost, self.chains.get(&innermost)?.as_slice()))
    }
}

/// Works out again which groups each sprite is drawn in, on a frame that reparents something, adds,
/// changes or takes away a group, or adds a sprite; a stand-in in its sprite's.
#[allow(
    clippy::type_complexity,
    reason = "a query of everything whose change moves a sprite between groups, as Bevy writes one"
)]
pub(crate) fn gather(
    mut members: ResMut<GroupMembers>,
    changed: Query<(), Or<(Changed<ChildOf>, Changed<SortingGroup>, Added<SortingOrder>)>>,
    mut unparented: RemovedComponents<ChildOf>,
    mut ungrouped: RemovedComponents<SortingGroup>,
    sprites: Query<(Entity, Option<&FramePreview>, Option<&ParallaxCopy>), With<SortingOrder>>,
    hierarchy: Query<(Option<&ChildOf>, Option<&SortingGroup>)>,
    groups: Query<(), With<SortingGroup>>,
) {
    // Each read whatever else, so a removal is not seen again on a later frame.
    let removed = unparented.read().count() + ungrouped.read().count();
    if removed == 0 && changed.is_empty() {
        return;
    }

    let members = &mut *members;
    members.of.clear();
    members.chains.clear();
    if groups.is_empty() {
        return;
    }

    let read = |at: Entity| {
        hierarchy.get(at).map_or((None, None), |(parent, group)| {
            (parent.map(ChildOf::parent), group.map(|group| group.sort_at_root))
        })
    };
    for (sprite, preview, copy) in &sprites {
        let start = match (preview, copy) {
            (Some(preview), _) => preview.original,
            (None, Some(copy)) => copy.of,
            (None, None) => sprite,
        };
        let chain = groups_of(start, read);
        let Some(&innermost) = chain.last() else {
            continue;
        };
        members.of.insert(sprite, innermost);
        members.chains.entry(innermost).or_insert(chain);
    }
}
