//! The editor's Scene panel grid: lines across the ground a unit apart, every tenth stronger,
//! fading out with distance, hidden by whatever stands on the ground.
//!
//! # In the world, seen only by the Scene panel's camera
//!
//! Drawn over the panel's image, like its handles and markers, it would show through what stands
//! on it. So it is a mesh of lines, a `LineList`, in the world: depth-tested like anything else,
//! unlit, blended, on its own render layer ([`SCENE_GRID_LAYER`]) that the engine's camera (the
//! Scene panel's) sees beside the scene's, and no game camera does. It is created the first time
//! an editor asks for it ([`set_scene_grid`]), so a game never has one; it casts no shadow and
//! draws no wireframe, and picking and rectangle selection skip it, as a mesh without triangles.
//!
//! # Under the camera, at the camera's scale
//!
//! One mesh, a hundred units of lines each way from its position, each line in segments that fade
//! toward its ends ([`grid_mesh`]), built once. Each frame [`follow`] moves it under the camera,
//! snapped to its stronger lines' spacing so every line stays on the world's units, and scaled by
//! the camera's distance from the ground: lines a tenth apart close to it, then one, ten and a
//! hundred units (see [`spacing`]). On the ground, the XZ plane, or upright on the XY plane in the
//! panel's 2D view.
//!
//! # On a terrain
//!
//! A terrain's hills stand in front of the lines at height zero, so on the ground each terrain
//! draws the lines itself where they cross it, at the grid's spacing, gray and fading as it does
//! (`crate::terrain::grid`), from [`SceneGrid::on_ground`] and [`shade`].
//!
//! # Seen on bright ground
//!
//! A gray line shows on the dark sky and on dark ground, but on sunlit ground about as bright as
//! itself it is lost. So a line is drawn over what is behind it: dark where that is bright, gray
//! where it is dark (`scene_grid/grid_lines.wesl`, which a terrain's grid draws with too). What is
//! behind is the picture of the opaque surfaces and the sky, which Bevy copies for a material that
//! reads it ([`SceneGridMaterial`]), drawing such materials after the opaque ones and before the
//! blended ones (bevy_pbr 0.20.1, `src/material.rs:1744-1750`, `src/transmission/node.rs:69-81`): the
//! engine's camera is given [`ScreenSpaceTransmission`] with the grid, the copy being made in the
//! frames where something reads it, so while the grid is shown, once a frame.

use bevy_app::{App, Plugin};
use bevy_asset::{Asset, Assets, Handle, RenderAssetUsages};
use bevy_camera::Projection;
use bevy_camera::visibility::{NoFrustumCulling, RenderLayers, Visibility};
use bevy_color::{ColorToComponents, LinearRgba};
use bevy_ecs::prelude::*;
use bevy_light::{NotShadowCaster, NotShadowReceiver};
use bevy_material::AlphaMode;
use bevy_math::{Quat, Vec3, Vec4};
use bevy_mesh::{Mesh, Mesh3d, MeshVertexBufferLayoutRef, PrimitiveTopology};
use bevy_pbr::wireframe::NoWireframe;
use bevy_pbr::{
    Material, MaterialPipeline, MaterialPipelineKey, MeshMaterial3d, ScreenSpaceTransmission,
};
use bevy_reflect::TypePath;
use bevy_render::render_resource::{
    AsBindGroup, RenderPipelineDescriptor, SpecializedMeshPipelineError,
};
use bevy_shader::{Shader, ShaderRef};
use bevy_transform::components::Transform;

use crate::engine::EngineOwned;
use crate::render::EngineCamera;

/// The render layer the grid is on, which the engine's camera sees and no other; see
/// [`crate::render_layers::SCENE_GRID`].
pub const SCENE_GRID_LAYER: usize = crate::render_layers::SCENE_GRID;

/// How many lines out from the middle the mesh reaches each way, at its spacing.
const REACH: i32 = 100;

/// How many pieces a line is drawn in, for its color to fade toward its ends.
const PIECES: i32 = 40;

/// How far the grid is lifted off its plane toward the camera, in its spacings: over a surface
/// lying on the plane, as the ground at zero does, rather than through it. Not a depth bias, which
/// the GPU refuses for lines ("Depth bias is not compatible with non-triangle topology", wgpu).
const LIFT: f32 = 0.002;

/// The lines' gray, and how much of it shows of a line and of every tenth, at the middle.
const GRAY: f32 = 0.55;
const FAINT: f32 = 0.22;
const STRONG: f32 = 0.45;

/// The module drawing a line of the grid over what is behind it, `abyss_core::grid_lines`, which the
/// grid's stages and a terrain's grid's import.
const LINES_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("070c17f9-5c19-4b4f-8bb8-705867a45892");

pub(crate) const LINES_SOURCE: &str = include_str!("scene_grid/grid_lines.wesl");

/// Both stages drawing the grid.
const GRID_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("f1d594e3-a66f-4188-84cc-dc365a68b6cc");

pub(crate) const GRID_SOURCE: &str = include_str!("scene_grid/scene_grid.wesl");

