//! How the editor's Scene panel draws the scene: shaded, as a wireframe, or shaded with its
//! wireframe over it.
//!
//! # The lines are Bevy's
//!
//! The wireframe is Bevy's own, `bevy_pbr::wireframe`: every edge of every triangle a mesh draws,
//! about a pixel wide (see [`LINE_WIDTH`]), drawn after the scene, here in white, at 30% over the
//! shading and 75% alone. [`enable`] adds Bevy's plugin for it after a game's plugins, and only
//! where a game has not added it already, as Bevy's own examples do, since adding a plugin twice
//! panics. It needs a GPU that draws polygons as lines and takes its shader's color as immediates
//! (bevy_pbr 0.20.1, `src/wireframe.rs:130`), which the renderer requests from the adapter along
//! with everything else it supports; where the GPU cannot, the Scene panel stays shaded and
//! reports it through [`WireframeSupport`].
//!
//! # The engine's own line shader
//!
//! Lines wider than a pixel are drawn by filling each triangle and keeping the pixels near its
//! edges. Bevy's shader for that measures from the triangle's screen-space corners, which a corner
//! behind the camera does not have: a triangle reaching past the camera, as a floor does under it,
//! was drawn whole, in the line color. The engine replaces Bevy's shader in its pipeline with its
//! own, `scene_draw/wireframe.wesl`, with the same interface, which measures from the edges' lines
//! per pixel and is correct on either side of the camera. It goes where Bevy's plugin put its own,
//! among the embedded assets (bevy_pbr 0.20.1, `src/wireframe.rs:89`), once that plugin is built
//! and before the renderer loads it at startup (`:728`); see [`WIREFRAME_SHADER`].
//!
//! # The Scene panel only
//!
//! Bevy's switch is for every camera (`WireframeConfig::global`); this one is for the Scene
//! panel's (the engine's camera) only. While it is on, [`keep_scene_wireframes`] removes, at the
//! start of each frame, what every other camera (the Game view's included) has of the wireframe to
//! draw: Bevy prepares a wireframe only for a camera it has something to draw for, and draws none
//! for one it has not (`src/wireframe.rs:1380`, `:1545` and `:811`).
//!
//! # A wireframe alone
//!
//! Wireframe draws only the lines: [`clear_shading`] clears the color and depth the Scene panel's
//! camera drew of the scene, after its main pass and before the wireframe's, so every edge shows
//! over the background and none hides another. The engine's camera is the first to draw into its
//! window (the UI draws after it, and the game's cameras into their own image; see
//! [`crate::render::GameView`]), so clearing the whole target clears nothing of anyone else's.

use bevy_app::{App, Plugin, PostUpdate};
use bevy_asset::io::embedded::EmbeddedAssetRegistry;
use bevy_asset::{AssetId, Assets};
use bevy_camera::{ClearColor, ClearColorConfig, CompositingSpace};
use bevy_color::{Color, LinearRgba, Oklaba, Srgba};
use bevy_core_pipeline::schedule::{Core3d, Core3dSystems};
use bevy_ecs::prelude::*;
use bevy_mesh::{Indices, Mesh, MeshAccessError, PrimitiveTopology};
use bevy_pbr::wireframe::{Wireframe3d, WireframeConfig, WireframePlugin, wireframe_3d};
use bevy_render::camera::ExtractedCamera;
use bevy_render::render_phase::ViewBinnedRenderPhases;
use bevy_render::render_resource::{LoadOp, RenderPassDescriptor, StoreOp};
use bevy_render::renderer::{RenderContext, RenderDevice, ViewQuery};
use bevy_render::settings::WgpuFeatures;
use bevy_render::sync_world::MainEntity;
use bevy_render::view::{ExtractedView, RetainedViewEntity, ViewDepthStencilTexture, ViewTarget};
use bevy_render::{Extract, ExtractSchedule, Render, RenderApp, RenderSystems};

use crate::render::EngineCamera;

/// [`SceneDraw::Shaded`] across the boundary.
pub const DRAW_SHADED: u32 = 0;
/// [`SceneDraw::Wireframe`] across the boundary.
pub const DRAW_WIREFRAME: u32 = 1;
/// [`SceneDraw::ShadedWireframe`] across the boundary.
pub const DRAW_SHADED_WIREFRAME: u32 = 2;

