//! Parallax: whatever is on an entity with a [`Parallax2D`], and everything under it, drawn offset
//! as the game's camera moves: slower than the level for what is far, faster for what passes in
//! front.
//!
//! # Drawn where it would be seen
//!
//! A layer is drawn shifted by how far the game's camera has moved since the layer was first drawn
//! during play, times one minus its Speed, plus how far it has drifted on its own ([`shift`]): a
//! Speed of 0 stays with the camera, like a sky, and 1 moves with the level. While the editor is
//! not playing nothing is shifted, so the Scene panel shows each layer where it is placed, as the
//! game sees it at the start. Only where it is drawn moves (its entities' world transforms,
//! recomputed after Bevy's from their own; `GlobalTransform`), never their `Transform`, so a scene
//! keeps each layer as placed. The game's camera is its active camera of the lowest order, a 2D
//! one first.
//!
//! # Repeated
//!
//! A layer that repeats every so many units across or up is drawn again that far apart, as often
//! as fills the camera's view plus one more each side ([`ParallaxLayers`]): copies of what it draws
//! (its sprites, Tilemaps and 2D meshes, with their transforms and how they are drawn, and none of
//! their other components), which the engine keeps, saves nowhere and releases with it, rebuilt
//! when its entities change and updated with what changed. A copy is sorted among sprites in the
//! groups of the entity it copies (`crate::sprite::SortingGroup`), and the Scene panel selects
//! that entity when a copy is clicked.

use bevy_app::{App, PostUpdate};
use bevy_camera::visibility::{RenderLayers, Visibility, VisibilitySystems};
use bevy_camera::{Camera, Camera2d, Projection};
use bevy_ecs::change_detection::{DetectChanges, Tick};
use bevy_ecs::component::Component;
use bevy_ecs::entity::EntityHashMap;
use bevy_ecs::prelude::*;
use bevy_ecs::schedule::SystemSet;
use bevy_math::{IVec2, Vec2, Vec3};
use bevy_mesh::Mesh2d;
use bevy_platform::collections::HashMap;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_sprite::Sprite;
use bevy_sprite_render::{ColorMaterial, MeshMaterial2d};
use bevy_time::Time;
use bevy_transform::TransformSystems;
use bevy_transform::components::{GlobalTransform, Transform};

use crate::engine::EngineOwned;
use crate::game::{GameMode, GamePlay};
use crate::hint::Tooltip;

#[cfg(test)]
mod tests;

/// The most copies a layer is drawn as, each way it repeats: one repeating every hair would
/// otherwise be copied without end.
const MOST_COPIES: i32 = 32;

/// What is on an entity, and everything under it, drawn moved as the game's camera moves; see the
/// module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct Parallax2D {
    /// How it moves with the camera, across and up: 0 stays with it, 1 moves with the level.
    #[reflect(@Tooltip("How it moves with the camera, across and up: 0 stays with the camera, like a sky; 1 moves with the level; between, farther away; above 1, in front."))]
    pub speed: Vec2,
    /// Every how many units it repeats, across and up; zero for not.
    #[reflect(@Tooltip("Every how many units it is drawn again, across and up, so it never ends: its picture's width over its Pixels Per Unit. 0 for not."))]
    pub repeat: Vec2,
    /// How many units a second it moves on its own while the game plays, across and up.
    #[reflect(@Tooltip("How many units a second it moves on its own while the game plays, across and up: clouds drifting. With Repeat it comes back round."))]
    pub drift: Vec2,
}

impl Default for Parallax2D {
    /// Half as fast as the level each way, not repeated, and still.
    fn default() -> Self {
        Self { speed: Vec2::splat(0.5), repeat: Vec2::ZERO, drift: Vec2::ZERO }
    }
}

/// On each copy the engine draws of a repeated layer: the layer it is of, and the entity of it.
#[derive(Component, Clone, Copy, Debug)]
pub struct ParallaxCopy {
    /// The layer's entity.
    pub layer: Entity,
    /// The entity of the layer - it or one under it - this is a copy of.
    pub of: Entity,
}

/// Where layers are shifted and their copies placed, each frame: after Bevy works out where
/// everything is, and before anything reads where it is drawn.
#[derive(SystemSet, Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub struct ParallaxShift;

/// Each layer the engine has drawn: by its entity.
#[derive(Resource, Default)]
pub struct ParallaxLayers {
    kept: EntityHashMap<Layer>,
    /// When the layers were last seen to, for what changed since.
    seen: Option<Tick>,
}

