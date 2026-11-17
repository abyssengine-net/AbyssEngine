//! 2D lights: a Point Light 2D's circle or cone, a Global Light 2D's light everything starts in, and
//! the shadows of what a Shadow Caster 2D is on, lighting what a 2D camera draws.
//!
//! # What lights, and what it lights
//!
//! A [`PointLight2D`] shines round its entity as far as its radius, falling off from its inner
//! radius, or in a cone about its entity's up; a [`GlobalLight2D`] lights everything alike. A 2D
//! camera that sees any of them — on a layer its Culling Mask draws, shown — draws what it draws
//! lit by them: the light everything starts in is its Global Lights' together, darkness with none,
//! and each Point Light adds its own. Its 3D camera's picture under it, its clear color and anything
//! it draws are lit alike; the game's interface, drawn by a camera of its own after it, is not. A
//! camera that sees no 2D light draws unlit by them.
//!
//! # Shadows
//!
//! A Point Light's [`Shadows2D`] says what is in the way: nothing, for None; what a
//! [`ShadowCaster2D`] is on, for Hard; and the same with edges that fade, for Soft, as from a light
//! the size it is given. A caster is a sprite's outline — what shows of it — or its rectangle, or a
//! Tilemap's solid tiles' outline, the one Physics 2D meets, the tops of its one-way tiles lines.
//! The faces of a caster turned to a light are lit, and so is the caster; the shadow begins where
//! the light leaves it ([`shade`]). A light inside a sprite that casts — a lantern carried — is
//! not shadowed by it; one inside a Tilemap's solid tiles lights only them.
//!
//! What each light reaches is worked out on the CPU each frame after everything has moved: a
//! polygon round it no caster hides, [`shade::reached`], drawn as one mesh; for Soft a polygon from
//! each of [`SOFT_SAMPLES`] points round the light, each a share of it, so a shadow is darkest where
//! none of them reaches. A light whose polygons would be the ones it had — nothing it meets moved,
//! nor it — keeps them ([`KeptLights`]).
//!
//! # The light picture
//!
//! Every lit camera draws each light it sees into a picture of its own the size of its view, cleared
//! to the light everything starts in and added to by each light, after its sprites and before its
//! effects; the picture then multiplies what the camera drew ([`draw`]). In art pixels where the
//! camera is a [`PixelPerfectCamera`]: each of its art pixels — a square of the world its Pixels Per
//! Unit across, wherever the camera is — takes the light at its middle, so light and shadow step as
//! the art does, and the Scene panel steps by the first such camera of the game's. Smooth where it
//! is not.
//!
//! # Unlit
//!
//! What an [`Unlit2D`] is on — a sprite, a Tilemap, a 2D mesh, an emitter drawn flat — is drawn as
//! it is, by every camera: no light reaches it, nor the darkness where none does, as for a background
//! far behind the level or a sign that glows. It casts as it would, where it is a Shadow Caster 2D.
//! See [`draw`] for how a camera draws it among what is lit.
//!
//! # How lit a point is
//!
//! [`light_at`] adds up what lights a point, through the same shadows: what a game asks to hide a
//! character in darkness and see it in light.

use bevy_app::{App, PostUpdate};
use bevy_camera::visibility::RenderLayers;
use bevy_color::{Alpha, Color, LinearRgba};
use bevy_ecs::prelude::*;
use bevy_math::{Vec2, Vec3};
use bevy_platform::collections::HashMap;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_transform::components::GlobalTransform;

use crate::hint::{ColorUsage, Range, Tooltip, VariantDefault};
use shade::Edge;

pub(crate) mod draw;
pub(crate) mod shade;
#[cfg(test)]
mod tests;

/// How many points round a light with Soft shadows each give a share of it.
pub const SOFT_SAMPLES: usize = 12;

/// What a light's shadows are.
#[derive(Debug, Clone, Copy, PartialEq, Reflect, Default)]
#[reflect(Default, Clone)]
pub enum Shadows2D {
    /// It shines through everything.
    None,
    /// What a Shadow Caster 2D is on casts sharp shadows.
    #[default]
    Hard,
    /// What a Shadow Caster 2D is on casts shadows whose edges fade, as from a light `size` across.
    Soft {
        /// How far from its middle the light shines from, in units: the wider, the softer.
        #[reflect(@VariantDefault(0.25))]
        size: f32,
    },
}

