//! Which sprite is drawn over which: each sprite's sorting layer and its order in that layer, the
//! project's list of layers, and the order Bevy's 2D phase is put in by them.
//!
//! # A layer, then an order, then an axis
//!
//! A sprite carries a [`SortingOrder`]: its layer, by the identity the project's list gives it, and
//! its order in that layer. Every sprite brings one, Default and zero, as Bevy's `Sprite`
//! requires it here, as it requires `Anchor`. The project lists its layers in
//! `settings/sorting.json` ([`SortingLayers`]), Default first, its identity zero; a sprite on a
//! layer further down the list is drawn over every sprite on one above it, and of two on one layer,
//! the one of the higher order over the other. Between two of one layer and one order, the
//! project's [`SortAxis`] decides: on Z, the one further along `+Z` is drawn over, as Bevy draws
//! sprites by themselves; on Y, the one lower in the world, so in a game seen from above a
//! character in front of another is drawn in front. Where a sprite is is where its pivot is.
//!
//! A sprite naming a layer the list does not have is drawn as Default, and the log says so, once
//! for each layer named.
//!
//! # Bevy's order, put in the project's
//!
//! Bevy queues sprites into its 2D camera's `Transparent2d` phase with their Z as the key it sorts
//! them by (bevy_sprite_render 0.19.1, `src/render/mod.rs:586-597`), sorts that phase in
//! `RenderSystems::PhaseSort` (bevy_core_pipeline 0.19.1, `src/core_2d/mod.rs:77`) and batches its
//! sprites by their order after it (bevy_sprite_render 0.19.1, `src/lib.rs:117`). Between the two,
//! the engine sorts the phase again by each item's [`DrawKey`], kept for each sprite as the render
//! world takes its copy of the frame; what is not a sprite - a 2D mesh, 2D text - keeps Default,
//! zero and its own Z. Of one layer, one order and one place along the axis, a flat particle
//! emitter's trails are drawn over a sprite, and its particles over its trails ([`DrawKey::lift`]),
//! the same every frame rather than as Bevy's order happens to have them. What the editor draws in
//! 2D itself, a navmesh in 2D (`crate::scene_drawing`), comes after everything a scene draws
//! ([`DrawKey::over_all`]). The sort is stable, so what Bevy had in one place stays in that order, and
//! it is left out while no sprite is anywhere but Default and zero and the axis is Z, when it would
//! change nothing. A sprite's transform is never touched.
//!
//! # Groups
//!
//! A [`SortingGroup`] on an entity has everything under it sort among the rest as one, by the
//! group's layer and order at its place along the axis, and among themselves as above; where a
//! sprite comes is then a key of keys, a [`DrawOrder`]. See `group`.
//!
//! The Scene panel's click and its rectangle go by the same key ([`draw_order`]), so what is drawn
//! over the rest is what they find first.

use std::cmp::Ordering;

use bevy_app::App;
use bevy_ecs::prelude::*;
use bevy_math::FloatOrd;
use bevy_platform::collections::{HashMap, HashSet};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_sprite::Sprite;
use bevy_transform::components::GlobalTransform;
use serde::Deserialize;

use crate::error::{AbyssError, AbyssResult};
use crate::hint::SortingLayerRef;

mod group;

pub(crate) use group::GroupMembers;
pub use group::{DrawOrder, SortingGroup, draw_order};

#[cfg(test)]
mod tests;

/// What is drawn among sprites by its layer and order: a sprite, the mesh of a flat particle
/// emitter, which carries its emitter's (`crate::particles::draw`), and a square of a Tilemap's
/// tiles, which carries its Tilemap's (`crate::tilemap`).
pub(crate) type Sorted = Or<(
    With<Sprite>,
    With<crate::particles::draw::ParticleSurface>,
    With<crate::tilemap::TileChunk>,
)>;

/// Default's identity, the first layer of every project's list.
pub const DEFAULT_LAYER: u32 = 0;

/// Where a sprite is drawn among the others: its sorting layer, by the identity the project's list
/// gives it, and its order in that layer, a higher one drawn over a lower one. See the module's
/// notes.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Debug, PartialEq)]
pub struct SortingOrder {
    /// Its sorting layer, by its identity: [`DEFAULT_LAYER`] for Default.
    #[reflect(@SortingLayerRef)]
    pub layer: u32,
    /// Its order in that layer.
    pub order: i32,
}

