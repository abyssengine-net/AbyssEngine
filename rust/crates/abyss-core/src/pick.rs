//! What a ray through the Scene panel passes through: each mesh and sprite it hits, topmost first.
//!
//! A click in the Scene panel selects what is under the pointer. The editor computes the ray from
//! its camera's position and projection and asks this which drawn meshes and sprites it passes
//! through; which one a click selects is the editor's rule, cycling through them on repeated clicks
//! at one spot.
//!
//! # What is tested
//!
//! Every entity with a mesh the engine's camera draws: visible, on a render layer that camera sees,
//! and not disabled, itself or by an ancestor, which queries exclude anyway (see
//! [`crate::active`]). The editor's own interface is on layers of its own and never hit. Visibility
//! is computed from [`Visibility`] by Bevy's rule (hidden hides an entity and its inheriting
//! descendants, visible shows one whatever is above it, and inherited with nothing above is
//! visible; bevy_camera 0.20.1, `src/visibility/mod.rs:70-96`), not read from
//! [`bevy_camera::visibility::InheritedVisibility`], which the renderer computes: a world without a
//! renderer never computes it, and a click in the frame something was hidden would find it stale. A
//! mesh is tested in the entity's own space, first against its bounding box (Bevy's [`Aabb`], or
//! one computed from the mesh in a world without a renderer) and then triangle by triangle.
//!
//! A sprite is hit where it shows: where the ray meets its plane, if its image is visible there,
//! from either side, since Bevy draws sprites from both (see [`crate::sprite::shows_at`]). So a
//! click on the transparent corners of a round sprite passes through to what is behind it.
//!
//! # Order
//!
//! What is drawn over the rest comes first. Sprites are drawn after everything 3D, by their own
//! camera that clears nothing and keeps its own depth (see [`crate::sprite`]), so a sprite shows
//! over a mesh nearer the camera and comes before every mesh. Among sprites, the one drawn on top
//! comes first (by sorting groups, sorting layer, order in layer and the project's axis, as the
//! engine orders Bevy's drawing; see [`crate::sprite::draw_order`]), then the nearer of two drawn
//! in one place. Meshes come nearest first.
//!
//! # Special cases
//!
//! A Tilemap is hit where it has a tile (`crate::tilemap`): each tile square is a mesh on an engine
//! entity the hierarchy hides, and a ray meeting one reports the Tilemap, once, wherever it hits.
//! It sorts among the sprites by the Tilemap's sorting layer and order, as drawn, and is visible or
//! not with the Tilemap.
//!
//! A world-space UI panel is hit as itself (`crate::ui::panel`): the engine's surface showing its
//! image, which the hierarchy hides, reports the panel. A quad is hit only from the front, all it
//! draws, and a flat one, drawn among the sprites by a 2D camera, where the ray meets its
//! rectangle, by its Z. So a click selects the panel, and a game's ray meets it.
//!
//! A skinned mesh is tested where its joints have bent it, in world space, as Bevy draws it: each
//! vertex moved by its joints' current pose (see [`skinned`]), with the box around the result as
//! the first test. So a posed character is selected where it stands, not where it was bound.
//!
//! Only what is drawn can be hit. A face its material does not draw is passed through: the back of
//! a surface, since Bevy's standard material, which a [`SurfaceMaterial`] is, draws only the front
//! by default (bevy_pbr 0.20.1, `src/pbr_material.rs:671` and `:933`), unless double-sided. The front is the winding the screen
//! sees, counter-clockwise, wgpu's default, which no Bevy 0.20.1 pipeline overrides. A mirroring
//! transform turns that winding over, and the renderer culls the other face of a mesh it mirrors
//! (see [`crate::mirror`]), so such a mesh's outside is hit, as it is drawn. A mesh drawn with
//! another material type is hit from either side. A mesh whose vertices were
//! released on the CPU side, or that is not made of triangles, is skipped.
//!
//! The triangle test is Möller and Trumbore's (T. Möller and B. Trumbore, "Fast, Minimum Storage
//! Ray/Triangle Intersection", *Journal of Graphics Tools* 2(1), 1997), written from the paper.
//!
//! Bevy's picking is not installed (see [`crate::render`]): the Scene panel asks one question, one
//! ray when clicked, and the editor already has the ray.

use bevy_asset::Assets;
use bevy_camera::primitives::{Aabb, MeshAabb};
use bevy_camera::visibility::{RenderLayers, Visibility};
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::query::With;
use bevy_ecs::world::World;
use bevy_math::{Dir3, Mat4, Vec3};
use bevy_mesh::skinning::{SkinnedMesh, SkinnedMeshInverseBindposes};
use bevy_mesh::{Mesh, Mesh3d, MeshAccessError, PrimitiveTopology, VertexAttributeValues};
use bevy_pbr::MeshMaterial3d;
use bevy_render::render_resource::Face;
use bevy_shape::Ray3d;
use bevy_shape::{Aabb3d, RayCast3d};
use bevy_sprite::Sprite;
use bevy_transform::components::GlobalTransform;

use crate::surface::SurfaceMaterial;

/// One entity a ray passed through. `#[repr(C)]`, 24 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct RayHit {
    /// The entity, as [`Entity::to_bits`] packs it.
    pub entity: u64,
    /// How far along the ray it was hit, in world units from the ray's origin.
    pub distance: f32,
    /// Where it was hit, in world space.
    pub point: [f32; 3],
}

/// Which sides of a mesh's faces can be hit.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(crate) enum Sides {
    /// The side its winding makes the front, counter-clockwise seen from it.
    Front,
    /// The other.
    Back,
    /// Either.
    Both,
}

impl Sides {
    /// The sides a material with this `cull_mode` draws.
    fn drawn(cull: Option<Face>) -> Self {
        match cull {
            Some(Face::Back) => Self::Front,
            Some(Face::Front) => Self::Back,
            None => Self::Both,
        }
    }

    /// The sides a material with this `cull_mode` draws of a mesh drawn with `transform`, by
    /// their winding in the world: the other ones where the transform mirrors the mesh, which the
    /// renderer draws with a copy of the material culling the other face (see [`crate::mirror`]).
    pub(crate) fn drawn_through(cull: Option<Face>, transform: &GlobalTransform) -> Self {
        let drawn = Self::drawn(cull);
        if crate::mirror::mirrors(transform) { drawn.mirrored() } else { drawn }
    }

