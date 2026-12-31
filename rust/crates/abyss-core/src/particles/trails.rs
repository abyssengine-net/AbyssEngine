//! Trails: ribbons drawn behind particles, or through them.
//!
//! # Two modes
//!
//! With a Trails module ([`ParticleTrails`]) an emitter's particles are also drawn with ribbons:
//!
//! - **Particle**: each particle, as many as Ratio says, leaves a trail of where it has been (a
//!   point every Minimum Vertex Distance it moves, each lasting Lifetime of its particle's life)
//!   that dies with it, or, without Die with Particles, fades out as its points expire.
//! - **Ribbon**: one ribbon through the emitter's particles from newest to oldest, or as many as
//!   Ribbon Count says, each particle on one of them in turn.
//!
//! # How a ribbon looks
//!
//! Its head is the particle, or the ribbon's newest; from head to tail Width over Trail and Color
//! over Trail go from their start to their end. Its width is that times its particle's size where
//! Size affects Width; its color is that times Color over Lifetime, read at the particle's age,
//! and times the particle's color where Inherit Particle Color is set. Its texture runs along it
//! as Texture Mode says: stretched from head to tail, or tiled once every Tile Length units.
//!
//! # Its own look
//!
//! A trail is drawn with its own texture, a soft streak until one is set, and in 3D its own
//! material, each kept among the emitter's choices like its texture and material
//! ([`TRAIL_TEXTURE_CHOICE`], [`TRAIL_MATERIAL_CHOICE`]); either may be Same as Particles, the
//! emitter's own. In 3D the particle shader turns each ribbon around its direction to face the
//! camera, as a stretched particle is turned; flat, it lies in the XY plane.

use std::collections::VecDeque;

use bevy_asset::{Handle, RenderAssetUsages};
use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;
use bevy_image::{Image, ImageSampler};
use bevy_math::{Affine3A, Vec2, Vec3, Vec4};
use bevy_mesh::{Indices, Mesh, PrimitiveTopology};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_render::render_resource::{Extent3d, TextureDimension, TextureFormat};

use super::simulate::Particle;
use super::{EmitterMaterial, ParticleColor, ParticleEmitter, ParticleNumber, ParticleSpace};
use crate::asset::AssetRegistry;
use crate::hint::{Range, Tooltip};
use crate::{AbyssError, AbyssResult};

/// Where an emitter keeps its trails' texture among its choices.
pub const TRAIL_TEXTURE_CHOICE: &str = "trail_texture";

/// Where an emitter keeps its trails' material among its choices.
pub const TRAIL_MATERIAL_CHOICE: &str = "trail_material";

/// The picture a trail is drawn with until it is given one: white, opaque along its middle and
/// fading to nothing at its edges, the same all along it.
pub const SOFT_STREAK: Handle<Image> =
    bevy_asset::uuid_handle!("8d2b4f61-3a7c-4e95-b0d8-1c6e9f2a5b37");

/// What a trail's texture is where it is its particles': the emitter's own texture, never an
/// image of its own.
pub const SAME_AS_PARTICLES: Handle<Image> =
    bevy_asset::uuid_handle!("5e7a9c1b-4d26-4f83-a0b9-2c8e6d4f1a73");

/// How many pixels along [`SOFT_STREAK`] is, and across.
const SOFT_STREAK_SIZE: (u32, u32) = (16, 64);

/// What a trail's ribbon is in the drawing the particle shader reads ([`super::draw::DRAWING`]):
/// none of the render modes' numbers, which turns it across the way it goes as the camera sees it.
pub const RIBBON_DRAWING: f32 = 5.0;

/// How a trail goes: behind each particle, or through them. See the module's notes.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum TrailMode {
    /// Behind each particle, where it has been.
    #[default]
    Particle,
    /// Through the emitter's particles, from the newest to the oldest.
    Ribbon,
}

/// How a trail's texture lies along it.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum TrailTextureMode {
    /// Once, from its head to its tail, whatever its length.
    #[default]
    Stretch,
    /// Again and again, once every Tile Length units along it.
    Tile,
}

/// Trails: ribbons drawn behind an emitter's particles, or through them. See the module's notes.
#[derive(Debug, Clone, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleTrails {
    /// Behind each particle, or through them.
    #[reflect(@Tooltip("Particle: each particle leaves a trail of where it has been. Ribbon: one ribbon through the particles, from the newest to the oldest."))]
    pub mode: TrailMode,
    /// Particle: the share of particles that leave a trail, from 0, none, to 1, every one.
    #[reflect(@Range(0.0, 1.0))]
    #[reflect(@Tooltip("Particle: the share of particles that leave a trail."))]
    pub ratio: f32,
    /// Particle: how long each point of a trail lasts, as a share of its particle's lifetime.
    pub lifetime: ParticleNumber,
    /// Particle: how far a particle goes before its trail has another point, in units.
    #[reflect(@Tooltip("Particle: how far a particle goes before its trail has another point, in units: less is smoother and costs more."))]
    pub minimum_vertex_distance: f32,
    /// Particle: whether a trail goes as its particle dies, rather than fading out as its points
    /// do.
    #[reflect(@Tooltip("Particle: a trail goes as its particle dies, rather than fading out as its points do."))]
    pub die_with_particles: bool,
    /// Ribbon: how many ribbons the particles are on, each on one in turn.
    #[reflect(@Tooltip("Ribbon: how many ribbons the particles are on, each particle on one in turn."))]
    pub ribbon_count: u32,
    /// How the texture lies along a trail.
    #[reflect(@Tooltip("Stretch: once from its head to its tail. Tile: again and again, once every Tile Length units."))]
    pub texture_mode: TrailTextureMode,
    /// Tile: how far along a trail the texture goes once, in units.
    #[reflect(@Tooltip("Tile: how far along a trail the texture goes once, in units."))]
    pub tile_length: f32,
    /// Whether a trail is as wide as its particle, times Width over Trail.
    #[reflect(@Tooltip("A trail is as wide as its particle, times Width over Trail."))]
    pub size_affects_width: bool,
    /// Particle: whether a trail's points last longer on a bigger particle, its Lifetime times its
    /// size.
    #[reflect(@Tooltip("Particle: a trail's points last longer on a bigger particle, its Lifetime times the particle's size."))]
    pub size_affects_lifetime: bool,
    /// Whether a trail is its particle's color, times its own.
    #[reflect(@Tooltip("A trail is its particle's color, times its own."))]
    pub inherit_particle_color: bool,
    /// Its color over its particle's life.
    pub color_over_lifetime: ParticleColor,
    /// How wide it is along it, from its head to its tail.
    pub width_over_trail: ParticleNumber,
    /// Its color along it, from its head to its tail.
    pub color_over_trail: ParticleColor,
}

