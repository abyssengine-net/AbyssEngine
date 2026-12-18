//! A clip file's transforms keyed whole, played as a model's channels are.
//!
//! # Which are tracks
//!
//! An object's position keyed on all three of its axes - `Transform.translation.x`, `.y` and
//! `.z` - its scale keyed so, and its rotation keyed as orientations ([`super::rotation`]) are each
//! a track: one of Bevy's curves under the target id of the object's path
//! ([`crate::model::animation::target_id`]), animating the field a model's channel animates,
//! `Transform::translation`, `::rotation` or `::scale`. So Bevy blends a track with a model's
//! channels - a copy of a model's clip fades into the clip it was copied from - a layer's mask and
//! its adding take a track as they take a bone's channel, a clip fits a skeleton named otherwise by
//! its tracks ([`super::fit_clips`]), and a track costs what a channel costs. An axis keyed alone,
//! a rotation keyed as angles and any other field are values ([`super::values`]), written after
//! Bevy's animation; and the angles of an object whose rotation is a track are not played, as a
//! clip keying both turns by its orientations.
//!
//! # Its value is its keys'
//!
//! A track's value at a time is its curves' or its orientations' ([`ClipCurve::sample`],
//! [`ClipOrientation::sample`]) whatever each key's ease and slopes: what the Animation window draws
//! and the scene's pose shows ([`super::scene_pose`]).
//!
//! # A value over a track
//!
//! Where one clip moves a part as a track and another writes an axis of it, or its rotation as
//! angles, as a value, as the two fade, the value is written as the blend of both, the track's
//! value weighed in as the value's would be ([`super::curve_writes`]); a layer's mask and adding
//! are not taken there, as they are not for values.
//!
//! # Put back when no clip moves it
//!
//! As a value a clip writes goes back once no clip writes it, so does a part of a transform a clip
//! moves, by a track or as a value, where Bevy would leave it as the clip did. [`hold`], before
//! Bevy's animation, keeps what is under each part the playing clips move: what was there as the
//! first of them began, and again whatever something else wrote there since the last frame. Under a
//! part only values move, what Bevy's clips - a model's channels - write there is what is under it
//! too ([`note`]), so a clip keying one axis of a bone keys it over the bone's animation, as a
//! value is written over what is under it ([`beneath`]). [`settle`], after the values are
//! written, notes what is there, and puts back what is under a part no playing clip moves any more,
//! unless something else wrote it after the clip did. A part is found by its path once, as the
//! clips an animator plays that move transforms change, so a frame costs a look at each part held.

use std::collections::HashSet;
use std::sync::Arc;

use bevy_animation::animation_curves::AnimatableCurve;
use bevy_animation::graph::{AnimationGraph, AnimationGraphHandle, AnimationNodeType};
use bevy_animation::{AnimationClip, AnimationPlayer, VariableCurve, animated_field};
use bevy_asset::{AssetId, Assets};
use bevy_curve::{Curve, Interval};
use bevy_ecs::entity::Entity;
use bevy_ecs::resource::Resource;
use bevy_ecs::world::World;
use bevy_math::{Quat, Vec3};
use bevy_platform::collections::HashMap;
use bevy_reflect::Reflect;
use bevy_transform::components::Transform;

use super::rotation::{self, ClipOrientation};
use super::{Played, under};
use crate::model::animation::{Clip, ClipCurve};

/// Which part of a transform a track moves.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub enum Part {
    /// Where it is.
    Translation,
    /// How it is turned.
    Rotation,
    /// How it is scaled.
    Scale,
}

impl Part {
    /// The fields of the three curves that key it whole, X, Y and Z; none for a rotation, which
    /// orientations key whole.
    #[must_use]
    pub fn fields(self) -> Option<[&'static str; 3]> {
        match self {
            Self::Translation => Some([
                "Transform.translation.x",
                "Transform.translation.y",
                "Transform.translation.z",
            ]),
            Self::Scale => Some(["Transform.scale.x", "Transform.scale.y", "Transform.scale.z"]),
            Self::Rotation => None,
        }
    }

