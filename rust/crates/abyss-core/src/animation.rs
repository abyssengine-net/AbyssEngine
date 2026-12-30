//! Clips played on a model: the [`Animator`] on its root, what it moves, and the skin its meshes
//! bend by.
//!
//! # Bevy plays them
//!
//! A clip is Bevy's `AnimationClip`, played by Bevy's `AnimationPlayer` through one
//! `AnimationGraph` per animator, a node per clip it has played, and faded between by
//! `AnimationTransitions` (bevy_animation 0.20.1, `src/lib.rs:748`, `src/graph.rs`,
//! `src/transition.rs:27`). They run in `PostUpdate`, before transform propagation
//! (`src/lib.rs:1317-1342`), on Bevy's clock: the game's, held while paused and advanced a frame
//! per step (`crate::game`). This module puts them on entities and passes on what scripts ask.
//!
//! # The animator is the root of what it moves
//!
//! A model's prefab puts an [`Animator`] on its root wherever the model has clips or a skin. When
//! it is added the engine gives it Bevy's player, its own graph and its transitions, and gives each
//! entity under it the id its clips use for it (the names from the animator down, hashed as Bevy's
//! glTF loader hashes them; bevy_gltf 0.20.1, `src/loader/mod.rs:1555-1571`) and the animator that
//! moves it. So a clip from another file plays on any model with matching node names, and a renamed
//! or moved entity under it is found again. An animator under another is the root of its own.
//!
//! It plays on whichever graph Bevy's handle names, which Bevy advances its clips on and draws from
//! (`src/lib.rs:1031-1065`). Given another graph, it starts over on it ([`follow_graph`]): what it
//! played stops and its nodes are forgotten. Stop gives an animator a game despawned its graph from
//! before Play ([`crate::snapshot`]); without following, its clips would be nodes of one graph read
//! from another, frozen or showing another clip's frames.
//!
//! The ids are recomputed whenever something under an animator is named, renamed or reparented (a
//! scene built piece by piece adds its parents after its names), but not while its scene is
//! loading, since nothing in a loading scene is in any query (`crate::scene`).
//!
//! # A skin is bound under its animator
//!
//! A skinned mesh's import names its skin ([`crate::model::animation`]) and joints by the same
//! names. When the mesh is put on an entity, or lands on one already drawn with it, the entity is
//! marked [`SkinPending`]; the animator above binds its joints when it finds its targets and gives
//! it Bevy's `SkinnedMesh` and joint-following bounds. A missing joint is logged and the mesh drawn
//! in its bind pose.
//!
//! Until bound it is drawn still in its bind pose, permanently on an entity with no animator above
//! (a skinned mesh chosen for a cube). Bevy draws a mesh with joints through its skinned pipeline
//! whatever the entity holds (bevy_pbr 0.20.1, `src/render/mesh.rs:3323-3351`) and gives the draw
//! a skin only if the entity has one (`:4579`), which the GPU rejects as a mismatch. So the waiting
//! entity holds its own [`still`] skin meanwhile, every joint the entity itself, bound where it
//! stands, which bends nothing.
//!
//! # Playing
//!
//! [`play`] fades from what was playing to a clip over the given time, or cuts to it. Playing what
//! is already playing continues it, since a system requesting its clip every frame is the normal
//! case and restarting would freeze it at its first frame; a finished one-shot clip starts again.
//! Whether it loops is its own setting from its model's import unless the call says, known once
//! the clip has loaded and applied then to one played earlier. [`stop`] stops every clip at once.
//! A clip played on an entity without an animator yet plays once it has one, since a prefab
//! instance is built only when the prefab has loaded, frames after the game played a clip on its
//! root. A fade is aligned by sync markers: the clip faded into starts at the moment its markers
//! match in the clip faded from, so a walk fading into a run keeps its feet in step ([`sync`]).
//!
//! An animator whose `controller` names a `.controller` file ([`controller`]) is driven by it
//! during play: the first state of a layer whose condition holds plays ([`states`]), and a clip
//! played from code overrides that until it finishes. A clip can also be its own `.anim` file
//! ([`clip_file`]), which plays wherever a model's clip does, writing its frames into the
//! animator's own sprite ([`frames`]), so a sprite with an animator animates like a model.
//!
//! # Curves
//!
//! A clip's curves write a number each frame they play: into a field of a component on the
//! animator, or on a descendant named by the curve's path, as a channel names its node. A game's C#
//! component is written through its field table and left as the clip leaves it, for its systems to
//! read. A Bevy or plugin component is written through reflection (a number, part of a color, a
//! Bevy UI length, an angle; [`values`]) and reverts once no clip writes it: to the value
//! underneath, which follows other writers meanwhile, a stylesheet's state included, so a UI color
//! faded by a clip returns to the sheet's when the clip stops, hovered or not. They are written as
//! Bevy's clips are, then again over what a UI document's stylesheets wrote that frame
//! ([`hold_curves`]), before layout, so a clip-held value is never drawn as the sheet's for a
//! frame, and a length a clip writes is laid out in the same frame.
//!
//! # Unscaled Time
//!
//! An animator with Unscaled Time plays on real time rather than game time: its clips and fades
//! continue while the game is paused and ignore its time scale, as a pause menu's should, and a
//! controller drives it while paused. Bevy advances every clip by the game's clock
//! (bevy_animation 0.20.1, `src/lib.rs:1047-1081`, and its fades, `src/transition.rs:111-142`), so
//! such an animator's are advanced by the extra real time of the frame, as Bevy would, before
//! anything is drawn from them.

use core::time::Duration;
use std::borrow::Cow;
use std::collections::VecDeque;
use std::sync::Arc;

use bevy_animation::graph::{AnimationGraph, AnimationGraphHandle, AnimationNodeIndex};
use bevy_animation::transition::AnimationTransitions;
use bevy_animation::{
    AnimatedBy, AnimationClip, AnimationPlayer, AnimationTargetId, RepeatAnimation,
};
use bevy_app::{AnimationSystems, App, PostUpdate};
use bevy_asset::{AssetId, Assets, Handle};
use bevy_camera::visibility::DynamicSkinnedMeshBounds;
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::{ChildOf, Children};
use bevy_ecs::lifecycle::Insert;
use bevy_ecs::name::Name;
use bevy_ecs::observer::On;
use bevy_ecs::prelude::{Commands, Component, Query, With, Without, World};
use bevy_ecs::query::{Changed, Or};
use bevy_ecs::reflect::ReflectComponent;
use bevy_ecs::resource::Resource;
use bevy_ecs::schedule::IntoScheduleConfigs;
use bevy_mesh::skinning::{SkinnedMesh, SkinnedMeshInverseBindposes};
use bevy_platform::collections::{HashMap, HashSet};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use crate::error::{AbyssError, AbyssResult};
use crate::hint::{AssetRef, Tooltip};

pub mod blend;
pub mod clip_file;
pub mod condition;
pub mod controller;
pub(crate) mod fields;
pub mod frames;
pub mod material;
pub mod root;
pub mod rotation;
#[cfg(feature = "editor")]
pub mod scene_pose;
pub mod states;
mod sync;
pub mod tracks;
pub(crate) mod values;
pub use sync::ClipMarkers;

/// Plays clips on what is under it; see the module's notes.
///
/// A model's prefab puts one on its root wherever the model has clips or a skin, and a script puts
/// one wherever else it wants clips played.
#[derive(Component, Reflect, Clone, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct Animator {
    /// How fast it plays every clip: 1 as they were made, 2 twice as fast, 0 held.
    pub speed: f32,
    /// The controller that says what it plays and when, by its file's identity: its first eight
    /// bytes and its last, as C#'s `PrefabRef` holds one. Both zero for none, a game's code
    /// playing its clips itself.
    #[reflect(@AssetRef("controller"))]
    #[reflect(@Tooltip("The animator controller that picks what it plays as the game runs."))]
    pub controller: [u64; 2],
    /// Whether it plays on real time rather than the game's: its clips go on while the game is
    /// held, as a menu's should; see the module's notes.
    #[reflect(@Tooltip(
        "Its clips play on real time: they go on while the game is paused, as a menu's should."
    ))]
    pub unscaled_time: bool,
    /// Whether its clips' root motion moves its entity: on, the entity goes where the clips' root
    /// bone went; off, as it starts, the motion is only worked out, for code to move the entity by;
    /// see [`root`].
    #[reflect(@Tooltip(
        "Its clips' root motion moves the entity: on, it goes where their root bone went; off, code reads the motion and moves it."
    ))]
    pub apply_root_motion: bool,
}

impl Default for Animator {
    fn default() -> Self {
        Self { speed: 1.0, controller: [0, 0], unscaled_time: false, apply_root_motion: false }
    }
}

/// What the engine keeps of an animator besides Bevy's player: the graph its clips are nodes of,
/// and the node each is, both ways. The engine's alone, so not reflected.
#[derive(Component, Debug, Default)]
pub(crate) struct Played {
    graph: Handle<AnimationGraph>,
    nodes: HashMap<AssetId<AnimationClip>, AnimationNodeIndex>,
    /// The node each clip is under each layer's node of a controller: its own, as layers lay
    /// their clips differently ([`states`]).
    layered: HashMap<(AnimationNodeIndex, AssetId<AnimationClip>), AnimationNodeIndex>,
    clips: HashMap<AnimationNodeIndex, u64>,
    /// Clips played to loop as their own setting says, before it was known.
    unsettled: HashSet<AnimationNodeIndex>,
    /// Everything under the animator Bevy animates, by its target and its own name: what a layer's
    /// mask is made of. Counted each time it is found again.
    targets: Vec<(AnimationTargetId, String)>,
    targets_found: u32,
    /// The path of names of everything under the animator, itself first as none, and their hash:
    /// the skeleton a clip of another model is fitted to ([`fit_clips`]).
    skeleton: Vec<Vec<String>>,
    skeleton_hash: u64,
    /// Whether a clip's root channel landed on a bone of its skeleton ([`fit_clips`]), so the
    /// animator's own entity is moved by no clip and stands where it was put.
    root_still: bool,
    /// What plays on it from code where no controller runs it: the actions it is, and its node.
    plain: Option<(Vec<u64>, AnimationNodeIndex)>,
    /// How each action played on it ended, the newest last; the oldest forgotten past
    /// [`ENDS_KEPT`].
    ended: VecDeque<(u64, ActionState)>,
}

