//! The Scene panel's grid on a terrain's ground: the editor's lines (`crate::scene_grid`) where
//! they cross the ground, which would otherwise stand in front of them, as they lie at height zero.
//!
//! # Twins of its patches
//!
//! Each patch a terrain is drawn as has a twin ([`TerrainGridPatch`]): the same patch of the same
//! grid, its points placed on the ground on the GPU as the patch's are (`shaders/terrain_grid.wesl`,
//! through `placed`), drawn with [`TerrainGridMaterial`], which draws nothing of the ground but the
//! editor's lines, as far apart, as gray and fading out as far as the editor's grid draws them. The
//! twins are on the grid's render layer, which the engine's camera sees and no other, made the
//! first time the grid is shown on the ground and hidden with it, or while it stands upright for
//! the 2D view. A game never shows the grid, so it has none.
//!
//! Each is a [`TerrainPatch`] of its terrain too, so picking and the Scene panel's rectangle skip
//! it as they skip the patches, and it is taken away with them.
//!
//! # On the ground, and not twice
//!
//! Drawn after the ground, over the picture of it it reads, as the editor's grid is (see
//! [`crate::scene_grid`]), its depth nudged toward the camera by the pipeline's bias, as it lies on
//! the very triangles the patch draws. Where the ground lies on the
//! grid's plane, within the lift the editor's grid has off it, that grid is seen over the ground,
//! so the twin draws nothing there: a flat terrain's lines are the editor's, not two of them.

use bevy_app::{App, Plugin};
use bevy_asset::{Asset, Assets, Handle};
use bevy_camera::primitives::Aabb;
use bevy_camera::visibility::{NoAutoAabb, RenderLayers, Visibility};
use bevy_ecs::prelude::*;
use bevy_ecs::system::SystemParam;
use bevy_image::Image;
use bevy_light::{NotShadowCaster, NotShadowReceiver};
use bevy_material::AlphaMode;
use bevy_math::Vec4;
use bevy_mesh::{Mesh3d, MeshTag, MeshVertexBufferLayoutRef};
use bevy_pbr::wireframe::NoWireframe;
use bevy_pbr::{Material, MaterialPipeline, MaterialPipelineKey, MeshMaterial3d};
use bevy_platform::collections::HashMap;
use bevy_reflect::TypePath;
use bevy_render::render_resource::{
    AsBindGroup, RenderPipelineDescriptor, ShaderType, SpecializedMeshPipelineError,
};
use bevy_shader::{Shader, ShaderRef};
use bevy_transform::components::{GlobalTransform, Transform};

use super::TerrainPatch;
use super::draw::{DrawnTerrains, GRID, TerrainMaterial, TerrainUniform};
use crate::engine::EngineOwned;
use crate::scene_grid::{SCENE_GRID_LAYER, SceneGrid, SceneGridLines};

/// Both stages drawing a terrain's grid.
const GRID_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("282a3bc7-4d94-41dc-9873-598a2130714c");

pub(crate) const GRID_SOURCE: &str = include_str!("shaders/terrain_grid.wesl");

/// How far toward the camera the grid's depth is nudged, in the depth buffer's smallest steps, and
/// how much more for each pixel the ground's depth changes across, as a slanted ground's does.
const DEPTH_BIAS: i32 = 4;
const SLOPE_BIAS: f32 = 1.0;

/// The editor's grid as a terrain's grid draws it (`Grid` in `shaders/terrain_grid.wesl`).
#[derive(Clone, Copy, Debug, Default, PartialEq, ShaderType)]
pub struct GridUniform {
    /// The middle of the editor's grid, lifted off its plane as its lines are, and how far apart
    /// its lines are, in units.
    pub middle: Vec4,
    /// Its lines' gray, how much of it shows of a line and of every tenth, and how far from its
    /// middle they reach, in units (`crate::scene_grid::shade`).
    pub shade: Vec4,
}

/// How a terrain's grid is drawn: the terrain's numbers and heights, read as its patches read them,
/// and the editor's grid. See the module's notes.
#[derive(Asset, AsBindGroup, TypePath, Clone, Debug)]
pub struct TerrainGridMaterial {
    /// The terrain's numbers, as its own material holds them.
    #[uniform(0)]
    pub ground: TerrainUniform,
    /// Its heights, as its own material reads them.
    #[texture(1, sample_type = "u_int")]
    pub heights: Handle<Image>,
    /// The editor's grid. Past the bindings the terrain's own module declares
    /// (`shaders/terrain.wesl`), which the grid's shader imports.
    #[uniform(10)]
    pub grid: GridUniform,
}