    /// The part of a transform a curve's field writes an axis of - `Transform.translation.y`,
    /// `Transform.scale.x`, `Transform.rotation.z` in degrees - and none for any other field.
    #[must_use]
    pub fn of_field(field: &str) -> Option<Self> {
        if rotation::angle_axis(field).is_some() {
            return Some(Self::Rotation);
        }
        [Self::Translation, Self::Scale]
            .into_iter()
            .find(|part| part.fields().is_some_and(|fields| fields.contains(&field)))
    }
}

/// What a track keys: a position's or a scale's curves, X, Y and Z, or a rotation's orientations.
#[derive(Debug, Clone, PartialEq)]
pub enum TrackKeys {
    /// Where it is, a curve for each axis.
    Translation(Arc<[ClipCurve; 3]>),
    /// How it is turned.
    Rotation(Arc<ClipOrientation>),
    /// How it is scaled, a curve for each axis.
    Scale(Arc<[ClipCurve; 3]>),
}

/// A part of an object's transform a clip file keys whole; see the module's notes.
#[derive(Debug, Clone, PartialEq)]
pub struct Track {
    /// What it moves: the names from the animator down to it; none for the animator itself.
    pub path: Vec<String>,
    /// Its keys.
    pub keys: TrackKeys,
}

/// What a clip file plays, split: its tracks, played by Bevy, and its curves and orientations
/// written as values.
#[derive(Debug, Clone, Default, PartialEq)]
pub struct Split {
    /// Its transforms keyed whole.
    pub tracks: Vec<Track>,
    /// Its curves written as values: each but those of a track, and but the angles of an object
    /// whose rotation is a track.
    pub curves: Vec<ClipCurve>,
    /// Its orientations written as values: a game's turns.
    pub orientations: Vec<ClipOrientation>,
}

/// A clip file's `curves` and `orientations` split into what plays as tracks and what is written as
/// values; see the module's notes. Where a file keys one field of one object twice, the first is
/// played.
#[must_use]
pub fn split(curves: &[ClipCurve], orientations: &[ClipOrientation]) -> Split {
    let mut taken = vec![false; curves.len()];
    let mut tracks = Vec::new();
    for part in [Part::Translation, Part::Scale] {
        let Some(fields) = part.fields() else {
            continue;
        };
        for (at, curve) in curves.iter().enumerate() {
            if taken[at] || curve.field != fields[0] {
                continue;
            }
            let find = |field: &str| {
                curves.iter().position(|other| other.path == curve.path && other.field == field)
            };
            let (Some(y), Some(z)) = (find(fields[1]), find(fields[2])) else {
                continue;
            };
            let axes = Arc::new([curve.clone(), curves[y].clone(), curves[z].clone()]);
            for (other, done) in curves.iter().zip(&mut taken) {
                *done |= other.path == curve.path && fields.contains(&other.field.as_str());
            }
            tracks.push(Track {
                path: curve.path.clone(),
                keys: match part {
                    Part::Scale => TrackKeys::Scale(axes),
                    _ => TrackKeys::Translation(axes),
                },
            });
        }
    }

    let mut turned: HashSet<&[String]> = HashSet::new();
    let mut played = Vec::new();
    for track in orientations {
        if track.field.is_some() {
            played.push(track.clone());
        } else if turned.insert(&track.path) {
            tracks.push(Track {
                path: track.path.clone(),
                keys: TrackKeys::Rotation(Arc::new(track.clone())),
            });
        }
    }

    let curves = curves
        .iter()
        .zip(&taken)
        .filter(|(curve, taken)| {
            !**taken
                && !(rotation::angle_axis(&curve.field).is_some()
                    && turned.contains(curve.path.as_slice()))
        })
        .map(|(curve, _)| curve.clone())
        .collect();
    Split { tracks, curves, orientations: played }
}

impl Track {
    /// The part of the transform it moves.
    #[must_use]
    pub fn part(&self) -> Part {
        match self.keys {
            TrackKeys::Translation(_) => Part::Translation,
            TrackKeys::Rotation(_) => Part::Rotation,
            TrackKeys::Scale(_) => Part::Scale,
        }
    }

