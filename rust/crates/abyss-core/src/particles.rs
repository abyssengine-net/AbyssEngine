//! Particles: a Particle Emitter on an entity sends out particles, each living a while, moving and
//! drawn as a small picture facing whoever looks at it — fire, smoke, sparks, dust.
//!
//! # Simulated here, on the CPU
//!
//! Each emitter's particles are numbers the engine moves every frame ([`simulate`]): tens of
//! thousands at most, which a frame's CPU time affords and which a game's code can read and steer.
//! Millions on the GPU would be a component of its own.
//!
//! # What an emitter says, and what it does
//!
//! [`ParticleEmitter`] is what a person sets and a scene saves: how long it emits and whether it
//! loops, what each particle starts as, how many come out and from where, and how they are drawn. A
//! number a particle starts with is a [`ParticleNumber`] — one, or one picked between two — and a
//! color a [`ParticleColor`].
//!
//! What it does lives elsewhere: the particles and how far through its cycle it is are kept on an
//! entity of the engine's own beside it ([`simulate::ParticleRun`]), which no scene saves, no Stop
//! puts back and no Duplicate copies. An emitter with none is given one; one whose emitter is gone,
//! or switched off, goes with its particles.
//!
//! # When it plays
//!
//! While the game plays: as play starts, an emitter that plays on awake starts, as does one spawned
//! while the game plays; and every particle goes as play stops. A game's code plays, stops and emits
//! from C# (`world.Particles`) and from Rust ([`GameParticles`]), asking through
//! [`ParticleRequests`], which the engine acts on once a frame.
//!
//! **While the game is edited, the editor plays what is picked** ([`ParticlePreview`]): the
//! emitters on the entities picked and on every entity under them, each from its start whatever its
//! Play On Awake says, so an effect made of several emitters plays together; held while the editor
//! pauses them, started again as it asks and as the picks change. Nothing a game asks is done then,
//! and the runs are the editor's alone: every one goes as play starts, and as it stops. A
//! sub-emitter picked plays its whole effect, from the emitter at its top.
//!
//! # Sub-emitters
//!
//! An emitter with a Sub Emitter module, under another, plays at what the other's particles do —
//! as each is sent out, meets something or dies — and never of its own accord ([`subemitter`]).
//!
//! # Trails
//!
//! With a Trails module an emitter's particles leave ribbons behind them, or have one drawn through
//! them, with a texture and a material of their own ([`trails`]).
//!
//! # Force fields
//!
//! With an External Forces module an emitter's particles are pushed, pulled, swirled and slowed by
//! the Particle Force Fields they pass through, on the layers its Influenced By counts ([`field`]).
//!
//! # Drawn as one mesh an emitter
//!
//! Its particles are one mesh, made again each frame they move ([`draw`]): in 3D a square each,
//! turned to face the camera drawing it by the engine's particle shader, so the Scene panel and the
//! Game view each see them face on; flat, among sprites, by a 2D camera, by its sorting layer and
//! order as a sprite is. Each square shows the emitter's texture ([`texture`]) — a soft white dot
//! until it is given one — or one tile of it at a time ([`ParticleSheet`]), and is drawn as its
//! [`ParticleRenderMode`] says: facing the camera, drawn out along the way it goes, lying flat, or
//! standing upright. In 3D a material file may say how they look instead ([`material`]): lit or not
//! as Bevy's own surface draws a mesh, or by a game's shader.

use std::sync::{Mutex, MutexGuard, PoisonError};

use bevy_app::{App, PostUpdate};
use bevy_color::Color;
use bevy_ecs::prelude::*;
use bevy_ecs::system::SystemParam;
use bevy_platform::collections::HashMap;
use bevy_reflect::Reflect;
use bevy_reflect::prelude::ReflectDefault;
use bevy_transform::TransformSystems;

use crate::hint::{LayerMaskRef, Range, SortingLayerRef, Tooltip, VariantDefault};

pub mod colliders;
pub mod collision;
pub mod curve;
pub mod draw;
pub mod field;
pub mod material;
pub mod mesh;
pub mod simulate;
pub mod subemitter;
pub mod texture;
pub mod trails;

pub use curve::{ParticleCurve, ParticleKey, ParticleKeyMode};

/// A number a particle is given: one for them all, or each one picked between two; or one that
/// changes along a curve — over an emitter's cycle as particles are sent out, or over a particle's
/// life as it lives — or one picked between two curves.
#[derive(Debug, Clone, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub enum ParticleNumber {
    /// The same for every particle.
    Constant(f32),
    /// Picked for each particle, evenly, between the two.
    RandomBetween {
        /// The least it is.
        min: f32,
        /// The most it is.
        max: f32,
    },
    /// Along a curve.
    Curve(ParticleCurve),
    /// Picked for each particle between two curves, where it stays between them.
    RandomBetweenCurves {
        /// The curve it is at least.
        min: ParticleCurve,
        /// The curve it is at most.
        max: ParticleCurve,
    },
}

impl Default for ParticleNumber {
    fn default() -> Self {
        Self::Constant(0.0)
    }
}

impl ParticleNumber {
    /// The number `t` of the way along — through a cycle, or a particle's life, from zero to one —
    /// for a particle whose `roll`, from zero to one, says where between two it is.
    pub fn at(&self, t: f32, roll: f32) -> f32 {
        match self {
            Self::Constant(value) => *value,
            Self::RandomBetween { min, max } => min + ((max - min) * roll),
            Self::Curve(curve) => curve.at(t),
            Self::RandomBetweenCurves { min, max } => {
                let (low, high) = (min.at(t), max.at(t));
                low + ((high - low) * roll)
            }
        }
    }

