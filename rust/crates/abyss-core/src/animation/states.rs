//! An animator run by a controller: each frame, the first of each layer's states whose condition
//! holds plays, faded into from what played before, and the layers are laid over each other.
//!
//! # What a frame does
//!
//! While a game plays, every animator whose `controller` names a file the engine has read is run
//! once a frame, before Bevy moves its clips on, so a field a game's systems wrote this frame is
//! the one read ([`crate::animation::fields`]). Each layer's states' conditions are run, in order;
//! the first to hold is the one wanted. A state with no condition always holds, so the last of a
//! list is what plays when nothing above it does. Where nothing holds at all, what the first layer
//! plays keeps playing, and a layer above it **lets go**: it fades out, as a change of state would,
//! and what is under it shows through.
//!
//! **A state is left** only once its `leaves` allows: at once by default, when its clip is done —
//! at the end of a lap for one that loops — or once it has played so long. Until then the list
//! waits, and says so.
//!
//! **A change fades** over the time and along the curve its layer gives it
//! ([`super::controller::LayerFile::fade_into`]): what the state plays faded in from nothing, or
//! carried on where it still plays, and everything else the layer draws to nothing, each from the
//! weight it has now, so a change in the middle of a fade starts from what is drawn. What is faded
//! into starts in step with what it leaves by their sync markers ([`super::sync`]). The first state
//! of the first layer is cut to, and so is any layer's on the animator's first frame.
//!
//! The engine fades the clips itself, by their weights — not by Bevy's transitions, which fade
//! along a line and know one clip at a time (bevy_animation 0.19.1, `src/transition.rs`).
//!
//! # Layers
//!
//! Each layer's clips are nodes of the animator's graph under a node of the layer's own, and each
//! layer above the first is a node over everything under it (bevy_animation 0.19.1, `src/graph.rs`):
//!
//! - **One that overrides** blends its own node with what is under it — its own as much as its
//!   weight times how far it has faded in, what is under it the rest — and its own node is masked
//!   to the bones its mask names, by their names, so on every other bone what is under it is all.
//! - **One that adds** adds its clips to what is under it, each as much as its weight in the layer
//!   times the layer's weight; its clips are their movement away from their own first frames
//!   ([`crate::model::animation::Clip::relative`]), loaded as such for it.
//!
//! Within a layer, Bevy shares a blend node's weight out among its clips, so a layer fading from
//! one state into another is all there; how far it is there at all is what is laid over the rest.
//!
//! # A blend space
//!
//! A state may play a blend space rather than a clip: every one of its points' clips at once, each
//! drawn as much as its share of where the fields it is placed along are this frame
//! ([`super::blend`]), times the state's own weight as it fades. Its clips are **kept in step**: they
//! go through one cycle together, each at the same fraction of its own length, and the cycle takes
//! as long as their lengths weighed by their shares — a walk of a second and a run of 0.7 mixed half
//! and half step together every 0.85 seconds. Each frame the cycle is read from the clip drawn most,
//! which Bevy moved on, and every other clip put at the same fraction and played at the pace that
//! keeps it there. A blend space leaves at its end as its cycle comes round.
//!
//! # A clip played from code: an action
//!
//! [`super::play_action`] on an animator run by a controller plays the clip over a layer's list —
//! the first's, or the one its name says — faded in over the time asked, the list's clips faded
//! out, and the list held. Once the clip is done — one that loops, once it is stopped
//! ([`super::stop_layer`]) — the list takes over again, its state faded in over the layer's fade
//! into it from any state, or, above the first layer where no state holds, letting go. The list's
//! conditions are still run meanwhile, for the editor to show, and the other layers go on.
//!
//! **One action on a layer at a time, by priority**: an action played on a layer where another
//! plays takes its place unless the other's priority is higher, when it is refused; the same clip
//! played again is carried on. How each ended is kept for code waiting on it
//! ([`super::action_state`]). An action asked for before the controller is read plays once it is.
//!
//! **A layer's weight from code** ([`super::set_layer_weight`]) takes the place of its file's,
//! going from where it is to where it is asked over a time, until the game stops.
//!
//! # Only while a game plays
//!
//! Nothing runs while it is edited, and what ran is forgotten, so the next Play starts afresh; a
//! game held runs nothing until it goes on, but an animator on Unscaled Time, which runs on real
//! time as its clips do ([`super`]'s *Unscaled Time*). The editor's preview of a model, which is the
//! engine's own, is never run.

use std::sync::Arc;

use bevy_animation::graph::{AnimationGraph, AnimationNodeIndex};
use bevy_animation::{AnimationClip, AnimationPlayer, RepeatAnimation};
use bevy_asset::{Assets, Handle};
use bevy_ecs::entity::Entity;
use bevy_ecs::prelude::{Component, With, Without, World};
use bevy_ecs::resource::Resource;
use bevy_platform::collections::{HashMap, HashSet};
use bevy_time::Time;

use super::condition::{self, Condition, Kind, Mistake, Program};
use super::controller::{BlendFile, Blending, ControllerFile, Curve, Leaves};
use super::fields::{self, Slot};
use super::{Animator, ClipLoops, Played, blend, sync};
use crate::asset::index::FileId;
use crate::engine::EngineOwned;
use crate::error::AbyssResult;
use crate::game::{GameMode, GamePlay};

/// A controller as animators run it: its file, and each state's condition, parsed and compiled,
/// and its clips, loaded.
#[derive(Debug)]
pub struct LoadedController {
    pub(crate) path: String,
    pub(crate) file: ControllerFile,
    pub(crate) layers: Vec<Vec<LoadedState>>,
    /// Each layer's name's key, by which code names it ([`super::layer_key`]).
    keys: Vec<u64>,
}

/// What loads a state's clip by its path — relative to its first frame where the second is true,
/// for a layer that adds — giving its id and its handle, or why it cannot.
pub(crate) type ClipLoader<'a> =
    dyn FnMut(&str, bool) -> AbyssResult<(u64, Handle<AnimationClip>)> + 'a;

/// A clip loaded, by its id and its handle.
type Loaded = (u64, Handle<AnimationClip>);

/// One state of a loaded controller.
#[derive(Debug)]
pub(crate) struct LoadedState {
    pub(crate) condition: Result<Condition, Mistake>,
    pub(crate) program: Program,
    pub(crate) clip: Option<Loaded>,
    pub(crate) blend: Option<LoadedBlend>,
}

/// A state's blend space as animators run it: the fields it is placed along, its points' places
/// and the triangles joining them, and each point's clip, loaded.
#[derive(Debug)]
pub(crate) struct LoadedBlend {
    pub(crate) along: Vec<String>,
    places: Vec<[f32; 2]>,
    line: Vec<f32>,
    triangles: Vec<[usize; 3]>,
    pub(crate) clips: Vec<Option<Loaded>>,
}

impl LoadedBlend {
    fn new(file: &BlendFile, mut load: impl FnMut(&str) -> Option<Loaded>) -> Self {
        let places: Vec<[f32; 2]> = file.points.iter().map(|point| point.at).collect();
        Self {
            along: file.along.clone(),
            line: places.iter().map(|place| place[0]).collect(),
            triangles: if file.on_plane() { blend::triangles(&places) } else { Vec::new() },
            places,
            clips: file
                .points
                .iter()
                .map(|point| (!point.clip.is_empty()).then(|| load(&point.clip)).flatten())
                .collect(),
        }
    }

    /// Each point's share of the mix where its fields are `at`, written to `out`.
    fn shares(&self, at: [f32; 2], out: &mut Vec<f32>) {
        out.resize(self.places.len(), 0.0);
        if self.along.len() == 2 {
            blend::shares_on_plane(&self.places, &self.triangles, at, out);
        } else {
            blend::shares_on_line(&self.line, at[0], out);
        }
    }
}

impl LoadedController {
    /// The controller `file` says, `path` being where it was read from, with each state's clips
    /// loaded by `load`, which is given the clip's path, whether it is for a layer that adds, and
    /// says why it cannot be loaded.
    pub(crate) fn new(path: &str, file: ControllerFile, load: &mut ClipLoader<'_>) -> Self {
        let layers = file
            .layers
            .iter()
            .enumerate()
            .map(|(at, layer)| {
                let relative = at > 0 && layer.blending == Blending::Additive;
                layer
                    .states
                    .iter()
                    .map(|state| {
                        let condition = condition::parse(&state.when);
                        let program = condition.as_ref().ok().and_then(|parsed| parsed.compile().ok()).unwrap_or_default();
                        if let Err(mistake) = &condition {
                            bevy_log::warn!(
                                "The state `{}` of `{path}` never plays: its condition `{}` has a mistake: {mistake}",
                                state.name,
                                state.when
                            );
                        }
                        let mut load_one = |clip: &str| {
                            load(clip, relative)
                                .map_err(|why| {
                                    bevy_log::warn!("The state `{}` of `{path}` plays nothing of `{clip}`: {why}", state.name);
                                })
                                .ok()
                        };
                        let clip = (!state.clip.is_empty()).then(|| load_one(&state.clip)).flatten();
                        let blend = state.blend.as_ref().map(|blend| LoadedBlend::new(blend, &mut load_one));
                        LoadedState { condition, program, clip, blend }
                    })
                    .collect()
            })
            .collect();
        let keys = file.layers.iter().map(|layer| super::layer_key(&layer.name)).collect();
        Self { path: path.to_owned(), file, layers, keys }
    }