/// A light in 2D, round its entity or in a cone about its entity's up; see the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct PointLight2D {
    /// Its color, sRGB.
    #[reflect(@ColorUsage(false, false))]
    #[reflect(@Tooltip("Its color."))]
    pub color: Color,
    /// How bright it is where it reaches whole: 1 shows what is drawn as drawn.
    #[reflect(@Tooltip("How bright it is where it reaches whole: 1 shows what is drawn as it was drawn, 2 twice as bright."))]
    pub intensity: f32,
    /// How far it reaches, in units.
    #[reflect(@Tooltip("How far it reaches, in units: nothing past it."))]
    pub radius: f32,
    /// How far it reaches whole, in units, before it falls off toward its radius.
    #[reflect(@Tooltip("How far it reaches whole, in units, before it falls off toward its radius."))]
    pub inner_radius: f32,
    /// How it falls off from its inner radius to its radius: 1 evenly, more sooner, less later.
    #[reflect(@Tooltip("How it falls off from its inner radius to its radius: 1 evenly, more falls off sooner, less later."))]
    pub falloff: f32,
    /// How wide it shines about its entity's up, in degrees: 360 all round.
    #[reflect(@Range(0.0, 360.0))]
    #[reflect(@Tooltip("How wide it shines about its entity's up, in degrees: 360 all round, less a spot."))]
    pub outer_angle: f32,
    /// How wide it shines whole inside its outer angle, in degrees, fading between the two.
    #[reflect(@Range(0.0, 360.0))]
    #[reflect(@Tooltip("How wide it shines whole inside its outer angle, in degrees, fading between the two."))]
    pub inner_angle: f32,
    /// What its shadows are.
    #[reflect(@Tooltip("None: it shines through everything. Hard: what a Shadow Caster 2D is on casts sharp shadows. Soft: their edges fade, the wider its Size the more."))]
    pub shadows: Shadows2D,
}

impl Default for PointLight2D {
    /// White, as bright as what is drawn, four units round, falling off evenly, its shadows hard.
    fn default() -> Self {
        Self {
            color: Color::WHITE,
            intensity: 1.0,
            radius: 4.0,
            inner_radius: 0.0,
            falloff: 1.0,
            outer_angle: 360.0,
            inner_angle: 360.0,
            shadows: Shadows2D::Hard,
        }
    }
}

/// The light everything a 2D camera draws starts in, wherever it is; see the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct GlobalLight2D {
    /// Its color, sRGB.
    #[reflect(@ColorUsage(false, false))]
    #[reflect(@Tooltip("Its color."))]
    pub color: Color,
    /// How bright it is: 1 shows what is drawn as drawn, less darkens it.
    #[reflect(@Tooltip("How bright everything is before any other light: 1 shows what is drawn as it was drawn, less darkens it."))]
    pub intensity: f32,
}

impl Default for GlobalLight2D {
    /// White, showing what is drawn as drawn.
    fn default() -> Self {
        Self { color: Color::WHITE, intensity: 1.0 }
    }
}

/// What of its entity casts a shadow.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Reflect, Default)]
#[reflect(Default, Clone)]
pub enum ShadowShape {
    /// The outline of what shows of its sprite; a Tilemap's solid tiles.
    #[default]
    Outline,
    /// Its sprite's rectangle; a Tilemap's solid tiles still.
    Rectangle,
}

/// Its entity's sprite or Tilemap casts shadows from Point Light 2Ds; see the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct ShadowCaster2D {
    /// What of it casts.
    #[reflect(@Tooltip("Outline: what shows of its sprite. Rectangle: its sprite's rectangle. A Tilemap casts its solid tiles either way."))]
    pub shape: ShadowShape,
}

/// What it is on is drawn as it is: no 2D light reaches it, nor the darkness where none does; see
/// the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct Unlit2D;

/// A 2D camera drawing pixel art: its 2D lights step from art pixel to art pixel; see the module's
/// notes and `crate::pixel_camera`.
pub use crate::pixel_camera::PixelPerfectCamera;

/// Whether the editor's Scene panel draws what it shows lit by the 2D lights: on until the editor
/// switches it off, so a dark level can be worked on as its art is drawn. A game's cameras are lit
/// whatever it says.
#[derive(Resource, Debug, Clone, Copy, PartialEq, Eq)]
pub struct SceneLights2D {
    /// Whether the Scene panel is lit.
    pub shown: bool,
}

impl Default for SceneLights2D {
    fn default() -> Self {
        Self { shown: true }
    }
}