    /// The most it can be, anywhere along it, which a cycle's emission is bounded by.
    pub fn most(&self) -> f32 {
        match self {
            Self::Constant(value) => *value,
            Self::RandomBetween { min, max } => min.max(*max),
            Self::Curve(curve) => curve.most(),
            Self::RandomBetweenCurves { min, max } => min.most().max(max.most()),
        }
    }
}

/// A color a particle is given: one for them all, or each one picked between two; or one that
/// changes along a gradient — over an emitter's cycle, or over a particle's life — or one picked
/// between two gradients.
#[derive(Debug, Clone, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub enum ParticleColor {
    /// The same for every particle.
    Constant(Color),
    /// Picked for each particle between the two, mixed in linear light.
    RandomBetween {
        /// One end.
        a: Color,
        /// The other.
        b: Color,
    },
    /// Along a gradient.
    Gradient(ParticleGradient),
    /// Picked for each particle between two gradients, where it stays between them.
    RandomBetweenGradients {
        /// One end.
        a: ParticleGradient,
        /// The other.
        b: ParticleGradient,
    },
}

impl Default for ParticleColor {
    fn default() -> Self {
        Self::Constant(Color::WHITE)
    }
}

impl ParticleColor {
    /// The color `t` of the way along — through a cycle, or a particle's life, from zero to one —
    /// in linear light, for a particle whose `roll`, from zero to one, says where between two it is.
    pub fn at(&self, t: f32, roll: f32) -> bevy_color::LinearRgba {
        use bevy_color::Mix;
        match self {
            Self::Constant(color) => color.to_linear(),
            Self::RandomBetween { a, b } => a.to_linear().mix(&b.to_linear(), roll),
            Self::Gradient(gradient) => gradient.at(t),
            Self::RandomBetweenGradients { a, b } => a.at(t).mix(&b.at(t), roll),
        }
    }
}

/// A color along a span from 0 to 1 — an emitter's cycle, a particle's life — by keys it passes
/// through, mixed in linear light between them.
#[derive(Debug, Clone, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleGradient {
    /// Its keys, in the order of their times.
    pub keys: Vec<ParticleColorKey>,
}

/// A key of a [`ParticleGradient`]: where along it, and what color, how opaque, it is there.
#[derive(Debug, Clone, Copy, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleColorKey {
    /// Where along it, from 0 to 1.
    pub time: f32,
    /// The color there, and how opaque.
    pub color: Color,
}

impl Default for ParticleColorKey {
    fn default() -> Self {
        Self { time: 0.0, color: Color::WHITE }
    }
}

impl Default for ParticleGradient {
    /// White and opaque all the way along.
    fn default() -> Self {
        Self {
            keys: vec![
                ParticleColorKey { time: 0.0, color: Color::WHITE },
                ParticleColorKey { time: 1.0, color: Color::WHITE },
            ],
        }
    }
}

impl ParticleGradient {
    /// The color `t` of the way along, in linear light; white for a gradient with no keys.
    pub fn at(&self, t: f32) -> bevy_color::LinearRgba {
        use bevy_color::Mix;
        let keys = &self.keys;
        let (Some(first), Some(last)) = (keys.first(), keys.last()) else {
            return bevy_color::LinearRgba::WHITE;
        };
        if t <= first.time {
            return first.color.to_linear();
        }
        if t >= last.time {
            return last.color.to_linear();
        }

        let after = keys.partition_point(|key| key.time <= t).clamp(1, keys.len() - 1);
        let (from, to) = (keys[after - 1], keys[after]);
        let span = to.time - from.time;
        let share = if span <= f32::EPSILON { 1.0 } else { (t - from.time) / span };
        from.color.to_linear().mix(&to.color.to_linear(), share)
    }
}

/// A way along each axis, each a [`ParticleNumber`], in a space: what Velocity over Lifetime adds to a
/// particle's speed, and Force over Lifetime to how it speeds up.
#[derive(Debug, Clone, PartialEq, Default, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleAxes {
    /// Along X.
    pub x: ParticleNumber,
    /// Along Y.
    pub y: ParticleNumber,
    /// Along Z.
    pub z: ParticleNumber,
    /// Whose axes: the emitter's, or the world's.
    pub space: ParticleSpace,
}

/// Noise that moves particles as smoke and fire are moved: a smooth field of ways, the same for
/// particles near each other, drifting as time goes by.
#[derive(Debug, Clone, Copy, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleNoise {
    /// How far it moves a particle each second at most, in units.
    pub strength: f32,
    /// How fine it is: how many times it changes way across a unit.
    pub frequency: f32,
    /// How fast it drifts, in its own units a second.
    pub scroll_speed: f32,
}

impl Default for ParticleNoise {
    fn default() -> Self {
        Self { strength: 1.0, frequency: 0.5, scroll_speed: 0.5 }
    }
}