    /// Its value at `time`, as [`Part`] says: a position, a rotation or a scale.
    #[must_use]
    pub fn sample(&self, time: f32) -> Held {
        match &self.keys {
            TrackKeys::Translation(axes) | TrackKeys::Scale(axes) => {
                Held::Vector(AxesCurve(axes.clone()).sample_unchecked(time))
            }
            TrackKeys::Rotation(turns) => Held::Turn(turns.sample(time)),
        }
    }

    /// It as one of Bevy's curves, animating the field a model's channel of the part animates.
    #[must_use]
    pub fn curve(&self) -> VariableCurve {
        match &self.keys {
            TrackKeys::Translation(axes) => VariableCurve::new(AnimatableCurve::new(
                animated_field!(Transform::translation),
                AxesCurve(axes.clone()),
            )),
            TrackKeys::Scale(axes) => VariableCurve::new(AnimatableCurve::new(
                animated_field!(Transform::scale),
                AxesCurve(axes.clone()),
            )),
            TrackKeys::Rotation(turns) => VariableCurve::new(AnimatableCurve::new(
                animated_field!(Transform::rotation),
                TurnCurve(turns.clone()),
            )),
        }
    }

    /// It as an additive layer lays it on: its movement away from its first key, as a model's
    /// channel is made so ([`crate::model::animation::Clip::relative`]) - a position's and a
    /// scale's less the first's, a rotation turned back by the first's from the side Bevy adds one
    /// on. Slopes, changes already, are as they were; and orientations, each turned by the same
    /// rotation, go between the same keys as they did.
    #[must_use]
    pub fn relative(&self) -> Self {
        let keys = match &self.keys {
            TrackKeys::Translation(axes) => TrackKeys::Translation(Arc::new(relative_axes(axes))),
            TrackKeys::Scale(axes) => TrackKeys::Scale(Arc::new(relative_axes(axes))),
            TrackKeys::Rotation(turns) => {
                let mut relative = (**turns).clone();
                if let Some(first) = turns.keys.first() {
                    let back = first.rotation.inverse();
                    for key in &mut relative.keys {
                        key.rotation = (key.rotation * back).normalize();
                    }
                }
                TrackKeys::Rotation(Arc::new(relative))
            }
        };
        Self { path: self.path.clone(), keys }
    }
}

/// Each curve of `axes` less its first key's value.
fn relative_axes(axes: &[ClipCurve; 3]) -> [ClipCurve; 3] {
    axes.clone().map(|mut curve| {
        if let Some(first) = curve.keys.first().map(|key| key.value) {
            for key in &mut curve.keys {
                key.value -= first;
            }
        }
        curve
    })
}

/// From the first key of any of `times` to the last; everywhere for a single time, as a curve of a
/// key alone is a constant.
fn domain(times: impl Iterator<Item = f32>) -> Interval {
    let (first, last) =
        times.fold((f32::INFINITY, f32::NEG_INFINITY), |(a, b), time| (a.min(time), b.max(time)));
    if last > first {
        Interval::new(first, last).unwrap_or(Interval::EVERYWHERE)
    } else {
        Interval::EVERYWHERE
    }
}

/// A position's or a scale's curves as one of Bevy's curves of vectors.
#[derive(Debug, Clone, Reflect)]
#[reflect(opaque)]
#[reflect(Clone, Debug)]
struct AxesCurve(Arc<[ClipCurve; 3]>);

impl Curve<Vec3> for AxesCurve {
    fn domain(&self) -> Interval {
        domain(self.0.iter().flat_map(|axis| {
            [axis.keys.first(), axis.keys.last()].into_iter().flatten().map(|key| key.time)
        }))
    }

    fn sample_unchecked(&self, t: f32) -> Vec3 {
        Vec3::new(self.0[0].sample(t), self.0[1].sample(t), self.0[2].sample(t))
    }
}

