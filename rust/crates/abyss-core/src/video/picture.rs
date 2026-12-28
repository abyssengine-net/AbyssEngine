//! A video's picture drawn into its render texture, on the GPU: each new picture's two planes
//! written into textures of the player's own, then drawn over the whole render texture, turned
//! from NV12 into colors as it is (`picture.wgsl`). Drawn in the render graph before the cameras,
//! so whatever shows the texture shows that frame's picture.
//!
//! A render texture with mipmaps is drawn into at its first level, through a view of that level
//! alone, as a render attachment is one level; Bevy's downsampler then makes the rest from it, for
//! every video's picture at once, before the cameras that show them draw
//! (`crate::render_texture`). A picture that cannot be drawn into is passed over, said once in
//! the log.

#[cfg(test)]
mod tests;

use std::collections::{HashMap, HashSet};

use bevy_app::{App, Plugin};
use bevy_asset::{AssetId, Assets, Handle};
use bevy_core_pipeline::mip_generation::{
    MipGenerationJobs, MipGenerationPhaseId, MipGenerationPipelines, generate_mips_for_phase,
};
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_render::diagnostic::RecordDiagnostics;
use bevy_render::render_asset::RenderAssets;
use bevy_render::render_resource::{
    BindGroup, BindGroupEntries, BindGroupLayoutDescriptor, BindGroupLayoutEntries,
    CachedRenderPipelineId, ColorTargetState, ColorWrites, Extent3d, FilterMode, FragmentState,
    LoadOp, Operations, PipelineCache, RenderPassColorAttachment, RenderPassDescriptor,
    RenderPipelineDescriptor, Sampler, SamplerBindingType, SamplerDescriptor, ShaderStages,
    SpecializedRenderPipeline, SpecializedRenderPipelines, StoreOp, TexelCopyBufferLayout, Texture,
    TextureDescriptor, TextureDimension, TextureFormat, TextureSampleType, TextureUsages,
    TextureView, TextureViewDescriptor, VertexState,
};
use bevy_render::renderer::{
    RenderContext, RenderDevice, RenderGraph, RenderGraphSystems, RenderQueue,
};
use bevy_render::texture::GpuImage;
use bevy_render::{Extract, ExtractSchedule, Render, RenderApp, RenderStartup, RenderSystems};
use bevy_shader::Shader;

use super::player::{Drawn, DrawnPicture, PictureOf};

/// The shader that turns a picture's NV12 into colors as it draws it.
const PICTURE_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("6a1f3e2c-8b4d-4c7a-9e15-2d7f0b8c3a64");

/// The mipmap phase every video's picture is made in, once all are drawn. The cameras' and the UI
/// panels' phases are their entities' indices (`crate::render_texture`, `crate::ui::panel`), and no
/// index is `u32::MAX` (bevy_ecs 0.20.1, `src/entity/mod.rs:151`, a `NonMaxU32`).
const VIDEO_PHASE: MipGenerationPhaseId = MipGenerationPhaseId(u32::MAX);

/// The pictures to draw this frame, as the render world is given them.
#[derive(Resource, Default)]
struct Extracted(Vec<DrawnPicture>);

/// What draws the pictures: how they are bound, and the sampler that smooths them.
#[derive(Resource)]
struct PicturePipeline {
    layout: BindGroupLayoutDescriptor,
    sampler: Sampler,
}

/// What a picture is drawn into, and in which colors.
#[derive(Clone, Copy, PartialEq, Eq, Hash)]
struct PictureKey {
    format: TextureFormat,
    /// BT.709's colors, which a picture of 720 rows or more is in; BT.601's below.
    bt709: bool,
}

impl SpecializedRenderPipeline for PicturePipeline {
    type Key = PictureKey;

    fn specialize(&self, key: Self::Key) -> RenderPipelineDescriptor {
        RenderPipelineDescriptor {
            label: Some("abyss_video_picture".into()),
            layout: vec![self.layout.clone()],
            vertex: VertexState {
                shader: PICTURE_SHADER,
                shader_defs: Vec::new(),
                entry_point: Some("over".into()),
                constants: Vec::new(),
                buffers: Vec::new(),
            },
            fragment: Some(FragmentState {
                shader: PICTURE_SHADER,
                shader_defs: Vec::new(),
                entry_point: Some(if key.bt709 { "draw_709" } else { "draw_601" }.into()),
                constants: Vec::new(),
                targets: vec![Some(ColorTargetState {
                    format: key.format,
                    blend: None,
                    write_mask: ColorWrites::ALL,
                })],
            }),
            ..Default::default()
        }
    }
}

/// A player's picture on the GPU: its two planes, what binds them, the number of the picture they
/// hold, and the pipeline and texture it is drawn into this frame.
struct Uploaded {
    size: (u32, u32),
    luma: Texture,
    chroma: Texture,
    group: BindGroup,
    number: u64,
    draw: Option<(CachedRenderPipelineId, TextureView)>,
}