/// Where particles are sent out from, in the emitter's own space, and which way.
///
/// Up is the emitter's +Y: a cone opens upward, a hemisphere is its upper half, and a box and an
/// edge send particles up. A circle and an edge lie in its XY plane, where a 2D game is.
///
/// Each shape picked starts a unit across from its middle, or a unit each way for a box, all of it
/// sending particles, as its [`VariantDefault`]s say: a cone as the emitter's starts, a circle all
/// the way round, an edge two units long, as wide as the cone's disc.
#[derive(Debug, Clone, Copy, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub enum ParticleShape {
    /// From a disc, outward and up, as from a nozzle.
    Cone {
        /// How far from straight up it opens at its rim, in degrees.
        #[reflect(@VariantDefault(25.0))]
        angle: f32,
        /// How wide the disc they come from is.
        #[reflect(@VariantDefault(1.0))]
        radius: f32,
        /// How much of the disc, in from its rim: 1 all of it, 0 its rim alone.
        #[reflect(@VariantDefault(1.0))]
        thickness: f32,
    },
    /// From a ball, outward.
    Sphere {
        /// How big it is.
        #[reflect(@VariantDefault(1.0))]
        radius: f32,
        /// How much of it, in from its surface: 1 all of it, 0 its surface alone.
        #[reflect(@VariantDefault(1.0))]
        thickness: f32,
    },
    /// From a ball's upper half, outward.
    Hemisphere {
        /// How big it is.
        #[reflect(@VariantDefault(1.0))]
        radius: f32,
        /// How much of it, in from its surface: 1 all of it, 0 its surface alone.
        #[reflect(@VariantDefault(1.0))]
        thickness: f32,
    },
    /// From a box, up.
    Box {
        /// Along X.
        #[reflect(@VariantDefault(1.0))]
        width: f32,
        /// Along Y.
        #[reflect(@VariantDefault(1.0))]
        height: f32,
        /// Along Z.
        #[reflect(@VariantDefault(1.0))]
        depth: f32,
    },
    /// From a disc in the XY plane, outward from its middle.
    Circle {
        /// How big it is.
        #[reflect(@VariantDefault(1.0))]
        radius: f32,
        /// How much of it, in from its rim: 1 all of it, 0 its rim alone.
        #[reflect(@VariantDefault(1.0))]
        thickness: f32,
        /// How much of the way round, in degrees, from +X toward +Y.
        #[reflect(@VariantDefault(360.0))]
        arc: f32,
    },
    /// From a line along X, up.
    Edge {
        /// How long it is.
        #[reflect(@VariantDefault(2.0))]
        length: f32,
    },
}

impl Default for ParticleShape {
    fn default() -> Self {
        Self::Cone { angle: 25.0, radius: 1.0, thickness: 1.0 }
    }
}

/// Which space particles move in once they are out.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum ParticleSpace {
    /// The emitter's: they go where it goes, as the flame of a torch somebody carries.
    #[default]
    Local = 0,
    /// The world's: they stay where they were sent out, as the smoke behind a car.
    World = 1,
}

/// How particles are drawn over what is behind them.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum ParticleBlending {
    /// Over it, as far as each is opaque: smoke, dust, leaves.
    #[default]
    Alpha = 0,
    /// Added to it, so they glow and brighten where they overlap: fire, sparks, magic.
    Additive = 1,
    /// Solid, hiding what is behind them, the nearest drawn wherever they cross — each other, a
    /// ribbon itself, anything else — where their texture is at least half opaque, and cut away
    /// where it is less: debris, a laser's core, a rope. Flat, solid among sprites by their order.
    Opaque = 2,
}

/// How each particle is drawn.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum ParticleRenderMode {
    /// A square facing whoever looks at it.
    #[default]
    Billboard = 0,
    /// Drawn out along the way it goes, longer the faster: sparks, rain, streaks. How long is the
    /// emitter's [`ParticleEmitter::length_scale`] and [`ParticleEmitter::speed_scale`].
    Stretched = 1,
    /// Lying flat, facing up: ripples, rings on the ground, scorch marks.
    HorizontalBillboard = 2,
    /// Standing upright, turned toward whoever looks about the up axis only: grass, flames seen
    /// from above that stay upright.
    VerticalBillboard = 3,
    /// The emitter's [`ParticleEmitter::mesh`], sized and turned in 3D: debris, shards, leaves.
    Mesh = 4,
}

/// The Y and Z of a particle's size where they are its own, its size being X: a 3D Start Size,
/// or Size over Lifetime with its axes apart. On a square, X is how wide and Y how tall.
#[derive(Debug, Clone, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleSize3d {
    /// Its size, or what it is multiplied by, along Y: a square's height.
    pub y: ParticleNumber,
    /// Its size, or what it is multiplied by, along Z: only a mesh's.
    pub z: ParticleNumber,
}

impl Default for ParticleSize3d {
    fn default() -> Self {
        Self { y: ParticleNumber::Constant(1.0), z: ParticleNumber::Constant(1.0) }
    }
}

/// How a particle is turned, or turns, about X and Y as well as about Z, its face: a 3D Start
/// Rotation, or Rotation over Lifetime with its axes apart. Only a mesh is turned about X and Y.
#[derive(Debug, Clone, PartialEq, Default, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleRotation3d {
    /// About X, in degrees, or degrees a second.
    pub x: ParticleNumber,
    /// About Y, in degrees, or degrees a second.
    pub y: ParticleNumber,
}

/// A material file an emitter's particles are drawn with in 3D, in place of its texture and blending:
/// none, one of Bevy's own surface, or one running a game's shader. Kept by the world as one of the
/// emitter's choices; see [`material`].
#[derive(Debug, Clone, PartialEq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum EmitterMaterial {
    /// None: the emitter's texture and blending say how they look.
    #[default]
    None,
    /// A material of Bevy's own surface, drawn lit or not by its alpha mode, as a mesh is.
    Standard(bevy_asset::Handle<bevy_pbr::StandardMaterial>),
    /// A material running a game's shader, blended premultiplied: its shader says how opaque each
    /// pixel is, and adds where it gives no opacity.
    Shaded(bevy_asset::Handle<crate::shading::ShaderMaterial>),
}