    /// The layer code names by `key`: the first for 0, else the first whose name has it.
    fn layer_of(&self, key: u64) -> Option<usize> {
        if key == 0 { Some(0) } else { self.keys.iter().position(|&each| each == key) }
    }

    /// The ids of the clips it loaded, to let go of when it is.
    pub(crate) fn clip_ids(&self) -> impl Iterator<Item = u64> + '_ {
        self.layers.iter().flatten().flat_map(|state| {
            let points = state.blend.iter().flat_map(|blend| blend.clips.iter().flatten());
            state.clip.iter().chain(points).map(|(id, _)| *id)
        })
    }

    /// Where it was read from.
    pub fn path(&self) -> &str {
        &self.path
    }
}

/// The fields a state reads: its condition's, and those its blend space is placed along.
#[derive(Debug, Clone)]
pub(crate) struct StateSlots {
    condition: Vec<Slot>,
    along: Vec<Slot>,
}

/// Each state's fields found, or why it cannot be run, layer by layer.
type Found = Arc<Vec<Vec<Result<StateSlots, String>>>>;

/// The controllers animators name, as the registry has read them, by the identity of each file;
/// and the files animators named that have not been read yet.
#[derive(Resource, Debug, Default)]
pub struct Controllers {
    loaded: HashMap<FileId, Arc<LoadedController>>,
    wanted: HashSet<FileId>,
    unread: HashSet<FileId>,
    found: HashMap<FileId, ((usize, usize), Found)>,
    /// The layers code named that a controller has not, by its file and the name's key: said once.
    unnamed: HashSet<(FileId, u64)>,
}

impl Controllers {
    /// The files an animator named since this was last asked, for the registry to read.
    pub(crate) fn take_wanted(&mut self) -> Vec<FileId> {
        self.wanted.drain().collect()
    }

    /// Puts `controller` in for `file`, giving back the one it replaces.
    pub(crate) fn landed(
        &mut self,
        file: FileId,
        controller: Arc<LoadedController>,
    ) -> Option<Arc<LoadedController>> {
        self.unread.remove(&file);
        self.found.remove(&file);
        self.loaded.insert(file, controller)
    }

    /// Notes that `file` could not be read, so it is not asked for again until it is reloaded.
    pub(crate) fn unread(&mut self, file: FileId) {
        self.unread.insert(file);
    }

    /// Whether `file` has been read, or tried.
    pub(crate) fn tried(&self, file: FileId) -> bool {
        self.loaded.contains_key(&file) || self.unread.contains(&file)
    }

    /// The controller read for `file`.
    pub fn get(&self, file: FileId) -> Option<&Arc<LoadedController>> {
        self.loaded.get(&file)
    }

    /// Each state's fields of the controller for `file`, found again when the world's components
    /// have changed since they last were.
    fn found(&mut self, world: &World, file: FileId, controller: &LoadedController) -> Found {
        let version = (
            world.components().len(),
            world.get_resource::<super::CurveTargets>().map_or(0, |targets| targets.0.len()),
        );
        if let Some((at, found)) = self.found.get(&file)
            && *at == version
        {
            return found.clone();
        }
        let found: Found = Arc::new(
            controller
                .layers
                .iter()
                .map(|states| states.iter().map(|state| find_fields(world, state)).collect())
                .collect(),
        );
        self.found.insert(file, (version, found.clone()));
        found
    }
}

/// The fields a state reads, checked against their kinds, or why it cannot be run.
fn find_fields(world: &World, state: &LoadedState) -> Result<StateSlots, String> {
    let parsed = state.condition.as_ref().map_err(|mistake| mistake.message.clone())?;
    parsed.check(&mut |name| fields::kind_of(world, name)).map_err(|mistake| mistake.message)?;
    let condition = state
        .program
        .fields()
        .iter()
        .map(|name| fields::find(world, name))
        .collect::<Result<_, _>>()?;
    let along = match &state.blend {
        None => Vec::new(),
        Some(blend) => {
            blend.along.iter().map(|name| along_field(world, name)).collect::<Result<_, _>>()?
        }
    };
    Ok(StateSlots { condition, along })
}

/// The field a blend space is placed along, or why it cannot be: none is named, the world has none
/// of the name, or it is true or false rather than a number.
fn along_field(world: &World, name: &str) -> Result<Slot, String> {
    let name = name.trim();
    if name.is_empty() {
        return Err("its blend space is not placed along a field yet".to_owned());
    }
    let slot = fields::find(world, name)?;
    match slot.kind() {
        Kind::Number => Ok(slot),
        Kind::Bool => {
            Err(format!("{name} is true or false, and a blend space is placed along a number"))
        }
    }
}

/// What an animator run by a controller is doing: the engine's alone, so not reflected.
#[derive(Component, Debug, Default)]
pub(crate) struct Controlled {
    file: FileId,
    controller: Option<Arc<LoadedController>>,
    layers: Vec<LayerRun>,
    /// What code asked of the animator before its controller was read, in the order it asked.
    pending: Vec<Pending>,
    /// Each clip's own speed, which the animator's is multiplied by; a blend space's clips are
    /// paced by it, each frame.
    speeds: HashMap<AnimationNodeIndex, f32>,
    animator_speed: f32,
    /// The node the first layer's clips are under.
    base: Option<AnimationNodeIndex>,
    /// The nodes each layer above the first is laid over those under it by.
    stacked: Vec<Stacked>,
    /// What those nodes were made for: each layer above the first's blending.
    shape: Vec<Blending>,
    /// The masks they were last made to: each layer above the first's, where it overrides with one.
    masks: Vec<Option<Vec<String>>>,
    /// How many times the animator's targets had been found as the masks were made.
    masked_at: u32,
    /// Whether it has not run a frame yet, so each layer's first state is cut to.
    fresh: bool,
}

impl Controlled {
    /// The node the first layer's clips are under, once it has one: what moves the animator's
    /// entity by its root motion ([`super::root`]).
    pub(crate) fn base(&self) -> Option<AnimationNodeIndex> {
        self.base
    }
}

/// The nodes of the animator's graph one layer above the first is laid over those under it by.
#[derive(Debug, Clone, Copy)]
struct Stacked {
    /// The node of it and everything under it.
    stack: AnimationNodeIndex,
    /// The node of everything under it.
    below: AnimationNodeIndex,
    /// The node its clips are under: one of its own, masked, for a layer that overrides; the stack
    /// itself for one that adds.
    part: AnimationNodeIndex,
    /// How much of it was last laid over what is under it, for one that overrides.
    written: f32,
}

#[derive(Debug, Default, Clone)]
struct LayerRun {
    current: Option<usize>,
    /// How long the current state has played, in seconds of the game's clock.
    since: f32,
    /// How many laps its clip, or cycles its blend space, had made as it began.
    laps: u32,
    /// Whether its clip is done, or has made a lap, since it began.
    ended: bool,
    /// Whether another state is wanted, or none, and this one may not be left yet.
    waits: bool,
    /// Whether each state's condition held this frame.
    holds: Vec<bool>,
    /// What it draws: each clip or blend space fading in, fading out, or held.
    mix: Vec<Mixed>,
    /// Its state is to be faded into again: a clip played over it is done, or its file was read
    /// again and the state plays something else.
    resume: bool,
    /// What was played over its list from code, while it plays.
    action: Option<Action>,
    /// Its weight set from code, in place of its file's: going from where it was to where it was
    /// asked.
    weight: Option<Fade>,
}

impl LayerRun {
    /// How much of the layer is there: what it draws, all of it at most.
    fn presence(&self) -> f32 {
        self.mix.iter().map(|mixed| mixed.weight).sum::<f32>().min(1.0)
    }
}

/// Something an animator draws, and how much of what is drawn it is.
#[derive(Debug, Clone)]
struct Mixed {
    motion: Motion,
    fade: Fade,
    /// As of this frame.
    weight: f32,
}

impl Mixed {
    /// Whether it draws `node`.
    fn uses(&self, node: AnimationNodeIndex) -> bool {
        match &self.motion {
            Motion::Clip(clip) => *clip == node,
            Motion::Space(space) => space.nodes.contains(&Some(node)),
        }
    }
}

/// One clip, by its node; or a state's blend space.
#[derive(Debug, Clone)]
enum Motion {
    Clip(AnimationNodeIndex),
    Space(Space),
}

impl Motion {
    /// Whether it is `other`: the same clip, or the same state's blend space.
    fn is(&self, other: &Self) -> bool {
        match (self, other) {
            (Self::Clip(one), Self::Clip(other)) => one == other,
            (Self::Space(one), Self::Space(other)) => one.state == other.state,
            _ => false,
        }
    }
}

/// A weight going from one value to another over a time, along a curve.
#[derive(Debug, Clone, Copy)]
struct Fade {
    from: f32,
    to: f32,
    elapsed: f32,
    seconds: f32,
    curve: Curve,
}

impl Fade {
    fn new(from: f32, to: f32, seconds: f32, curve: Curve) -> Self {
        Self { from, to, elapsed: 0.0, seconds, curve }
    }

