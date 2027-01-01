//! Tweens: a value of an entity's moved from where it is to where game code says, over some
//! seconds, by an ease.
//!
//! # What a tween is
//!
//! Data on the entity it moves ([`Tweens`]), so it goes with the entity: what it moves, where to,
//! how long, after how long, how it eases, how many times and whether it comes back. One system
//! moves every tween on ([`advance`]) and writes its values; game code starts one, asks how it is
//! getting on, and stops it ([`start`], [`state`], [`stop`]).
//!
//! # What it moves
//!
//! What a clip's curves write ([`crate::animation`]), by the same names, a number at a time - a
//! position's `x`, `y` and `z`, a color's `r`, `g`, `b` and `a` - all eased together: a number of a
//! game's component, a number, a color's part, a UI length or an angle of Bevy's or a plugin's, and
//! a rotation, a game's turn or a `Quat`, whole, along the shorter way round. Game code names them
//! by typed keys, which say which names a value is.
//!
//! # Against what else writes it
//!
//! A tween writes after the clips have written theirs, and after a UI document's style sheets,
//! where a clip's values are written again over them: what moves a value from code wins while it
//! runs. Once it ends, what it wrote stays, the clip writing the value again the next frame where
//! it animates it.
//!
//! What it leaves of a shown UI element's style - a length, a color, its opacity - is held over the
//! element's stylesheets as it ends or is stopped, as a browser's script setting an element's style
//! is ([`crate::ui::style::hold_places`]): a rule that selects it after, a hover's or a class's,
//! puts nothing back, until the game's code gives it back ([`crate::ui::style::clear`]).
//!
//! # Where it starts from
//!
//! Where the value is once its delay is over, unless game code says where; and a new tween of the
//! same value takes the place of the one running, from where that one left it. The same tween
//! asked for again, as game code that asks every frame does, goes on as it was.

use std::collections::{HashMap, VecDeque};
use std::mem::take;

use bevy_curve::Curve;
use bevy_curve::easing::EaseFunction;
use bevy_ecs::component::Component;
use bevy_ecs::entity::Entity;
use bevy_ecs::prelude::{Resource, World};
use bevy_ecs::reflect::ReflectComponent;
use bevy_ecs::schedule::IntoScheduleConfigs;
use bevy_math::Quat;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use crate::animation::values::{self, Held, Leaf, Place};
use crate::animation::{CurveTargets, game_turn, put_game_turn, write_field};
use crate::computed::ReflectComputed;
use crate::error::{AbyssError, AbyssResult};
use crate::material_values::MaterialValue;
use crate::model::animation::LengthUnit;

/// How many ended tweens are remembered, for game code to ask how each ended.
const ENDS_KEPT: usize = 1024;

/// How a tween eases from where it starts to where it goes: Robert Penner's eases, as Bevy has
/// them (bevy_curve 0.20.1, `src/easing.rs:473-760`), numbered as C#'s `Ease` is.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub enum Ease {
    /// At an even pace.
    Linear = 0,
    /// Slow at first, by the square of the time.
    InQuad = 1,
    /// Fast at first, slowing by the square of the time.
    OutQuad = 2,
    /// Slow at both ends, by the square of the time.
    InOutQuad = 3,
    /// Slow at first, by the cube of the time.
    InCubic = 4,
    /// Fast at first, slowing by the cube of the time.
    OutCubic = 5,
    /// Slow at both ends, by the cube of the time.
    InOutCubic = 6,
    /// Slow at first, by the fourth power of the time.
    InQuart = 7,
    /// Fast at first, slowing by the fourth power of the time.
    OutQuart = 8,
    /// Slow at both ends, by the fourth power of the time.
    InOutQuart = 9,
    /// Slow at first, by the fifth power of the time.
    InQuint = 10,
    /// Fast at first, slowing by the fifth power of the time.
    OutQuint = 11,
    /// Slow at both ends, by the fifth power of the time.
    InOutQuint = 12,
    /// Slow at first, along a quarter of a sine.
    InSine = 13,
    /// Fast at first, slowing along a quarter of a sine.
    OutSine = 14,
    /// Slow at both ends, along half a sine.
    InOutSine = 15,
    /// Barely moving, then very fast, exponentially.
    InExpo = 16,
    /// Very fast at first, then barely moving, exponentially.
    OutExpo = 17,
    /// Barely moving at both ends, very fast between.
    InOutExpo = 18,
    /// Slow at first, along a quarter of a circle.
    InCirc = 19,
    /// Fast at first, slowing along a quarter of a circle.
    OutCirc = 20,
    /// Slow at both ends, along two quarters of a circle.
    InOutCirc = 21,
    /// Backing off a little before it goes.
    InBack = 22,
    /// Going a little past the end, then back to it.
    OutBack = 23,
    /// Backing off before it goes, and past the end before it settles.
    InOutBack = 24,
    /// Winding up like a spring before it goes.
    InElastic = 25,
    /// Springing past the end and back, settling on it.
    OutElastic = 26,
    /// Springing at both ends.
    InOutElastic = 27,
    /// Bouncing off the start before it goes.
    InBounce = 28,
    /// Bouncing on the end, as a dropped ball does.
    OutBounce = 29,
    /// Bouncing at both ends.
    InOutBounce = 30,
    /// Slow at both ends, by smoothstep.
    SmoothStep = 31,
    /// Slow at both ends, more gently, by smootherstep.
    SmootherStep = 32,
}