/// How a sheet's tiles are gone through in time.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum ParticleSheetTime {
    /// Over a particle's life, as its Frame over Time and Cycles say: a particle living twice as long
    /// goes through them half as fast.
    #[default]
    Lifetime = 0,
    /// At so many frames a second from its birth, round and round, however long it lives.
    Fps = 1,
}

/// Which of a sheet's tiles a particle goes through.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum ParticleSheetAnimation {
    /// Every tile, a row at a time from the top left.
    #[default]
    WholeSheet = 0,
    /// The tiles of one row, the sheet's [`ParticleSheet::row`].
    SingleRow = 1,
    /// The tiles of one row, a row picked for each particle.
    RandomRow = 2,
}

/// Texture Sheet Animation: the emitter's texture cut into a grid of tiles, a particle showing one
/// tile at a time — flames, smoke and explosions drawn frame by frame, or a different picture for
/// each particle.
#[derive(Debug, Clone, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleSheet {
    /// How many tiles across.
    #[reflect(@Tooltip("How many tiles the texture is cut into across."))]
    pub tiles_x: u32,
    /// How many tiles down.
    #[reflect(@Tooltip("How many tiles the texture is cut into down."))]
    pub tiles_y: u32,
    /// Which tiles a particle goes through.
    #[reflect(@Tooltip("Whole Sheet: every tile. Single Row: the row below. Random Row: a row picked for each."))]
    pub animation: ParticleSheetAnimation,
    /// The row a Single Row sheet goes through, from the top, 0 the first.
    #[reflect(@Tooltip("The row Single Row goes through, from the top: 0 the first."))]
    pub row: u32,
    /// Whether its tiles are gone through over a particle's life or at so many a second.
    #[reflect(@Tooltip("Lifetime: over each particle's life. FPS: so many frames a second, whatever its lifetime."))]
    pub time_mode: ParticleSheetTime,
    /// FPS: how many tiles a second a particle goes through, round and round.
    #[reflect(@Tooltip("FPS: how many frames a second each particle plays, round and round."))]
    pub fps: f32,
    /// How far through its tiles a particle is over its life: 0 at the first, 1 at the end of the
    /// last, a curve rising straight from one to the other as it starts.
    #[reflect(@Tooltip("How far through its tiles a particle is over its life: 0 the first, 1 the end of the last."))]
    pub frame_over_time: ParticleNumber,
    /// The tile a particle starts on, counted from the first.
    #[reflect(@Tooltip("The tile it starts on, counted from the first."))]
    pub start_frame: ParticleNumber,
    /// How many times a particle goes through its tiles over its life.
    #[reflect(@Tooltip("How many times it goes through its tiles over its life."))]
    pub cycles: f32,
}

impl Default for ParticleSheet {
    /// Two tiles by two, each gone through once over a particle's life, evenly.
    fn default() -> Self {
        let straight = |time, value| ParticleKey {
            mode: ParticleKeyMode::Linear,
            ..ParticleKey::at(time, value)
        };
        Self {
            tiles_x: 2,
            tiles_y: 2,
            animation: ParticleSheetAnimation::WholeSheet,
            row: 0,
            time_mode: ParticleSheetTime::Lifetime,
            fps: 30.0,
            frame_over_time: ParticleNumber::Curve(ParticleCurve {
                keys: vec![straight(0.0, 0.0), straight(1.0, 1.0)],
            }),
            start_frame: ParticleNumber::Constant(0.0),
            cycles: 1.0,
        }
    }
}

impl ParticleSheet {
    /// The tile a particle shows `life` of the way through its life, `age` seconds after it was born,
    /// for its `roll`: its column and its row, from the top left. A sheet of no tiles is one.
    pub fn tile(&self, life: f32, age: f32, roll: f32) -> (u32, u32) {
        let across = self.tiles_x.max(1);
        let down = self.tiles_y.max(1);
        let frames = match self.animation {
            ParticleSheetAnimation::WholeSheet => across * down,
            ParticleSheetAnimation::SingleRow | ParticleSheetAnimation::RandomRow => across,
        };
        let start = self.start_frame.at(0.0, roll).max(0.0).floor();
        let gone = match self.time_mode {
            ParticleSheetTime::Lifetime => {
                self.frame_over_time.at(life, roll).max(0.0) * self.cycles.max(0.0) * frames as f32
            }
            ParticleSheetTime::Fps => age.max(0.0) * self.fps.max(0.0),
        };
        let frame = ((start + gone).floor() as i64).rem_euclid(i64::from(frames)) as u32;
        match self.animation {
            ParticleSheetAnimation::WholeSheet => (frame % across, frame / across),
            ParticleSheetAnimation::SingleRow => (frame, self.row.min(down - 1)),
            ParticleSheetAnimation::RandomRow => {
                // A row of its own, from its roll stirred, so it is not the roll its numbers were picked by.
                let stirred = (roll * 7919.0).fract();
                (frame, ((stirred * down as f32) as u32).min(down - 1))
            }
        }
    }
}