    /// The same sides seen through a mirror.
    fn mirrored(self) -> Self {
        match self {
            Self::Front => Self::Back,
            Self::Back => Self::Front,
            Self::Both => Self::Both,
        }
    }
}

/// The entities whose drawn meshes and shown sprites a ray passes through, each once, where it
/// meets the nearest of its faces: what is drawn over the rest first, which is every sprite, the
/// one drawn over the others first, and then every mesh, nearest first; see the module's notes. A
/// ray going nowhere - a direction with no length, or anything not a finite number - hits nothing.
pub fn cast_ray(world: &mut World, origin: Vec3, direction: Vec3) -> Vec<RayHit> {
    let Ok(direction) = Dir3::new(direction) else {
        return Vec::new();
    };

    if !origin.is_finite() {
        return Vec::new();
    }

    // Not a Terrain's patch, whose grid is lifted on the GPU alone: the Terrain is hit, below.
    let mut query = world.query_filtered::<(
        Entity,
        &Mesh3d,
        &GlobalTransform,
        Option<&RenderLayers>,
        Option<&Aabb>,
        Option<&MeshMaterial3d<SurfaceMaterial>>,
        Option<&crate::ui::PanelSurface>,
    ), bevy_ecs::query::Without<crate::terrain::TerrainPatch>>();
    // Not a stand-in drawing a sprite's frame for the editor (`crate::sprite::preview`), which is
    // the engine's: the sprite it stands in for is picked. A copy of a repeated Parallax 2D layer's
    // sprite (`crate::parallax`), the engine's too, is picked as the sprite it is a copy of.
    let mut sprites = world.query_filtered::<(
        Entity,
        &GlobalTransform,
        Option<&RenderLayers>,
        Option<&crate::parallax::ParallaxCopy>,
    ), (
        With<Sprite>,
        bevy_ecs::query::Or<(
            bevy_ecs::query::Without<crate::engine::EngineOwned>,
            With<crate::parallax::ParallaxCopy>,
        )>,
    )>();
    // A Tilemap's squares of tiles, drawn among the sprites.
    let mut tiles = world.query::<(
        Entity,
        &crate::tilemap::TileChunk,
        &bevy_mesh::Mesh2d,
        &GlobalTransform,
        Option<&RenderLayers>,
        Option<&Aabb>,
    )>();
    // A Terrain's ground, which its patches draw from its heights on the GPU alone.
    let mut terrains =
        world.query_filtered::<(Entity, Option<&RenderLayers>), With<crate::terrain::Terrain>>();
    // A flat panel's surface, drawn among the sprites through a 2D camera.
    #[cfg(feature = "ui")]
    let mut flats = world.query_filtered::<(
        Entity,
        &crate::ui::PanelSurface,
        &GlobalTransform,
        Option<&RenderLayers>,
    ), With<bevy_mesh::Mesh2d>>();

    let world = &*world;

    let seen = seen(world);
    let unlayered = RenderLayers::default();

    let meshes = world.get_resource::<Assets<Mesh>>();
    let materials = world.get_resource::<Assets<SurfaceMaterial>>();

    let mut hits = Vec::new();
    for (entity, mesh, transform, layers, bounds, material, surface) in query.iter(world) {
        if !layers.unwrap_or(&unlayered).intersects(&seen) || !shown(world, entity) {
            continue;
        }

        let Some(mesh) = meshes.and_then(|meshes| meshes.get(&mesh.0)) else {
            continue;
        };

        // A panel's surface, drawn from the front alone, is hit as its panel.
        let sides = match surface {
            Some(_) => Sides::Front,
            None => material
                .and_then(|material| materials?.get(&material.0))
                .map_or(Sides::Both, |material| {
                    Sides::drawn_through(material.base.cull_mode, transform)
                }),
        };
        let hit = match skinned(world, entity, mesh) {
            Some(posed) => hit_posed(mesh, posed, origin, direction, sides),
            None => hit_mesh(mesh, transform, bounds, origin, direction, sides),
        };
        if let Some((distance, point)) = hit {
            let entity = surface.map_or(entity, |surface| surface.panel);
            hits.push(RayHit { entity: entity.to_bits(), distance, point: point.to_array() });
        }
    }

    for (entity, layers) in terrains.iter(world) {
        if !layers.unwrap_or(&unlayered).intersects(&seen) || !shown(world, entity) {
            continue;
        }
        if let Some((distance, point)) = crate::terrain::ray_hit(world, entity, origin, *direction)
        {
            hits.push(RayHit { entity: entity.to_bits(), distance, point: point.to_array() });
        }
    }

    hits.sort_by(|a, b| a.distance.total_cmp(&b.distance));

    let mut over = Vec::new();
    for (entity, transform, layers, copy) in sprites.iter(world) {
        if !layers.unwrap_or(&unlayered).intersects(&seen) || !shown(world, entity) {
            continue;
        }

        if let Some((distance, point)) =
            crate::sprite::hit(world, entity, transform, origin, direction)
        {
            let picked = copy.map_or(entity, |copy| copy.of);
            let hit = RayHit { entity: picked.to_bits(), distance, point: point.to_array() };
            let key = crate::sprite::draw_order(world, entity)
                .unwrap_or_else(|| crate::sprite::DrawOrder::plain(transform.translation().z));
            over.push((key, hit));
        }
    }

    for (entity, chunk, mesh, transform, layers, bounds) in tiles.iter(world) {
        let tilemap = chunk.tilemap.to_bits();
        if !layers.unwrap_or(&unlayered).intersects(&seen)
            || !shown(world, chunk.tilemap)
            || over.iter().any(|(_, hit)| hit.entity == tilemap)
        {
            continue;
        }

        let Some(mesh) = meshes.and_then(|meshes| meshes.get(&mesh.0)) else {
            continue;
        };

        // Both sides: Bevy's 2D mesh pipeline culls none (bevy_sprite_render 0.20.1,
        // `src/mesh2d/mesh.rs:876`), and the tile material keeps it.
        if let Some((distance, point)) =
            hit_mesh(mesh, transform, bounds, origin, direction, Sides::Both)
        {
            let hit = RayHit { entity: tilemap, distance, point: point.to_array() };
            let key = crate::sprite::draw_order(world, entity)
                .unwrap_or_else(|| crate::sprite::DrawOrder::plain(transform.translation().z));
            over.push((key, hit));
        }
    }

    // A flat panel's surface is the interface's, which a game built without it has none of.
    #[cfg(feature = "ui")]
    for (entity, surface, transform, layers) in flats.iter(world) {
        if !layers.unwrap_or(&unlayered).intersects(&seen) || !shown(world, entity) {
            continue;
        }

        if let Some((distance, point)) =
            crate::ui::panel::hit_flat(world, entity, origin, direction)
        {
            let hit = RayHit { entity: surface.panel.to_bits(), distance, point: point.to_array() };
            over.push((crate::sprite::DrawOrder::plain(transform.translation().z), hit));
        }
    }

    over.sort_by(|(a, first), (b, second)| {
        b.compare(a).then(first.distance.total_cmp(&second.distance))
    });
    over.into_iter().map(|(_, hit)| hit).chain(hits).collect()
}