/// How the grid's lines are drawn: unlit, blended, each over what is behind it; see the module's
/// notes. Its gray and how much of it shows are the mesh's colors ([`grid_mesh`]).
#[derive(Asset, AsBindGroup, TypePath, Clone, Debug, Default)]
pub struct SceneGridMaterial {}

impl Material for SceneGridMaterial {
    fn vertex_shader() -> ShaderRef {
        ShaderRef::Handle(GRID_SHADER)
    }

    fn fragment_shader() -> ShaderRef {
        ShaderRef::Handle(GRID_SHADER)
    }

    fn alpha_mode(&self) -> AlphaMode {
        AlphaMode::Blend
    }

    /// The picture behind its lines, for them to be seen on bright ground.
    fn reads_view_transmission_texture(&self) -> bool {
        true
    }

    /// Lines are no surface: nothing of them is in the depth or the shadows.
    fn enable_prepass() -> bool {
        false
    }

    fn enable_shadows() -> bool {
        false
    }

    fn specialize(
        _: &MaterialPipeline,
        descriptor: &mut RenderPipelineDescriptor,
        layout: &MeshVertexBufferLayoutRef,
        _: MaterialPipelineKey<Self>,
    ) -> Result<(), SpecializedMeshPipelineError> {
        let vertex = layout.0.get_layout(&[
            Mesh::ATTRIBUTE_POSITION.at_shader_location(0),
            Mesh::ATTRIBUTE_COLOR.at_shader_location(1),
        ])?;
        descriptor.vertex.buffers = vec![vertex];
        Ok(())
    }
}

/// Gives the editor's world the grid's material and its shaders.
pub(crate) fn install(app: &mut App) {
    if !app.is_plugin_added::<bevy_pbr::MaterialPlugin<SceneGridMaterial>>() {
        app.add_plugins(bevy_pbr::MaterialPlugin::<SceneGridMaterial>::default());
    }
    app.add_plugins(GridAssets);
}

/// Puts the grid's shaders where its materials find them, last, as a terrain's are put
/// (`crate::terrain`).
struct GridAssets;

impl Plugin for GridAssets {
    fn build(&self, _: &mut App) {}

    fn finish(&self, app: &mut App) {
        if let Some(mut shaders) = app.world_mut().get_resource_mut::<Assets<Shader>>() {
            let lines = Shader::from_wesl(LINES_SOURCE, "embedded://abyss_core/grid_lines.wesl");
            shaders.insert(LINES_SHADER.id(), lines).ok();
            let grid = Shader::from_wesl(GRID_SOURCE, "embedded://abyss_core/scene_grid.wesl");
            shaders.insert(GRID_SHADER.id(), grid).ok();
        }
    }
}

/// Whether the grid is drawn, and where.
#[derive(Resource, Debug, Clone, Copy)]
pub struct SceneGrid {
    /// The grid's entity.
    entity: Entity,
    /// Whether it is drawn.
    shown: bool,
    /// Whether it stands on the XY plane, for the 2D view, rather than lies on the XZ plane.
    upright: bool,
}

impl SceneGrid {
    /// The grid's entity while it is drawn on the ground, the XZ plane; none while it is hidden or
    /// upright for the 2D view.
    pub(crate) fn on_ground(&self) -> Option<Entity> {
        (self.shown && !self.upright).then_some(self.entity)
    }
}

/// Marks the grid's entity.
#[derive(Component, Debug, Clone, Copy, Default)]
pub struct SceneGridLines;

/// Has the Scene panel's grid drawn, or not, upright on the XY plane for its 2D view or on the
/// ground; made the first time it is asked for. Writes nothing where nothing changes, so asking
/// every frame costs nothing. Nothing in a world with no renderer.
pub fn set_scene_grid(world: &mut World, shown: bool, upright: bool) {
    let Some(camera) = world.get_resource::<EngineCamera>().map(|camera| camera.entity) else {
        return;
    };

    let entity = match world.get_resource::<SceneGrid>() {
        Some(grid) => grid.entity,
        None => {
            let Some(entity) = make(world) else {
                return;
            };

            // The engine's camera sees the grid's layer beside the scene's, and copies its picture
            // for the lines to be drawn over.
            let seen = world.get::<RenderLayers>(camera).cloned().unwrap_or_default();
            let mut camera = world.entity_mut(camera);
            camera.insert(seen.with(SCENE_GRID_LAYER));
            if !camera.contains::<ScreenSpaceTransmission>() {
                camera.insert(ScreenSpaceTransmission::default());
            }
            world.insert_resource(SceneGrid { entity, shown: !shown, upright });
            entity
        }
    };

    let switched = {
        let mut grid = world.resource_mut::<SceneGrid>();
        let switched = grid.shown != shown;
        if switched || grid.upright != upright {
            grid.shown = shown;
            grid.upright = upright;
        }
        switched
    };
    if switched {
        let visibility = if shown { Visibility::Inherited } else { Visibility::Hidden };
        world.entity_mut(entity).insert(visibility);
    }
}