    fn through(&self) -> f32 {
        if self.seconds > 0.0 { self.elapsed / self.seconds } else { 1.0 }
    }

    fn weight(&self) -> f32 {
        self.from + (self.to - self.from) * self.curve.at(self.through())
    }

    /// Whether it has faded out all the way.
    fn gone(&self) -> bool {
        self.to == 0.0 && self.through() >= 1.0
    }
}

/// A state's blend space as it plays: its clips, their shares, and the cycle they go through.
#[derive(Debug, Clone, Default)]
struct Space {
    /// The state, by its place in its layer.
    state: usize,
    /// Each point's clip, by its node on the animator's graph, where it has one.
    nodes: Vec<Option<AnimationNodeIndex>>,
    /// Each point's share, as of this frame.
    shares: Vec<f32>,
    /// The node the cycle is read from: the one drawn most on the last frame.
    reference: Option<AnimationNodeIndex>,
    /// How far through its cycle it is, from 0 to 1.
    phase: f32,
    /// How many times its cycle has come round since it began.
    laps: u32,
    /// Whether its clips, which do not loop, are done.
    finished: bool,
}

/// A clip played over a layer's list from code.
#[derive(Debug, Clone)]
struct Action {
    node: AnimationNodeIndex,
    clip: u64,
    /// The actions it is: one, and one more each time it is played again as it plays.
    ids: Vec<u64>,
    priority: i32,
}

/// What code asked of an animator before its controller was read.
#[derive(Debug, Clone)]
enum Pending {
    Play {
        action: u64,
        id: u64,
        clip: Handle<AnimationClip>,
        seconds: f32,
        looped: Option<bool>,
        on: super::ActionOn,
    },
    Weight {
        layer: u64,
        weight: f32,
        seconds: f32,
    },
}

/// A layer's weight now: as code set it, else as its file says.
fn layer_weight(lane: &LayerRun, layer: &super::controller::LayerFile) -> f32 {
    lane.weight.map_or(layer.weight, |weight| weight.weight())
}

/// Runs every animator a controller names; see the module's notes.
pub(crate) fn run(world: &mut World) {
    let mode = world.get_resource::<GamePlay>().map_or(GameMode::Playing, GamePlay::mode);
    if mode == GameMode::Editing {
        forget(world);
        return;
    }
    let held = mode == GameMode::Paused;
    let Some(game) = world.get_resource::<Time>().map(Time::delta_secs) else {
        return;
    };
    let real = world
        .get_resource::<Time<bevy_time::Real>>()
        .map_or(game, Time::<bevy_time::Real>::delta_secs);

    let mut animators = world.query_filtered::<(Entity, &Animator, Option<&Controlled>), (With<Played>, Without<EngineOwned>)>();
    let mut named = Vec::new();
    let mut unnamed = Vec::new();
    for (entity, animator, controlled) in animators.iter(world) {
        if animator.controller == [0, 0] {
            if controlled.is_some() {
                unnamed.push(entity);
            }
            continue;
        }
        // Held, only what plays on real time runs.
        if held && !animator.unscaled_time {
            continue;
        }
        let seconds = if animator.unscaled_time { real } else { game };
        named.push((
            entity,
            FileId(crate::audio::file_of(animator.controller)),
            animator.speed,
            seconds,
        ));
    }
    for entity in unnamed {
        world.entity_mut(entity).remove::<Controlled>();
    }
    if named.is_empty() {
        return;
    }

    world.try_resource_scope(
        |world, mut controllers: bevy_ecs::change_detection::Mut<Controllers>| {
            for (entity, file, speed, seconds) in named {
                let Some(controller) = controllers.get(file).cloned() else {
                    if !controllers.tried(file) {
                        controllers.wanted.insert(file);
                    }
                    continue;
                };
                let found = controllers.found(world, file, &controller);
                run_one(world, entity, file, &controller, &found, seconds, speed);
            }
        },
    );
}

/// Forgets what every animator ran, the game being edited.
fn forget(world: &mut World) {
    let mut runs = world.query_filtered::<Entity, With<Controlled>>();
    let ran: Vec<Entity> = runs.iter(world).collect();
    for entity in ran {
        world.entity_mut(entity).remove::<Controlled>();
    }
}

fn take_run(world: &mut World, entity: Entity) -> Controlled {
    world
        .get_mut::<Controlled>(entity)
        .map(|mut held| std::mem::take(&mut *held))
        .unwrap_or_else(|| Controlled { fresh: true, ..Controlled::default() })
}

fn put_run(world: &mut World, entity: Entity, run: Controlled) {
    if let Ok(mut held) = world.get_entity_mut(entity) {
        held.insert(run);
    }
}

/// The fields the state at `index` of the layer at `layer` reads, where they were found.
fn slots_of(found: &Found, layer: usize, index: usize) -> Option<&StateSlots> {
    found.get(layer)?.get(index)?.as_ref().ok()
}

fn run_one(
    world: &mut World,
    entity: Entity,
    file: FileId,
    controller: &Arc<LoadedController>,
    found: &Found,
    seconds: f32,
    animator_speed: f32,
) {
    let mut run = take_run(world, entity);
    if run.file != file
        || !run.controller.as_ref().is_some_and(|known| Arc::ptr_eq(known, controller))
    {
        adopt(world, entity, &mut run, file, controller);
    }
    if controller.layers.is_empty() {
        put_run(world, entity, run);
        return;
    }
    lay_out(world, entity, &mut run, controller);

    // Each clip at its own speed, times the animator's.
    run.animator_speed = animator_speed;
    if let Some(mut player) = world.get_mut::<AnimationPlayer>(entity) {
        for (&node, &own) in &run.speeds {
            if let Some(playing) = player.animation_mut(node) {
                playing.set_speed(own * animator_speed);
            }
        }
    }

    // What code asked before the controller was read.
    for pending in std::mem::take(&mut run.pending) {
        match pending {
            Pending::Play { action, id, clip, seconds, looped, on } => {
                play_on(world, entity, &mut run, action, id, &clip, seconds, looped, on);
            }
            Pending::Weight { layer, weight, seconds } => {
                weigh(world, &mut run, layer, weight, seconds)
            }
        }
    }

    for layer in 0..controller.layers.len() {
        run_layer(world, entity, &mut run, controller, found, layer, seconds);
    }
    lay_over(world, entity, &mut run, controller);
    run.fresh = false;
    put_run(world, entity, run);
}

/// One layer on a frame: its conditions run, its blend spaces moved on, the state it wants
/// entered — or, above the first, nothing, where nothing holds — and its fades moved on.
fn run_layer(
    world: &mut World,
    entity: Entity,
    run: &mut Controlled,
    controller: &Arc<LoadedController>,
    found: &Found,
    layer: usize,
    seconds: f32,
) {
    let states = &controller.layers[layer];
    let file = &controller.file.layers[layer];

    // Each state's condition, in order.
    let holds: Vec<bool> = (0..states.len())
        .map(|at| match slots_of(found, layer, at) {
            Some(slots) => states[at]
                .program
                .holds(&mut |field| fields::read(world, entity, slots.condition[field])),
            None => false,
        })
        .collect();

    let dropped = step_spaces(world, entity, run, controller, found, layer);

    // What the current state and a clip played over the list have done.
    let part = part_of(run, layer);
    let player = world.get::<AnimationPlayer>(entity);
    let lane = &mut run.layers[layer];
    lane.holds = holds;
    lane.since += seconds;
    if let Some(current) = lane.current {
        let ended = if states[current].blend.is_some() {
            lane.mix.iter().find_map(|mixed| match &mixed.motion {
                Motion::Space(space) if space.state == current => {
                    Some(space.finished || space.laps > lane.laps)
                }
                _ => None,
            })
        } else {
            let node = node_in(world, entity, part, states[current].clip.as_ref());
            node.and_then(|node| player.and_then(|player| player.animation(node)))
                .map(|playing| playing.is_finished() || playing.completions() > lane.laps)
        };
        lane.ended = lane.ended || ended.unwrap_or(true);
    }
    if let Some(weight) = &mut lane.weight {
        weight.elapsed += seconds;
    }
    let done = lane.action.as_ref().is_some_and(|action| {
        player
            .and_then(|player| player.animation(action.node))
            .is_none_or(|playing| playing.is_finished())
    });
    if done && let Some(action) = run.layers[layer].action.take() {
        run.layers[layer].resume = true;
        if let Some(mut played) = world.get_mut::<Played>(entity) {
            played.end(action.ids, super::ActionState::Played);
        }
    }

    // The state wanted, and whether the one playing may be left for it: above the first layer,
    // nothing is wanted where nothing holds.
    let lane = &mut run.layers[layer];
    let wanted = lane.holds.iter().position(|&holds| holds);
    let may_leave = match lane.current.map(|current| file.states[current].leaves) {
        None | Some(Leaves::Condition) => true,
        Some(Leaves::End) => lane.ended,
        Some(Leaves::After(time)) => lane.since >= time,
    };
    lane.waits = false;
    let target = match wanted {
        Some(wanted) if Some(wanted) != lane.current => Some(wanted),
        None if layer > 0 && lane.current.is_some() => None,
        _ => lane.current,
    };
    let target = if target != lane.current && !may_leave {
        lane.waits = true;
        lane.current
    } else {
        target
    };

    let held = run.layers[layer].action.is_some();
    let lane = &run.layers[layer];
    match target {
        Some(target) if !held && (lane.current != Some(target) || lane.resume) => {
            let after_action = std::mem::take(&mut run.layers[layer].resume);
            enter(world, entity, run, controller, found, layer, target, after_action);
        }
        None if !held && layer > 0 && (lane.current.is_some() || lane.resume) => {
            // Let go: everything it draws fades out, over its fade from its state into nothing.
            let from = lane.current.map(|current| file.states[current].name.as_str());
            let (seconds, curve) = file.fade_into(from, "");
            fade_to(world, entity, run, layer, None, seconds, curve);
            let lane = &mut run.layers[layer];
            lane.current = None;
            lane.since = 0.0;
            lane.resume = false;
        }
        _ => {}
    }

    let lane = &run.layers[layer];
    let scale = if layer > 0 && file.blending == Blending::Additive {
        layer_weight(lane, file)
    } else {
        1.0
    };
    advance(world, entity, run, layer, seconds, dropped, scale);
}

