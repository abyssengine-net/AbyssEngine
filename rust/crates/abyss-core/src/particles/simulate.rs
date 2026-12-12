//! Moving particles: what each emitter has out, how far through its cycle it is, and the frame's
//! step that sends particles out, moves them and lets them go. See the module above.
//!
//! # Kept by the engine, apart from the emitter
//!
//! An emitter's run - its particles, its clock, what it carries over from a frame to the next - is
//! in [`ParticleRuns`], a resource of the engine's: no scene saves it, Stop leaves it alone and a
//! Duplicate copies none of it. A run goes as its emitter does, or is switched off, and every run
//! goes as play starts and as it stops: while the game is edited the runs are the editor's preview's
//! ([`super::ParticlePreview`]), and the game's begin afresh.

use bevy_asset::{AssetEvent, Assets};
use bevy_ecs::message::Messages;
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_math::{Affine3A, Vec3, Vec4};
use bevy_platform::collections::{HashMap, HashSet};
use bevy_time::Time;
use bevy_transform::components::GlobalTransform;

use super::colliders::{ColliderProvider, ParticleCast, ParticleColliders, ParticleHit};
use super::collision::{
    CollisionPlane, ParticleCollisionMode, ParticlePlane, met_plane, planes_of, radius_of, respond,
};
use super::field::{FieldAt, ParticleForceField, VectorGrids, fields_of, pushed};
use super::subemitter::{Fired, Firing, ParticleSubEmitter, SubEmitterTrigger};
use super::trails::{Trail, TrailMode, follow};
use super::{
    ParticleAxes, ParticleBurst, ParticleEmitter, ParticlePreview, ParticleRequest,
    ParticleRequests, ParticleShape, ParticleSpace, ParticleState,
};
use crate::engine::EngineOwned;
use crate::game::{GameMode, GamePlay};
use crate::layer::EntityLayer;
use crate::prepare::GamesOrPrepared;

/// How hard gravity pulls, in units a second every second, along the world's -Y.
pub const GRAVITY: f32 = 9.81;

/// The longest step a prewarm takes, so a cycle prewarmed moves as one played does.
const PREWARM_STEP: f32 = 1.0 / 30.0;

/// The most steps a prewarm takes, however long the cycle.
const PREWARM_STEPS: u32 = 600;

/// One particle: where it is and how it moves, how long it has lived and will, and how it looks.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Particle {
    /// Where it is: in the emitter's space or the world's, as the emitter says.
    pub position: Vec3,
    /// How fast it goes, and which way, in units a second, in the same space.
    pub velocity: Vec3,
    /// How long it has lived, in seconds.
    pub age: f32,
    /// How long it lives, in seconds.
    pub lifetime: f32,
    /// How big it is now along X, Y and Z: its start size, times its size over its life. A square
    /// is X wide and Y tall; a mesh is sized along all three.
    pub size: Vec3,
    /// How it is turned about X, Y and Z, in radians: a square on its face, about Z; a mesh about all
    /// three.
    pub rotation: Vec3,
    /// Its color now, in linear light, and how opaque: its start color, times its color over its life.
    pub color: Vec4,
    /// How much gravity pulls it.
    pub gravity: f32,
    /// How big it started.
    pub start_size: Vec3,
    /// Its color as it started.
    pub start_color: Vec4,
    /// Where between two it is, from 0 to 1, for every value over its life picked between two.
    pub roll: f32,
    /// How fast it went at its last step, and which way, in the space it moves in: its own speed and
    /// what carried it - velocity over its life, noise - which a stretched particle is drawn along.
    pub moving: Vec3,
    /// What it is known by among its emitter's: one more than the one sent out before it, so its
    /// emitter's particles, oldest first, are in order of it.
    pub id: u64,
}

/// What an emitter has out and where it is in its cycle.
#[derive(Debug, Clone)]
pub struct ParticleRun {
    /// Its particles, oldest first.
    pub particles: Vec<Particle>,
    /// Whether it was woken since play started: played, if it plays on awake.
    awoken: bool,
    /// Its own cycle: how far through it is, and what it owes.
    cycle: Cycle,
    /// How long it has run, in its own time, which its noise drifts by.
    elapsed: f32,
    /// What the next particle sent out is known by.
    next_id: u64,
    /// What its sub-emitters fire on, a bit each ([`SubEmitterTrigger::bit`]): what it notes of its
    /// particles as they do it.
    listens: u8,
    /// What its particles did this frame that its sub-emitters fire on.
    fired: Vec<Fired>,
    /// As a sub-emitter, each firing of it, playing a cycle; see [`super::subemitter`].
    firings: Vec<Firing>,
    /// The trails behind its particles, in Particle mode, in order of their particles' ids; see
    /// [`super::trails`].
    trails: Vec<Trail>,
    /// What picks its numbers.
    dice: Dice,
}

/// Where a cycle of an emitter is: how long since it started, what it owes and where it was last
/// frame. An emitter plays its own; a sub-emitter one for each firing of it.
#[derive(Debug, Clone, Default)]
pub struct Cycle {
    /// Whether it is going on, sending particles out.
    playing: bool,
    /// How long since it started, its delay included, in its emitter's own time.
    clock: f32,
    /// How long it waits before sending anything out, picked as it started.
    delay: f32,
    /// Whether it has got to the start of a cycle whose bursts at its very start are not sent yet:
    /// as it starts, and as each that loops ends.
    opening: bool,
    /// What it owes of a particle from its rate over time.
    owed: f32,
    /// What it owes of a particle from its rate over distance.
    owed_distance: f32,
    /// How far through the cycle it is, from 0 to 1, which what a particle starts as is read at.
    through: f32,
    /// Where it was last frame, in the world, for its rate over distance.
    last_place: Option<Vec3>,
}

impl Cycle {
    /// Starts it from its start, its delay picked.
    fn begin(&mut self, emitter: &ParticleEmitter, dice: &mut Dice) {
        self.playing = true;
        self.opening = true;
        self.clock = 0.0;
        self.through = 0.0;
        self.owed = 0.0;
        self.owed_distance = 0.0;
        self.delay = emitter.start_delay.at(0.0, dice.roll()).max(0.0);
    }