impl Ease {
    /// The ease numbered `number`; none for a number C# gives none.
    #[must_use]
    pub fn from_number(number: u32) -> Option<Self> {
        use Ease::{
            InBack, InBounce, InCirc, InCubic, InElastic, InExpo, InOutBack, InOutBounce,
            InOutCirc, InOutCubic, InOutElastic, InOutExpo, InOutQuad, InOutQuart, InOutQuint,
            InOutSine, InQuad, InQuart, InQuint, InSine, Linear, OutBack, OutBounce, OutCirc,
            OutCubic, OutElastic, OutExpo, OutQuad, OutQuart, OutQuint, OutSine, SmoothStep,
            SmootherStep,
        };
        const ALL: [Ease; 33] = [
            Linear,
            InQuad,
            OutQuad,
            InOutQuad,
            InCubic,
            OutCubic,
            InOutCubic,
            InQuart,
            OutQuart,
            InOutQuart,
            InQuint,
            OutQuint,
            InOutQuint,
            InSine,
            OutSine,
            InOutSine,
            InExpo,
            OutExpo,
            InOutExpo,
            InCirc,
            OutCirc,
            InOutCirc,
            InBack,
            OutBack,
            InOutBack,
            InElastic,
            OutElastic,
            InOutElastic,
            InBounce,
            OutBounce,
            InOutBounce,
            SmoothStep,
            SmootherStep,
        ];
        ALL.get(number as usize).copied()
    }

    /// Bevy's function of it.
    fn function(self) -> EaseFunction {
        match self {
            Self::Linear => EaseFunction::Linear,
            Self::InQuad => EaseFunction::QuadraticIn,
            Self::OutQuad => EaseFunction::QuadraticOut,
            Self::InOutQuad => EaseFunction::QuadraticInOut,
            Self::InCubic => EaseFunction::CubicIn,
            Self::OutCubic => EaseFunction::CubicOut,
            Self::InOutCubic => EaseFunction::CubicInOut,
            Self::InQuart => EaseFunction::QuarticIn,
            Self::OutQuart => EaseFunction::QuarticOut,
            Self::InOutQuart => EaseFunction::QuarticInOut,
            Self::InQuint => EaseFunction::QuinticIn,
            Self::OutQuint => EaseFunction::QuinticOut,
            Self::InOutQuint => EaseFunction::QuinticInOut,
            Self::InSine => EaseFunction::SineIn,
            Self::OutSine => EaseFunction::SineOut,
            Self::InOutSine => EaseFunction::SineInOut,
            Self::InExpo => EaseFunction::ExponentialIn,
            Self::OutExpo => EaseFunction::ExponentialOut,
            Self::InOutExpo => EaseFunction::ExponentialInOut,
            Self::InCirc => EaseFunction::CircularIn,
            Self::OutCirc => EaseFunction::CircularOut,
            Self::InOutCirc => EaseFunction::CircularInOut,
            Self::InBack => EaseFunction::BackIn,
            Self::OutBack => EaseFunction::BackOut,
            Self::InOutBack => EaseFunction::BackInOut,
            Self::InElastic => EaseFunction::ElasticIn,
            Self::OutElastic => EaseFunction::ElasticOut,
            Self::InOutElastic => EaseFunction::ElasticInOut,
            Self::InBounce => EaseFunction::BounceIn,
            Self::OutBounce => EaseFunction::BounceOut,
            Self::InOutBounce => EaseFunction::BounceInOut,
            Self::SmoothStep => EaseFunction::SmoothStep,
            Self::SmootherStep => EaseFunction::SmootherStep,
        }
    }

    /// How far along the way it is `t` of the way through, `t` from 0 to 1: 0 at the start, 1 at
    /// the end, and in between as it eases, past either end for an ease that overshoots.
    #[must_use]
    pub fn at(self, t: f32) -> f32 {
        self.function().sample_clamped(t.clamp(0.0, 1.0))
    }
}

/// How a tween is getting on, or how it ended, numbered as C#'s `TweenState` is.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum TweenState {
    /// No tween of the world's has that id, or it ended too long ago to be remembered.
    Unknown = 0,
    /// Waiting for its delay, or moving.
    Running = 1,
    /// It got where it was going, or was made to ([`stop`] completing it).
    Done = 2,
    /// It was stopped where it was.
    Stopped = 3,
    /// A tween of the same value took its place.
    Replaced = 4,
    /// Its entity, or the component it moved, went.
    Gone = 5,
}