impl ParallaxLayers {
    /// How far the layer on `layer` is drawn from where it is placed now, if it is a layer being
    /// drawn.
    pub fn shift_of(&self, layer: Entity) -> Option<Vec2> {
        self.kept.get(&layer).map(|kept| kept.shift)
    }

    /// The copies of the layer on `layer` drawn now, each by the steps of its Repeat it is from it.
    pub fn copies_of(&self, layer: Entity) -> Vec<(IVec2, Entity)> {
        let mut copies: Vec<_> = self
            .kept
            .get(&layer)
            .map(|kept| kept.copies.iter().map(|(step, copy)| (*step, copy.entities[0])).collect())
            .unwrap_or_default();
        copies.sort_by_key(|(step, _)| (step.y, step.x));
        copies
    }
}

/// One layer as the engine draws it.
#[derive(Default)]
struct Layer {
    /// Where the game's camera was as the layer was first drawn while the game plays.
    anchor: Option<Vec2>,
    /// How far it has drifted while the game plays.
    drifted: Vec2,
    /// How far it is drawn from where it is placed.
    shift: Vec2,
    /// What its copies were made of: it and everything under it, parents first.
    made_of: Vec<Entity>,
    /// Its copies, by the steps of its Repeat each is from it.
    copies: HashMap<IVec2, Copied>,
}

/// One copy of a layer: its entities, each the copy of the one at its place in the layer's list.
struct Copied {
    entities: Vec<Entity>,
}

/// Registers the component.
pub(crate) fn install(app: &mut App) {
    app.register_type::<Parallax2D>();
}

/// Shifts the layers and places their copies each frame; see [`ParallaxShift`].
pub(crate) fn install_rendering(app: &mut App) {
    app.init_resource::<ParallaxLayers>();
    app.configure_sets(
        PostUpdate,
        ParallaxShift.after(TransformSystems::Propagate).before(VisibilitySystems::CheckVisibility),
    );
    app.add_systems(PostUpdate, shift.in_set(ParallaxShift));
}

/// The game's camera: where it is and how much of the world it sees, across and up - its active
/// camera of the lowest order the engine did not make, a 2D one first.
fn game_camera(world: &mut World) -> Option<(Vec2, Vec2)> {
    let mut cameras = world.query_filtered::<
        (Entity, &Camera, &GlobalTransform, Option<&Projection>, Has<Camera2d>),
        Without<EngineOwned>,
    >();
    let (entity, place, projection) = cameras
        .iter(world)
        .filter(|(_, camera, ..)| camera.is_active)
        .min_by_key(|(entity, camera, _, _, flat)| (!flat, camera.order, entity.index()))
        .map(|(entity, _, place, projection, _)| {
            (entity, place.translation(), projection.cloned())
        })?;
    let seen = crate::pixel_camera::shown_area(world, entity)
        .map(|[left, bottom, right, top]| Vec2::new(right - left, top - bottom))
        .or_else(|| match projection {
            Some(Projection::Orthographic(orthographic)) => Some(orthographic.area.size()),
            _ => None,
        })
        .filter(|size| size.is_finite() && size.cmpgt(Vec2::ZERO).all())
        .unwrap_or(Vec2::new(20.0, 12.0));
    Some((place.truncate(), seen))
}

/// It and everything under it, parents first: none of the engine's, which draw what they are under
/// and are made for each copy as for it.
fn tree(world: &World, root: Entity) -> Vec<Entity> {
    let mut found = vec![root];
    let mut at = 0;
    while at < found.len() {
        if let Some(children) = world.get::<Children>(found[at]) {
            found
                .extend(children.iter().filter(|child| world.get::<EngineOwned>(*child).is_none()));
        }
        at += 1;
    }
    found
}

/// Whether anything above `entity` is a layer of its own, which moves it already.
fn under_a_layer(world: &World, entity: Entity) -> bool {
    let mut at = entity;
    while let Some(parent) = world.get::<ChildOf>(at).map(ChildOf::parent) {
        if world.get::<Parallax2D>(parent).is_some() {
            return true;
        }
        at = parent;
    }
    false
}