/// A rotation's orientations as one of Bevy's curves of rotations.
#[derive(Debug, Clone, Reflect)]
#[reflect(opaque)]
#[reflect(Clone, Debug)]
struct TurnCurve(Arc<ClipOrientation>);

impl Curve<Quat> for TurnCurve {
    fn domain(&self) -> Interval {
        domain([self.0.keys.first(), self.0.keys.last()].into_iter().flatten().map(|key| key.time))
    }

    fn sample_unchecked(&self, t: f32) -> Quat {
        self.0.sample(t)
    }
}

/// What a clip moves of its objects' transforms: its tracks, as its file keys them whatever layer
/// plays it, and the parts its curves write as values.
#[derive(Debug, Clone, Default, PartialEq)]
pub struct Moves {
    /// Its tracks.
    pub tracks: Vec<Track>,
    /// Each part its curves write an axis of, and the path of what they write it on.
    pub values: Vec<(Vec<String>, Part)>,
}

impl Moves {
    /// What `clip` moves; none where it moves no transform.
    #[must_use]
    pub fn of(clip: &Clip) -> Option<Self> {
        let mut values: Vec<(Vec<String>, Part)> = Vec::new();
        for curve in &clip.curves {
            if let Some(part) = Part::of_field(&curve.field)
                && !values.iter().any(|(path, held)| *held == part && *path == curve.path)
            {
                values.push((curve.path.clone(), part));
            }
        }
        (!clip.tracks.is_empty() || !values.is_empty())
            .then(|| Self { tracks: clip.tracks.clone(), values })
    }
}

/// What each clip moves of transforms, by the clip's asset: what a pose shows, what a value is
/// blended with, and what is put back as they stop moving it; see the module's notes.
#[derive(Resource, Debug, Default)]
pub struct ClipMoves(pub(crate) HashMap<AssetId<AnimationClip>, Arc<Moves>>);

/// A part of a transform as it is: a position or a scale, or a rotation.
#[derive(Debug, Clone, Copy, PartialEq)]
pub enum Held {
    /// A position or a scale.
    Vector(Vec3),
    /// A rotation.
    Turn(Quat),
}

impl Held {
    /// The part `part` of `transform`.
    #[must_use]
    pub fn of(transform: &Transform, part: Part) -> Self {
        match part {
            Part::Translation => Self::Vector(transform.translation),
            Part::Rotation => Self::Turn(transform.rotation),
            Part::Scale => Self::Vector(transform.scale),
        }
    }

    /// Writes it into the part `part` of `transform`; nothing where it is not that part's kind.
    pub fn put(self, transform: &mut Transform, part: Part) {
        match (part, self) {
            (Part::Translation, Self::Vector(value)) => transform.translation = value,
            (Part::Scale, Self::Vector(value)) => transform.scale = value,
            (Part::Rotation, Self::Turn(value)) => transform.rotation = value,
            _ => {}
        }
    }
}

/// One part a clip moves, as it is held: whether a track moves it, what is under it, and what was
/// there as the last frame's animation was done.
#[derive(Debug, Clone, Copy)]
struct HeldPart {
    entity: Entity,
    part: Part,
    by_track: bool,
    under: Held,
    written: Held,
}

/// What an animator's clips hold: the clips it plays that move transforms, as its targets were
/// found, and the parts they move.
#[derive(Debug, Default)]
struct Holding {
    clips: Vec<AssetId<AnimationClip>>,
    found: u32,
    parts: Vec<HeldPart>,
}

/// The parts of transforms the playing clips move, by animator, and those let go of this frame, to
/// be put back; see the module's notes.
#[derive(Resource, Debug, Default)]
pub(crate) struct MovesHeld {
    animators: HashMap<Entity, Holding>,
    letting_go: Vec<HeldPart>,
}