/// A number of particles sent out at once.
#[derive(Debug, Clone, Copy, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub enum ParticleBurst {
    /// Once a cycle.
    Once {
        /// When, in seconds from the cycle's start.
        time: f32,
        /// How many.
        count: u32,
    },
    /// Again and again through a cycle.
    Repeated {
        /// When the first is, in seconds from the cycle's start.
        time: f32,
        /// How many each time.
        count: u32,
        /// How many times in all; 0 for as long as the cycle goes on.
        cycles: u32,
        /// How long between them, in seconds.
        interval: f32,
    },
}

impl Default for ParticleBurst {
    fn default() -> Self {
        Self::Once { time: 0.0, count: 30 }
    }
}

/// A Particle Emitter: what sends particles out, how many, from where, what each starts as, and how
/// they are drawn. See the module's notes.
#[derive(Component, Reflect, Clone, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct ParticleEmitter {
    /// How long a cycle of it is, in seconds.
    #[reflect(@Tooltip("How long one cycle of it is, in seconds."))]
    pub duration: f32,
    /// Whether it starts another cycle as one ends, until it is stopped.
    #[reflect(@Tooltip("Starts another cycle as one ends, until it is stopped."))]
    pub looping: bool,
    /// Whether it starts as if a whole cycle had gone by already: a looping fire burning from the
    /// first frame rather than catching.
    #[reflect(@Tooltip("Starts looking as if a whole cycle had gone by already. Looping only."))]
    pub prewarm: bool,
    /// How long it waits before it sends anything out, in seconds.
    #[reflect(@Tooltip("How long it waits before it sends anything out, in seconds."))]
    pub start_delay: ParticleNumber,
    /// How long a particle lives, in seconds.
    #[reflect(@Tooltip("How long a particle lives, in seconds."))]
    pub start_lifetime: ParticleNumber,
    /// How fast a particle goes out, in units a second.
    #[reflect(@Tooltip("How fast a particle goes out, in units a second."))]
    pub start_speed: ParticleNumber,
    /// How big a particle is, across, in units; with a 3D Start Size, along X: how wide.
    #[reflect(@Tooltip("How big a particle is, across, in units. With 3D Start Size, along X: how wide."))]
    pub start_size: ParticleNumber,
    /// 3D Start Size: its size along Y and Z apart, Start Size being along X.
    #[reflect(@Tooltip("Its size along X, Y and Z apart: on a square, how wide and how tall."))]
    pub start_size_3d: Option<ParticleSize3d>,
    /// How a particle is turned on its face, in degrees; with a 3D Start Rotation, about Z.
    #[reflect(@Tooltip("How a particle is turned on its face, in degrees. With 3D Start Rotation, about Z."))]
    pub start_rotation: ParticleNumber,
    /// 3D Start Rotation: how it is turned about X and Y as well, Start Rotation being about Z.
    #[reflect(@Tooltip("How it is turned about X, Y and Z apart. Only a mesh is turned about X and Y."))]
    pub start_rotation_3d: Option<ParticleRotation3d>,
    /// The color a particle is, and how opaque.
    #[reflect(@Tooltip("The color a particle is, and how opaque."))]
    pub start_color: ParticleColor,
    /// How much gravity pulls particles down: 1 as hard as it pulls anything, 9.81 units a second
    /// every second.
    #[reflect(@Tooltip("How much gravity pulls them down: 1 is 9.81 units a second every second."))]
    pub gravity: ParticleNumber,
    /// Which space particles move in.
    #[reflect(@Tooltip("Local: they go where the emitter goes. World: they stay where they came out."))]
    pub simulation_space: ParticleSpace,
    /// How fast its time runs, 1 as the game's does.
    #[reflect(@Range(0.0, 10.0))]
    #[reflect(@Tooltip("How fast its time runs: 1 as the game's does."))]
    pub simulation_speed: f32,
    /// The most particles it has at once; past it, none is sent out until one goes.
    #[reflect(@Tooltip("The most it has at once; past it, none is sent out until one goes."))]
    pub max_particles: u32,
    /// Whether it plays as play starts, or as it is spawned while the game plays.
    #[reflect(@Tooltip("Plays as play starts, or as it is spawned while the game plays."))]
    pub play_on_awake: bool,
    /// How many particles it sends out a second.
    #[reflect(@Tooltip("How many it sends out a second."))]
    pub rate_over_time: ParticleNumber,
    /// How many particles it sends out for every unit it moves.
    #[reflect(@Tooltip("How many it sends out for every unit it moves."))]
    pub rate_over_distance: ParticleNumber,
    /// Numbers of particles it sends out at once, at times through each cycle.
    #[reflect(@Tooltip("Particles sent out at once, at times through each cycle."))]
    pub bursts: Vec<ParticleBurst>,
    /// Where particles come from and which way they go.
    #[reflect(@Tooltip("Where they come from, and which way they go."))]
    pub shape: ParticleShape,
    /// How far each particle's way out is turned toward one picked at random: 0 not at all, 1 all
    /// the way.
    #[reflect(@Range(0.0, 1.0))]
    #[reflect(@Tooltip("Turns each one's way out toward a random one: 0 not at all, 1 all the way."))]
    pub randomize_direction: f32,
    /// A speed added to a particle's along each axis, over its life.
    #[reflect(@Tooltip("A speed added along each axis over a particle's life, in units a second."))]
    pub velocity_over_lifetime: Option<ParticleAxes>,
    /// How fast a particle speeds up along each axis, over its life.
    #[reflect(@Tooltip("How fast it speeds up along each axis over its life, in units a second every second."))]
    pub force_over_lifetime: Option<ParticleAxes>,
    /// Its color over its life, which its start color is multiplied by.
    #[reflect(@Tooltip("Its color over its life, multiplying its start color."))]
    pub color_over_lifetime: Option<ParticleColor>,
    /// Its size over its life, which its start size is multiplied by.
    #[reflect(@Tooltip("Its size over its life, multiplying its start size."))]
    pub size_over_lifetime: Option<ParticleNumber>,
    /// Size over Lifetime's axes apart: what its size along Y and Z is multiplied by, Size over
    /// Lifetime being along X.
    #[reflect(@Tooltip("Size over Lifetime along X, Y and Z apart."))]
    pub size_over_lifetime_3d: Option<ParticleSize3d>,
    /// How fast it turns on its face over its life, in degrees a second.
    #[reflect(@Tooltip("How fast it turns on its face over its life, in degrees a second."))]
    pub rotation_over_lifetime: Option<ParticleNumber>,
    /// Rotation over Lifetime's axes apart: how fast it turns about X and Y, Rotation over
    /// Lifetime being about Z.
    #[reflect(@Tooltip("Rotation over Lifetime about X, Y and Z apart. Only a mesh turns about X and Y."))]
    pub rotation_over_lifetime_3d: Option<ParticleRotation3d>,
    /// Noise that moves particles about, as smoke and fire are moved.
    #[reflect(@Tooltip("Moves particles about along a smooth field that drifts, as smoke and fire are moved."))]
    pub noise: Option<ParticleNoise>,
    /// What a particle does as it meets a Particle Plane; none meets one without it. See
    /// [`collision`].
    #[reflect(@Tooltip("Particles meet every Particle Plane: bounce off it, slowed, losing some of their lives."))]
    pub collision: Option<collision::ParticleCollision>,
    /// Which layers' colliders particles meet in World mode, one bit a layer.
    #[reflect(@Tooltip("Which layers' colliders particles meet in World mode."), @LayerMaskRef)]
    pub collides_with: u32,
    /// External Forces: how much the Particle Force Fields on the layers Influenced By counts move
    /// its particles; none moves them without it. See [`field`].
    #[reflect(@Tooltip("Particle Force Fields move its particles: pushed, pulled, swirled and slowed inside them."))]
    pub external_forces: Option<field::ParticleExternalForces>,
    /// Which layers' Particle Force Fields move its particles, one bit a layer.
    #[reflect(@Tooltip("Which layers' Particle Force Fields move its particles."), @LayerMaskRef)]
    pub influenced_by: u32,
    /// Sub Emitter: it plays at what the particles of the nearest emitter above it do — their
    /// births, collisions or deaths — and never of its own accord. See [`subemitter`].
    #[reflect(@Tooltip("Plays at what the particles of the nearest emitter above it do — as each is sent out, meets something or dies — and never of its own accord."))]
    pub sub_emitter: Option<subemitter::ParticleSubEmitter>,
    /// Trails: ribbons drawn behind its particles, or through them. See [`trails`].
    #[reflect(@Tooltip("Draws ribbons behind each particle, or one through them."))]
    pub trails: Option<trails::ParticleTrails>,
    /// How particles are drawn over what is behind them.
    #[reflect(@Tooltip("Alpha: over what is behind them. Additive: added to it, so they glow. Opaque: solid, the nearest drawn wherever they cross, their texture's see-through parts cut away."))]
    pub blending: ParticleBlending,
    /// Whether it is drawn flat, among sprites by a 2D camera, rather than in 3D facing the camera.
    #[reflect(@Tooltip("Drawn among sprites by a 2D camera, rather than in 3D facing the camera."))]
    pub flat: bool,
    /// The picture each particle is drawn with: [`draw::SOFT_DOT`] until it is given one. Kept by the
    /// world as a sprite's image is, as one of the emitter's choices; see [`texture`].
    pub texture: bevy_asset::Handle<bevy_image::Image>,
    /// The mesh each particle is drawn as, rendered as a Mesh: none until it is given one. Kept by
    /// the world as one of the emitter's choices; see [`mesh`].
    pub mesh: bevy_asset::Handle<bevy_mesh::Mesh>,
    /// Texture Sheet Animation: the texture cut into tiles, a particle showing one at a time.
    #[reflect(@Tooltip("Cuts the texture into tiles, each particle showing one at a time: frame by frame, or a picture of its own."))]
    pub texture_sheet: Option<ParticleSheet>,
    /// A material file its particles are drawn with in 3D, in place of its texture and blending; see
    /// [`material`].
    pub material: EmitterMaterial,
    /// The picture its trails are drawn with: [`trails::SOFT_STREAK`] until it is given one, or
    /// [`trails::SAME_AS_PARTICLES`] for its own texture. Kept by the world as one of its choices; see
    /// [`trails`].
    pub trail_texture: bevy_asset::Handle<bevy_image::Image>,
    /// A material file its trails are drawn with in 3D, the particles', or none, their texture then
    /// saying. Kept by the world as one of its choices; see [`trails`].
    pub trail_material: trails::TrailMaterial,
    /// How each particle is drawn.
    #[reflect(@Tooltip("Billboard: facing the camera. Stretched: drawn out along its way. Horizontal: lying flat. Vertical: upright."))]
    pub render_mode: ParticleRenderMode,
    /// Stretched: how much longer a particle is drawn for each unit a second it goes.
    #[reflect(@Tooltip("Stretched: how much longer it is drawn for each unit a second it goes."))]
    pub speed_scale: f32,
    /// Stretched: how long a particle is drawn for its size, standing still: 1 as long as it is wide.
    #[reflect(@Tooltip("Stretched: how long it is for its size, standing still: 1 as long as it is wide."))]
    pub length_scale: f32,
    /// Flat: its sorting layer, by the identity the project's list gives it, as a sprite's is.
    #[reflect(@SortingLayerRef)]
    #[reflect(@Tooltip("Flat: the sorting layer it is drawn in among sprites."))]
    pub sorting_layer: u32,
    /// Flat: its order in that layer, a higher one drawn over a lower one.
    #[reflect(@Tooltip("Flat: its order in its layer; a higher one is drawn over a lower one."))]
    pub order_in_layer: i32,
}