/// What decides between two sprites of one layer and one order.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Deserialize)]
pub enum SortAxis {
    /// The one further along `+Z` is drawn over the other, as Bevy draws sprites by themselves.
    #[default]
    Z,
    /// The one lower in the world is drawn over the other, as in a game seen from above.
    Y,
}

/// One layer of the project's list: its identity, which a sprite keeps, and its name, which a
/// game's code finds it by.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct SortingLayer {
    /// Its identity, which stays with it as it is renamed and moved.
    pub id: u32,
    /// Its name.
    pub name: String,
}

/// The project's sorting layers, in the order they are drawn - the first under the rest - and what
/// decides between two sprites of one layer and order, as `settings/sorting.json` says them.
#[derive(Resource, Clone, Debug, PartialEq)]
pub struct SortingLayers {
    layers: Vec<SortingLayer>,
    ranks: HashMap<u32, u32>,
    axis: SortAxis,
}

impl Default for SortingLayers {
    /// Default alone, sorted on Z: a project that has said nothing.
    fn default() -> Self {
        let layers = vec![SortingLayer { id: DEFAULT_LAYER, name: "Default".to_owned() }];
        Self::new(layers, SortAxis::Z).expect("Default alone is a list")
    }
}

#[derive(Deserialize)]
struct WrittenLayer {
    id: u32,
    name: String,
}

#[derive(Deserialize)]
struct Written {
    layers: Vec<WrittenLayer>,
    #[serde(default)]
    axis: SortAxis,
}

impl SortingLayers {
    /// The list `json` says, as `settings/sorting.json` holds it: `{"layers": [{"id": 0, "name":
    /// "Default"}, {"id": 1, "name": "Characters"}], "axis": "Y"}`, the axis Z where it is not said.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidSortingLayers`] for text that is not one, saying why: as
    /// [`new`](Self::new), or an axis that is neither Z nor Y.
    pub fn parse(json: &str) -> AbyssResult<Self> {
        let written: Written = serde_json::from_str(json).map_err(|why| {
            AbyssError::InvalidSortingLayers(format!("the sorting layers cannot be read: {why}"))
        })?;
        let layers = written
            .layers
            .into_iter()
            .map(|layer| SortingLayer { id: layer.id, name: layer.name })
            .collect();
        Self::new(layers, written.axis)
    }

    /// The list of `layers`, in the order they are drawn, and `axis`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidSortingLayers`] for a list whose first layer is not Default, of
    /// identity zero, with two layers of one identity or one name, or a layer with no name.
    pub fn new(layers: Vec<SortingLayer>, axis: SortAxis) -> AbyssResult<Self> {
        let refused = |why: String| {
            Err(AbyssError::InvalidSortingLayers(format!(
                "the sorting layers cannot be used: {why}"
            )))
        };
        if layers.first().map(|layer| layer.id) != Some(DEFAULT_LAYER) {
            return refused("the first is not Default, of identity zero".to_owned());
        }

        let mut ranks = HashMap::with_capacity(layers.len());
        for (at, layer) in layers.iter().enumerate() {
            if layer.name.trim().is_empty() {
                return refused(format!("layer {} has no name", layer.id));
            }
            if layers[..at].iter().any(|other| other.name == layer.name) {
                return refused(format!("two layers are called {}", layer.name));
            }
            if ranks.insert(layer.id, at as u32).is_some() {
                return refused(format!("two layers are {}", layer.id));
            }
        }

        Ok(Self { layers, ranks, axis })
    }

    /// Its layers, in the order they are drawn, Default first.
    pub fn layers(&self) -> &[SortingLayer] {
        &self.layers
    }

    /// What decides between two sprites of one layer and one order.
    pub fn axis(&self) -> SortAxis {
        self.axis
    }

    /// The layer called `name`, by its identity, if there is one.
    pub fn named(&self, name: &str) -> Option<u32> {
        self.layers.iter().find(|layer| layer.name == name).map(|layer| layer.id)
    }

    /// Where the layer `id` is in the list, zero for Default: how far over the others it is
    /// drawn. `None` for an identity the list does not have.
    pub fn rank(&self, id: u32) -> Option<u32> {
        self.ranks.get(&id).copied()
    }

    /// The key a sprite is drawn by, with `order` on `transform`: its layer's place in the list -
    /// Default's for a layer it does not have - its order, and where it is along the axis.
    pub fn key(&self, order: SortingOrder, transform: &GlobalTransform) -> DrawKey {
        let at = transform.translation();
        DrawKey {
            rank: self.rank(order.layer).unwrap_or(0),
            order: order.order,
            tie: match self.axis {
                SortAxis::Z => at.z,
                SortAxis::Y => -at.y,
            },
            lift: 0,
        }
    }
}