/// Shifts each layer and places its copies; see the module's notes.
fn shift(world: &mut World) {
    let now = world.change_tick();
    let seen = world.resource::<ParallaxLayers>().seen;
    let mode = world.get_resource::<GamePlay>().map_or(GameMode::Playing, GamePlay::mode);
    let step = world.get_resource::<Time>().map_or(0.0, Time::delta_secs);
    let camera = game_camera(world);

    let layers: Vec<(Entity, Parallax2D)> = world
        .query_filtered::<(Entity, &Parallax2D), Without<EngineOwned>>()
        .iter(world)
        .map(|(entity, layer)| (entity, *layer))
        .collect::<Vec<_>>()
        .into_iter()
        .filter(|(entity, _)| !under_a_layer(world, *entity))
        .collect();

    // Those no longer layers: their copies gone.
    let gone: Vec<Entity> = world
        .resource::<ParallaxLayers>()
        .kept
        .keys()
        .copied()
        .filter(|kept| !layers.iter().any(|(entity, _)| entity == kept))
        .collect();
    for layer in gone {
        if let Some(kept) = world.resource_mut::<ParallaxLayers>().kept.remove(&layer) {
            despawn_copies(world, kept.copies.into_values());
        }
    }

    for (entity, layer) in layers {
        let mut kept =
            world.resource_mut::<ParallaxLayers>().kept.remove(&entity).unwrap_or_default();

        // How far it is drawn from where it is placed.
        let at = camera.map(|(at, _)| at);
        match mode {
            GameMode::Editing => {
                kept.anchor = None;
                kept.drifted = Vec2::ZERO;
            }
            GameMode::Playing | GameMode::Paused => {
                if kept.anchor.is_none() {
                    kept.anchor = at;
                }
                if mode == GameMode::Playing && layer.drift.is_finite() {
                    kept.drifted += layer.drift * step;
                }
            }
        }
        let moved = at.zip(kept.anchor).map_or(Vec2::ZERO, |(at, anchor)| at - anchor);
        let speed = if layer.speed.is_finite() { layer.speed } else { Vec2::ONE };
        kept.shift = moved * (Vec2::ONE - speed) + kept.drifted;

        // Where it is placed, from what is above it and what it says; then drawn shifted.
        let above = world
            .get::<ChildOf>(entity)
            .and_then(|parent| world.get::<GlobalTransform>(parent.parent()))
            .copied()
            .unwrap_or_default();
        let own = world.get::<Transform>(entity).copied().unwrap_or_default();
        let placed = above * GlobalTransform::from(own);
        let made_of = tree(world, entity);
        place(world, &made_of, &made_of, placed, kept.shift.extend(0.0));

        // Its copies, where it repeats.
        let repeat = Vec2::new(
            if layer.repeat.x.is_finite() && layer.repeat.x > 0.0 { layer.repeat.x } else { 0.0 },
            if layer.repeat.y.is_finite() && layer.repeat.y > 0.0 { layer.repeat.y } else { 0.0 },
        );
        let wanted = match camera {
            Some((at, view)) if repeat.cmpgt(Vec2::ZERO).any() => {
                steps(placed.translation().truncate() + kept.shift, repeat, at, view)
            }
            _ => Vec::new(),
        };
        if made_of != kept.made_of {
            despawn_copies(world, kept.copies.drain().map(|(_, copy)| copy));
            kept.made_of.clone_from(&made_of);
        } else if let Some(seen) = seen {
            for copy in kept.copies.values() {
                follow(world, &made_of, &copy.entities, seen, now);
            }
        }
        let unwanted: Vec<IVec2> =
            kept.copies.keys().copied().filter(|step| !wanted.contains(step)).collect();
        despawn_copies(world, unwanted.iter().filter_map(|step| kept.copies.remove(step)));
        for step in wanted {
            if !kept.copies.contains_key(&step) {
                let copy = make_copy(world, entity, &made_of);
                kept.copies.insert(step, copy);
            }
            let away = (step.as_vec2() * repeat + kept.shift).extend(0.0);
            place(world, &made_of, &kept.copies[&step].entities, placed, away);
        }

        world.resource_mut::<ParallaxLayers>().kept.insert(entity, kept);
    }

    world.resource_mut::<ParallaxLayers>().seen = Some(now);
}

/// The steps of `repeat` copies of a layer drawn at `at` are wanted at to fill a camera at `camera`
/// seeing `view`, and one more each side: none at the layer itself, at most [`MOST_COPIES`] each
/// way.
fn steps(at: Vec2, repeat: Vec2, camera: Vec2, view: Vec2) -> Vec<IVec2> {
    let range = |axis: usize| {
        if repeat[axis] <= 0.0 {
            return (0, 0);
        }
        let low = camera[axis] - view[axis] / 2.0 - repeat[axis];
        let high = camera[axis] + view[axis] / 2.0 + repeat[axis];
        let from = ((low - at[axis]) / repeat[axis]).floor() as i32;
        let to = ((high - at[axis]) / repeat[axis]).ceil() as i32;
        (from.clamp(-MOST_COPIES, MOST_COPIES), to.clamp(-MOST_COPIES, MOST_COPIES))
    };
    let ((x0, x1), (y0, y1)) = (range(0), range(1));
    let mut wanted = Vec::new();
    for y in y0..=y1 {
        for x in x0..=x1 {
            if (x, y) != (0, 0) {
                wanted.push(IVec2::new(x, y));
            }
        }
    }
    wanted
}