/// Has the Scene panel's view lit by the 2D lights, or drawn as the art is; nothing written where it
/// is so already, so an editor may ask every frame.
pub fn set_scene_lights(world: &mut World, shown: bool) {
    if world.get_resource::<SceneLights2D>().is_none_or(|lights| lights.shown != shown) {
        world.insert_resource(SceneLights2D { shown });
    }
}

/// Whether the Scene panel's view is lit by the 2D lights.
pub fn scene_lights_shown(world: &World) -> bool {
    world.get_resource::<SceneLights2D>().is_none_or(|lights| lights.shown)
}

/// Registers the components; what draws them is [`install_rendering`]'s.
pub(crate) fn install(app: &mut App) {
    app.register_type::<PointLight2D>()
        .register_type::<GlobalLight2D>()
        .register_type::<ShadowCaster2D>()
        .register_type::<Unlit2D>();
}

/// Gives a drawn world what lights its 2D cameras: each frame's polygons, after everything has moved
/// and been shown or hidden, and their light pictures.
pub(crate) fn install_rendering(app: &mut App) {
    app.init_resource::<LitFrame>();
    app.init_resource::<KeptLights>();
    app.init_resource::<SceneLights2D>();
    app.add_systems(
        PostUpdate,
        light_frame
            .after(bevy_transform::TransformSystems::Propagate)
            .after(crate::parallax::ParallaxShift)
            .after(bevy_camera::visibility::VisibilitySystems::VisibilityPropagate),
    );
    app.add_plugins(draw::Lights2dPlugin);
}

/// How one polygon of a light is drawn, as the light shader reads it; see [`draw`].
#[repr(C)]
#[derive(Clone, Copy, Debug, PartialEq, bytemuck::Pod, bytemuck::Zeroable)]
pub(crate) struct Shine {
    /// Where the light is.
    pub center: [f32; 2],
    /// Its radius and its inner radius.
    pub reach: [f32; 2],
    /// Its color times its intensity and the polygon's share of it, linear; its fall-off.
    pub color: [f32; 4],
    /// Which way it points, the cosine of half its inner angle and of half its outer angle, the
    /// last below -1 for a light all round.
    pub cone: [f32; 4],
}

/// What the lights are this frame, as the renderer draws them: every polygon's triangles, each
/// polygon's [`Shine`], each light's polygons and the layers it is on, and each Global Light 2D.
#[derive(Resource, Default, Clone, Debug)]
pub(crate) struct LitFrame {
    /// The corners of every polygon's triangles, one after another.
    pub corners: Vec<[f32; 2]>,
    /// Each polygon's corners among them.
    pub polygons: Vec<std::ops::Range<u32>>,
    /// Each polygon's look, by its place among them.
    pub shines: Vec<Shine>,
    /// Each light's polygons among them, and the layers it is on.
    pub lights: Vec<(std::ops::Range<u32>, RenderLayers)>,
    /// Each Global Light 2D's light, linear, and the layers it is on.
    pub globals: Vec<(LinearRgba, RenderLayers)>,
}

/// A light as it shines this frame: what it is, where, which way its up is and the layers it is on.
#[derive(Clone, Debug)]
struct Shining {
    entity: Entity,
    light: PointLight2D,
    at: Vec2,
    up: Vec2,
    layers: RenderLayers,
}

impl Shining {
    /// How far its polygons reach from where they are worked out from: past its radius by its size
    /// where it is soft, so one from a point at its edge covers the whole of its circle.
    fn reach(&self) -> f32 {
        self.light.radius.max(0.0) + self.size()
    }

    /// How far from its middle it shines from.
    fn size(&self) -> f32 {
        match self.light.shadows {
            Shadows2D::Soft { size } => size.max(0.0),
            _ => 0.0,
        }
    }

    /// The points it shines from and each one's share: its middle whole, or points round it.
    fn origins(&self) -> Vec<(Vec2, f32)> {
        let size = self.size();
        if size <= 0.0 {
            return vec![(self.at, 1.0)];
        }

        let share = 1.0 / SOFT_SAMPLES as f32;
        (0..SOFT_SAMPLES)
            .map(|sample| {
                let angle = sample as f32 / SOFT_SAMPLES as f32 * std::f32::consts::TAU;
                (self.at + Vec2::from_angle(angle) * size, share)
            })
            .collect()
    }