impl Default for ParticleTrails {
    /// Behind every particle, a point every fifth of a unit lasting a quarter of its particle's
    /// life, as wide as it is and its color, the texture stretched along it.
    fn default() -> Self {
        Self {
            mode: TrailMode::Particle,
            ratio: 1.0,
            lifetime: ParticleNumber::Constant(0.25),
            minimum_vertex_distance: 0.2,
            die_with_particles: true,
            ribbon_count: 1,
            texture_mode: TrailTextureMode::Stretch,
            tile_length: 1.0,
            size_affects_width: true,
            size_affects_lifetime: false,
            inherit_particle_color: true,
            color_over_lifetime: ParticleColor::default(),
            width_over_trail: ParticleNumber::Constant(1.0),
            color_over_trail: ParticleColor::default(),
        }
    }
}

/// What a trail is drawn with in 3D: none of its own, its texture then saying; the particles'; or a
/// material file. Kept by the world as one of the emitter's choices.
#[derive(Debug, Clone, PartialEq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum TrailMaterial {
    /// None: the trail's texture and the emitter's blending say how it looks.
    #[default]
    None,
    /// What the emitter's particles are drawn with.
    SameAsParticles,
    /// A material of Bevy's own surface.
    Standard(bevy_asset::Handle<crate::surface::SurfaceMaterial>),
    /// A material running a game's shader.
    Shaded(bevy_asset::Handle<crate::shading::ShaderMaterial>),
}

impl TrailMaterial {
    /// What draws a trail of `emitter`'s, as its particles' material says what draws them.
    pub fn of(emitter: &ParticleEmitter) -> EmitterMaterial {
        match &emitter.trail_material {
            Self::None => EmitterMaterial::None,
            Self::SameAsParticles => emitter.material.clone(),
            Self::Standard(handle) => EmitterMaterial::Standard(handle.clone()),
            Self::Shaded(handle) => EmitterMaterial::Shaded(handle.clone()),
        }
    }
}

/// The texture a trail of `emitter`'s is drawn with: its own, or the particles'.
pub fn texture_of(emitter: &ParticleEmitter) -> Handle<Image> {
    if emitter.trail_texture == SAME_AS_PARTICLES {
        emitter.texture.clone()
    } else {
        emitter.trail_texture.clone()
    }
}

/// [`SOFT_STREAK`]'s pixels: white, its opacity falling from the middle across it to each edge
/// along a smooth curve, the same all along it.
pub fn soft_streak() -> Image {
    let (along, across) = SOFT_STREAK_SIZE;
    let middle = (across as f32 - 1.0) / 2.0;
    let mut pixels = Vec::with_capacity((along * across * 4) as usize);
    for y in 0..across {
        let out = (y as f32 - middle).abs() / (middle + 0.5);
        let near = (1.0 - out).clamp(0.0, 1.0);
        let alpha = near * near * (3.0 - 2.0 * near);
        for _ in 0..along {
            pixels.extend_from_slice(&[255, 255, 255, (alpha * 255.0).round() as u8]);
        }
    }

    let mut image = Image::new(
        Extent3d { width: along, height: across, depth_or_array_layers: 1 },
        TextureDimension::D2,
        pixels,
        TextureFormat::Rgba8UnormSrgb,
        RenderAssetUsages::RENDER_WORLD,
    );
    image.sampler = ImageSampler::linear();
    image
}

// ---- Kept among the emitter's choices
// -------------------------------------------------------------

/// What a choice of Same as Particles is written as.
fn same() -> serde_json::Value {
    serde_json::json!({ "same": true })
}

/// Whether `value` says Same as Particles.
fn says_same(value: &serde_json::Value) -> bool {
    value.get("same").and_then(serde_json::Value::as_bool) == Some(true)
}

/// Whether two entities' emitters draw their trails with the same texture, or neither has an
/// emitter (`crate::implied`).
pub(crate) fn same_trail_texture(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<ParticleEmitter>(entity).map(|emitter| &emitter.trail_texture);
    drawn(entity) == drawn(other)
}

