//! Fields that move particles: a Particle Force Field on an entity pushes, pulls, spins and slows
//! the particles inside it for every emitter whose External Forces module includes its layer.
//!
//! # Its shape
//!
//! A sphere around its entity, a hemisphere (the upper half of one), a cylinder along its Y, or a
//! box, in its entity's space, moved, rotated and scaled with it. It acts between its Start Range
//! and End Range from its center (a sphere's or hemisphere's radius; a cylinder's distance from
//! its axis, within its Length; a box's half size, the largest of the three axes), and on nothing
//! nearer or further.
//!
//! # What it does
//!
//! Each effect is a [`ParticleNumber`] read over each particle's life, times the emitter's
//! Multiplier:
//! - **Direction**: a push along its X, Y and Z, in units per second per second, rotated with it.
//! - **Gravity**: a pull toward its center (its axis, in a cylinder) or, if negative, a push
//!   away; its Focus, from 0 to 1, pulls toward the surface that far out instead, so particles
//!   settle on a shell.
//! - **Rotation**: a swirl around its Y: each particle's tangential speed is brought toward
//!   Speed, in units per second, as fast as Attraction says, from 0 (not at all) to 1 (at once);
//!   Randomness tilts each particle's axis its own way, by up to that fraction of 90 degrees.
//! - **Drag**: speed lost, Strength of it per second, scaled by the particle's size and speed
//!   where it says so.
//! - **Vector Field**: a 3D texture of ways, stretched over the box round its reach - a sphere's
//!   or a box's, a hemisphere's upper half of one, a cylinder's as long as its Length - its first
//!   row at the bottom, as a Fog Volume's density texture lies. Its red, green and blue, from 0 to
//!   255, are a way from -1 to 1 along the field's X, Y and Z, as a normal map keeps one; a texture
//!   of one channel, a way along X alone. Speed pushes each particle along the way where it is,
//!   and Attraction brings its velocity toward that way times Speed, as fast as the swirl's.
//!
//! Applied in world space, whatever the emitter's space. A particle drawn flat is moved in its XY
//! plane: no push along Z, and its swirl around Z, the way a 2D camera looks.
//!
//! # What it costs
//!
//! Nothing per frame by itself. Only an emitter with External Forces looks for fields: once a
//! frame they are gathered with their transforms, and each particle tests each field's range.

use std::sync::Arc;

use bevy_asset::{AssetEvent, AssetId, Assets, Handle};
use bevy_ecs::component::ComponentId;
use bevy_ecs::message::{MessageCursor, Messages};
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_math::{Affine3A, Quat, Vec3};
use bevy_platform::collections::HashMap;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_render::render_resource::TextureFormat;
use bevy_transform::components::GlobalTransform;

use super::ParticleNumber;
use crate::asset::AssetRegistry;
use crate::engine::EngineOwned;
use crate::error::{AbyssError, AbyssResult};
use crate::hint::Tooltip;
use crate::layer::EntityLayer;

/// Where a Particle Force Field keeps its Vector Field among its choices: the field that holds it.
pub const VECTOR_FIELD_CHOICE: &str = "vector_field";

/// How fast Attraction 1 brings a particle's way round to the swirl's Speed: all but a tenth of a
/// second's worth at once.
const ATTRACTION_RATE: f32 = 10.0;

/// Which shape a Particle Force Field acts within; see the module's notes.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum ForceFieldShape {
    /// A ball about its middle.
    #[default]
    Sphere,
    /// The upper half of one, above its XZ plane.
    Hemisphere,
    /// A cylinder standing along its Y, as long as its Length.
    Cylinder,
    /// A box, its End Range its half size along each axis.
    Box,
}