/// How many actions' ends an animator keeps, for code waiting on them to read.
pub const ENDS_KEPT: usize = 64;

/// Notes on `played` that the actions `ids` ended as `how`.
pub(crate) fn note_ended(
    played: &mut Played,
    ids: impl IntoIterator<Item = u64>,
    how: ActionState,
) {
    for id in ids {
        if played.ended.len() == ENDS_KEPT {
            played.ended.pop_front();
        }
        played.ended.push_back((id, how));
    }
}

/// The clips played on an entity before it had an animator, played in order as one is added.
#[derive(Component, Debug, Clone, Default)]
pub(crate) struct PlayLater {
    plays: Vec<Later>,
}

/// One clip played on an entity before it had an animator.
#[derive(Debug, Clone)]
struct Later {
    id: u64,
    clip: Handle<AnimationClip>,
    fade: Duration,
    looped: Option<bool>,
    action: u64,
    on: ActionOn,
}

/// How a clip played from code - an action - is getting on, or how it ended. `#[repr(u32)]`,
/// mirrored in C#.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum ActionState {
    /// No action of the id is known: never played on the animator, forgotten, or let go of with the
    /// controller running it.
    #[default]
    Unknown = 0,
    /// It plays, or is about to.
    Playing = 1,
    /// It played to its end.
    Played = 2,
    /// It was stopped from code before its end.
    Stopped = 3,
    /// Another action took its place before its end.
    Replaced = 4,
    /// It never played: another of a higher priority played on its layer.
    Refused = 5,
}

/// Where a clip played from code plays on an animator a controller runs, and how much it matters:
/// the layer, by the key of its name ([`layer_key`]) - 0 for the first - and a priority. An action
/// on a layer is replaced only by one of a priority as high or higher; see [`states`].
#[derive(Debug, Clone, PartialEq, Eq, Default)]
pub struct ActionOn {
    /// The layer, by [`layer_key`] of its name; 0 for the first.
    pub layer: u64,
    /// How much it matters: one played while another of a higher one plays on its layer is
    /// refused.
    pub priority: i32,
    /// The clip relative to its first frame, which a layer that adds plays in its place; without
    /// it, such a layer plays the clip as it is.
    pub relative: Option<Handle<AnimationClip>>,
}

/// What a layer's name is known by from code: its FNV-1a hash over its UTF-8, 64 bits, never 0 -
/// so that a name crosses a command buffer as a number. C# makes the same.
pub fn layer_key(name: &str) -> u64 {
    let mut key: u64 = 0xcbf2_9ce4_8422_2325;
    for byte in name.bytes() {
        key ^= u64::from(byte);
        key = key.wrapping_mul(0x0100_0000_01b3);
    }
    if key == 0 { 1 } else { key }
}

/// The ids actions are given, one after another for the world: never 0.
#[derive(Resource, Debug, Default)]
pub(crate) struct ActionIds(u64);

fn next_action(world: &mut World) -> u64 {
    let mut ids = world.get_resource_or_init::<ActionIds>();
    ids.0 += 1;
    ids.0
}

/// Whether each clip that has landed loops when nothing says otherwise, as its model's import says,
/// by its asset; written by the registry as a clip lands (`crate::asset::clips`).
#[derive(Resource, Debug, Default)]
pub(crate) struct ClipLoops(pub(crate) HashMap<AssetId<AnimationClip>, bool>);

/// An animator whose targets are to be found again: something under it was named, renamed, put
/// under it or given a mesh with a skin.
#[derive(Component, Debug, Default)]
pub(crate) struct Retarget;

/// A mesh drawn with a skin whose joints are not bound yet: what its import says of the skin.
#[derive(Component, Debug, Clone)]
pub(crate) struct SkinPending {
    pub(crate) skin: Arc<SkinBinding>,
    /// Whether a joint that could not be found has been said in the log, so it is said once.
    pub(crate) said: bool,
}

/// A skin as it is bound: its joints by their names from the animator, and the inverse bind
/// matrices Bevy draws it with.
#[derive(Debug)]
pub(crate) struct SkinBinding {
    pub(crate) joints: Vec<Vec<String>>,
    pub(crate) bindposes: Handle<SkinnedMeshInverseBindposes>,
    /// As many matrices that move nothing, which [`still`] draws it with until it is bound.
    pub(crate) unmoved: Handle<SkinnedMeshInverseBindposes>,
}

/// The skin `entity`, drawn with a skinned mesh not bound yet, is drawn still with: each joint the
/// entity itself, bound where it stands, so the mesh is where its own transform puts it. See the
/// module's notes.
pub(crate) fn still(entity: Entity, skin: &SkinBinding) -> SkinnedMesh {
    SkinnedMesh { inverse_bindposes: skin.unmoved.clone(), joints: vec![entity; skin.joints.len()] }
}

/// One clip an animator is playing, as a script and the inspector read it. `#[repr(C)]`, 24 bytes,
/// mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct ClipState {
    /// The clip, by the id it was played with.
    pub clip: u64,
    /// How far into it it is, in seconds, within one time round.
    pub time: f32,
    /// How long it is, in seconds; zero until it has landed.
    pub duration: f32,
    /// How much of what is drawn it is: 1 alone, less while it is faded in or out.
    pub weight: f32,
    /// [`ClipState::MAIN`], [`ClipState::LOOPS`] and [`ClipState::FINISHED`].
    pub flags: u32,
}

/// One event a clip fired on an animator as it passed it, as a game reads it: the animator, the
/// clip by its id, which of the clip's events, when it is on the clip, and how much of what is
/// drawn the clip was. See [`ClipEvents`].
#[repr(C)]
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct FiredEvent {
    /// The animator, as [`Entity::to_bits`] packs it.
    pub animator: u64,
    /// The clip, by the id it was loaded with.
    pub clip: u64,
    /// Its time on the clip, in seconds.
    pub time: f32,
    /// How much of what is drawn the clip was: 1 alone.
    pub weight: f32,
    /// Which of the clip's events, in the order of their times.
    pub index: u32,
    /// Nothing; the layout's padding, written as zero.
    pub reserved: u32,
}

/// The events clips fired on the last frame, for a game's systems to read until the next.
///
/// # Once, during a fade
///
/// Bevy fires every playing clip's events as each passes them, with the clip's weight
/// (bevy_animation 0.20.1, `src/lib.rs:1005-1043`); a paused clip fires none, so an editor's
/// preview never does. Of the clips an animator plays at once, only the one drawn most fires here:
/// a footstep that Walk and Run both have, as one fades into the other, is heard once.
#[derive(Resource, Debug, Default)]
pub struct ClipEvents {
    pending: Vec<FiredEvent>,
    fired: Vec<FiredEvent>,
}

impl ClipEvents {
    /// The events the last frame fired, in the order they fired.
    pub fn fired(&self) -> &[FiredEvent] {
        &self.fired
    }
}

/// Gives `clip`, the clip id `id` names, a Bevy event for each of `events`, which puts it among the
/// frame's [`ClipEvents`] as the clip passes it.
pub(crate) fn add_events(
    clip: &mut AnimationClip,
    id: u64,
    events: &[crate::model::animation::ClipEvent],
) {
    for (index, event) in events.iter().enumerate() {
        let index = index as u32;
        clip.add_event_fn(event.time, move |commands, animator, time, weight| {
            commands.queue(move |world: &mut World| {
                world.get_resource_or_init::<ClipEvents>().pending.push(FiredEvent {
                    animator: animator.to_bits(),
                    clip: id,
                    time,
                    weight,
                    index,
                    reserved: 0,
                });
            });
        });
    }
}

/// The paths of names each clip's channels move, by the clip's asset, with the clip's name, as its
/// model's import made them: what fits a clip to a skeleton whose paths are named otherwise; see
/// [`fit_clips`].
#[derive(Resource, Debug, Default)]
pub(crate) struct ClipPaths(pub(crate) HashMap<AssetId<AnimationClip>, Arc<ClipChannels>>);

/// One clip's name and the paths its channels move.
#[derive(Debug)]
pub(crate) struct ClipChannels {
    pub(crate) name: String,
    pub(crate) paths: Vec<Vec<String>>,
    /// The top node its file folded into the model's root, by which its root's channel lands.
    pub(crate) top: Option<String>,
}

/// The skeletons each clip has been fitted to, by the clip's asset and each skeleton's hash;
/// forgotten as the clip lands again, its curves made again.
#[derive(Resource, Debug, Default)]
pub(crate) struct ClipFits(pub(crate) HashMap<AssetId<AnimationClip>, HashSet<u64>>);

/// The fields each clip's curves write, by the clip's asset, as its model's import made them; see
/// [`apply_curves`].
#[derive(Resource, Debug, Default)]
pub struct ClipCurves(
    pub(crate) HashMap<AssetId<AnimationClip>, Arc<[crate::model::animation::ClipCurve]>>,
);

/// The components a curve can name - those declared from C#, with a field table - by their names:
/// the component and its fields. Kept as the world registers them, so a game's scripts built again
/// name the newest.
///
/// **A game's component is named in full**, `Abyss.Orbit.Wobble`, so a path to its field has dots
/// in its component's name as well as after it: a path is read as the longest name before a dot
/// that names a component ([`split`](Self::split)).
///
/// **And which of its fields are turns** ([`rotation`]), by the component's name: a quaternion's
/// four numbers are kept as any struct's are, `Aim.X` to `Aim.W`, and only the game knows they are
/// one.
#[derive(Resource, Debug, Default)]
pub struct CurveTargets(pub(crate) HashMap<String, CurveTarget>, HashMap<String, Arc<[String]>>);

impl CurveTargets {
    /// Says which fields of the component `name` are turns: each the name its four numbers are
    /// under, `Aim`; none, for one with no turn.
    pub(crate) fn set_turns(&mut self, name: &str, turns: Arc<[String]>) {
        if turns.is_empty() {
            self.1.remove(name);
        } else {
            self.1.insert(name.to_owned(), turns);
        }
    }