    /// Moves it on by `seconds`, it being at `place` in the world now, looping as `looping` says:
    /// `send` is given each lot it sends out, how many and how far through the cycle - a cycle's
    /// start sent even in no time, as a game's first frame has.
    fn advance(
        &mut self,
        emitter: &ParticleEmitter,
        looping: bool,
        seconds: f32,
        place: Vec3,
        dice: &mut Dice,
        send: &mut dyn FnMut(&mut Dice, u32, f32),
    ) {
        let moved = self.last_place.map_or(0.0, |last| last.distance(place));
        self.last_place = Some(place);

        if !self.playing {
            return;
        }

        let from = self.clock - self.delay;
        self.clock += seconds;
        let to = self.clock - self.delay;
        if to < 0.0 || (to <= from && !self.opening) {
            return;
        }

        self.cycle(emitter, looping, from.max(0.0), to, dice, send);

        let per_unit = emitter.rate_over_distance.at(self.through, dice.roll()).max(0.0);
        if per_unit > 0.0 && self.playing {
            self.owed_distance += per_unit * moved;
            let due = self.owed_distance.floor();
            self.owed_distance -= due;
            send(dice, due as u32, self.through);
        }
    }

    /// Whether, played once, it has nothing more to send: no rate over time or over distance, and
    /// every burst sent.
    fn spent(&self, emitter: &ParticleEmitter) -> bool {
        let at = self.clock - self.delay;
        emitter.rate_over_time.most() <= 0.0
            && emitter.rate_over_distance.most() <= 0.0
            && !self.opening
            && emitter.bursts.iter().all(|&burst| last_burst(burst, emitter.duration) <= at)
    }

    /// Sends out what the cycles send between `from` and `to` seconds since they started - the
    /// bursts at a cycle's very start once, as it opens - and stops at the end of one, unless
    /// `looping`.
    fn cycle(
        &mut self,
        emitter: &ParticleEmitter,
        looping: bool,
        from: f32,
        to: f32,
        dice: &mut Dice,
        send: &mut dyn FnMut(&mut Dice, u32, f32),
    ) {
        let duration = emitter.duration.max(1e-3);
        let mut at = from;
        loop {
            // A cycle that has just ended is the next one, at its start.
            let start = if self.opening { at } else { (at / duration).floor() * duration };
            let end = (start + duration).min(to);
            let (inside_from, inside_to) = (at - start, end - start);

            self.through = (inside_to / duration).clamp(0.0, 1.0);
            let rate = emitter.rate_over_time.at(self.through, dice.roll()).max(0.0);
            self.owed += rate * (inside_to - inside_from);
            let due = self.owed.floor();
            self.owed -= due;
            send(dice, due as u32, self.through);

            for &burst in &emitter.bursts {
                let count = bursts_between(burst, inside_from, inside_to, self.opening, duration);
                send(dice, count, self.through);
            }

            self.opening = end >= start + duration;
            if self.opening && !looping {
                self.playing = false;
                self.opening = false;
                return;
            }

            at = end;
            if at >= to {
                return;
            }
        }
    }
}

impl ParticleRun {
    /// A run with nothing out, not playing, its numbers picked from `seed`.
    pub fn new(seed: u64) -> Self {
        Self {
            particles: Vec::new(),
            awoken: false,
            cycle: Cycle::default(),
            elapsed: 0.0,
            next_id: 0,
            listens: 0,
            fired: Vec::new(),
            firings: Vec::new(),
            trails: Vec::new(),
            dice: Dice(seed),
        }
    }

    /// Whether it is in a cycle, sending particles out: its own, or as a sub-emitter one a firing
    /// plays.
    pub fn playing(&self) -> bool {
        self.cycle.playing || !self.firings.is_empty()
    }

    /// What its particles did this frame that its sub-emitters fire on.
    pub fn fired(&self) -> &[Fired] {
        &self.fired
    }

    /// The trails behind its particles, in Particle mode.
    pub fn trails(&self) -> &[Trail] {
        &self.trails
    }

    /// Starts its frame: what it notes of its particles from now on, `listens` - a bit each of what
    /// its sub-emitters fire on - and nothing noted yet.
    pub(crate) fn listen(&mut self, listens: u8) {
        self.listens = listens;
        self.fired.clear();
    }

    /// Starts a cycle from its start, unless one is going on: its delay picked, and, prewarming, as
    /// if a whole cycle had gone by among what is `around` it.
    pub fn play(
        &mut self,
        emitter: &ParticleEmitter,
        world_from_local: &Affine3A,
        around: &Surroundings,
    ) {
        if self.cycle.playing {
            return;
        }

        self.cycle.begin(emitter, &mut self.dice);
        if emitter.prewarm && emitter.looping && emitter.duration > 0.0 {
            // The delay is waited after the warm cycle, as it is before a cold one; the cycle
            // itself is gone through as frames go by, a thirtieth of a second each.
            let delay = std::mem::replace(&mut self.cycle.delay, 0.0);
            let steps = ((emitter.duration / PREWARM_STEP).ceil() as u32).clamp(1, PREWARM_STEPS);
            let each = emitter.duration / steps as f32;
            for _ in 0..steps {
                self.step(emitter, world_from_local, each, around);
            }

            self.cycle.clock = -delay;
            self.cycle.opening = true;

            // What the warm cycle did is gone by; those it left out are as if just sent out, so a
            // sub-emitter firing at births goes with each.
            self.fired.clear();
            if self.listens & SubEmitterTrigger::Birth.bit() != 0 {
                let space = emitter.simulation_space;
                for particle in &self.particles {
                    let trigger = SubEmitterTrigger::Birth;
                    self.fired.push(Fired::of(particle, trigger, space, world_from_local));
                }
            }
        }
    }

    /// Sends no more out, nor does any firing of it; with `clear`, takes every particle away too.
    pub fn stop(&mut self, clear: bool) {
        self.cycle.playing = false;
        self.firings.clear();
        if clear {
            self.particles.clear();
            self.trails.clear();
        }
    }

    /// Sends `count` particles out at once, as far as there is room for them.
    pub fn emit(&mut self, emitter: &ParticleEmitter, world_from_local: &Affine3A, count: u32) {
        let through = self.cycle.through;
        let Self { particles, next_id, fired, listens, dice, .. } = self;
        let mut sending = Sending { particles, next_id, fired, listens: *listens };
        sending.emit(emitter, world_from_local, None, dice, count, through, None);
    }