    /// How much of it reaches `point`, before anything in the way: its fall-off from its inner
    /// radius to its radius, and across its cone; as the light shader works it out.
    fn falloff_at(&self, point: Vec2) -> f32 {
        let shine = self.shine(1.0);
        let to = point - self.at;
        let distance = to.length();
        let [radius, inner] = shine.reach;
        let along = ((distance - inner) / (radius - inner).max(1.0e-4)).clamp(0.0, 1.0);
        let mut light = (1.0 - along).powf(shine.color[3]);

        let [x, y, inner_cos, outer_cos] = shine.cone;
        if outer_cos > -1.5 {
            let facing = if distance > 1.0e-5 { (to / distance).dot(Vec2::new(x, y)) } else { 1.0 };
            light *= smoothstep(outer_cos, inner_cos, facing);
        }
        light
    }

    /// How one of its polygons is drawn, `share` of it.
    fn shine(&self, share: f32) -> Shine {
        let light = &self.light;
        let radius = light.radius.max(1.0e-4);
        let inner = light.inner_radius.clamp(0.0, radius * 0.999);
        let color = LinearRgba::from(light.color) * (light.intensity.max(0.0) * share);

        let outer = light.outer_angle.clamp(0.0, 360.0);
        let cone = if outer >= 360.0 {
            [self.up.x, self.up.y, 1.0, -2.0]
        } else {
            let inner = light.inner_angle.clamp(0.0, outer);
            let outer_cos = (outer / 2.0).to_radians().cos();
            let inner_cos = (inner / 2.0).to_radians().cos().max(outer_cos + 1.0e-4);
            [self.up.x, self.up.y, inner_cos, outer_cos]
        };

        Shine {
            center: self.at.to_array(),
            reach: [radius, inner],
            color: [color.red, color.green, color.blue, light.falloff.max(0.01)],
            cone,
        }
    }
}

/// Hermite between `low` and `high`, as WGSL's `smoothstep` is.
fn smoothstep(low: f32, high: f32, value: f32) -> f32 {
    let t = ((value - low) / (high - low)).clamp(0.0, 1.0);
    t * t * (3.0 - 2.0 * t)
}

/// The Point Light 2Ds shown, with something to light: some intensity and some reach.
fn shining(world: &mut World) -> Vec<Shining> {
    let mut lights =
        world.query::<(Entity, &PointLight2D, &GlobalTransform, Option<&RenderLayers>)>();
    let found: Vec<Shining> = lights
        .iter(world)
        .filter(|(_, light, ..)| light.intensity > 0.0 && light.radius > 0.0)
        .map(|(entity, light, placed, layers)| Shining {
            entity,
            light: *light,
            at: placed.translation().truncate(),
            up: placed.affine().transform_vector3(Vec3::Y).truncate().normalize_or(Vec2::Y),
            layers: layers.cloned().unwrap_or_default(),
        })
        .collect();
    found.into_iter().filter(|shining| crate::pick::shown(world, shining.entity)).collect()
}

/// The Global Light 2Ds shown: each one's light, linear, and the layers it is on.
fn globals(world: &mut World) -> Vec<(LinearRgba, RenderLayers)> {
    let mut lights = world.query::<(Entity, &GlobalLight2D, Option<&RenderLayers>)>();
    let found: Vec<_> = lights
        .iter(world)
        .map(|(entity, light, layers)| {
            let light = LinearRgba::from(light.color) * light.intensity.max(0.0);
            (entity, light, layers.cloned().unwrap_or_default())
        })
        .collect();
    found
        .into_iter()
        .filter(|(entity, ..)| crate::pick::shown(world, *entity))
        .map(|(_, light, layers)| (light, layers))
        .collect()
}

/// What one Shadow Caster 2D casts from, in the world: its edges, and the box round them.
#[derive(Clone, Debug)]
pub(crate) struct Caster {
    low: Vec2,
    high: Vec2,
    edges: Vec<Edge>,
    /// Whether it is a sprite, which does not shadow a light inside it.
    sprite: bool,
}

impl Caster {
    fn of(edges: Vec<Edge>, sprite: bool) -> Option<Self> {
        let first = edges.first()?.from;
        let (low, high) = edges.iter().fold((first, first), |(low, high), edge| {
            (low.min(edge.from).min(edge.to), high.max(edge.from).max(edge.to))
        });
        Some(Self { low, high, edges, sprite })
    }