    /// The game's turn a curve's field is an angle of, and its axis: `Acme.Game.Gait.Aim.Y` is
    /// about Y of `Acme.Game.Gait.Aim`, where `Aim` is one of the component's turns; none for any
    /// other field, a turn's `W` among them.
    pub(crate) fn angle_of(&self, field: &str) -> Option<(String, usize)> {
        let (component, path) = self.split(field)?;
        let (turn, axis) = path.rsplit_once('.')?;
        let axis = match axis {
            "X" => 0,
            "Y" => 1,
            "Z" => 2,
            _ => return None,
        };
        self.1
            .get(component)?
            .iter()
            .any(|named| named == turn)
            .then(|| (format!("{component}.{turn}"), axis))
    }

    /// Where a game's turn, `Acme.Game.Gait.Aim`, is kept: its component, and where in it its four
    /// numbers start, X, Y, Z and W, each a 32-bit float; none for a turn the game did not say.
    pub(crate) fn turn_slots(
        &self,
        turn: &str,
    ) -> Option<(bevy_ecs::component::ComponentId, [usize; 4])> {
        let (component, name) = self.split(turn)?;
        if !self.1.get(component)?.iter().any(|named| named == name) {
            return None;
        }
        let (id, table) = self.get(component)?;
        let at = |axis: &str| {
            let wanted = format!("{name}.{axis}");
            table
                .iter()
                .find(|described| {
                    described.name.to_bytes() == wanted.as_bytes()
                        && described.kind == crate::layout::FieldKind::F32
                        && described.count == 1
                })
                .map(|described| described.offset as usize)
        };
        Some((*id, [at("X")?, at("Y")?, at("Z")?, at("W")?]))
    }

    /// Says `name` is the component `target` is.
    pub(crate) fn insert(&mut self, name: String, target: CurveTarget) {
        self.0.insert(name, target);
    }

    /// The component `name` names.
    pub(crate) fn get(&self, name: &str) -> Option<&CurveTarget> {
        self.0.get(name)
    }

    /// The component a path to a field names and the field's path in it - for
    /// `Abyss.Orbit.Wobble.Offset.X`, `Abyss.Orbit.Wobble` and `Offset.X` - by the longest name
    /// before a dot that names one; `None` where none does.
    pub(crate) fn split<'a>(&self, path: &'a str) -> Option<(&'a str, &'a str)> {
        let mut before = path.len();
        while let Some(dot) = path[..before].rfind('.') {
            if self.get(&path[..dot]).is_some() {
                return Some((&path[..dot], &path[dot + 1..]));
            }
            before = dot;
        }
        None
    }

    /// Keeps the components `keep` says, and the turns of those it keeps.
    pub(crate) fn retain(&mut self, keep: impl FnMut(&String, &mut CurveTarget) -> bool) {
        self.0.retain(keep);
        let kept = &self.0;
        self.1.retain(|name, _| kept.contains_key(name));
    }
}

/// A component a curve can name, and its field table.
pub(crate) type CurveTarget =
    (bevy_ecs::component::ComponentId, Arc<[crate::layout::FieldDescriptor]>);

/// What curves wrote into Bevy's values, and what was there underneath, by what they wrote on and
/// where; and where each field a curve names is, found once ([`values`]).
#[derive(Resource, Default)]
pub(crate) struct CurvesHeld {
    held: HashMap<(Entity, String), Underneath>,
    places: HashMap<String, values::Place>,
    /// Each game's turn the clips write, by what it is on and the turn: as the clip first found it,
    /// whose angles fill an axis no curve keys. Let go of, unwritten, as no clip writes it any
    /// more.
    turns: HashMap<(Entity, String), bevy_math::Quat>,
}

impl CurvesHeld {
    /// Where `field` is, found once and kept; none for a field no value of Bevy's is at.
    fn place(&mut self, world: &World, field: &str) -> Option<values::Place> {
        if let Some(place) = self.places.get(field) {
            return Some(place.clone());
        }
        let place = values::find(world, field).ok()?;
        self.places.insert(field.to_owned(), place.clone());
        Some(place)
    }

    /// Notes what is underneath the value at `place` on `target`, as the frame's first curve to
    /// write it finds `current` there: what was there as it was first written, or what something
    /// else has written since the clip last did. A color's parts share one. Gives its key.
    fn underneath(
        &mut self,
        touched: &mut HashSet<(Entity, String)>,
        target: Entity,
        place: &values::Place,
        current: values::Held,
    ) -> (Entity, String) {
        let key = (target, place.key.clone());
        if touched.insert(key.clone()) {
            match self.held.get_mut(&key) {
                Some(kept) => {
                    if kept.written != current {
                        kept.under = current;
                    }
                    kept.applied.clear();
                }
                None => {
                    self.held.insert(
                        key.clone(),
                        Underneath {
                            place: place.clone(),
                            written: current,
                            under: current,
                            applied: Vec::new(),
                        },
                    );
                }
            }
        }
        key
    }
}

/// A value a curve wrote: where it is, what the curve wrote, what is underneath it, and what the
/// frame's curves wrote into it - a color's parts each.
struct Underneath {
    place: values::Place,
    written: values::Held,
    under: values::Held,
    applied: Vec<Applied>,
}

/// What a frame's curves wrote into a value, to write again over what wrote after them: a number
/// into its place, as a color's part is. Read again only over a stylesheet's, which a game built
/// without the interface has none of ([`hold_curves`]).
#[cfg_attr(
    not(feature = "ui"),
    allow(dead_code, reason = "written again over a stylesheet, which only the interface has")
)]
struct Applied(values::Place, f32, crate::model::animation::LengthUnit);

/// One curve's value this frame: what it writes on, as its animator and the path down from it, the
/// field, the unit of a length, and the value.
type CurveWrite = (Entity, Vec<String>, String, crate::model::animation::LengthUnit, f32);

/// A clip's angles of one turn this frame: what it turns, as the path down from the animator, which
/// turn there - a transform's rotation or a game's - and each angle a curve keys, about X, Y and Z.
type SaidAngles<'a> = (&'a [String], Cow<'static, str>, [Option<f32>; 3]);

/// One object's turns this frame: what it turns, as its animator and the path down from it, the
/// turn there - a transform's rotation, or a game's ([`rotation::ROTATION`], [`CurveTargets`]) -
/// and each clip's turn with the clip's weight.
struct TurnWrite {
    animator: Entity,
    path: Vec<String>,
    field: String,
    turns: Vec<(rotation::Turn, f32)>,
}

impl TurnWrite {
    /// The rotation it makes over `under`, the rotation underneath: each clip's turn over it,
    /// mixed by their weights; none where no clip weighs anything.
    fn over(&self, under: bevy_math::Quat) -> Option<bevy_math::Quat> {
        let rotations: Vec<(bevy_math::Quat, f32)> =
            self.turns.iter().map(|&(turn, weight)| (turn.over(under), weight)).collect();
        rotation::blend(&rotations)
    }
}

/// Writes each curve of the clips an animator plays into the field it names, on the animator or on
/// what is under it its path names: its value at the clip's time, and while clips fade, the values
/// of those with a curve for the field weighed by how much of what is drawn each is. What the path
/// names nothing under the animator, a field what it names does not carry, and a component the
/// world does not describe, are left alone. One of Bevy's values no clip writes any more goes back,
/// as a value of a material's does; see the module's notes and [`material`].
fn apply_curves(world: &mut World) {
    let (writes, turns) = curve_writes(world);
    // Inited by the plugin that adds this system, so they are always there.
    let Some(mut held) = world.remove_resource::<CurvesHeld>() else {
        return;
    };
    let Some(mut materials) = world.remove_resource::<material::ClipMaterials>() else {
        world.insert_resource(held);
        return;
    };
    if writes.is_empty()
        && turns.is_empty()
        && held.held.is_empty()
        && held.turns.is_empty()
        && materials.is_idle()
    {
        world.insert_resource(held);
        world.insert_resource(materials);
        return;
    }

    let mut touched: HashSet<(Entity, String)> = HashSet::default();
    let mut keyed: HashSet<(Entity, String)> = HashSet::default();
    for (animator, path, field, unit, value) in writes {
        let Some(target) = under(world, animator, &path) else {
            continue;
        };

        // A blend shape's weight, by its name on the mesh there: left as the clip leaves it.
        if crate::shapes::write_curve(world, target, &field, value) {
            continue;
        }

        // A value of the material it is drawn with, into a copy of its own.
        if let Some((name, part)) = material::split(&field) {
            materials.write(world, &mut keyed, target, name, part, value);
            continue;
        }

        // A game's own component, by its field table: left as the clip leaves it.
        if world
            .get_resource::<CurveTargets>()
            .is_some_and(|targets| targets.split(&field).is_some())
        {
            write_field(world, target, &field, value);
            continue;
        }

        let Some(place) = held.place(world, &field) else {
            continue;
        };
        // A rotation is written whole, by the turns below.
        if place.leaf == values::Leaf::Turn {
            continue;
        }
        let Some(current) = place.read(world, target) else {
            continue;
        };
        // A transform's part is held whatever moves it, a track or a value: here only written.
        if tracks::Part::of_field(&field).is_some() {
            let now = place.with(current, value, unit);
            if now != current {
                place.write(world, target, now);
            }
            continue;
        }
        let key = held.underneath(&mut touched, target, &place, current);

        let now = place.with(current, value, unit);
        if now != current {
            place.write(world, target, now);
        }
        let written = place.read(world, target).unwrap_or(now);
        if let Some(kept) = held.held.get_mut(&key) {
            kept.written = written;
            kept.applied.push(Applied(place, value, unit));
        }
    }

    // Each object's turns, made over the rotation underneath: an axis no clip keys is its. A game's
    // over its turn as the clip first found it, left as the clip leaves it.
    let mut turned: HashSet<(Entity, String)> = HashSet::default();
    for turn in turns {
        let Some(target) = under(world, turn.animator, &turn.path) else {
            continue;
        };
        if turn.field != rotation::ROTATION {
            let Some(now) = game_turn(world, target, &turn.field) else {
                continue;
            };
            let key = (target, turn.field.clone());
            let beneath = *held.turns.entry(key.clone()).or_insert(now);
            turned.insert(key);
            if let Some(rotation) = turn.over(beneath) {
                put_game_turn(world, target, &turn.field, rotation);
            }
            continue;
        }
        let Some(place) = held.place(world, rotation::ROTATION) else {
            continue;
        };
        let Some(values::Held::Turn(current)) = place.read(world, target) else {
            continue;
        };
        let beneath = match tracks::beneath(
            world,
            turn.animator,
            target,
            tracks::Part::Rotation,
            tracks::Held::Turn(current),
        ) {
            tracks::Held::Turn(beneath) => beneath,
            tracks::Held::Vector(_) => current,
        };
        let Some(rotation) = turn.over(beneath) else {
            continue;
        };
        if rotation != current {
            place.write(world, target, values::Held::Turn(rotation));
        }
    }

    // What no clip wrote this frame goes back, unless something else wrote it after the clip did.
    let released: Vec<(Entity, String)> =
        held.held.keys().filter(|key| !touched.contains(*key)).cloned().collect();
    for key in released {
        let Some(kept) = held.held.remove(&key) else {
            continue;
        };
        if kept.place.read(world, key.0) == Some(kept.written) && kept.under != kept.written {
            kept.place.write(world, key.0, kept.under);
        }
    }
    held.turns.retain(|key, _| turned.contains(key));
    materials.release(world, &keyed);
    world.insert_resource(held);
    world.insert_resource(materials);
}