    /// Moves it on by `seconds` of its own time: what is out aged, moved and let go of as it dies,
    /// and what the cycle sends out over that time sent - a cycle's start sent even in no time, as
    /// a game's first frame has. Those out meet what is `around` them as they move.
    pub fn step(
        &mut self,
        emitter: &ParticleEmitter,
        world_from_local: &Affine3A,
        seconds: f32,
        around: &Surroundings,
    ) {
        let seconds = seconds.max(0.0);
        if seconds > 0.0 {
            self.elapsed += seconds;
            self.live(emitter, world_from_local, seconds, around);
        }

        let place: Vec3 = world_from_local.translation.into();
        let Self { particles, cycle, next_id, fired, listens, dice, .. } = self;
        let mut sending = Sending { particles, next_id, fired, listens: *listens };
        cycle.advance(
            emitter,
            emitter.looping,
            seconds,
            place,
            dice,
            &mut |dice, count, through| {
                sending.emit(emitter, world_from_local, None, dice, count, through, None);
            },
        );
    }

    /// Moves a sub-emitter on by `seconds` of its own time: what is out as [`Self::step`] moves it,
    /// each firing of what its `parent`'s particles did this frame begun, as often as `sub`'s Emit
    /// Probability says, those at a birth taken where their particle now is - ended where it is gone -
    /// and every firing's cycle moved on, its shape where its particle is. The parent is its run,
    /// the space its particles are in and its frame; none where it has none.
    pub(crate) fn step_sub(
        &mut self,
        emitter: &ParticleEmitter,
        sub: &ParticleSubEmitter,
        world_from_local: &Affine3A,
        seconds: f32,
        around: &Surroundings,
        parent: Option<(&ParticleRun, ParticleSpace, Affine3A)>,
    ) {
        let seconds = seconds.max(0.0);
        if seconds > 0.0 {
            self.elapsed += seconds;
            self.live(emitter, world_from_local, seconds, around);
        }

        // Those going on are moved on by the frame; those begun now play their start in no time.
        let going = self.firings.len();
        if let Some((parent, _, _)) = parent {
            for fired in parent.fired.iter().filter(|fired| fired.trigger == sub.trigger) {
                if self.dice.roll() >= sub.probability {
                    continue;
                }

                let mut cycle = Cycle::default();
                cycle.begin(emitter, &mut self.dice);
                let follows = sub.trigger == SubEmitterTrigger::Birth;
                self.firings.push(Firing { fired: *fired, follows, cycle });
            }
        }

        // A firing at a birth goes where its particle goes, and ends as it does; those begun this
        // frame before it went, with the rest.
        let mut index = 0;
        let mut begun = going;
        self.firings.retain_mut(|firing| {
            let at = index;
            index += 1;
            let kept = !firing.follows
                || parent.is_some_and(|(parent, space, frame)| {
                    let found = parent
                        .particles
                        .binary_search_by_key(&firing.fired.id, |particle| particle.id);
                    found.is_ok_and(|found| {
                        let particle = &parent.particles[found];
                        firing.fired = Fired::of(particle, SubEmitterTrigger::Birth, space, &frame);
                        true
                    })
                });
            if !kept && at < going {
                begun -= 1;
            }
            kept
        });

        // Each firing's shape where its particle is, turned and sized as the sub-emitter is.
        let (scale, rotation, _) = world_from_local.to_scale_rotation_translation();
        let Self { particles, firings, next_id, fired, listens, dice, .. } = self;
        let mut sending = Sending { particles, next_id, fired, listens: *listens };
        for (at, firing) in firings.iter_mut().enumerate() {
            let Firing { fired: by, follows, cycle } = firing;
            let frame = Affine3A::from_scale_rotation_translation(scale, rotation, by.position);
            let looping = *follows && emitter.looping;
            let seconds = if at < begun { seconds } else { 0.0 };
            let by = *by;
            cycle.advance(
                emitter,
                looping,
                seconds,
                by.position,
                dice,
                &mut |dice, count, through| {
                    let inherited = Some((&by, sub));
                    sending.emit(
                        emitter,
                        world_from_local,
                        Some(&frame),
                        dice,
                        count,
                        through,
                        inherited,
                    );
                },
            );
        }
        // A firing played once ends as soon as it has nothing more to send: most are a burst.
        firings.retain(|firing| {
            let looping = firing.follows && emitter.looping;
            firing.cycle.playing && (looping || !firing.cycle.spent(emitter))
        });
    }