/// The render layers the engine's camera sees: its own, or the first alone, as a camera with none
/// sees; and as a world without a camera would, since nothing else is looked through.
pub(crate) fn seen(world: &World) -> RenderLayers {
    world
        .get_resource::<crate::render::EngineCamera>()
        .and_then(|camera| world.get::<RenderLayers>(camera.entity))
        .cloned()
        .unwrap_or_default()
}

/// Whether `entity` is shown, by Bevy's rule for [`Visibility`]; see the module's notes.
pub(crate) fn shown(world: &World, entity: Entity) -> bool {
    let mut at = entity;

    // Bounded by the entities there are, so a parent chain that somehow looped would stop.
    for _ in 0..=world.entities().len() {
        match world.get::<Visibility>(at) {
            Some(Visibility::Hidden) => return false,
            Some(Visibility::Visible) => return true,
            Some(Visibility::Inherited) | None => {}
        }

        match world.get::<ChildOf>(at) {
            Some(parent) => at = parent.parent(),
            None => return true,
        }
    }

    true
}

/// Where a ray first meets one mesh drawn with `transform`: how far along it, and the point.
fn hit_mesh(
    mesh: &Mesh,
    transform: &GlobalTransform,
    bounds: Option<&Aabb>,
    origin: Vec3,
    direction: Dir3,
    sides: Sides,
) -> Option<(f32, Vec3)> {
    // The sides in the mesh's own space, which a mirroring transform turns over again.
    let sides = if crate::mirror::mirrors(transform) { sides.mirrored() } else { sides };
    let affine = transform.affine();

    // In the mesh's own space, where its vertices are. The ray's direction keeps the length the
    // transform gives it there, so how far along the ray a point is, in lengths of the direction,
    // is the same in both spaces; and the direction is of length one in the world, so that is the
    // distance.
    let to_local = affine.inverse();
    let local_origin = to_local.transform_point3(origin);
    let local_direction = to_local.transform_vector3(*direction);

    // A flat box, a plane's or a quad's, is met going in and out at the same distance, which the
    // test takes as a meeting (bevy_shape 0.20.1, `src/bounding/raycast3d.rs:65-72`).
    let bounds = bounds.copied().or_else(|| mesh.get_aabb())?;
    let local_ray = Ray3d::new(local_origin, Dir3::new(local_direction).ok()?);
    let local_bounds = Aabb3d::new(bounds.center, bounds.half_extents);
    RayCast3d::from_ray(local_ray, f32::MAX).aabb_intersection_at(&local_bounds)?;

    let nearest = triangles(mesh)?
        .filter_map(|triangle| crossing(local_origin, local_direction, triangle, sides))
        .min_by(f32::total_cmp)?;

    Some((nearest, origin + *direction * nearest))
}

/// Where a ray first meets a skinned mesh, posed as `posed` says, in the world: how far along it,
/// and the point.
fn hit_posed(
    mesh: &Mesh,
    posed: Vec<Vec3>,
    origin: Vec3,
    direction: Dir3,
    sides: Sides,
) -> Option<(f32, Vec3)> {
    let (low, high) = posed
        .iter()
        .fold((Vec3::MAX, Vec3::MIN), |(low, high), &vertex| (low.min(vertex), high.max(vertex)));
    let bounds = Aabb3d { min: low.into(), max: high.into() };
    RayCast3d::from_ray(Ray3d::new(origin, direction), f32::MAX).aabb_intersection_at(&bounds)?;

    let nearest = posed_triangles(mesh, posed)?
        .filter_map(|triangle| crossing(origin, *direction, triangle, sides))
        .min_by(f32::total_cmp)?;

    Some((nearest, origin + *direction * nearest))
}

/// A mesh's triangles where `entity` draws them, in the world: through `transform`, or for a
/// skinned mesh where its joints have bent them (see [`skinned`]). None for a mesh that is not made
/// of triangles or whose vertices cannot be read.
#[cfg(feature = "editor")]
pub(crate) fn world_triangles<'a>(
    world: &World,
    entity: Entity,
    mesh: &'a Mesh,
    transform: &GlobalTransform,
) -> Option<Box<dyn Iterator<Item = [Vec3; 3]> + 'a>> {
    if let Some(posed) = skinned(world, entity, mesh) {
        return posed_triangles(mesh, posed);
    }

    let affine = transform.affine();
    let each = triangles(mesh)?
        .map(move |triangle| triangle.map(|corner| affine.transform_point3(corner)));
    Some(Box::new(each))
}

/// Where each vertex of a skinned mesh is drawn now, in the world, as Bevy skins one: by each of
/// its four joints' world transforms after the joint's inverse bind matrix, by how much the joint
/// holds it (bevy_pbr 0.20.1, `src/render/skinning.wesl:21-37`, the joints' matrices made at
/// `src/render/skin.rs:410`), the entity's own transform taking no part. None for an entity not
/// skinned, a joint gone, a mesh without joints and weights, or one whose vertices cannot be read.
pub(crate) fn skinned(world: &World, entity: Entity, mesh: &Mesh) -> Option<Vec<Vec3>> {
    let skin = world.get::<SkinnedMesh>(entity)?;
    let binds = world
        .get_resource::<Assets<SkinnedMeshInverseBindposes>>()?
        .get(&skin.inverse_bindposes)?;
    let joints: Vec<Mat4> = skin
        .joints
        .iter()
        .enumerate()
        .map(|(at, &joint)| {
            Some(Mat4::from(world.get::<GlobalTransform>(joint)?.affine()) * *binds.get(at)?)
        })
        .collect::<Option<_>>()?;

    let positions = mesh.try_attribute(Mesh::ATTRIBUTE_POSITION).ok()?.as_float3()?;
    let VertexAttributeValues::Uint16x4(held) =
        mesh.try_attribute(Mesh::ATTRIBUTE_JOINT_INDEX).ok()?
    else {
        return None;
    };
    let VertexAttributeValues::Float32x4(weights) =
        mesh.try_attribute(Mesh::ATTRIBUTE_JOINT_WEIGHT).ok()?
    else {
        return None;
    };
    if held.len() != positions.len() || weights.len() != positions.len() {
        return None;
    }

    positions
        .iter()
        .zip(held)
        .zip(weights)
        .map(|((&position, by), weight)| {
            let mut bent = Mat4::ZERO;
            for (&joint, &much) in by.iter().zip(weight) {
                bent += *joints.get(usize::from(joint))? * much;
            }
            Some(bent.transform_point3(Vec3::from(position)))
        })
        .collect()
}

