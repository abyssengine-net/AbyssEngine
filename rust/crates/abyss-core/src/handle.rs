//! Where what is picked is, for the move, rotate and scale handles the editor draws over its Scene
//! panel, and moving it there at once.
//!
//! # Placements
//!
//! The handles work in the world: a handle is drawn at the pivot of what is picked or at the
//! middle of what it draws, turned as it is or as the world is, and a drag moves, turns or scales
//! each picked object by what the handle did, written back as its own transform, relative to its
//! parent. [`placements`] gives the editor what that takes, for each picked entity: its
//! transform, where it is in the world, where its parent is, and the box round what it and what is
//! under it draw.
//!
//! Each says whether something else picked is above it. The handles move only the topmost of what
//! is picked, since moving a parent moves what is under it already, and moving that too would
//! move it twice.
//!
//! # Moving at once
//!
//! Bevy works out where everything is in the world after the frame's own work, in `PostUpdate`, and
//! draws the frame from that. [`place`] writes a transform and works out where it and what is under
//! it are straight away, as Bevy's propagation will, so what the editor draws over the scene in the
//! same frame — the outline of what is picked, a light's shape — is where the scene itself is drawn,
//! and does not trail it while a handle is dragged.

use std::collections::HashSet;

use bevy_asset::Assets;
use bevy_camera::primitives::MeshAabb;
use bevy_camera::visibility::RenderLayers;
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::{ChildOf, Children};
use bevy_ecs::world::World;
use bevy_math::{Affine3A, Vec3};
use bevy_mesh::{Mesh, Mesh3d};
use bevy_transform::components::{GlobalTransform, Transform};

use crate::engine::EngineOwned;
use crate::error::{AbyssError, AbyssResult};

/// One picked entity, as the handles move it. `#[repr(C)]`, 224 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct Placement {
    /// The entity, as [`Entity::to_bits`] packs it.
    pub entity: u64,
    /// One when something else picked is above it in the hierarchy, so a handle moves it by moving
    /// that; zero otherwise.
    pub under_picked: u32,
    /// One when it, or anything under it, draws: [`Self::low`] and [`Self::high`] say where. Zero
    /// otherwise, and they are zero.
    pub bounded: u32,
    /// Its own transform: where it is from its parent.
    pub translation: [f32; 3],
    /// How it is turned from its parent, as a quaternion, `x`, `y`, `z`, `w`.
    pub rotation: [f32; 4],
    /// How it is scaled.
    pub scale: [f32; 3],
    /// Where it is in the world: its world transform's three axes and then its translation.
    pub world: [f32; 12],
    /// Where its parent is in the world, the same way: the world's own axes and origin for an entity
    /// with no parent.
    pub parent: [f32; 12],
    /// The low corner of the box, in the world, round what it and what is under it draw.
    pub low: [f32; 3],
    /// The high corner.
    pub high: [f32; 3],
    /// One when it draws itself, as the outline does: [`Self::own_center`] and [`Self::own_half`]
    /// say where, in its own space. Zero otherwise, and they are zero.
    pub own: u32,
    /// What its sprite is, as [`SPRITE`], [`SPRITE_SIZED_DRAW`], [`SPRITE_SIZE_GIVEN`] and
    /// [`SPRITE_SLICE`] say; zero for an entity with no sprite.
    pub sprite: u32,
    /// The middle of the box round what it draws itself, in its own space: a mesh's box, a sprite's
    /// rectangle.
    pub own_center: [f32; 3],
    /// Half the box's size, each way.
    pub own_half: [f32; 3],
    /// Its sprite's pivot, Bevy's `Anchor`: from zero at its middle to a half at an edge, up being
    /// up.
    pub anchor: [f32; 2],
    /// The size its sprite is drawn at: the size it is given, or its image's.
    pub size: [f32; 2],
}

/// [`Placement::sprite`]: it has a sprite.
pub const SPRITE: u32 = 1;

/// [`Placement::sprite`]: its sprite is drawn Sliced, Tiled or Scaled, across the size it is given,
/// so it is stretched by its size rather than by its scale.
pub const SPRITE_SIZED_DRAW: u32 = 2;

/// [`Placement::sprite`]: its sprite is given a size, rather than drawn at its image's.
pub const SPRITE_SIZE_GIVEN: u32 = 4;

/// [`Placement::sprite`]: its sprite shows a slice of an image cut into them, so its pivot is the
/// slice's ([`crate::sprite::sheet`]).
pub const SPRITE_SLICE: u32 = 8;

/// A transform to give an entity, as the editor asks for one. `#[repr(C)]`, 48 bytes, mirrored in
/// C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct Placed {
    /// The entity, as [`Entity::to_bits`] packs it.
    pub entity: u64,
    /// Where it is to be from its parent.
    pub translation: [f32; 3],
    /// How it is to be turned, as a quaternion, `x`, `y`, `z`, `w`.
    pub rotation: [f32; 4],
    /// How it is to be scaled.
    pub scale: [f32; 3],
}