/// What a tween is asked to do: where to, how long, after how long, how it eases, how many times
/// and whether it comes back.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct TweenTiming {
    /// How long one way takes, in seconds; none goes there at once.
    pub seconds: f32,
    /// How long it waits before it starts, in seconds.
    pub delay: f32,
    /// How it eases.
    pub ease: Ease,
    /// How many times it goes, each way of a ping-pong one; none, for on and on until stopped.
    pub loops: u32,
    /// Whether every other time it goes back, from where it went to where it came from.
    pub ping_pong: bool,
    /// Whether it moves on by the real clock, as a paused game's does not.
    pub unscaled: bool,
}

/// The tweens moving an entity's values: data the system [`advance`] moves on.
///
/// The engine's to keep, as game code starts and stops them: marked computed, so a scene leaves it
/// out and the Inspector shows it only in its Debug view (see [`crate::computed`]). Reflected for
/// that mark alone, its tweens unseen, as their channels hold what reflection cannot.
#[derive(Component, Default, Reflect)]
#[reflect(Component, Default, Computed)]
pub struct Tweens(#[reflect(ignore)] Vec<Tween>);

/// One tween: what it moves, and how far it is.
struct Tween {
    id: u64,
    /// What it moves, its names as asked: what a new tween of the same value takes the place of.
    key: String,
    channels: Vec<Channel>,
    /// Where it goes, as asked: with [`timing`](Self::timing), what a tween asked for again is
    /// told apart by.
    to: Vec<f32>,
    /// Where it starts, where game code said; none from where the value is once it starts.
    from: Option<Vec<f32>>,
    timing: TweenTiming,
    /// Seconds since it was started, its delay among them.
    elapsed: f32,
    /// Whether it has read where it starts from: once its delay is over.
    started: bool,
}

/// One of the numbers, or the one rotation, a tween moves.
enum Channel {
    /// A number of a game's component, by its field.
    Game { field: String, from: f32, to: f32 },
    /// A game's turn, whole: a quaternion of its component's.
    GameTurn { turn: String, from: Quat, to: Quat },
    /// A number, a color's part, a UI length or an angle of Bevy's or a plugin's component.
    Reflected { field: String, place: Place, unit: LengthUnit, from: f32, to: f32 },
    /// A rotation of Bevy's or a plugin's component, whole.
    Turn { place: Place, from: Quat, to: Quat },
}

/// Every running tween's entity, or material, by its id, and how each ended tween ended.
#[derive(Resource, Default)]
pub struct TweenStates {
    next: u64,
    running: HashMap<u64, Moving>,
    ended: HashMap<u64, TweenState>,
    order: VecDeque<u64>,
}

/// What a running tween moves a value of.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Moving {
    /// An entity, its tween in the entity's [`Tweens`].
    Entity(Entity),
    /// A material, by the id game code knows it by, its tween in [`MaterialTweens`].
    Material(u64),
}

/// The tweens moving materials' values: a material is an asset, not an entity, so they are kept
/// here rather than on anything, and [`advance_materials`] moves them on.
#[derive(Resource, Default)]
pub struct MaterialTweens(Vec<MaterialTween>);

/// One tween of a material's value: what it moves, and how far it is.
struct MaterialTween {
    id: u64,
    /// The material, by the id game code knows it by.
    material: u64,
    /// What it moves, by its name: what a new tween of the same value takes the place of.
    name: String,
    value: MaterialValue,
    to: Vec<f32>,
    from: Option<Vec<f32>>,
    /// Where it started, read once its delay is over.
    start: Vec<f32>,
    timing: TweenTiming,
    elapsed: f32,
    started: bool,
}

impl TweenStates {
    fn end(&mut self, id: u64, state: TweenState) {
        self.running.remove(&id);
        if self.ended.insert(id, state).is_none() {
            self.order.push_back(id);
        }
        while self.order.len() > ENDS_KEPT {
            if let Some(oldest) = self.order.pop_front() {
                self.ended.remove(&oldest);
            }
        }
    }
}

/// Installs tweens into `app`: what they are, and the system moving them after clips and style
/// sheets have written theirs, before layout and before where everything is is worked out. Safe
/// to call more than once.
pub fn install(app: &mut bevy_app::App) {
    if app.world().contains_resource::<TweenStates>() {
        return;
    }
    app.init_resource::<TweenStates>();
    app.init_resource::<MaterialTweens>();
    app.register_type::<Tweens>();
    let moved = advance
        .after(crate::animation::AnimatorsSettled)
        .before(bevy_transform::TransformSystems::Propagate);
    #[cfg(feature = "ui")]
    let moved = moved
        .after(crate::animation::hold_curves)
        .before(bevy_ui::UiSystems::Content)
        .before(crate::ui::canvas::settle_styled);
    app.add_systems(bevy_app::PostUpdate, moved);
}