    /// Whether any of it may be within `reach` of `point`.
    fn near(&self, point: Vec2, reach: f32) -> bool {
        point.clamp(self.low, self.high).distance_squared(point) <= reach * reach
    }

    /// Whether `point` is inside it: the edges round it go round it, those of a hole the other way.
    fn holds(&self, point: Vec2) -> bool {
        let mut winding = 0;
        for edge in self.edges.iter().filter(|edge| !edge.both_sides) {
            let (from, to) = (edge.from, edge.to);
            let side = (to - from).perp_dot(point - from);
            if from.y <= point.y && to.y > point.y && side > 0.0 {
                winding += 1;
            } else if from.y > point.y && to.y <= point.y && side < 0.0 {
                winding -= 1;
            }
        }
        winding != 0
    }
}

/// Every Shadow Caster 2D shown, in the world; see the module's notes.
pub(crate) fn casters(world: &mut World) -> Vec<Caster> {
    let mut found = world.query::<(Entity, &ShadowCaster2D, Has<crate::tilemap::Tilemap>)>();
    let found: Vec<(Entity, ShadowShape, bool)> = found
        .iter(world)
        .map(|(entity, caster, tilemap)| (entity, caster.shape, tilemap))
        .collect();

    let mut casters = Vec::new();
    for (entity, shape, tilemap) in found {
        if !crate::pick::shown(world, entity) {
            continue;
        }
        let edges =
            if tilemap { tile_edges(world, entity) } else { sprite_edges(world, entity, shape) };
        casters.extend(edges.and_then(|edges| Caster::of(edges, !tilemap)));
    }
    casters
}

/// The edges of a Tilemap's solid tiles, in the world, made of them on their left as the outline is
/// in the Tilemap's own space, and its one-way tiles' tops lines.
fn tile_edges(world: &mut World, entity: Entity) -> Option<Vec<Edge>> {
    let (_, outlines) = crate::tilemap::outlines(world, entity).ok()?;
    let affine = world.get::<GlobalTransform>(entity)?.affine();
    let place = |point: Vec2| affine.transform_point3(point.extend(0.0)).truncate();
    // A Tilemap mirrored turns its loops the other way round.
    let (x, y) = (affine.matrix3.x_axis, affine.matrix3.y_axis);
    let mirrored = x.x * y.y - x.y * y.x < 0.0;

    let mut edges = Vec::new();
    for outline in outlines {
        let points: Vec<Vec2> = outline.points.iter().copied().map(place).collect();
        if points.len() < 2 {
            continue;
        }
        if outline.closed {
            for at in 0..points.len() {
                let (from, to) = (points[at], points[(at + 1) % points.len()]);
                edges.push(if mirrored { Edge::side(to, from) } else { Edge::side(from, to) });
            }
        } else {
            edges.extend(points.windows(2).map(|pair| Edge::line(pair[0], pair[1])));
        }
    }
    Some(edges)
}

/// The edges of what shows of a sprite, or of its rectangle, in the world, what shows on their left.
fn sprite_edges(world: &World, entity: Entity, shape: ShadowShape) -> Option<Vec<Edge>> {
    // Which way round a triangle goes in the world, to give its edges what shows on their left.
    let side = |from: Vec3, to: Vec3, turns: f32| {
        let (from, to) = (from.truncate(), to.truncate());
        if turns >= 0.0 { Edge::side(from, to) } else { Edge::side(to, from) }
    };
    let turns = |[a, b, c]: [Vec3; 3]| (b - a).truncate().perp_dot((c - a).truncate());

    match shape {
        ShadowShape::Outline => {
            let triangles = crate::sprite::world_triangles(world, entity)?;
            let mut edges = Vec::new();
            for (corners, edge) in triangles {
                let turning = turns(corners);
                for at in (0..3).filter(|&at| edge[at]) {
                    edges.push(side(corners[at], corners[(at + 1) % 3], turning));
                }
            }
            Some(edges)
        }
        ShadowShape::Rectangle => {
            let (middle, half) = crate::sprite::local_bounds(world, entity)?;
            let affine = world.get::<GlobalTransform>(entity)?.affine();
            let corner = |x: f32, y: f32| {
                affine.transform_point3(middle + Vec3::new(x * half.x, y * half.y, 0.0))
            };
            let corners =
                [corner(-1.0, -1.0), corner(1.0, -1.0), corner(1.0, 1.0), corner(-1.0, 1.0)];
            let turning = turns([corners[0], corners[1], corners[2]]);
            Some((0..4).map(|at| side(corners[at], corners[(at + 1) % 4], turning)).collect())
        }
    }
}