/// The triangles of a list of them whose corners are where `posed` puts each vertex; none for a
/// mesh not drawn as a list of triangles, or with indices to no vertex.
fn posed_triangles<'a>(
    mesh: &Mesh,
    posed: Vec<Vec3>,
) -> Option<Box<dyn Iterator<Item = [Vec3; 3]> + 'a>> {
    if mesh.primitive_topology() != PrimitiveTopology::TriangleList {
        return None;
    }

    let order: Vec<usize> = match mesh.try_indices() {
        Ok(indices) => indices.iter().collect(),
        Err(MeshAccessError::NotFound) => (0..posed.len()).collect(),
        Err(_) => return None,
    };
    if order.iter().any(|&index| index >= posed.len()) {
        return None;
    }

    let each = (0..order.len() / 3)
        .map(move |at| [posed[order[3 * at]], posed[order[3 * at + 1]], posed[order[3 * at + 2]]]);
    Some(Box::new(each))
}

/// A mesh's triangles, or none for a mesh that is not made of them or whose vertices cannot be
/// read.
pub(crate) fn triangles(mesh: &Mesh) -> Option<Box<dyn Iterator<Item = [Vec3; 3]> + '_>> {
    // Asked by the fallible accessors throughout: the others panic on a mesh whose data went to the
    // renderer alone.
    match mesh.try_indices() {
        Ok(_) => {
            let each = mesh.triangles().ok()?.map(|triangle| triangle.vertices);
            Some(Box::new(each))
        }

        // Without indices, a list's every three positions are a triangle; Bevy's own reading of a
        // mesh's triangles asks for indices.
        Err(MeshAccessError::NotFound)
            if mesh.primitive_topology() == PrimitiveTopology::TriangleList =>
        {
            let positions = mesh.try_attribute(Mesh::ATTRIBUTE_POSITION).ok()?.as_float3()?;
            let each = positions.as_chunks::<3>().0.iter().map(|three| three.map(Vec3::from));
            Some(Box::new(each))
        }

        Err(_) => None,
    }
}

/// How far along `direction` from `origin` a ray meets a triangle, in lengths of `direction`, if it
/// meets one of `sides` in front of the origin.
fn crossing(origin: Vec3, direction: Vec3, [a, b, c]: [Vec3; 3], sides: Sides) -> Option<f32> {
    let along = b - a;
    let across = c - a;
    let perpendicular = direction.cross(across);

    // Positive where the ray meets the face its winding makes the front, negative behind it, and
    // zero where it runs along the triangle, or the triangle has no area.
    let facing = along.dot(perpendicular);
    let met = match sides {
        Sides::Front => facing > 0.0,
        Sides::Back => facing < 0.0,
        Sides::Both => facing != 0.0,
    };

    if !met {
        return None;
    }

    let inverse = 1.0 / facing;
    let from_corner = origin - a;
    let u = from_corner.dot(perpendicular) * inverse;
    if !(0.0..=1.0).contains(&u) {
        return None;
    }

    let turned = from_corner.cross(along);
    let v = direction.dot(turned) * inverse;
    if v < 0.0 || u + v > 1.0 {
        return None;
    }

    let t = across.dot(turned) * inverse;
    (t > 0.0).then_some(t)
}

/// A quad skinned to two joints, for tests: its left half held by a joint where it was bound, at
/// the origin, and its right half by one bound a unit up and moved `lift` above that; its entity
/// put a hundred units off along X, where its own transform takes no part. A one-unit square in X
/// and Y, facing +Z.
#[cfg(test)]
pub(crate) fn skinned_quad(world: &mut World, lift: f32) -> Entity {
    use bevy_transform::components::Transform;

    world.init_resource::<Assets<SkinnedMeshInverseBindposes>>();
    let mut quad = crate::primitive::Primitive::Quad.mesh();
    let positions: Vec<[f32; 3]> =
        quad.attribute(Mesh::ATTRIBUTE_POSITION).unwrap().as_float3().unwrap().to_vec();
    let held = positions.iter().map(|at| if at[0] < 0.0 { [0, 0, 0, 0] } else { [1, 0, 0, 0] });
    quad.insert_attribute(
        Mesh::ATTRIBUTE_JOINT_INDEX,
        VertexAttributeValues::Uint16x4(held.collect()),
    );
    quad.insert_attribute(
        Mesh::ATTRIBUTE_JOINT_WEIGHT,
        vec![[1.0f32, 0.0, 0.0, 0.0]; positions.len()],
    );

    let binds = world.resource_mut::<Assets<SkinnedMeshInverseBindposes>>().add(
        SkinnedMeshInverseBindposes::from(vec![
            Mat4::IDENTITY,
            Mat4::from_translation(Vec3::NEG_Y),
        ]),
    );
    let left = world.spawn(GlobalTransform::IDENTITY).id();
    let right = world.spawn(GlobalTransform::from(Transform::from_xyz(0.0, 1.0 + lift, 0.0))).id();
    let mesh = world.resource_mut::<Assets<Mesh>>().add(quad);
    world
        .spawn((
            Mesh3d(mesh),
            GlobalTransform::from(Transform::from_xyz(100.0, 0.0, 0.0)),
            SkinnedMesh { inverse_bindposes: binds, joints: vec![left, right] },
        ))
        .id()
}

#[cfg(test)]
mod tests {
    use bevy_asset::{Handle, RenderAssetUsages};
    use bevy_ecs::entity_disabling::Disabled;
    use bevy_math::Quat;
    use bevy_mesh::Indices;
    use bevy_transform::components::Transform;