/// A game's turn, `Acme.Game.Gait.Aim`, as `entity` holds it: its four numbers, X, Y, Z and W; none
/// where the game said no such turn, or the entity does not carry its component.
pub(crate) fn game_turn(world: &World, entity: Entity, turn: &str) -> Option<bevy_math::Quat> {
    let (id, slots) = world.get_resource::<CurveTargets>()?.turn_slots(turn)?;
    let component = world.get_entity(entity).ok()?.get_by_id(id).ok()?;
    // SAFETY: the field table was checked against the component's size when it was registered
    // (`crate::layout::validate_fields`), and each slot is one of its 32-bit floats; a read
    // unaligned is a read at any offset.
    let part =
        |at: usize| unsafe { component.byte_add(at).as_ptr().cast::<f32>().read_unaligned() };
    Some(bevy_math::Quat::from_xyzw(part(slots[0]), part(slots[1]), part(slots[2]), part(slots[3])))
}

/// Writes `rotation` into a game's turn, `Acme.Game.Gait.Aim`, on `entity`: its four numbers.
pub(crate) fn put_game_turn(
    world: &mut World,
    entity: Entity,
    turn: &str,
    rotation: bevy_math::Quat,
) {
    let Some((id, slots)) =
        world.get_resource::<CurveTargets>().and_then(|targets| targets.turn_slots(turn))
    else {
        return;
    };
    let Ok(mut held) = world.get_entity_mut(entity) else {
        return;
    };
    let Ok(mut component) = held.get_mut_by_id(id) else {
        return;
    };
    for (at, part) in slots.into_iter().zip(rotation.to_array()) {
        // SAFETY: as in `game_turn`, each slot is one of the component's 32-bit floats; a write
        // unaligned is a write at any offset.
        unsafe { component.as_mut().byte_add(at).as_ptr().cast::<f32>().write_unaligned(part) };
    }
}

/// Writes again what the frame's curves wrote into Bevy's values where something wrote over it
/// since - a UI document's stylesheets, once they have written theirs - keeping that as what is
/// underneath; see the module's notes. The interface installs it, after its stylesheets.
#[cfg_attr(
    not(feature = "ui"),
    allow(dead_code, reason = "written again over a stylesheet, which only the interface has")
)]
pub(crate) fn hold_curves(world: &mut World) {
    let Some(mut held) = world.remove_resource::<CurvesHeld>() else {
        return;
    };
    for ((entity, _), kept) in &mut held.held {
        let Some(current) = kept.place.read(world, *entity) else {
            continue;
        };
        if current == kept.written || kept.applied.is_empty() {
            continue;
        }
        kept.under = current;
        let now = kept
            .applied
            .iter()
            .fold(current, |now, Applied(place, value, unit)| place.with(now, *value, *unit));
        kept.place.write(world, *entity, now);
        kept.written = kept.place.read(world, *entity).unwrap_or(now);
    }
    world.insert_resource(held);
}

/// What each animator's clips' curves say this frame: a write for each field and what it writes on,
/// and each object's turns, its clips' angles and orientations, to be made rotations as one.
fn curve_writes(world: &mut World) -> (Vec<CurveWrite>, Vec<TurnWrite>) {
    let mut animators = world.query::<(Entity, &AnimationPlayer, &AnimationGraphHandle)>();
    let (Some(curves), Some(orientations), Some(graphs)) = (
        world.get_resource::<ClipCurves>(),
        world.get_resource::<rotation::ClipOrientations>(),
        world.get_resource::<Assets<AnimationGraph>>(),
    ) else {
        return (Vec::new(), Vec::new());
    };
    let moves = world.get_resource::<tracks::ClipMoves>();
    if curves.0.is_empty() && orientations.0.is_empty() {
        return (Vec::new(), Vec::new());
    }
    let targets = world.get_resource::<CurveTargets>();

    let mut writes = Vec::new();
    let mut turns: Vec<TurnWrite> = Vec::new();
    for (animator, player, graph) in animators.iter(world) {
        let Some(graph) = graphs.get(graph) else {
            continue;
        };
        let mut sums: Vec<(&crate::model::animation::ClipCurve, f32, f32)> = Vec::new();
        let its_turns = turns.len();
        for (&node, playing) in player.playing_animations() {
            let weight = playing.weight();
            let clip = match graph.get(node).map(|node| &node.node_type) {
                Some(bevy_animation::graph::AnimationNodeType::Clip(clip)) => clip,
                _ => continue,
            };
            if weight <= 0.0 {
                continue;
            }
            let time = playing.seek_time();

            // A rotation's angles are gathered by what they turn and which turn there, to be made
            // one rotation: a transform's, or a game's.
            let mut angles: Vec<SaidAngles<'_>> = Vec::new();
            for curve in curves.0.get(&clip.id()).iter().flat_map(|on| on.iter()) {
                let value = curve.sample(time);
                let angle = rotation::angle_axis(&curve.field)
                    .map(|axis| (Cow::Borrowed(rotation::ROTATION), axis))
                    .or_else(|| {
                        let (turn, axis) = targets?.angle_of(&curve.field)?;
                        Some((Cow::Owned(turn), axis))
                    });
                if let Some((turned, axis)) = angle {
                    match angles
                        .iter_mut()
                        .find(|(path, field, _)| *path == curve.path.as_slice() && *field == turned)
                    {
                        Some((_, _, said)) => said[axis] = Some(value),
                        None => {
                            let mut said = [None; 3];
                            said[axis] = Some(value);
                            angles.push((&curve.path, turned, said));
                        }
                    }
                    continue;
                }
                let same = |other: &&crate::model::animation::ClipCurve| {
                    other.path == curve.path
                        && other.field == curve.field
                        && other.unit == curve.unit
                };
                match sums.iter_mut().find(|(other, ..)| same(other)) {
                    Some((_, sum, weighed)) => {
                        *sum += value * weight;
                        *weighed += weight;
                    }
                    None => sums.push((curve, value * weight, weight)),
                }
            }

            let tracks = orientations.0.get(&clip.id());
            let mut turn = |path: &[String], field: &str, turn: rotation::Turn| match turns
                [its_turns..]
                .iter_mut()
                .find(|write| write.path == path && write.field == field)
            {
                Some(write) => write.turns.push((turn, weight)),
                None => turns.push(TurnWrite {
                    animator,
                    path: path.to_vec(),
                    field: field.to_owned(),
                    turns: vec![(turn, weight)],
                }),
            };
            for track in tracks.iter().flat_map(|tracks| tracks.iter()) {
                turn(&track.path, track.turned(), rotation::Turn::Whole(track.sample(time)));
            }
            for (path, field, said) in angles {
                // Where a clip has both for one turn, its orientations are what it turns by.
                if !tracks.is_some_and(|tracks| {
                    tracks.iter().any(|track| track.path == path && track.turned() == field)
                }) {
                    turn(path, &field, rotation::Turn::Angles(said));
                }
            }
        }

        // A track moving what another clip writes as a value is weighed in with it, as a value.
        if !sums.is_empty() || turns.len() > its_turns {
            for (&node, playing) in player.playing_animations() {
                let weight = playing.weight();
                let Some(bevy_animation::graph::AnimationNodeType::Clip(clip)) =
                    graph.get(node).map(|node| &node.node_type)
                else {
                    continue;
                };
                let Some(moved) = moves.and_then(|moves| moves.0.get(&clip.id())) else {
                    continue;
                };
                if weight <= 0.0 {
                    continue;
                }
                let time = playing.seek_time();
                for track in &moved.tracks {
                    tracks::weigh_in(track, time, weight, &mut sums, &mut turns[its_turns..]);
                }
            }
        }
        writes.extend(sums.into_iter().map(|(curve, sum, weighed)| {
            (animator, curve.path.clone(), curve.field.clone(), curve.unit, sum / weighed)
        }));
    }
    (writes, turns)
}

/// What is under `animator` by the names in `path`, down from it; the animator itself for none.
pub(crate) fn under(world: &World, animator: Entity, path: &[String]) -> Option<Entity> {
    let mut at = animator;
    for name in path {
        at = *world
            .get::<Children>(at)?
            .iter()
            .find(|&&child| world.get::<Name>(child).is_some_and(|named| named.as_str() == name))?;
    }
    world.get_entity(at).ok().map(|_| at)
}