/// Puts `drawn`, whose entities stand at the places of those of `made_of`, where the layer
/// `made_of` is drawn moved by `away`: its first where `placed` is, moved; each under it where what
/// it says puts it under its parent.
fn place(
    world: &mut World,
    made_of: &[Entity],
    drawn: &[Entity],
    placed: GlobalTransform,
    away: Vec3,
) {
    let mut at: EntityHashMap<GlobalTransform> = EntityHashMap::default();
    let root = GlobalTransform::from_translation(away) * placed;
    for (index, (&source, &target)) in made_of.iter().zip(drawn).enumerate() {
        let global = if index == 0 {
            root
        } else {
            let parent = world.get::<ChildOf>(source).map(ChildOf::parent);
            let above = parent.and_then(|parent| at.get(&parent)).copied().unwrap_or(root);
            let own = world.get::<Transform>(source).copied().unwrap_or_default();
            above * GlobalTransform::from(own)
        };
        at.insert(source, global);
        if let Some(mut now) = world.get_mut::<GlobalTransform>(target)
            && *now != global
        {
            *now = global;
        }
    }
}

/// A copy of what is drawn of the layer on `layer` - `made_of`, parents first - which the engine
/// keeps: each entity's sprite, Tilemap, 2D mesh and how they are drawn, under its parent's copy.
fn make_copy(world: &mut World, layer: Entity, made_of: &[Entity]) -> Copied {
    let mut cloner = bevy_ecs::entity::EntityCloner::build_opt_in(world);
    cloner.allow::<(
        Transform,
        Visibility,
        Sprite,
        crate::tilemap::Tilemap,
        Mesh2d,
        MeshMaterial2d<ColorMaterial>,
        RenderLayers,
        crate::sprite::SortingOrder,
        crate::sprite::material::SpriteShading,
    )>();
    let mut cloner = cloner.finish();
    let mut made: EntityHashMap<Entity> = EntityHashMap::default();
    let mut entities = Vec::with_capacity(made_of.len());
    for &source in made_of {
        let copy = cloner.spawn_clone(world, source);
        world.entity_mut(copy).insert((
            EngineOwned,
            ParallaxCopy { layer, of: source },
            GlobalTransform::default(),
        ));
        if let Some(parent) = world.get::<ChildOf>(source).map(ChildOf::parent)
            && let Some(&above) = made.get(&parent)
        {
            world.entity_mut(copy).insert(ChildOf(above));
        }
        made.insert(source, copy);
        entities.push(copy);
    }
    Copied { entities }
}

/// Gives each of a copy's entities what its original changed since `seen` of what a copy carries.
fn follow(world: &mut World, made_of: &[Entity], copy: &[Entity], seen: Tick, now: Tick) {
    fn changed<T: Component + Clone>(
        world: &World,
        source: Entity,
        seen: Tick,
        now: Tick,
    ) -> Option<T> {
        let found = world.get_entity(source).ok()?.get_ref::<T>()?;
        found.last_changed().is_newer_than(seen, now).then(|| T::clone(&found))
    }
    for (&source, &target) in made_of.iter().zip(copy) {
        if world.get_entity(target).is_err() {
            continue;
        }
        if let Some(sprite) = changed::<Sprite>(world, source, seen, now) {
            world.entity_mut(target).insert(sprite);
        }
        if let Some(tilemap) = changed::<crate::tilemap::Tilemap>(world, source, seen, now) {
            world.entity_mut(target).insert(tilemap);
        }
        if let Some(visibility) = changed::<Visibility>(world, source, seen, now) {
            world.entity_mut(target).insert(visibility);
        }
        if let Some(order) = changed::<crate::sprite::SortingOrder>(world, source, seen, now) {
            world.entity_mut(target).insert(order);
        }
        if let Some(shading) =
            changed::<crate::sprite::material::SpriteShading>(world, source, seen, now)
        {
            world.entity_mut(target).insert(shading);
        }
        if let Some(layers) = changed::<RenderLayers>(world, source, seen, now) {
            world.entity_mut(target).insert(layers);
        }
    }
}

/// Takes `copies` out of the world.
fn despawn_copies(world: &mut World, copies: impl IntoIterator<Item = Copied>) {
    for copy in copies {
        for entity in copy.entities.into_iter().rev() {
            if let Ok(found) = world.get_entity_mut(entity) {
                found.despawn();
            }
        }
    }
}