/// Where something comes in the order sprites are drawn: its layer's place in the project's list,
/// its order in it, and where it is along the axis - compared in that order, and the greater drawn
/// later, over the lesser.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct DrawKey {
    /// Its layer's place in the list, zero for Default.
    pub rank: u32,
    /// Its order in its layer.
    pub order: i32,
    /// Its Z, or how low it is for Y: its height, the other way up.
    pub tie: f32,
    /// Of one layer, one order and one place, which is drawn over which: a sprite, nought, under a
    /// flat particle emitter's trails, [`TRAILS_LIFT`], under its particles, [`PARTICLES_LIFT`].
    pub lift: u8,
}

/// The lift of a flat particle emitter's trails: over a sprite where they tie; see [`DrawKey::lift`].
pub const TRAILS_LIFT: u8 = 1;

/// The lift of a flat particle emitter's particles: over its trails where they tie.
pub const PARTICLES_LIFT: u8 = 2;

/// The lift of what a flat particle emitter's mesh is: its trails' or its particles'.
pub(crate) fn lift_of(surface: &crate::particles::draw::ParticleSurface) -> u8 {
    if surface.trails { TRAILS_LIFT } else { PARTICLES_LIFT }
}

impl DrawKey {
    /// What is drawn, Default and zero, at `tie` along the axis: anything that is not a sprite.
    pub fn plain(tie: f32) -> Self {
        Self { rank: 0, order: 0, tie, lift: 0 }
    }

    /// What comes after everything a scene draws, at `tie` among what else does: a drawing of the
    /// editor's own in 2D, see `crate::scene_drawing`. No sprite's layer or order reaches it.
    pub fn over_all(tie: f32) -> Self {
        Self { rank: u32::MAX, order: i32::MAX, tie, lift: 0 }
    }

    /// Which of two is drawn first: the lesser, under the greater.
    pub fn compare(&self, other: &Self) -> Ordering {
        self.sortable().cmp(&other.sortable())
    }

    /// It as something that sorts, every number in it compared whole.
    fn sortable(&self) -> (u32, i32, FloatOrd, u8) {
        (self.rank, self.order, FloatOrd(self.tie), self.lift)
    }

    /// Whether it changes nothing of Bevy's order: Default and zero, sorted by Z, unlifted.
    fn is_plain(&self, axis: SortAxis) -> bool {
        self.rank == 0 && self.order == 0 && axis == SortAxis::Z && self.lift == 0
    }
}

/// The key `entity` is drawn by among sprites - a sprite, or a square of a Tilemap's tiles, which
/// carries its Tilemap's layer and order - by the world's list of layers, Default alone where it has
/// none; or `None` for an entity that is neither, or has no world transform.
pub fn draw_key(world: &World, entity: Entity) -> Option<DrawKey> {
    if world.get::<Sprite>(entity).is_none()
        && world.get::<crate::tilemap::TileChunk>(entity).is_none()
    {
        return None;
    }
    let transform = world.get::<GlobalTransform>(entity)?;
    let order = world.get::<SortingOrder>(entity).copied().unwrap_or_default();
    Some(match world.get_resource::<SortingLayers>() {
        Some(layers) => layers.key(order, transform),
        None => SortingLayers::default().key(order, transform),
    })
}

/// Adds the order to every world with sprites: the component, required by Bevy's `Sprite`, the
/// list of layers, Default alone until the project's is given, the sorting groups and which sprites
/// each draws, and the log of a layer the list does not have. Once: asked again, it adds nothing.
pub(crate) fn install(app: &mut App) {
    if app.world().contains_resource::<SortingLayers>() {
        return;
    }

    app.register_type::<SortingOrder>();
    app.register_type::<SortingGroup>();
    app.register_required_components::<Sprite, SortingOrder>();
    app.init_resource::<SortingLayers>();
    app.init_resource::<GroupMembers>();
    app.add_systems(bevy_app::Last, (say_unknown_layers, group::gather));
}