/// Whether two entities' emitters draw their trails with the same material, or neither has an
/// emitter (`crate::implied`).
pub(crate) fn same_trail_material(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn =
        |entity| world.get::<ParticleEmitter>(entity).map(|emitter| &emitter.trail_material);
    drawn(entity) == drawn(other)
}

/// The texture an emitter's trails are drawn with, as a scene keeps it: `null` for the soft streak,
/// `{"same":true}` for the particles', and an image as a sprite's is written. `None` for an entity
/// with no emitter, and for an image the engine neither made nor read from a file.
pub(crate) fn trail_texture_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let emitter = world.get_entity(entity).ok()?.get::<ParticleEmitter>()?;
    if emitter.trail_texture == SAME_AS_PARTICLES {
        return Some(same().to_string());
    }
    crate::sprite::image_written(registry, &emitter.trail_texture, &SOFT_STREAK)
        .map(|written| written.to_string())
}

/// Has an emitter draw its trails with the texture `json` names, as [`trail_texture_choice`] writes
/// one.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no image that way, what reading the file refuses,
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no emitter.
pub(crate) fn choose_trail_texture(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    component: ComponentId,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| {
        AbyssError::InvalidChoice(format!("a particle emitter's trail texture {why}: {json}"))
    };
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let handle = if says_same(&value) {
        SAME_AS_PARTICLES
    } else {
        let (image, _) = crate::sprite::image_named(world, registry, &value, &invalid)?;
        if image == crate::asset::NO_ASSET { SOFT_STREAK } else { registry.image(image)? }
    };

    let mut emitter = emitter_mut(world, entity, component)?;
    if emitter.trail_texture != handle {
        emitter.trail_texture = handle;
    }
    Ok(())
}

/// The material an emitter's trails are drawn with, as a scene keeps it: `null` for none,
/// `{"same":true}` for the particles', and a file by its path and identity. `None` for an entity
/// with no emitter, and for a material no file was read for.
pub(crate) fn trail_material_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let emitter = world.get_entity(entity).ok()?.get::<ParticleEmitter>()?;
    let own = match &emitter.trail_material {
        TrailMaterial::None => EmitterMaterial::None,
        TrailMaterial::SameAsParticles => return Some(same().to_string()),
        TrailMaterial::Standard(handle) => EmitterMaterial::Standard(handle.clone()),
        TrailMaterial::Shaded(handle) => EmitterMaterial::Shaded(handle.clone()),
    };
    super::material::material_written(registry, &own)
}

/// Has an emitter draw its trails with the material `json` names, as [`trail_material_choice`]
/// writes one.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no material that way, what reading the file
/// refuses, [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no emitter.
pub(crate) fn choose_trail_material(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    component: ComponentId,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| {
        AbyssError::InvalidChoice(format!("a particle emitter's trail material {why}: {json}"))
    };
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let material = match &value {
        serde_json::Value::Null => TrailMaterial::None,
        value if says_same(value) => TrailMaterial::SameAsParticles,
        serde_json::Value::Object(named) => {
            match super::material::material_named(world, registry, named, &invalid)? {
                EmitterMaterial::Standard(handle) => TrailMaterial::Standard(handle),
                EmitterMaterial::Shaded(handle) => TrailMaterial::Shaded(handle),
                EmitterMaterial::None => TrailMaterial::None,
            }
        }
        _ => return Err(invalid("is neither none, the particles' nor a file")),
    };

    let mut emitter = emitter_mut(world, entity, component)?;
    if emitter.trail_material != material {
        emitter.trail_material = material;
    }
    Ok(())
}

/// The emitter on `entity`, to change.
fn emitter_mut(
    world: &mut World,
    entity: Entity,
    component: ComponentId,
) -> AbyssResult<Mut<'_, ParticleEmitter>> {
    let found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    found.into_mut::<ParticleEmitter>().ok_or(AbyssError::ComponentNotPresent {
        entity: entity.to_bits(),
        component: component.index() as u32,
    })
}

// ---- Behind each particle
// ---------------------------------------------------------------------------

/// A point of a trail: where its particle was, in its emitter's space, and when, in its run's time.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct TrailPoint {
    /// Where.
    pub position: Vec3,
    /// When, in its run's own time.
    pub born: f32,
}

/// A trail behind one particle: where it has been, the oldest first, and the particle as it was
/// last seen, which its head is while it lives.
#[derive(Debug, Clone, PartialEq)]
pub struct Trail {
    /// Its particle, by its id.
    pub id: u64,
    /// Where it has been, the oldest first.
    pub points: VecDeque<TrailPoint>,
    /// Where the particle is, or was last.
    pub head: Vec3,
    /// How wide the particle is, or was last.
    pub width: f32,
    /// The particle's color, or what it was last.
    pub color: Vec4,
    /// How far through its life the particle is, from 0 to 1, or was last.
    pub life: f32,
    /// The particle's roll, which picks its trail's numbers between two.
    pub roll: f32,
    /// How long each point lasts, in seconds.
    pub lasts: f32,
    /// Whether its particle lives, its head where it is; or it is fading out as its points go.
    pub alive: bool,
}

/// Whether the particle `id` leaves a trail, `ratio` of them doing: each by a lot of its own, the
/// same every frame.
pub fn leaves_trail(id: u64, ratio: f32) -> bool {
    ratio >= 1.0 || lot_of(id) < ratio
}