/// Moves the clips of each animator on Unscaled Time on by what real time gave the frame beyond the
/// game's clock - all of it while the game is held - and its fades with them, as Bevy moved them
/// by the game's; see the module's notes.
fn unscaled(world: &mut World) {
    let (Some(real), Some(game)) = (
        world.get_resource::<bevy_time::Time<bevy_time::Real>>(),
        world.get_resource::<bevy_time::Time>(),
    ) else {
        return;
    };
    let extra = real.delta_secs() - game.delta_secs();
    if extra.abs() < 1e-6 {
        return;
    }

    let mut animators = world.query::<(
        &Animator,
        &mut AnimationPlayer,
        &AnimationGraphHandle,
        Option<&mut AnimationTransitions>,
    )>();
    let mut players = world.query::<(Entity, &Animator, &AnimationPlayer, &AnimationGraphHandle)>();
    let durations: Vec<(Entity, Vec<(AnimationNodeIndex, f32)>)> = {
        let (Some(clips), Some(graphs)) = (
            world.get_resource::<Assets<AnimationClip>>(),
            world.get_resource::<Assets<AnimationGraph>>(),
        ) else {
            return;
        };
        let mut found = Vec::new();
        for (entity, animator, player, graph) in players.iter(world) {
            if !animator.unscaled_time {
                continue;
            }
            let Some(graph) = graphs.get(graph) else {
                continue;
            };
            let lengths = player
                .playing_animations()
                .filter_map(|(&node, _)| match &graph.get(node)?.node_type {
                    bevy_animation::graph::AnimationNodeType::Clip(clip) => {
                        clips.get(clip).map(|clip| (node, clip.duration()))
                    }
                    _ => None,
                })
                .collect();
            found.push((entity, lengths));
        }
        found
    };

    for (entity, lengths) in durations {
        let Ok((_, mut player, _, transitions)) = animators.get_mut(world, entity) else {
            continue;
        };
        if let Some(mut transitions) = transitions {
            fade_by(&mut transitions, &mut player, extra);
        }
        for (node, duration) in lengths {
            if let Some(playing) = player.animation_mut(node) {
                advance_by(playing, extra, duration);
            }
        }
    }
}

/// Moves a clip on by `delta` seconds of its animator's time, as Bevy moves one on each frame
/// (bevy_animation 0.20.1, `src/lib.rs:576-609`), leaving where it was at the frame's start as Bevy
/// left it, so the events between are still fired. Bevy keeps what this moves to itself; it is
/// reached by the names its reflection gives.
fn advance_by(playing: &mut bevy_animation::ActiveAnimation, delta: f32, duration: f32) {
    use bevy_reflect::{PartialReflect, ReflectMut, structs::Struct};

    if playing.is_paused() || playing.is_finished() || duration <= 0.0 {
        return;
    }
    let speed = playing.speed();
    let repeat = playing.repeat_mode();
    let ReflectMut::Struct(fields) = playing.reflect_mut() else {
        return;
    };
    let number = |fields: &dyn Struct, name: &str| {
        fields.field(name).and_then(|field| field.try_downcast_ref::<f32>()).copied()
    };
    let (Some(mut elapsed), Some(mut seek), Some(mut completions)) = (
        number(fields, "elapsed"),
        number(fields, "seek_time"),
        fields.field("completions").and_then(|field| field.try_downcast_ref::<u32>()).copied(),
    ) else {
        return;
    };

    elapsed += delta;
    seek += delta * speed;
    let mut completed = false;
    if (speed > 0.0 && seek >= duration) || (speed < 0.0 && seek < 0.0) {
        completed = true;
        completions += 1;
    }
    let finished = match repeat {
        RepeatAnimation::Forever => false,
        RepeatAnimation::Never => completions >= 1,
        RepeatAnimation::Count(times) => completions >= times,
    };
    if !finished {
        if seek >= duration {
            seek %= duration;
        }
        if seek < 0.0 {
            seek += duration;
        }
    }

    let mut set = |name: &str, value: &dyn bevy_reflect::PartialReflect| {
        if let Some(field) = fields.field_mut(name) {
            let _ = field.try_apply(value);
        }
    };
    set("elapsed", &elapsed);
    set("seek_time", &seek);
    set("completions", &completions);
    if completed {
        set("just_completed", &true);
    }
}

/// Moves an animator's fades on by `delta` seconds, as Bevy's transitions move on each frame
/// (bevy_animation 0.20.1, `src/transition.rs:111-142`): each clip faded out declines by its rate,
/// the newest first taking what weight it has, the clip played last the rest.
fn fade_by(transitions: &mut AnimationTransitions, player: &mut AnimationPlayer, delta: f32) {
    use bevy_reflect::{PartialReflect, ReflectMut};

    let main = transitions.get_main_animation();
    let ReflectMut::Struct(fields) = transitions.reflect_mut() else {
        return;
    };
    let Some(ReflectMut::List(list)) =
        fields.field_mut("transitions").map(|list| list.reflect_mut())
    else {
        return;
    };

    let mut remaining = 1.0;
    for at in (0..list.len()).rev() {
        let Some(ReflectMut::Struct(fading)) = list.get_mut(at).map(|item| item.reflect_mut())
        else {
            continue;
        };
        let decline = fading
            .field("weight_decline_per_sec")
            .and_then(|field| field.try_downcast_ref::<f32>())
            .copied()
            .unwrap_or(0.0);
        let Some(animation) = fading
            .field("animation")
            .and_then(|field| field.try_downcast_ref::<AnimationNodeIndex>())
            .copied()
        else {
            continue;
        };
        let Some(weight) =
            fading.field_mut("current_weight").and_then(|field| field.try_downcast_mut::<f32>())
        else {
            continue;
        };
        *weight = (*weight - decline * delta).clamp(0.0, 1.0);
        let weight = *weight;
        if let Some(playing) = player.animation_mut(animation) {
            let drawn = weight * remaining;
            playing.set_weight(drawn);
            remaining -= drawn;
        }
    }
    if let Some(playing) = main.and_then(|main| player.animation_mut(main)) {
        playing.set_weight(remaining);
    }
}

/// Writes `value` into the field `field` - `Component.Field` - of `entity`, as the field's kind
/// holds it: a whole number rounded, and a flag on from a half; nothing where either is not there.
pub(crate) fn write_field(world: &mut World, entity: Entity, field: &str, value: f32) {
    use crate::layout::FieldKind;

    let target = world.get_resource::<CurveTargets>().and_then(|targets| {
        let (component, name) = targets.split(field)?;
        let (id, table) = targets.get(component)?;
        let found = table.iter().find(|described| {
            described.name.to_bytes() == name.as_bytes() && described.count >= 1
        })?;
        Some((*id, found.offset as usize, found.kind))
    });
    let Some((id, offset, kind)) = target else {
        return;
    };
    let Ok(mut held) = world.get_entity_mut(entity) else {
        return;
    };
    let Ok(mut component) = held.get_mut_by_id(id) else {
        return;
    };

    // SAFETY: the field table was checked against the component's size when it was registered
    // (`crate::layout::validate_fields`), so the field's bytes are inside the component; a write
    // unaligned is a write at any offset.
    unsafe {
        let at = component.as_mut().byte_add(offset).as_ptr();
        match kind {
            FieldKind::F32 => at.cast::<f32>().write_unaligned(value),
            FieldKind::F64 => at.cast::<f64>().write_unaligned(f64::from(value)),
            FieldKind::I32 => at.cast::<i32>().write_unaligned(value.round() as i32),
            FieldKind::U32 => at.cast::<u32>().write_unaligned(value.round().max(0.0) as u32),
            FieldKind::I64 => at.cast::<i64>().write_unaligned(value.round() as i64),
            FieldKind::U64 => at.cast::<u64>().write_unaligned(value.round().max(0.0) as u64),
            FieldKind::U8 => at.write(value.round().clamp(0.0, 255.0) as u8),
            FieldKind::I8 => at.cast::<i8>().write(value.round() as i8),
            FieldKind::I16 => at.cast::<i16>().write_unaligned(value.round() as i16),
            FieldKind::U16 => at.cast::<u16>().write_unaligned(value.round().max(0.0) as u16),
            FieldKind::Bool => at.write(u8::from(value >= 0.5)),
            // Never written; and a curve only keys a C# component's fields, which hold none. A
            // text is no number.
            FieldKind::Entity | FieldKind::Text => {}
        }
    }
}

/// Keeps the events of the clip drawn most on each animator as the frame's; see [`ClipEvents`].
fn settle_events(
    mut events: bevy_ecs::system::ResMut<ClipEvents>,
    players: Query<&AnimationPlayer>,
) {
    let ClipEvents { pending, fired } = &mut *events;
    fired.clear();
    for event in pending.drain(..) {
        let heaviest = Entity::try_from_bits(event.animator)
            .and_then(|animator| players.get(animator).ok())
            .map(|player| {
                player.playing_animations().map(|(_, playing)| playing.weight()).fold(0.0, f32::max)
            });
        if heaviest.is_none_or(|heaviest| event.weight >= heaviest - 1e-4) {
            fired.push(event);
        }
    }
}

impl ClipState {
    /// The clip last played, which the others are fading out from.
    pub const MAIN: u32 = 1;
    /// It loops.
    pub const LOOPS: u32 = 2;
    /// It played once and is done.
    pub const FINISHED: u32 = 4;
}

/// What the engine does once Bevy's animation has run: the frame's events kept, the curves'
/// fields written and each animator's entity moved by its root motion. What reads a posed model
/// goes after it.
#[derive(bevy_ecs::schedule::SystemSet, Debug, Clone, PartialEq, Eq, Hash)]
pub struct AnimatorsSettled;

/// What the engine does before Bevy's animation runs: each animator's graph, its controller's
/// states and the clips fitted to its skeleton. What hands Bevy's animation more to play on goes
/// after it.
#[derive(bevy_ecs::schedule::SystemSet, Debug, Clone, PartialEq, Eq, Hash)]
pub struct AnimatorsPrepared;