/// Before Bevy's animation: what is under each part the playing clips move, found again where the
/// clips an animator plays that move transforms have changed; what no such clip moves any more let
/// go of. See the module's notes.
pub(crate) fn hold(world: &mut World) {
    let Some(mut held) = world.remove_resource::<MovesHeld>() else {
        return;
    };
    let playing = playing(world);

    // An animator gone takes what it held with it; one that plays no clip moving a transform lets
    // go.
    let animators: Vec<Entity> = held.animators.keys().copied().collect();
    for animator in animators {
        if playing.iter().any(|(playing, ..)| *playing == animator) {
            continue;
        }
        if let Some(holding) = held.animators.remove(&animator)
            && world.get_entity(animator).is_ok()
        {
            held.letting_go.extend(holding.parts);
        }
    }

    for (animator, found, clips, moves) in playing {
        let holding = held.animators.entry(animator).or_default();
        if holding.clips != clips || holding.found != found || holding.parts.is_empty() {
            let wanted = parts_moved(world, animator, &moves);
            let mut parts = Vec::with_capacity(wanted.len());
            for mut part in std::mem::take(&mut holding.parts) {
                if let Some(&by_track) = wanted.get(&(part.entity, part.part)) {
                    part.by_track = by_track;
                    parts.push(part);
                } else {
                    held.letting_go.push(part);
                }
            }
            for ((entity, part), by_track) in wanted {
                if parts.iter().any(|held| held.entity == entity && held.part == part) {
                    continue;
                }
                if let Some(transform) = world.get::<Transform>(entity) {
                    let now = Held::of(transform, part);
                    parts.push(HeldPart { entity, part, by_track, under: now, written: now });
                }
            }
            holding.parts = parts;
            holding.clips = clips;
            holding.found = found;
        }

        // What something else wrote since the last frame is what is under the part now.
        for part in &mut holding.parts {
            if let Some(transform) = world.get::<Transform>(part.entity) {
                let now = Held::of(transform, part.part);
                if now != part.written {
                    part.under = now;
                }
            }
        }
    }
    world.insert_resource(held);
}

/// After Bevy's animation, before the values: what Bevy's clips wrote into each part only values
/// move is what is under it. See the module's notes.
pub(crate) fn note(world: &mut World) {
    let Some(mut held) = world.remove_resource::<MovesHeld>() else {
        return;
    };
    for part in held.animators.values_mut().flat_map(|holding| holding.parts.iter_mut()) {
        if part.by_track {
            continue;
        }
        if let Some(transform) = world.get::<Transform>(part.entity) {
            let now = Held::of(transform, part.part);
            if now != part.written {
                part.under = now;
            }
        }
    }
    world.insert_resource(held);
}

/// After Bevy's animation and the values: what they wrote into each part held, and what is under
/// each part let go of put back, unless something else wrote it after the clip did. See the
/// module's notes.
pub(crate) fn settle(world: &mut World) {
    let Some(mut held) = world.remove_resource::<MovesHeld>() else {
        return;
    };
    for holding in held.animators.values_mut() {
        for part in &mut holding.parts {
            if let Some(transform) = world.get::<Transform>(part.entity) {
                part.written = Held::of(transform, part.part);
            }
        }
    }
    for part in held.letting_go.drain(..) {
        let Some(mut transform) = world.get_mut::<Transform>(part.entity) else {
            continue;
        };
        if Held::of(&transform, part.part) == part.written && part.under != part.written {
            part.under.put(&mut transform, part.part);
        }
    }
    world.insert_resource(held);
}

/// Weighs `track`'s value at `time` in, by `weight`, with what other clips write as values on what
/// it moves: an axis of it `sums` holds, its rotation where `turns` turns it. See the module's notes.
pub(super) fn weigh_in(
    track: &Track,
    time: f32,
    weight: f32,
    sums: &mut [(&ClipCurve, f32, f32)],
    turns: &mut [super::TurnWrite],
) {
    match (&track.keys, track.part().fields()) {
        (TrackKeys::Translation(axes) | TrackKeys::Scale(axes), Some(fields)) => {
            for (axis, field) in axes.iter().zip(fields) {
                if let Some((_, sum, weighed)) = sums.iter_mut().find(|(curve, ..)| {
                    curve.path == track.path && curve.field == field && curve.unit == axis.unit
                }) {
                    *sum += axis.sample(time) * weight;
                    *weighed += weight;
                }
            }
        }
        (TrackKeys::Rotation(orientations), _) => {
            if let Some(write) = turns
                .iter_mut()
                .find(|write| write.path == track.path && write.field == rotation::ROTATION)
            {
                write.turns.push((rotation::Turn::Whole(orientations.sample(time)), weight));
            }
        }
        _ => {}
    }
}

