//! A clip shown on a scene's objects at the Animation window's playhead while the editor edits
//! the scene: its curves' and rotations' values written in as a frame's last step, after the
//! editor's frame, and undone as the next frame begins.
//!
//! # Drawn, never saved
//!
//! The editor's frame (its panels, a save, an undo, the Inspector reading an object) is the
//! host's, in `Update` ([`crate::app::HostFrame`]). A pose is written after it, in `PostUpdate`
//! before transforms are propagated ([`show`]), so the frame is drawn posed; and the previous
//! values are restored in `First`, before the next host frame ([`release`]). Everything the
//! editor reads and writes is the scene as it is: a save writes no posed value, an undo reverts
//! none. World transforms computed from the pose stay as drawn until the next frame recomputes
//! them, so the Scene view's picking and handles are where the posed object is drawn.
//!
//! # What a pose writes
//!
//! A Bevy or plugin value a curve names ([`super::values`]), a position or a scale a track keys
//! whole ([`super::tracks`]) as the three curves it is, and a rotation, as angles or as quaternions
//! ([`super::rotation`]), with an axis no curve keys left as it is. A game's own
//! field is not: the game's systems do not run while editing, so nothing draws from it. A blend
//! shape weight is shown separately ([`crate::shapes::pose`]). During play nothing is posed: the
//! animators the game plays are what it shows.
//!
//! # A material's value on the object alone
//!
//! A clip keying a value of the material an object is drawn with gives the object a copy of its
//! own as the game plays ([`super::material`]), so the pose shows it on the object alone too: the
//! object is drawn for the frame with a copy of what the scene gives it, the clip's values written
//! into the copy, and given the scene's back as the next frame begins, as a value is. The copy is
//! kept while the object is posed, made again from the scene's each frame, so an edit of the
//! material is drawn under the pose; so the pose is shown before a sprite is given what it is
//! drawn with (`crate::sprite::material::shade`).

use std::collections::{HashMap, HashSet};

use bevy_animation::AnimationClip;
use bevy_asset::AssetId;
use bevy_ecs::entity::Entity;
use bevy_ecs::resource::Resource;
use bevy_ecs::world::World;

use super::material::{self, Drawn};
use super::rotation::{self, ClipOrientations, Turn};
use super::tracks::{ClipMoves, TrackKeys};
use super::{ClipCurves, under, values};
use crate::error::{AbyssError, AbyssResult};
use crate::model::animation::LengthUnit;

/// The poses asked for, by the animator each is of - the clip and the time - and what the frame's
/// poses wrote over, to put back; and the copies of materials posed objects are drawn with.
#[derive(Resource, Default)]
pub(crate) struct ScenePoses {
    asked: HashMap<Entity, (AssetId<AnimationClip>, f32)>,
    written: Vec<(Entity, values::Place, values::Held)>,
    /// The copy each object a pose keys a material's value of is drawn with, by the object, and
    /// the material it is a copy of.
    copies: HashMap<Entity, (Drawn, Drawn)>,
    /// The material each object drawn with a copy this frame is given back.
    drawn: Vec<(Entity, Drawn)>,
}

/// A value of a material's a pose keys: on what, which, which part of it, and what number.
type MaterialPose = (Entity, String, Option<usize>, f32);