/// Starts a tween of `material`'s `value`, called `name`, to `to`, as `timing` says; from `from`,
/// or from what the material holds once its delay is over. A tween of the same value of the same
/// material running takes its place, ended as replaced, unless it is the same tween, which goes on
/// and whose id is given back.
///
/// The material itself is changed, for everything drawn with it: to tween one entity's alone, game
/// code gives it a copy first.
///
/// # Errors
///
/// [`AbyssError::InvalidAnimation`] for numbers that do not fit the value or are not numbers, and
/// timing that is not; [`AbyssError::AssetsNotEnabled`] in a world made without assets.
pub fn start_material(
    world: &mut World,
    material: u64,
    name: &str,
    value: MaterialValue,
    to: &[f32],
    from: Option<&[f32]>,
    timing: TweenTiming,
) -> AbyssResult<u64> {
    let refuse = |why: String| Err(AbyssError::InvalidAnimation(why));
    if !world.contains_resource::<MaterialTweens>() {
        return Err(AbyssError::AssetsNotEnabled);
    }
    if !(timing.seconds.is_finite() && timing.seconds >= 0.0)
        || !(timing.delay.is_finite() && timing.delay >= 0.0)
    {
        return refuse(format!(
            "A tween takes seconds and a delay of 0 or more, not {} and {}",
            timing.seconds, timing.delay
        ));
    }
    if to.iter().chain(from.unwrap_or(&[])).any(|number| !number.is_finite()) {
        return refuse("A tween goes to and from numbers, and one of them is not".to_owned());
    }
    let (to, from) = (value.fit(to), from.map(|from| value.fit(from)));
    if to.len() != value.count() || from.is_some_and(|from| from.len() != value.count()) {
        return refuse(format!(
            "`{name}` holds {} numbers, and a tween of it was given {}",
            value.count(),
            to.len()
        ));
    }

    let tweens = world.resource::<MaterialTweens>();
    if let Some(same) = tweens.0.iter().find(|tween| {
        tween.material == material
            && tween.name == name
            && tween.to == to
            && tween.from.as_deref() == from
            && tween.timing == timing
    }) {
        return Ok(same.id);
    }
    let replaced: Vec<u64> = tweens
        .0
        .iter()
        .filter(|tween| tween.material == material && tween.name == name)
        .map(|tween| tween.id)
        .collect();

    let mut states = world.resource_mut::<TweenStates>();
    for old in replaced {
        states.end(old, TweenState::Replaced);
    }
    states.next += 1;
    let id = states.next;
    states.running.insert(id, Moving::Material(material));

    let mut tweens = world.resource_mut::<MaterialTweens>();
    tweens.0.retain(|running| !(running.material == material && running.name == name));
    tweens.0.push(MaterialTween {
        id,
        material,
        name: name.to_owned(),
        value,
        to: to.to_vec(),
        from: from.map(<[f32]>::to_vec),
        start: Vec::new(),
        timing,
        elapsed: 0.0,
        started: false,
    });
    Ok(id)
}

/// Stops every tween of every material's, as a game played in an editor stops: unlike an entity's,
/// whose [`Tweens`] go with what the game gave the entity, a material's tweens are the world's and
/// would go on moving the material put back. How many there were.
pub fn stop_every_material(world: &mut World) -> usize {
    let Some(mut tweens) = world.get_resource_mut::<MaterialTweens>() else {
        return 0;
    };
    let stopped: Vec<u64> = take(&mut tweens.0).into_iter().map(|tween| tween.id).collect();
    let mut states = world.resource_mut::<TweenStates>();
    for &id in &stopped {
        states.end(id, TweenState::Stopped);
    }
    stopped.len()
}

/// Stops every tween moving `material`'s values where each is; how many there were.
pub fn stop_all_material(world: &mut World, material: u64) -> usize {
    let Some(mut tweens) = world.get_resource_mut::<MaterialTweens>() else {
        return 0;
    };
    let mut stopped = Vec::new();
    tweens.0.retain(|tween| {
        let mine = tween.material == material;
        if mine {
            stopped.push(tween.id);
        }
        !mine
    });
    let mut states = world.resource_mut::<TweenStates>();
    for &id in &stopped {
        states.end(id, TweenState::Stopped);
    }
    stopped.len()
}