/// How the Scene panel draws the scene.
#[derive(Resource, Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum SceneDraw {
    /// As the game draws it.
    #[default]
    Shaded,
    /// Every edge of every triangle, and nothing else.
    Wireframe,
    /// As the game draws it, with every edge over it.
    ShadedWireframe,
}

impl SceneDraw {
    /// The way of drawing a number across the boundary names, if it names one.
    pub fn from_code(code: u32) -> Option<Self> {
        match code {
            DRAW_SHADED => Some(Self::Shaded),
            DRAW_WIREFRAME => Some(Self::Wireframe),
            DRAW_SHADED_WIREFRAME => Some(Self::ShadedWireframe),
            _ => None,
        }
    }

    /// Its number across the boundary.
    pub fn code(self) -> u32 {
        match self {
            Self::Shaded => DRAW_SHADED,
            Self::Wireframe => DRAW_WIREFRAME,
            Self::ShadedWireframe => DRAW_SHADED_WIREFRAME,
        }
    }

    /// The color of its lines: white, faint over the shading and nearly whole alone.
    fn lines(self) -> Color {
        match self {
            Self::ShadedWireframe => Color::srgba(1.0, 1.0, 1.0, 0.30),
            Self::Shaded | Self::Wireframe => Color::srgba(1.0, 1.0, 1.0, 0.75),
        }
    }
}

/// How wide the lines are: the narrowest Bevy blends. At a pixel or less it draws the GPU's own
/// lines, opaque whatever their color's alpha (bevy_pbr 0.20.1, `src/wireframe.rs:442` and
/// `:1574`); wider, lines of its own, smoothed at their sides and blended (`:782`, and
/// `src/render/wireframe.wesl:223-243`), which is what draws them faint over the shading.
pub const LINE_WIDTH: f32 = 1.0_f32.next_up();

/// Where Bevy's wireframe plugin keeps its shader among the embedded assets, which the engine's
/// takes the place of: the path `embedded_asset!` gives `render/wireframe.wesl` beside
/// `bevy_pbr/src/wireframe.rs` (bevy_pbr 0.20.1, `src/wireframe.rs:89`; bevy_asset 0.20.1,
/// `src/io/embedded/mod.rs:252-276`).
pub const WIREFRAME_SHADER: &str = "bevy_pbr/render/wireframe.wesl";

/// Puts the engine's wireframe shader where Bevy's plugin put its own; see the module's notes.
/// After that plugin is built, which put its own there, and before the renderer starts.
fn replace_wireframe_shader(app: &mut App) {
    if let Some(embedded) = app.world().get_resource::<EmbeddedAssetRegistry>() {
        embedded.insert_asset(
            std::path::PathBuf::from(file!()).with_file_name("scene_draw/wireframe.wesl"),
            std::path::Path::new(WIREFRAME_SHADER),
            include_bytes!("scene_draw/wireframe.wesl").as_slice(),
        );
    }
}

/// Whether the GPU draws the wireframe: false until the renderer has its device, and where it
/// cannot.
#[derive(Resource, Debug, Clone, Copy, Default)]
pub struct WireframeSupport(pub bool);

/// Adds Bevy's wireframe, where a game has not, and the Scene panel's ways of drawing; see the
/// module's notes. After the game's plugins.
pub(crate) fn enable(app: &mut App) {
    if !app.is_plugin_added::<WireframePlugin>() {
        app.add_plugins(WireframePlugin::default());
    }

    app.add_plugins(SceneDrawPlugin);
}

