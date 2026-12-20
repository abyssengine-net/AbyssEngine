//! Line: a ribbon through a list of points, such as a laser, an aim arc, a rope, a connector
//! between two things, or a route on a map.
//!
//! # What it holds
//!
//! [`Line`] is what a person sets and a scene saves: its points, in its entity's own space (moved,
//! rotated and scaled with it, like a mesh's) or, with World Space, in world space, where they
//! stay however the entity moves; whether it closes from its last point back to its first (Loop);
//! its width and color from first point to last; how its corners and ends are rounded; and how it
//! is drawn.
//!
//! # Along a spline
//!
//! With Along Spline it is drawn along the curve of the [`Spline`] on its entity in place of its
//! own points, which it keeps: Smoothness points to each span between two knots, the curve read
//! where it is ([`crate::spline::shape_of`]), closed as the Spline is and moved with its entity,
//! whatever Loop and World Space say. With no Spline there it draws nothing. It is drawn again as
//! the Spline changes, as it is as it changes itself.
//!
//! # Drawn like a Trail
//!
//! Its ribbon is one mesh, built by what draws a Trail and a Particle Emitter's trails
//! ([`crate::particles::trails::ribbon_mesh`], [`crate::particles::draw`]): in 3D facing the
//! camera, or lying in its entity's XZ plane facing its +Y; flat among sprites by its sorting
//! layer and order. Unlike theirs it is rebuilt only when the Line or its entity changes, so a
//! still one costs nothing per frame. Its texture is solid white until one is set; a material
//! file can draw it in 3D instead. Both are kept among its choices like a Trail's
//! ([`TEXTURE_CHOICE`], [`MATERIAL_CHOICE`]).
//!
//! # From game code
//!
//! C# (`world.Lines`) and Rust ([`GameLines`]) set its points all at once (a laser between two
//! things, each frame) or one by index, and read them.

use bevy_app::App;
use bevy_asset::Handle;
use bevy_color::Color;
use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;
use bevy_ecs::system::SystemParam;
use bevy_image::Image;
use bevy_math::{Affine3A, Vec3, Vec4};
use bevy_mesh::Mesh;
use bevy_reflect::Reflect;
use bevy_reflect::prelude::ReflectDefault;

use crate::asset::AssetRegistry;
use crate::hint::{SortingLayerRef, Tooltip};
use crate::particles::trails::{
    RibbonAlignment, RibbonFacing, RibbonPoint, RibbonShape, RibbonTexture, TrailTextureMode,
};
use crate::particles::{EmitterMaterial, ParticleBlending, ParticleColor, ParticleNumber};
use crate::spline::Spline;
use crate::{AbyssError, AbyssResult};

#[cfg(test)]
mod tests;

/// Where a Line keeps its texture among its choices.
pub const TEXTURE_CHOICE: &str = "texture";

/// Where a Line keeps its material among its choices.
pub const MATERIAL_CHOICE: &str = "material";