/// A lot of its own for `id`, from 0 up to 1, the same every time it is asked: SplitMix64's mix of
/// it, its top 24 bits.
pub fn lot_of(id: u64) -> f32 {
    let mut z = id.wrapping_add(0x9E37_79B9_7F4A_7C15);
    z = (z ^ (z >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
    z = (z ^ (z >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
    z ^= z >> 31;
    (z >> 40) as f32 / (1u64 << 24) as f32
}

/// Keeps `trails`, those of `particles` that leave one, as `settings` says at `now` in their run's
/// time: a trail begun for each such particle as it is first seen, a point added where it has gone
/// far enough from the last, its head where it is; the points lasted out let go of; a trail whose
/// particle is gone let go of with it, or, without Die with Particles, kept until its points are.
/// Both are in order of their particles' ids, as a run keeps them.
pub fn follow(
    trails: &mut Vec<Trail>,
    particles: &[Particle],
    settings: &ParticleTrails,
    now: f32,
) {
    let mut kept = Vec::with_capacity(trails.len());
    let mut before = std::mem::take(trails).into_iter().peekable();
    let gone = |mut trail: Trail, kept: &mut Vec<Trail>| {
        if !settings.die_with_particles {
            trail.alive = false;
            kept.push(trail);
        }
    };
    for particle in particles {
        while let Some(trail) = before.next_if(|trail| trail.id < particle.id) {
            gone(trail, &mut kept);
        }
        let life = (particle.age / particle.lifetime.max(f32::EPSILON)).clamp(0.0, 1.0);
        let mut trail = match before.next_if(|trail| trail.id == particle.id) {
            Some(trail) => trail,
            None if leaves_trail(particle.id, settings.ratio) => {
                let mut lasts =
                    settings.lifetime.at(life, particle.roll).max(0.0) * particle.lifetime;
                if settings.size_affects_lifetime {
                    lasts *= particle.size.x;
                }
                Trail {
                    id: particle.id,
                    points: VecDeque::new(),
                    head: particle.position,
                    width: particle.size.x,
                    color: particle.color,
                    life,
                    roll: particle.roll,
                    lasts,
                    alive: true,
                }
            }
            None => continue,
        };
        let far = trail.points.back().is_none_or(|last| {
            last.position.distance(particle.position) >= settings.minimum_vertex_distance
        });
        if far {
            trail.points.push_back(TrailPoint { position: particle.position, born: now });
        }
        trail.head = particle.position;
        trail.width = particle.size.x;
        trail.color = particle.color;
        trail.life = life;
        kept.push(trail);
    }
    for trail in before {
        gone(trail, &mut kept);
    }

    for trail in &mut kept {
        while trail.points.front().is_some_and(|point| now - point.born > trail.lasts) {
            trail.points.pop_front();
        }
    }
    kept.retain(|trail| trail.alive || !trail.points.is_empty());
    *trails = kept;
}

// ---- Drawn
// --------------------------------------------------------------------------------------------

/// A point of a ribbon as it is drawn: where, in the world, how wide and its color.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct RibbonPoint {
    /// Where, in the world.
    pub position: Vec3,
    /// How wide.
    pub width: f32,
    /// Its color, linear, and how opaque.
    pub color: Vec4,
}

/// What a trail's look is `t` of the way from its head to its tail, for its particle `life` of the
/// way through its life, as wide as `width` and of `color`, its numbers between two picked by
/// `roll`.
fn look(
    settings: &ParticleTrails,
    t: f32,
    life: f32,
    roll: f32,
    width: f32,
    color: Vec4,
) -> (f32, Vec4) {
    let rgba =
        |color: bevy_color::LinearRgba| Vec4::new(color.red, color.green, color.blue, color.alpha);
    let mut wide = settings.width_over_trail.at(t, roll).max(0.0);
    if settings.size_affects_width {
        wide *= width;
    }
    let mut tint = rgba(settings.color_over_trail.at(t, roll))
        * rgba(settings.color_over_lifetime.at(life, roll));
    if settings.inherit_particle_color {
        tint *= color;
    }
    (wide, tint)
}

/// How far along a ribbon each of `points` is, from 0 at its head to 1 at its tail, by how far it
/// goes: evenly where it goes nowhere.
pub(crate) fn along(points: &[Vec3]) -> Vec<f32> {
    let mut gone = Vec::with_capacity(points.len());
    let mut total = 0.0;
    for (at, point) in points.iter().enumerate() {
        if at > 0 {
            total += point.distance(points[at - 1]);
        }
        gone.push(total);
    }
    if total <= f32::EPSILON {
        let last = (points.len().max(2) - 1) as f32;
        return (0..points.len()).map(|at| at as f32 / last).collect();
    }
    gone.into_iter().map(|distance| distance / total).collect()
}

/// The ribbons `settings` draws for a run's particles and trails, each from its head to its tail,
/// in the world, their particles in `space` where `world_from_local` says: one a trail with its
/// head first, or one through the particles on it from the newest to the oldest. None with fewer
/// than two points.
pub fn ribbons(
    settings: &ParticleTrails,
    particles: &[Particle],
    trails: &[Trail],
    space: ParticleSpace,
    world_from_local: &Affine3A,
) -> Vec<Vec<RibbonPoint>> {
    let in_world = |point: Vec3| match space {
        ParticleSpace::World => point,
        ParticleSpace::Local => world_from_local.transform_point3(point),
    };
    let mut made = Vec::new();
    match settings.mode {
        TrailMode::Particle => {
            for trail in trails {
                let mut points: Vec<Vec3> = Vec::with_capacity(trail.points.len() + 1);
                if trail.alive {
                    points.push(trail.head);
                }
                for point in trail.points.iter().rev() {
                    if points.last().is_none_or(|last| last.distance(point.position) > 1e-5) {
                        points.push(point.position);
                    }
                }
                if points.len() < 2 {
                    continue;
                }
                let ts = along(&points);
                made.push(
                    points
                        .iter()
                        .zip(ts)
                        .map(|(&point, t)| {
                            let (width, color) =
                                look(settings, t, trail.life, trail.roll, trail.width, trail.color);
                            RibbonPoint { position: in_world(point), width, color }
                        })
                        .collect(),
                );
            }
        }
        TrailMode::Ribbon => {
            let count = settings.ribbon_count.max(1) as u64;
            for ribbon in 0..count {
                let on: Vec<&Particle> = particles
                    .iter()
                    .rev()
                    .filter(|particle| particle.id % count == ribbon)
                    .collect();
                if on.len() < 2 {
                    continue;
                }
                let points: Vec<Vec3> = on.iter().map(|particle| particle.position).collect();
                let ts = along(&points);
                made.push(
                    on.iter()
                        .zip(ts)
                        .map(|(particle, t)| {
                            let life = (particle.age / particle.lifetime.max(f32::EPSILON))
                                .clamp(0.0, 1.0);
                            let (width, color) = look(
                                settings,
                                t,
                                life,
                                particle.roll,
                                particle.size.x,
                                particle.color,
                            );
                            RibbonPoint { position: in_world(particle.position), width, color }
                        })
                        .collect(),
                );
            }
        }
    }
    made
}

/// How a ribbon's texture lies along it: a Trails module's, a Trail's.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct RibbonTexture {
    /// Stretched from its head to its tail, or tiled.
    pub mode: TrailTextureMode,
    /// Tiled: how far along it the texture goes once, in units.
    pub tile_length: f32,
}

impl From<&ParticleTrails> for RibbonTexture {
    fn from(settings: &ParticleTrails) -> Self {
        Self { mode: settings.texture_mode, tile_length: settings.tile_length }
    }
}

/// Which way a Trail's or a Line's ribbon faces in 3D.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum RibbonAlignment {
    /// Toward the camera drawing it, across the way it goes as the camera sees it.
    #[default]
    View,
    /// Lying in its entity's XZ plane, facing its +Y, as a Particle Plane does: a car's on the
    /// road.
    Local,
}

/// Which way a ribbon faces as it is drawn.
#[derive(Debug, Clone, Copy, PartialEq)]
pub enum RibbonFacing {
    /// Flat, laid in the XY plane, as a 2D camera draws it.
    Flat,
    /// In 3D, toward whoever looks: turned by the particle shader across the way it goes as the
    /// camera sees it ([`RIBBON_DRAWING`]).
    Camera,
    /// In 3D, lying in the plane whose up this is, in the world: across the way it goes in that
    /// plane, facing that way, however it is looked at ([`LYING_RIBBON_DRAWING`]).
    Lying(Vec3),
}

/// What a ribbon lying in a plane is in the drawing the particle shader reads: its sides across the
/// way it goes in the plane whose up the drawing's other three numbers are, facing that way.
pub const LYING_RIBBON_DRAWING: f32 = 6.0;

/// What a point of a rounded corner is in the drawing the particle shader reads, its ribbon facing
/// the camera: its outer side turned, in the plane facing the camera, from across the way of the
/// piece before it - the way it goes - toward across the way of the piece after, the drawing's
/// other three numbers, as far round as its corner's y says; its inner side as [`inner_corner`]
/// says, each way as long as its piece has to give. So the corner is round however it is looked at,
/// which no way turned in 3D between the two makes it (seen edge on, such a turn is all in one
/// step), and nothing of it is drawn twice but where its pieces cross.
pub const ROUNDED_RIBBON_DRAWING: f32 = 7.0;

/// Where each of a ribbon's points is along it for its texture: from 0 at its head to 1 at its tail
/// stretched, or how many times its texture has gone by tiled.
fn texture_along(texture: RibbonTexture, points: &[RibbonPoint]) -> Vec<f32> {
    match texture.mode {
        TrailTextureMode::Stretch => {
            along(&points.iter().map(|point| point.position).collect::<Vec<_>>())
        }
        TrailTextureMode::Tile => {
            let length = texture.tile_length.max(1e-3);
            let mut gone = 0.0;
            points
                .iter()
                .enumerate()
                .map(|(at, point)| {
                    if at > 0 {
                        gone += point.position.distance(points[at - 1].position);
                    }
                    gone / length
                })
                .collect()
        }
    }
}

/// How a ribbon's corners and ends are drawn, and whether it goes back to where it began: a Line's
/// and a Trail's Corner Vertices, End Cap Vertices and Loop; none of each for an emitter's trails.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct RibbonShape {
    /// How many points round each corner between the two pieces it joins: none cuts it.
    pub corners: u32,
    /// How many points round each end: none leaves it flat.
    pub caps: u32,
    /// Whether it goes on from its last point back to its first, a corner there, with no ends.
    pub closed: bool,
}

