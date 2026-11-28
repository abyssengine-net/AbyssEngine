//! A clip shown on a scene's objects at the Animation window's playhead while the editor edits the
//! scene: its curves' and turns' values written in as a frame's last, after the editor's frame, and
//! taken back as the next frame begins.
//!
//! # Drawn, never saved
//!
//! The editor's frame - its panels, a save, an undo, the inspector reading what an object holds - is
//! the host's, in `Update` ([`crate::app::HostFrame`]). A pose is written after it, in `PostUpdate`
//! before where everything is is worked out ([`show`]), so the frame is drawn posed; and what was
//! there is put back in `First`, before the next host's frame ([`release`]). Everything the editor
//! reads and writes is the scene as it is: a save writes no posed value, an undo takes none back.
//! Where things are in the world, worked out from the pose, stays as it was drawn until the next
//! frame works it out again, so what is picked in the Scene view and its handles are where the
//! posed object is drawn.
//!
//! # What a pose writes
//!
//! A value of Bevy's or a plugin's a curve names ([`super::values`]), and a turn, as angles or as
//! orientations ([`super::rotation`]), an axis no curve keys left as it is. A game's own field is
//! not: the game's systems do not run while it is edited, so nothing draws from it. A blend shape's
//! weight is shown on its own ([`crate::shapes::pose`]). While the game plays, nothing is posed:
//! the animators it plays are what it shows.

use std::collections::HashMap;

use bevy_animation::AnimationClip;
use bevy_asset::AssetId;
use bevy_ecs::entity::Entity;
use bevy_ecs::resource::Resource;
use bevy_ecs::world::World;

use super::rotation::{self, ClipOrientations, Turn};
use super::{ClipCurves, under, values};
use crate::error::{AbyssError, AbyssResult};

/// The poses asked for, by the animator each is of - the clip and the time - and what the frame's
/// poses wrote over, to put back.
#[derive(Resource, Default)]
pub(crate) struct ScenePoses {
    asked: HashMap<Entity, (AssetId<AnimationClip>, f32)>,
    written: Vec<(Entity, values::Place, values::Held)>,
}

/// Has the animator `animator` shown `time` seconds into the clip `clip` from the next frame on, as
/// the Animation window's playhead is; asked again, moved there. Whether the clip writes anything a
/// pose shows: a value of Bevy's or a plugin's, or a turn.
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
            .is_some_and(|turns| !turns.is_empty());
    world.get_resource_or_init::<ScenePoses>().asked.insert(animator, (clip, time));
    Ok(shows)
}

/// Lets go of the pose of the animator `animator`: from the next frame its objects are drawn as they
/// are. Nothing where none is asked.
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
        world.insert_resource(poses);
        return;
    }

    let asked: Vec<(Entity, AssetId<AnimationClip>, f32)> =
        poses.asked.iter().map(|(&animator, &(clip, time))| (animator, clip, time)).collect();
    let mut places: HashMap<String, Option<values::Place>> = HashMap::new();
    for (animator, clip, time) in asked {
        let curves =
            world.get_resource::<ClipCurves>().and_then(|curves| curves.0.get(&clip).cloned());
        let tracks =
            world.get_resource::<ClipOrientations>().and_then(|turns| turns.0.get(&clip).cloned());

        let mut angles: Vec<(Vec<String>, [Option<f32>; 3])> = Vec::new();
        for curve in curves.iter().flat_map(|curves| curves.iter()) {
            let value = curve.sample(time);
            if let Some(axis) = rotation::angle_axis(&curve.field) {
                match angles.iter_mut().find(|(path, _)| *path == curve.path) {
                    Some((_, said)) => said[axis] = Some(value),
                    None => {
                        let mut said = [None; 3];
                        said[axis] = Some(value);
                        angles.push((curve.path.clone(), said));
                    }
                }
                continue;
            }
            let Some(target) = under(world, animator, &curve.path) else {
                continue;
            };
            let place = places
                .entry(curve.field.clone())
                .or_insert_with(|| values::find(world, &curve.field).ok())
                .clone();
            let Some(place) = place.filter(|place| place.leaf != values::Leaf::Turn) else {
                continue;
            };
            let Some(current) = place.read(world, target) else {
                continue;
            };
            let now = place.with(current, value, curve.unit);
            if now != current && place.write(world, target, now) {
                poses.written.push((target, place, current));
            }
        }

        // A transform's rotation alone: a game's turn is the game's own field, which nothing draws.
        let mut turns: Vec<(Vec<String>, Turn)> = Vec::new();
        for track in
            tracks.iter().flat_map(|tracks| tracks.iter()).filter(|track| track.field.is_none())
        {
            turns.push((track.path.clone(), Turn::Whole(track.sample(time))));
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
    world.insert_resource(poses);
}

/// Puts back what the last frame's poses wrote over, the last written first, so a value two wrote is
/// what was there before either. See the module's notes.
pub(crate) fn release(world: &mut World) {
    let Some(mut poses) = world.get_resource_mut::<ScenePoses>() else {
        return;
    };
    if poses.written.is_empty() {
        return;
    }
    let written = std::mem::take(&mut poses.written);
    for (target, place, was) in written.into_iter().rev() {
        place.write(world, target, was);
    }
}

#[cfg(test)]
mod tests;