/// Says in the log, once for each, a layer a sprite or a sorting group names that the project's
/// list does not have, as a sprite's order or a group changes, or the list does.
#[allow(
    clippy::type_complexity,
    reason = "two queries each of what has changed and of everything, as Bevy writes them"
)]
fn say_unknown_layers(
    changed: Query<&SortingOrder, Changed<SortingOrder>>,
    every: Query<&SortingOrder>,
    changed_groups: Query<&SortingGroup, Changed<SortingGroup>>,
    every_group: Query<&SortingGroup>,
    layers: Res<SortingLayers>,
    mut said: Local<HashSet<u32>>,
) {
    let asked: Box<dyn Iterator<Item = (u32, &str)>> = if layers.is_changed() {
        Box::new(
            every
                .iter()
                .map(|order| (order.layer, "A sprite"))
                .chain(every_group.iter().map(|group| (group.layer, "A sorting group"))),
        )
    } else {
        Box::new(
            changed
                .iter()
                .map(|order| (order.layer, "A sprite"))
                .chain(changed_groups.iter().map(|group| (group.layer, "A sorting group"))),
        )
    };

    for (layer, what) in asked {
        if layers.rank(layer).is_none() && said.insert(layer) {
            bevy_log::warn!(
                "{what} is on sorting layer {layer}, which the project's list does not have; it is drawn on Default"
            );
        }
    }
}

/// The render world's half: each sprite's key as the frame is taken, and Bevy's 2D phase sorted
/// again by them after Bevy's own sort. See the module's notes.
pub(crate) mod render {
    use bevy_core_pipeline::core_2d::Transparent2d;
    use bevy_ecs::prelude::*;
    use bevy_platform::collections::HashMap;
    use bevy_render::render_phase::{SortedRenderPhase, ViewSortedRenderPhases};
    use bevy_render::sync_world::MainEntity;
    use bevy_render::view::ExtractedView;
    use bevy_render::{Extract, ExtractSchedule, Render, RenderApp, RenderSystems};
    use bevy_transform::components::GlobalTransform;

    use super::group::{GroupMembers, SortingGroup, compare, group_key};
    use super::{DrawKey, Sorted, SortingLayers, SortingOrder};

    /// Each sprite's key this frame and the innermost group it is drawn in, each such group's keys,
    /// and whether any of them changes Bevy's order.
    #[derive(Resource, Default)]
    pub(crate) struct ExtractedKeys {
        keys: HashMap<MainEntity, (DrawKey, Option<Entity>)>,
        groups: HashMap<Entity, Vec<(DrawKey, Entity)>>,
        needed: bool,
    }