/// Moves every material's tween on by its clock, writing where each eases to, and ends those that
/// got there; those whose material went end as gone. The last of [`advance`], so a material's
/// tweens move where an entity's do, ordered against every other system as that one is.
fn advance_materials(world: &mut World) {
    if world.get_resource::<MaterialTweens>().is_none_or(|tweens| tweens.0.is_empty()) {
        return;
    }
    let game = world.get_resource::<bevy_time::Time>().map_or(0.0, bevy_time::Time::delta_secs);
    let real = world
        .get_resource::<bevy_time::Time<bevy_time::Real>>()
        .map_or(game, bevy_time::Time::delta_secs);

    // Out of the resource while they move, as writing a material takes the world.
    let mut tweens = take(&mut world.resource_mut::<MaterialTweens>().0);
    let mut ended = Vec::new();
    tweens.retain_mut(|tween| {
        tween.elapsed += if tween.timing.unscaled { real } else { game };
        let into = tween.elapsed - tween.timing.delay;
        if into < 0.0 {
            return true;
        }
        if !begin_material(world, tween) {
            ended.push((tween.id, TweenState::Gone));
            return false;
        }
        let done = finished(&tween.timing, into);
        let at = if done { end_of(&tween.timing) } else { eased(&tween.timing, into) };
        if !write_material(world, tween, at) {
            ended.push((tween.id, TweenState::Gone));
            return false;
        }
        if done {
            ended.push((tween.id, TweenState::Done));
        }
        !done
    });

    // Tweens started while these moved, by a system writing a material, are kept after them.
    let mut held = world.resource_mut::<MaterialTweens>();
    tweens.append(&mut held.0);
    held.0 = tweens;
    let mut states = world.resource_mut::<TweenStates>();
    for (id, state) in ended {
        states.end(id, state);
    }
}

/// Reads where `tween` starts from, once: what game code said, or what the material holds now.
/// False once the material is gone.
fn begin_material(world: &World, tween: &mut MaterialTween) -> bool {
    if tween.started {
        return true;
    }
    tween.started = true;
    tween.start = match &tween.from {
        Some(given) => given.clone(),
        None => match tween.value.read(world) {
            Some(now) => now,
            None => return false,
        },
    };
    true
}

/// Writes `tween`'s value where it is `at` of the way from where it started to where it goes;
/// false once the material is gone.
fn write_material(world: &mut World, tween: &MaterialTween, at: f32) -> bool {
    let mut numbers = [0.0f32; 16];
    let count = tween.to.len().min(numbers.len());
    for (lane, slot) in numbers.iter_mut().enumerate().take(count) {
        let from = tween.start.get(lane).copied().unwrap_or(tween.to[lane]);
        *slot = from + (tween.to[lane] - from) * at;
    }
    tween.value.write(world, &numbers[..count])
}

/// Starts a tween of what `fields` name on `entity`, to `to`, as `timing` says; from `from`, or
/// from where the value is once its delay is over. Each field is one of a clip's names; each takes
/// one number of `to` and of `from`, or four for a rotation (X, Y, Z and W). A tween of the same
/// names running takes its place, ended as replaced, unless it is the same tween, which goes on
/// and whose id is given back.
///
/// # Errors
///
/// [`AbyssError::InvalidAnimation`] for a field a tween cannot move, one `entity` does not carry,
/// numbers that do not fit the fields or are not numbers, and timing that is not;
/// [`AbyssError::EntityNotFound`] for an entity that is not there; and
/// [`AbyssError::AssetsNotEnabled`] in a world made without assets, which has no clips and no
/// tweens either (see [`install`]).
pub fn start(
    world: &mut World,
    entity: Entity,
    fields: &[&str],
    to: &[f32],
    from: Option<&[f32]>,
    unit: LengthUnit,
    timing: TweenTiming,
) -> AbyssResult<u64> {
    let refuse = |why: String| Err(AbyssError::InvalidAnimation(why));
    if !world.contains_resource::<TweenStates>() {
        return Err(AbyssError::AssetsNotEnabled);
    }
    if fields.is_empty() {
        return refuse("A tween moves one value at least".to_owned());
    }
    if !(timing.seconds.is_finite() && timing.seconds >= 0.0)
        || !(timing.delay.is_finite() && timing.delay >= 0.0)
    {
        return refuse(format!(
            "A tween takes seconds and a delay of 0 or more, not {} and {}",
            timing.seconds, timing.delay
        ));
    }
    if to.iter().chain(from.unwrap_or(&[])).any(|number| !number.is_finite()) {
        return refuse("A tween goes to and from numbers, and one of them is not".to_owned());
    }
    if world.get_entity(entity).is_err() {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    }

    // The same tween asked again - as a system asks for the one it wants every frame - is the one
    // going on, found before any field is looked up: its numbers fit them when it started.
    let key = fields.join("\n");
    if let Some(same) = world.get::<Tweens>(entity).and_then(|tweens| {
        tweens.0.iter().find(|tween| {
            tween.key == key
                && tween.to == to
                && tween.from.as_deref() == from
                && tween.timing == timing
        })
    }) {
        return Ok(same.id);
    }

    let mut channels = Vec::with_capacity(fields.len());
    let mut taken = 0;
    for field in fields {
        let channel = channel(world, entity, field, unit)?;
        let wanted =
            if matches!(channel, Channel::GameTurn { .. } | Channel::Turn { .. }) { 4 } else { 1 };
        if to.len() < taken + wanted || from.is_some_and(|from| from.len() < taken + wanted) {
            return refuse(format!("A tween of {} is given too few numbers", fields.join(", ")));
        }
        channels.push(aimed(channel, &to[taken..taken + wanted]));
        taken += wanted;
    }
    if to.len() != taken || from.is_some_and(|from| from.len() != taken) {
        return refuse(format!("A tween of {} is given too many numbers", fields.join(", ")));
    }

    let replaced: Vec<u64> = world.get::<Tweens>(entity).map_or_else(Vec::new, |tweens| {
        tweens.0.iter().filter(|tween| tween.key == key).map(|tween| tween.id).collect()
    });
    let mut states = world.resource_mut::<TweenStates>();
    for old in replaced {
        states.end(old, TweenState::Replaced);
    }
    states.next += 1;
    let id = states.next;
    states.running.insert(id, Moving::Entity(entity));
    let tween = Tween {
        id,
        key,
        channels,
        to: to.to_vec(),
        from: from.map(<[f32]>::to_vec),
        timing,
        elapsed: 0.0,
        started: false,
    };
    if let Some(mut tweens) = world.get_mut::<Tweens>(entity) {
        tweens.0.retain(|running| running.key != tween.key);
        tweens.0.push(tween);
    } else {
        world.entity_mut(entity).insert(Tweens(vec![tween]));
    }
    Ok(id)
}