/// Starts `run` afresh on `controller`, or on its file read again: the state each layer played
/// kept by its name where the new one has it, what plays fading as it was, and what a state plays
/// faded into anew where it plays another clip, or a blend space where it played a clip or the
/// other way. A blend space drawn is kept by its state's name in a file read again; any other — of
/// another file, or whose state is gone or plays no blend space now — is faded out as the clips it
/// drew. A layer the new file has not is let go of at once.
fn adopt(
    world: &mut World,
    entity: Entity,
    run: &mut Controlled,
    file: FileId,
    controller: &Arc<LoadedController>,
) {
    let mut layers: Vec<LayerRun> =
        controller.file.layers.iter().map(|_| LayerRun::default()).collect();
    if layers.is_empty() {
        layers.push(LayerRun::default());
    }
    let before = run.controller.clone().filter(|_| run.file == file);
    let mut old = std::mem::take(&mut run.layers);
    if old.is_empty() {
        old.push(LayerRun::default());
    }

    for (at, lane) in layers.iter_mut().enumerate() {
        let Some(was) = old.get_mut(at) else {
            continue;
        };
        // What code played over it, and the weight it set, go on.
        lane.action = was.action.take();
        lane.weight = was.weight.take();
        let old_layer = before.as_ref().and_then(|before| before.file.layers.get(at));
        let new_layer = controller.file.layers.get(at);
        if let (Some(old_layer), Some(new_layer)) = (old_layer, new_layer) {
            let state = was.current.and_then(|current| old_layer.states.get(current));
            lane.current = state
                .and_then(|state| new_layer.states.iter().position(|now| now.name == state.name));
            lane.since = was.since;
            lane.laps = was.laps;
            lane.ended = was.ended;
            lane.resume = was.resume;
            if let (Some(was), Some(now)) =
                (state, lane.current.map(|current| &new_layer.states[current]))
                && (was.clip != now.clip || was.blend.is_some() != now.blend.is_some())
            {
                lane.resume = true;
            }
        }

        let (seconds, curve) =
            new_layer.map_or((0.0, Curve::Linear), |layer| (layer.fade, layer.curve));
        for mut mixed in std::mem::take(&mut was.mix) {
            let Motion::Space(space) = &mut mixed.motion else {
                lane.mix.push(mixed);
                continue;
            };
            let now = old_layer.zip(new_layer).and_then(|(old, new)| {
                let state = old.states.get(space.state)?;
                new.states.iter().position(|now| now.name == state.name && now.blend.is_some())
            });
            if let Some(now) = now {
                space.state = now;
                lane.mix.push(mixed);
                continue;
            }
            for (node, share) in space.nodes.iter().zip(&space.shares) {
                if let Some(node) = *node {
                    let weight = mixed.weight * share;
                    lane.mix.push(Mixed {
                        motion: Motion::Clip(node),
                        fade: Fade::new(weight, 0.0, seconds, curve),
                        weight,
                    });
                }
            }
        }
    }

    // What layers the new file has not drew, stopped, and what code played over them.
    let stopped: Vec<u64> = old
        .iter_mut()
        .skip(layers.len())
        .filter_map(|lane| lane.action.take())
        .flat_map(|action| action.ids)
        .collect();
    if let Some(mut played) = world.get_mut::<Played>(entity) {
        played.end(stopped, super::ActionState::Stopped);
    }
    let gone: Vec<AnimationNodeIndex> = old
        .iter()
        .skip(layers.len())
        .flat_map(|lane| lane.mix.iter())
        .flat_map(|mixed| match &mixed.motion {
            Motion::Clip(node) => vec![*node],
            Motion::Space(space) => space.nodes.iter().flatten().copied().collect(),
        })
        .collect();
    stop_unused(world, entity, run, &layers, gone);

    run.file = file;
    run.controller = Some(controller.clone());
    run.layers = layers;
}

/// Stops each of `nodes` no layer of `layers` draws.
fn stop_unused(
    world: &mut World,
    entity: Entity,
    run: &mut Controlled,
    layers: &[LayerRun],
    nodes: Vec<AnimationNodeIndex>,
) {
    let Some(mut player) = world.get_mut::<AnimationPlayer>(entity) else {
        return;
    };
    for node in nodes {
        if !layers.iter().flat_map(|lane| &lane.mix).any(|mixed| mixed.uses(node)) {
            player.stop(node);
            run.speeds.remove(&node);
        }
    }
}

/// The node the clips of the layer at `layer` are under, where it has been made.
fn part_of(run: &Controlled, layer: usize) -> Option<AnimationNodeIndex> {
    if layer == 0 { run.base } else { run.stacked.get(layer - 1).map(|stacked| stacked.part) }
}

/// The node the first layer's clips are under: made under the graph's root the first time.
fn base_of(world: &mut World, entity: Entity, run: &mut Controlled) -> Option<AnimationNodeIndex> {
    if run.base.is_some() {
        return run.base;
    }
    let graph = world.get::<Played>(entity)?.graph.clone();
    let mut graphs = world.get_resource_mut::<Assets<AnimationGraph>>()?;
    let mut graph = graphs.get_mut(&graph)?;
    let root = graph.root;
    run.base = Some(graph.add_blend(1.0, root));
    run.base
}

/// The nodes the controller's layers are laid over each other by, made where the layers above the
/// first do not blend as they were made for — what those layers drew stopped, and they start
/// again — and each mask made again where it has changed, or the animator's targets have been found
/// again since: in place, what the layer plays going on.
fn lay_out(world: &mut World, entity: Entity, run: &mut Controlled, controller: &LoadedController) {
    let Some(base) = base_of(world, entity, run) else {
        return;
    };
    let uppers = controller.file.layers.iter().skip(1);
    let shape: Vec<Blending> = uppers.clone().map(|layer| layer.blending).collect();
    let masks: Vec<Option<Vec<String>>> = uppers
        .map(|layer| match layer.blending {
            Blending::Override => layer.mask.as_ref().map(|mask| mask.bones.clone()),
            Blending::Additive => None,
        })
        .collect();
    let Some(played) = world.get::<Played>(entity) else {
        return;
    };
    let (handle, found) = (played.graph.clone(), played.targets_found);
    let same = shape == run.shape && run.stacked.len() == shape.len();
    if same && masks == run.masks && found == run.masked_at {
        return;
    }
    let targets = played.targets.clone();

    if !same {
        // What the layers above the first drew goes, and they start again.
        let drawn: Vec<AnimationNodeIndex> = run
            .layers
            .iter_mut()
            .skip(1)
            .flat_map(|lane| {
                lane.current = None;
                std::mem::take(&mut lane.mix)
            })
            .flat_map(|mixed| match mixed.motion {
                Motion::Clip(node) => vec![node],
                Motion::Space(space) => space.nodes.into_iter().flatten().collect(),
            })
            .collect();
        let layers = std::mem::take(&mut run.layers);
        stop_unused(world, entity, run, &layers, drawn);
        run.layers = layers;
    }

    let Some(mut graphs) = world.get_resource_mut::<Assets<AnimationGraph>>() else {
        return;
    };
    let Some(mut graph) = graphs.get_mut(&handle) else {
        return;
    };
    let root = graph.root;
    if !same {
        // The nodes made before let go of, the first layer's back under the root, and each layer
        // above it made over everything under it, from the bottom up, so that what a layer adds
        // to comes before what it adds.
        if let Some(top) = run.stacked.last() {
            graph.remove_edge(root, top.stack);
        }
        if let Some(first) = run.stacked.first() {
            graph.remove_edge(first.stack, base);
            graph.add_edge(root, base);
        }
        run.stacked.clear();
        let mut top = base;
        for blending in &shape {
            let stack = match blending {
                Blending::Override => graph.add_blend(1.0, root),
                Blending::Additive => graph.add_additive_blend(1.0, root),
            };
            graph.remove_edge(root, top);
            graph.add_edge(stack, top);
            let part = match blending {
                Blending::Override => graph.add_blend(0.0, stack),
                Blending::Additive => stack,
            };
            run.stacked.push(Stacked { stack, below: top, part, written: 0.0 });
            top = stack;
        }
    }

    // Each mask: a layer's own node kept off its group, and every target the mask does not name,
    // by its own name, in that group.
    graph.mask_groups.clear();
    for (at, (stacked, mask)) in run.stacked.iter().zip(&masks).enumerate() {
        let group = (at + 1) as u32;
        if stacked.part != stacked.stack
            && let Some(node) = graph.get_mut(stacked.part)
        {
            node.mask = if mask.is_some() { 1 << group } else { 0 };
        }
        let Some(bones) = mask else {
            continue;
        };
        let moved: HashSet<&str> = bones.iter().map(String::as_str).collect();
        for (target, name) in &targets {
            if !moved.contains(name.as_str()) {
                graph.add_target_to_mask_group(*target, group);
            }
        }
    }
    run.shape = shape;
    run.masks = masks;
    run.masked_at = found;
}