/// A ribbon through a list of points. See the module's notes.
#[derive(Component, Reflect, Clone, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct Line {
    /// Its points, in its entity's own space, or the world's with World Space.
    #[reflect(@Tooltip("Its points, in its entity's own space, or the world's with World Space."))]
    pub points: Vec<Vec3>,
    /// Whether it goes on from its last point back to its first.
    #[reflect(@Tooltip("Goes on from its last point back to its first: a ring, a fence round a field."))]
    pub looping: bool,
    /// Whether its points are where they are in the world, rather than in its entity's space.
    #[reflect(@Tooltip("Its points stay where they are in the world however its entity moves, as for points code sets each frame. Off, they move, turn and scale with it."))]
    pub world_space: bool,
    /// Whether it is drawn along the curve of the Spline on its entity, in place of its points.
    #[reflect(@Tooltip("Drawn along the curve of the Spline on its entity in place of its points, closed as the Spline is and moved with its entity. With no Spline there, nothing is drawn."))]
    pub along_spline: bool,
    /// Along Spline: how many points each span between two knots is drawn with.
    #[reflect(@Tooltip("How many points each span between two knots is drawn with: 1 draws it straight from knot to knot, 64 at most."))]
    pub smoothness: u32,
    /// How wide it is, in units, times Width over Line.
    #[reflect(@Tooltip("How wide it is, in units, times Width over Line."))]
    pub width: f32,
    /// How wide it is along it, from its first point to its last, times Width.
    #[reflect(@Tooltip("How wide it is along it, from its first point to its last, times Width."))]
    pub width_over_line: ParticleNumber,
    /// Its color along it, from its first point to its last.
    #[reflect(@Tooltip("Its color along it, from its first point to its last."))]
    pub color_over_line: ParticleColor,
    /// How many points round each corner it turns: none cuts it.
    #[reflect(@Tooltip("How many points round each corner it turns: 0 cuts it. A thin line looks round with a few, a thick one wants more."))]
    pub corner_vertices: u32,
    /// How many points round each of its ends: none leaves it flat.
    #[reflect(@Tooltip("How many points round each of its ends: 0 leaves it flat."))]
    pub end_cap_vertices: u32,
    /// Which way it faces in 3D.
    #[reflect(@Tooltip("View: facing the camera. Local: lying in its entity's XZ plane, facing its +Y."))]
    pub alignment: RibbonAlignment,
    /// How its texture lies along it.
    #[reflect(@Tooltip("Stretch: once from its first point to its last. Tile: again and again, once every Tile Length units."))]
    pub texture_mode: TrailTextureMode,
    /// Tile: how far along it the texture goes once, in units.
    #[reflect(@Tooltip("Tile: how far along it the texture goes once, in units."))]
    pub tile_length: f32,
    /// How it is drawn over what is behind it.
    #[reflect(@Tooltip("Alpha: over what is behind it. Additive: added to it, so it glows. Opaque: solid, the nearest drawn wherever it crosses anything, itself too, its texture's see-through parts cut away."))]
    pub blending: ParticleBlending,
    /// Whether it is drawn flat, among sprites by a 2D camera, rather than in 3D.
    #[reflect(@Tooltip("Drawn among sprites by a 2D camera, rather than in 3D."))]
    pub flat: bool,
    /// The picture it is drawn with: solid white until it is given one. Kept by the world as one of
    /// its choices, as a Trail's texture is.
    pub texture: Handle<Image>,
    /// A material file it is drawn with in 3D, in place of its texture and blending. Kept by the
    /// world as one of its choices, as a Trail's material is.
    pub material: EmitterMaterial,
    /// Flat: its sorting layer, by the identity the project's list gives it, as a sprite's is.
    #[reflect(@SortingLayerRef)]
    #[reflect(@Tooltip("Flat: the sorting layer it is drawn in among sprites."))]
    pub sorting_layer: u32,
    /// Flat: its order in that layer, a higher one drawn over a lower one.
    #[reflect(@Tooltip("Flat: its order in its layer; a higher one is drawn over a lower one."))]
    pub order_in_layer: i32,
}

impl Default for Line {
    /// Two points, from its entity a unit along X, a fifth of a unit wide, solid white; along a
    /// spline, sixteen points to a span.
    fn default() -> Self {
        Self {
            points: vec![Vec3::ZERO, Vec3::X],
            looping: false,
            world_space: false,
            along_spline: false,
            smoothness: 16,
            width: 0.2,
            width_over_line: ParticleNumber::Constant(1.0),
            color_over_line: ParticleColor::Constant(Color::WHITE),
            corner_vertices: 0,
            end_cap_vertices: 0,
            alignment: RibbonAlignment::View,
            texture_mode: TrailTextureMode::Stretch,
            tile_length: 1.0,
            blending: ParticleBlending::Alpha,
            flat: false,
            texture: Handle::default(),
            material: EmitterMaterial::None,
            sorting_layer: crate::sprite::DEFAULT_LAYER,
            order_in_layer: 0,
        }
    }
}

/// The most points each span of a spline is drawn with by a Line along it, whatever is asked: as
/// many as a corner is rounded with at most.
pub const MOST_SMOOTHNESS: u32 = 64;

/// The points `line` goes through, in the world, its entity where `world_from_local` says: its own;
/// or with Along Spline the curve of `spline`, its entity's, Smoothness points to each span, a closed
/// one's first not again at its end. None along no spline.
pub fn path_of(line: &Line, spline: Option<&Spline>, world_from_local: &Affine3A) -> Vec<Vec3> {
    if !line.along_spline {
        return line
            .points
            .iter()
            .map(
                |&point| {
                    if line.world_space { point } else { world_from_local.transform_point3(point) }
                },
            )
            .collect();
    }

    let Some(spline) = spline else {
        return Vec::new();
    };
    let steps = line.smoothness.clamp(1, MOST_SMOOTHNESS) as usize;
    let mut points = crate::spline::shape_of(&spline.knots, spline.closed, steps);
    if closes(line, Some(spline)) {
        points.pop();
    }
    points.into_iter().map(|point| world_from_local.transform_point3(point)).collect()
}

