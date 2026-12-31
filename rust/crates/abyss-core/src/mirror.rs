//! A mesh whose transform mirrors it, drawn from the side it shows.
//!
//! # Inside out, unless the culling turns
//!
//! A transform mirrors what it draws where its determinant is negative: a negative scale on one
//! axis, or on all three. Mirroring turns each triangle's winding over, so a mesh's outside, wound
//! counter-clockwise as the screen sees it, is wound clockwise once mirrored. The GPU tells a front
//! face from a back face by that winding (counter-clockwise, wgpu's default, which no Bevy 0.20.1
//! pipeline overrides), so a mirrored mesh whose material culls back faces shows its inside. Bevy's
//! renderer does not turn the culling for it: the determinant's sign reaches only the shader
//! (bevy_pbr 0.20.1, `src/render/mesh.rs:788-789`), which lights the side that shows as its front
//! (`src/render/pbr_functions.wesl:139-141`). Bevy's glTF loader gives a node whose world transform
//! mirrors it a copy of its material culling the other face (bevy_gltf 0.20.1,
//! `src/loader/mod.rs:1445-1451` and `:1549`); a model's prefab, and anything scaled negatively in
//! the editor or by a script, has no such copy.
//!
//! # A copy the renderer alone has
//!
//! The copy is made in the render world, where the material is drawn, and nowhere else. In the
//! world the entity keeps the material it names, so the Inspector shows that material, an edit
//! changes it, a clip animates it and a scene saves it, with no copy to keep in step. Each frame:
//!
//! - [`follow`] notes, in the world, which meshes their transforms mirror, and marks the material
//!   of a mesh that starts or stops being mirrored changed: what has Bevy take the mesh's material
//!   and its pipeline again (bevy_pbr 0.20.1, `src/material.rs:735-748`, `:750-773` and
//!   `:912-925`).
//! - [`copy`] then gives, in the render world, each material a mirrored mesh is drawn with a copy
//!   with its culling turned, put among the materials Bevy extracted that frame (bevy_render
//!   0.20.1, `src/erased_render_asset.rs:162-180`); made again whenever the material is, and let go
//!   when no mirrored mesh is drawn with it. And it has each mirrored mesh drawn with the copy
//!   (`RenderMaterialInstances`, bevy_pbr 0.20.1, `src/material.rs:648-658`).
//!
//! A [`SurfaceMaterial`]'s copy culls the other face; a [`ShaderMaterial`]'s is marked
//! [`ShaderMaterial::mirrored`], which [`crate::shading`] culls the other face of. A double-sided
//! material culls neither, and neither does its copy. What the engine draws with materials of its
//! own - a panel's surface, particles, a Terrain - is drawn as it was.

use core::marker::PhantomData;

use bevy_asset::{Asset, AssetId, Assets};
use bevy_ecs::change_detection::DetectChangesMut as _;
use bevy_ecs::entity::{Entity, EntityHashSet};
use bevy_ecs::lifecycle::RemovedComponents;
use bevy_ecs::prelude::{Res, ResMut, Resource};
use bevy_ecs::query::{Added, Changed, Or, With};
use bevy_ecs::schedule::IntoScheduleConfigs as _;
use bevy_ecs::system::{Local, Query};
use bevy_mesh::Mesh3d;
use bevy_pbr::{Material, MeshMaterial3d, RenderMaterialInstances, StandardMaterial};
use bevy_platform::collections::{HashMap, HashSet};
use bevy_render::Extract;
use bevy_render::erased_render_asset::ExtractedAssets;
use bevy_render::render_resource::Face;
use bevy_render::sync_world::MainEntity;
use bevy_transform::components::GlobalTransform;

use crate::shading::ShaderMaterial;
use crate::surface::SurfaceMaterial;

/// Whether `transform` mirrors what it draws: turns it inside out, as a negative scale on one axis
/// or on all three does.
pub(crate) fn mirrors(transform: &GlobalTransform) -> bool {
    transform.affine().matrix3.determinant() < 0.0
}