/// Each layer above the first that overrides laid over what is under it as much as its weight
/// times how far it is there, written to its nodes where that has changed.
fn lay_over(
    world: &mut World,
    entity: Entity,
    run: &mut Controlled,
    controller: &LoadedController,
) {
    let mut changed: Vec<(AnimationNodeIndex, f32)> = Vec::new();
    for (at, stacked) in run.stacked.iter_mut().enumerate() {
        let (Some(layer), Some(lane)) =
            (controller.file.layers.get(at + 1), run.layers.get(at + 1))
        else {
            continue;
        };
        if layer.blending != Blending::Override {
            continue;
        }
        let laid = layer_weight(lane, layer) * lane.presence();
        if (laid - stacked.written).abs() > 1e-6 {
            changed.push((stacked.below, 1.0 - laid));
            changed.push((stacked.part, laid));
            stacked.written = laid;
        }
    }
    if changed.is_empty() {
        return;
    }
    let Some(graph) = world.get::<Played>(entity).map(|played| played.graph.clone()) else {
        return;
    };
    let Some(mut graphs) = world.get_resource_mut::<Assets<AnimationGraph>>() else {
        return;
    };
    let Some(mut graph) = graphs.get_mut(&graph) else {
        return;
    };
    for (node, weight) in changed {
        if let Some(node) = graph.get_mut(node) {
            node.weight = weight;
        }
    }
}

/// The node `clip` is under the layer node `part`, if it has played there.
fn node_in(
    world: &World,
    entity: Entity,
    part: Option<AnimationNodeIndex>,
    clip: Option<&Loaded>,
) -> Option<AnimationNodeIndex> {
    let ((_, handle), part) = (clip?, part?);
    world.get::<Played>(entity)?.layered.get(&(part, handle.id())).copied()
}

/// The node `clip`, the clip id `id` names, is under the layer node `part`: added the first time.
fn node_under(
    world: &mut World,
    entity: Entity,
    part: AnimationNodeIndex,
    id: u64,
    clip: &Handle<AnimationClip>,
) -> Option<AnimationNodeIndex> {
    let played = world.get::<Played>(entity)?;
    if let Some(&node) = played.layered.get(&(part, clip.id())) {
        return Some(node);
    }
    let graph = played.graph.clone();
    let node = world
        .get_resource_mut::<Assets<AnimationGraph>>()?
        .get_mut(&graph)
        .map(|mut graph| graph.add_clip(clip.clone(), 1.0, part))?;
    let mut played = world.get_mut::<Played>(entity)?;
    played.layered.insert((part, clip.id()), node);
    played.clips.insert(node, id);
    Some(node)
}

/// What the animator draws most of now: a clip played over its first layer, or that layer's
/// state's clip, or the clip its state's blend space draws most.
fn main_of(world: &World, entity: Entity, run: &Controlled) -> Option<AnimationNodeIndex> {
    let lane = run.layers.first()?;
    if let Some(action) = &lane.action {
        return Some(action.node);
    }
    let (controller, current) = (run.controller.as_ref()?, lane.current?);
    let state = controller.layers.first()?.get(current)?;
    if state.blend.is_some() {
        return lane.mix.iter().find_map(|mixed| match &mixed.motion {
            Motion::Space(space) if space.state == current => space.reference,
            _ => None,
        });
    }
    node_in(world, entity, run.base, state.clip.as_ref())
}

/// The node `clip`, the clip id `id` names, is on the animator's graph under its root, as a clip
/// played on an animator no controller runs is: added to it the first time.
pub(crate) fn node_for(
    world: &mut World,
    entity: Entity,
    id: u64,
    clip: &Handle<AnimationClip>,
) -> Option<AnimationNodeIndex> {
    let played = world.get::<Played>(entity)?;
    if let Some(&node) = played.nodes.get(&clip.id()) {
        return Some(node);
    }
    let graph = played.graph.clone();
    let node =
        world.get_resource_mut::<Assets<AnimationGraph>>()?.get_mut(&graph).map(|mut graph| {
            let root = graph.root;
            graph.add_clip(clip.clone(), 1.0, root)
        })?;
    let mut played = world.get_mut::<Played>(entity)?;
    played.nodes.insert(clip.id(), node);
    played.clips.insert(node, id);
    Some(node)
}

/// Whether `clip` loops: as `looped` says, else as its model's import says, which until it has
/// landed is not known, and the node is settled once it is.
fn repeat_of(
    world: &mut World,
    entity: Entity,
    node: AnimationNodeIndex,
    clip: &Handle<AnimationClip>,
    looped: Option<bool>,
) -> RepeatAnimation {
    let own = world.get_resource::<ClipLoops>().and_then(|loops| loops.0.get(&clip.id()).copied());
    if let Some(mut played) = world.get_mut::<Played>(entity) {
        if looped.is_none() && own.is_none() {
            played.unsettled.insert(node);
        } else {
            played.unsettled.remove(&node);
        }
    }
    if looped.or(own).unwrap_or(false) { RepeatAnimation::Forever } else { RepeatAnimation::Never }
}

/// Fades `motion` in on the layer at `layer` — carried on from what it is drawn as where it is
/// drawn already — and everything else the layer draws out, each from what it is now, over
/// `seconds` along `curve`; with no motion, everything out. On the first layer, a clip playing that
/// nothing drawn names is faded out too.
fn fade_to(
    world: &World,
    entity: Entity,
    run: &mut Controlled,
    layer: usize,
    motion: Option<Motion>,
    seconds: f32,
    curve: Curve,
) {
    if layer == 0
        && let Some(player) = world.get::<AnimationPlayer>(entity)
    {
        let drawn = |node: AnimationNodeIndex| {
            run.layers.iter().flat_map(|lane| &lane.mix).any(|mixed| mixed.uses(node))
        };
        let strays: Vec<(AnimationNodeIndex, f32)> = player
            .playing_animations()
            .filter(|&(&node, _)| !drawn(node))
            .map(|(&node, playing)| (node, playing.weight()))
            .collect();
        for (node, weight) in strays {
            run.layers[0].mix.push(Mixed {
                motion: Motion::Clip(node),
                fade: Fade::new(weight, weight, 0.0, curve),
                weight,
            });
        }
    }

    let mix = &mut run.layers[layer].mix;
    let mut carried = false;
    for mixed in mix.iter_mut() {
        let into = motion.as_ref().is_some_and(|motion| motion.is(&mixed.motion));
        carried |= into;
        mixed.fade = Fade::new(mixed.weight, if into { 1.0 } else { 0.0 }, seconds, curve);
    }
    if !carried && let Some(motion) = motion {
        mix.push(Mixed { motion, fade: Fade::new(0.0, 1.0, seconds, curve), weight: 0.0 });
    }
}

/// Starts `node` on the layer at `layer` — over from its beginning where it is done or not
/// playing, carried on where it still plays — fading in over `seconds`, everything else the layer
/// draws fading out; lined up with what was drawn most by their sync markers. Gives how many laps
/// it had made as it began.
#[allow(clippy::too_many_arguments)]
fn bring_in(
    world: &mut World,
    entity: Entity,
    run: &mut Controlled,
    layer: usize,
    node: AnimationNodeIndex,
    clip: &Handle<AnimationClip>,
    repeat: RepeatAnimation,
    speed: f32,
    seconds: f32,
    curve: Curve,
) -> u32 {
    let before = if layer == 0 { main_of(world, entity, run) } else { None };
    let before = before.filter(|&main| main != node);
    let synced = (seconds > 0.0).then_some(before).flatten().and_then(|before| {
        sync::synced(world, entity, before, clip, repeat == RepeatAnimation::Forever)
    });

    let Some(mut player) = world.get_mut::<AnimationPlayer>(entity) else {
        return 0;
    };
    let afresh = player.animation(node).is_none_or(|playing| playing.is_finished());
    let playing = if afresh { player.start(node) } else { player.play(node) };
    playing.set_repeat(repeat).set_speed(speed * run.animator_speed);
    if afresh {
        playing.set_weight(0.0);
        if let Some(start) = synced {
            // Moved there without firing the events between its start and there (bevy_animation
            // 0.19.1, `src/lib.rs:693-701`).
            playing.set_seek_time(start);
        }
    }
    let laps = playing.completions();
    run.speeds.insert(node, speed);
    fade_to(world, entity, run, layer, Some(Motion::Clip(node)), seconds, curve);
    laps
}