/// Has the animator `animator` shown `time` seconds into the clip `clip` from the next frame on, as
/// the Animation window's playhead is; asked again, moved there. Whether the clip writes anything a
/// pose shows: a value of Bevy's or a plugin's, a transform's part or a turn.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an animator that is not there, and
/// [`AbyssError::InvalidAnimation`] for a time that is not a number of seconds, zero or more.
pub fn pose(
    world: &mut World,
    animator: Entity,
    clip: AssetId<AnimationClip>,
    time: f32,
) -> AbyssResult<bool> {
    if world.get_entity(animator).is_err() {
        return Err(AbyssError::EntityNotFound(animator.to_bits()));
    }
    if !(time.is_finite() && time >= 0.0) {
        return Err(AbyssError::InvalidAnimation(format!(
            "a clip is shown {time} seconds in, which is not a time: it is zero or more"
        )));
    }
    let shows = world
        .get_resource::<ClipCurves>()
        .and_then(|curves| curves.0.get(&clip))
        .is_some_and(|curves| !curves.is_empty())
        || world
            .get_resource::<ClipOrientations>()
            .and_then(|turns| turns.0.get(&clip))
            .is_some_and(|turns| !turns.is_empty())
        || world
            .get_resource::<ClipMoves>()
            .and_then(|moves| moves.0.get(&clip))
            .is_some_and(|moves| !moves.tracks.is_empty());
    world.get_resource_or_init::<ScenePoses>().asked.insert(animator, (clip, time));
    Ok(shows)
}

/// Lets go of the pose of the animator `animator`: from the next frame its objects are drawn as
/// they are. Nothing where none is asked.
pub fn end(world: &mut World, animator: Entity) {
    if let Some(mut poses) = world.get_resource_mut::<ScenePoses>() {
        poses.asked.remove(&animator);
    }
}

/// Writes each pose asked for into what is under its animator, keeping what was there to put back;
/// none while the game plays. See the module's notes.
pub(crate) fn show(world: &mut World) {
    let playing = world
        .get_resource::<crate::game::GamePlay>()
        .is_some_and(crate::game::GamePlay::is_playing);
    let Some(mut poses) = world.remove_resource::<ScenePoses>() else {
        return;
    };
    if playing || poses.asked.is_empty() {
        poses.copies.clear();
        world.insert_resource(poses);
        return;
    }

    let asked: Vec<(Entity, AssetId<AnimationClip>, f32)> =
        poses.asked.iter().map(|(&animator, &(clip, time))| (animator, clip, time)).collect();
    let mut places: HashMap<String, Option<values::Place>> = HashMap::new();
    let mut keyed: Vec<MaterialPose> = Vec::new();
    for (animator, clip, time) in asked {
        let curves =
            world.get_resource::<ClipCurves>().and_then(|curves| curves.0.get(&clip).cloned());
        let moves = world.get_resource::<ClipMoves>().and_then(|moves| moves.0.get(&clip).cloned());
        let tracks = moves.iter().flat_map(|moves| moves.tracks.iter());

        // Each value at the time: the curves', and a track's axes as the curves they are.
        let mut said: Vec<(&[String], &str, f32, LengthUnit)> = curves
            .iter()
            .flat_map(|curves| curves.iter())
            .map(|curve| {
                (curve.path.as_slice(), curve.field.as_str(), curve.sample(time), curve.unit)
            })
            .collect();
        for track in tracks.clone() {
            if let (TrackKeys::Translation(axes) | TrackKeys::Scale(axes), Some(fields)) =
                (&track.keys, track.part().fields())
            {
                for (axis, field) in axes.iter().zip(fields) {
                    said.push((&track.path, field, axis.sample(time), axis.unit));
                }
            }
        }

        let mut angles: Vec<(Vec<String>, [Option<f32>; 3])> = Vec::new();
        for (path, field, value, unit) in said {
            if let Some(axis) = rotation::angle_axis(field) {
                match angles.iter_mut().find(|(angled, _)| angled == path) {
                    Some((_, said)) => said[axis] = Some(value),
                    None => {
                        let mut said = [None; 3];
                        said[axis] = Some(value);
                        angles.push((path.to_vec(), said));
                    }
                }
                continue;
            }
            let Some(target) = under(world, animator, path) else {
                continue;
            };
            if let Some((name, part)) = material::split(field) {
                keyed.push((target, name.to_owned(), part, value));
                continue;
            }
            let place = places
                .entry(field.to_owned())
                .or_insert_with(|| values::find(world, field).ok())
                .clone();
            let Some(place) = place.filter(|place| place.leaf != values::Leaf::Turn) else {
                continue;
            };
            let Some(current) = place.read(world, target) else {
                continue;
            };
            let now = place.with(current, value, unit);
            if now != current && place.write(world, target, now) {
                poses.written.push((target, place, current));
            }
        }

        // A transform's rotation alone, which a clip file's orientations of it are a track of: a
        // game's turn is the game's own field, which nothing draws.
        let mut turns: Vec<(Vec<String>, Turn)> = Vec::new();
        for track in tracks {
            if let TrackKeys::Rotation(orientations) = &track.keys {
                turns.push((track.path.clone(), Turn::Whole(orientations.sample(time))));
            }
        }
        for (path, said) in angles {
            // Where a clip has both for one object, its orientations are what it turns by.
            if !turns.iter().any(|(turned, _)| *turned == path) {
                turns.push((path, Turn::Angles(said)));
            }
        }
        if turns.is_empty() {
            continue;
        }
        let Some(place) = places
            .entry(rotation::ROTATION.to_owned())
            .or_insert_with(|| values::find(world, rotation::ROTATION).ok())
            .clone()
        else {
            continue;
        };
        for (path, turn) in turns {
            let Some(target) = under(world, animator, &path) else {
                continue;
            };
            let Some(values::Held::Turn(current)) = place.read(world, target) else {
                continue;
            };
            let now = values::Held::Turn(turn.over(current));
            if now != values::Held::Turn(current) && place.write(world, target, now) {
                poses.written.push((target, place.clone(), values::Held::Turn(current)));
            }
        }
    }
    poses.show_materials(world, keyed);
    world.insert_resource(poses);
}