    /// Ages, moves and changes what is out by `seconds`, as the emitter's modules say, and lets go of
    /// what has lived its life: gravity and force speed each up, the force fields it feels push,
    /// pull, swirl and slow it, its velocity over its life and the noise carry it along with its own
    /// speed, and its size, color and turn follow its life. What its sub-emitters fire on is noted:
    /// each meeting, each death.
    fn live(
        &mut self,
        emitter: &ParticleEmitter,
        world_from_local: &Affine3A,
        seconds: f32,
        around: &Surroundings,
    ) {
        let space = emitter.simulation_space;
        let in_world = |point: Vec3| match space {
            ParticleSpace::World => point,
            ParticleSpace::Local => world_from_local.transform_point3(point),
        };
        let meetings = self.listens & SubEmitterTrigger::Collision.bit() != 0;
        let deaths = self.listens & SubEmitterTrigger::Death.bit() != 0;

        // What each particle meets: the planes now, the world's colliders all together once every
        // particle has moved, one call to the provider.
        let meeting = emitter.collision.as_ref();
        let planes = match meeting {
            Some(collision) if collision.mode == ParticleCollisionMode::Planes => around.planes,
            _ => &[],
        };
        let provider = match meeting {
            Some(collision) if collision.mode == ParticleCollisionMode::World => around.provider,
            _ => None,
        };
        let mut casts = Vec::new();

        // Gravity is the world's: in the emitter's space, its way turned as the emitter is.
        let pulled = in_space(Vec3::NEG_Y * GRAVITY, ParticleSpace::World, space, world_from_local);
        // The force fields it feels, in the world's space: its velocity there and back.
        let felt = emitter.external_forces.filter(|_| !around.fields.is_empty());
        let local_from_world = world_from_local.inverse();
        let (to_world, from_world) = match space {
            ParticleSpace::World => (Affine3A::IDENTITY, Affine3A::IDENTITY),
            ParticleSpace::Local => (*world_from_local, local_from_world),
        };
        let noise = emitter.noise.filter(|noise| noise.strength != 0.0);
        let drift = Vec3::splat(self.elapsed * noise.map_or(0.0, |noise| noise.scroll_speed));
        for particle in &mut self.particles {
            particle.age += seconds;
            let life = (particle.age / particle.lifetime).clamp(0.0, 1.0);
            let roll = particle.roll;

            let mut speeding = pulled * particle.gravity;
            if let Some(force) = &emitter.force_over_lifetime {
                speeding += along(force, life, roll, space, world_from_local);
            }
            particle.velocity += speeding * seconds;
            if let Some(external) = felt {
                let felt = pushed(
                    around.fields,
                    emitter.influenced_by,
                    external.multiplier,
                    to_world.transform_point3(particle.position),
                    to_world.transform_vector3(particle.velocity),
                    particle.size.x,
                    life,
                    roll,
                    emitter.flat,
                    seconds,
                );
                particle.velocity = from_world.transform_vector3(felt);
            }

            let mut carried = particle.velocity;
            if let Some(velocity) = &emitter.velocity_over_lifetime {
                carried += along(velocity, life, roll, space, world_from_local);
            }
            if let Some(noise) = noise {
                let world = match space {
                    ParticleSpace::World => particle.position,
                    ParticleSpace::Local => world_from_local.transform_point3(particle.position),
                };
                let mut field = noise_at((world * noise.frequency) + drift) * noise.strength;
                if emitter.flat {
                    field.z = 0.0;
                }
                carried += in_space(field, ParticleSpace::World, space, world_from_local);
            }
            let from = particle.position;
            particle.position += carried * seconds;
            particle.moving = carried;
            if let Some(collision) = meeting {
                if !planes.is_empty() {
                    if let Some((at, normal)) =
                        met_plane(particle, from, collision, planes, space, world_from_local)
                    {
                        respond(particle, at, normal, collision, life, space, world_from_local);
                        if meetings {
                            let trigger = SubEmitterTrigger::Collision;
                            self.fired.push(Fired::of(particle, trigger, space, world_from_local));
                        }
                    }
                } else if provider.is_some() {
                    casts.push(ParticleCast {
                        from: in_world(from).to_array(),
                        to: in_world(particle.position).to_array(),
                        radius: radius_of(particle, collision),
                    });
                }
            }

            if let Some(size) = &emitter.size_over_lifetime {
                particle.size = particle.start_size
                    * along_axes(size, emitter.size_over_lifetime_3d.as_ref(), life, roll);
            }
            if let Some(turning) = &emitter.rotation_over_lifetime {
                particle.rotation +=
                    turned(turning, emitter.rotation_over_lifetime_3d.as_ref(), life, roll)
                        * seconds;
            }
            if let Some(color) = &emitter.color_over_lifetime {
                let over = color.at(life, roll);
                particle.color =
                    particle.start_color * Vec4::new(over.red, over.green, over.blue, over.alpha);
            }
        }
        if let (Some(provider), Some(collision)) = (provider, meeting) {
            let mut hits = vec![ParticleHit::default(); casts.len()];
            provider.cast(&casts, emitter.collides_with, &mut hits);
            for (particle, hit) in self.particles.iter_mut().zip(&hits) {
                let normal = Vec3::from_array(hit.normal);
                if hit.met == 0 || !normal.is_finite() || normal.length_squared() < 1e-6 {
                    continue;
                }
                let life = (particle.age / particle.lifetime).clamp(0.0, 1.0);
                respond(
                    particle,
                    Vec3::from_array(hit.point),
                    normal.normalize(),
                    collision,
                    life,
                    space,
                    world_from_local,
                );
                if meetings {
                    let trigger = SubEmitterTrigger::Collision;
                    self.fired.push(Fired::of(particle, trigger, space, world_from_local));
                }
            }
        }
        if deaths {
            let trigger = SubEmitterTrigger::Death;
            for particle in &self.particles {
                if particle.age >= particle.lifetime {
                    self.fired.push(Fired::of(particle, trigger, space, world_from_local));
                }
            }
        }
        self.particles.retain(|particle| particle.age < particle.lifetime);

        // The trails behind those left, where they have gone.
        match &emitter.trails {
            Some(trails) if trails.mode == TrailMode::Particle => {
                follow(&mut self.trails, &self.particles, trails, self.elapsed);
            }
            _ => self.trails.clear(),
        }
    }
}

/// How a particle sent out now is turned, `through` of the way through the cycle: on its face as
/// its Start Rotation says, and about X and Y as a 3D Start Rotation does.
fn start_turn(emitter: &ParticleEmitter, through: f32, dice: &mut Dice) -> Vec3 {
    let z = emitter.start_rotation.at(through, dice.roll()).to_radians();
    match &emitter.start_rotation_3d {
        Some(axes) => Vec3::new(
            axes.x.at(through, dice.roll()).to_radians(),
            axes.y.at(through, dice.roll()).to_radians(),
            z,
        ),
        None => Vec3::new(0.0, 0.0, z),
    }
}

/// Where a run's cycles send particles out to: its particles, and what it notes of their births for
/// its sub-emitters.
struct Sending<'a> {
    particles: &'a mut Vec<Particle>,
    next_id: &'a mut u64,
    fired: &'a mut Vec<Fired>,
    listens: u8,
}