/// The face culled in place of `face` on a mirrored mesh: the other one, and none for none.
pub(crate) fn turned(face: Option<Face>) -> Option<Face> {
    match face {
        Some(Face::Back) => Some(Face::Front),
        Some(Face::Front) => Some(Face::Back),
        None => None,
    }
}

/// A material a mirrored mesh is drawn with a copy of; see the module docs.
pub(crate) trait Mirrorable:
    Material<Data: PartialEq + Eq + core::hash::Hash + Clone>
{
    /// The copy a mirrored mesh is drawn with: culling the face this culls the other of.
    fn mirrored(&self) -> Self;
}

impl Mirrorable for SurfaceMaterial {
    fn mirrored(&self) -> Self {
        let base = StandardMaterial { cull_mode: turned(self.base.cull_mode), ..self.base.clone() };
        Self { base, extension: self.extension }
    }
}

impl Mirrorable for ShaderMaterial {
    fn mirrored(&self) -> Self {
        Self { mirrored: !self.mirrored, ..self.clone() }
    }
}

/// The meshes drawn with a material of type `M` whose transforms mirror them, as [`follow`] last
/// found them.
#[derive(Resource)]
pub(crate) struct Mirrored<M> {
    entities: EntityHashSet,
    material: PhantomData<fn() -> M>,
}

impl<M> Default for Mirrored<M> {
    fn default() -> Self {
        Self { entities: EntityHashSet::default(), material: PhantomData }
    }
}

/// The copies [`copy`] made of materials of type `M`, by the material each is a copy of.
#[derive(Resource)]
struct Copies<M: Asset> {
    of: HashMap<AssetId<M>, AssetId<M>>,
    /// How many it has made: what tells the next one's id from every other's.
    made: u64,
}

impl<M: Asset> Default for Copies<M> {
    fn default() -> Self {
        Self { of: HashMap::default(), made: 0 }
    }
}

/// What a copy's id starts with, so no id a game or Bevy gives a material is a copy's.
const COPY_IDS: u64 = 0x6d69_7272_6f72_6564;

/// Has each mesh drawn with a [`SurfaceMaterial`] or a [`ShaderMaterial`] that its transform
/// mirrors drawn from the side it shows; see the module docs.
pub fn install_rendering(app: &mut bevy_app::App) {
    mirror::<SurfaceMaterial>(app);
    mirror::<ShaderMaterial>(app);
}

fn mirror<M: Mirrorable>(app: &mut bevy_app::App) {
    app.init_resource::<Mirrored<M>>().add_systems(
        bevy_app::PostUpdate,
        follow::<M>
            .after(bevy_transform::TransformSystems::Propagate)
            .before(bevy_mesh::mark_3d_meshes_as_changed_if_their_assets_changed),
    );

    if let Some(render_app) = app.get_sub_app_mut(bevy_render::RenderApp) {
        render_app.init_resource::<Copies<M>>().add_systems(
            bevy_render::ExtractSchedule,
            copy::<M>
                .after(bevy_render::erased_render_asset::AssetExtractionSystems)
                .after(bevy_pbr::MaterialExtractionSystems)
                .before(bevy_pbr::MeshExtractionSystems),
        );
    }
}

/// Notes which meshes drawn with a material of type `M` their transforms mirror, and marks the
/// material of each that starts or stops being mirrored changed.
///
/// After transforms are propagated, so a transform is where it is drawn this frame; before Bevy
/// looks for meshes whose materials changed, which is what the mark is for. Only a mesh whose
/// transform changed is looked at again, or one just given its mesh or its material.
#[allow(clippy::type_complexity)]
fn follow<M: Material>(
    mut mirrored: ResMut<Mirrored<M>>,
    mut meshes: Query<
        (Entity, &GlobalTransform, &mut MeshMaterial3d<M>),
        (With<Mesh3d>, Or<(Changed<GlobalTransform>, Added<MeshMaterial3d<M>>, Added<Mesh3d>)>),
    >,
    mut lost_materials: RemovedComponents<MeshMaterial3d<M>>,
    mut lost_meshes: RemovedComponents<Mesh3d>,
) {
    // Before the meshes: one that lost its mesh and was given it again since is looked at below.
    for entity in lost_materials.read().chain(lost_meshes.read()) {
        mirrored.entities.remove(&entity);
    }

    for (entity, transform, mut material) in &mut meshes {
        let now = mirrors(transform);
        if now != mirrored.entities.contains(&entity) {
            if now {
                mirrored.entities.insert(entity);
            } else {
                mirrored.entities.remove(&entity);
            }
            material.set_changed();
        }
    }
}