/// A field that moves the particles inside it of emitters with External Forces; see the module's
/// notes.
#[derive(Component, Reflect, Clone, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct ParticleForceField {
    /// The shape it acts within.
    #[reflect(@Tooltip("The shape it acts within: a sphere, its upper half, a cylinder along its Y, or a box."))]
    pub shape: ForceFieldShape,
    /// How far from its middle it begins to act, in its entity's units.
    #[reflect(@Tooltip("How far from its middle it begins to act: nothing nearer is moved."))]
    pub start_range: f32,
    /// How far from its middle it reaches, in its entity's units: a box's half size.
    #[reflect(@Tooltip("How far from its middle it reaches: a box's half size along each axis."))]
    pub end_range: f32,
    /// How long a cylinder is along its Y, in its entity's units.
    #[reflect(@Tooltip("How long the cylinder is along its Y."))]
    pub length: f32,
    /// A push along its X, in units a second each second.
    #[reflect(@Tooltip("A push along its X, in units a second each second."))]
    pub direction_x: ParticleNumber,
    /// A push along its Y, in units a second each second.
    #[reflect(@Tooltip("A push along its Y, in units a second each second."))]
    pub direction_y: ParticleNumber,
    /// A push along its Z, in units a second each second.
    #[reflect(@Tooltip("A push along its Z, in units a second each second. None for particles drawn flat."))]
    pub direction_z: ParticleNumber,
    /// A pull toward its middle, or toward its Focus, in units a second each second; negative, a
    /// push away.
    #[reflect(@Tooltip("A pull toward its middle, or toward its Focus, in units a second each second. Negative pushes away."))]
    pub gravity: ParticleNumber,
    /// Where Gravity pulls toward: 0 its middle, 1 the surface its End Range makes.
    #[reflect(@Tooltip("Where Gravity pulls toward: 0 its middle, 1 its outer surface, so particles settle on a shell."))]
    pub gravity_focus: f32,
    /// How fast particles go round its Y, in units a second.
    #[reflect(@Tooltip("How fast particles go round its Y, in units a second. Negative goes the other way."))]
    pub rotation_speed: ParticleNumber,
    /// How strongly particles are brought to that speed: 0 not at all, 1 at once.
    #[reflect(@Tooltip("How strongly particles are brought round at its Speed: 0 not at all, 1 at once."))]
    pub rotation_attraction: ParticleNumber,
    /// How far each particle's axis is tilted its own way: 0 none, 1 a quarter turn.
    #[reflect(@Tooltip("How far each particle's axis is tilted its own way: 0 none, 1 a quarter turn."))]
    pub rotation_randomness: f32,
    /// How much of their speed particles lose each second.
    #[reflect(@Tooltip("How much of their speed particles lose each second."))]
    pub drag: ParticleNumber,
    /// Whether bigger particles are slowed more, by their size.
    #[reflect(@Tooltip("Slows bigger particles more, by their size."))]
    pub drag_by_size: bool,
    /// Whether faster particles are slowed more, by their speed.
    #[reflect(@Tooltip("Slows faster particles more, by their speed."))]
    pub drag_by_speed: bool,
    /// The 3D texture of the ways it pushes along, stretched over the box round its reach; none
    /// for none. Kept by the world as one of its choices, as a Fog Volume's density texture is.
    pub vector_field: Option<Handle<Image>>,
    /// How hard its Vector Field pushes particles along its ways, in units a second each second.
    #[reflect(@Tooltip("How hard its Vector Field pushes particles along its ways, in units a second each second."))]
    pub vector_field_speed: ParticleNumber,
    /// How strongly particles are brought to go its Vector Field's way at its Speed: 0 not at all,
    /// 1 at once.
    #[reflect(@Tooltip("How strongly particles are brought to go its Vector Field's way at its Speed: 0 not at all, 1 at once."))]
    pub vector_field_attraction: ParticleNumber,
}

impl Default for ParticleForceField {
    fn default() -> Self {
        Self {
            shape: ForceFieldShape::Sphere,
            start_range: 0.0,
            end_range: 1.0,
            length: 1.0,
            direction_x: ParticleNumber::Constant(0.0),
            direction_y: ParticleNumber::Constant(0.0),
            direction_z: ParticleNumber::Constant(0.0),
            gravity: ParticleNumber::Constant(0.0),
            gravity_focus: 0.0,
            rotation_speed: ParticleNumber::Constant(0.0),
            rotation_attraction: ParticleNumber::Constant(0.5),
            rotation_randomness: 0.0,
            drag: ParticleNumber::Constant(0.0),
            drag_by_size: true,
            drag_by_speed: true,
            vector_field: None,
            vector_field_speed: ParticleNumber::Constant(1.0),
            vector_field_attraction: ParticleNumber::Constant(0.5),
        }
    }
}

/// An emitter's External Forces: how much the fields its Influenced By counts move its particles.
#[derive(Debug, Clone, Copy, PartialEq, Reflect)]
#[reflect(Default, Clone)]
pub struct ParticleExternalForces {
    /// What each field's push, pull, swirl and drag are multiplied by.
    pub multiplier: f32,
}

impl Default for ParticleExternalForces {
    fn default() -> Self {
        Self { multiplier: 1.0 }
    }
}