/// Whether the Scene panel's grid is drawn: false where it was never asked for.
pub fn grid_shown(world: &World) -> bool {
    world.get_resource::<SceneGrid>().is_some_and(|grid| grid.shown)
}

/// Makes the grid's entity, its mesh and its material.
fn make(world: &mut World) -> Option<Entity> {
    let mesh = world.get_resource_mut::<Assets<Mesh>>()?.add(grid_mesh());
    let material = world.get_resource_mut::<Assets<SceneGridMaterial>>()?.add(SceneGridMaterial {});

    Some(
        world
            .spawn((
                Mesh3d(mesh),
                MeshMaterial3d(material),
                Transform::default(),
                Visibility::Hidden,
                RenderLayers::layer(SCENE_GRID_LAYER),
                NotShadowCaster,
                NotShadowReceiver,
                NoWireframe,
                // It follows the camera, its bounds a hundred of its spacings each way.
                NoFrustumCulling,
                EngineOwned,
                SceneGridLines,
            ))
            .id(),
    )
}

/// The grid's lines on the XZ plane a unit apart, [`REACH`] each way of the middle, each in
/// [`PIECES`] pieces that fade toward its ends, every tenth stronger.
pub fn grid_mesh() -> Mesh {
    let mut positions: Vec<[f32; 3]> = Vec::new();
    let mut colors: Vec<[f32; 4]> = Vec::new();
    let reach = REACH as f32;

    let shade = |strength: f32, at: Vec3| {
        let out = (at.length() / reach).min(1.0);
        let alpha = strength * (1.0 - out) * (1.0 - out);
        LinearRgba::new(GRAY, GRAY, GRAY, alpha).to_f32_array()
    };

    for line in -REACH..=REACH {
        let strength = if line % 10 == 0 { STRONG } else { FAINT };
        let across = line as f32;
        for piece in 0..PIECES {
            let from = -reach + (2.0 * reach * piece as f32 / PIECES as f32);
            let to = -reach + (2.0 * reach * (piece + 1) as f32 / PIECES as f32);
            for (a, b) in [
                (Vec3::new(from, 0.0, across), Vec3::new(to, 0.0, across)),
                (Vec3::new(across, 0.0, from), Vec3::new(across, 0.0, to)),
            ] {
                positions.extend([a.to_array(), b.to_array()]);
                colors.extend([shade(strength, a), shade(strength, b)]);
            }
        }
    }

    Mesh::new(PrimitiveTopology::LineList, RenderAssetUsages::RENDER_WORLD)
        .with_inserted_attribute(Mesh::ATTRIBUTE_POSITION, positions)
        .with_inserted_attribute(Mesh::ATTRIBUTE_COLOR, colors)
}

/// The lines' gray, how much of it shows of a line and of every tenth at the middle, and how far
/// from the middle they reach, in units, with lines `step` apart: as [`grid_mesh`] shades them and
/// [`follow`] scales them.
pub(crate) fn shade(step: f32) -> Vec4 {
    Vec4::new(GRAY, FAINT, STRONG, REACH as f32 * step)
}

/// How far apart the grid's lines are with the camera `distance` from its plane: a tenth of a
/// unit within a few units, then a unit, ten and a hundred, a step each time it is ten times as
/// far.
pub fn spacing(distance: f32) -> f32 {
    let level = (distance.max(f32::MIN_POSITIVE) / 3.0).log10().floor().clamp(-1.0, 2.0);
    10f32.powf(level)
}

/// Puts the grid under the engine's camera, snapped to its stronger lines, at the spacing its
/// distance from the plane asks for; see the module's notes.
pub(crate) fn follow(
    grid: Option<Res<SceneGrid>>,
    engine: Option<Res<EngineCamera>>,
    cameras: Query<(&Transform, Option<&Projection>), Without<SceneGridLines>>,
    mut lines: Query<&mut Transform, With<SceneGridLines>>,
) {
    let (Some(grid), Some(engine)) = (grid, engine) else {
        return;
    };
    if !grid.shown {
        return;
    }
    let Ok((camera, projection)) = cameras.get(engine.entity) else {
        return;
    };
    let Ok(mut placed) = lines.get_mut(grid.entity) else {
        return;
    };

    let at = camera.translation;
    let distance = match projection {
        Some(Projection::Orthographic(ortho)) => ortho.area.height() / 2.0,
        _ if grid.upright => at.z.abs(),
        _ => at.y.abs(),
    };
    let step = spacing(distance);
    let snap = |value: f32| (value / (10.0 * step)).round() * 10.0 * step;

    let lift = |side: f32| if side < 0.0 { -LIFT * step } else { LIFT * step };
    let (translation, rotation) = if grid.upright {
        (
            Vec3::new(snap(at.x), snap(at.y), lift(at.z)),
            Quat::from_rotation_x(core::f32::consts::FRAC_PI_2),
        )
    } else {
        (Vec3::new(snap(at.x), lift(at.y), snap(at.z)), Quat::IDENTITY)
    };
    let wanted = Transform { translation, rotation, scale: Vec3::splat(step) };
    if *placed != wanted {
        *placed = wanted;
    }
}

#[cfg(test)]
mod tests;