/// Starts the blend space of the state at `to` of the layer at `layer` — carried on where it is
/// still drawn — fading in over `seconds`, everything else the layer draws fading out; its cycle
/// begins where the clip drawn most before is, if that is one of its own, else lined up with it by
/// their sync markers. Gives how many cycles it had made as it began.
#[allow(clippy::too_many_arguments)]
fn bring_in_space(
    world: &mut World,
    entity: Entity,
    run: &mut Controlled,
    controller: &LoadedController,
    found: &Found,
    layer: usize,
    to: usize,
    seconds: f32,
    curve: Curve,
) -> u32 {
    let into = Motion::Space(Space { state: to, ..Space::default() });
    let drawn = run.layers[layer].mix.iter().find_map(|mixed| match &mixed.motion {
        Motion::Space(space) if space.state == to => Some(space.laps),
        _ => None,
    });
    if let Some(laps) = drawn {
        fade_to(world, entity, run, layer, Some(into), seconds, curve);
        return laps;
    }

    let (Some(blend), Some(part)) =
        (controller.layers[layer][to].blend.as_ref(), part_of(run, layer))
    else {
        return 0;
    };
    let along = slots_of(found, layer, to).map_or(&[][..], |slots| &slots.along[..]);
    let mut space = Space { state: to, ..Space::default() };
    place_space(world, entity, part, &mut space, blend, along);

    let before = if layer == 0 { main_of(world, entity, run) } else { None };
    let start =
        before.map_or(0.0, |before| start_of(world, entity, &space, blend, before, seconds));
    let speed = controller.file.layers[layer].states[to].speed * run.animator_speed;
    pace_space(world, entity, &mut space, blend, speed, Some(start));
    fade_to(world, entity, run, layer, Some(Motion::Space(space)), seconds, curve);
    0
}

/// Where a blend space's cycle begins as it is faded into from the clip `before` drew most: where
/// that clip is, if it is one of its own; else, for a fade, where its clip drawn most is lined up
/// with it by their sync markers; else its beginning.
fn start_of(
    world: &World,
    entity: Entity,
    space: &Space,
    blend: &LoadedBlend,
    before: AnimationNodeIndex,
    seconds: f32,
) -> f32 {
    let lengths = durations(world, blend);
    let Some(player) = world.get::<AnimationPlayer>(entity) else {
        return 0.0;
    };
    if let Some(point) = space.nodes.iter().position(|&node| node == Some(before))
        && lengths[point] > 0.0
        && let Some(playing) = player.animation(before)
    {
        return if playing.is_finished() { 1.0 } else { playing.seek_time() / lengths[point] };
    }
    if seconds <= 0.0 {
        return 0.0;
    }
    let Some((point, node)) = most_drawn(space) else {
        return 0.0;
    };
    let (Some((_, clip)), true) = (&blend.clips[point], lengths[point] > 0.0) else {
        return 0.0;
    };
    let looped = player
        .animation(node)
        .is_some_and(|playing| playing.repeat_mode() == RepeatAnimation::Forever);
    sync::synced(world, entity, before, clip, looped).map_or(0.0, |start| start / lengths[point])
}

/// The point of a blend space drawn most, and its clip's node: of points as much, the first.
fn most_drawn(space: &Space) -> Option<(usize, AnimationNodeIndex)> {
    let mut most: Option<(usize, AnimationNodeIndex, f32)> = None;
    for (point, (node, &share)) in space.nodes.iter().zip(&space.shares).enumerate() {
        if let Some(node) = *node
            && most.is_none_or(|(.., best)| share > best)
        {
            most = Some((point, node, share));
        }
    }
    most.map(|(point, node, _)| (point, node))
}

/// How long each point's clip of `blend` is, in seconds; 0 for one not landed, or none.
fn durations(world: &World, blend: &LoadedBlend) -> Vec<f32> {
    let clips = world.get_resource::<Assets<AnimationClip>>();
    blend
        .clips
        .iter()
        .map(|clip| {
            clip.as_ref()
                .and_then(|(_, handle)| clips?.get(handle))
                .map_or(0.0, AnimationClip::duration)
        })
        .collect()
}

/// Moves each blend space the layer at `layer` draws on by a frame; see the module's notes. Gives
/// the clips they no longer draw.
fn step_spaces(
    world: &mut World,
    entity: Entity,
    run: &mut Controlled,
    controller: &LoadedController,
    found: &Found,
    layer: usize,
) -> Vec<AnimationNodeIndex> {
    let mut dropped = Vec::new();
    let (Some(states), Some(file), Some(part)) =
        (controller.layers.get(layer), controller.file.layers.get(layer), part_of(run, layer))
    else {
        return dropped;
    };
    let animator_speed = run.animator_speed;
    for mixed in &mut run.layers[layer].mix {
        let Motion::Space(space) = &mut mixed.motion else {
            continue;
        };
        let Some(blend) = states.get(space.state).and_then(|state| state.blend.as_ref()) else {
            continue;
        };
        let along = slots_of(found, layer, space.state).map_or(&[][..], |slots| &slots.along[..]);
        dropped.extend(place_space(world, entity, part, space, blend, along));
        let speed = file.states[space.state].speed * animator_speed;
        pace_space(world, entity, space, blend, speed, None);
    }
    dropped
}

/// A blend space's shares where its fields put it on the animator `entity`, and each of its clips
/// on the graph under the layer node `part` and playing. Gives the clips it no longer has.
fn place_space(
    world: &mut World,
    entity: Entity,
    part: AnimationNodeIndex,
    space: &mut Space,
    blend: &LoadedBlend,
    along: &[Slot],
) -> Vec<AnimationNodeIndex> {
    let mut at = [0.0; 2];
    for (axis, &slot) in along.iter().take(2).enumerate() {
        at[axis] = fields::read(world, entity, slot).map_or(0.0, |value| value as f32);
    }
    blend.shares(at, &mut space.shares);

    let before = std::mem::take(&mut space.nodes);
    for clip in &blend.clips {
        let node =
            clip.as_ref().and_then(|(id, handle)| node_under(world, entity, part, *id, handle));
        space.nodes.push(node);
    }
    for (point, node) in space.nodes.iter().enumerate() {
        let (Some(node), Some((_, clip))) = (*node, &blend.clips[point]) else {
            continue;
        };
        let playing = world
            .get::<AnimationPlayer>(entity)
            .is_some_and(|player| player.animation(node).is_some());
        if !playing {
            let repeat = repeat_of(world, entity, node, clip, None);
            if let Some(mut player) = world.get_mut::<AnimationPlayer>(entity) {
                player.start(node).set_weight(0.0).set_repeat(repeat);
            }
        }
    }
    before.into_iter().flatten().filter(|node| !space.nodes.contains(&Some(*node))).collect()
}

/// A blend space's clips kept in step at `speed`: its cycle begun at `start`, or read from the clip
/// drawn most on the last frame; every other clip put at the same fraction of its own length, and
/// each played at the pace that keeps it there.
fn pace_space(
    world: &mut World,
    entity: Entity,
    space: &mut Space,
    blend: &LoadedBlend,
    speed: f32,
    start: Option<f32>,
) {
    let lengths = durations(world, blend);
    let Some(mut player) = world.get_mut::<AnimationPlayer>(entity) else {
        return;
    };

    // How far through its cycle it is.
    let mut read_from = None;
    if let Some(start) = start {
        space.phase = start.clamp(0.0, 1.0);
    } else if let Some(reference) = space.reference
        && let Some(point) = space.nodes.iter().position(|&node| node == Some(reference))
        && lengths[point] > 0.0
        && let Some(playing) = player.animation(reference)
    {
        let now = if playing.is_finished() {
            1.0
        } else {
            (playing.seek_time() / lengths[point]).clamp(0.0, 1.0)
        };
        let round = if speed >= 0.0 { now < space.phase - 0.5 } else { now > space.phase + 0.5 };
        if round {
            space.laps += 1;
        }
        space.finished = playing.is_finished();
        space.phase = now;
        read_from = Some(reference);
    }

    // How long the cycle takes: each clip's length, weighed by its share.
    let cycle: f32 = space
        .nodes
        .iter()
        .zip(&space.shares)
        .zip(&lengths)
        .filter(|((node, _), _)| node.is_some())
        .map(|((_, share), length)| share * length)
        .sum();

    for (point, node) in space.nodes.iter().enumerate() {
        let Some(node) = *node else {
            continue;
        };
        let Some(playing) = player.animation_mut(node) else {
            continue;
        };
        let length = lengths[point];
        let pace = if cycle > 0.0 && length > 0.0 { length / cycle } else { 1.0 };
        playing.set_speed(speed * pace);
        if Some(node) != read_from && length > 0.0 && !playing.is_finished() {
            let phase = if playing.repeat_mode() == RepeatAnimation::Forever {
                space.phase.rem_euclid(1.0)
            } else {
                space.phase
            };
            // Put there without firing the events between, as Bevy moved it there already.
            playing.set_seek_time(phase * length);
        }
    }
    space.reference = most_drawn(space).map(|(_, node)| node);
}