impl Default for ParticleEmitter {
    /// A new emitter's: five-second cycles, looping, ten white particles a second out of a cone
    /// upward at five units a second, a unit across, living five seconds, a thousand at most.
    fn default() -> Self {
        Self {
            duration: 5.0,
            looping: true,
            prewarm: false,
            start_delay: ParticleNumber::Constant(0.0),
            start_lifetime: ParticleNumber::Constant(5.0),
            start_speed: ParticleNumber::Constant(5.0),
            start_size: ParticleNumber::Constant(1.0),
            start_size_3d: None,
            start_rotation: ParticleNumber::Constant(0.0),
            start_rotation_3d: None,
            start_color: ParticleColor::default(),
            gravity: ParticleNumber::Constant(0.0),
            simulation_space: ParticleSpace::Local,
            simulation_speed: 1.0,
            max_particles: 1000,
            play_on_awake: true,
            rate_over_time: ParticleNumber::Constant(10.0),
            rate_over_distance: ParticleNumber::Constant(0.0),
            bursts: Vec::new(),
            shape: ParticleShape::default(),
            randomize_direction: 0.0,
            velocity_over_lifetime: None,
            force_over_lifetime: None,
            color_over_lifetime: None,
            size_over_lifetime: None,
            size_over_lifetime_3d: None,
            rotation_over_lifetime: None,
            rotation_over_lifetime_3d: None,
            noise: None,
            collision: None,
            collides_with: u32::MAX,
            external_forces: None,
            influenced_by: u32::MAX,
            sub_emitter: None,
            trails: None,
            blending: ParticleBlending::Alpha,
            flat: false,
            texture: draw::SOFT_DOT,
            mesh: bevy_asset::Handle::default(),
            texture_sheet: None,
            material: EmitterMaterial::None,
            trail_texture: trails::SOFT_STREAK,
            trail_material: trails::TrailMaterial::None,
            render_mode: ParticleRenderMode::Billboard,
            speed_scale: 0.0,
            length_scale: 2.0,
            sorting_layer: crate::sprite::DEFAULT_LAYER,
            order_in_layer: 0,
        }
    }
}