/// Whether the ribbon `line` draws goes on from its last point back to its first: with Loop, or
/// along a closed `spline` of two knots or more.
pub fn closes(line: &Line, spline: Option<&Spline>) -> bool {
    if line.along_spline {
        spline.is_some_and(|spline| spline.closed && spline.knots.len() > 1)
    } else {
        line.looping
    }
}

/// The ribbon `line` draws through its points, or along `spline` as [`path_of`] says, in the world,
/// its entity where `world_from_local` says: each point as wide and of the color Width over Line and
/// Color over Line say for how far along it is, from its first point to its last; its numbers between
/// two picked by `lot`, its own.
pub fn ribbon_of(
    line: &Line,
    spline: Option<&Spline>,
    world_from_local: &Affine3A,
    lot: f32,
) -> Vec<RibbonPoint> {
    let points = path_of(line, spline, world_from_local);
    if points.len() < 2 {
        return Vec::new();
    }
    let ts = crate::particles::trails::along(&points);
    points
        .iter()
        .zip(ts)
        .map(|(&position, t)| {
            let color = line.color_over_line.at(t, lot);
            RibbonPoint {
                position,
                width: line.width * line.width_over_line.at(t, lot).max(0.0),
                color: Vec4::new(color.red, color.green, color.blue, color.alpha),
            }
        })
        .collect()
}

/// The mesh of the ribbon `line`, on `entity`, draws through its points, or along `spline` as
/// [`path_of`] says, its entity where `world_from_local` says, from where the mesh stands at `at`:
/// flat, facing the camera or lying in its entity's plane, its corners and ends as it says, closed as
/// [`closes`] says. None with fewer than two points.
pub fn mesh_of(
    line: &Line,
    spline: Option<&Spline>,
    entity: Entity,
    world_from_local: &Affine3A,
    at: Vec3,
) -> Option<Mesh> {
    let lot = crate::particles::trails::lot_of(entity.to_bits());
    let ribbon = ribbon_of(line, spline, world_from_local, lot);
    if ribbon.is_empty() {
        return None;
    }
    let facing = match (line.flat, line.alignment) {
        (true, _) => RibbonFacing::Flat,
        (false, RibbonAlignment::View) => RibbonFacing::Camera,
        (false, RibbonAlignment::Local) => {
            RibbonFacing::Lying(world_from_local.transform_vector3(Vec3::Y))
        }
    };
    let texture = RibbonTexture { mode: line.texture_mode, tile_length: line.tile_length };
    let shape = RibbonShape {
        corners: line.corner_vertices,
        caps: line.end_cap_vertices,
        closed: closes(line, spline),
    };
    Some(crate::particles::trails::ribbon_mesh(
        std::slice::from_ref(&ribbon),
        at,
        facing,
        texture,
        shape,
    ))
}

// ---- Kept among its choices
// -----------------------------------------------------------------------

/// Whether `component` is the Line.
pub(crate) fn is_line(world: &World, component: ComponentId) -> bool {
    crate::component::is_component::<Line>(world, component)
}

/// Whether two entities' Lines are drawn with the same texture, or neither has a Line
/// (`crate::implied`).
pub(crate) fn same_texture(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<Line>(entity).map(|line| &line.texture);
    drawn(entity) == drawn(other)
}

/// Whether two entities' Lines are drawn with the same material, or neither has a Line.
pub(crate) fn same_material(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<Line>(entity).map(|line| &line.material);
    drawn(entity) == drawn(other)
}

/// The texture a Line is drawn with, as a scene keeps it: `null` for solid white, and an image as a
/// sprite's is written. `None` for an entity with no Line, and for an image the engine neither made
/// nor read from a file.
pub(crate) fn texture_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let line = world.get_entity(entity).ok()?.get::<Line>()?;
    crate::sprite::image_written(registry, &line.texture, &Handle::default())
        .map(|written| written.to_string())
}