/// How the tween `id` is getting on, or how it ended.
#[must_use]
pub fn state(world: &World, id: u64) -> TweenState {
    let Some(states) = world.get_resource::<TweenStates>() else {
        return TweenState::Unknown;
    };
    if states.running.contains_key(&id) {
        TweenState::Running
    } else {
        states.ended.get(&id).copied().unwrap_or(TweenState::Unknown)
    }
}

/// Stops the tween `id` where it is, or, `complete`, at where it goes; nothing for one not
/// running. Whether one was.
pub fn stop(world: &mut World, id: u64, complete: bool) -> bool {
    let entity = match world
        .get_resource::<TweenStates>()
        .and_then(|states| states.running.get(&id).copied())
    {
        Some(Moving::Entity(entity)) => entity,
        Some(Moving::Material(_)) => return stop_material(world, id, complete),
        None => return false,
    };
    let Some(mut tween) = world.get_mut::<Tweens>(entity).and_then(|mut tweens| {
        let at = tweens.0.iter().position(|tween| tween.id == id)?;
        Some(tweens.0.remove(at))
    }) else {
        world.resource_mut::<TweenStates>().end(id, TweenState::Gone);
        return false;
    };
    if complete {
        begin(world, entity, &mut tween);
        write(world, entity, &tween.channels, end_of(&tween.timing));
    }
    // One stopped in its delay wrote nothing to leave.
    if tween.started {
        leave(world, entity, &tween.channels);
    }
    if world.get::<Tweens>(entity).is_some_and(|tweens| tweens.0.is_empty()) {
        world.entity_mut(entity).remove::<Tweens>();
    }
    world
        .resource_mut::<TweenStates>()
        .end(id, if complete { TweenState::Done } else { TweenState::Stopped });
    true
}

/// [`stop`] for a tween of a material's value.
fn stop_material(world: &mut World, id: u64, complete: bool) -> bool {
    let Some(mut tween) = world.get_resource_mut::<MaterialTweens>().and_then(|mut tweens| {
        let at = tweens.0.iter().position(|tween| tween.id == id)?;
        Some(tweens.0.remove(at))
    }) else {
        world.resource_mut::<TweenStates>().end(id, TweenState::Gone);
        return false;
    };
    let gone = complete
        && !(begin_material(world, &mut tween)
            && write_material(world, &tween, end_of(&tween.timing)));
    let state = if gone {
        TweenState::Gone
    } else if complete {
        TweenState::Done
    } else {
        TweenState::Stopped
    };
    world.resource_mut::<TweenStates>().end(id, state);
    !gone
}

/// Stops every tween moving `entity`'s values where each is; how many there were.
pub fn stop_all(world: &mut World, entity: Entity) -> usize {
    let Some(tweens) = world.get_entity_mut(entity).ok().and_then(|mut held| held.take::<Tweens>())
    else {
        return 0;
    };
    let mut states = world.resource_mut::<TweenStates>();
    for tween in &tweens.0 {
        states.end(tween.id, TweenState::Stopped);
    }
    for tween in tweens.0.iter().filter(|tween| tween.started) {
        leave(world, entity, &tween.channels);
    }
    tweens.0.len()
}