/// Gives each material of type `M` a mirrored mesh is drawn with its copy among the materials Bevy
/// extracted this frame, makes it again where Bevy extracted the material again, lets go of each
/// no mirrored mesh needs, and has each mirrored mesh drawn with its material's copy.
///
/// After Bevy has extracted the frame's materials, which it clears the list of first, and noted
/// which material each mesh is drawn with; before it extracts the meshes, which a renderer building
/// them on the CPU reads the material of then (bevy_pbr 0.20.1, `src/render/mesh.rs:1871`).
#[allow(clippy::too_many_arguments)]
fn copy<M: Mirrorable>(
    mirrored: Extract<Res<Mirrored<M>>>,
    meshes: Extract<Query<&MeshMaterial3d<M>>>,
    materials: Extract<Res<Assets<M>>>,
    mut copies: ResMut<Copies<M>>,
    mut extracted: ResMut<ExtractedAssets<MeshMaterial3d<M>>>,
    mut instances: ResMut<RenderMaterialInstances>,
    mut drawn: Local<Vec<(Entity, AssetId<M>)>>,
    mut wanted: Local<HashSet<AssetId<M>>>,
) {
    drawn.clear();
    drawn.extend(
        mirrored
            .entities
            .iter()
            .filter_map(|&entity| meshes.get(entity).ok().map(|material| (entity, material.id()))),
    );
    wanted.clear();
    wanted.extend(drawn.iter().map(|&(_, material)| material));

    let copies = &mut *copies;
    let extracted = &mut *extracted;

    // A material no mirrored mesh is drawn with any more, or that is gone, has its copy go too.
    copies.of.retain(|original, copy| {
        let kept = wanted.contains(original) && !extracted.removed.contains(original);
        if !kept {
            extracted.removed.insert(*copy);
        }
        kept
    });

    // Made again from what Bevy extracted, where it extracted a material again: changed, or its
    // GPU's resources made again after the device was lost, which drops the copies' too.
    let mut made: Vec<(AssetId<M>, M, bool)> = extracted
        .extracted
        .iter()
        .filter_map(|(original, material)| {
            let copy = copies.of.get(original)?;
            Some((*copy, material.mirrored(), extracted.modified.contains(original)))
        })
        .collect();

    // Made for the first time from the material as the world has it; one not there yet, still
    // loading, is made on a later frame.
    for &original in wanted.iter() {
        if copies.of.contains_key(&original) {
            continue;
        }
        let Some(material) = materials.get(original) else {
            continue;
        };
        copies.made += 1;
        let copy =
            AssetId::Uuid { uuid: bevy_asset::uuid::Uuid::from_u64_pair(COPY_IDS, copies.made) };
        copies.of.insert(original, copy);
        made.push((copy, material.mirrored(), false));
    }

    for (copy, material, modified) in made {
        extracted.added.insert(copy);
        if modified {
            extracted.modified.insert(copy);
        }
        extracted.extracted.push((copy, material));
    }

    // Only the entry Bevy made for the material the mesh names: one already the copy's stays.
    for &(entity, original) in drawn.iter() {
        let (Some(copy), Some(instance)) =
            (copies.of.get(&original), instances.instances.get_mut(&MainEntity::from(entity)))
        else {
            continue;
        };
        if instance.asset_id == original.untyped() {
            instance.asset_id = copy.untyped();
        }
    }
}

#[cfg(test)]
mod pictures;
#[cfg(test)]
mod tests;