/// The most points a corner or an end is rounded with, whatever is asked.
const MOST_ROUNDING: u32 = 64;

/// The way a ribbon goes at each of its points: from the next toward the one before, as its head
/// leads; at its ends, along its first and last pieces, or, `closed`, across the corner it closes
/// on.
fn ways(points: &[RibbonPoint], closed: bool) -> Vec<Vec3> {
    let last = points.len() - 1;
    (0..points.len())
        .map(|at| {
            let ahead = match at {
                0 if closed => points[last - 1].position,
                _ => points[at.saturating_sub(1)].position,
            };
            let behind = match at {
                at if at == last && closed => points[1].position,
                _ => points[(at + 1).min(last)].position,
            };
            (ahead - behind).try_normalize().unwrap_or(Vec3::Y)
        })
        .collect()
}

/// The way from `from` to `to` turned `t` of the way round from one to the other, the short way.
fn turned(from: Vec3, to: Vec3, t: f32) -> Vec3 {
    bevy_math::Quat::IDENTITY.slerp(bevy_math::Quat::from_rotation_arc(from, to), t) * from
}

/// The way from `from` to `to` turned `t` of the way round from one to the other, the short way, in
/// the plane `up` stands out of, where a ribbon flat or lying in it turns its sides: its corner
/// round however far its points stand out of the plane. Turned in 3D where either stands straight
/// out of it.
fn turned_in(from: Vec3, to: Vec3, up: Vec3, t: f32) -> Vec3 {
    let lying = |way: Vec3| way.reject_from_normalized(up).try_normalize();
    let (Some(from_lying), Some(to_lying)) = (lying(from), lying(to)) else {
        return turned(from, to, t);
    };
    let round = from_lying.angle_between(to_lying);
    let round = if from_lying.cross(to_lying).dot(up) < 0.0 { -round } else { round };
    bevy_math::Quat::from_axis_angle(up, round * t) * from_lying
}