/// Moves every tween on by its clock, writing where each eases to, and ends those that got there;
/// those whose entity or component went end as gone; then every material's tween, as [`advance_materials`]
/// does.
pub fn advance(world: &mut World) {
    let game = world.get_resource::<bevy_time::Time>().map_or(0.0, bevy_time::Time::delta_secs);
    let real = world
        .get_resource::<bevy_time::Time<bevy_time::Real>>()
        .map_or(game, bevy_time::Time::delta_secs);

    let moving: Vec<Entity> =
        world.query_filtered::<Entity, bevy_ecs::query::With<Tweens>>().iter(world).collect();
    for entity in moving {
        // Out of the component while they move, as writing their values takes the whole world;
        // taking the component itself would move the entity between tables twice a frame.
        let Some(mut tweens) = world.get_mut::<Tweens>(entity).map(|mut held| take(&mut held.0))
        else {
            continue;
        };
        let mut ended = Vec::new();
        tweens.retain_mut(|tween| {
            tween.elapsed += if tween.timing.unscaled { real } else { game };
            let into = tween.elapsed - tween.timing.delay;
            if into < 0.0 {
                return true;
            }
            begin(world, entity, tween);
            let done = finished(&tween.timing, into);
            let at = if done { end_of(&tween.timing) } else { eased(&tween.timing, into) };
            write(world, entity, &tween.channels, at);
            if done {
                leave(world, entity, &tween.channels);
                ended.push(tween.id);
            }
            !done
        });
        let mut states = world.resource_mut::<TweenStates>();
        for id in ended {
            states.end(id, TweenState::Done);
        }
        if tweens.is_empty() {
            world.entity_mut(entity).remove::<Tweens>();
        } else if let Some(mut held) = world.get_mut::<Tweens>(entity) {
            held.0 = tweens;
        }
    }

    // Those whose entity went, or that game code took the component of.
    let gone: Vec<u64> = {
        let states = world.resource::<TweenStates>();
        states
            .running
            .iter()
            .filter(|&(id, moving)| match *moving {
                Moving::Entity(entity) => world
                    .get::<Tweens>(entity)
                    .is_none_or(|tweens| tweens.0.iter().all(|tween| tween.id != *id)),
                Moving::Material(_) => false,
            })
            .map(|(&id, _)| id)
            .collect()
    };
    let mut states = world.resource_mut::<TweenStates>();
    for id in gone {
        states.end(id, TweenState::Gone);
    }

    advance_materials(world);
}

/// What `field` names on `entity`, its start and end not yet known.
fn channel(world: &World, entity: Entity, field: &str, unit: LengthUnit) -> AbyssResult<Channel> {
    let refuse = |why: String| AbyssError::InvalidAnimation(why);
    if let Some(targets) = world.get_resource::<CurveTargets>()
        && let Some((component, _)) = targets.split(field)
    {
        let Some((id, _)) = targets.get(component) else {
            return Err(refuse(format!("No component is named {component}")));
        };
        let id = *id;
        if world.get_entity(entity).is_ok_and(|held| !held.contains_id(id)) {
            return Err(refuse(format!(
                "The entity carries no {component}, whose {field} a tween would move"
            )));
        }
        if targets.turn_slots(field).is_some() {
            return Ok(Channel::GameTurn {
                turn: field.to_owned(),
                from: Quat::IDENTITY,
                to: Quat::IDENTITY,
            });
        }
        crate::animation::fields::find(world, field).map_err(refuse)?;
        return Ok(Channel::Game { field: field.to_owned(), from: 0.0, to: 0.0 });
    }

    let place = values::find(world, field).map_err(refuse)?;
    if place.read(world, entity).is_none() {
        return Err(refuse(format!("The entity carries nothing {field} names")));
    }
    Ok(if place.leaf == Leaf::Turn {
        Channel::Turn { place, from: Quat::IDENTITY, to: Quat::IDENTITY }
    } else {
        Channel::Reflected { field: field.to_owned(), place, unit, from: 0.0, to: 0.0 }
    })
}

/// `channel` going to `to`: one number, or a rotation's four.
fn aimed(channel: Channel, to: &[f32]) -> Channel {
    let turn = || Quat::from_xyzw(to[0], to[1], to[2], to[3]).normalize();
    match channel {
        Channel::Game { field, from, .. } => Channel::Game { field, from, to: to[0] },
        Channel::GameTurn { turn: name, from, .. } => {
            Channel::GameTurn { turn: name, from, to: turn() }
        }
        Channel::Reflected { field, place, unit, from, .. } => {
            Channel::Reflected { field, place, unit, from, to: to[0] }
        }
        Channel::Turn { place, from, .. } => Channel::Turn { place, from, to: turn() },
    }
}