/// A Particle Force Field as particles feel it this frame: where it is, its layer's bit, and its
/// Vector Field's ways where it has one.
#[derive(Debug, Clone)]
pub(crate) struct FieldAt {
    field: ParticleForceField,
    field_from_world: Affine3A,
    world_from_field: Affine3A,
    turn: Quat,
    middle: Vec3,
    layer: u32,
    vectors: Option<Arc<VectorGrid>>,
}

/// Every Particle Force Field in the world as particles feel it this frame, each Vector Field's ways
/// read from `images` through `grids`.
pub(crate) fn fields_of(
    fields: &Query<
        (&ParticleForceField, &GlobalTransform, Option<&EntityLayer>),
        Without<EngineOwned>,
    >,
    images: Option<&Assets<Image>>,
    grids: &mut VectorGrids,
) -> Vec<FieldAt> {
    fields
        .iter()
        .map(|(field, transform, layer)| {
            let world_from_field = transform.affine();
            let (_, turn, middle) = transform.to_scale_rotation_translation();
            let vectors = field
                .vector_field
                .as_ref()
                .zip(images)
                .and_then(|(texture, images)| grids.of(texture.id(), images));
            FieldAt {
                field: field.clone(),
                field_from_world: world_from_field.inverse(),
                world_from_field,
                turn,
                middle,
                layer: 1 << layer.map_or(0, |layer| layer.layer.min(31)),
                vectors,
            }
        })
        .collect()
}

/// A Vector Field's ways, read from its 3D texture: a way a texel, row by row of each slice, slice
/// by slice.
#[derive(Debug, PartialEq)]
pub(crate) struct VectorGrid {
    size: [usize; 3],
    ways: Vec<Vec3>,
}

impl VectorGrid {
    /// The ways `image`'s texels hold, as the module's notes say; none for an image that is no 3D
    /// texture of one byte or four a texel, or keeps none of its texels on this side of the GPU.
    pub(crate) fn of(image: &Image) -> Option<Self> {
        if !crate::texture::is_volume(image) {
            return None;
        }
        let texel = match image.texture_descriptor.format {
            TextureFormat::R8Unorm => 1,
            TextureFormat::Rgba8Unorm | TextureFormat::Rgba8UnormSrgb => 4,
            _ => return None,
        };
        let extent = image.texture_descriptor.size;
        let size =
            [extent.width, extent.height, extent.depth_or_array_layers].map(|side| side as usize);
        let count = size.iter().product::<usize>();
        let data = image.data.as_ref()?;
        if count == 0 || data.len() < count * texel {
            return None;
        }

        // A byte's 0 to 255 a way's -1 to 1, as a normal map keeps one; the bytes as they are kept,
        // whether its colors are read as sRGB or not.
        let way = |byte: u8| f32::from(byte) / 127.5 - 1.0;
        let ways = data[..count * texel]
            .chunks_exact(texel)
            .map(|texel| match texel {
                [red] => Vec3::new(way(*red), 0.0, 0.0),
                [red, green, blue, _] => Vec3::new(way(*red), way(*green), way(*blue)),
                _ => Vec3::ZERO,
            })
            .collect();
        Some(Self { size, ways })
    }

    /// The way at `at`, each side from 0 to 1 across the texture, blended from the eight texels
    /// round it as a linear sampler reads them, the edge's held past it.
    pub(crate) fn at(&self, at: Vec3) -> Vec3 {
        let [wide, tall, deep] = self.size;
        let between = |side: f32, count: usize| {
            let place = (side * count as f32 - 0.5).clamp(0.0, (count - 1) as f32);
            let low = place.floor();
            (low as usize, (low as usize + 1).min(count - 1), place - low)
        };
        let (x0, x1, fx) = between(at.x, wide);
        let (y0, y1, fy) = between(at.y, tall);
        let (z0, z1, fz) = between(at.z, deep);
        let way = |x: usize, y: usize, z: usize| self.ways[(z * tall + y) * wide + x];
        let row = |y: usize, z: usize| way(x0, y, z).lerp(way(x1, y, z), fx);
        let slice = |z: usize| row(y0, z).lerp(row(y1, z), fy);
        slice(z0).lerp(slice(z1), fz)
    }
}

/// The ways of each Vector Field's 3D texture, read from it once, and again only when it changes.
#[derive(Default)]
pub(crate) struct VectorGrids {
    read: HashMap<AssetId<Image>, Option<Arc<VectorGrid>>>,
    changes: MessageCursor<AssetEvent<Image>>,
}

impl VectorGrids {
    /// The ways the 3D texture `texture` holds, read where they have not been since it last changed;
    /// none where it holds none.
    pub(crate) fn of(
        &mut self,
        texture: AssetId<Image>,
        images: &Assets<Image>,
    ) -> Option<Arc<VectorGrid>> {
        self.read
            .entry(texture)
            .or_insert_with(|| images.get(texture).and_then(VectorGrid::of).map(Arc::new))
            .clone()
    }