/// What a game asks of an emitter.
#[derive(Debug, Clone, Copy, PartialEq)]
pub enum ParticleRequest {
    /// Starts a cycle, unless one is going on.
    Play,
    /// Sends no more out; with `clear`, takes every particle away at once too.
    Stop {
        /// Whether its particles go at once, rather than living out their lives.
        clear: bool,
    },
    /// Sends this many out at once, playing or not.
    Emit(u32),
}

/// How an emitter is, as of the last frame, for a game to ask.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct ParticleState {
    /// How many particles it has.
    pub count: u32,
    /// Whether it is in a cycle, sending particles out.
    pub playing: bool,
}

/// What has been asked of emitters since the engine last moved them, and how each was as it did.
/// Shared between threads: C# asks from its systems, Rust from its, and the engine acts on what was
/// asked once a frame.
#[derive(Resource, Default)]
pub struct ParticleRequests {
    inner: Mutex<Requested>,
}

#[derive(Default)]
struct Requested {
    asked: Vec<(Entity, ParticleRequest)>,
    states: HashMap<Entity, ParticleState>,
}

impl ParticleRequests {
    fn lock(&self) -> MutexGuard<'_, Requested> {
        self.inner.lock().unwrap_or_else(PoisonError::into_inner)
    }

    /// Asks the emitter on `entity` to do `request` on the next frame the game plays.
    pub fn ask(&self, entity: Entity, request: ParticleRequest) {
        self.lock().asked.push((entity, request));
    }

    /// How the emitter on `entity` was as of the last frame; none and not playing for one the engine
    /// has not moved.
    pub fn state_of(&self, entity: Entity) -> ParticleState {
        self.lock().states.get(&entity).copied().unwrap_or_default()
    }

    /// What was asked since the last frame, taken.
    pub(crate) fn take(&self) -> Vec<(Entity, ParticleRequest)> {
        std::mem::take(&mut self.lock().asked)
    }

    /// Says how every emitter is now, in place of how they were.
    pub(crate) fn settle(&self, states: HashMap<Entity, ParticleState>) {
        self.lock().states = states;
    }
}

/// One particle as code reads it: where it is and how it goes, in the world, how long it has lived
/// and lives, how big it is along X, Y and Z, and its color, linear, with its alpha.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct ParticleView {
    /// Where it is.
    pub position: [f32; 3],
    /// How fast it goes, and which way, in units a second: all that carries it.
    pub velocity: [f32; 3],
    /// How long it has lived, in seconds.
    pub age: f32,
    /// How long it lives, in seconds.
    pub lifetime: f32,
    /// How big it is along X, Y and Z.
    pub size: [f32; 3],
    /// Its color, linear, red, green, blue and alpha.
    pub color: [f32; 4],
}