/// Reads where `tween` starts from, once: what game code said, or where each value is now.
fn begin(world: &World, entity: Entity, tween: &mut Tween) {
    if tween.started {
        return;
    }
    tween.started = true;
    let mut given = tween.from.as_deref();
    for channel in &mut tween.channels {
        let mut next = |count: usize| -> Option<&[f32]> {
            let (taken, rest) = given?.split_at(count);
            given = Some(rest);
            Some(taken)
        };
        match channel {
            Channel::Game { field, from, .. } => {
                *from = next(1).map_or_else(|| game_value(world, entity, field), |given| given[0]);
            }
            Channel::GameTurn { turn, from, .. } => {
                *from = next(4).map_or_else(
                    || game_turn(world, entity, turn).unwrap_or(Quat::IDENTITY),
                    |given| Quat::from_xyzw(given[0], given[1], given[2], given[3]).normalize(),
                );
            }
            Channel::Reflected { field, unit, to, from, .. } => {
                *from = next(1).map_or_else(
                    || match values::shown(world, entity, field) {
                        Ok(Some((value, shown))) if shown == *unit => value,
                        // A length in another unit than the tween's cannot be told in it without
                        // the layout: it starts where it goes.
                        Ok(Some(_)) => *to,
                        _ => 0.0,
                    },
                    |given| given[0],
                );
            }
            Channel::Turn { place, from, .. } => {
                *from = next(4).map_or_else(
                    || match place.read(world, entity) {
                        Some(Held::Turn(rotation)) => rotation,
                        _ => Quat::IDENTITY,
                    },
                    |given| Quat::from_xyzw(given[0], given[1], given[2], given[3]).normalize(),
                );
            }
        }
    }
}

/// A number of a game's component as `entity` holds it; 0 where it holds none.
fn game_value(world: &World, entity: Entity, field: &str) -> f32 {
    #[allow(clippy::cast_possible_truncation)]
    crate::animation::fields::find(world, field)
        .ok()
        .and_then(|slot| crate::animation::fields::read(world, entity, slot))
        .map_or(0.0, |value| value as f32)
}

/// Writes each of `channels` where it is `at` of the way from where it started to where it goes.
fn write(world: &mut World, entity: Entity, channels: &[Channel], at: f32) {
    for channel in channels {
        match channel {
            Channel::Game { field, from, to, .. } => {
                write_field(world, entity, field, from + (to - from) * at);
            }
            Channel::GameTurn { turn, from, to } => {
                put_game_turn(world, entity, turn, from.slerp(*to, at));
            }
            Channel::Reflected { place, unit, from, to, .. } => {
                let Some(base) = place.read(world, entity) else {
                    continue;
                };
                let value = from + (to - from) * at;
                place.write(world, entity, place.with(base, value, *unit));
            }
            Channel::Turn { place, from, to } => {
                place.write(world, entity, Held::Turn(from.slerp(*to, at)));
            }
        }
    }
}

/// Holds what `channels` wrote of a UI element over its stylesheets' rules, as their tween ends or is
/// stopped, as the game's code setting its style is ([`crate::ui::style::hold_places`]). Nothing of
/// what is no element of a document shown, nor of a game's own numbers, which no sheet styles.
fn leave(world: &mut World, entity: Entity, channels: &[Channel]) {
    #[cfg(feature = "ui")]
    {
        let places: Vec<&Place> = channels
            .iter()
            .filter_map(|channel| match channel {
                Channel::Reflected { place, .. } | Channel::Turn { place, .. } => Some(place),
                Channel::Game { .. } | Channel::GameTurn { .. } => None,
            })
            .collect();
        crate::ui::style::hold_places(world, entity, &places);
    }
    #[cfg(not(feature = "ui"))]
    let _ = (world, entity, channels);
}

/// Whether a tween `into` seconds past its delay has gone as many times as it goes.
fn finished(timing: &TweenTiming, into: f32) -> bool {
    timing.loops > 0 && (timing.seconds <= 0.0 || into >= timing.seconds * timing.loops as f32)
}

/// How far along the way a tween `into` seconds past its delay is: where its ease has it in the
/// time it is going, back the other way every other time where it ping-pongs.
fn eased(timing: &TweenTiming, into: f32) -> f32 {
    if timing.seconds <= 0.0 {
        return end_of(timing);
    }
    let times = (into / timing.seconds).floor();
    let through = (into - times * timing.seconds) / timing.seconds;
    #[allow(clippy::cast_possible_truncation, clippy::cast_sign_loss)]
    let back = timing.ping_pong && (times as u64) % 2 == 1;
    timing.ease.at(if back { 1.0 - through } else { through })
}

/// Where a tween ends: where it goes, or where it came from for a ping-pong one that went an even
/// number of times.
fn end_of(timing: &TweenTiming) -> f32 {
    if timing.ping_pong && timing.loops.is_multiple_of(2) && timing.loops > 0 { 0.0 } else { 1.0 }
}

#[cfg(test)]
mod tests;