    /// Forgets the ways of each texture `events` says was made, changed or let go of since last
    /// asked, so they are read again from it as it is now.
    pub(crate) fn forget_changed(&mut self, events: &Messages<AssetEvent<Image>>) {
        for event in self.changes.read(events) {
            let (AssetEvent::Added { id }
            | AssetEvent::Modified { id }
            | AssetEvent::Removed { id }
            | AssetEvent::Unused { id }
            | AssetEvent::LoadedWithDependencies { id }) = event;
            self.read.remove(id);
        }
    }
}

impl FieldAt {
    /// Where `place`, in the world, is in the field's space, and the way toward where its Gravity
    /// pulls, in the world, a unit long - none where that is where it is; none at all where it is
    /// out of the field's reach.
    fn within(&self, place: Vec3) -> Option<(Vec3, Vec3)> {
        let field = &self.field;
        let local = self.field_from_world.transform_point3(place);
        // How far from its middle, and the place on the same way out as far as its Focus says.
        let (far, focused) = match field.shape {
            ForceFieldShape::Sphere | ForceFieldShape::Hemisphere => {
                if field.shape == ForceFieldShape::Hemisphere && local.y < 0.0 {
                    return None;
                }
                (local.length(), local)
            }
            ForceFieldShape::Cylinder => {
                if local.y.abs() > field.length / 2.0 {
                    return None;
                }
                let across = Vec3::new(local.x, 0.0, local.z);
                (across.length(), across)
            }
            ForceFieldShape::Box => (local.abs().max_element(), local),
        };
        if far < field.start_range || far > field.end_range {
            return None;
        }
        let toward = if far > 1e-6 {
            let target =
                (local - focused) + (focused * (field.gravity_focus * field.end_range / far));
            self.world_from_field.transform_vector3(target - local).normalize_or_zero()
        } else {
            Vec3::ZERO
        };
        Some((local, toward))
    }

    /// Where `local`, in the field's space, is across the box round its reach that its Vector
    /// Field is stretched over: each side from 0 to 1, its Y from the box's bottom.
    fn across(&self, local: Vec3) -> Vec3 {
        let field = &self.field;
        let reach = field.end_range.max(1e-6);
        let side = |along: f32| (along + reach) / (2.0 * reach);
        let up = match field.shape {
            ForceFieldShape::Hemisphere => local.y / reach,
            ForceFieldShape::Cylinder => {
                let length = field.length.max(1e-6);
                (local.y + (length / 2.0)) / length
            }
            ForceFieldShape::Sphere | ForceFieldShape::Box => side(local.y),
        };
        Vec3::new(side(local.x), up, side(local.z))
    }
}

/// Whether `component` is the Particle Force Field.
pub(crate) fn is_force_field(world: &World, component: ComponentId) -> bool {
    crate::component::is_component::<ParticleForceField>(world, component)
}

/// Whether two entities' Particle Force Fields have the same Vector Field, or neither has a field:
/// what tells a scene whether a load gives it its texture as it is (`crate::implied`).
pub(crate) fn same_vector_field(world: &World, entity: Entity, other: Entity) -> bool {
    let held = |entity| world.get::<ParticleForceField>(entity).map(|field| &field.vector_field);
    held(entity) == held(other)
}

/// A Particle Force Field's Vector Field as its choice is written, `{"image": ..., "guid": ...}`,
/// or `null` for none; none for an entity with no field.
pub(crate) fn vector_field_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let field = world.get_entity(entity).ok()?.get::<ParticleForceField>()?;
    let texture = field.vector_field.clone().unwrap_or_default();
    crate::sprite::image_written(registry, &texture, &Handle::default())
        .map(|written| written.to_string())
}

