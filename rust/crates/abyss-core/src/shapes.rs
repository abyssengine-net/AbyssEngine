//! Blend shapes: the shapes a model's mesh can be drawn as besides its own — glTF's morph targets,
//! Blender's shape keys — and how much of each it is drawn with, its weight, 0 none and 1 whole.
//!
//! # A list, and Bevy's weights after it
//!
//! A node of a model whose mesh has shapes carries the engine's list [`LIST`], an item a weight,
//! declared from C# (`BlendShapeWeight` in `Abyss.Core`) so that the Inspector shows it, a scene
//! saves it and an instance of a prefab overrides one weight of it as it does an item of any list.
//! Bevy draws a mesh by weights of its own instead: `MorphWeights` on the node, and on each entity
//! drawing its mesh a `MeshMorphWeights` naming the node (bevy_mesh 0.20.1, `src/morph.rs:81-130`),
//! as its glTF loader gives them (bevy_gltf 0.20.1, `src/loader/mod.rs:1702` and `:1896`). So:
//!
//! - [`link`] gives a node carrying the list Bevy's weights, and every entity drawing its mesh — the
//!   node itself, and each child drawing a part of it — the reference to them;
//! - [`push`], before Bevy's animation, copies a list changed since it last ran — by a script, the
//!   Inspector, an undo — into the weights;
//! - and [`pull`], after it, copies the weights a clip played back into the list, unmarked, so that
//!   what a script and the Inspector read is what is drawn.
//!
//! A clip so wins over a script for the shapes it plays, as it does for the transforms it moves.
//!
//! # A clip of one's own
//!
//! A curve of a clip file or of a model's clip whose field is `BlendShapes.Smile` sets the weight
//! of the shape called `Smile` on the mesh of the node its path names, as the clip plays
//! ([`write_curve`]): into the list, as a script would, after Bevy's animation, so that [`push`],
//! after the curves, draws it the same frame. The Animation window shows a clip's weights at its
//! playhead ([`pose`]) in Bevy's weights alone, the lists left as a scene saves them, until it
//! lets go ([`end_pose`]).
//!
//! # A shape of in-betweens
//!
//! A shape of an FBX file can be reached through shapes between, its in-betweens: frames at
//! weights of their own, -1 among them, the mesh itself at 0. Its weight goes straight from each
//! frame to the next, and on past the last, as ufbx works it out (ufbx 0.11.5,
//! `ufbx/ufbx.c:23302-23345`). Bevy adds its targets, each by its weight, and nothing more, so
//! such a shape is drawn by a target for each step from one frame to the next — out from 0 on
//! each side — each the change between the two; and the list still holds one weight for it,
//! which [`Targets::spread`] makes the targets' and [`Targets::gather`] makes again of them. Each
//! such target is named by its shape, [`FRAME`] and the weight of the frame it reaches:
//! `Smile\u{1f}-1`. A shape of one frame at 1, any other, is named by its name alone.
//!
//! # Found by name
//!
//! A shape is named by its mesh, and the list holds only weights: [`find`] looks a name up in the
//! names the mesh of a node carrying the list has, at the place a key says first
//! (`Addresses.Face.BlendShapes.Smile`), so that a key used every frame looks nothing up, and by
//! the name where the place holds another; and does so at and under the entity it is given, so a
//! model's root sets the shape on every mesh of it that has one of that name.

use bevy_asset::Assets;
use bevy_ecs::change_detection::DetectChangesMut;
use bevy_ecs::component::{Component, ComponentId};
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::{ChildOf, Children};
use bevy_ecs::query::{Changed, Or, QueryBuilder, QueryState, With};
use bevy_ecs::system::Local;
use bevy_ecs::world::World;
use bevy_mesh::morph::{MAX_MORPH_WEIGHTS, MeshMorphWeights, MorphWeights};
use bevy_mesh::{Mesh, Mesh3d};

use crate::error::{AbyssError, AbyssResult};