/// The edges among `casters` that cast a shadow from `light`: those of casters within its reach, but
/// a sprite it is inside, turned away from it; see the module's notes and [`shade`].
fn edges_for(light: &Shining, casters: &[Caster]) -> Vec<Edge> {
    if matches!(light.light.shadows, Shadows2D::None) {
        return Vec::new();
    }

    let reach = light.reach();
    casters
        .iter()
        .filter(|caster| caster.near(light.at, reach) && !(caster.sprite && caster.holds(light.at)))
        .flat_map(|caster| caster.edges.iter())
        .filter(|edge| edge.casts_from(light.at) && edge.within(light.at, reach))
        .copied()
        .collect()
}

/// A light's polygons as they were last worked out, and what they were worked out from: kept while
/// it and what it meets stay as they are.
#[derive(Clone, Debug, PartialEq)]
struct Kept {
    at: Vec2,
    reach: f32,
    shadows: Shadows2D,
    edges: Vec<Edge>,
    polygons: Vec<(Vec2, f32, Vec<Vec2>)>,
}

/// Each light's polygons, by its entity, as last worked out; see the module's notes.
#[derive(Resource, Default, Debug)]
pub(crate) struct KeptLights(HashMap<Entity, Kept>);

/// Works out this frame's [`LitFrame`]: each light's polygons, kept where nothing it meets changed;
/// see the module's notes.
fn light_frame(world: &mut World) {
    let lights = shining(world);
    let globals = globals(world);
    let shadowed = lights.iter().any(|light| !matches!(light.light.shadows, Shadows2D::None));
    let casters = if shadowed { casters(world) } else { Vec::new() };

    let mut kept = std::mem::take(&mut world.resource_mut::<KeptLights>().0);
    let mut frame = LitFrame { globals, ..LitFrame::default() };
    let mut seen = HashMap::default();

    for light in &lights {
        let edges = edges_for(light, &casters);
        let reach = light.reach();
        let fresh = kept.remove(&light.entity).filter(|kept| {
            kept.at == light.at
                && kept.reach == reach
                && kept.shadows == light.light.shadows
                && kept.edges == edges
        });
        let kept = fresh.unwrap_or_else(|| Kept {
            polygons: light
                .origins()
                .into_iter()
                .map(|(origin, share)| (origin, share, shade::reached(origin, reach, &edges)))
                .collect(),
            at: light.at,
            reach,
            shadows: light.light.shadows,
            edges,
        });

        let first = frame.polygons.len() as u32;
        for (origin, share, polygon) in &kept.polygons {
            let start = frame.corners.len() as u32;
            shade::fan(*origin, polygon, &mut frame.corners);
            frame.polygons.push(start..frame.corners.len() as u32);
            frame.shines.push(light.shine(*share));
        }
        frame.lights.push((first..frame.polygons.len() as u32, light.layers.clone()));
        seen.insert(light.entity, kept);
    }

    world.resource_mut::<KeptLights>().0 = seen;
    *world.resource_mut::<LitFrame>() = frame;
}

/// How lit `point` is, linear: every Global Light 2D's light and what of every Point Light 2D
/// reaches it, through the same shadows as it is drawn with; see the module's notes. On every layer.
pub fn light_at(world: &mut World, point: Vec2) -> LinearRgba {
    let mut lit = globals(world)
        .into_iter()
        .fold(LinearRgba::NONE, |lit, (light, _)| lit + light)
        .with_alpha(1.0);

    let lights: Vec<Shining> = shining(world)
        .into_iter()
        .filter(|light| light.at.distance(point) < light.light.radius)
        .collect();
    let shadowed = lights.iter().any(|light| !matches!(light.light.shadows, Shadows2D::None));
    let casters = if shadowed { casters(world) } else { Vec::new() };

    for light in &lights {
        let falloff = light.falloff_at(point);
        if falloff <= 0.0 {
            continue;
        }

        let edges = edges_for(light, &casters);
        let reached: f32 = light
            .origins()
            .into_iter()
            .filter(|(origin, _)| !shade::hidden(*origin, point, &edges))
            .map(|(_, share)| share)
            .sum();
        let shine =
            LinearRgba::from(light.light.color) * (light.light.intensity * falloff * reached);
        lit = (lit + shine).with_alpha(1.0);
    }
    lit
}