/// Gives a Particle Force Field the Vector Field `json` names, as [`vector_field_choice`] writes
/// one, read as the 3D texture it is imported as.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no file that way, or one of the engine's shapes,
/// which are flat; and what loading the file refuses.
pub(crate) fn choose_vector_field(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| {
        AbyssError::InvalidChoice(format!("a Particle Force Field's Vector Field {why}: {json}"))
    };
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let texture = match &value {
        serde_json::Value::Null => None,
        serde_json::Value::Object(named) if !named.contains_key("shape") => {
            let known = named
                .get("guid")
                .and_then(serde_json::Value::as_str)
                .and_then(crate::asset::index::FileId::parse)
                .and_then(|id| registry.asset_index().path_of(id).map(str::to_owned));
            let path = known
                .or_else(|| {
                    named.get("image").and_then(serde_json::Value::as_str).map(str::to_owned)
                })
                .ok_or_else(|| invalid("names no file"))?;
            let id = registry.load_volume(world, &path)?;
            Some(registry.image(id)?)
        }
        _ => return Err(invalid("is neither none nor a file: it is a 3D texture's")),
    };

    let mut entity = world.get_entity_mut(entity).map_err(|_| invalid("is on no entity"))?;
    let mut field = entity
        .get_mut::<ParticleForceField>()
        .ok_or_else(|| invalid("is on no Particle Force Field"))?;
    if field.vector_field != texture {
        field.vector_field = texture;
    }
    Ok(())
}

/// The velocity, in the world, of a particle at `place` in the world going `velocity`, after
/// `seconds` of what those of `fields` on the layers `layers` says do to it - `life` of the way
/// through its life, its `roll` and its `size` its own, each force times `multiplier`. One drawn
/// `flat` is moved in its XY plane. See the module's notes.
#[allow(clippy::too_many_arguments)]
pub(crate) fn pushed(
    fields: &[FieldAt],
    layers: u32,
    multiplier: f32,
    place: Vec3,
    velocity: Vec3,
    size: f32,
    life: f32,
    roll: f32,
    flat: bool,
    seconds: f32,
) -> Vec3 {
    let mut velocity = velocity;
    let flatten = |way: Vec3| if flat { Vec3::new(way.x, way.y, 0.0) } else { way };
    for at in fields.iter().filter(|at| at.layer & layers != 0) {
        let Some((local, toward)) = at.within(place) else {
            continue;
        };
        let field = &at.field;

        // Its push one way and its pull, speeding it up.
        let push = Vec3::new(
            field.direction_x.at(life, roll),
            field.direction_y.at(life, roll),
            field.direction_z.at(life, roll),
        );
        let speeding = (at.turn * push) + (toward * field.gravity.at(life, roll));
        velocity += flatten(speeding * multiplier) * seconds;

        // Its swirl: the way round its axis brought toward its speed, as fast as it attracts; none
        // at no speed, which would only hold a particle's way round still.
        let attraction = field.rotation_attraction.at(life, roll).clamp(0.0, 1.0);
        let speed = field.rotation_speed.at(life, roll) * multiplier;
        if attraction > 0.0 && speed != 0.0 {
            let axis = if flat {
                Vec3::Z
            } else {
                tilted(at.turn * Vec3::Y, field.rotation_randomness, roll)
            };
            let out = place - at.middle;
            let across = out - (axis * out.dot(axis));
            if let Some(round) = axis.cross(across).try_normalize() {
                let share = (attraction * ATTRACTION_RATE * seconds).min(1.0);
                velocity += round * ((speed - velocity.dot(round)) * share);
            }
        }

        // Its vector field: a push along its way where the particle is, and its velocity brought
        // toward that way at its Speed, as fast as it attracts.
        if let Some(vectors) = &at.vectors {
            let way = at.turn * vectors.at(at.across(local));
            let speed = field.vector_field_speed.at(life, roll) * multiplier;
            velocity += flatten(way * speed) * seconds;
            let attraction = field.vector_field_attraction.at(life, roll).clamp(0.0, 1.0);
            if attraction > 0.0 {
                let share = (attraction * ATTRACTION_RATE * seconds).min(1.0);
                velocity += flatten((way * speed) - velocity) * share;
            }
        }

        // Its drag, slowing it.
        let mut slowing = field.drag.at(life, roll).max(0.0) * multiplier;
        if field.drag_by_size {
            slowing *= size.abs();
        }
        if field.drag_by_speed {
            slowing *= velocity.length();
        }
        velocity *= (1.0 - (slowing * seconds)).max(0.0);
    }
    velocity
}

/// `axis` tilted up to `randomness` of a quarter turn, the way `roll` says.
fn tilted(axis: Vec3, randomness: f32, roll: f32) -> Vec3 {
    if randomness <= 0.0 {
        return axis;
    }
    let (across, other) = axis.any_orthonormal_pair();
    let way = core::f32::consts::TAU * roll;
    let side = (across * way.cos()) + (other * way.sin());
    let tilt = randomness.clamp(0.0, 1.0) * core::f32::consts::FRAC_PI_2;
    ((axis * tilt.cos()) + (side * tilt.sin())).normalize_or(axis)
}

#[cfg(test)]
mod tests;