/// The name of the engine's list of a node's blend shapes' weights, and what a curve's field setting
/// one starts with: `BlendShapes.Smile`.
pub const LIST: &str = "BlendShapes";

/// The shape a curve's field names: `Smile` of `BlendShapes.Smile`; none for a field of anything
/// else. A shape's name may hold dots of its own.
pub fn shape_of(field: &str) -> Option<&str> {
    field.strip_prefix(LIST)?.strip_prefix('.').filter(|name| !name.is_empty())
}

/// How big one of its items is: one `f32`, the weight.
pub const ITEM: u32 = 4;

/// What follows a shape's name in the name of each of Bevy's targets drawing a shape of
/// in-betweens, before the weight of the frame it reaches: `Smile\u{1f}-1`. See the module's notes.
pub const FRAME: char = '\u{1f}';

/// One of Bevy's targets drawing a shape of in-betweens: the change from the frame at `from` to
/// the frame at `to`, drawn whole once the shape's weight is at `to` and not at all short of
/// `from`. The last on its side goes on past `to`, and the first on a side with none on the other
/// goes on back past 0, as the file's frames do.
#[derive(Clone, Copy, Debug, PartialEq)]
pub(crate) struct Segment {
    pub from: f32,
    pub to: f32,
    /// Whether it goes on back past `from`.
    pub before: bool,
    /// Whether it goes on past `to`.
    pub after: bool,
}

impl Segment {
    /// The target's weight where its shape's is `weight`.
    pub(crate) fn weight(self, weight: f32) -> f32 {
        let along = (weight - self.from) / (self.to - self.from);
        let low = if self.before { f32::NEG_INFINITY } else { 0.0 };
        let high = if self.after { f32::INFINITY } else { 1.0 };
        along.clamp(low, high)
    }
}

/// The weights of a shape's frames in the order Bevy's targets draw them: those above 0 nearest it
/// first, then those below nearest it first; none at 0, the mesh itself, and one of each weight.
pub(crate) fn ordered(frames: impl IntoIterator<Item = f32>) -> Vec<f32> {
    let frames: Vec<f32> = frames.into_iter().filter(|weight| weight.is_finite()).collect();
    let mut above: Vec<f32> = frames.iter().copied().filter(|&weight| weight > 0.0).collect();
    let mut below: Vec<f32> = frames.iter().copied().filter(|&weight| weight < 0.0).collect();
    above.sort_by(f32::total_cmp);
    above.dedup();
    below.sort_by(|a, b| b.total_cmp(a));
    below.dedup();
    above.extend(below);
    above
}

/// The targets drawing a shape whose frames are at `frames`, in the order [`ordered`] puts them.
pub(crate) fn segments(frames: &[f32]) -> Vec<Segment> {
    let above = frames.iter().take_while(|&&weight| weight > 0.0).count();
    let below = frames.len() - above;
    let mut made = Vec::with_capacity(frames.len());
    for (at, &to) in frames.iter().enumerate() {
        let (first, last, alone) = if at < above {
            (at == 0, at + 1 == above, below == 0)
        } else {
            (at == above, at + 1 == frames.len(), above == 0)
        };
        let from = if first { 0.0 } else { frames[at - 1] };
        made.push(Segment { from, to, before: first && alone, after: last });
    }
    made
}

/// A mesh's shapes, read from the names of Bevy's targets: a target each, or, where its name holds
/// [`FRAME`], the targets after one another drawing a shape of in-betweens. See the module's notes.
#[derive(Clone, Copy, Debug)]
pub struct Targets<'a>(pub &'a [String]);

impl<'a> Targets<'a> {
    /// A target's shape and the weight of the frame it reaches, where it draws a shape of
    /// in-betweens.
    fn framed(name: &str) -> Option<(&str, f32)> {
        let (shape, frame) = name.rsplit_once(FRAME)?;
        Some((shape, frame.parse().ok()?))
    }