impl Placed {
    /// The transform it asks for.
    pub fn transform(&self) -> Transform {
        Transform {
            translation: Vec3::from(self.translation),
            rotation: bevy_math::Quat::from_array(self.rotation),
            scale: Vec3::from(self.scale),
        }
    }
}

/// Each of `picked` that has a transform the handles can move, in the order given, once each; see
/// the module's notes. The engine's own camera and light are not among them, as the hierarchy does
/// not list them, and nor is an entity that is not there.
pub fn placements(world: &World, picked: &[Entity]) -> Vec<Placement> {
    let set: HashSet<Entity> = picked.iter().copied().collect();
    let mut seen = HashSet::new();
    let mut rows = Vec::new();

    for &entity in picked {
        if !seen.insert(entity)
            || world.get_entity(entity).is_err()
            || world.get::<EngineOwned>(entity).is_some()
        {
            continue;
        }

        let (Some(own), Some(global)) =
            (world.get::<Transform>(entity), world.get::<GlobalTransform>(entity))
        else {
            continue;
        };

        let parent = world
            .get::<ChildOf>(entity)
            .and_then(|child_of| world.get::<GlobalTransform>(child_of.parent()))
            .map_or(Affine3A::IDENTITY, GlobalTransform::affine);

        let drawn = bounds(world, entity);
        let (low, high) = drawn.unwrap_or((Vec3::ZERO, Vec3::ZERO));
        let itself = drawn_by(world, entity);
        let (own_center, own_half) = itself.unwrap_or((Vec3::ZERO, Vec3::ZERO));
        let sprite = world.get::<bevy_sprite::Sprite>(entity);

        rows.push(Placement {
            entity: entity.to_bits(),
            under_picked: u32::from(above(world, entity).any(|ancestor| set.contains(&ancestor))),
            bounded: u32::from(drawn.is_some()),
            translation: own.translation.to_array(),
            rotation: own.rotation.to_array(),
            scale: own.scale.to_array(),
            world: columns(global.affine()),
            parent: columns(parent),
            low: low.to_array(),
            high: high.to_array(),
            own: u32::from(itself.is_some()),
            sprite: sprite.map_or(0, |sprite| {
                let sized = !matches!(sprite.image_mode, bevy_sprite::SpriteImageMode::Auto);
                SPRITE
                    | if sized { SPRITE_SIZED_DRAW } else { 0 }
                    | if given_size(world, entity).is_some() { SPRITE_SIZE_GIVEN } else { 0 }
                    | if shows_slice(world, sprite) { SPRITE_SLICE } else { 0 }
            }),
            own_center: own_center.to_array(),
            own_half: own_half.to_array(),
            anchor: world
                .get::<bevy_sprite::Anchor>(entity)
                .filter(|_| sprite.is_some())
                .map_or([0.0; 2], |anchor| anchor.as_vec().to_array()),
            size: sprite
                .and_then(|_| {
                    given_size(world, entity).or_else(|| crate::sprite::natural_size(world, entity))
                })
                .map_or([0.0; 2], |size| size.to_array()),
        });
    }

    rows
}

/// The size an entity's sprite is given, in world units, if it is given one rather than drawn at its
/// image's.
fn given_size(world: &World, entity: Entity) -> Option<bevy_math::Vec2> {
    world.get::<crate::sprite::SpriteSize>(entity).and_then(|given| given.size)
}

/// An affine transform's three axes and then its translation, as [`Placement`] carries them.
fn columns(affine: Affine3A) -> [f32; 12] {
    let mut out = [0.0; 12];
    out[0..3].copy_from_slice(&affine.matrix3.x_axis.to_array());
    out[3..6].copy_from_slice(&affine.matrix3.y_axis.to_array());
    out[6..9].copy_from_slice(&affine.matrix3.z_axis.to_array());
    out[9..12].copy_from_slice(&affine.translation.to_array());
    out
}

/// Every entity `entity` is under, its parent first.
fn above(world: &World, entity: Entity) -> impl Iterator<Item = Entity> + '_ {
    std::iter::successors(world.get::<ChildOf>(entity).map(ChildOf::parent), move |&parent| {
        world.get::<ChildOf>(parent).map(ChildOf::parent)
    })
}

/// Whether a sprite shows a slice of an image cut into them, which its pivot is then the slice's.
fn shows_slice(world: &World, sprite: &bevy_sprite::Sprite) -> bool {
    let sheets = world.get_resource::<crate::sprite::sheet::SpriteSheets>();
    sprite
        .texture_atlas
        .as_ref()
        .is_some_and(|atlas| sheets.is_some_and(|sheets| sheets.slice_of(atlas).is_some()))
}

