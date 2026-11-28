//! A clip faded into, lined up with the clip it fades from by their sync markers.
//!
//! A marker names a moment of a clip - `LeftDown`, where the left foot lands - and markers of one
//! name on two clips are the same moment. When an animator fades from one clip into another and
//! both have markers, the one faded into starts not at its beginning but where the one it fades
//! from is: as far from its marker named as the last one the other passed, toward its marker named
//! as the next, as the other is between those two - a fraction of the way, not seconds, so a slow
//! walk's half step is a quick run's half step. A walk fading into a run keeps its feet in step.
//!
//! Only the start is lined up: the two then play at their own speeds while one fades into the
//! other, as a fade without markers does. A cut, a fade of no time, starts at the beginning.

use std::sync::Arc;

use bevy_animation::graph::{AnimationGraph, AnimationNodeIndex, AnimationNodeType};
use bevy_animation::{AnimationClip, AnimationPlayer, RepeatAnimation};
use bevy_asset::{AssetId, Assets, Handle};
use bevy_ecs::entity::Entity;
use bevy_ecs::prelude::World;
use bevy_ecs::resource::Resource;
use bevy_platform::collections::HashMap;

use super::Played;
use crate::model::animation::ClipMarker;

/// The sync markers of each clip, by the clip's asset, as its model's import made them, in the
/// order of their times.
#[derive(Resource, Debug, Default)]
pub struct ClipMarkers(pub(crate) HashMap<AssetId<AnimationClip>, Arc<[ClipMarker]>>);

/// One clip's side of a fade: its markers, in the order of their times, how long it is, and
/// whether it loops.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Lined<'a> {
    /// Its markers, in the order of their times.
    pub markers: &'a [ClipMarker],
    /// How long it is, in seconds.
    pub duration: f32,
    /// Whether it loops, so that its last marker comes before its first a lap on.
    pub looped: bool,
}

impl Lined<'_> {
    /// The time of its first marker named `name`.
    fn first(&self, name: &str) -> Option<f32> {
        self.markers.iter().find(|marker| marker.name == name).map(|marker| marker.time)
    }

    /// The times of its first marker named `last` whose next one - a lap on, past its end, for a
    /// clip that loops - is named `next`: the second time is past the first.
    fn pair(&self, last: &str, next: &str) -> Option<(f32, f32)> {
        let markers = self.markers;
        markers.iter().enumerate().find_map(|(at, marker)| {
            if marker.name != last {
                return None;
            }
            let (following, lap) = match markers.get(at + 1) {
                Some(following) => (following, 0.0),
                None if self.looped => (&markers[0], self.duration),
                None => return None,
            };
            (following.name == next).then_some((marker.time, following.time + lap))
        })
    }
}

/// Where `to` starts for a fade from `from`, `time` seconds into it, lined up by their markers:
/// see the module's notes. Between the marker `from` passed last and its next, the same fraction
/// of the way between `to`'s markers of those names; past `from`'s last marker or before its first,
/// for a clip that does not loop, as many seconds from `to`'s marker of that name; and in a clip
/// that loops, its last marker is before its first, a lap back. Where `to` has no marker of the
/// name, none. Within `to`: round again for a clip that loops, and held at its ends for one that
/// does not.
pub(crate) fn synced_start(from: &Lined<'_>, time: f32, to: &Lined<'_>) -> Option<f32> {
    let marks = from.markers;
    if marks.is_empty() || to.markers.is_empty() {
        return None;
    }

    // The marker passed last and the next, as times on a line unrolled past the clip's ends.
    let at = marks.partition_point(|marker| marker.time <= time);
    let last = match at {
        0 if from.looped => marks.last().map(|marker| (marker, marker.time - from.duration)),
        0 => None,
        at => Some((&marks[at - 1], marks[at - 1].time)),
    };
    let next = match marks.get(at) {
        Some(marker) => Some((marker, marker.time)),
        None if from.looped => Some((&marks[0], marks[0].time + from.duration)),
        None => None,
    };

    let start = match (last, next) {
        (Some((last, last_at)), Some((next, next_at))) => {
            let fraction =
                if next_at > last_at { (time - last_at) / (next_at - last_at) } else { 0.0 };
            match to.pair(&last.name, &next.name) {
                Some((from_at, to_at)) => from_at + (fraction * (to_at - from_at)),
                None => to.first(&last.name)? + (time - last_at),
            }
        }
        (Some((last, last_at)), None) => to.first(&last.name)? + (time - last_at),
        (None, Some((next, next_at))) => to.first(&next.name)? - (next_at - time),
        (None, None) => return None,
    };

    Some(if to.looped && to.duration > 0.0 {
        start.rem_euclid(to.duration)
    } else {
        start.clamp(0.0, to.duration)
    })
}

/// Where `to`, played on the animator `entity` to loop or not as `looped` says, starts as it fades
/// in from the node `from` it plays now: [`synced_start`], with both clips' markers and lengths and
/// where `from` is. None where either has no markers, has not landed, or is not a clip.
pub(crate) fn synced(
    world: &World,
    entity: Entity,
    from: AnimationNodeIndex,
    to: &Handle<AnimationClip>,
    looped: bool,
) -> Option<f32> {
    let played = world.get::<Played>(entity)?;
    let graph = world.get_resource::<Assets<AnimationGraph>>()?.get(&played.graph)?;
    let AnimationNodeType::Clip(from_clip) = &graph.get(from)?.node_type else {
        return None;
    };
    let playing = world.get::<AnimationPlayer>(entity)?.animation(from)?;
    let markers = world.get_resource::<ClipMarkers>()?;
    let clips = world.get_resource::<Assets<AnimationClip>>()?;
    let lined = |clip: &Handle<AnimationClip>, looped: bool| {
        Some(Lined {
            markers: markers.0.get(&clip.id())?,
            duration: clips.get(clip)?.duration(),
            looped,
        })
    };

    synced_start(
        &lined(from_clip, playing.repeat_mode() == RepeatAnimation::Forever)?,
        playing.seek_time(),
        &lined(to, looped)?,
    )
}