    use bevy_pbr::StandardMaterial;

    use super::*;
    use crate::primitive::Primitive;
    use crate::render::EngineCamera;
    use crate::surface::surface;

    /// A world with meshes and materials to hold, and nothing else: no renderer, no camera.
    fn world() -> World {
        let mut world = World::new();
        world.insert_resource(Assets::<Mesh>::default());
        world.insert_resource(Assets::<SurfaceMaterial>::default());
        world
    }

    fn mesh(world: &mut World, mesh: Mesh) -> Handle<Mesh> {
        world.resource_mut::<Assets<Mesh>>().add(mesh)
    }

    /// An entity drawing `primitive` where `transform` puts it, with no material.
    fn put(world: &mut World, primitive: Primitive, transform: Transform) -> Entity {
        let handle = mesh(world, primitive.mesh());
        world.spawn((Mesh3d(handle), GlobalTransform::from(transform))).id()
    }

    /// The same, drawn with a material that culls `cull`.
    fn put_drawn(
        world: &mut World,
        primitive: Primitive,
        transform: Transform,
        cull: Option<Face>,
    ) -> Entity {
        let material = world.resource_mut::<Assets<SurfaceMaterial>>().add(surface(
            StandardMaterial { cull_mode: cull, ..StandardMaterial::default() },
            false,
        ));
        let entity = put(world, primitive, transform);
        world.entity_mut(entity).insert(MeshMaterial3d(material));
        entity
    }

    fn at(x: f32, y: f32, z: f32) -> Transform {
        Transform::from_xyz(x, y, z)
    }

    /// The entities a ray from `origin` along `direction` hits, nearest first.
    fn hit(world: &mut World, origin: Vec3, direction: Vec3) -> Vec<Entity> {
        cast_ray(world, origin, direction).iter().map(|hit| Entity::from_bits(hit.entity)).collect()
    }

    const FORWARD: Vec3 = Vec3::NEG_Z;

    fn near(actual: f32, expected: f32, within: f32) -> bool {
        (actual - expected).abs() <= within
    }