/// Enters the state `to` of the layer at `layer`; see the module's notes.
#[allow(clippy::too_many_arguments)]
fn enter(
    world: &mut World,
    entity: Entity,
    run: &mut Controlled,
    controller: &Arc<LoadedController>,
    found: &Found,
    layer: usize,
    to: usize,
    after_action: bool,
) {
    let file = &controller.file.layers[layer];
    let lane = &run.layers[layer];
    let first =
        lane.current.is_none() && !after_action && lane.mix.is_empty() && (layer == 0 || run.fresh);
    let from = if after_action {
        None
    } else {
        lane.current.map(|current| file.states[current].name.as_str())
    };
    let (seconds, curve) =
        if first { (0.0, Curve::Linear) } else { file.fade_into(from, &file.states[to].name) };

    let state = &controller.layers[layer][to];
    let mut laps = 0;
    if state.blend.is_some() {
        laps = bring_in_space(world, entity, run, controller, found, layer, to, seconds, curve);
    } else if let (Some((id, clip)), Some(part)) = (&state.clip, part_of(run, layer)) {
        if let Some(node) = node_under(world, entity, part, *id, clip) {
            let repeat = repeat_of(world, entity, node, clip, None);
            let speed = file.states[to].speed;
            laps = bring_in(world, entity, run, layer, node, clip, repeat, speed, seconds, curve);
        }
    } else {
        // A state that plays nothing: everything fades out.
        fade_to(world, entity, run, layer, None, seconds, curve);
    }
    let lane = &mut run.layers[layer];
    lane.current = Some(to);
    lane.since = 0.0;
    lane.laps = laps;
    lane.ended = false;
}

/// Moves each fade of the layer at `layer` on by `seconds` and sets each of its clips' weight:
/// what it is of everything in the layer drawing it, times `scale`. A clip faded out, or `dropped`
/// by a blend space, is stopped once nothing draws it.
fn advance(
    world: &mut World,
    entity: Entity,
    run: &mut Controlled,
    layer: usize,
    seconds: f32,
    mut dropped: Vec<AnimationNodeIndex>,
    scale: f32,
) {
    let mix = &mut run.layers[layer].mix;
    for mixed in mix.iter_mut() {
        mixed.fade.elapsed += seconds;
        mixed.weight = mixed.fade.weight();
    }
    mix.retain(|mixed| {
        if !mixed.fade.gone() {
            return true;
        }
        match &mixed.motion {
            Motion::Clip(node) => dropped.push(*node),
            Motion::Space(space) => dropped.extend(space.nodes.iter().flatten()),
        }
        false
    });

    let mut weights: Vec<(AnimationNodeIndex, f32)> = Vec::with_capacity(mix.len() + 4);
    let mut add = |node: AnimationNodeIndex, weight: f32| match weights
        .iter_mut()
        .find(|(each, _)| *each == node)
    {
        Some((_, sum)) => *sum += weight,
        None => weights.push((node, weight)),
    };
    for mixed in mix.iter() {
        match &mixed.motion {
            Motion::Clip(node) => add(*node, mixed.weight),
            Motion::Space(space) => {
                for (node, share) in space.nodes.iter().zip(&space.shares) {
                    if let Some(node) = *node {
                        add(node, mixed.weight * share);
                    }
                }
            }
        }
    }

    if let Some(mut player) = world.get_mut::<AnimationPlayer>(entity) {
        for (node, weight) in weights {
            if let Some(playing) = player.animation_mut(node) {
                playing.set_weight(weight * scale);
            }
        }
    }
    let layers = std::mem::take(&mut run.layers);
    stop_unused(world, entity, run, &layers, dropped);
    run.layers = layers;
}

/// Plays a clip over the first layer's list of the animator `entity`, which a controller runs; see
/// the module's notes. `None` where the animator is not run by one, for [`super::play`] to play it
/// as it plays any. Before the controller is read, it waits to be played.
#[allow(clippy::too_many_arguments)]
pub(crate) fn play_over(
    world: &mut World,
    entity: Entity,
    action: u64,
    id: u64,
    clip: &Handle<AnimationClip>,
    seconds: f32,
    looped: Option<bool>,
    on: super::ActionOn,
) -> Option<()> {
    let animator = world.get::<Animator>(entity)?;
    if animator.controller == [0, 0] || !playing(world) {
        return None;
    }
    let speed = animator.speed;
    let mut run = take_run(world, entity);
    if run.animator_speed == 0.0 && run.controller.is_none() {
        run.animator_speed = speed;
    }
    if run.controller.is_none() {
        run.pending.push(Pending::Play { action, id, clip: clip.clone(), seconds, looped, on });
    } else {
        play_on(world, entity, &mut run, action, id, clip, seconds, looped, on);
    }
    put_run(world, entity, run);
    Some(())
}

/// Whether the game plays, or there is no game to say it does not: when controllers run.
fn playing(world: &World) -> bool {
    matches!(world.get_resource::<GamePlay>().map(GamePlay::mode), None | Some(GameMode::Playing))
}

/// The layer the key `key` names on the controller `run` runs, or the first, said once in the log
/// where it has none of the name.
fn layer_named(world: &mut World, run: &Controlled, key: u64) -> usize {
    let Some(controller) = &run.controller else {
        return 0;
    };
    if let Some(layer) = controller.layer_of(key) {
        return layer;
    }
    let said = world
        .get_resource_mut::<Controllers>()
        .is_some_and(|mut controllers| !controllers.unnamed.insert((run.file, key)));
    if !said {
        bevy_log::warn!(
            "A clip was played from code on a layer `{}` has none of the name, so it plays on its first",
            controller.path
        );
    }
    0
}

/// Plays the action `action` on the layer `on` names of the controller `run` runs; see the
/// module's notes.
#[allow(clippy::too_many_arguments)]
fn play_on(
    world: &mut World,
    entity: Entity,
    run: &mut Controlled,
    action: u64,
    id: u64,
    clip: &Handle<AnimationClip>,
    seconds: f32,
    looped: Option<bool>,
    on: super::ActionOn,
) {
    let layer = layer_named(world, run, on.layer);
    while run.layers.len() <= layer {
        run.layers.push(LayerRun::default());
    }
    // A layer that adds plays the clip relative to its first frame, as it does its states'.
    let adds = run.controller.as_ref().and_then(|controller| controller.file.layers.get(layer));
    let clip = match (&on.relative, adds) {
        (Some(relative), Some(file)) if layer > 0 && file.blending == Blending::Additive => {
            relative
        }
        _ => clip,
    };
    let part = if layer == 0 { base_of(world, entity, run) } else { part_of(run, layer) };
    let Some(node) = part.and_then(|part| node_under(world, entity, part, id, clip)) else {
        return;
    };
    let repeat = repeat_of(world, entity, node, clip, looped);
    let plays = |node: AnimationNodeIndex| {
        world
            .get::<AnimationPlayer>(entity)
            .and_then(|player| player.animation(node))
            .is_some_and(|playing| !playing.is_finished())
    };

    // The same clip carried on, as it is; one of a higher priority playing refuses it.
    let current = run.layers[layer].action.as_ref().map(|current| (current.node, current.priority));
    match current {
        Some((node_now, _)) if node_now == node && plays(node) => {
            if let Some(mut player) = world.get_mut::<AnimationPlayer>(entity)
                && let Some(playing) = player.animation_mut(node)
            {
                playing.set_repeat(repeat);
            }
            if let Some(current) = &mut run.layers[layer].action {
                current.ids.push(action);
                current.priority = current.priority.max(on.priority);
            }
            return;
        }
        Some((node_now, priority)) if priority > on.priority && plays(node_now) => {
            if let Some(mut played) = world.get_mut::<Played>(entity) {
                played.end([action], super::ActionState::Refused);
            }
            return;
        }
        _ => {}
    }

    if let Some(replaced) = run.layers[layer].action.take()
        && let Some(mut played) = world.get_mut::<Played>(entity)
    {
        played.end(replaced.ids, super::ActionState::Replaced);
    }
    bring_in(world, entity, run, layer, node, clip, repeat, 1.0, seconds, Curve::Linear);
    let lane = &mut run.layers[layer];
    lane.action = Some(Action { node, clip: id, ids: vec![action], priority: on.priority });
    lane.resume = false;
}

/// Stops what was played from code over the list of the layer `layer` names — every layer's for 0
/// — of the animator `entity`, which a controller runs, and has each list take over again. `false`
/// where the animator is not run by one.
pub(crate) fn stop_over(world: &mut World, entity: Entity, layer: u64) -> bool {
    let named = world.get::<Animator>(entity).is_some_and(|animator| animator.controller != [0, 0]);
    if !named || !world.get::<Controlled>(entity).is_some() {
        return false;
    }
    let mut run = take_run(world, entity);
    let only = (layer != 0).then(|| layer_named(world, &run, layer));
    let mut stopped = Vec::new();
    for (at, lane) in run.layers.iter_mut().enumerate() {
        if only.is_none_or(|only| only == at)
            && let Some(action) = lane.action.take()
        {
            stopped.extend(action.ids);
            lane.resume = true;
        }
    }
    run.pending.retain(|pending| match pending {
        Pending::Play { action, on, .. } if layer == 0 || on.layer == layer => {
            stopped.push(*action);
            false
        }
        _ => true,
    });
    if let Some(mut played) = world.get_mut::<Played>(entity) {
        played.end(stopped, super::ActionState::Stopped);
    }
    put_run(world, entity, run);
    true
}