/// Where the inner side of a rounded corner's pair `t` of the way round is from the corner, in the
/// plane `up` stands out of, its pieces going `before` and `after` (toward the head), `half` its
/// half width; and which side is inner: its right, 1, or its left, -1, as [`turned_in`] turns it.
/// The first pair's is on the piece before's inner edge, the last's on the piece after's: where the
/// two edges meet, or, where that is further along than the piece has to give (`reach`, before and
/// after, as the plane sees it), that far along. The pairs between have theirs at the corner
/// itself, whose outer sides fan round it. So each piece keeps its whole width up to the corner,
/// and nothing of the corner is drawn twice but where the pieces cross each other. The particle
/// shader's mode 7 finds the same, facing the camera.
fn inner_corner(
    before: Vec3,
    after: Vec3,
    up: Vec3,
    half: f32,
    reach: [f32; 2],
    t: f32,
) -> (Vec3, f32) {
    let lying = |way: Vec3| way.reject_from_normalized(up);
    let (lying_before, lying_after) = (lying(before), lying(after));
    let (Some(way_before), Some(way_after)) =
        (lying_before.try_normalize(), lying_after.try_normalize())
    else {
        return (Vec3::ZERO, 1.0);
    };
    let inward = if way_before.cross(way_after).dot(up) < 0.0 { -1.0 } else { 1.0 };
    if 0.0 < t && t < 1.0 {
        return (Vec3::ZERO, inward);
    }
    let (side_before, side_after) = (way_before.cross(up), way_after.cross(up));
    let turned = side_before.dot(side_after);
    // How far back along each piece its inner edge meets the other's: none for a piece going on
    // straight, without end for one folded straight back.
    let meet = if 1.0 + turned > 1e-9 {
        half * ((1.0 - turned) / (1.0 + turned)).max(0.0).sqrt()
    } else {
        f32::MAX
    };
    // As far along each, so what one leaves of the corner the other covers.
    let along = meet.min(reach[0] * lying_before.length()).min(reach[1] * lying_after.length());
    let inner = if t <= 0.0 {
        side_before * inward * half + way_before * along
    } else {
        side_after * inward * half - way_after * along
    };
    (inner, inward)
}

/// Which way a pair of a ribbon's points is across it.
#[derive(Debug, Clone, Copy)]
enum Across {
    /// Across this way.
    Way(Vec3),
    /// Round a corner: from across the way of the piece before it toward across the way of the
    /// piece after, `t` of the way round, its inner side as [`inner_corner`] says, no further along
    /// either piece than `reach` says. Facing the camera the shader does it
    /// ([`ROUNDED_RIBBON_DRAWING`]).
    Round { before: Vec3, after: Vec3, t: f32, reach: [f32; 2] },
}

/// What a ribbon's mesh is made of as it is made: its points, each said apart from where it is as a
/// corner, and its triangles.
struct Ribboning {
    flat: bool,
    /// Whether each triangle is there both ways round, a ribbon lying in a plane.
    both: bool,
    /// The up of the plane its corners turn in, flat or lying in one; none facing the camera.
    plane: Option<Vec3>,
    at: Vec3,
    /// How the particle shader draws its points, but those round a corner facing the camera.
    drawing: [f32; 4],
    positions: Vec<[f32; 3]>,
    sides: Vec<[f32; 2]>,
    uvs: Vec<[f32; 2]>,
    colors: Vec<[f32; 4]>,
    moving: Vec<[f32; 3]>,
    drawings: Vec<[f32; 4]>,
    indices: Vec<u32>,
}