impl Sending<'_> {
    /// Sends `count` particles out, `through` of the way through the cycle, as far as there is room
    /// for them: from the emitter's shape where it is, or where `from` puts it; taking from the
    /// particle that fired a sub-emitter what `inherited` says.
    #[allow(clippy::too_many_arguments)]
    fn emit(
        &mut self,
        emitter: &ParticleEmitter,
        world_from_local: &Affine3A,
        from: Option<&Affine3A>,
        dice: &mut Dice,
        count: u32,
        through: f32,
        inherited: Option<(&Fired, &ParticleSubEmitter)>,
    ) {
        for _ in 0..count {
            if !self.send(emitter, world_from_local, from, dice, through, inherited) {
                break;
            }
        }
    }

    /// Sends one particle out, unless there are as many as there may be: whether it did.
    fn send(
        &mut self,
        emitter: &ParticleEmitter,
        world_from_local: &Affine3A,
        from: Option<&Affine3A>,
        dice: &mut Dice,
        through: f32,
        inherited: Option<(&Fired, &ParticleSubEmitter)>,
    ) -> bool {
        if self.particles.len() >= emitter.max_particles as usize {
            return false;
        }

        let mut lifetime = emitter.start_lifetime.at(through, dice.roll());
        if let Some((fired, sub)) = inherited
            && sub.inherit_lifetime
        {
            lifetime *= fired.lifetime;
        }
        if lifetime <= 0.0 {
            return true;
        }

        let (mut place, mut way) = point_in(emitter.shape, dice);
        if emitter.randomize_direction > 0.0 {
            let random = dice.unit_vector();
            way = way
                .lerp(random, emitter.randomize_direction.clamp(0.0, 1.0))
                .try_normalize()
                .unwrap_or(way);
        }

        // Drawn flat, every shape lies in the emitter's XY plane, where a 2D game is: a cone is a fan,
        // a sphere a circle, a hemisphere its upper half and a box a rectangle.
        if emitter.flat {
            place.z = 0.0;
            way = Vec3::new(way.x, way.y, 0.0).try_normalize().unwrap_or(Vec3::Y);
        }

        let speed = emitter.start_speed.at(through, dice.roll());
        let (position, velocity) = match (from, emitter.simulation_space) {
            (None, ParticleSpace::Local) => (place, way * speed),
            (None, ParticleSpace::World) => (
                world_from_local.transform_point3(place),
                world_from_local.transform_vector3(way).try_normalize().unwrap_or(way) * speed,
            ),
            // A sub-emitter's, from where a firing puts its shape, and going as some of the particle
            // that fired it went too, in its own space.
            (Some(frame), space) => {
                let at = frame.transform_point3(place);
                let mut going = frame.transform_vector3(way).try_normalize().unwrap_or(way) * speed;
                if let Some((fired, sub)) = inherited {
                    going += fired.velocity * sub.inherit_velocity;
                }
                match space {
                    ParticleSpace::World => (at, going),
                    ParticleSpace::Local => {
                        let local_from_world = world_from_local.inverse();
                        (
                            local_from_world.transform_point3(at),
                            local_from_world.transform_vector3(going),
                        )
                    }
                }
            }
        };

        let color = emitter.start_color.at(through, dice.roll());
        let mut color = Vec4::new(color.red, color.green, color.blue, color.alpha);
        let wide = emitter.start_size.at(through, dice.roll()).max(0.0);
        let mut size = match &emitter.start_size_3d {
            Some(axes) => Vec3::new(
                wide,
                axes.y.at(through, dice.roll()).max(0.0),
                axes.z.at(through, dice.roll()).max(0.0),
            ),
            None => Vec3::splat(wide),
        };
        let roll = dice.roll();
        if let Some((fired, sub)) = inherited {
            if sub.inherit_color {
                color *= fired.color;
            }
            if sub.inherit_size {
                size *= fired.size;
            }
        }

        // As its life starts: its size, color and turn over its life read at its start.
        let size_now = emitter.size_over_lifetime.as_ref().map_or(size, |over| {
            size * along_axes(over, emitter.size_over_lifetime_3d.as_ref(), 0.0, roll)
        });
        let color_now = emitter.color_over_lifetime.as_ref().map_or(color, |over| {
            let over = over.at(0.0, roll);
            color * Vec4::new(over.red, over.green, over.blue, over.alpha)
        });
        let mut rotation = start_turn(emitter, through, dice);
        if let Some((fired, sub)) = inherited
            && sub.inherit_rotation
        {
            rotation += fired.rotation;
        }
        let id = *self.next_id;
        *self.next_id += 1;
        let particle = Particle {
            position,
            velocity,
            age: 0.0,
            lifetime,
            size: size_now,
            rotation,
            color: color_now,
            gravity: emitter.gravity.at(through, dice.roll()),
            start_size: size,
            start_color: color,
            roll,
            moving: velocity,
            id,
        };
        if self.listens & SubEmitterTrigger::Birth.bit() != 0 {
            let space = emitter.simulation_space;
            let trigger = SubEmitterTrigger::Birth;
            self.fired.push(Fired::of(&particle, trigger, space, world_from_local));
        }
        self.particles.push(particle);
        true
    }
}

/// What a number over a particle's life is along X, Y and Z, `life` of the way through it, for its
/// `roll`: `number` along X, and along Y and Z what `axes` says, or `number` too where it says
/// nothing; never below nought.
fn along_axes(
    number: &crate::particles::ParticleNumber,
    axes: Option<&crate::particles::ParticleSize3d>,
    life: f32,
    roll: f32,
) -> Vec3 {
    let x = number.at(life, roll).max(0.0);
    match axes {
        Some(axes) => Vec3::new(x, axes.y.at(life, roll).max(0.0), axes.z.at(life, roll).max(0.0)),
        None => Vec3::splat(x),
    }
}

/// How fast a particle turns about X, Y and Z, in radians a second, `life` of the way through it, for
/// its `roll`: `number` about Z, its face, and about X and Y what `axes` says, or nothing.
fn turned(
    number: &crate::particles::ParticleNumber,
    axes: Option<&crate::particles::ParticleRotation3d>,
    life: f32,
    roll: f32,
) -> Vec3 {
    let z = number.at(life, roll).to_radians();
    match axes {
        Some(axes) => {
            Vec3::new(axes.x.at(life, roll).to_radians(), axes.y.at(life, roll).to_radians(), z)
        }
        None => Vec3::new(0.0, 0.0, z),
    }
}

/// `way`, a way in `from`'s space, in `to`'s: turned, and sized, as the emitter is between the two.
fn in_space(
    way: Vec3,
    from: ParticleSpace,
    to: ParticleSpace,
    world_from_local: &Affine3A,
) -> Vec3 {
    match (from, to) {
        (ParticleSpace::Local, ParticleSpace::World) => world_from_local.transform_vector3(way),
        (ParticleSpace::World, ParticleSpace::Local) => {
            world_from_local.inverse().transform_vector3(way)
        }
        _ => way,
    }
}