impl Material for TerrainGridMaterial {
    fn vertex_shader() -> ShaderRef {
        ShaderRef::Handle(GRID_SHADER)
    }

    fn fragment_shader() -> ShaderRef {
        ShaderRef::Handle(GRID_SHADER)
    }

    fn alpha_mode(&self) -> AlphaMode {
        AlphaMode::Blend
    }

    /// Its lines are dark over bright ground, as the editor's grid's are.
    fn reads_view_transmission_texture(&self) -> bool {
        true
    }

    /// Lines over the ground are no surface: nothing of them is in the depth or the shadows.
    fn enable_prepass() -> bool {
        false
    }

    fn enable_shadows() -> bool {
        false
    }

    fn specialize(
        _: &MaterialPipeline,
        descriptor: &mut RenderPipelineDescriptor,
        _: &MeshVertexBufferLayoutRef,
        _: MaterialPipelineKey<Self>,
    ) -> Result<(), SpecializedMeshPipelineError> {
        if let Some(depth) = descriptor.depth_stencil.as_mut() {
            depth.bias.constant = DEPTH_BIAS;
            depth.bias.slope_scale = SLOPE_BIAS;
        }
        Ok(())
    }
}

/// Marks a twin of a terrain's patch, drawing the editor's grid on its ground.
#[derive(Component, Clone, Copy, Debug, Default)]
pub struct TerrainGridPatch;

/// What the engine keeps of each terrain's grid, by the terrain's entity.
#[derive(Resource, Default)]
pub(crate) struct TerrainGrids(HashMap<Entity, Gridded>);

/// A terrain's grid: its material, and its twins, the first of each patch's in the order the
/// terrain keeps its patches.
struct Gridded {
    material: Handle<TerrainGridMaterial>,
    twins: Vec<Entity>,
}

/// Gives a drawn editor's world the grid's material and its shader.
pub(super) fn install(app: &mut App) {
    if !app.is_plugin_added::<bevy_pbr::MaterialPlugin<TerrainGridMaterial>>() {
        app.add_plugins(bevy_pbr::MaterialPlugin::<TerrainGridMaterial>::default());
    }
    app.add_plugins(GridAssets);
}

/// Puts the grid's shader where its material finds it, last, as the terrain's own are put
/// (`super::draw`, `TerrainAssets`).
struct GridAssets;

impl Plugin for GridAssets {
    fn build(&self, _: &mut App) {}

    fn finish(&self, app: &mut App) {
        if let Some(mut shaders) = app.world_mut().get_resource_mut::<Assets<Shader>>() {
            shaders
                .insert(
                    GRID_SHADER.id(),
                    Shader::from_wesl(GRID_SOURCE, "embedded://abyss_core/terrain_grid.wesl"),
                )
                .ok();
        }
    }
}

/// A patch as its twin follows it.
type Followed = (
    &'static MeshTag,
    &'static Aabb,
    &'static Transform,
    &'static GlobalTransform,
    &'static Visibility,
);

/// A twin as it follows its patch.
type Following = (
    &'static mut MeshTag,
    &'static mut Aabb,
    &'static mut Transform,
    &'static mut GlobalTransform,
    &'static mut Visibility,
);

/// Where the editor's grid is: on the ground, its lines as [`crate::scene_grid::follow`] puts them.
#[derive(SystemParam)]
pub(super) struct EditorGrid<'w, 's> {
    grid: Option<Res<'w, SceneGrid>>,
    lines: Query<'w, 's, &'static Transform, (With<SceneGridLines>, Without<TerrainGridPatch>)>,
}

impl EditorGrid<'_, '_> {
    /// Where its lines are while it is on the ground; none while hidden, upright, or never made.
    fn on_ground(&self) -> Option<&Transform> {
        self.grid.as_deref().and_then(SceneGrid::on_ground).and_then(|at| self.lines.get(at).ok())
    }
}

/// The terrains' own materials, which their grids' copy, and the grids'.
#[derive(SystemParam)]
pub(super) struct GridMaterials<'w> {
    terrains: Option<Res<'w, Assets<TerrainMaterial>>>,
    grids: Option<ResMut<'w, Assets<TerrainGridMaterial>>>,
}

