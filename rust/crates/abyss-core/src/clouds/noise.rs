//! The engine's own noise for clouds: two 3D textures made on the GPU in the render world, the
//! first frame a camera draws clouds, one pass for each slice, and kept for the rest of the game.
//!
//! On the GPU rather than in the game's code: a web game has one thread, which a few million
//! texels of noise would hold for seconds, while the GPU makes them in a frame. Each slice is drawn
//! into a 2D texture and copied into its place in the 3D one, rather than drawn into the 3D one
//! itself: wgpu's backend for a browser's WebGPU drops a color attachment's `depth_slice`
//! (wgpu 30.0.2, `src/backend/webgpu.rs:3251-3265`), and the browser refuses a 3D attachment
//! without one. A browser takes a copy from a 2D texture into a 3D one, and WebGL2 makes it with
//! `copyTexSubImage3D` (wgpu-hal's GL backend, `src/gles/queue.rs:724-732`).

use bevy_ecs::prelude::*;
use bevy_math::Vec4;
use bevy_render::diagnostic::{DiagnosticsRecorder, RecordDiagnostics};
use bevy_render::render_resource::binding_types::uniform_buffer;
use bevy_render::render_resource::{
    BindGroupEntries, BindGroupLayoutDescriptor, BindGroupLayoutEntries, CachedRenderPipelineId,
    ColorTargetState, ColorWrites, CommandEncoderDescriptor, DynamicUniformBuffer, Extent3d,
    FragmentState, LoadOp, Operations, Origin3d, PipelineCache, RenderPassColorAttachment,
    RenderPassDescriptor, RenderPipelineDescriptor, ShaderStages, ShaderType, StoreOp,
    TexelCopyTextureInfo, Texture, TextureAspect, TextureDescriptor, TextureDimension,
    TextureFormat, TextureUsages, TextureView, TextureViewDescriptor, TextureViewDimension,
    VertexState,
};
use bevy_render::renderer::{RenderDevice, RenderQueue};
use bevy_shader::ShaderDefVal;

use super::draw::{ExtractedClouds, NOISE_SHADER};

/// How many texels a side the shape noise has: Schneider's, 128 (SIGGRAPH 2015).
pub const SHAPE_SIDE: u32 = 128;

/// How many texels a side the detail noise has: Schneider's, 32.
pub const DETAIL_SIDE: u32 = 32;

/// The engine's two noise textures, once made.
pub(crate) struct Made {
    /// The shape noise, Perlin-Worley, as a 3D view.
    pub shape: TextureView,
    /// The detail noise, Worley, as a 3D view.
    pub detail: TextureView,
    // Kept for as long as their views are bound.
    _textures: [Texture; 2],
}

/// The engine's noise for clouds: made, or the pipelines that will make it.
#[derive(Resource, Default)]
pub(crate) struct CloudNoise {
    made: Option<Made>,
    pipelines: Option<[CachedRenderPipelineId; 2]>,
}

impl CloudNoise {
    /// The two textures, once they are made.
    pub fn made(&self) -> Option<&Made> {
        self.made.as_ref()
    }
}

/// What a pass of the noise is told: how deep its slice is, from 0 to 1 at its middle, and how
/// many texels its texture has a side.
#[derive(ShaderType, Clone, Copy)]
struct Slice {
    at: Vec4,
}

/// What the noise's passes bind: each its slice.
#[derive(Resource)]
pub(crate) struct NoisePipeline {
    layout: BindGroupLayoutDescriptor,
}

pub(crate) fn init(mut commands: Commands) {
    let layout = BindGroupLayoutDescriptor::new(
        "abyss_cloud_noise_layout",
        &BindGroupLayoutEntries::single(ShaderStages::FRAGMENT, uniform_buffer::<Slice>(true)),
    );
    commands.insert_resource(NoisePipeline { layout });
}

/// One noise's pipeline: the shape noise where `shape`, the detail noise otherwise.
fn descriptor(layout: &BindGroupLayoutDescriptor, shape: bool) -> RenderPipelineDescriptor {
    let defs: Vec<ShaderDefVal> = if shape { vec!["SHAPE".into()] } else { Vec::new() };
    RenderPipelineDescriptor {
        label: Some(
            if shape { "abyss_cloud_shape_noise" } else { "abyss_cloud_detail_noise" }.into(),
        ),
        layout: vec![layout.clone()],
        vertex: VertexState {
            shader: NOISE_SHADER,
            shader_defs: defs.clone(),
            ..Default::default()
        },
        fragment: Some(FragmentState {
            shader: NOISE_SHADER,
            shader_defs: defs,
            targets: vec![Some(ColorTargetState {
                format: TextureFormat::R8Unorm,
                blend: None,
                write_mask: ColorWrites::ALL,
            })],
            ..Default::default()
        }),
        ..Default::default()
    }
}