/// Has the Scene panel drawn as `wanted` says, where the GPU draws lines, and shaded where it does
/// not; and says which. Writes nothing where nothing changes, so asking every frame costs nothing:
/// a change has every mesh's wireframe worked out again.
pub fn set_scene_draw(world: &mut World, wanted: SceneDraw) -> SceneDraw {
    let lines = world.get_resource::<WireframeSupport>().is_some_and(|support| support.0);
    let drawn = if lines { wanted } else { SceneDraw::Shaded };

    match world.get_resource_mut::<SceneDraw>() {
        Some(mut draw) => {
            draw.set_if_neq(drawn);
        }
        None => world.insert_resource(drawn),
    }

    if let Some(mut config) = world.get_resource_mut::<WireframeConfig>() {
        let global = drawn != SceneDraw::Shaded;
        let color = drawn.lines();
        if config.global != global
            || config.default_color != color
            || config.default_line_width != LINE_WIDTH
        {
            config.global = global;
            config.default_color = color;
            config.default_line_width = LINE_WIDTH;
        }
    }

    drawn
}

/// While the Scene panel draws a wireframe, makes every mesh's indices 32-bit numbers, and gives a
/// list of triangles with none a list of its own.
///
/// Bevy's wireframe over a pixel wide reads a mesh's indices as 32-bit numbers, whatever they are,
/// and passes over a mesh with none (bevy_pbr 0.20.1, `src/render/wireframe.wesl:29` and `:72-74`,
/// `src/wireframe.rs:460-462`): a mesh a glTF file gave 16-bit indices, as a small one is given,
/// was drawn as nothing to see. The indices are the same numbers either way, so what is drawn,
/// picked and outlined is as it was; the mesh is uploaded again once.
fn widen_indices(draw: Res<SceneDraw>, meshes: Option<ResMut<Assets<Mesh>>>) {
    let Some(mut meshes) = meshes else {
        return;
    };

    if *draw == SceneDraw::Shaded {
        return;
    }

    let narrow: Vec<AssetId<Mesh>> =
        meshes.iter().filter(|(_, mesh)| widened(mesh).is_some()).map(|(id, _)| id).collect();

    for id in narrow {
        if let Some(mut mesh) = meshes.get_mut(id)
            && let Some(wide) = widened(&mesh)
        {
            mesh.insert_indices(Indices::U32(wide));
        }
    }
}

/// A mesh's indices as 32-bit numbers, where they are not already: its 16-bit ones, or for a list
/// of triangles with none, every vertex in turn. None where there is nothing to widen.
fn widened(mesh: &Mesh) -> Option<Vec<u32>> {
    match mesh.try_indices() {
        Ok(Indices::U16(narrow)) => Some(narrow.iter().map(|&index| u32::from(index)).collect()),
        Err(MeshAccessError::NotFound)
            if mesh.primitive_topology() == PrimitiveTopology::TriangleList =>
        {
            let count = mesh.try_attribute(Mesh::ATTRIBUTE_POSITION).ok()?.len();
            Some((0..count as u32).collect())
        }
        _ => None,
    }
}

/// The Scene panel's ways of drawing, in the render world too once the renderer has its device.
struct SceneDrawPlugin;

impl Plugin for SceneDrawPlugin {
    fn build(&self, app: &mut App) {
        app.init_resource::<SceneDraw>();
        app.init_resource::<WireframeSupport>();
        replace_wireframe_shader(app);
        // After the animators, which have the whole world to themselves, so in an order with them.
        app.add_systems(PostUpdate, widen_indices.after(crate::animation::AnimatorsSettled));
        // The grid under the camera the editor has just placed, before where it is is worked out.
        app.add_systems(
            PostUpdate,
            crate::scene_grid::follow
                .after(crate::animation::AnimatorsSettled)
                .before(bevy_transform::TransformSystems::Propagate),
        );
        // The grid's material and shaders.
        crate::scene_grid::install(app);
        // The game's sky once the game's camera's skybox is worked out for the frame.
        app.add_systems(PostUpdate, crate::scene_sky::follow.after(crate::skybox::show));
    }

    fn finish(&self, app: &mut App) {
        let Some(render_app) = app.get_sub_app_mut(RenderApp) else {
            return;
        };

        // What Bevy's plugin asks for before it draws anything (`src/wireframe.rs:128-136`).
        let lines = WgpuFeatures::POLYGON_MODE_LINE | WgpuFeatures::IMMEDIATES;
        let supported = render_app
            .world()
            .get_resource::<RenderDevice>()
            .is_some_and(|device| device.features().contains(lines));

        if supported {
            render_app
                .add_systems(ExtractSchedule, extract_scene_draw)
                .add_systems(
                    Render,
                    keep_scene_wireframes
                        .after(RenderSystems::ExtractCommands)
                        .before(RenderSystems::Specialize),
                )
                .add_systems(
                    Core3d,
                    clear_shading.after(Core3dSystems::MainPass).before(wireframe_3d),
                );
        }

        app.insert_resource(WireframeSupport(supported));
    }
}