/// Installs Bevy's animation and the engine's animators into `app`, with Bevy's clock if it has
/// none. Safe to call more than once.
pub fn install(app: &mut App) {
    if app.is_plugin_added::<bevy_animation::AnimationPlugin>() {
        return;
    }

    // Bevy's animation moves on by its clock (bevy_animation 0.20.1, `src/lib.rs:1048-1054`), which
    // a world with no renderer has not had; see `crate::render::enable_assets`.
    if !app.is_plugin_added::<bevy_time::TimePlugin>() {
        app.add_plugins(bevy_time::TimePlugin);
    }

    app.add_plugins(bevy_animation::AnimationPlugin);
    app.register_type::<Animator>();
    app.init_resource::<ClipLoops>();
    app.init_resource::<ClipEvents>();
    app.init_resource::<ActionIds>();
    app.init_resource::<ClipCurves>();
    app.init_resource::<rotation::ClipOrientations>();
    app.init_resource::<tracks::ClipMoves>();
    app.init_resource::<tracks::MovesHeld>();
    app.init_resource::<CurvesHeld>();
    app.init_resource::<material::ClipMaterials>();
    app.init_resource::<CurveTargets>();
    app.init_resource::<ClipMarkers>();
    app.init_resource::<ClipPaths>();
    app.init_resource::<ClipFits>();
    app.init_resource::<frames::ClipFrames>();
    app.init_resource::<root::ClipRoots>();
    app.init_resource::<root::RootMotionClaims>();
    app.init_resource::<states::Controllers>();
    app.add_systems(
        PostUpdate,
        // Root motion once Bevy has moved the clips on, and before where everything is is worked
        // out from it. The curves before the frame's asset events are sent, so a material they
        // change is drawn so this frame (bevy_asset 0.20.1, `src/lib.rs:677-683`).
        (
            settle_events,
            tracks::note,
            apply_curves.before(bevy_asset::AssetEventSystems),
            tracks::settle,
            frames::apply_frames,
            root::move_by_root.before(bevy_transform::TransformSystems::Propagate),
        )
            .chain()
            .after(AnimationSystems)
            .in_set(AnimatorsSettled),
    );
    // The Animation window's pose, after the editor's frame, as the last of what settles the
    // animators but the blend shapes it may weigh, and before where everything is is worked out;
    // taken back before the next frame's clock moves on. See `scene_pose`.
    #[cfg(feature = "editor")]
    {
        app.init_resource::<scene_pose::ScenePoses>();
        app.add_systems(
            PostUpdate,
            // Before a sprite is given what it is drawn with, and the assets' events, so a copy of
            // a material it is drawn with for the frame is drawn so this frame.
            scene_pose::show
                .in_set(AnimatorsSettled)
                .after(root::move_by_root)
                .before(crate::shapes::push)
                .before(crate::sprite::material::shade)
                .before(bevy_asset::AssetEventSystems)
                .before(bevy_transform::TransformSystems::Propagate),
        );
        app.add_systems(bevy_app::First, scene_pose::release.before(crate::game::stepping));
    }
    app.add_systems(
        PostUpdate,
        unscaled
            .after(bevy_animation::advance_animations)
            .before(bevy_animation::animate_targets)
            .in_set(AnimationSystems),
    );
    app.add_observer(start_animator);
    app.add_observer(skin_found);
    app.add_systems(
        PostUpdate,
        (
            follow_graph,
            mark_retargets,
            retarget,
            follow_speed,
            settle_loops,
            states::run,
            fit_clips,
            tracks::hold,
        )
            .chain()
            .in_set(AnimatorsPrepared)
            .before(AnimationSystems),
    );
}

/// Gives an animator Bevy's player, a graph of its own and its transitions, as it is added, and
/// has its targets found.
fn start_animator(
    added: On<Insert<Animator>>,
    mut commands: Commands,
    mut graphs: Option<bevy_ecs::system::ResMut<Assets<AnimationGraph>>>,
    played: Query<(), With<Played>>,
) {
    let entity = added.entity;
    if played.contains(entity) {
        commands.entity(entity).insert(Retarget);
    } else {
        let Some(graphs) = graphs.as_mut() else {
            return;
        };
        let graph = graphs.add(AnimationGraph::new());
        commands.entity(entity).insert((
            AnimationPlayer::default(),
            AnimationTransitions::new(),
            AnimationGraphHandle(graph.clone()),
            Played { graph, ..Played::default() },
            Retarget,
        ));
    }

    // What was played on it before it had one, or while it had none again.
    commands.queue(move |world: &mut World| {
        let later = world.get_entity_mut(entity).ok().and_then(|mut held| held.take::<PlayLater>());
        for later in later.map(|later| later.plays).unwrap_or_default() {
            let _ = play_with(
                world,
                entity,
                later.action,
                later.id,
                &later.clip,
                later.fade,
                later.looped,
                later.on,
            );
        }
    });
}

/// An animator whose Bevy graph has been set since the last frame.
type GraphSet = (Changed<AnimationGraphHandle>, With<Animator>);

/// Starts each animator whose Bevy graph is no longer the one its clips are nodes of again on the
/// one it is: what it played stopped, the nodes it knew its clips by and what a controller ran on
/// it forgotten, as they were nodes of the other, and its targets found again for what masks it.
/// See the module's notes.
#[allow(clippy::type_complexity)]
fn follow_graph(
    mut commands: Commands,
    mut animators: Query<
        (
            Entity,
            &AnimationGraphHandle,
            &mut Played,
            Option<&mut AnimationPlayer>,
            Option<&mut AnimationTransitions>,
        ),
        GraphSet,
    >,
) {
    for (entity, set, mut played, player, transitions) in &mut animators {
        if played.graph == set.0 {
            continue;
        }
        if let Some((ids, _)) = played.plain.take() {
            note_ended(&mut played, ids, ActionState::Stopped);
        }
        let ended = std::mem::take(&mut played.ended);
        *played = Played { graph: set.0.clone(), ended, ..Played::default() };
        if let Some(mut player) = player {
            player.stop_all();
        }
        if let Some(mut transitions) = transitions {
            *transitions = AnimationTransitions::new();
        }
        commands.entity(entity).remove::<states::Controlled>().insert(Retarget);
    }
}

/// Has the animator above a mesh given a skin bind it.
fn skin_found(
    added: On<Insert<SkinPending>>,
    mut commands: Commands,
    above: Query<&ChildOf>,
    animators: Query<(), With<Animator>>,
) {
    if let Some(animator) = animator_of(added.entity, &above, &animators) {
        commands.entity(animator).insert(Retarget);
    }
}

/// The animator `entity` is moved by: itself, or the nearest above it.
fn animator_of(
    entity: Entity,
    above: &Query<&ChildOf>,
    animators: &Query<(), With<Animator>>,
) -> Option<Entity> {
    std::iter::successors(Some(entity), |&next| above.get(next).ok().map(ChildOf::parent))
        .find(|&next| animators.contains(next))
}

/// Something named, renamed or put under something since the last frame.
type Moved = Or<(Changed<Name>, Changed<ChildOf>)>;

/// Has the animator above anything named, renamed or put under something since the last frame
/// find its targets again.
fn mark_retargets(
    mut commands: Commands,
    changed: Query<Entity, Moved>,
    above: Query<&ChildOf>,
    animators: Query<(), With<Animator>>,
    marked: Query<(), With<Retarget>>,
) {
    let mut found = HashSet::<Entity>::default();
    for entity in &changed {
        // A child put under an animator is found from its own parent up, as is a renamed one.
        if let Some(animator) = animator_of(entity, &above, &animators)
            && found.insert(animator)
            && !marked.contains(animator)
        {
            commands.entity(animator).insert(Retarget);
        }
    }
}

/// Finds the targets of each animator marked, and binds the skins under it; see the module's notes.
fn retarget(world: &mut World) {
    let marked: Vec<Entity> =
        world.query_filtered::<Entity, (With<Retarget>, With<Animator>)>().iter(world).collect();

    for animator in marked {
        world.entity_mut(animator).remove::<Retarget>();

        // Everything under the animator by its path of names, down to the next animator.
        let mut found: Vec<(Entity, Vec<String>)> = Vec::new();
        let mut waiting: Vec<(Entity, Vec<String>)> = vec![(animator, Vec::new())];
        while let Some((entity, path)) = waiting.pop() {
            if let Some(children) = world.get::<Children>(entity) {
                for &child in children {
                    if world.get::<Animator>(child).is_some() {
                        continue;
                    }
                    let mut below = path.clone();
                    below.push(
                        world
                            .get::<Name>(child)
                            .map_or_else(String::new, |name| name.as_str().to_owned()),
                    );
                    waiting.push((child, below));
                }
            }
            found.push((entity, path));
        }

        if let Some(mut played) = world.get_mut::<Played>(animator) {
            played.targets = found
                .iter()
                .map(|(_, path)| {
                    let name = path.last().cloned().unwrap_or_default();
                    (crate::model::animation::target_id(path), name)
                })
                .collect();
            played.targets_found = played.targets_found.wrapping_add(1);
            played.skeleton = found.iter().map(|(_, path)| path.clone()).collect();
            let mut ids: Vec<AnimationTargetId> =
                played.targets.iter().map(|(target, _)| *target).collect();
            ids.sort_unstable();
            let mut hasher = std::hash::DefaultHasher::new();
            std::hash::Hash::hash(&ids, &mut hasher);
            played.skeleton_hash = std::hash::Hasher::finish(&hasher);
        }

        let mut by_path: HashMap<Vec<String>, Entity> = HashMap::default();
        // An animator whose clips' root lands on a bone of its own stands where it was put.
        let still = world.get::<Played>(animator).is_some_and(|played| played.root_still);
        for (entity, path) in &found {
            by_path.entry(path.clone()).or_insert(*entity);
            if still && *entity == animator {
                world.entity_mut(animator).remove::<AnimationTargetId>();
                continue;
            }

            let id = crate::model::animation::target_id(path);
            let current = (
                world.get::<AnimationTargetId>(*entity).copied(),
                world.get::<AnimatedBy>(*entity).map(|by| by.0),
            );
            if current != (Some(id), Some(animator)) {
                world.entity_mut(*entity).insert((id, AnimatedBy(animator)));
            }
        }

        for (entity, _) in &found {
            let Some(pending) = world.get::<SkinPending>(*entity).cloned() else {
                continue;
            };
            let joints: Option<Vec<Entity>> =
                pending.skin.joints.iter().map(|joint| by_path.get(joint).copied()).collect();
            match joints {
                Some(joints) => {
                    world.entity_mut(*entity).remove::<SkinPending>().insert((
                        SkinnedMesh { inverse_bindposes: pending.skin.bindposes.clone(), joints },
                        DynamicSkinnedMeshBounds,
                    ));
                }
                None if !pending.said => {
                    let missing = pending
                        .skin
                        .joints
                        .iter()
                        .find(|joint| !by_path.contains_key(*joint))
                        .map(|joint| joint.join("/"))
                        .unwrap_or_default();
                    let name = world
                        .get::<Name>(*entity)
                        .map_or_else(String::new, |name| name.as_str().to_owned());
                    bevy_log::warn!(
                        "`{name}` is drawn as it was bound: its skin bends by a joint `{missing}` its animator has nothing under it named"
                    );
                    if let Some(mut pending) = world.get_mut::<SkinPending>(*entity) {
                        pending.said = true;
                    }
                }
                None => {}
            }
        }
    }
}