/// What `axes` are `life` of the way through a particle's life, for its `roll`, in `space`.
fn along(
    axes: &ParticleAxes,
    life: f32,
    roll: f32,
    space: ParticleSpace,
    world_from_local: &Affine3A,
) -> Vec3 {
    let way = Vec3::new(axes.x.at(life, roll), axes.y.at(life, roll), axes.z.at(life, roll));
    in_space(way, axes.space, space, world_from_local)
}

/// The noise field at `place`: a way along each axis from -1 to 1, smooth, each axis its own
/// gradient noise, as Perlin's improved noise is made (SIGGRAPH 2002), its gradients picked by a
/// hash of the lattice point rather than a table.
pub fn noise_at(place: Vec3) -> Vec3 {
    Vec3::new(
        gradient_noise(place),
        gradient_noise(place + Vec3::new(31.416, -17.21, 9.73)),
        gradient_noise(place + Vec3::new(-23.17, 41.53, -6.89)),
    )
}

/// Gradient noise at `place`, about -1 to 1: the lattice's corners round it, each with a gradient of
/// Perlin's twelve, blended by his quintic fade.
fn gradient_noise(place: Vec3) -> f32 {
    let floor = place.floor();
    let inside = place - floor;
    let cell = floor.as_ivec3();
    let fade = |t: f32| t * t * t * ((t * ((t * 6.0) - 15.0)) + 10.0);
    let (u, v, w) = (fade(inside.x), fade(inside.y), fade(inside.z));

    let corner = |dx: i32, dy: i32, dz: i32| {
        let hash = lattice_hash(cell.x + dx, cell.y + dy, cell.z + dz);
        let d = inside - Vec3::new(dx as f32, dy as f32, dz as f32);
        match hash & 15 {
            0 | 12 => d.x + d.y,
            1 | 13 => -d.x + d.y,
            2 => d.x - d.y,
            3 => -d.x - d.y,
            4 => d.x + d.z,
            5 => -d.x + d.z,
            6 => d.x - d.z,
            7 => -d.x - d.z,
            8 => d.y + d.z,
            9 | 14 => -d.y + d.z,
            10 => d.y - d.z,
            _ => -d.y - d.z,
        }
    };
    let lerp = |a: f32, b: f32, t: f32| a + ((b - a) * t);
    let x00 = lerp(corner(0, 0, 0), corner(1, 0, 0), u);
    let x10 = lerp(corner(0, 1, 0), corner(1, 1, 0), u);
    let x01 = lerp(corner(0, 0, 1), corner(1, 0, 1), u);
    let x11 = lerp(corner(0, 1, 1), corner(1, 1, 1), u);
    lerp(lerp(x00, x10, v), lerp(x01, x11, v), w)
}

/// A lattice point's number, mixed well enough that neighbors' gradients have nothing to do with each
/// other.
fn lattice_hash(x: i32, y: i32, z: i32) -> u32 {
    let mut hash = (x as u32).wrapping_mul(0x8DA6_B343)
        ^ (y as u32).wrapping_mul(0xD816_3841)
        ^ (z as u32).wrapping_mul(0xCB1A_B31F);
    hash ^= hash >> 13;
    hash = hash.wrapping_mul(0x5BD1_E995);
    hash ^ (hash >> 15)
}

/// How many particles `burst` sends out between `from` and `to` seconds into a cycle `duration`
/// long: those due after `from`, or at it where `opening`, and at or before `to` - before the cycle's
/// end, which is the next one's start.
pub fn bursts_between(
    burst: ParticleBurst,
    from: f32,
    to: f32,
    opening: bool,
    duration: f32,
) -> u32 {
    let (time, count, cycles, interval) = match burst {
        ParticleBurst::Once { time, count } => (time, count, 1, 0.0),
        ParticleBurst::Repeated { time, count, cycles, interval } => {
            (time, count, cycles, interval)
        }
    };
    if time >= duration || time < 0.0 {
        return 0;
    }

    let due = |at: f32| (at > from || (opening && at >= from)) && at <= to && at < duration;
    if interval <= 0.0 || cycles == 1 {
        return if due(time) { count } else { 0 };
    }

    // Every k with time + k * interval due, k from 0 to the last cycle, or on through the cycle.
    let last = if cycles == 0 { ((duration - time) / interval).floor() as u32 } else { cycles - 1 };
    let first = ((from - time) / interval).floor().max(0.0) as u32;
    let mut sent = 0;
    for k in first..=last.min(first + 1 + ((to - from) / interval).ceil() as u32) {
        if due(time + (k as f32 * interval)) {
            sent += count;
        }
    }

    sent
}

/// When `burst` sends its last particles in a cycle `duration` long, in seconds since it started:
/// its time, its last cycle's, or the cycle's end for one that repeats on through it.
fn last_burst(burst: ParticleBurst, duration: f32) -> f32 {
    match burst {
        ParticleBurst::Once { time, .. } => time,
        ParticleBurst::Repeated { time, cycles, interval, .. } => {
            if interval <= 0.0 || cycles == 1 {
                time
            } else if cycles == 0 {
                duration
            } else {
                time + ((cycles - 1) as f32 * interval)
            }
        }
    }
}

/// A place in `shape` and the way out from it, in the emitter's space.
pub fn point_in(shape: ParticleShape, dice: &mut Dice) -> (Vec3, Vec3) {
    // A share of a radius, from its inside edge out, spread evenly over an area or a volume.
    let across = |dice: &mut Dice, thickness: f32, power: f32| {
        let inner = (1.0 - thickness.clamp(0.0, 1.0)).powf(power);
        (inner + (1.0 - inner) * dice.roll()).powf(1.0 / power)
    };

    match shape {
        ParticleShape::Cone { angle, radius, thickness } => {
            let turn = std::f32::consts::TAU * dice.roll();
            let (sin, cos) = turn.sin_cos();
            let out = Vec3::new(cos, 0.0, sin);
            let spread = angle.clamp(0.0, 89.9).to_radians().tan();
            if radius > 1e-5 {
                let share = across(dice, thickness, 2.0);
                (out * share * radius, (Vec3::Y + out * share * spread).normalize())
            } else {
                let share = dice.roll().sqrt();
                (Vec3::ZERO, (Vec3::Y + out * share * spread).normalize())
            }
        }
        ParticleShape::Sphere { radius, thickness } => {
            let way = dice.unit_vector();
            (way * across(dice, thickness, 3.0) * radius, way)
        }
        ParticleShape::Hemisphere { radius, thickness } => {
            let mut way = dice.unit_vector();
            way.y = way.y.abs();
            (way * across(dice, thickness, 3.0) * radius, way)
        }
        ParticleShape::Box { width, height, depth } => {
            let place = Vec3::new(dice.roll() - 0.5, dice.roll() - 0.5, dice.roll() - 0.5)
                * Vec3::new(width, height, depth);
            (place, Vec3::Y)
        }
        ParticleShape::Circle { radius, thickness, arc } => {
            let turn = arc.clamp(0.0, 360.0).to_radians() * dice.roll();
            let (sin, cos) = turn.sin_cos();
            let way = Vec3::new(cos, sin, 0.0);
            (way * across(dice, thickness, 2.0) * radius, way)
        }
        ParticleShape::Edge { length } => {
            (Vec3::new((dice.roll() - 0.5) * length, 0.0, 0.0), Vec3::Y)
        }
    }
}