    /// Each shape, in the list's order: its name and the targets drawing it.
    pub fn shapes(self) -> impl Iterator<Item = (&'a str, std::ops::Range<usize>)> {
        let names = self.0;
        let mut at = 0;
        std::iter::from_fn(move || {
            let first = names.get(at)?;
            let start = at;
            at += 1;
            let Some((shape, _)) = Self::framed(first) else {
                return Some((first.as_str(), start..at));
            };
            while names
                .get(at)
                .and_then(|name| Self::framed(name))
                .is_some_and(|(next, _)| next == shape)
            {
                at += 1;
            }
            Some((shape, start..at))
        })
    }

    /// How many shapes: as many as the list holds weights for.
    pub fn len(self) -> usize {
        self.shapes().count()
    }

    /// Whether the mesh has none.
    pub fn is_empty(self) -> bool {
        self.0.is_empty()
    }

    /// How many of Bevy's targets draw them.
    pub fn targets(self) -> usize {
        self.0.len()
    }

    /// The shapes' names, in the list's order.
    pub fn names(self) -> impl Iterator<Item = &'a str> {
        self.shapes().map(|(name, _)| name)
    }

    /// The segments of the targets `drawing`, one shape's.
    fn segments_of(self, drawing: std::ops::Range<usize>) -> Vec<Segment> {
        let frames: Vec<f32> = self.0[drawing]
            .iter()
            .map(|name| Self::framed(name).map_or(1.0, |(_, frame)| frame))
            .collect();
        segments(&frames)
    }

    /// The weights of Bevy's targets drawing the shapes at `weights`, one for each shape, 0 for
    /// one past them.
    pub fn spread(self, weights: &[f32]) -> Vec<f32> {
        let mut drawn = vec![0.0; self.0.len()];
        for (place, (_, drawing)) in self.shapes().enumerate() {
            self.spread_one(drawing, weights.get(place).copied().unwrap_or(0.0), &mut drawn);
        }
        drawn
    }

    /// Writes into `drawn`, Bevy's weights, those of the targets `drawing` a shape at `weight`.
    fn spread_one(self, drawing: std::ops::Range<usize>, weight: f32, drawn: &mut [f32]) {
        for (at, segment) in drawing.clone().zip(self.segments_of(drawing)) {
            if let Some(target) = drawn.get_mut(at) {
                *target = segment.weight(weight);
            }
        }
    }

    /// Writes into `drawn`, Bevy's weights, those of the targets drawing the shape at `place` at
    /// `weight`; false where there is no shape there.
    pub fn spread_into(self, place: usize, weight: f32, drawn: &mut [f32]) -> bool {
        let Some((_, drawing)) = self.shapes().nth(place) else {
            return false;
        };
        self.spread_one(drawing, weight, drawn);
        true
    }

    /// The shapes' weights Bevy's weights `drawn` draw: what [`Self::spread`] makes them of.
    pub fn gather(self, drawn: &[f32]) -> Vec<f32> {
        self.shapes()
            .map(|(_, drawing)| {
                drawing
                    .clone()
                    .zip(self.segments_of(drawing))
                    .map(|(at, segment)| {
                        drawn.get(at).copied().unwrap_or(0.0) * (segment.to - segment.from)
                    })
                    .sum()
            })
            .collect()
    }

    /// [`Self::gather`], but each shape's weight in `held`, the list's, where `drawn` is still what
    /// that weight spreads to: so a list a clip did not play is kept to the bit, where a weight made
    /// again of its targets could come back a step of a `f32` off it, and an instance an override of
    /// its prefab.
    pub fn gather_onto(self, drawn: &[f32], held: &[f32]) -> Vec<f32> {
        let gathered = self.gather(drawn);
        let mut spread = vec![0.0; self.0.len()];
        self.shapes()
            .zip(gathered)
            .enumerate()
            .map(|(place, ((_, drawing), weight))| {
                let Some(&kept) = held.get(place) else {
                    return weight;
                };
                self.spread_one(drawing.clone(), kept, &mut spread);
                let same = drawing.clone().all(|at| drawn.get(at) == spread.get(at));
                if same { kept } else { weight }
            })
            .collect()
    }

    /// The weights each shape's frames reach from and to, 0 among them: 0 to 1 for a shape of its
    /// own, -1 to 1 for one with a frame at each.
    pub fn ranges(self) -> Vec<(f32, f32)> {
        self.shapes()
            .map(|(_, drawing)| {
                self.segments_of(drawing).iter().fold((0.0f32, 0.0f32), |(low, high), segment| {
                    (low.min(segment.to), high.max(segment.to))
                })
            })
            .collect()
    }
}