    /// Where an item of the 2D phase comes: the keys of the groups it is drawn in, outermost first,
    /// and its own.
    #[derive(Clone, Copy, Debug)]
    pub(crate) struct Placed<'a> {
        groups: &'a [(DrawKey, Entity)],
        own: DrawKey,
    }

    impl Ord for Placed<'_> {
        fn cmp(&self, other: &Self) -> std::cmp::Ordering {
            compare(self.groups, self.own, other.groups, other.own)
        }
    }

    impl PartialOrd for Placed<'_> {
        fn partial_cmp(&self, other: &Self) -> Option<std::cmp::Ordering> {
            Some(self.cmp(other))
        }
    }

    impl PartialEq for Placed<'_> {
        fn eq(&self, other: &Self) -> bool {
            self.cmp(other).is_eq()
        }
    }

    impl Eq for Placed<'_> {}

    /// Adds the render world's half to a world that draws: after Bevy's sprite renderer, whose
    /// render world it is.
    pub(crate) fn install(app: &mut bevy_app::App) {
        use bevy_ecs::schedule::IntoScheduleConfigs;

        let Some(render_app) = app.get_sub_app_mut(RenderApp) else {
            return;
        };
        render_app.init_resource::<ExtractedKeys>();
        render_app.add_systems(ExtractSchedule, extract_keys);
        render_app.add_systems(
            Render,
            sort_by_keys
                .in_set(RenderSystems::PhaseSort)
                .after(bevy_render::render_phase::sort_phase_system::<Transparent2d>),
        );
    }

    /// Takes each sprite's key, and its groups', as the frame is copied to the render world; the
    /// key of each flat particle emitter's mesh, which carries its emitter's layer and order and is
    /// drawn among sprites by them (`crate::particles::draw`); and the editor's drawings in 2D,
    /// over all of them (`crate::scene_drawing`).
    #[allow(
        clippy::type_complexity,
        reason = "extracted queries of a few terms, as Bevy's own extract systems take"
    )]
    pub(crate) fn extract_keys(
        mut extracted: ResMut<ExtractedKeys>,
        layers: Extract<Option<Res<SortingLayers>>>,
        members: Extract<Option<Res<GroupMembers>>>,
        sprites: Extract<Query<(Entity, &SortingOrder, &GlobalTransform), Sorted>>,
        groups: Extract<Query<(&SortingGroup, Option<&GlobalTransform>)>>,
        surfaces: Extract<Query<(Entity, &crate::particles::draw::ParticleSurface)>>,
        #[cfg(feature = "editor")] drawings: Extract<
            Query<
                (Entity, &GlobalTransform),
                (With<crate::scene_drawing::SceneDrawing>, With<bevy_mesh::Mesh2d>),
            >,
        >,
    ) {
        let fallback = SortingLayers::default();
        let layers = layers.as_deref().unwrap_or(&fallback);
        let none = GroupMembers::default();
        extracted.fill(layers, &sprites, members.as_deref().unwrap_or(&none), |group| {
            groups.get(group).ok().map(|(carried, at)| group_key(layers, carried, at))
        });
        for (entity, surface) in &surfaces {
            extracted.lift(entity, super::lift_of(surface));
        }
        #[cfg(feature = "editor")]
        for (entity, at) in &drawings {
            extracted.over_all(entity, at.translation().z);
        }
    }

    impl ExtractedKeys {
        /// The keys of `sprites` by `layers`, and of the groups `members` says each is drawn in by
        /// `group`, in place of the last frame's.
        pub(crate) fn fill<'a>(
            &mut self,
            layers: &SortingLayers,
            sprites: impl IntoIterator<Item = (Entity, &'a SortingOrder, &'a GlobalTransform)>,
            members: &GroupMembers,
            group: impl Fn(Entity) -> Option<DrawKey>,
        ) {
            self.keys.clear();
            self.groups.clear();
            self.needed = false;

            for (entity, order, transform) in sprites {
                let key = layers.key(*order, transform);
                let innermost = members.groups(entity).map(|(innermost, chain)| {
                    self.groups.entry(innermost).or_insert_with(|| {
                        chain.iter().filter_map(|&each| Some((group(each)?, each))).collect()
                    });
                    innermost
                });
                self.needed |= innermost.is_some() || !key.is_plain(layers.axis());
                self.keys.insert(MainEntity::from(entity), (key, innermost));
            }
        }

        /// Lifts `entity`'s key over what it ties with, as a flat particle emitter's mesh is; see
        /// [`DrawKey::lift`]. Nothing for one with no key.
        pub(crate) fn lift(&mut self, entity: Entity, lift: u8) {
            if let Some((key, _)) = self.keys.get_mut(&MainEntity::from(entity)) {
                key.lift = lift;
                self.needed |= lift != 0;
            }
        }

        /// Puts `entity` after everything a scene draws, at `tie` among what else is, as a drawing
        /// of the editor's own in 2D is; see [`DrawKey::over_all`].
        #[cfg(feature = "editor")]
        pub(crate) fn over_all(&mut self, entity: Entity, tie: f32) {
            self.keys.insert(MainEntity::from(entity), (DrawKey::over_all(tie), None));
            self.needed = true;
        }

        /// Where an item of the 2D phase comes: its sprite's groups and key, or no group and
        /// Default and zero at the Z Bevy sorted it by for anything else.
        pub(crate) fn placed(&self, entity: MainEntity, sort_key: f32) -> Placed<'_> {
            let (own, innermost) =
                self.keys.get(&entity).copied().unwrap_or((DrawKey::plain(sort_key), None));
            let groups =
                innermost.and_then(|group| self.groups.get(&group)).map_or(&[][..], Vec::as_slice);
            Placed { groups, own }
        }

        /// Sorts one view's 2D phase again by the keys, where any of them changes Bevy's order.
        pub(crate) fn sort(&self, phase: &mut SortedRenderPhase<Transparent2d>) {
            if !self.needed {
                return;
            }

            // Stable: what Bevy had in one place stays in its order.
            phase.items.sort_by_cached_key(|entity, item| self.placed(entity.1, item.sort_key.0));
        }
    }

    /// Sorts each view's 2D phase again by the keys, after Bevy's sort and before its sprites are
    /// batched.
    pub(crate) fn sort_by_keys(
        views: Query<&ExtractedView>,
        mut phases: ResMut<ViewSortedRenderPhases<Transparent2d>>,
        extracted: Res<ExtractedKeys>,
    ) {
        for view in &views {
            if let Some(phase) = phases.get_mut(&view.retained_view_entity) {
                extracted.sort(phase);
            }
        }
    }
}