/// Fits each clip an animator plays to its skeleton, once a skeleton, as the clip lands: each of
/// the clip's channels lands on the bone [`crate::model::animation::fit`] finds for it, its curves
/// kept under that bone's id beside their own, which a skeleton named as the clip still finds; so a
/// clip of another file whose top was folded otherwise - an animation exported on its own beside
/// its model - moves this one. The channel of the clip's root, where its file folded a top node
/// into it, lands by that node's name: on this skeleton's bone of the name where it has one, and
/// the animator's own entity is then no clip's to move, as it stands where it was put; where it has
/// none, on the root, as in the clip's own model. A channel landing nowhere is said once a
/// skeleton.
fn fit_clips(
    mut commands: Commands,
    mut animators: Query<(Entity, &mut Played, Option<&Name>)>,
    paths: bevy_ecs::system::Res<ClipPaths>,
    mut fits: bevy_ecs::system::ResMut<ClipFits>,
    mut clips: Option<bevy_ecs::system::ResMut<Assets<AnimationClip>>>,
) {
    let Some(clips) = clips.as_mut() else {
        return;
    };
    for (animator, mut played, name) in &mut animators {
        if played.skeleton.is_empty() {
            continue;
        }

        let playing: Vec<AssetId<AnimationClip>> = played
            .nodes
            .keys()
            .copied()
            .chain(played.layered.keys().map(|&(_, clip)| clip))
            .collect();
        for clip in playing {
            if fits.0.get(&clip).is_some_and(|done| done.contains(&played.skeleton_hash)) {
                continue;
            }
            // Not landed yet, or a sprite's frames, which move no node.
            let (Some(channels), Some(asset)) = (paths.0.get(&clip), clips.get(clip)) else {
                continue;
            };

            // The root's channel by the name of the top node its file folded into it.
            let named: Vec<Vec<String>> = channels
                .paths
                .iter()
                .map(|path| match &channels.top {
                    Some(top) if path.is_empty() => vec![top.clone()],
                    _ => path.clone(),
                })
                .collect();
            let landed = crate::model::animation::fit(&named, &played.skeleton);

            let mut added: Vec<(AnimationTargetId, Vec<bevy_animation::VariableCurve>)> =
                Vec::new();
            let mut unfound: Vec<usize> = Vec::new();
            let mut root_on_bone = false;
            for (at, bone) in landed.iter().enumerate() {
                let own = &channels.paths[at];
                let Some(bone) = *bone else {
                    // A root's channel whose top the skeleton has not stays on the root.
                    if !own.is_empty() {
                        unfound.push(at);
                    }
                    continue;
                };
                let (from, to) = (
                    crate::model::animation::target_id(own),
                    crate::model::animation::target_id(&played.skeleton[bone]),
                );
                if from == to {
                    continue;
                }
                root_on_bone |= own.is_empty();
                if !asset.curves().contains_key(&to)
                    && let Some(curves) = asset.curves().get(&from)
                {
                    added.push((to, curves.clone()));
                }
            }
            if !added.is_empty()
                && let Some(mut asset) = clips.get_mut(clip)
            {
                for (bone, curves) in added {
                    asset.curves_mut().insert(bone, curves);
                }
            }
            if root_on_bone && !played.root_still {
                played.root_still = true;
                commands.entity(animator).remove::<AnimationTargetId>();
            }

            if !unfound.is_empty() {
                let missing: Vec<String> =
                    unfound.iter().take(4).map(|&at| channels.paths[at].join("/")).collect();
                bevy_log::warn!(
                    "`{}` moves {} {} `{}` has none of: `{}`{}",
                    channels.name,
                    unfound.len(),
                    if unfound.len() == 1 { "bone" } else { "bones" },
                    name.map_or("an animator", Name::as_str),
                    missing.join("`, `"),
                    if unfound.len() > missing.len() { ", …" } else { "" }
                );
            }
            fits.0.entry(clip).or_default().insert(played.skeleton_hash);
        }
    }
}

/// Sets each clip played to loop as its own setting says once the setting is known: once it has
/// landed.
fn settle_loops(
    mut animators: Query<(&mut Played, &mut AnimationPlayer)>,
    graphs: bevy_ecs::system::Res<Assets<AnimationGraph>>,
    loops: bevy_ecs::system::Res<ClipLoops>,
) {
    for (mut played, mut player) in &mut animators {
        if played.unsettled.is_empty() {
            continue;
        }
        let Some(graph) = graphs.get(&played.graph) else {
            continue;
        };
        let settled: Vec<(AnimationNodeIndex, bool)> = played
            .unsettled
            .iter()
            .filter_map(|&node| match &graph.get(node)?.node_type {
                bevy_animation::graph::AnimationNodeType::Clip(clip) => {
                    loops.0.get(&clip.id()).map(|&looped| (node, looped))
                }
                _ => None,
            })
            .collect();
        for (node, looped) in settled {
            played.unsettled.remove(&node);
            if let Some(playing) = player.animation_mut(node) {
                playing.set_repeat(if looped {
                    RepeatAnimation::Forever
                } else {
                    RepeatAnimation::Never
                });
            }
        }
    }
}

/// An animator whose Speed changed, and which no controller runs.
type SpeedChanged = (Changed<Animator>, Without<states::Controlled>);

/// Plays every clip of an animator whose speed was changed at its new speed. One a controller runs
/// keeps each clip's own speed as well, and is followed as it is run ([`states`]).
fn follow_speed(mut animators: Query<(&Animator, &mut AnimationPlayer), SpeedChanged>) {
    for (animator, mut player) in &mut animators {
        for (_, playing) in player.playing_animations_mut() {
            playing.set_speed(animator.speed);
        }
    }
}

/// Plays `clip`, the clip id `id` names, on the animator `entity`, faded in from what it was
/// playing over `fade` - at once for none - looping or once as `looped` says, or as the clip's own
/// setting says for none; see the module's *Playing*. On an entity with no animator yet, played
/// once it has one. On one a controller runs while a game plays, played over its first layer's list
/// ([`states`]). See [`play_action`] for the layer, the priority and how it ends.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is not there.
pub fn play(
    world: &mut World,
    entity: Entity,
    id: u64,
    clip: &Handle<AnimationClip>,
    fade: Duration,
    looped: Option<bool>,
) -> AbyssResult<()> {
    play_action(world, entity, id, clip, fade, looped, ActionOn::default()).map(|_| ())
}

/// Plays `clip` as [`play`] does, as an action: on the layer `on` names of an animator a controller
/// runs, at its priority ([`states`]). Gives the action's id, which [`action_state`] says how it is
/// getting on by. On an animator no controller runs, the layer and the priority are not read, and
/// the action ends as another is played, or as its clip does.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is not there.
pub fn play_action(
    world: &mut World,
    entity: Entity,
    id: u64,
    clip: &Handle<AnimationClip>,
    fade: Duration,
    looped: Option<bool>,
    on: ActionOn,
) -> AbyssResult<u64> {
    if world.get_entity(entity).is_err() {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    }
    let action = next_action(world);
    play_with(world, entity, action, id, clip, fade, looped, on)?;
    Ok(action)
}

/// Plays `clip` as [`play_action`] does, as the action `action`, whose id its caller gave it before
/// the clip was played: a command buffer's, made as it was recorded. The caller's ids are kept apart
/// from the world's own, which count up from 1.
///
/// # Errors
///
/// As [`play_action`].
#[allow(clippy::too_many_arguments)]
pub fn play_action_as(
    world: &mut World,
    entity: Entity,
    action: u64,
    id: u64,
    clip: &Handle<AnimationClip>,
    fade: Duration,
    looped: Option<bool>,
    on: ActionOn,
) -> AbyssResult<()> {
    play_with(world, entity, action, id, clip, fade, looped, on)
}

/// [`play_action`] as the action `action`, already given its id.
#[allow(clippy::too_many_arguments)]
fn play_with(
    world: &mut World,
    entity: Entity,
    action: u64,
    id: u64,
    clip: &Handle<AnimationClip>,
    fade: Duration,
    looped: Option<bool>,
    on: ActionOn,
) -> AbyssResult<()> {
    if world.get_entity(entity).is_err() {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    }
    if world.get::<Animator>(entity).is_none() || world.get::<Played>(entity).is_none() {
        let later = Later { id, clip: clip.clone(), fade, looped, action, on };
        let mut held = world.entity_mut(entity);
        match held.get_mut::<PlayLater>() {
            Some(mut waiting) => waiting.plays.push(later),
            None => {
                held.insert(PlayLater { plays: vec![later] });
            }
        }
        return Ok(());
    }

    if states::play_over(world, entity, action, id, clip, fade.as_secs_f32(), looped, on).is_some()
    {
        return Ok(());
    }

    let own = world.get_resource::<ClipLoops>().and_then(|loops| loops.0.get(&clip.id()).copied());
    let speed = animator(world, entity)?.speed;
    let Some(node) = states::node_for(world, entity, id, clip) else {
        return Err(no_animator(world, entity));
    };

    // As the clip says where the call does not, and settled once the clip has landed if it has not.
    if let Some(mut played) = world.get_mut::<Played>(entity) {
        if looped.is_none() && own.is_none() {
            played.unsettled.insert(node);
        } else {
            played.unsettled.remove(&node);
        }
    }
    let repeat = if looped.or(own).unwrap_or(false) {
        RepeatAnimation::Forever
    } else {
        RepeatAnimation::Never
    };

    // Lined up by their sync markers with the clip it fades from, worked out before that one
    // starts to give way; a cut starts at the beginning.
    let synced = if fade.is_zero() {
        None
    } else {
        world
            .get::<AnimationTransitions>(entity)
            .and_then(AnimationTransitions::get_main_animation)
            .filter(|&main| main != node)
            .and_then(|main| {
                sync::synced(world, entity, main, clip, repeat == RepeatAnimation::Forever)
            })
    };

    let mut held = world.entity_mut(entity);
    let Some(main) =
        held.get::<AnimationTransitions>().map(AnimationTransitions::get_main_animation)
    else {
        return Err(no_animator(world, entity));
    };

    // What already plays, carried on, as it is: one action more of it.
    if main == Some(node)
        && let Some(mut player) = held.get_mut::<AnimationPlayer>()
        && let Some(playing) = player.animation_mut(node)
        && !playing.is_finished()
    {
        playing.set_repeat(repeat);
        if let Some(mut played) = held.get_mut::<Played>() {
            match &mut played.plain {
                Some((ids, plain)) if *plain == node => ids.push(action),
                _ => played.plain = Some((vec![action], node)),
            }
        }
        return Ok(());
    }

    // What played before it from code is replaced, unless it had played to its end.
    let before = held.get_mut::<Played>().and_then(|mut played| played.plain.take());
    if let Some((ids, node)) = before {
        let done = held
            .get::<AnimationPlayer>()
            .and_then(|player| player.animation(node))
            .is_none_or(|playing| playing.is_finished());
        if let Some(mut played) = held.get_mut::<Played>() {
            note_ended(
                &mut played,
                ids,
                if done { ActionState::Played } else { ActionState::Replaced },
            );
        }
    }

    let (Some(mut transitions), Some(mut player)) = (
        held.get_mut::<AnimationTransitions>()
            .map(|transitions| std::mem::take(&mut *transitions.into_inner())),
        held.get_mut::<AnimationPlayer>(),
    ) else {
        return Err(no_animator(world, entity));
    };
    let playing = transitions.play(&mut player, node, fade);
    playing.set_repeat(repeat).set_speed(speed);
    if let Some(start) = synced {
        // Moved there without firing the events between its start and there
        // (bevy_animation 0.20.1, `src/lib.rs:709-717`).
        playing.set_seek_time(start);
    }
    held.insert(transitions);
    if let Some(mut played) = held.get_mut::<Played>() {
        played.plain = Some((vec![action], node));
    }
    Ok(())
}