    /// Two cubes one behind the other: both hit, the nearer first, each at its front face.
    #[test]
    fn a_ray_hits_what_it_passes_through_nearest_first() {
        let mut world = world();
        let far = put(&mut world, Primitive::Cube, at(0.0, 0.0, -10.0));
        let close = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));

        let hits = cast_ray(&mut world, Vec3::ZERO, FORWARD);

        assert_eq!(
            hits.iter().map(|hit| Entity::from_bits(hit.entity)).collect::<Vec<_>>(),
            [close, far]
        );
        assert!(near(hits[0].distance, 4.5, 1e-4) && near(hits[1].distance, 9.5, 1e-4), "{hits:?}");
        assert!(Vec3::from(hits[0].point).distance(Vec3::new(0.0, 0.0, -4.5)) < 1e-4, "{hits:?}");
    }

    /// A ray just inside a cube's edge hits it, and one just outside misses; one pointing away from
    /// it, or that starts past it, never does.
    #[test]
    fn a_ray_hits_a_mesh_only_where_it_is() {
        let mut world = world();
        let cube = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));

        assert_eq!(hit(&mut world, Vec3::new(0.49, 0.49, 0.0), FORWARD), [cube]);
        assert!(hit(&mut world, Vec3::new(0.51, 0.0, 0.0), FORWARD).is_empty());
        assert!(hit(&mut world, Vec3::ZERO, Vec3::Z).is_empty(), "behind the origin");
        assert!(hit(&mut world, Vec3::new(0.0, 0.0, -20.0), FORWARD).is_empty(), "past it already");
    }

    /// A mesh is hit where its whole transform draws it: stretched along one axis, and turned so
    /// that the axis it was stretched along faces the ray.
    #[test]
    fn a_turned_and_stretched_mesh_is_hit_where_it_is_drawn() {
        let mut world = world();
        let stretched = put(
            &mut world,
            Primitive::Cube,
            at(0.0, 0.0, -5.0).with_scale(Vec3::new(1.0, 1.0, 4.0)),
        );

        let hits = cast_ray(&mut world, Vec3::ZERO, FORWARD);
        assert_eq!(Entity::from_bits(hits[0].entity), stretched);
        assert!(near(hits[0].distance, 3.0, 1e-4), "{hits:?}");

        let mut world = self::world();
        put(
            &mut world,
            Primitive::Cube,
            at(0.0, 0.0, -5.0)
                .with_scale(Vec3::new(4.0, 1.0, 1.0))
                .with_rotation(Quat::from_rotation_y(core::f32::consts::FRAC_PI_2)),
        );

        let hits = cast_ray(&mut world, Vec3::ZERO, FORWARD);
        assert!(near(hits[0].distance, 3.0, 1e-4), "{hits:?}");
        assert!(
            hit(&mut world, Vec3::new(0.6, 0.0, 0.0), FORWARD).is_empty(),
            "narrow across, once turned"
        );
    }

    /// What can be hit is what is drawn: a one-sided surface from the front only, Bevy's default; a
    /// double-sided one from either side; one that culls its front from behind only; and one drawn
    /// with no material of Bevy's from either side.
    #[test]
    fn only_a_side_that_is_drawn_is_hit() {
        let from_front = (Vec3::new(0.0, 0.0, 5.0), Vec3::NEG_Z);
        let from_behind = (Vec3::new(0.0, 0.0, -5.0), Vec3::Z);

        for (cull, front, behind) in
            [(Some(Face::Back), true, false), (None, true, true), (Some(Face::Front), false, true)]
        {
            let mut world = world();
            put_drawn(&mut world, Primitive::Quad, Transform::IDENTITY, cull);

            assert_eq!(
                !hit(&mut world, from_front.0, from_front.1).is_empty(),
                front,
                "{cull:?} in front"
            );
            assert_eq!(
                !hit(&mut world, from_behind.0, from_behind.1).is_empty(),
                behind,
                "{cull:?} behind"
            );
        }

        let mut world = world();
        put(&mut world, Primitive::Quad, Transform::IDENTITY);
        assert_eq!(hit(&mut world, from_front.0, from_front.1).len(), 1);
        assert_eq!(hit(&mut world, from_behind.0, from_behind.1).len(), 1);
    }

    /// A mirroring transform turns a one-sided surface's winding over, and the renderer draws the
    /// side it drew all the same: that side is what is hit, and the other is passed through. Two
    /// mirrors, one in the other, mirror nothing.
    #[test]
    fn a_mirrored_surface_is_hit_on_the_side_it_shows() {
        let from_front = (Vec3::new(0.0, 0.0, 5.0), Vec3::NEG_Z);
        let from_behind = (Vec3::new(0.0, 0.0, -5.0), Vec3::Z);
        for scale in [Vec3::new(-1.0, 1.0, 1.0), Vec3::NEG_ONE, Vec3::new(-1.0, -1.0, 1.0)] {
            let mut world = world();
            put_drawn(&mut world, Primitive::Quad, Transform::from_scale(scale), Some(Face::Back));

            // Turned to face away by the scale on Z alone.
            let faces_front = scale.z > 0.0;
            assert_eq!(hit(&mut world, from_front.0, from_front.1).len(), usize::from(faces_front));
            assert_eq!(
                hit(&mut world, from_behind.0, from_behind.1).len(),
                usize::from(!faces_front),
                "{scale}"
            );
        }
    }

    /// Nothing is hit that is not drawn: hidden, itself or by an ancestor it inherits from,
    /// disabled, or only on a layer the engine's camera does not see (the editor's own UI's, say).
    /// A mesh on that layer and the scene's is hit, and so is one visible whatever is above it.
    #[test]
    fn what_is_not_drawn_is_not_hit() {
        let mut world = world();
        let hidden = put(&mut world, Primitive::Cube, at(0.0, 0.0, -2.0));
        world.entity_mut(hidden).insert(Visibility::Hidden);
        let parent = world.spawn(Visibility::Hidden).id();
        let inherits = put(&mut world, Primitive::Cube, at(0.0, 0.0, -3.0));
        world.entity_mut(inherits).insert((ChildOf(parent), Visibility::Inherited));
        let disabled = put(&mut world, Primitive::Cube, at(0.0, 0.0, -4.0));
        world.entity_mut(disabled).insert(Disabled);
        let interface = put(&mut world, Primitive::Cube, at(0.0, 0.0, -6.0));
        world.entity_mut(interface).insert(RenderLayers::layer(1));
        let both = put(&mut world, Primitive::Cube, at(0.0, 0.0, -8.0));
        world.entity_mut(both).insert(RenderLayers::from_layers(&[0, 1]));
        let insists = put(&mut world, Primitive::Cube, at(0.0, 0.0, -10.0));
        world.entity_mut(insists).insert((ChildOf(parent), Visibility::Visible));
        let top = put(&mut world, Primitive::Cube, at(0.0, 0.0, -12.0));
        world.entity_mut(top).insert(Visibility::Inherited);

        assert_eq!(hit(&mut world, Vec3::ZERO, FORWARD), [both, insists, top]);

        // An engine camera that sees the second layer alone sees the interface's.
        let camera = world.spawn(RenderLayers::layer(1)).id();
        world.insert_resource(EngineCamera { entity: camera, shown: true });
        assert_eq!(hit(&mut world, Vec3::ZERO, FORWARD), [interface, both]);
    }

    /// A list of triangles with no indices is hit, a mesh of lines is not, and a flat plane is hit
    /// by a ray at a slant, with or without the bounding box Bevy gives it.
    #[test]
    fn a_mesh_is_read_however_its_triangles_are_given() {
        let mut world = world();
        let mut unindexed =
            Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());
        unindexed.insert_attribute(
            Mesh::ATTRIBUTE_POSITION,
            vec![[-1.0, -1.0, 0.0], [1.0, -1.0, 0.0], [0.0, 1.0, 0.0]],
        );
        let handle = mesh(&mut world, unindexed);
        let triangle =
            world.spawn((Mesh3d(handle), GlobalTransform::from(at(0.0, 0.0, -3.0)))).id();

        let mut lines = Mesh::new(PrimitiveTopology::LineList, RenderAssetUsages::default());
        lines.insert_attribute(Mesh::ATTRIBUTE_POSITION, vec![[-1.0, 0.0, 0.0], [1.0, 0.0, 0.0]]);
        lines.insert_indices(Indices::U32(vec![0, 1]));
        let handle = mesh(&mut world, lines);
        world.spawn((Mesh3d(handle), GlobalTransform::from(at(0.0, 0.0, -1.0))));

        assert_eq!(hit(&mut world, Vec3::ZERO, FORWARD), [triangle]);

        // Inside the triangle's box and outside the triangle, past each of its slanting edges.
        assert!(hit(&mut world, Vec3::new(0.9, 0.9, 0.0), FORWARD).is_empty());
        assert!(hit(&mut world, Vec3::new(-0.9, 0.9, 0.0), FORWARD).is_empty());

        let mut world = self::world();
        let plane = put(&mut world, Primitive::Plane, Transform::IDENTITY);
        let slant = Vec3::new(1.0, -1.0, -0.5);
        assert_eq!(hit(&mut world, Vec3::new(0.0, 3.0, 0.0), slant), [plane]);

        let bounds = Primitive::Plane.mesh().get_aabb().unwrap();
        assert_eq!(bounds.half_extents.y, 0.0, "a plane's box has no depth");
        world.entity_mut(plane).insert(bounds);
        assert_eq!(hit(&mut world, Vec3::new(0.0, 3.0, 0.0), slant), [plane]);
    }

    /// A sphere is hit once, at the front of its surface.
    #[test]
    fn a_mesh_is_hit_once_at_its_nearest_face() {
        let mut world = world();
        put(&mut world, Primitive::Sphere, at(0.0, 0.0, -5.0));

        let hits = cast_ray(&mut world, Vec3::ZERO, FORWARD);
        assert_eq!(hits.len(), 1);
        assert!(near(hits[0].distance, 4.5, 0.01), "{hits:?}");
    }

    /// A ray starting inside a mesh drawn from both sides hits it ahead, where it leaves, and not
    /// behind, where it went in.
    #[test]
    fn a_ray_from_inside_a_mesh_hits_it_ahead() {
        let mut world = world();
        put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));

        let hits = cast_ray(&mut world, Vec3::new(0.0, 0.0, -4.8), FORWARD);
        assert_eq!(hits.len(), 1);
        assert!(near(hits[0].distance, 0.7, 1e-4), "{hits:?}");
        assert!(Vec3::from(hits[0].point).distance(Vec3::new(0.0, 0.0, -5.5)) < 1e-4, "{hits:?}");
    }

    /// A ray going nowhere hits nothing: no length, or not a number.
    #[test]
    fn a_ray_going_nowhere_hits_nothing() {
        let mut world = world();
        put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));

        assert!(hit(&mut world, Vec3::ZERO, Vec3::ZERO).is_empty());
        assert!(hit(&mut world, Vec3::new(f32::NAN, 0.0, 0.0), FORWARD).is_empty());
        assert!(hit(&mut world, Vec3::ZERO, Vec3::new(0.0, 0.0, f32::INFINITY)).is_empty());
        assert_eq!(hit(&mut world, Vec3::ZERO, FORWARD).len(), 1);
    }

    /// A row is 24 bytes, as C# lays it out.
    #[test]
    fn a_hit_is_laid_out_as_csharp_reads_it() {
        assert_eq!(core::mem::size_of::<RayHit>(), 24);
        assert_eq!(core::mem::offset_of!(RayHit, distance), 8);
        assert_eq!(core::mem::offset_of!(RayHit, point), 12);
    }

    /// A skinned mesh is hit where its joints have bent it: its right half, lifted two units, where
    /// it is now and not where it was bound; its left half where it was bound; and nowhere near its
    /// own entity, far off along X.
    #[test]
    fn a_skinned_mesh_is_hit_where_its_joints_have_bent_it() {
        let mut world = world();
        let quad = super::skinned_quad(&mut world, 2.0);

        assert_eq!(hit(&mut world, Vec3::new(0.25, 1.5, 5.0), FORWARD), [quad], "where it is now");
        assert!(hit(&mut world, Vec3::new(0.25, 0.0, 5.0), FORWARD).is_empty(), "where it was");
        assert_eq!(hit(&mut world, Vec3::new(-0.25, 0.0, 5.0), FORWARD), [quad], "the left half");
        assert!(hit(&mut world, Vec3::new(100.0, 0.0, 5.0), FORWARD).is_empty(), "its entity");

        let [found] = cast_ray(&mut world, Vec3::new(-0.25, 0.0, 5.0), FORWARD)[..] else {
            panic!("one hit");
        };
        assert!(near(found.distance, 5.0, 1e-4), "{found:?}");

        // Its front where it was before it was bent, culled behind as its material says.
        let material = world.resource_mut::<Assets<SurfaceMaterial>>().add(surface(
            StandardMaterial { cull_mode: Some(Face::Back), ..StandardMaterial::default() },
            false,
        ));
        world.entity_mut(quad).insert(MeshMaterial3d(material));
        assert_eq!(hit(&mut world, Vec3::new(0.25, 1.5, 5.0), FORWARD), [quad], "from in front");
        assert!(hit(&mut world, Vec3::new(0.25, 1.5, -5.0), Vec3::Z).is_empty(), "from behind");
    }

    /// An entity drawing a circle sprite where `transform` puts it.
    fn sprite(world: &mut World, transform: Transform) -> Entity {
        if !world.contains_resource::<Assets<bevy_image::Image>>() {
            world.init_resource::<Assets<bevy_image::Image>>();
        }
        let image = world
            .resource_mut::<Assets<bevy_image::Image>>()
            .add(crate::sprite::Shape::Circle.image());
        crate::sprite::a_unit_a_pixel(world, &image);
        world.spawn((Sprite::from_image(image), GlobalTransform::from(transform))).id()
    }

    /// A sprite is hit where it shows, from either side, and passed through where it does not; and
    /// it is drawn over every mesh, so it comes before them, however far behind them it is.
    #[test]
    fn a_sprite_is_hit_where_it_shows_and_before_every_mesh() {
        let mut world = world();
        let circle = sprite(&mut world, at(0.0, 0.0, -20.0));
        let cube = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));

        let hits = cast_ray(&mut world, Vec3::ZERO, FORWARD);
        assert_eq!(
            hits.iter().map(|hit| Entity::from_bits(hit.entity)).collect::<Vec<_>>(),
            [circle, cube]
        );
        assert!(
            near(hits[0].distance, 20.0, 1e-4) && near(hits[1].distance, 4.5, 1e-4),
            "{hits:?}"
        );
        assert_eq!(hits[0].point, [0.0, 0.0, -20.0]);

        assert_eq!(
            hit(&mut world, Vec3::new(30.0, 0.0, 0.0), FORWARD),
            [circle],
            "beside the cube"
        );
        assert!(
            hit(&mut world, Vec3::new(-60.0, 60.0, 0.0), FORWARD).is_empty(),
            "its clear corner"
        );
        assert_eq!(hit(&mut world, Vec3::new(30.0, 0.0, -40.0), Vec3::Z), [circle], "from behind");
    }

    /// A stand-in drawing a sprite at another frame for the editor is the engine's, and is never
    /// hit: the sprite it stands in for is (`crate::sprite::preview`).
    #[test]
    fn a_stand_in_is_not_hit() {
        let mut world = world();
        let circle = sprite(&mut world, at(0.0, 0.0, -20.0));
        let stand_in = sprite(&mut world, at(0.0, 0.0, -10.0));
        world.entity_mut(stand_in).insert(crate::engine::EngineOwned);

        assert_eq!(hit(&mut world, Vec3::ZERO, FORWARD), [circle]);
    }

    /// A copy of a repeated Parallax 2D layer's sprite is the engine's, and hit as the sprite it is
    /// a copy of (`crate::parallax`).
    #[test]
    fn a_parallax_copy_is_hit_as_its_original() {
        let mut world = world();
        let circle = sprite(&mut world, at(0.0, 0.0, -20.0));
        let copy = sprite(&mut world, at(200.0, 0.0, -20.0));
        world.entity_mut(copy).insert((
            crate::engine::EngineOwned,
            crate::parallax::ParallaxCopy { layer: circle, of: circle },
        ));

        assert_eq!(hit(&mut world, Vec3::new(200.0, 0.0, 0.0), FORWARD), [circle]);
    }

    /// A square of a Tilemap's tiles where `transform` puts the Tilemap: an entity of the engine's
    /// carrying a 2D mesh of two tiles side by side, from (0, 0) to (2, 1), as `crate::tilemap`
    /// makes one.
    fn tiles(world: &mut World, tilemap: Entity, transform: Transform) -> Entity {
        let mut mesh =
            Mesh::new(PrimitiveTopology::TriangleList, bevy_asset::RenderAssetUsages::default());
        mesh.insert_attribute(
            Mesh::ATTRIBUTE_POSITION,
            vec![[0.0f32, 0.0, 0.0], [2.0, 0.0, 0.0], [2.0, 1.0, 0.0], [0.0, 1.0, 0.0]],
        );
        mesh.insert_indices(bevy_mesh::Indices::U32(vec![0, 1, 2, 0, 2, 3]));
        let handle = world.resource_mut::<Assets<Mesh>>().add(mesh);
        world
            .spawn((
                crate::tilemap::TileChunk { tilemap, place: bevy_math::IVec2::ZERO },
                bevy_mesh::Mesh2d(handle),
                GlobalTransform::from(transform),
                crate::engine::EngineOwned,
            ))
            .id()
    }

    /// A Tilemap is hit where it has a tile, as itself rather than its square's entity, once
    /// however many of its squares a ray meets, and among the sprites by its sorting layer and
    /// order: over a sprite of a lower order and under one of a higher; passed through where it has
    /// no tile, and while it is hidden.
    #[test]
    fn a_tilemap_is_hit_where_it_has_a_tile_among_the_sprites() {
        use crate::sprite::SortingOrder;

        let mut world = world();
        let tilemap = world.spawn(GlobalTransform::from(at(0.0, 0.0, -10.0))).id();
        let square = tiles(&mut world, tilemap, at(0.0, 0.0, -10.0));
        let circle = sprite(&mut world, at(0.0, 0.0, -10.0));
        world.entity_mut(square).insert(SortingOrder { layer: 0, order: 1 });

        let on_a_tile = Vec3::new(0.5, 0.5, 0.0);
        let hits = cast_ray(&mut world, on_a_tile, FORWARD);
        assert_eq!(
            hits.iter().map(|hit| Entity::from_bits(hit.entity)).collect::<Vec<_>>(),
            [tilemap, circle],
            "a higher order over"
        );
        assert!(near(hits[0].distance, 10.0, 1e-4), "{hits:?}");
        assert_eq!(hits[0].point, [0.5, 0.5, -10.0]);

        world.entity_mut(circle).insert(SortingOrder { layer: 0, order: 2 });
        assert_eq!(hit(&mut world, on_a_tile, FORWARD), [circle, tilemap], "a lower order under");

        let again = tiles(&mut world, tilemap, at(0.0, 0.0, -10.0));
        world.entity_mut(again).insert(SortingOrder { layer: 0, order: 1 });
        assert_eq!(hit(&mut world, on_a_tile, FORWARD), [circle, tilemap], "once");

        assert_eq!(hit(&mut world, Vec3::new(3.5, 0.5, 0.0), FORWARD), [circle], "no tile there");

        world.entity_mut(tilemap).insert(Visibility::Hidden);
        assert_eq!(hit(&mut world, on_a_tile, FORWARD), [circle], "hidden");
    }

    /// A sprite on a later sorting layer is drawn over one on an earlier, and comes first however
    /// far behind it; on one layer, the lower order comes after.
    #[test]
    fn a_sprite_on_a_later_layer_comes_first() {
        use crate::sprite::{SortAxis, SortingLayer, SortingLayers, SortingOrder};

        let mut world = world();
        let near = sprite(&mut world, at(0.0, 0.0, -20.0));
        let far = sprite(&mut world, at(0.0, 0.0, -30.0));
        let named = |id: u32, name: &str| SortingLayer { id, name: name.to_owned() };
        world.insert_resource(
            SortingLayers::new(vec![named(0, "Default"), named(4, "Front")], SortAxis::Z).unwrap(),
        );
        world.entity_mut(far).insert(SortingOrder { layer: 4, order: 0 });
        assert_eq!(hit(&mut world, Vec3::ZERO, FORWARD), [far, near], "Front over Default");

        world.entity_mut(far).insert(SortingOrder::default());
        world.entity_mut(near).insert(SortingOrder { layer: 0, order: -1 });
        assert_eq!(hit(&mut world, Vec3::ZERO, FORWARD), [far, near], "a lower order under");
    }

    /// A sprite comes where its sorting group puts it: in a group of a higher order, it comes first
    /// whatever its own order and however far behind.
    #[test]
    fn a_sprite_comes_where_its_sorting_group_puts_it() {
        use crate::sprite::{SortingGroup, SortingOrder};

        let mut world = world();
        let near = sprite(&mut world, at(0.0, 0.0, -20.0));
        let far = sprite(&mut world, at(0.0, 0.0, -30.0));
        let over = world
            .spawn((
                SortingGroup { order: 1, ..SortingGroup::default() },
                GlobalTransform::default(),
            ))
            .id();
        world.entity_mut(far).insert((ChildOf(over), SortingOrder { layer: 0, order: -5 }));
        assert_eq!(hit(&mut world, Vec3::ZERO, FORWARD), [far, near]);
    }

    /// Of two sprites, the one further along `+Z` is drawn over the other, and comes first, from
    /// whichever side; at one Z, the nearer. What a click cannot hit, a sprite cannot either.
    #[test]
    fn of_two_sprites_the_one_drawn_over_comes_first() {
        let mut world = world();
        let back = sprite(&mut world, at(0.0, 0.0, -30.0));
        let front = sprite(&mut world, at(0.0, 0.0, -20.0));

        assert_eq!(hit(&mut world, Vec3::ZERO, FORWARD), [front, back]);
        assert_eq!(
            hit(&mut world, Vec3::new(0.0, 0.0, -50.0), Vec3::Z),
            [front, back],
            "from behind"
        );

        let level =
            sprite(&mut world, at(10.0, 0.0, -20.0).with_rotation(Quat::from_rotation_y(0.3)));
        // Turned, it is met at 18.9 along this ray, and the one facing ahead at 20.6.
        let toward = Vec3::new(5.0, 0.0, -20.0);
        assert_eq!(
            hit(&mut world, Vec3::ZERO, toward),
            [level, front, back],
            "at one Z, the nearer first"
        );

        world.entity_mut(front).insert(Visibility::Hidden);
        world.entity_mut(back).insert(RenderLayers::layer(1));
        world.entity_mut(level).insert(Disabled);
        assert!(hit(&mut world, Vec3::ZERO, FORWARD).is_empty());
    }
}