impl Ribboning {
    /// A point of the mesh at `point`, said apart from it by `corner` - right of the way it goes,
    /// and along it toward its head - for the shader to place in 3D as `drawing` says, or placed so
    /// flat; its index.
    fn vertex(
        &mut self,
        point: &RibbonPoint,
        way: Vec3,
        corner: Vec2,
        uv: [f32; 2],
        drawing: [f32; 4],
    ) -> u32 {
        let middle = point.position - self.at;
        if self.flat {
            // Right of the way it goes, as a 2D camera sees it, as the shader turns one in 3D.
            let right = Vec2::new(way.y, -way.x).try_normalize().unwrap_or(Vec2::X);
            let along = Vec2::new(way.x, way.y).try_normalize().unwrap_or(Vec2::Y);
            self.positions
                .push((middle + ((right * corner.x) + (along * corner.y)).extend(0.0)).to_array());
        } else {
            self.positions.push(middle.to_array());
        }
        self.sides.push(corner.to_array());
        self.uvs.push(uv);
        self.colors.push(point.color.to_array());
        self.moving.push(way.to_array());
        self.drawings.push(drawing);
        (self.positions.len() - 1) as u32
    }

    /// The two points of the mesh either side of `point`, `across` it, `u` along the texture; the
    /// first's index.
    fn pair(&mut self, point: &RibbonPoint, across: Across, u: f32) -> u32 {
        let half = point.width / 2.0;
        let mut uvs = [[u, 0.0], [u, 1.0]];
        let (way, sides, drawing) = match (across, self.plane) {
            (Across::Way(way), _) => {
                (way, [Vec2::new(-half, 0.0), Vec2::new(half, 0.0)], self.drawing)
            }
            // Facing the camera, turned by the shader, which finds its inner side: each piece's way
            // as long as it has to give.
            (Across::Round { before, after, t, reach }, None) => {
                let after = after * reach[1];
                let drawing = [ROUNDED_RIBBON_DRAWING, after.x, after.y, after.z];
                (before * reach[0], [Vec2::new(-half, t), Vec2::new(half, t)], drawing)
            }
            // Flat or lying in a plane: its outer side turned in it, its inner side as
            // `inner_corner` says, said apart as the way it is turned to sees it.
            (Across::Round { before, after, t, reach }, Some(up)) => {
                let way = turned_in(before, after, up, t);
                let (inner, inward) = inner_corner(before, after, up, half, reach, t);
                let right = way.cross(up).try_normalize().unwrap_or(Vec3::ZERO);
                let inside = Vec2::new(inner.dot(right), inner.dot(up.cross(right)));
                let outside = Vec2::new(-inward * half, 0.0);
                // At the middle of the corner, across the middle of the texture.
                if 0.0 < t && t < 1.0 {
                    uvs[usize::from(inward > 0.0)] = [u, 0.5];
                }
                (
                    way,
                    if inward > 0.0 { [outside, inside] } else { [inside, outside] },
                    self.drawing,
                )
            }
        };
        let first = self.vertex(point, way, sides[0], uvs[0], drawing);
        self.vertex(point, way, sides[1], uvs[1], drawing);
        first
    }

    /// A triangle turning counter-clockwise as its corners are said apart, its front: flat, turned
    /// so it is in the XY plane as a 2D camera sees it; in 3D also the other way round, its back,
    /// where it lies in a plane or `either` says it may face either way.
    fn triangle(&mut self, [a, b, c]: [u32; 3], either: bool) {
        if self.flat {
            let [pa, pb, pc] = [a, b, c].map(|at| Vec3::from_array(self.positions[at as usize]));
            let turning = (pb - pa).cross(pc - pa).z;
            self.indices.extend_from_slice(&if turning < 0.0 { [a, c, b] } else { [a, b, c] });
            return;
        }
        self.indices.extend_from_slice(&[a, b, c]);
        if self.both || either {
            self.indices.extend_from_slice(&[a, c, b]);
        }
    }

    /// The two triangles between the pair at `a` and the next at `b`, the ribbon's left side then
    /// its right, toward its tail.
    fn piece(&mut self, a: u32, b: u32, either: bool) {
        self.triangle([a, b + 1, a + 1], either);
        self.triangle([a, b, b + 1], either);
    }

    /// A half disc rounding the ribbon's end at `point`, `way` its way there: ahead of it at its
    /// head, behind it at its tail, `count` points between its two sides.
    fn cap(&mut self, point: &RibbonPoint, way: Vec3, u: f32, count: u32, head: bool) {
        let half = point.width / 2.0;
        let drawing = self.drawing;
        let middle = self.vertex(point, way, Vec2::ZERO, [u, 0.5], drawing);
        let ahead = if head { 1.0 } else { -1.0 };
        let round: Vec<u32> = (0..=count + 1)
            .map(|step| {
                let angle = core::f32::consts::PI * step as f32 / (count + 1) as f32;
                let corner = Vec2::new(half * angle.cos(), ahead * half * angle.sin());
                self.vertex(point, way, corner, [u, (angle.cos() + 1.0) / 2.0], drawing)
            })
            .collect();
        for pair in round.windows(2) {
            let turn = if head { [middle, pair[0], pair[1]] } else { [middle, pair[1], pair[0]] };
            self.triangle(turn, false);
        }
    }
}