/// Each picture on the GPU, by what draws it: a player, or one of the editor's own videos.
#[derive(Resource, Default)]
struct Uploads {
    players: HashMap<PictureOf, Uploaded>,
    /// The render textures said in the log as not to be drawn into, each once.
    passed_over: HashSet<AssetId<Image>>,
}

pub(super) fn install(app: &mut App) {
    app.add_plugins(PicturePlugin);
}

struct PicturePlugin;

impl Plugin for PicturePlugin {
    fn build(&self, app: &mut App) {
        let Some(render) = app.get_sub_app_mut(RenderApp) else {
            return;
        };
        render
            .init_resource::<Extracted>()
            .init_resource::<Uploads>()
            .init_resource::<SpecializedRenderPipelines<PicturePipeline>>()
            .add_systems(RenderStartup, init_pipeline)
            .add_systems(ExtractSchedule, extract)
            .add_systems(Render, upload.in_set(RenderSystems::PrepareResources))
            .add_systems(RenderGraph, draw.in_set(RenderGraphSystems::Begin));
    }

    fn finish(&self, app: &mut App) {
        if let Some(mut shaders) = app.world_mut().get_resource_mut::<Assets<Shader>>() {
            shaders
                .insert(
                    PICTURE_SHADER.id(),
                    Shader::from_wgsl(
                        include_str!("picture.wgsl"),
                        "embedded://abyss_core/video_picture.wgsl",
                    ),
                )
                .ok();
        }
    }
}

fn init_pipeline(mut commands: Commands, device: Res<RenderDevice>) {
    let layout = BindGroupLayoutDescriptor::new(
        "abyss_video_picture_layout",
        &BindGroupLayoutEntries::sequential(
            ShaderStages::FRAGMENT,
            (
                bevy_render::render_resource::binding_types::texture_2d(TextureSampleType::Float {
                    filterable: true,
                }),
                bevy_render::render_resource::binding_types::texture_2d(TextureSampleType::Float {
                    filterable: true,
                }),
                bevy_render::render_resource::binding_types::sampler(SamplerBindingType::Filtering),
            ),
        ),
    );
    let sampler = device.create_sampler(&SamplerDescriptor {
        label: Some("abyss_video_picture_sampler"),
        mag_filter: FilterMode::Linear,
        min_filter: FilterMode::Linear,
        ..Default::default()
    });
    commands.insert_resource(PicturePipeline { layout, sampler });
}

/// Takes the pictures to draw, and asks for the mipmaps of each render texture with them.
fn extract(
    mut extracted: ResMut<Extracted>,
    drawn: Extract<Res<Drawn>>,
    images: Extract<Res<Assets<Image>>>,
    jobs: Option<ResMut<MipGenerationJobs>>,
) {
    extracted.0.clone_from(&drawn.pictures);
    let Some(mut jobs) = jobs else {
        return;
    };
    for drawn in &drawn.pictures {
        if images
            .get(drawn.target)
            .is_some_and(|image| image.texture_descriptor.mip_level_count > 1)
        {
            jobs.add(VIDEO_PHASE, drawn.target);
        }
    }
}

/// Writes each new picture into its player's textures, made again at a new size, and works out
/// the pipeline and texture it is drawn into; lets go of a player that draws no more.
#[allow(clippy::too_many_arguments, reason = "a render system's resources")]
fn upload(
    extracted: Res<Extracted>,
    mut uploads: ResMut<Uploads>,
    images: Res<RenderAssets<GpuImage>>,
    device: Res<RenderDevice>,
    queue: Res<RenderQueue>,
    cache: Res<PipelineCache>,
    pipeline: Option<Res<PicturePipeline>>,
    mut pipelines: ResMut<SpecializedRenderPipelines<PicturePipeline>>,
) {
    let Some(pipeline) = pipeline else {
        return;
    };
    let drawing: HashSet<PictureOf> = extracted.0.iter().map(|drawn| drawn.of).collect();
    let uploads = &mut *uploads;
    uploads.players.retain(|player, _| drawing.contains(player));

    for drawn in &extracted.0 {
        let picture = &drawn.picture;
        let size = (picture.width, picture.height);
        if size.0 == 0 || size.1 == 0 {
            continue;
        }
        let uploaded = match uploads.players.get_mut(&drawn.of) {
            Some(uploaded) if uploaded.size == size => uploaded,
            _ => {
                let made = made(&device, &pipeline, &cache, size);
                uploads.players.insert(drawn.of, made);
                uploads.players.get_mut(&drawn.of).expect("just put")
            }
        };
        if uploaded.number != drawn.number {
            let (chroma_width, chroma_height) = picture.chroma_size();
            write(&queue, &uploaded.luma, &picture.luma, size.0, size);
            write(
                &queue,
                &uploaded.chroma,
                &picture.chroma,
                chroma_width * 2,
                (chroma_width, chroma_height),
            );
            uploaded.number = drawn.number;
        }

        uploaded.draw = None;
        let Some(target) = images.get(drawn.target) else {
            continue;
        };
        let Some(level) = first_level(target.texture_descriptor.usage) else {
            if uploads.passed_over.insert(drawn.target) {
                bevy_log::warn!(
                    "A Video Player draws into a picture that cannot be drawn into: give it a render texture"
                );
            }
            continue;
        };
        let key = PictureKey { format: target.texture_descriptor.format, bt709: size.1 >= 720 };
        let id = pipelines.specialize(&cache, &pipeline, key);
        let view = target.texture.create_view(&level);
        uploaded.draw = Some((id, view));
    }
}