/// The mark on a node carrying the list that [`link`] has given it Bevy's weights. Taken off with
/// them, Play's snapshot and a scene leave it out, and a node without it is linked again.
#[derive(Component, Debug, Default)]
pub struct ShapesLinked;

/// The list's id in `world`, once C# has registered it.
pub(crate) fn list(world: &World) -> Option<ComponentId> {
    world.get_resource::<crate::list::Lists>()?.blend_shapes
}

/// Installs the systems that keep Bevy's weights to the lists, either side of Bevy's animation.
pub fn install(app: &mut bevy_app::App) {
    use bevy_app::AnimationSystems;
    use bevy_app::PostUpdate;
    use bevy_ecs::schedule::IntoScheduleConfigs;

    app.add_systems(
        PostUpdate,
        link.after(crate::animation::AnimatorsPrepared).before(AnimationSystems),
    );
    app.add_systems(
        PostUpdate,
        pull.after(AnimationSystems).before(crate::animation::AnimatorsSettled),
    );
    // Last of what settles the animators, after a clip's curves and frames have written theirs and
    // its root motion has moved its entity.
    app.add_systems(
        PostUpdate,
        push.in_set(crate::animation::AnimatorsSettled)
            .after(crate::animation::frames::apply_frames)
            .after(crate::animation::root::move_by_root),
    );
}

/// The weights an entity's list holds, as many as it has.
fn weights_of(world: &World, entity: Entity, list: ComponentId) -> Vec<f32> {
    crate::list::header(world, entity, list)
        .map(|header| {
            header
                .items()
                .chunks_exact(header.item_size.max(1) as usize)
                .map(|item| f32::from_ne_bytes([item[0], item[1], item[2], item[3]]))
                .collect()
        })
        .unwrap_or_default()
}

/// The shapes the mesh an entity draws has, where it draws one that is there.
fn names_drawn(world: &World, entity: Entity) -> Option<Targets<'_>> {
    let mesh = world.get::<Mesh3d>(entity)?;
    let names =
        world.get_resource::<Assets<Mesh>>()?.get(&mesh.0)?.try_morph_target_names().ok()??;
    Some(Targets(names))
}

/// The entities drawing the mesh of a node carrying the list: itself, where it draws one, and each
/// child drawing one that carries no list of its own — a part of the node's mesh.
fn drawing(world: &World, node: Entity, list: ComponentId) -> Vec<Entity> {
    let mut found = Vec::new();
    if world.get::<Mesh3d>(node).is_some() {
        found.push(node);
    }
    if let Some(children) = world.get::<Children>(node) {
        for &child in children {
            let own = world.get_entity(child).is_ok_and(|held| held.contains_id(list));
            if !own && world.get::<Mesh3d>(child).is_some() {
                found.push(child);
            }
        }
    }
    found
}

/// A node's shapes: those of the first mesh drawn with its weights that has some.
pub fn names_of(world: &World, node: Entity) -> Option<Targets<'_>> {
    let list = list(world)?;
    drawing(world, node, list).into_iter().find_map(|entity| names_drawn(world, entity))
}