/// How the Scene panel draws, and through which camera, in the render world.
#[derive(Resource, Debug, Clone, Copy, PartialEq, Eq)]
struct SceneDrawn {
    draw: SceneDraw,
    camera: MainEntity,
}

fn extract_scene_draw(
    mut commands: Commands,
    draw: Extract<Option<Res<SceneDraw>>>,
    engine: Extract<Option<Res<EngineCamera>>>,
) {
    match (draw.as_deref(), engine.as_deref()) {
        (Some(&draw), Some(engine)) => {
            commands.insert_resource(SceneDrawn { draw, camera: MainEntity::from(engine.entity) });
        }
        _ => commands.remove_resource::<SceneDrawn>(),
    }
}

/// While the Scene panel draws a wireframe, every camera but its own has none to draw; see the
/// module's notes.
fn keep_scene_wireframes(
    drawn: Option<Res<SceneDrawn>>,
    mut phases: ResMut<ViewBinnedRenderPhases<Wireframe3d>>,
) {
    if let Some(drawn) = drawn.as_deref() {
        phases.retain(|view, _| keeps(drawn, view));
    }
}

/// Whether a camera's view keeps its wireframe, as the Scene panel is drawn: every one while it is
/// shaded, which is the game's own; otherwise only the Scene panel's.
fn keeps(drawn: &SceneDrawn, view: &RetainedViewEntity) -> bool {
    drawn.draw == SceneDraw::Shaded || view.main_entity == drawn.camera
}

/// Clears what the Scene panel's camera drew of the scene, its picture and its depth, for a
/// wireframe alone; see the module's notes. In the color its main pass was cleared to, worked out
/// as the renderer works it out (bevy_render 0.20.1, `src/view/mod.rs:1434-1448`).
fn clear_shading(
    view: ViewQuery<(
        &ExtractedCamera,
        &ExtractedView,
        &ViewTarget,
        &ViewDepthStencilTexture,
        Option<&bevy_render::view::ResolvedCompositingSpace>,
    )>,
    drawn: Option<Res<SceneDrawn>>,
    clear_color: Res<ClearColor>,
    mut ctx: RenderContext,
) {
    let Some(drawn) = drawn.as_deref() else {
        return;
    };

    let (camera, extracted, target, depth, resolved) = view.into_inner();
    if drawn.draw != SceneDraw::Wireframe
        || extracted.retained_view_entity.main_entity != drawn.camera
    {
        return;
    }

    let color = match camera.clear_color {
        ClearColorConfig::Custom(color) => color,
        _ => clear_color.0,
    };
    let mut picture = target.get_color_attachment();
    picture.ops.load =
        LoadOp::Clear(match bevy_render::view::ResolvedCompositingSpace::space(resolved) {
            Some(CompositingSpace::Oklab) => Oklaba::from(color).into(),
            Some(CompositingSpace::Srgb) => Srgba::from(color).into(),
            Some(CompositingSpace::Linear) | None => LinearRgba::from(color).into(),
        });

    // Reversed, as the renderer's depth is: nothing drawn is as far as can be, which is zero.
    let mut depths = depth.get_attachment(StoreOp::Store);
    if let Some(ops) = depths.depth_ops.as_mut() {
        ops.load = LoadOp::Clear(0.0);
    }

    // A pass that draws nothing: what it clears is the whole of it.
    ctx.begin_tracked_render_pass(RenderPassDescriptor {
        label: Some("scene_draw_clear"),
        color_attachments: &[Some(picture)],
        depth_stencil_attachment: Some(depths),
        timestamp_writes: None,
        occlusion_query_set: None,
        multiview_mask: None,
    });
}

#[cfg(test)]
mod tests;