/// The box round what `entity` draws itself, in its own space, as its middle and half its size: its
/// mesh's box, or its sprite's rectangle, where the outline would draw it — shown, switched on and on
/// a layer the engine's camera sees. None where it draws nothing itself.
fn drawn_by(world: &World, entity: Entity) -> Option<(Vec3, Vec3)> {
    let seen = crate::pick::seen(world);
    let unlayered = RenderLayers::default();
    if crate::active::is_off(world, entity)
        || !crate::pick::shown(world, entity)
        || !world.get::<RenderLayers>(entity).unwrap_or(&unlayered).intersects(&seen)
    {
        return None;
    }

    match world.get::<Mesh3d>(entity) {
        Some(mesh) => world
            .get_resource::<Assets<Mesh>>()
            .and_then(|meshes| meshes.get(&mesh.0))
            .and_then(MeshAabb::get_aabb)
            .map(|aabb| (Vec3::from(aabb.center), Vec3::from(aabb.half_extents))),
        None => crate::sprite::local_bounds(world, entity),
    }
}

/// The box, in the world, round what `entity` and what is under it draw, by the rules the outline
/// draws by — a mesh's box, and a sprite's rectangle — none where nothing is drawn.
fn bounds(world: &World, entity: Entity) -> Option<(Vec3, Vec3)> {
    let mut low = Vec3::splat(f32::INFINITY);
    let mut high = Vec3::splat(f32::NEG_INFINITY);
    let mut stack = vec![entity];

    while let Some(next) = stack.pop() {
        if let Some(under) = world.get::<Children>(next) {
            stack.extend(under.iter());
        }

        let Some(global) = world.get::<GlobalTransform>(next) else {
            continue;
        };

        let Some((center, half)) = drawn_by(world, next) else {
            continue;
        };

        let affine = global.affine();

        for corner in 0..8 {
            let sign = Vec3::new(
                if corner & 1 == 0 { -1.0 } else { 1.0 },
                if corner & 2 == 0 { -1.0 } else { 1.0 },
                if corner & 4 == 0 { -1.0 } else { 1.0 },
            );
            let point = affine.transform_point3(center + half * sign);
            low = low.min(point);
            high = high.max(point);
        }
    }

    (low.x <= high.x).then_some((low, high))
}

/// Gives each entity its transform, and works out at once where it and everything under it are in
/// the world; see the module's notes. All of them or none.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is not there, [`AbyssError::ComponentNotPresent`]
/// for one with no transform, and [`AbyssError::InvalidPlacement`] for the engine's own or a
/// transform with a number that is not one. Nothing is written then.
pub fn place(world: &mut World, moves: &[(Entity, Transform)]) -> AbyssResult<()> {
    for &(entity, transform) in moves {
        if world.get_entity(entity).is_err() {
            return Err(AbyssError::EntityNotFound(entity.to_bits()));
        }

        if world.get::<Transform>(entity).is_none() {
            let component =
                world.component_id::<Transform>().map_or(u32::MAX, |id| id.index() as u32);
            return Err(AbyssError::ComponentNotPresent { entity: entity.to_bits(), component });
        }

        if world.get::<EngineOwned>(entity).is_some() {
            return Err(AbyssError::InvalidPlacement(format!(
                "entity {} is the engine's own, which its handles do not move",
                entity.to_bits()
            )));
        }

        if !(transform.translation.is_finite()
            && transform.rotation.is_finite()
            && transform.scale.is_finite())
        {
            return Err(AbyssError::InvalidPlacement(format!(
                "entity {} given a transform that is not all numbers",
                entity.to_bits()
            )));
        }
    }

    for &(entity, transform) in moves {
        if let Some(mut own) = world.get_mut::<Transform>(entity) {
            *own = transform;
        }

        let parent = world
            .get::<ChildOf>(entity)
            .and_then(|child_of| world.get::<GlobalTransform>(child_of.parent()))
            .copied();

        propagate(world, entity, parent);
    }

    Ok(())
}

/// Works out where `entity` and everything under it are in the world, from where its parent is, as
/// Bevy's propagation does: a parent's world transform times its child's own.
fn propagate(world: &mut World, entity: Entity, parent: Option<GlobalTransform>) {
    let mut stack = vec![(entity, parent)];

    while let Some((next, above)) = stack.pop() {
        let Some(&own) = world.get::<Transform>(next) else {
            continue;
        };

        let global =
            above.map_or_else(|| GlobalTransform::from(own), |above| above.mul_transform(own));

        if let Some(mut current) = world.get_mut::<GlobalTransform>(next) {
            *current = global;
        }

        if let Some(under) = world.get::<Children>(next) {
            stack.extend(under.iter().map(|&child| (child, Some(global))));
        }
    }
}

#[cfg(test)]
mod tests;