/// The weights Bevy draws with for `wanted`, the list's: one for each of the targets of the node's
/// mesh, where it is there ([`Targets::spread`]), and otherwise as many as the list holds, never
/// more than Bevy draws.
fn fitted(world: &World, node: Entity, wanted: Vec<f32>) -> Vec<f32> {
    let mut drawn = match names_of(world, node) {
        Some(targets) => targets.spread(&wanted),
        None => wanted,
    };
    drawn.truncate(MAX_MORPH_WEIGHTS);
    drawn
}

/// Gives each node carrying the list and not yet linked Bevy's weights, from the list, and the
/// entities drawing its mesh the reference to them; and an entity drawing a mesh that came, or
/// moved, under such a node since, or onto one, the reference — looked for only while some entity
/// carries the list, so a world of many meshes and no shapes is not walked each frame. See the
/// module's notes.
#[allow(clippy::type_complexity)]
pub(crate) fn link(
    world: &mut World,
    mut nodes: Local<Option<(QueryState<Entity>, QueryState<Entity>)>>,
    mut meshes: Local<
        Option<
            QueryState<
                (Entity, Option<&'static ChildOf>),
                (With<Mesh3d>, Or<(Changed<Mesh3d>, Changed<ChildOf>)>),
            >,
        >,
    >,
) {
    let Some(list) = list(world) else {
        return;
    };
    let (carriers, nodes) = nodes.get_or_insert_with(|| {
        (
            QueryBuilder::<Entity>::new(world).with_id(list).build(),
            QueryBuilder::<Entity>::new(world).with_id(list).without::<ShapesLinked>().build(),
        )
    });
    if carriers.iter(world).next().is_none() {
        return;
    }
    let found: Vec<Entity> = nodes.iter(world).collect();
    for node in found {
        let first = drawing(world, node, list)
            .into_iter()
            .find_map(|entity| world.get::<Mesh3d>(entity).map(|mesh| mesh.0.clone()));
        let weights = fitted(world, node, weights_of(world, node, list));
        let weights = MorphWeights::new(weights, first).unwrap_or_default();
        world.entity_mut(node).insert((weights, ShapesLinked));
        for entity in drawing(world, node, list) {
            world.entity_mut(entity).insert(MeshMorphWeights::Reference(node));
        }
    }

    let meshes = meshes.get_or_insert_with(|| QueryState::new(world));
    let moved: Vec<(Entity, Option<Entity>)> =
        meshes.iter(world).map(|(entity, parent)| (entity, parent.map(ChildOf::parent))).collect();
    for (entity, parent) in moved {
        let carries = |at: Entity| world.get_entity(at).is_ok_and(|held| held.contains_id(list));
        let node = if carries(entity) { Some(entity) } else { parent.filter(|&at| carries(at)) };
        let referenced = world.get::<MeshMorphWeights>(entity);
        match (node, referenced) {
            (Some(node), Some(MeshMorphWeights::Reference(to))) if *to == node => {}
            (Some(node), _) => {
                world.entity_mut(entity).insert(MeshMorphWeights::Reference(node));
            }
            // A reference to weights no longer above it, which its glTF loader gave it none of.
            (None, Some(MeshMorphWeights::Reference(_))) => {
                world.entity_mut(entity).remove::<MeshMorphWeights>();
            }
            (None, _) => {}
        }
    }
}

/// Copies each linked node's list into Bevy's weights where the list changed since they did — by a
/// script, the Inspector, an undo or a clip's curve, none of which a clip Bevy played this frame
/// wrote over — or the weights are not as many as its mesh's shapes, a mesh that was not there to
/// count when the node was linked. A node whose list has gone loses the weights and the mark.
#[allow(clippy::type_complexity)]
pub(crate) fn push(
    world: &mut World,
    mut linked: Local<Option<QueryState<(Entity, &'static MorphWeights), With<ShapesLinked>>>>,
) {
    let Some(list) = list(world) else {
        return;
    };
    let now = world.read_change_tick();
    let linked = linked.get_or_insert_with(|| QueryState::new(world));
    let nodes: Vec<(Entity, usize)> =
        linked.iter(world).map(|(node, weights)| (node, weights.weights().len())).collect();

    for (node, held) in nodes {
        let Some(ticks) = world.entity(node).get_change_ticks_by_id(list) else {
            for entity in drawing(world, node, list) {
                world.entity_mut(entity).remove::<MeshMorphWeights>();
            }
            world.entity_mut(node).remove::<(MorphWeights, ShapesLinked)>();
            continue;
        };
        let drawn_at =
            world.entity(node).get_change_ticks::<MorphWeights>().map(|drawn| drawn.changed);
        let newer = drawn_at.is_none_or(|drawn| ticks.changed.is_newer_than(drawn, now));
        let counted = names_of(world, node).map(Targets::targets);
        if !newer && counted.is_none_or(|count| count == held) {
            continue;
        }

        let weights = fitted(world, node, weights_of(world, node, list));
        let Some(mut drawn) = world.get_mut::<MorphWeights>(node) else {
            continue;
        };
        if drawn.weights().len() == weights.len() {
            if drawn.weights() != weights.as_slice() {
                drawn.weights_mut().copy_from_slice(&weights);
            }
        } else {
            let first = drawn.first_mesh().cloned();
            *drawn = MorphWeights::new(weights, first).unwrap_or_default();
        }
    }
}

/// Copies Bevy's weights, where they changed since this last ran — a clip played them — back into
/// each linked node's list, as many as it holds, without marking it changed: what [`push`] copies
/// is what a script or the Inspector wrote, and these are the clip's. Not a node the Animation
/// window shows a clip's weights on ([`pose`]), whose list is what a scene saves.
#[allow(clippy::type_complexity)]
pub(crate) fn pull(
    world: &mut World,
    mut linked: Local<
        Option<
            QueryState<
                (Entity, &'static MorphWeights),
                (With<ShapesLinked>, Changed<MorphWeights>),
            >,
        >,
    >,
) {
    let Some(list) = list(world) else {
        return;
    };
    let linked = linked.get_or_insert_with(|| QueryState::new(world));
    let posed = world.get_resource::<ShapePoses>();
    let shown = |node: &Entity| {
        posed.is_some_and(|posed| posed.0.values().any(|nodes| nodes.contains(node)))
    };
    let changed: Vec<(Entity, Vec<f32>)> = linked
        .iter(world)
        .filter(|(node, _)| !shown(node))
        .map(|(node, weights)| {
            let drawn = weights.weights();
            let shapes = names_of(world, node);
            let held = weights_of(world, node, list);
            let made =
                shapes.map_or_else(|| drawn.to_vec(), |shapes| shapes.gather_onto(drawn, &held));
            (node, made)
        })
        .collect();

    for (node, weights) in changed {
        let Ok(mut held) = world.get_entity_mut(node) else {
            continue;
        };
        let Ok(mut value) = held.get_mut_by_id(list) else {
            continue;
        };
        // SAFETY: a list component's value is a header. Unmarked, as the notes above say.
        let header = unsafe {
            value.bypass_change_detection().reborrow().deref_mut::<crate::list::ListHeader>()
        };
        let size = header.item_size.max(1) as usize;
        for (item, weight) in header.items_mut().chunks_exact_mut(size).zip(weights) {
            item[..4].copy_from_slice(&weight.to_ne_bytes());
        }
    }
}

/// What a clip's curve writing `field` writes on `target`, where it is a blend shape's weight
/// ([`shape_of`]): the weight of the shape of that name on each mesh at or under it, as [`set`]
/// sets one. False for a field of anything else, which is the curves' to write.
pub(crate) fn write_curve(world: &mut World, target: Entity, field: &str, value: f32) -> bool {
    let Some(name) = shape_of(field) else {
        return false;
    };
    let _ = set(world, target, name, None, value);
    true
}

/// The nodes the Animation window shows a clip's weights on, by the animator it follows; see
/// [`pose`].
#[derive(bevy_ecs::resource::Resource, Debug, Default)]
pub(crate) struct ShapePoses(bevy_platform::collections::HashMap<Entity, Vec<Entity>>);

/// Shows the weights the clip's curves give the shapes of the meshes under `animator` `time`
/// seconds in, in Bevy's weights alone: what the Animation window's playhead shows. The lists are
/// left as they are, so nothing a scene saves changes, and [`push`] leaves weights newer than a
/// list as they are until the list changes. Returns whether the clip sets any.
pub fn pose(
    world: &mut World,
    animator: Entity,
    clip: bevy_asset::AssetId<bevy_animation::AnimationClip>,
    time: f32,
) -> AbyssResult<bool> {
    if world.get_entity(animator).is_err() {
        return Err(AbyssError::EntityNotFound(animator.to_bits()));
    }
    let curves = world
        .get_resource::<crate::animation::ClipCurves>()
        .and_then(|curves| curves.0.get(&clip).cloned())
        .unwrap_or_default();

    let mut posed = Vec::new();
    for curve in curves.iter() {
        let Some(name) = shape_of(&curve.field) else {
            continue;
        };
        let Some(target) = crate::animation::under(world, animator, &curve.path) else {
            continue;
        };
        let value = curve.sample(time);
        for (node, place) in find(world, target, name, None)? {
            let Some(names) = names_of(world, node).map(|shapes| shapes.0.to_vec()) else {
                continue;
            };
            if let Some(mut drawn) = world.get_mut::<MorphWeights>(node)
                && Targets(&names).spread_into(place, value, drawn.weights_mut())
            {
                posed.push(node);
            }
        }
    }

    let shown = !posed.is_empty();
    let mut poses = world.get_resource_or_init::<ShapePoses>();
    let held = poses.0.entry(animator).or_default();
    for node in posed {
        if !held.contains(&node) {
            held.push(node);
        }
    }
    Ok(shown)
}

/// Lets go of what [`pose`] showed under `animator`: each node's weights its list's again.
pub fn end_pose(world: &mut World, animator: Entity) {
    let Some(nodes) =
        world.get_resource_mut::<ShapePoses>().and_then(|mut poses| poses.0.remove(&animator))
    else {
        return;
    };
    let Some(list) = list(world) else {
        return;
    };
    for node in nodes {
        if world.get_entity(node).is_err() {
            continue;
        }
        let weights = fitted(world, node, weights_of(world, node, list));
        if let Some(mut drawn) = world.get_mut::<MorphWeights>(node) {
            if drawn.weights().len() == weights.len() {
                drawn.weights_mut().copy_from_slice(&weights);
            } else {
                let first = drawn.first_mesh().cloned();
                *drawn = MorphWeights::new(weights, first).unwrap_or_default();
            }
        }
    }
}

/// Where a shape is: each node at or under `entity` carrying the list whose mesh has a shape
/// `name`, with its place there — `hint` where the mesh's shape there is called `name`, and
/// otherwise wherever it is. None where no mesh there has one.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is not there.
pub fn find(
    world: &World,
    entity: Entity,
    name: &str,
    hint: Option<usize>,
) -> AbyssResult<Vec<(Entity, usize)>> {
    if world.get_entity(entity).is_err() {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    }
    let Some(list) = list(world) else {
        return Ok(Vec::new());
    };

    let mut found = Vec::new();
    let mut open = vec![entity];
    while let Some(at) = open.pop() {
        if world.get_entity(at).is_ok_and(|held| held.contains_id(list))
            && let Some(shapes) = names_of(world, at)
        {
            let place = hint
                .filter(|&place| shapes.names().nth(place) == Some(name))
                .or_else(|| shapes.names().position(|there| there == name));
            if let Some(place) = place {
                found.push((at, place));
            }
        }
        if let Some(children) = world.get::<Children>(at) {
            open.extend(children.iter().rev());
        }
    }
    Ok(found)
}

/// Sets a shape's weight on each node at or under `entity` whose mesh has it, as [`find`] finds
/// them, marking each list changed; a list shorter than its mesh's shapes grows to hold it. Returns
/// how many it set.
///
/// # Errors
///
/// As [`find`].
pub fn set(
    world: &mut World,
    entity: Entity,
    name: &str,
    hint: Option<usize>,
    weight: f32,
) -> AbyssResult<u32> {
    let found = find(world, entity, name, hint)?;
    let Some(list) = list(world) else {
        return Ok(0);
    };
    let start = crate::list::item_of(world, list)
        .map(|item| item.start.clone())
        .unwrap_or_else(|| vec![0; ITEM as usize].into());
    for &(node, place) in &found {
        let header = crate::list::header_mut(world, node, list)?;
        if header.count() as usize <= place {
            header.resize(place as u32 + 1, &start)?;
        }
        let size = header.item_size.max(1) as usize;
        header.items_mut()[place * size..place * size + 4].copy_from_slice(&weight.to_ne_bytes());
    }
    Ok(found.len() as u32)
}

/// A shape's weight on the first node at or under `entity` whose mesh has it, as [`find`] finds
/// them; 0 where its list does not hold one there yet. None where no mesh there has it.
///
/// # Errors
///
/// As [`find`].
pub fn get(
    world: &World,
    entity: Entity,
    name: &str,
    hint: Option<usize>,
) -> AbyssResult<Option<f32>> {
    let Some(&(node, place)) = find(world, entity, name, hint)?.first() else {
        return Ok(None);
    };
    let Some(list) = list(world) else {
        return Ok(None);
    };
    Ok(Some(weights_of(world, node, list).get(place).copied().unwrap_or(0.0)))
}

#[cfg(test)]
mod tests;

impl crate::world::AbyssWorld {
    /// [`set`], for an entity by its bits and a place a key gives, -1 for none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`], and as [`set`].
    pub fn set_blend_shape(
        &mut self,
        entity: u64,
        name: &str,
        hint: i32,
        weight: f32,
    ) -> AbyssResult<u32> {
        let entity = entity_of(entity)?;
        set(self.try_bevy_world_mut()?, entity, name, usize::try_from(hint).ok(), weight)
    }

    /// [`get`], for an entity by its bits and a place a key gives, -1 for none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`], and as [`get`].
    pub fn blend_shape(&self, entity: u64, name: &str, hint: i32) -> AbyssResult<Option<f32>> {
        let entity = entity_of(entity)?;
        get(self.try_bevy_world()?, entity, name, usize::try_from(hint).ok())
    }

    /// The names of the shapes of the mesh drawn with a node's weights, in their order; none for an
    /// entity carrying no list, or whose mesh is not there yet.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`], or [`AbyssError::EntityNotFound`].
    pub fn blend_shape_names(&self, entity: u64) -> AbyssResult<Vec<String>> {
        let found = entity_of(entity)?;
        let world = self.try_bevy_world()?;
        if world.get_entity(found).is_err() {
            return Err(AbyssError::EntityNotFound(entity));
        }
        Ok(names_of(world, found)
            .map(|shapes| shapes.names().map(str::to_owned).collect())
            .unwrap_or_default())
    }

    /// The weights each shape of the mesh drawn with a node's weights reaches from and to, in
    /// their order ([`Targets::ranges`]); none as [`Self::blend_shape_names`] gives none.
    ///
    /// # Errors
    ///
    /// As [`Self::blend_shape_names`].
    pub fn blend_shape_ranges(&self, entity: u64) -> AbyssResult<Vec<(f32, f32)>> {
        let found = entity_of(entity)?;
        let world = self.try_bevy_world()?;
        if world.get_entity(found).is_err() {
            return Err(AbyssError::EntityNotFound(entity));
        }
        Ok(names_of(world, found).map(Targets::ranges).unwrap_or_default())
    }
}

fn entity_of(entity: u64) -> AbyssResult<Entity> {
    Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))
}
