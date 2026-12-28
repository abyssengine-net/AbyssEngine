//! What the render world does with the cameras drawing into pictures: leaves out one that is not
//! to draw this frame, works out when one drawing only when asked has drawn its picture whole, and
//! fills a picture with mipmaps from its twin once its camera has drawn.
//!
//! Which cameras have drawn whole is kept here, where they are drawn, so it holds however many
//! frames the render world runs behind the game's.

use bevy_core_pipeline::mip_generation::{
    MipGenerationJobs, MipGenerationPhaseId, MipGenerationPipelines, generate_mips_for_phase,
};
use bevy_core_pipeline::schedule::{Core2d, Core3d};
use bevy_core_pipeline::upscaling::upscaling;
use bevy_ecs::prelude::*;
use bevy_platform::collections::{HashMap, HashSet};
use bevy_render::diagnostic::RecordDiagnostics;
use bevy_render::render_asset::RenderAssets;
use bevy_render::render_resource::{Extent3d, PipelineCache};
use bevy_render::renderer::{RenderContext, ViewQuery};
use bevy_render::sync_world::RenderEntity;
use bevy_render::texture::GpuImage;
use bevy_render::view::ViewTarget;
use bevy_render::{Extract, ExtractSchedule, Render, RenderApp, RenderSystems};

use super::{DrawWhen, Mipmapped, WHOLE_AFTER};

pub(super) fn install(app: &mut bevy_app::App) {
    let Some(render) = app.get_sub_app_mut(RenderApp) else {
        return;
    };
    render.init_resource::<Asked>();
    render.add_systems(ExtractSchedule, hold.after(bevy_render::camera::extract_cameras));
    render.add_systems(Render, see_whole.in_set(RenderSystems::Cleanup));
    render.add_systems(Core3d, fill.after(upscaling));
    render.add_systems(Core2d, fill.after(upscaling));
}

/// The cameras drawing only when asked: by each, in the game's world, the ask it last drew for and
/// how many frames running it drew it whole; and those drawing for an ask this frame, with their
/// views.
#[derive(Resource, Default)]
struct Asked {
    whole: HashMap<Entity, (u32, u32)>,
    drawing: Vec<(Entity, Entity, u32)>,
}

/// A camera drawing into a picture, as the render world extracts it: its entity in the game's
/// world and its view's here, when it draws, and the picture it fills where it has mipmaps.
type PacedCamera = (Entity, RenderEntity, Option<&'static DrawWhen>, Option<&'static Mipmapped>);

/// The cameras drawing into pictures, or waiting for one.
type Paced = Or<(With<DrawWhen>, With<Mipmapped>)>;

/// Leaves out each camera not to draw this frame - one whose picture is not made, and one drawing
/// only when asked whose picture is whole - taking what Bevy's extraction gave it as Bevy takes it
/// from a camera that is not active (bevy_render 0.20.1, `src/camera.rs:546-552`). Asks for the
/// mipmaps of each picture a camera drawing fills.
fn hold(
    mut commands: Commands,
    cameras: Extract<Query<PacedCamera, Paced>>,
    mut asked: ResMut<Asked>,
    mut jobs: ResMut<MipGenerationJobs>,
) {
    let Asked { whole, drawing } = &mut *asked;
    drawing.clear();
    let mut seen = HashSet::new();
    for (camera, view, when, mipmapped) in &cameras {
        let draws = match when.copied().unwrap_or(DrawWhen::EveryFrame) {
            DrawWhen::Never => false,
            DrawWhen::EveryFrame => true,
            DrawWhen::Asked(ask) => {
                seen.insert(camera);
                let done = whole
                    .get(&camera)
                    .is_some_and(|&(drawn, frames)| drawn == ask && frames >= WHOLE_AFTER);
                if !done {
                    drawing.push((camera, view, ask));
                }
                !done
            }
        };
        if !draws {
            if let Ok(mut held) = commands.get_entity(view) {
                held.remove::<crate::active::ExtractedCameraParts>();
            }
            continue;
        }
        if let Some(mipmapped) = mipmapped {
            jobs.add(MipGenerationPhaseId(mipmapped.phase), mipmapped.picture.id());
        }
    }
    whole.retain(|camera, _| seen.contains(camera));
}

/// Once the frame is drawn, whether each camera that drew for an ask drew its picture whole: its
/// view had a target to draw into, and nothing was still compiling. Bevy compiles what it can just
/// before it draws and leaves out what is not compiled (bevy_render 0.20.1, `src/lib.rs:466-473`),
/// so what waits now waited as it drew.
fn see_whole(
    cache: Res<PipelineCache>,
    targets: Query<(), With<ViewTarget>>,
    mut asked: ResMut<Asked>,
) {
    let compiling = cache.waiting_pipelines().next().is_some();
    let Asked { whole, drawing } = &mut *asked;
    for (camera, view, ask) in drawing.drain(..) {
        let drawn_whole = !compiling && targets.contains(view);
        let frames = match whole.get(&camera) {
            Some(&(drawn, frames)) if drawn == ask && drawn_whole => frames + 1,
            _ if drawn_whole => 1,
            _ => 0,
        };
        whole.insert(camera, (ask, frames));
    }
}

/// Once a camera drawing into a picture with mipmaps has drawn: what it drew copied into the
/// picture's first level and the rest made from it, before a later camera shows it; as a UI
/// panel's picture is filled (`crate::ui::panel`).
fn fill(
    view: ViewQuery<&Mipmapped>,
    images: Res<RenderAssets<GpuImage>>,
    jobs: Res<MipGenerationJobs>,
    cache: Res<PipelineCache>,
    pipelines: Option<Res<MipGenerationPipelines>>,
    mut ctx: RenderContext,
) {
    let mipmapped = view.into_inner();
    let (Some(drawn), Some(picture)) =
        (images.get(&mipmapped.drawn), images.get(&mipmapped.picture))
    else {
        return;
    };
    let size = drawn.texture_descriptor.size;
    if size != picture.texture_descriptor.size {
        return;
    }
    let diagnostics = ctx.diagnostic_recorder();
    let diagnostics = diagnostics.as_deref();
    let span = diagnostics.time_span(ctx.command_encoder(), "abyss_render_texture_mips");
    ctx.command_encoder().copy_texture_to_texture(
        drawn.texture.as_image_copy(),
        picture.texture.as_image_copy(),
        Extent3d { width: size.width, height: size.height, depth_or_array_layers: 1 },
    );
    if let Some(pipelines) = pipelines {
        generate_mips_for_phase(
            MipGenerationPhaseId(mipmapped.phase),
            &jobs,
            &cache,
            &pipelines,
            &images,
            &mut ctx,
        );
    }
    span.end(ctx.command_encoder());
}