/// The view of a picture a video is drawn into, made with `usage`: its first level, the only one
/// a render attachment may have; none where it cannot be drawn into.
fn first_level(usage: TextureUsages) -> Option<TextureViewDescriptor<'static>> {
    usage.contains(TextureUsages::RENDER_ATTACHMENT).then(|| TextureViewDescriptor {
        base_mip_level: 0,
        mip_level_count: Some(1),
        ..TextureViewDescriptor::default()
    })
}

/// A player's textures and what binds them, for pictures of `size`.
fn made(
    device: &RenderDevice,
    pipeline: &PicturePipeline,
    cache: &PipelineCache,
    size: (u32, u32),
) -> Uploaded {
    let plane = |label: &'static str, format: TextureFormat, (width, height): (u32, u32)| {
        device.create_texture(&TextureDescriptor {
            label: Some(label),
            size: Extent3d { width, height, depth_or_array_layers: 1 },
            mip_level_count: 1,
            sample_count: 1,
            dimension: TextureDimension::D2,
            format,
            usage: TextureUsages::TEXTURE_BINDING | TextureUsages::COPY_DST,
            view_formats: &[],
        })
    };
    let luma = plane("abyss_video_luma", TextureFormat::R8Unorm, size);
    let chroma = plane(
        "abyss_video_chroma",
        TextureFormat::Rg8Unorm,
        (size.0.div_ceil(2), size.1.div_ceil(2)),
    );
    let group = device.create_bind_group(
        "abyss_video_picture_group",
        &cache.get_bind_group_layout(&pipeline.layout),
        &BindGroupEntries::sequential((
            &luma.create_view(&TextureViewDescriptor::default()),
            &chroma.create_view(&TextureViewDescriptor::default()),
            &pipeline.sampler,
        )),
    );
    Uploaded { size, luma, chroma, group, number: 0, draw: None }
}

/// Writes `bytes`, `row` bytes a row, into the whole of `texture`, `width` by `height`.
fn write(
    queue: &RenderQueue,
    texture: &Texture,
    bytes: &[u8],
    row: u32,
    (width, height): (u32, u32),
) {
    queue.write_texture(
        texture.as_image_copy(),
        bytes,
        TexelCopyBufferLayout { offset: 0, bytes_per_row: Some(row), rows_per_image: Some(height) },
        Extent3d { width, height, depth_or_array_layers: 1 },
    );
}

/// Draws each player's picture over its render texture, then makes the mipmaps of those with them.
fn draw(
    uploads: Res<Uploads>,
    cache: Res<PipelineCache>,
    jobs: Option<Res<MipGenerationJobs>>,
    mip_pipelines: Option<Res<MipGenerationPipelines>>,
    images: Res<RenderAssets<GpuImage>>,
    mut ctx: RenderContext,
) {
    if uploads.players.is_empty() {
        return;
    }
    let diagnostics = ctx.diagnostic_recorder();
    let diagnostics = diagnostics.as_deref();
    let span = diagnostics.time_span(ctx.command_encoder(), "abyss_video");
    for uploaded in uploads.players.values() {
        let Some((id, view)) = &uploaded.draw else {
            continue;
        };
        let Some(pipeline) = cache.get_render_pipeline(*id) else {
            continue;
        };
        let encoder = ctx.command_encoder();
        let mut pass = encoder.begin_render_pass(&RenderPassDescriptor {
            label: Some("abyss_video_picture"),
            color_attachments: &[Some(RenderPassColorAttachment {
                view,
                depth_slice: None,
                resolve_target: None,
                ops: Operations { load: LoadOp::Clear(Default::default()), store: StoreOp::Store },
            })],
            depth_stencil_attachment: None,
            timestamp_writes: None,
            occlusion_query_set: None,
            multiview_mask: None,
        });
        pass.set_pipeline(pipeline);
        pass.set_bind_group(0, &uploaded.group, &[]);
        pass.draw(0..3, 0..1);
    }
    if let (Some(jobs), Some(mip_pipelines)) = (jobs, mip_pipelines) {
        generate_mips_for_phase(VIDEO_PHASE, &jobs, &cache, &mip_pipelines, &images, &mut ctx);
    }
    span.end(ctx.command_encoder());
}