/// The mesh of `ribbons`, from where the mesh stands at `at`, facing as `facing` says, its texture
/// lying along it as `texture` says and its corners and ends as `shape` says: two points for each
/// of a ribbon's, one either side, and two triangles between each two. In 3D both are where the
/// point is, their sides said apart for the particle shader to turn across the way it goes, as the
/// camera sees it or in the plane it lies in; flat, laid in the XY plane across it.
///
/// A corner rounded has more pairs where it is, their outer sides turning from across the piece
/// before it to across the piece after, in the plane they turn in - facing the camera, the shader
/// turns them - which fill the gap between the two pieces' outer sides; their inner sides, and the
/// pieces', all where the pieces' inner edges meet, so nothing of it is drawn twice, which a ribbon
/// seen through would show. There both ways round, as which side is outer is the camera's to say.
/// An end rounded is a half disc of points said apart along the way it goes too. A ribbon closed
/// has its first point again at its end, its corner's first pair, and no ends.
pub fn ribbon_mesh(
    ribbons: &[Vec<RibbonPoint>],
    at: Vec3,
    facing: RibbonFacing,
    texture: RibbonTexture,
    shape: RibbonShape,
) -> Mesh {
    let flat = facing == RibbonFacing::Flat;
    let count: usize = ribbons.iter().map(Vec::len).sum();
    let facing = match facing {
        RibbonFacing::Lying(up) => RibbonFacing::Lying(up.try_normalize().unwrap_or(Vec3::Y)),
        other => other,
    };
    let drawing = match facing {
        RibbonFacing::Lying(up) => [LYING_RIBBON_DRAWING, up.x, up.y, up.z],
        RibbonFacing::Flat | RibbonFacing::Camera => [RIBBON_DRAWING, 0.0, 0.0, 0.0],
    };
    let mut made = Ribboning {
        flat,
        both: matches!(facing, RibbonFacing::Lying(_)),
        plane: match facing {
            RibbonFacing::Flat => Some(Vec3::Z),
            RibbonFacing::Lying(up) => Some(up),
            RibbonFacing::Camera => None,
        },
        at,
        drawing,
        positions: Vec::with_capacity(count * 2),
        sides: Vec::with_capacity(count * 2),
        uvs: Vec::with_capacity(count * 2),
        colors: Vec::with_capacity(count * 2),
        moving: Vec::with_capacity(count * 2),
        drawings: Vec::with_capacity(count * 2),
        indices: Vec::new(),
    };
    let corners = shape.corners.min(MOST_ROUNDING);
    let caps = shape.caps.min(MOST_ROUNDING);
    for ribbon in ribbons {
        if ribbon.len() < 2 {
            continue;
        }
        let closed = shape.closed && ribbon.len() > 2;
        let points: std::borrow::Cow<[RibbonPoint]> = if closed {
            std::borrow::Cow::Owned([ribbon.as_slice(), &ribbon[..1]].concat())
        } else {
            std::borrow::Cow::Borrowed(ribbon.as_slice())
        };
        let last = points.len() - 1;
        let ways = ways(&points, closed);
        let us = texture_along(texture, &points);
        let piece_way = |from: usize, to: usize, otherwise: Vec3| {
            (points[from].position - points[to].position).try_normalize().unwrap_or(otherwise)
        };
        // The corner at `at`: the ways of the pieces before and after it, and how far along either
        // its inner side may reach along each: half of it, so the corner at its other end has the
        // other half, or all of it where its other end is the ribbon's.
        let corner_at = |at: usize| {
            let previous = if at == 0 { last - 1 } else { at - 1 };
            let reach = |other: usize| {
                let end = !closed && (other == 0 || other == last);
                let long = points[other].position.distance(points[at].position);
                (if end { long } else { long / 2.0 }).max(1e-3)
            };
            let ways = (piece_way(previous, at, ways[at]), piece_way(at, at + 1, ways[at]));
            (ways.0, ways.1, [reach(previous), reach(at + 1)])
        };

        let mut before: Option<u32> = None;
        for at in 0..points.len() {
            let point = &points[at];
            // A corner rounded: from across the piece before it to across the piece after.
            let rounded = corners > 0 && (0 < at && at < last || (closed && at == 0));
            let turning: Vec<Across> = if rounded {
                let (before, after, reach) = corner_at(at);
                (0..=corners + 1)
                    .map(|step| Across::Round {
                        before,
                        after,
                        t: step as f32 / (corners + 1) as f32,
                        reach,
                    })
                    .collect()
            } else if closed && at == last && corners > 0 {
                // Its first point again, where the corner it closes on begins: that one's first
                // pair.
                let (before, after, reach) = corner_at(0);
                vec![Across::Round { before, after, t: 0.0, reach }]
            } else {
                vec![Across::Way(ways[at])]
            };
            for (step, across) in turning.into_iter().enumerate() {
                let pair = made.pair(point, across, us[at]);
                if let Some(previous) = before {
                    made.piece(previous, pair, rounded && step > 0);
                }
                before = Some(pair);
            }
        }

        if caps > 0 && !closed {
            made.cap(&points[0], ways[0], us[0], caps, true);
            made.cap(&points[last], ways[last], us[last], caps, false);
        }
    }

    let Ribboning { positions, sides, uvs, colors, moving, drawings, indices, .. } = made;
    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, super::draw::MOVED_TO_RENDERER);
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, positions);
    mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, uvs);
    mesh.insert_attribute(Mesh::ATTRIBUTE_COLOR, colors);
    if !flat {
        mesh.insert_attribute(super::draw::CORNER, sides);
        mesh.insert_attribute(super::draw::MOVING, moving);
        mesh.insert_attribute(super::draw::DRAWING, drawings);
    }
    mesh.insert_indices(Indices::U32(indices));
    mesh
}

#[cfg(test)]
mod tests;