impl ScenePoses {
    /// Draws each object `keyed` names a value of with a copy of the material the scene gives it,
    /// the values written into the copy; forgets the copies of objects no longer posed. See the
    /// module's notes.
    fn show_materials(&mut self, world: &mut World, keyed: Vec<MaterialPose>) {
        let mut posed: HashSet<Entity> = HashSet::new();
        for (target, name, part, number) in keyed {
            if !posed.contains(&target) {
                // The scene's, given back as this frame began.
                let Some(scene) = material::drawn(world, target) else {
                    continue;
                };
                if scene.value(world, &name).is_none() {
                    continue;
                }
                let copy = match self.copies.get(&target) {
                    Some((of, copy)) if *of == scene && material::refresh(world, &scene, copy) => {
                        copy.clone()
                    }
                    _ => {
                        let Some(copy) = material::copy(world, &scene) else {
                            continue;
                        };
                        copy
                    }
                };
                material::put(world, target, &copy);
                self.copies.insert(target, (scene.clone(), copy));
                self.drawn.push((target, scene));
                posed.insert(target);
            }

            let Some((_, copy)) = self.copies.get(&target) else {
                continue;
            };
            let Some(value) = copy.value(world, &name) else {
                continue;
            };
            let Some(now) = value
                .read(world)
                .and_then(|numbers| material::with_part(&value, numbers, part, number))
            else {
                continue;
            };
            value.write(world, &now);
        }
        self.copies.retain(|target, _| posed.contains(target));
    }
}

/// Puts back what the last frame's poses wrote over, the last written first, so a value two wrote
/// is what was there before either; and the material each object drawn with a copy was given. See
/// the module's notes.
pub(crate) fn release(world: &mut World) {
    let Some(mut poses) = world.get_resource_mut::<ScenePoses>() else {
        return;
    };
    if poses.written.is_empty() && poses.drawn.is_empty() {
        return;
    }
    let written = std::mem::take(&mut poses.written);
    let drawn = std::mem::take(&mut poses.drawn);
    for (target, place, was) in written.into_iter().rev() {
        place.write(world, target, was);
    }
    for (target, scene) in drawn {
        material::put(world, target, &scene);
    }
}

#[cfg(test)]
mod tests;
