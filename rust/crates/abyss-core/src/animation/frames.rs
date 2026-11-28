//! A clip's frames: the images, and slices of them, a sprite shows one after another as a clip file
//! plays ([`super::clip_file`]).
//!
//! # Written as the clip plays
//!
//! A clip file is a Bevy clip with no curves of Bevy's, which Bevy's player moves on, loops, fades
//! and fires the events of as it does a model's. What it shows is written here once Bevy's
//! animation has run, as a clip's curves are ([`super::apply_curves`]): the frame at the clip's time
//! into the animator's own `Sprite` - its image, and the slice of it through the image's sheet
//! ([`crate::sprite::sheet::show`]), which places it by the slice's pivot.
//!
//! **A frame is not blended.** While clips fade, the one drawn most that has frames shows its
//! frame, as a frame is either shown or not. **Written as it changes**, not every frame, and again
//! where something else gave the sprite another image: what the clip shows wins while it plays.

use std::sync::Arc;

use bevy_animation::AnimationClip;
use bevy_animation::AnimationPlayer;
use bevy_animation::graph::{AnimationGraph, AnimationGraphHandle, AnimationNodeType};
use bevy_asset::{AssetId, Assets, Handle};
use bevy_ecs::entity::Entity;
use bevy_ecs::prelude::{Component, World};
use bevy_ecs::resource::Resource;
use bevy_image::Image;
use bevy_platform::collections::HashMap;
use bevy_sprite::Sprite;

/// One frame of a clip as it is played: the image, by its handle and its path, from a time on, and
/// the slice of it.
#[derive(Debug, Clone, PartialEq)]
pub struct Frame {
    /// When it is shown from, in seconds from the clip's start.
    pub time: f32,
    /// The image.
    pub image: Handle<Image>,
    /// The image's path, which its sheet is kept by.
    pub path: String,
    /// The slice of it, by its identity; none for the whole image.
    pub slice: Option<u64>,
}

/// The frames of each clip that has any, by the clip's asset, in the order of their times, as its
/// file made them.
#[derive(Resource, Debug, Default)]
pub struct ClipFrames(pub(crate) HashMap<AssetId<AnimationClip>, Arc<[Frame]>>);

/// The frame an animator was last given, so it is written only as it changes.
#[derive(Component, Debug, Clone, PartialEq)]
pub(crate) struct ShownFrame {
    image: AssetId<Image>,
    slice: Option<u64>,
}

/// The frame of `frames` shown at `time`: the last whose time it has reached, or the first before it.
pub(crate) fn frame_at(frames: &[Frame], time: f32) -> Option<&Frame> {
    let reached = frames.partition_point(|frame| frame.time <= time);
    frames.get(reached.saturating_sub(1))
}

/// Writes into each animator's sprite the frame of the clip drawn most that has frames, at its
/// time, where it is not the frame written last; see the module's notes.
pub(crate) fn apply_frames(world: &mut World) {
    let mut animators = world.query::<(
        Entity,
        &AnimationPlayer,
        &AnimationGraphHandle,
        Option<&ShownFrame>,
        Option<&Sprite>,
    )>();
    let (Some(frames), Some(graphs)) =
        (world.get_resource::<ClipFrames>(), world.get_resource::<Assets<AnimationGraph>>())
    else {
        return;
    };
    if frames.0.is_empty() {
        return;
    }

    let mut shows: Vec<(Entity, Frame)> = Vec::new();
    for (animator, player, graph, shown, sprite) in animators.iter(world) {
        let Some(graph) = graphs.get(graph) else {
            continue;
        };
        let mut heaviest: Option<(f32, &Frame)> = None;
        for (&node, playing) in player.playing_animations() {
            let Some(AnimationNodeType::Clip(clip)) = graph.get(node).map(|node| &node.node_type)
            else {
                continue;
            };
            let weight = playing.weight();
            let Some(frame) = frames
                .0
                .get(&clip.id())
                .filter(|_| weight > 0.0)
                .and_then(|on| frame_at(on, playing.seek_time()))
            else {
                continue;
            };
            if heaviest.is_none_or(|(most, _)| weight > most) {
                heaviest = Some((weight, frame));
            }
        }

        let Some((_, frame)) = heaviest else {
            continue;
        };
        let written = shown
            .is_some_and(|shown| shown.image == frame.image.id() && shown.slice == frame.slice)
            && sprite.is_some_and(|sprite| sprite.image.id() == frame.image.id());
        if !written {
            shows.push((animator, frame.clone()));
        }
    }

    for (animator, frame) in shows {
        show(world, animator, &frame);
    }
}

/// Has `animator`'s sprite show `frame`: its image, given a `Sprite` drawing it if it has none, and
/// its slice.
pub(crate) fn show(world: &mut World, animator: Entity, frame: &Frame) {
    let Ok(mut held) = world.get_entity_mut(animator) else {
        return;
    };
    match held.get_mut::<Sprite>() {
        Some(mut sprite) if sprite.image != frame.image => sprite.image = frame.image.clone(),
        Some(_) => {}
        None => {
            held.insert(Sprite::from_image(frame.image.clone()));
        }
    }
    held.insert(ShownFrame { image: frame.image.id(), slice: frame.slice });
    crate::sprite::sheet::show(world, animator, &frame.path, frame.slice);
}

#[cfg(test)]
mod tests;