/// Has the layer `layer` names of the animator `entity`, which a controller runs, weigh `weight`,
/// going there over `seconds`: at once where the controller has been read, else once it is.
/// `false` where the animator is not run by one as the game plays.
pub(crate) fn set_weight(
    world: &mut World,
    entity: Entity,
    layer: u64,
    weight: f32,
    seconds: f32,
) -> bool {
    let named = world.get::<Animator>(entity).is_some_and(|animator| animator.controller != [0, 0]);
    if !named || !playing(world) {
        return false;
    }
    let mut run = take_run(world, entity);
    if run.controller.is_none() {
        run.pending.push(Pending::Weight { layer, weight, seconds });
    } else {
        weigh(world, &mut run, layer, weight, seconds);
    }
    put_run(world, entity, run);
    true
}

/// Has the layer `layer` names weigh `weight`, from what it weighs now, over `seconds`. The first
/// layer's weight is never read: every other is laid over it.
fn weigh(world: &mut World, run: &mut Controlled, layer: u64, weight: f32, seconds: f32) {
    let at = layer_named(world, run, layer);
    let file = run.controller.as_ref().and_then(|controller| controller.file.layers.get(at));
    let Some(own) = file.map(|file| file.weight) else {
        return;
    };
    while run.layers.len() <= at {
        run.layers.push(LayerRun::default());
    }
    let lane = &mut run.layers[at];
    let now = lane.weight.as_ref().map_or(own, Fade::weight);
    lane.weight = Some(Fade::new(now, weight, seconds, Curve::Linear));
}

/// How the action `action` played on the animator `entity` is getting on, where a controller runs
/// it and it plays, or waits to; `None` otherwise, for its end to be read.
pub(crate) fn action_state(
    world: &World,
    entity: Entity,
    action: u64,
) -> Option<super::ActionState> {
    let run = world.get::<Controlled>(entity)?;
    let playing = run
        .layers
        .iter()
        .filter_map(|lane| lane.action.as_ref())
        .any(|each| each.ids.contains(&action))
        || run.pending.iter().any(
            |pending| matches!(pending, Pending::Play { action: each, .. } if *each == action),
        );
    playing.then_some(super::ActionState::Playing)
}

/// The clip an animator run by a controller draws most of now, for [`super::state`] to call its
/// main one; `None` for one not run by a controller.
pub(crate) fn main_clip(world: &World, entity: Entity) -> Option<Option<AnimationNodeIndex>> {
    let run = world.get::<Controlled>(entity)?;
    Some(main_of(world, entity, run))
}

/// One layer of an animator a controller runs, as the editor reads it. `#[repr(C)]`, 32 bytes,
/// mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct LayerReport {
    /// How many of the [`StateReport`]s that follow are this layer's.
    pub states: u32,
    /// The state it plays, by its place in the layer; -1 for none.
    pub current: i32,
    /// A clip played over it from code, by its id; 0 for none.
    pub action: u64,
    /// How much of what is drawn that clip is.
    pub action_weight: f32,
    /// That clip's priority.
    pub priority: i32,
    /// How much of the layer is laid over the layers under it: its weight times how far it is
    /// there; 1 for the first.
    pub weight: f32,
    /// Nothing; the layout's padding, written as zero.
    pub reserved: u32,
}

/// One state of a layer, as the editor reads it. `#[repr(C)]`, 20 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct StateReport {
    /// How much of what is drawn in its layer its clip, or its blend space, is.
    pub weight: f32,
    /// [`StateReport::HOLDS`], [`StateReport::PLAYS`], [`StateReport::WAITS`] and
    /// [`StateReport::BROKEN`].
    pub flags: u32,
    /// How many of the shares that follow the states are its blend space's points', in order; 0
    /// for a state that plays a clip.
    pub points: u32,
    /// Where its blend space's fields are: along its first, and its second on a plane.
    pub at: [f32; 2],
}

impl StateReport {
    /// Its condition held on the last frame run.
    pub const HOLDS: u32 = 1;
    /// It is the state its layer plays.
    pub const PLAYS: u32 = 2;
    /// It plays, and another is wanted, or none, that it may not be left for yet.
    pub const WAITS: u32 = 4;
    /// Its condition cannot be run, or its blend space placed: a mistake in it, or a field the
    /// world does not have.
    pub const BROKEN: u32 = 8;
}

/// What each layer of an animator run by a controller plays, then all their states in order, then
/// each blend space's points' shares where its fields are now.
pub type Report = (Vec<LayerReport>, Vec<StateReport>, Vec<f32>);

/// What the animator `entity` plays, layer by layer, as a controller runs it: each layer, all their
/// states in order, and the shares of each of their blend spaces' points, in order. Empty for an
/// animator no controller runs, or not run yet.
///
/// # Errors
///
/// As [`super::play`], for an entity that is not there or has no animator.
pub fn layers(world: &World, entity: Entity) -> AbyssResult<Report> {
    super::animator(world, entity)?;
    let Some(run) = world.get::<Controlled>(entity) else {
        return Ok(Report::default());
    };
    let Some(controller) = &run.controller else {
        return Ok(Report::default());
    };
    let found = world
        .get_resource::<Controllers>()
        .and_then(|controllers| controllers.found.get(&run.file))
        .map(|(_, found)| found.clone());
    let player = world.get::<AnimationPlayer>(entity);
    let weight_of = |node: Option<AnimationNodeIndex>| {
        node.and_then(|node| player.and_then(|player| player.animation(node)))
            .map_or(0.0, |playing| playing.weight())
    };

    let mut layers = Vec::new();
    let mut states = Vec::new();
    let mut shares = Vec::new();
    let mut each = Vec::new();
    for (at, loaded) in controller.layers.iter().enumerate() {
        let lane = run.layers.get(at);
        let part = part_of(run, at);
        let file = &controller.file.layers[at];
        // A layer that adds has its clips' weights times its own.
        let added = lane.map_or(file.weight, |lane| layer_weight(lane, file));
        let scale =
            if at > 0 && file.blending == Blending::Additive && added > 0.0 { added } else { 1.0 };
        for (index, state) in loaded.iter().enumerate() {
            let mut flags = 0;
            if lane.is_some_and(|lane| lane.holds.get(index) == Some(&true)) {
                flags |= StateReport::HOLDS;
            }
            if lane.is_some_and(|lane| lane.current == Some(index)) {
                flags |= StateReport::PLAYS;
                if lane.is_some_and(|lane| lane.waits) {
                    flags |= StateReport::WAITS;
                }
            }
            let slots = found.as_ref().and_then(|found| found.get(at)?.get(index));
            if state.condition.is_err() || slots.is_some_and(Result::is_err) {
                flags |= StateReport::BROKEN;
            }
            let mut report = StateReport { flags, ..StateReport::default() };
            match &state.blend {
                None => {
                    report.weight =
                        weight_of(node_in(world, entity, part, state.clip.as_ref())) / scale;
                }
                Some(blend) => {
                    if let Some(Ok(slots)) = slots {
                        for (axis, &slot) in slots.along.iter().take(2).enumerate() {
                            report.at[axis] =
                                fields::read(world, entity, slot).map_or(0.0, |value| value as f32);
                        }
                    }
                    blend.shares(report.at, &mut each);
                    report.points = each.len() as u32;
                    shares.extend_from_slice(&each);
                    report.weight = lane
                        .iter()
                        .flat_map(|lane| &lane.mix)
                        .filter(|mixed| matches!(&mixed.motion, Motion::Space(space) if space.state == index))
                        .map(|mixed| mixed.weight)
                        .sum();
                }
            }
            states.push(report);
        }
        let (action, action_weight, priority) = match lane.and_then(|lane| lane.action.as_ref()) {
            Some(action) => (action.clip, weight_of(Some(action.node)) / scale, action.priority),
            None => (0, 0.0, 0),
        };
        let weight = match (at, file.blending) {
            (0, _) => 1.0,
            (_, Blending::Override) => {
                run.stacked.get(at - 1).map_or(0.0, |stacked| stacked.written)
            }
            (_, Blending::Additive) => {
                lane.map_or(0.0, |lane| layer_weight(lane, file) * lane.presence())
            }
        };
        layers.push(LayerReport {
            states: loaded.len() as u32,
            current: lane.and_then(|lane| lane.current).map_or(-1, |current| current as i32),
            action,
            action_weight,
            priority,
            weight,
            reserved: 0,
        });
    }
    Ok((layers, states, shares))
}

/// Whether `text` is a condition a state can run in this world, or the mistake in it: what the
/// editor says under a condition as it is typed.
pub fn check_condition(world: &World, text: &str) -> Result<(), Mistake> {
    let condition = condition::parse(text)?;
    condition.check(&mut |name| fields::kind_of(world, name))?;
    condition.compile().map(|_| ())
}

/// Every field a condition can read in this world, and whether each is true or false rather than
/// a number; see [`fields`].
pub fn readable_fields(world: &World) -> Vec<(String, condition::Kind)> {
    fields::readable(world)
}

/// The component a field's path names: a game's by its full name, any other by its first word; see
/// [`fields`].
pub fn field_component<'a>(world: &World, name: &'a str) -> &'a str {
    fields::component_of(world, name)
}

#[cfg(test)]
mod tests;