/// Has a Line drawn with the texture `json` names, as [`texture_choice`] writes one.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no image that way, what reading the file refuses,
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no Line.
pub(crate) fn choose_texture(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    component: ComponentId,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| AbyssError::InvalidChoice(format!("a Line's texture {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let (image, _) = crate::sprite::image_named(world, registry, &value, &invalid)?;
    let handle =
        if image == crate::asset::NO_ASSET { Handle::default() } else { registry.image(image)? };

    let mut line = line_mut(world, entity, component)?;
    if line.texture != handle {
        line.texture = handle;
    }
    Ok(())
}

/// The material a Line is drawn with, as a scene keeps it: `null` for none, and a file by its path
/// and identity. `None` for an entity with no Line, and for a material no file was read for.
pub(crate) fn material_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let line = world.get_entity(entity).ok()?.get::<Line>()?;
    crate::particles::material::material_written(registry, &line.material)
}

/// Has a Line drawn with the material `json` names, as [`material_choice`] writes one.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no material that way, what reading the file
/// refuses, [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no Line.
pub(crate) fn choose_material(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    component: ComponentId,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| AbyssError::InvalidChoice(format!("a Line's material {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let material = match &value {
        serde_json::Value::Null => EmitterMaterial::None,
        serde_json::Value::Object(named) => {
            crate::particles::material::material_named(world, registry, named, &invalid)?
        }
        _ => return Err(invalid("is neither none nor a file")),
    };

    let mut line = line_mut(world, entity, component)?;
    if line.material != material {
        line.material = material;
    }
    Ok(())
}

/// The Line on `entity`, to change.
fn line_mut(
    world: &mut World,
    entity: Entity,
    component: ComponentId,
) -> AbyssResult<Mut<'_, Line>> {
    let found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    found.into_mut::<Line>().ok_or(AbyssError::ComponentNotPresent {
        entity: entity.to_bits(),
        component: component.index() as u32,
    })
}

// ---- From a game's code
// ----------------------------------------------------------------------------

/// Gives the Line on `entity` the points `points`, in its entity's space or the world's as it says.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no Line.
pub fn set_points(world: &mut World, entity: Entity, points: &[Vec3]) -> AbyssResult<()> {
    let component = world.register_component::<Line>();
    let mut line = line_mut(world, entity, component)?;
    if line.points != points {
        line.points = points.to_vec();
    }
    Ok(())
}

/// Moves the Line on `entity`'s point `index` to `point`.
///
/// # Errors
///
/// [`AbyssError::LinePointOutOfRange`] for an index past its last point, and the errors of
/// [`set_points`].
pub fn set_point(world: &mut World, entity: Entity, index: u32, point: Vec3) -> AbyssResult<()> {
    let component = world.register_component::<Line>();
    let mut line = line_mut(world, entity, component)?;
    let count = line.points.len() as u32;
    let Some(&held) = line.points.get(index as usize) else {
        return Err(AbyssError::LinePointOutOfRange { index, count });
    };
    if held != point {
        line.points[index as usize] = point;
    }
    Ok(())
}

/// What a game's Rust systems do with Lines: set their points, all at once or one by its place, and
/// read them.
///
/// ```ignore
/// fn aim(mut lines: GameLines, laser: Single<Entity, With<Laser>>, from: Res<Muzzle>, to: Res<Target>) {
///     lines.set_points(*laser, &[from.0, to.0]);
/// }
/// ```
#[derive(SystemParam)]
pub struct GameLines<'w, 's> {
    lines: Query<'w, 's, &'static mut Line>,
}

impl GameLines<'_, '_> {
    /// The points of the Line on `entity`, in its entity's space or the world's as it says; none
    /// for an entity with no Line.
    pub fn points(&self, entity: Entity) -> Vec<Vec3> {
        self.lines.get(entity).map(|line| line.points.clone()).unwrap_or_default()
    }

    /// Gives the Line on `entity` the points `points`; nothing for an entity with none.
    pub fn set_points(&mut self, entity: Entity, points: &[Vec3]) {
        if let Ok(mut line) = self.lines.get_mut(entity)
            && line.points != points
        {
            line.points = points.to_vec();
        }
    }

    /// Moves the Line on `entity`'s point `index` to `point`; nothing for an entity with none, or
    /// an index past its last point.
    pub fn set_point(&mut self, entity: Entity, index: usize, point: Vec3) {
        if let Ok(mut line) = self.lines.get_mut(entity)
            && line.points.get(index).is_some_and(|&held| held != point)
        {
            line.points[index] = point;
        }
    }
}

/// Gives a world Lines: the component, in a world with no renderer as in a drawn one. Called with
/// the assets.
pub fn install(app: &mut App) {
    app.register_type::<Line>();
    app.register_type::<RibbonAlignment>();
}