/// Makes the engine's noise the first frame a camera draws clouds, once its pipelines are ready;
/// see the module's notes.
pub(crate) fn make(
    mut noise: ResMut<CloudNoise>,
    pipeline: Res<NoisePipeline>,
    cache: Res<PipelineCache>,
    device: Res<RenderDevice>,
    queue: Res<RenderQueue>,
    wanted: Query<(), With<ExtractedClouds>>,
    diagnostics: Option<Res<DiagnosticsRecorder>>,
) {
    if noise.made.is_some() || wanted.is_empty() {
        return;
    }
    let ids = *noise.pipelines.get_or_insert_with(|| {
        [
            cache.queue_render_pipeline(descriptor(&pipeline.layout, true)),
            cache.queue_render_pipeline(descriptor(&pipeline.layout, false)),
        ]
    });
    let (Some(shape_pipeline), Some(detail_pipeline)) =
        (cache.get_render_pipeline(ids[0]), cache.get_render_pipeline(ids[1]))
    else {
        return;
    };

    let texture = |side: u32, depth: u32, usage: TextureUsages, label: &'static str| {
        device.create_texture(&TextureDescriptor {
            label: Some(label),
            size: Extent3d { width: side, height: side, depth_or_array_layers: depth },
            mip_level_count: 1,
            sample_count: 1,
            dimension: if depth > 1 { TextureDimension::D3 } else { TextureDimension::D2 },
            format: TextureFormat::R8Unorm,
            usage,
            view_formats: &[],
        })
    };
    let kept = TextureUsages::TEXTURE_BINDING | TextureUsages::COPY_DST;
    let drawn = TextureUsages::RENDER_ATTACHMENT | TextureUsages::COPY_SRC;
    let shape = texture(SHAPE_SIDE, SHAPE_SIDE, kept, "abyss_cloud_shape_noise");
    let detail = texture(DETAIL_SIDE, DETAIL_SIDE, kept, "abyss_cloud_detail_noise");
    let shape_slice = texture(SHAPE_SIDE, 1, drawn, "abyss_cloud_shape_noise_slice");
    let detail_slice = texture(DETAIL_SIDE, 1, drawn, "abyss_cloud_detail_noise_slice");

    let mut slices = DynamicUniformBuffer::<Slice>::default();
    let mut offsets = |side: u32| -> Vec<u32> {
        (0..side)
            .map(|z| {
                slices.push(&Slice {
                    at: Vec4::new((z as f32 + 0.5) / side as f32, side as f32, 0.0, 0.0),
                })
            })
            .collect()
    };
    let shape_offsets = offsets(SHAPE_SIDE);
    let detail_offsets = offsets(DETAIL_SIDE);
    slices.write_buffer(&device, &queue);
    let Some(binding) = slices.binding() else {
        return;
    };
    let bind_group = device.create_bind_group(
        "abyss_cloud_noise_bind_group",
        &cache.get_bind_group_layout(&pipeline.layout),
        &BindGroupEntries::single(binding),
    );

    let volume =
        TextureViewDescriptor { dimension: Some(TextureViewDimension::D3), ..Default::default() };
    let mut encoder = device
        .create_command_encoder(&CommandEncoderDescriptor { label: Some("abyss_cloud_noise") });
    let diagnostics = diagnostics.as_deref();
    let span = diagnostics.time_span(&mut encoder, "abyss_cloud_noise");
    for (made, slice, side, drawn_with, offsets) in [
        (&shape, &shape_slice, SHAPE_SIDE, shape_pipeline, &shape_offsets),
        (&detail, &detail_slice, DETAIL_SIDE, detail_pipeline, &detail_offsets),
    ] {
        let view = slice.create_view(&TextureViewDescriptor::default());
        for (z, offset) in offsets.iter().enumerate() {
            let mut pass = encoder.begin_render_pass(&RenderPassDescriptor {
                label: Some("abyss_cloud_noise_slice"),
                color_attachments: &[Some(RenderPassColorAttachment {
                    view: &view,
                    depth_slice: None,
                    resolve_target: None,
                    ops: Operations {
                        load: LoadOp::Clear(Default::default()),
                        store: StoreOp::Store,
                    },
                })],
                depth_stencil_attachment: None,
                timestamp_writes: None,
                occlusion_query_set: None,
                multiview_mask: None,
            });
            pass.set_pipeline(drawn_with);
            pass.set_bind_group(0, &*bind_group, &[*offset]);
            pass.draw(0..3, 0..1);
            drop(pass);
            encoder.copy_texture_to_texture(
                slice.as_image_copy(),
                TexelCopyTextureInfo {
                    texture: made,
                    mip_level: 0,
                    origin: Origin3d { x: 0, y: 0, z: z as u32 },
                    aspect: TextureAspect::All,
                },
                Extent3d { width: side, height: side, depth_or_array_layers: 1 },
            );
        }
    }
    span.end(&mut encoder);
    queue.submit([encoder.finish()]);

    noise.made = Some(Made {
        shape: shape.create_view(&volume),
        detail: detail.create_view(&volume),
        _textures: [shape, detail],
    });
}