/// What the editor plays while the game is edited: the emitters on and under the entities picked,
/// on the editor's clock. Set by the editor, read by it for its overlay; see the module's notes.
#[derive(Resource, Debug, Default)]
pub struct ParticlePreview {
    /// The entities picked, whose emitters, and those under them, play.
    pub(crate) picked: Vec<Entity>,
    /// Whether they are held where they are.
    pub(crate) paused: bool,
    /// Whether they start again from nothing on the next frame.
    pub(crate) restart: bool,
    /// How long they have played since they started, held while paused, in seconds.
    pub(crate) seconds: f32,
    /// How many emitters played on the last frame.
    pub(crate) emitters: u32,
    /// How many particles they had out on the last frame, together.
    pub(crate) count: u32,
    /// Whether any of them was in a cycle on the last frame.
    pub(crate) playing: bool,
}

/// How what the editor plays was on the last frame; see [`ParticlePreview`].
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct PreviewState {
    /// How long it has played since it started, held while paused, in seconds.
    pub seconds: f32,
    /// How many emitters play: none where nothing picked has one, on it or under it.
    pub emitters: u32,
    /// How many particles they have out, together.
    pub count: u32,
    /// Whether any of them is in a cycle, sending particles out.
    pub playing: bool,
}

impl ParticlePreview {
    /// Plays the emitters on and under `picked`, held where they are while `paused`: from their
    /// start as what is picked changes.
    pub fn show(&mut self, picked: Vec<Entity>, paused: bool) {
        if picked != self.picked {
            self.picked = picked;
            self.restart = true;
        }
        self.paused = paused;
    }

    /// Starts what it plays again from nothing on the next frame.
    pub fn restart(&mut self) {
        self.restart = true;
    }

    /// How what it plays was on the last frame.
    pub fn state(&self) -> PreviewState {
        PreviewState {
            seconds: self.seconds,
            emitters: self.emitters,
            count: self.count,
            playing: self.playing,
        }
    }
}

/// Particles, for a game's Rust systems: what C# does through `world.Particles`, the same way.
///
/// ```ignore
/// fn on_hit(particles: GameParticles, hits: MessageReader<Hit>, sparks: Single<Entity, With<Sparks>>) {
///     for _ in hits.read() {
///         particles.emit(*sparks, 20);
///     }
/// }
/// ```
#[derive(SystemParam)]
pub struct GameParticles<'w> {
    requests: Res<'w, ParticleRequests>,
}

impl GameParticles<'_> {
    /// Starts the emitter on `entity` on a cycle, unless it is in one.
    pub fn play(&self, entity: Entity) {
        self.requests.ask(entity, ParticleRequest::Play);
    }

    /// Stops the emitter on `entity` sending particles out; with `clear`, takes them all away too.
    pub fn stop(&self, entity: Entity, clear: bool) {
        self.requests.ask(entity, ParticleRequest::Stop { clear });
    }

    /// Sends `count` particles out of the emitter on `entity` at once, playing or not.
    pub fn emit(&self, entity: Entity, count: u32) {
        self.requests.ask(entity, ParticleRequest::Emit(count));
    }

    /// How the emitter on `entity` was as of the last frame.
    pub fn state(&self, entity: Entity) -> ParticleState {
        self.requests.state_of(entity)
    }
}

/// Gives a world particles: the emitter, what is asked of emitters, and what moves them, in a world
/// with no renderer as in a drawn one. Called with the assets.
pub fn install(app: &mut App) {
    app.register_type::<ParticleEmitter>();
    app.register_type::<ParticleNumber>();
    app.register_type::<ParticleColor>();
    app.register_type::<ParticleShape>();
    app.register_type::<ParticleSpace>();
    app.register_type::<ParticleBlending>();
    app.register_type::<ParticleBurst>();
    app.register_type::<ParticleCurve>();
    app.register_type::<ParticleKey>();
    app.register_type::<ParticleKeyMode>();
    app.register_type::<ParticleGradient>();
    app.register_type::<ParticleColorKey>();
    app.register_type::<ParticleAxes>();
    app.register_type::<ParticleNoise>();
    app.register_type::<ParticleRenderMode>();
    app.register_type::<ParticleSheet>();
    app.register_type::<ParticleSheetAnimation>();
    app.register_type::<ParticleSheetTime>();
    app.register_type::<EmitterMaterial>();
    app.register_type::<ParticleSize3d>();
    app.register_type::<collision::ParticlePlane>();
    app.register_type::<collision::ParticleCollision>();
    app.register_type::<collision::ParticleCollisionMode>();
    app.register_type::<field::ParticleForceField>();
    app.register_type::<field::ForceFieldShape>();
    app.register_type::<field::ParticleExternalForces>();
    app.register_type::<subemitter::ParticleSubEmitter>();
    app.register_type::<subemitter::SubEmitterTrigger>();
    app.register_type::<trails::ParticleTrails>();
    app.register_type::<trails::TrailMode>();
    app.register_type::<trails::TrailTextureMode>();
    app.register_type::<trails::TrailMaterial>();
    app.init_resource::<colliders::ParticleColliders>();
    app.register_type::<ParticleRotation3d>();
    app.init_resource::<ParticleRequests>();
    app.init_resource::<ParticlePreview>();
    app.init_resource::<simulate::ParticleRuns>();
    app.add_systems(PostUpdate, simulate::simulate.after(TransformSystems::Propagate));
}

/// Gives a drawn world what draws particles; see [`draw`].
pub(crate) fn install_rendering(app: &mut App) {
    draw::install(app);
}