/// How the action `action` played on the animator `entity` is getting on, or how it ended; see
/// [`ActionState`].
///
/// # Errors
///
/// As [`play`].
pub fn action_state(world: &World, entity: Entity, action: u64) -> AbyssResult<ActionState> {
    if world.get_entity(entity).is_err() {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    }
    if world
        .get::<PlayLater>(entity)
        .is_some_and(|later| later.plays.iter().any(|play| play.action == action))
    {
        return Ok(ActionState::Playing);
    }
    if let Some(state) = states::action_state(world, entity, action) {
        return Ok(state);
    }
    let Some(played) = world.get::<Played>(entity) else {
        return Ok(ActionState::Unknown);
    };
    if let Some((ids, node)) = &played.plain
        && ids.contains(&action)
    {
        let done = world
            .get::<AnimationPlayer>(entity)
            .and_then(|player| player.animation(*node))
            .is_none_or(|playing| playing.is_finished());
        return Ok(if done { ActionState::Played } else { ActionState::Playing });
    }
    Ok(played
        .ended
        .iter()
        .rev()
        .find(|(id, _)| *id == action)
        .map_or(ActionState::Unknown, |(_, how)| *how))
}

/// Sets how much of the layer `layer` - by [`layer_key`] of its name - of the animator `entity` a
/// controller runs is laid over those under it, from 0 to 1, going there over `fade`, in place of
/// its file's weight until the game stops; see [`states`]. Asked before the controller is read, set
/// once it is. Not the first layer's, which every other is laid over.
///
/// # Errors
///
/// As [`play`], and [`AbyssError::InvalidAnimation`] for a weight that is not a number, and for
/// an animator no controller runs.
pub fn set_layer_weight(
    world: &mut World,
    entity: Entity,
    layer: u64,
    weight: f32,
    fade: Duration,
) -> AbyssResult<()> {
    if world.get_entity(entity).is_err() {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    }
    if !weight.is_finite() {
        return Err(AbyssError::InvalidAnimation(format!(
            "a layer is given a weight of {weight}, which is not a number from 0 to 1"
        )));
    }
    if !states::set_weight(world, entity, layer, weight.clamp(0.0, 1.0), fade.as_secs_f32()) {
        return Err(AbyssError::InvalidAnimation(
            "a layer's weight is set on an animator a controller runs, as the game plays".into(),
        ));
    }
    Ok(())
}

/// Holds the animator `entity` `time` seconds into `clip`, the clip id `id` names: played as it
/// loops, and paused there, as an editor's preview shows a clip where its playhead is. Asked again
/// with another time, it is moved there; with another clip, that one is cut to. On an entity with
/// no animator yet, played once it has one, and held at the next asking.
///
/// # Errors
///
/// As [`play`], and [`AbyssError::InvalidAnimation`] for a time that is not a number of seconds,
/// zero or more.
pub fn pose(
    world: &mut World,
    entity: Entity,
    id: u64,
    clip: &Handle<AnimationClip>,
    time: f32,
) -> AbyssResult<()> {
    if !(time.is_finite() && time >= 0.0) {
        return Err(AbyssError::InvalidAnimation(format!(
            "a clip is held {time} seconds in, which is not a time: it is zero or more"
        )));
    }

    // A cut, with nothing else held: Bevy's transitions fade out only a clip that is not paused
    // (bevy_animation 0.20.1, `src/transition.rs:84-93`), so the clip held before would be drawn
    // half and half with this one for good.
    let main = world
        .get::<AnimationTransitions>(entity)
        .and_then(AnimationTransitions::get_main_animation);
    let known =
        world.get::<Played>(entity).and_then(|played| played.nodes.get(&clip.id()).copied());
    if main.is_some() && main != known {
        stop(world, entity)?;
    }
    play(world, entity, id, clip, Duration::ZERO, Some(true))?;

    let node = world.get::<Played>(entity).and_then(|played| played.nodes.get(&clip.id()).copied());
    if let Some(node) = node
        && let Some(mut player) = world.get_mut::<AnimationPlayer>(entity)
        && let Some(playing) = player.animation_mut(node)
    {
        if playing.seek_time() != time {
            playing.seek_to(time);
        }
        if !playing.is_paused() {
            playing.pause();
        }
    }
    Ok(())
}

/// Stops every clip the animator `entity` plays, at once, and one played on it before it had an
/// animator. On one a controller runs, stops only what was played from code over its layers' lists,
/// which take over again ([`states`]).
///
/// # Errors
///
/// As [`play`].
pub fn stop(world: &mut World, entity: Entity) -> AbyssResult<()> {
    stop_layer(world, entity, 0)
}

/// As [`stop`], and on an animator a controller runs, only what was played from code on the layer
/// `layer` names by [`layer_key`]; 0 for every layer's.
///
/// # Errors
///
/// As [`play`].
pub fn stop_layer(world: &mut World, entity: Entity, layer: u64) -> AbyssResult<()> {
    if world.get_entity(entity).is_err() {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    }
    // Those played before it had an animator, forgotten: no end of theirs is kept.
    if let Some(mut later) = world.get_mut::<PlayLater>(entity) {
        later.plays.retain(|play| layer != 0 && play.on.layer != layer);
    }
    if states::stop_over(world, entity, layer) {
        return Ok(());
    }
    let mut held = world.entity_mut(entity);
    if let Some(mut played) = held.get_mut::<Played>()
        && let Some((ids, _)) = played.plain.take()
    {
        note_ended(&mut played, ids, ActionState::Stopped);
    }
    if let Some(mut player) = held.get_mut::<AnimationPlayer>() {
        player.stop_all();
    }
    if let Some(mut transitions) = held.get_mut::<AnimationTransitions>() {
        *transitions = AnimationTransitions::new();
    }
    Ok(())
}

/// Every clip the animator `entity` plays, the one last played first.
///
/// # Errors
///
/// As [`play`].
pub fn state(world: &World, entity: Entity) -> AbyssResult<Vec<ClipState>> {
    animator(world, entity)?;
    let (Some(player), Some(played)) =
        (world.get::<AnimationPlayer>(entity), world.get::<Played>(entity))
    else {
        return Ok(Vec::new());
    };
    let main = states::main_clip(world, entity).unwrap_or_else(|| {
        world.get::<AnimationTransitions>(entity).and_then(AnimationTransitions::get_main_animation)
    });
    let clips = world.get_resource::<Assets<AnimationClip>>();
    let graph =
        world.get_resource::<Assets<AnimationGraph>>().and_then(|graphs| graphs.get(&played.graph));

    let mut states: Vec<ClipState> = player
        .playing_animations()
        .map(|(&node, playing)| {
            let duration = graph
                .and_then(|graph| graph.get(node))
                .and_then(|node| match &node.node_type {
                    bevy_animation::graph::AnimationNodeType::Clip(clip) => {
                        clips.and_then(|clips| clips.get(clip))
                    }
                    _ => None,
                })
                .map_or(0.0, AnimationClip::duration);
            let mut flags = 0;
            if main == Some(node) {
                flags |= ClipState::MAIN;
            }
            if playing.repeat_mode() == RepeatAnimation::Forever {
                flags |= ClipState::LOOPS;
            }
            if playing.is_finished() {
                flags |= ClipState::FINISHED;
            }
            ClipState {
                clip: played.clips.get(&node).copied().unwrap_or(0),
                time: playing.seek_time(),
                duration,
                weight: playing.weight(),
                flags,
            }
        })
        .collect();
    states.sort_by_key(|state| (state.flags & ClipState::MAIN == 0, state.clip));
    Ok(states)
}

/// A fade of `seconds`, or why it is not one: a number of seconds, zero or more.
///
/// # Errors
///
/// [`AbyssError::InvalidAnimation`] for a negative fade, or one that is not a number.
pub fn fade(seconds: f32) -> AbyssResult<Duration> {
    if seconds.is_finite() && seconds >= 0.0 {
        Ok(Duration::from_secs_f32(seconds))
    } else {
        Err(AbyssError::InvalidAnimation(format!(
            "a clip is faded in over {seconds} seconds, which is not a time: it is zero or more"
        )))
    }
}

/// The animator `entity` is, or why not.
fn animator(world: &World, entity: Entity) -> AbyssResult<&Animator> {
    if world.get_entity(entity).is_err() {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    }
    world.get::<Animator>(entity).ok_or_else(|| no_animator(world, entity))
}

fn no_animator(world: &World, entity: Entity) -> AbyssError {
    let name = world
        .get::<Name>(entity)
        .map_or_else(|| entity.to_bits().to_string(), |name| format!("`{}`", name.as_str()));
    AbyssError::InvalidAnimation(format!(
        "{name} has no Animator, so it plays no clips: a model's prefab has one at its root where the model has clips or a skin"
    ))
}

#[cfg(test)]
mod tests;