/// Keeps each drawn terrain's grid, once its patches are kept (`super::draw::drawing`), while the
/// editor's grid is on the ground: its material holding the terrain's numbers and heights and where
/// the editor's grid is, and a twin of each patch, the patch's own, where it is and seen as it is.
/// Hides them all while the grid is not on the ground, and forgets those of terrains no longer
/// drawn, whose twins go with their patches.
pub(super) fn draw_grids(
    mut commands: Commands,
    editor: EditorGrid,
    drawn: Res<DrawnTerrains>,
    materials: GridMaterials,
    mut grids: ResMut<TerrainGrids>,
    patches: Query<Followed, (With<TerrainPatch>, Without<TerrainGridPatch>)>,
    mut twins: Query<Following, With<TerrainGridPatch>>,
) {
    let terrains: Vec<_> = drawn.each().collect();
    grids.0.retain(|terrain, gridded| {
        let kept = terrains.iter().any(|(drawn, ..)| drawn == terrain);
        if !kept {
            for twin in &gridded.twins {
                commands.entity(*twin).try_despawn();
            }
        }
        kept
    });

    let GridMaterials { terrains: terrain_materials, grids: materials } = materials;
    let (Some(placed), Some(terrain_materials), Some(mut materials)) =
        (editor.on_ground(), terrain_materials, materials)
    else {
        for twin in grids.0.values().flat_map(|gridded| &gridded.twins) {
            if let Ok((.., mut visibility)) = twins.get_mut(*twin) {
                visibility.set_if_neq(Visibility::Hidden);
            }
        }
        return;
    };

    // The editor's lines are a unit apart in its mesh, which it scales by their spacing.
    let step = placed.scale.x;
    let uniform = GridUniform {
        middle: placed.translation.extend(step),
        shade: crate::scene_grid::shade(step),
    };
    for (terrain, material, patches_of) in terrains {
        let Some(own) = terrain_materials.get(material) else {
            continue;
        };
        let gridded = grids.0.entry(terrain).or_insert_with(|| Gridded {
            material: materials.add(TerrainGridMaterial {
                ground: own.ground,
                heights: own.heights.clone(),
                grid: uniform,
            }),
            twins: Vec::new(),
        });
        // Changed only where it differs, as the renderer prepares a material again each time it is.
        let stale = materials.get(&gridded.material).is_some_and(|kept| {
            kept.ground != own.ground || kept.heights != own.heights || kept.grid != uniform
        });
        if stale && let Some(mut kept) = materials.get_mut(&gridded.material) {
            kept.ground = own.ground;
            kept.heights = own.heights.clone();
            kept.grid = uniform;
        }

        for (index, patch) in patches_of.iter().enumerate() {
            // A patch is there by now, made the frame before or by drawing before this, whose
            // commands are applied first; were one not, the twins after it would not follow theirs.
            let Ok((tag, bounds, transform, global, visibility)) = patches.get(*patch) else {
                break;
            };
            let Some(&twin) = gridded.twins.get(index) else {
                let made = commands
                    .spawn((
                        (
                            TerrainPatch { terrain },
                            TerrainGridPatch,
                            Mesh3d(GRID),
                            MeshMaterial3d(gridded.material.clone()),
                            tag.clone(),
                            *bounds,
                            *transform,
                            *global,
                            *visibility,
                        ),
                        RenderLayers::layer(SCENE_GRID_LAYER),
                        NotShadowCaster,
                        NotShadowReceiver,
                        NoWireframe,
                        NoAutoAabb,
                        EngineOwned,
                        Name::new("Terrain Grid"),
                    ))
                    .id();
                gridded.twins.push(made);
                continue;
            };
            if let Ok((
                mut kept_tag,
                mut kept_bounds,
                mut kept_transform,
                mut kept_global,
                mut seen,
            )) = twins.get_mut(twin)
            {
                kept_tag.set_if_neq(tag.clone());
                kept_bounds.set_if_neq(*bounds);
                kept_transform.set_if_neq(*transform);
                kept_global.set_if_neq(*global);
                seen.set_if_neq(*visibility);
            }
        }
        for twin in gridded.twins.iter().skip(patches_of.len()) {
            if let Ok((.., mut visibility)) = twins.get_mut(*twin) {
                visibility.set_if_neq(Visibility::Hidden);
            }
        }
    }
}