/// What a value turning the part `part` of `entity`, under `animator`, about some axes turns it
/// over: what is under it ([`note`]); `current`, what is there now, where it is not held. See the
/// module's notes.
pub(crate) fn beneath(
    world: &World,
    animator: Entity,
    entity: Entity,
    part: Part,
    current: Held,
) -> Held {
    world
        .get_resource::<MovesHeld>()
        .and_then(|held| held.animators.get(&animator))
        .and_then(|holding| {
            holding.parts.iter().find(|held| held.entity == entity && held.part == part)
        })
        .map_or(current, |held| held.under)
}

/// Each animator that plays a clip moving transforms: the stamp of its targets, the clips, in the
/// order of their assets, and what they move.
type Playing = (Entity, u32, Vec<AssetId<AnimationClip>>, Vec<Arc<Moves>>);

/// Each animator playing a clip that moves transforms, and those clips.
fn playing(world: &mut World) -> Vec<Playing> {
    let mut animators = world.query::<(Entity, &AnimationPlayer, &AnimationGraphHandle, &Played)>();
    let (Some(tracks), Some(graphs)) =
        (world.get_resource::<ClipMoves>(), world.get_resource::<Assets<AnimationGraph>>())
    else {
        return Vec::new();
    };
    if tracks.0.is_empty() {
        return Vec::new();
    }

    let mut found = Vec::new();
    for (animator, player, graph, played) in animators.iter(world) {
        let Some(graph) = graphs.get(graph) else {
            continue;
        };
        let mut clips: Vec<AssetId<AnimationClip>> = player
            .playing_animations()
            .filter_map(|(&node, _)| match graph.get(node).map(|node| &node.node_type) {
                Some(AnimationNodeType::Clip(clip)) if tracks.0.contains_key(&clip.id()) => {
                    Some(clip.id())
                }
                _ => None,
            })
            .collect();
        if clips.is_empty() {
            continue;
        }
        clips.sort_unstable();
        clips.dedup();
        let moved = clips.iter().filter_map(|clip| tracks.0.get(clip).cloned()).collect();
        found.push((animator, played.targets_found, clips, moved));
    }
    found
}

/// What `moves` move under `animator`: each track's object, by its path, or by the bone of the
/// animator's skeleton its path fits ([`crate::model::animation::fit`]), as Bevy plays it; and each
/// value's, by its path; with the part, and whether a track moves it.
fn parts_moved(
    world: &World,
    animator: Entity,
    moves: &[Arc<Moves>],
) -> HashMap<(Entity, Part), bool> {
    let tracks = || moves.iter().flat_map(|moves| moves.tracks.iter());
    let skeleton = world.get::<Played>(animator).map(|played| &played.skeleton);
    let paths: Vec<Vec<String>> = tracks().map(|track| track.path.clone()).collect();
    let fitted = skeleton
        .filter(|_| !paths.is_empty())
        .map(|skeleton| crate::model::animation::fit(&paths, skeleton))
        .unwrap_or_default();

    let mut moved = HashMap::default();
    for (at, track) in tracks().enumerate() {
        let path = match (fitted.get(at), skeleton) {
            (Some(Some(bone)), Some(skeleton)) => &skeleton[*bone],
            _ => &track.path,
        };
        if let Some(entity) = under(world, animator, path) {
            moved.insert((entity, track.part()), true);
        }
    }
    for (path, part) in moves.iter().flat_map(|moves| moves.values.iter()) {
        if let Some(entity) = under(world, animator, path) {
            moved.entry((entity, *part)).or_insert(false);
        }
    }
    moved
}

#[cfg(test)]
mod tests;