/// Picks numbers for a run: SplitMix64, small and quick, and the same from the same seed.
#[derive(Debug, Clone, Copy)]
pub struct Dice(pub u64);

impl Dice {
    /// The next number, any of a u64's.
    pub fn number(&mut self) -> u64 {
        self.0 = self.0.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mut z = self.0;
        z = (z ^ (z >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        z = (z ^ (z >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        z ^ (z >> 31)
    }

    /// A number from zero up to, and not including, one.
    pub fn roll(&mut self) -> f32 {
        (self.number() >> 40) as f32 / (1u64 << 24) as f32
    }

    /// A way, of length one, any way evenly.
    pub fn unit_vector(&mut self) -> Vec3 {
        let z = (2.0 * self.roll()) - 1.0;
        let turn = std::f32::consts::TAU * self.roll();
        let across = (1.0 - (z * z)).max(0.0).sqrt();
        let (sin, cos) = turn.sin_cos();
        Vec3::new(across * cos, across * sin, z)
    }
}

/// What an emitter's particles meet this frame: the planes, the provider of the world's colliders
/// its Collision module names, if it is registered, and the force fields.
#[derive(Clone, Copy, Default)]
pub struct Surroundings<'a> {
    /// Every plane in the world.
    pub planes: &'a [CollisionPlane],
    /// Every Particle Force Field in the world.
    pub(crate) fields: &'a [FieldAt],
    /// The provider whose colliders it meets in World mode.
    pub provider: Option<&'a ColliderProvider>,
}

/// Every emitter's run, by its entity; see the module's notes.
#[derive(Resource, Default)]
pub struct ParticleRuns {
    runs: HashMap<Entity, ParticleRun>,
    /// What the next run's numbers are picked from.
    seed: u64,
    /// Whether the runs are the editor's preview's, made while the game was edited.
    editing: bool,
}

impl ParticleRuns {
    /// The run of the emitter on `entity`, if it has one.
    pub fn get(&self, entity: Entity) -> Option<&ParticleRun> {
        self.runs.get(&entity)
    }

    /// Every run, by its emitter's entity.
    pub fn iter(&self) -> impl Iterator<Item = (Entity, &ParticleRun)> {
        self.runs.iter().map(|(entity, run)| (*entity, run))
    }
}

/// Moves every emitter's particles on by the frame's time while the game plays, acting first on
/// what was asked of it, and holds them while it is paused; while it is edited, moves those the
/// editor plays alone. An emitter is moved before the sub-emitters under it, which play at what
/// its particles did; see [`super::subemitter`]. See the module's notes.
#[allow(clippy::too_many_arguments)]
pub(crate) fn simulate(
    play: Option<Res<GamePlay>>,
    time: Option<Res<Time>>,
    requests: Res<ParticleRequests>,
    mut preview: Option<ResMut<ParticlePreview>>,
    below: Query<&Children>,
    above: Query<&ChildOf>,
    surfaces: Query<(&ParticlePlane, &GlobalTransform), Without<EngineOwned>>,
    forces: Query<
        (&ParticleForceField, &GlobalTransform, Option<&EntityLayer>),
        Without<EngineOwned>,
    >,
    colliders: Option<Res<ParticleColliders>>,
    mut runs: ResMut<ParticleRuns>,
    emitters: Query<(Entity, &ParticleEmitter, &GlobalTransform), GamesOrPrepared>,
    images: Option<Res<Assets<Image>>>,
    image_events: Option<Res<Messages<AssetEvent<Image>>>>,
    mut grids: Local<VectorGrids>,
) {
    // Every frame, whatever plays: a texture changed while nothing read it is read again once
    // something does.
    if let Some(events) = image_events.as_deref() {
        grids.forget_changed(events);
    }

    let mode = play.map_or(GameMode::Playing, |play| play.mode());
    let editing = mode == GameMode::Editing;
    let asked = requests.take();

    // A run is the game's or the editor's, never both: each begins with none of the other's, and
    // what the editor plays from its start, its clock too.
    if runs.editing != editing {
        runs.runs.clear();
        runs.editing = editing;
        if let Some(preview) = preview.as_deref_mut() {
            preview.restart = true;
        }
    }

    if mode == GameMode::Paused {
        // Kept for when it plays again.
        for (entity, request) in asked {
            requests.ask(entity, request);
        }
        return;
    }

    // Each sub-emitter's parent, the nearest emitter above it.
    let parents = parents_of(&emitters, &above);

    // While the game is edited, only what the editor plays, and nothing a game asked of it; a
    // sub-emitter picked plays its whole effect, from the emitter at its top.
    let shown = match preview.as_deref_mut() {
        Some(preview) if editing => {
            if preview.restart {
                preview.restart = false;
                preview.seconds = 0.0;
                runs.runs.clear();
            }
            let picked: Vec<Entity> =
                preview.picked.iter().map(|&entity| top_of(entity, &parents)).collect();
            Some(previewed(&picked, &below, |entity| emitters.contains(entity)))
        }
        None if editing => {
            runs.runs.clear();
            requests.settle(HashMap::default());
            return;
        }
        _ => None,
    };
    let held = editing && preview.as_deref().is_some_and(|preview| preview.paused);

    let seconds = time.map_or(1.0 / 60.0, |time| time.delta_secs());
    let mut asked_of: HashMap<Entity, Vec<ParticleRequest>> = HashMap::default();
    if !editing {
        for (entity, request) in asked {
            asked_of.entry(entity).or_default().push(request);
        }
    }

    // The planes particles meet, where an emitter has particles meet them; the fields that move
    // them, where one feels them.
    let planes = if emitters.iter().any(|(_, emitter, _)| emitter.collision.is_some()) {
        planes_of(&surfaces)
    } else {
        Vec::new()
    };
    let fields = if emitters.iter().any(|(_, emitter, _)| emitter.external_forces.is_some()) {
        fields_of(&forces, images.as_deref(), &mut grids)
    } else {
        Vec::new()
    };

    // What each emitter's sub-emitters fire on, and every emitter moved before those under it.
    let mut listens: HashMap<Entity, u8> = HashMap::default();
    for (&sub, &parent) in &parents {
        if let Ok((_, emitter, _)) = emitters.get(sub)
            && let Some(fired_by) = &emitter.sub_emitter
        {
            *listens.entry(parent).or_default() |= fired_by.trigger.bit();
        }
    }
    let mut order: Vec<_> = emitters.iter().collect();
    order.sort_by_cached_key(|(entity, _, _)| depth_of(*entity, &parents));

    let ParticleRuns { runs, seed, .. } = &mut *runs;
    let mut states = HashMap::default();
    let mut there: HashSet<Entity> = HashSet::default();
    for (entity, emitter, transform) in order {
        if shown.as_ref().is_some_and(|shown| !shown.contains(&entity)) {
            continue;
        }
        there.insert(entity);
        let world_from_local = transform.affine();
        let around = Surroundings {
            planes: &planes,
            fields: &fields,
            provider: emitter.collision.as_ref().and_then(|collision| {
                colliders.as_deref()?.chosen(&collision.collide_with, emitter.flat)
            }),
        };
        let mut run = runs.remove(&entity).unwrap_or_else(|| {
            *seed = seed.wrapping_add(1);
            ParticleRun::new(seed.wrapping_mul(0x2545_F491_4F6C_DD1D) ^ entity.to_bits())
        });
        run.listen(listens.get(&entity).copied().unwrap_or(0));

        // Played by the editor from its start, whatever it says it does as play starts; a
        // sub-emitter as its parent fires it alone.
        let sub = emitter.sub_emitter.as_ref();
        if !run.awoken {
            run.awoken = true;
            run.cycle.last_place = Some(world_from_local.translation.into());
            if sub.is_none() && (emitter.play_on_awake || editing) {
                run.play(emitter, &world_from_local, &around);
            }
        }

        for request in asked_of.remove(&entity).unwrap_or_default() {
            match request {
                ParticleRequest::Play if sub.is_none() => {
                    run.play(emitter, &world_from_local, &around);
                }
                ParticleRequest::Play => {}
                ParticleRequest::Stop { clear } => run.stop(clear),
                ParticleRequest::Emit(count) => run.emit(emitter, &world_from_local, count),
            }
        }

        if !held {
            let seconds = seconds * emitter.simulation_speed.max(0.0);
            match sub {
                None => run.step(emitter, &world_from_local, seconds, &around),
                Some(sub) => {
                    let parent = parents.get(&entity).and_then(|&parent| {
                        let (_, above, frame) = emitters.get(parent).ok()?;
                        Some((runs.get(&parent)?, above.simulation_space, frame.affine()))
                    });
                    run.step_sub(emitter, sub, &world_from_local, seconds, &around, parent);
                }
            }
        }
        states.insert(
            entity,
            ParticleState { count: run.particles.len() as u32, playing: run.playing() },
        );
        runs.insert(entity, run);
    }

    // An emitter gone, or switched off, goes with its particles; while the game is edited, one no
    // longer picked too.
    runs.retain(|entity, _| there.contains(entity));
    if let Some(preview) = preview.as_deref_mut().filter(|_| editing) {
        preview.emitters = states.len() as u32;
        preview.count = states.values().map(|state: &ParticleState| state.count).sum();
        preview.playing = states.values().any(|state| state.playing);
        // Its clock runs while something plays, and holds while it is paused.
        if !held && !states.is_empty() {
            preview.seconds += seconds;
        }
    }
    requests.settle(states);
}

/// Each sub-emitter's parent: the nearest emitter above it in the hierarchy. One with none above it
/// has none, and nothing fires it.
fn parents_of(
    emitters: &Query<(Entity, &ParticleEmitter, &GlobalTransform), GamesOrPrepared>,
    above: &Query<&ChildOf>,
) -> HashMap<Entity, Entity> {
    let mut parents = HashMap::default();
    for (entity, emitter, _) in emitters {
        if emitter.sub_emitter.is_none() {
            continue;
        }
        let mut at = entity;
        while let Ok(child_of) = above.get(at) {
            at = child_of.parent();
            if emitters.contains(at) {
                parents.insert(entity, at);
                break;
            }
        }
    }
    parents
}

/// How many sub-emitters up from `entity` it is to an emitter that is none: 0 for one that is none.
fn depth_of(entity: Entity, parents: &HashMap<Entity, Entity>) -> usize {
    let mut depth = 0;
    let mut at = entity;
    while let Some(&parent) = parents.get(&at) {
        depth += 1;
        at = parent;
        if depth > parents.len() {
            break;
        }
    }
    depth
}

/// The emitter at the top of `entity`'s effect: the one its sub-emitters fire up to, or itself.
fn top_of(entity: Entity, parents: &HashMap<Entity, Entity>) -> Entity {
    let mut at = entity;
    for _ in 0..=parents.len() {
        match parents.get(&at) {
            Some(&parent) => at = parent,
            None => break,
        }
    }
    at
}

/// The emitters on `picked` and on every entity under them, each once.
fn previewed(
    picked: &[Entity],
    below: &Query<&Children>,
    is_emitter: impl Fn(Entity) -> bool,
) -> HashSet<Entity> {
    let mut found = HashSet::default();
    let mut next = picked.to_vec();
    while let Some(entity) = next.pop() {
        if is_emitter(entity) {
            found.insert(entity);
        }
        if let Ok(children) = below.get(entity) {
            next.extend(children.iter());
        }
    }
    found
}

#[cfg(test)]
mod tests;
