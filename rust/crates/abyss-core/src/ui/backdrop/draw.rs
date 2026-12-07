//! What draws a [`BackdropFilter`]: each camera's picture copied and halved into a chain once a
//! frame, and each element drawn under its background from that chain.
//!
//! # The chain
//!
//! For each camera with an element to draw, after the camera's effects and before its interface
//! (Bevy draws the interface `.after(Core3dSystems::PostProcess).before(upscaling)`,
//! bevy_ui_render 0.20.1, `src/lib.rs:296-303`): the camera's picture copied as it is, then halved
//! again and again, each half read from the one before by thirteen weighed reads (`chain.wesl`).
//! Only as many halves as the most blurred element needs are made, so a camera whose glass is
//! barely blurred makes the copy alone; and none at all with no element to draw.
//!
//! # An element
//!
//! Drawn among the interface as Bevy draws its box shadows (`src/box_shadow.rs`): an item of the
//! interface's sorted phase, between the element's shadow and its background, so its own color,
//! border, picture and text are drawn over it (`glass.wesl`). Its blur reads the two pictures of
//! the chain it falls between, mixed: picture `n` holds about `0.75 x 2^n` pixels of spread, the
//! copy none ([`level`]). Being a picture of the camera's, what it covers of the interface below
//! it is covered, not blurred.

use bevy_app::{App, Plugin};
use bevy_asset::{Assets, Handle};
use bevy_camera::visibility::InheritedVisibility;
use bevy_core_pipeline::schedule::{Core2d, Core2dSystems, Core3d, Core3dSystems};
use bevy_ecs::prelude::*;
use bevy_ecs::system::SystemParamItem;
use bevy_ecs::system::lifetimeless::{Read, SRes};
use bevy_math::{Affine2, FloatOrd, Vec2};
use bevy_mesh::VertexBufferLayout;
use bevy_platform::collections::HashMap;
use bevy_render::render_phase::{
    AddRenderCommand, DrawFunctions, PhaseItem, PhaseItemExtraIndex, RenderCommand,
    RenderCommandResult, SetItemPipeline, TrackedRenderPass, ViewSortedRenderPhases,
};
use bevy_render::render_resource::binding_types::{sampler, texture_2d, uniform_buffer};
use bevy_render::render_resource::{
    BindGroup, BindGroupEntries, BindGroupLayoutDescriptor, BindGroupLayoutEntries, BlendState,
    BufferUsages, CachedRenderPipelineId, ColorTargetState, ColorWrites, Extent3d, FilterMode,
    FragmentState, IndexFormat, Operations, PipelineCache, RawBufferVec, RenderPassColorAttachment,
    RenderPassDescriptor, RenderPipelineDescriptor, Sampler, SamplerBindingType, SamplerDescriptor,
    ShaderStages, SpecializedRenderPipeline, SpecializedRenderPipelines, TextureDescriptor,
    TextureDimension, TextureFormat, TextureSampleType, TextureUsages, TextureView, VertexFormat,
    VertexState, VertexStepMode,
};
use bevy_render::renderer::{RenderContext, RenderDevice, RenderQueue, ViewQuery};
use bevy_render::sync_world::{MainEntity, TemporaryRenderEntity};
use bevy_render::texture::{CachedTexture, TextureCache};
use bevy_render::view::{ExtractedView, ViewTarget, ViewUniform, ViewUniformOffset, ViewUniforms};
use bevy_render::{
    Extract, ExtractSchedule, GpuResourceAppExt, Render, RenderApp, RenderStartup, RenderSystems,
};
use bevy_shader::Shader;
use bevy_ui::{
    CalculatedClip, ComputedNode, ComputedStackIndex, ComputedUiRenderTargetInfo,
    ComputedUiTargetCamera, ResolvedBorderRadius, UiGlobalTransform,
};
use bevy_ui_render::clipping::clip_polygon;
use bevy_ui_render::{RenderUiSystems, TransparentUi, UiCameraMap, UiCameraView, stack_z_offsets};
use bytemuck::{Pod, Zeroable};

use super::BackdropFilter;
use crate::ui::opacity::Faded;

/// How many pictures a camera's chain holds at most: its copy and seven halves, the last 1/128 of
/// its size across, which holds about 96 pixels of spread ([`level`]).
pub(crate) const LEVELS: usize = 8;

/// The smallest a half may be across, in pixels: one smaller holds nothing a larger one does not.
const SMALLEST: u32 = 2;

/// The shader that copies and halves a camera's picture.
const CHAIN_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("4d6f1c2a-93b8-4e57-a0c1-7e2b5f8d9a31");

/// The shader that draws an element from the chain.
const GLASS_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("b2e7a940-5c1d-4f83-9e26-0d4c8b1f7a53");

/// Where the element's own picture sorts among what Bevy draws of it: after its shadow and before
/// its background.
const SORT: f32 = (stack_z_offsets::BOX_SHADOW + stack_z_offsets::BACKGROUND_COLOR) * 0.5;

/// The corners of an element's rectangle, from its middle, in its own size, in the order Bevy's
/// interface draws them (bevy_ui_render 0.20.1, `src/lib.rs:2014-2019`).
const CORNERS: [Vec2; 4] =
    [Vec2::new(-0.5, -0.5), Vec2::new(0.5, -0.5), Vec2::new(0.5, 0.5), Vec2::new(-0.5, 0.5)];

/// Which picture of a chain a blur of `spread` screen pixels reads, between two: picture `n`
/// holds about `0.75 x 2^n` pixels of spread, from the copy's none; a spread smaller than the
/// first half's is a mix of the copy and it.
pub(crate) fn level(spread: f32) -> f32 {
    const FIRST: f32 = 1.5;
    if spread <= FIRST { (spread / FIRST).max(0.0) } else { (spread / (FIRST * 0.5)).log2() }
}

/// How many pictures a chain needs for an element whose blur reads `level`: up to the one past it.
pub(crate) fn needed(level: f32) -> usize {
    (level.ceil() as usize + 1).clamp(1, LEVELS)
}

/// How many pictures a chain of a picture `width` by `height` can hold, down to [`SMALLEST`].
pub(crate) fn fits(width: u32, height: u32) -> usize {
    let mut count = 1;
    while count < LEVELS && (width >> count) >= SMALLEST && (height >> count) >= SMALLEST {
        count += 1;
    }
    count
}

pub(crate) struct BackdropPlugin;

impl Plugin for BackdropPlugin {
    fn build(&self, app: &mut App) {
        let Some(render) = app.get_sub_app_mut(RenderApp) else {
            return;
        };
        render
            .add_render_command::<TransparentUi, DrawGlass>()
            .init_resource::<ExtractedBackdrops>()
            .init_gpu_resource::<GlassMeta>()
            .init_gpu_resource::<SpecializedRenderPipelines<ChainPipeline>>()
            .init_gpu_resource::<SpecializedRenderPipelines<GlassPipeline>>()
            .add_systems(RenderStartup, init_pipelines)
            .add_systems(ExtractSchedule, extract.after(RenderUiSystems::ExtractCameraViews))
            .add_systems(
                Render,
                (
                    queue.in_set(RenderSystems::Queue),
                    prepare_chains.in_set(RenderSystems::PrepareResources),
                    (prepare_groups, prepare_glass)
                        .chain()
                        .in_set(RenderSystems::PrepareBindGroups),
                ),
            )
            .add_systems(
                Core3d,
                blur_behind.after(Core3dSystems::PostProcess).before(bevy_ui_render::ui_pass),
            )
            .add_systems(
                Core2d,
                blur_behind.after(Core2dSystems::PostProcess).before(bevy_ui_render::ui_pass),
            );
    }

    fn finish(&self, app: &mut App) {
        // Last, after every plugin that might have made the collection again, as the 2D lights'
        // shader is put (`crate::light2d::draw`).
        if let Some(mut shaders) = app.world_mut().get_resource_mut::<Assets<Shader>>() {
            shaders
                .insert(
                    CHAIN_SHADER.id(),
                    Shader::from_wesl(
                        include_str!("chain.wesl"),
                        "embedded://abyss_core/backdrop_chain.wesl",
                    ),
                )
                .ok();
            shaders
                .insert(
                    GLASS_SHADER.id(),
                    Shader::from_wesl(
                        include_str!("glass.wesl"),
                        "embedded://abyss_core/backdrop_glass.wesl",
                    ),
                )
                .ok();
        }
    }
}

/// One element to draw, as the render world is given it.
pub(crate) struct ExtractedBackdrop {
    /// What it is drawn as: an entity of the render world's, gone at the frame's end.
    pub(crate) entity: Entity,
    pub(crate) main: MainEntity,
    /// The camera that draws it, in the render world.
    pub(crate) camera: Entity,
    pub(crate) stack_index: u32,
    pub(crate) transform: Affine2,
    /// Its size in the screen's pixels.
    pub(crate) size: Vec2,
    pub(crate) radius: ResolvedBorderRadius,
    pub(crate) clip: Option<CalculatedClip>,
    /// Which picture of the chain its blur reads ([`level`]).
    pub(crate) level: f32,
    pub(crate) saturation: f32,
    pub(crate) brightness: f32,
    /// Its liquid glass's rim, in the screen's pixels.
    pub(crate) rim: f32,
    /// What its opacity, and every one above it, fade it by.
    pub(crate) alpha: f32,
}

/// The elements to draw this frame.
#[derive(Resource, Default)]
pub(crate) struct ExtractedBackdrops {
    pub(crate) items: Vec<ExtractedBackdrop>,
}

/// Every element drawn with a backdrop filter that does something, each frame: few elements are,
/// and an element's picture changes as everything behind it does.
#[allow(clippy::type_complexity, reason = "what draws an element, as Bevy writes a query of it")]
fn extract(
    mut commands: Commands,
    mut extracted: ResMut<ExtractedBackdrops>,
    elements: Extract<
        Query<(
            Entity,
            &BackdropFilter,
            &ComputedNode,
            &ComputedStackIndex,
            &UiGlobalTransform,
            &InheritedVisibility,
            Option<&CalculatedClip>,
            &ComputedUiTargetCamera,
            &ComputedUiRenderTargetInfo,
        )>,
    >,
    faded: Extract<Option<Res<Faded>>>,
    camera_map: Extract<UiCameraMap>,
) {
    extracted.items.clear();
    let mut mapping = camera_map.get_mapper();
    for (entity, filter, node, stack, transform, visibility, clip, camera, target) in &elements {
        if !visibility.get() || filter.is_nothing() || node.is_empty() {
            continue;
        }
        let alpha = faded.as_ref().and_then(|faded| faded.0.get(&entity).copied()).unwrap_or(1.0);
        if alpha <= 0.0 {
            continue;
        }
        let Some(camera) = mapping.map(camera) else {
            continue;
        };
        let scale = target.scale_factor();
        extracted.items.push(ExtractedBackdrop {
            entity: commands.spawn(TemporaryRenderEntity::default()).id(),
            main: MainEntity::from(entity),
            camera,
            stack_index: stack.0,
            transform: Affine2::from(transform),
            size: node.size(),
            radius: node.border_radius,
            clip: clip.cloned(),
            level: level(filter.blur.max(0.0) * scale),
            saturation: filter.saturation.max(0.0),
            brightness: filter.brightness.max(0.0),
            rim: filter.liquid.max(0.0) * scale,
            alpha,
        });
    }
}

/// What copies and halves a camera's picture: its source and the sampler that reads it.
#[derive(Resource)]
pub(crate) struct ChainPipeline {
    layout: BindGroupLayoutDescriptor,
    sampler: Sampler,
}

/// What draws an element: the view's uniform, and the chain.
#[derive(Resource)]
pub(crate) struct GlassPipeline {
    view_layout: BindGroupLayoutDescriptor,
    chain_layout: BindGroupLayoutDescriptor,
}

fn init_pipelines(mut commands: Commands, device: Res<RenderDevice>) {
    let filterable = || texture_2d(TextureSampleType::Float { filterable: true });
    let layout = BindGroupLayoutDescriptor::new(
        "abyss_backdrop_chain_layout",
        &BindGroupLayoutEntries::sequential(
            ShaderStages::FRAGMENT,
            (filterable(), sampler(SamplerBindingType::Filtering)),
        ),
    );
    let view_layout = BindGroupLayoutDescriptor::new(
        "abyss_backdrop_view_layout",
        &BindGroupLayoutEntries::single(
            ShaderStages::VERTEX_FRAGMENT,
            uniform_buffer::<ViewUniform>(true),
        ),
    );
    let chain_layout = BindGroupLayoutDescriptor::new(
        "abyss_backdrop_glass_layout",
        &BindGroupLayoutEntries::sequential(
            ShaderStages::FRAGMENT,
            (
                filterable(),
                filterable(),
                filterable(),
                filterable(),
                filterable(),
                filterable(),
                filterable(),
                filterable(),
                sampler(SamplerBindingType::Filtering),
            ),
        ),
    );
    let sampler = device.create_sampler(&SamplerDescriptor {
        label: Some("abyss_backdrop_sampler"),
        mag_filter: FilterMode::Linear,
        min_filter: FilterMode::Linear,
        ..Default::default()
    });
    commands.insert_resource(ChainPipeline { layout, sampler });
    commands.insert_resource(GlassPipeline { view_layout, chain_layout });
}

/// Which chain pass: the copy, or a half; into a picture of what format.
#[derive(Clone, Copy, PartialEq, Eq, Hash)]
pub(crate) struct ChainKey {
    format: TextureFormat,
    halve: bool,
}

impl SpecializedRenderPipeline for ChainPipeline {
    type Key = ChainKey;

    fn specialize(&self, key: Self::Key) -> RenderPipelineDescriptor {
        RenderPipelineDescriptor {
            label: Some("abyss_backdrop_chain".into()),
            layout: vec![self.layout.clone()],
            vertex: VertexState {
                shader: CHAIN_SHADER,
                shader_defs: Vec::new(),
                entry_point: Some("over".into()),
                constants: Vec::new(),
                buffers: Vec::new(),
            },
            fragment: Some(FragmentState {
                shader: CHAIN_SHADER,
                shader_defs: Vec::new(),
                entry_point: Some(if key.halve { "halve" } else { "copy" }.into()),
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

impl SpecializedRenderPipeline for GlassPipeline {
    type Key = TextureFormat;

    fn specialize(&self, format: Self::Key) -> RenderPipelineDescriptor {
        let vertices = VertexBufferLayout::from_vertex_formats(
            VertexStepMode::Vertex,
            vec![
                // Where, in the interface's pixels.
                VertexFormat::Float32x3,
                // Where on the element, from its top left corner to its bottom right.
                VertexFormat::Float32x2,
                // Its size.
                VertexFormat::Float32x2,
                // Its corners' radii across, then down: top left, top right, bottom right, bottom
                // left.
                VertexFormat::Float32x4,
                VertexFormat::Float32x4,
                // Its blur's picture, saturation, brightness and rim.
                VertexFormat::Float32x4,
                // Its own axes on the screen.
                VertexFormat::Float32x4,
                // How see-through, and its chain's last picture.
                VertexFormat::Float32x2,
            ],
        );
        RenderPipelineDescriptor {
            label: Some("abyss_backdrop_glass".into()),
            layout: vec![self.view_layout.clone(), self.chain_layout.clone()],
            vertex: VertexState {
                shader: GLASS_SHADER,
                shader_defs: Vec::new(),
                entry_point: Some("glass_vertex".into()),
                constants: Vec::new(),
                buffers: vec![vertices],
            },
            fragment: Some(FragmentState {
                shader: GLASS_SHADER,
                shader_defs: Vec::new(),
                entry_point: Some("glass_fragment".into()),
                constants: Vec::new(),
                targets: vec![Some(ColorTargetState {
                    format,
                    blend: Some(BlendState::ALPHA_BLENDING),
                    write_mask: ColorWrites::ALL,
                })],
            }),
            ..Default::default()
        }
    }
}

/// A camera's chain: its copy, then each half, as many as its most blurred element needs; and the
/// pipelines that make them.
#[derive(Component)]
pub(crate) struct BackdropChain {
    levels: Vec<CachedTexture>,
    copy: CachedRenderPipelineId,
    halve: CachedRenderPipelineId,
}

/// Gives each camera with an element to draw its chain this frame, and takes it from one with none.
#[allow(clippy::too_many_arguments, reason = "what a camera's chain is made of")]
fn prepare_chains(
    mut commands: Commands,
    mut cache: ResMut<TextureCache>,
    device: Res<RenderDevice>,
    pipeline_cache: Res<PipelineCache>,
    pipeline: Res<ChainPipeline>,
    mut pipelines: ResMut<SpecializedRenderPipelines<ChainPipeline>>,
    extracted: Res<ExtractedBackdrops>,
    views: Query<(Entity, &ViewTarget, Has<BackdropChain>)>,
) {
    for (entity, target, had) in &views {
        let wanted = extracted
            .items
            .iter()
            .filter(|item| item.camera == entity)
            .map(|item| needed(item.level))
            .max();
        let Some(wanted) = wanted else {
            if had {
                commands.entity(entity).remove::<BackdropChain>();
            }
            continue;
        };
        let size = target.main_texture().size();
        let format = target.main_texture_format();
        let count = wanted.min(fits(size.width, size.height));
        let levels = (0..count)
            .map(|at| {
                cache.get(
                    &device,
                    TextureDescriptor {
                        label: Some("abyss_backdrop_level"),
                        size: Extent3d {
                            width: (size.width >> at).max(1),
                            height: (size.height >> at).max(1),
                            depth_or_array_layers: 1,
                        },
                        mip_level_count: 1,
                        sample_count: 1,
                        dimension: TextureDimension::D2,
                        format,
                        usage: TextureUsages::RENDER_ATTACHMENT | TextureUsages::TEXTURE_BINDING,
                        view_formats: &[],
                    },
                )
            })
            .collect();
        let copy =
            pipelines.specialize(&pipeline_cache, &pipeline, ChainKey { format, halve: false });
        let halve =
            pipelines.specialize(&pipeline_cache, &pipeline, ChainKey { format, halve: true });
        commands.entity(entity).insert(BackdropChain { levels, copy, halve });
    }
}

/// What a camera's chain is read through: by each half, the picture before it; and by its
/// elements, all of it.
#[derive(Component)]
pub(crate) struct BackdropGroups {
    halves: Vec<BindGroup>,
    glass: BindGroup,
}

fn prepare_groups(
    mut commands: Commands,
    device: Res<RenderDevice>,
    pipeline_cache: Res<PipelineCache>,
    chain_pipeline: Res<ChainPipeline>,
    glass_pipeline: Res<GlassPipeline>,
    chains: Query<(Entity, &BackdropChain)>,
) {
    let chain_layout = pipeline_cache.get_bind_group_layout(&chain_pipeline.layout);
    let glass_layout = pipeline_cache.get_bind_group_layout(&glass_pipeline.chain_layout);
    for (entity, chain) in &chains {
        let halves = chain
            .levels
            .windows(2)
            .map(|pair| {
                device.create_bind_group(
                    "abyss_backdrop_half_group",
                    &chain_layout,
                    &BindGroupEntries::sequential((&pair[0].default_view, &chain_pipeline.sampler)),
                )
            })
            .collect();
        // A chain shorter than the shader's eight is read past its end as its copy, which nothing
        // reads, as an element's blur stops at the chain's last.
        let view = |at: usize| -> &TextureView {
            &chain.levels.get(at).unwrap_or(&chain.levels[0]).default_view
        };
        let glass = device.create_bind_group(
            "abyss_backdrop_glass_group",
            &glass_layout,
            &BindGroupEntries::sequential((
                view(0),
                view(1),
                view(2),
                view(3),
                view(4),
                view(5),
                view(6),
                view(7),
                &chain_pipeline.sampler,
            )),
        );
        commands.entity(entity).insert(BackdropGroups { halves, glass });
    }
}

/// Copies a camera's picture as its effects left it into its chain's first, then halves it into
/// each next: before the camera's interface is drawn over it.
fn blur_behind(
    view: ViewQuery<(&ViewTarget, &BackdropChain, &BackdropGroups)>,
    pipeline_cache: Res<PipelineCache>,
    pipeline: Res<ChainPipeline>,
    mut ctx: RenderContext,
) {
    let (target, chain, groups) = view.into_inner();
    let (Some(copy), Some(halve)) = (
        pipeline_cache.get_render_pipeline(chain.copy),
        pipeline_cache.get_render_pipeline(chain.halve),
    ) else {
        return;
    };
    // Made each frame: a camera's effects pass its picture between two textures, and which holds
    // it now is known only here.
    let source = ctx.render_device().create_bind_group(
        "abyss_backdrop_copy_group",
        &pipeline_cache.get_bind_group_layout(&pipeline.layout),
        &BindGroupEntries::sequential((target.main_texture_view(), &pipeline.sampler)),
    );
    let encoder = ctx.command_encoder();
    encoder.push_debug_group("abyss_backdrop_chain");
    for (at, level) in chain.levels.iter().enumerate() {
        let mut pass = encoder.begin_render_pass(&RenderPassDescriptor {
            label: Some("abyss_backdrop_level"),
            color_attachments: &[Some(RenderPassColorAttachment {
                view: &level.default_view,
                depth_slice: None,
                resolve_target: None,
                ops: Operations::default(),
            })],
            depth_stencil_attachment: None,
            timestamp_writes: None,
            occlusion_query_set: None,
            multiview_mask: None,
        });
        if at == 0 {
            pass.set_pipeline(copy);
            pass.set_bind_group(0, &source, &[]);
        } else {
            pass.set_pipeline(halve);
            pass.set_bind_group(0, &groups.halves[at - 1], &[]);
        }
        pass.draw(0..3, 0..1);
    }
    encoder.pop_debug_group();
}

/// Puts each element among the interface its camera draws, between its shadow and its background.
#[allow(clippy::too_many_arguments, reason = "what puts an element among the interface")]
fn queue(
    extracted: Res<ExtractedBackdrops>,
    glass: Res<GlassPipeline>,
    mut pipelines: ResMut<SpecializedRenderPipelines<GlassPipeline>>,
    pipeline_cache: Res<PipelineCache>,
    mut phases: ResMut<ViewSortedRenderPhases<TransparentUi>>,
    cameras: Query<&UiCameraView, With<ExtractedView>>,
    views: Query<&ExtractedView>,
    draw_functions: Res<DrawFunctions<TransparentUi>>,
) {
    let draw = draw_functions.read().id::<DrawGlass>();
    for item in &extracted.items {
        let Ok(ui_view) = cameras.get(item.camera) else {
            continue;
        };
        let Ok(view) = views.get(ui_view.0) else {
            continue;
        };
        let Some(phase) = phases.get_mut(&view.retained_view_entity) else {
            continue;
        };
        let pipeline = pipelines.specialize(&pipeline_cache, &glass, view.target_format);
        phase.add_transient(TransparentUi {
            draw_function: draw,
            pipeline,
            entity: (item.entity, item.main),
            sort_key: FloatOrd(item.stack_index as f32 + SORT),
            batch_range: 0..0,
            extra_index: PhaseItemExtraIndex::None,
            indexed: true,
        });
    }
}

#[repr(C)]
#[derive(Copy, Clone, Pod, Zeroable)]
struct GlassVertex {
    position: [f32; 3],
    uv: [f32; 2],
    size: [f32; 2],
    radius: [[f32; 4]; 2],
    look: [f32; 4],
    axes: [f32; 4],
    extra: [f32; 2],
}

/// Every element's corners this frame, and the view's bind group.
#[derive(Resource)]
pub(crate) struct GlassMeta {
    vertices: RawBufferVec<GlassVertex>,
    indices: RawBufferVec<u32>,
    view_group: Option<BindGroup>,
}

impl Default for GlassMeta {
    fn default() -> Self {
        Self {
            vertices: RawBufferVec::new(BufferUsages::VERTEX),
            indices: RawBufferVec::new(BufferUsages::INDEX),
            view_group: None,
        }
    }
}

/// What one element is drawn by: its corners' range of the indices, and its camera's chain.
#[derive(Component)]
pub(crate) struct GlassBatch {
    range: std::ops::Range<u32>,
    chain: BindGroup,
}

/// Writes each element's corners, clipped as Bevy clips a shadow, and gives it what it is drawn by.
#[allow(clippy::too_many_arguments, reason = "what an element is drawn with")]
fn prepare_glass(
    mut commands: Commands,
    device: Res<RenderDevice>,
    render_queue: Res<RenderQueue>,
    pipeline_cache: Res<PipelineCache>,
    glass: Res<GlassPipeline>,
    mut meta: ResMut<GlassMeta>,
    extracted: Res<ExtractedBackdrops>,
    view_uniforms: Res<ViewUniforms>,
    chains: Query<(&BackdropChain, &BackdropGroups)>,
    mut phases: ResMut<ViewSortedRenderPhases<TransparentUi>>,
) {
    let Some(view_binding) = view_uniforms.uniforms.binding() else {
        return;
    };
    meta.vertices.clear();
    meta.indices.clear();
    if extracted.items.is_empty() {
        return;
    }
    meta.view_group = Some(device.create_bind_group(
        "abyss_backdrop_view_group",
        &pipeline_cache.get_bind_group_layout(&glass.view_layout),
        &BindGroupEntries::single(view_binding),
    ));
    let by_entity: HashMap<Entity, &ExtractedBackdrop> =
        extracted.items.iter().map(|item| (item.entity, item)).collect();
    let mut batches = Vec::with_capacity(extracted.items.len());
    let mut vertex_count = 0u32;
    let mut index_count = 0u32;
    for phase in phases.values_mut() {
        for at in 0..phase.items.len() {
            let entity = phase.items[at].entity();
            let Some(item) = by_entity.get(&entity) else {
                continue;
            };
            let Ok((chain, groups)) = chains.get(item.camera) else {
                continue;
            };
            let positions =
                CORNERS.map(|corner| item.transform.transform_point2(corner * item.size));
            let uvs = [Vec2::ZERO, Vec2::X, Vec2::ONE, Vec2::Y];
            let corners = clip_polygon(
                item.clip.as_ref(),
                &[
                    (positions[0], uvs[0]),
                    (positions[1], uvs[1]),
                    (positions[2], uvs[2]),
                    (positions[3], uvs[3]),
                ],
                Vec2::lerp,
            );
            if corners.len() < 3 {
                continue;
            }
            let last = (chain.levels.len() - 1) as f32;
            let axes = item.transform.matrix2;
            for (position, uv) in &corners {
                meta.vertices.push(GlassVertex {
                    position: position.extend(0.0).into(),
                    uv: (*uv).into(),
                    size: item.size.into(),
                    radius: item.radius.into(),
                    look: [item.level.min(last), item.saturation, item.brightness, item.rim],
                    axes: [axes.x_axis.x, axes.x_axis.y, axes.y_axis.x, axes.y_axis.y],
                    extra: [item.alpha, last],
                });
            }
            let first = index_count;
            for fan in 1..corners.len() as u32 - 1 {
                meta.indices.push(vertex_count);
                meta.indices.push(vertex_count + fan);
                meta.indices.push(vertex_count + fan + 1);
                index_count += 3;
            }
            vertex_count += corners.len() as u32;
            batches.push((
                entity,
                GlassBatch { range: first..index_count, chain: groups.glass.clone() },
            ));
            // Each drawn alone, as a shadow is.
            *phase.items[at].batch_range_mut() = at as u32..at as u32 + 1;
        }
    }
    meta.vertices.write_buffer(&device, &render_queue);
    meta.indices.write_buffer(&device, &render_queue);
    commands.try_insert_batch(batches);
}

pub(crate) type DrawGlass = (SetItemPipeline, SetGlassView<0>, SetGlassChain<1>, DrawGlassItem);

pub(crate) struct SetGlassView<const I: usize>;

impl<P: PhaseItem, const I: usize> RenderCommand<P> for SetGlassView<I> {
    type Param = SRes<GlassMeta>;
    type ViewQuery = Read<ViewUniformOffset>;
    type ItemQuery = ();

    fn render<'w>(
        _item: &P,
        offset: &'w ViewUniformOffset,
        _entity: Option<()>,
        meta: SystemParamItem<'w, '_, Self::Param>,
        pass: &mut TrackedRenderPass<'w>,
    ) -> RenderCommandResult {
        let Some(group) = meta.into_inner().view_group.as_ref() else {
            return RenderCommandResult::Failure("the backdrop's view bind group is not made");
        };
        pass.set_bind_group(I, group, &[offset.offset]);
        RenderCommandResult::Success
    }
}

pub(crate) struct SetGlassChain<const I: usize>;

impl<P: PhaseItem, const I: usize> RenderCommand<P> for SetGlassChain<I> {
    type Param = ();
    type ViewQuery = ();
    type ItemQuery = Read<GlassBatch>;

    fn render<'w>(
        _item: &P,
        _view: (),
        batch: Option<&'w GlassBatch>,
        _param: SystemParamItem<'w, '_, Self::Param>,
        pass: &mut TrackedRenderPass<'w>,
    ) -> RenderCommandResult {
        let Some(batch) = batch else {
            return RenderCommandResult::Skip;
        };
        pass.set_bind_group(I, &batch.chain, &[]);
        RenderCommandResult::Success
    }
}

pub(crate) struct DrawGlassItem;

impl<P: PhaseItem> RenderCommand<P> for DrawGlassItem {
    type Param = SRes<GlassMeta>;
    type ViewQuery = ();
    type ItemQuery = Read<GlassBatch>;

    fn render<'w>(
        _item: &P,
        _view: (),
        batch: Option<&'w GlassBatch>,
        meta: SystemParamItem<'w, '_, Self::Param>,
        pass: &mut TrackedRenderPass<'w>,
    ) -> RenderCommandResult {
        let Some(batch) = batch else {
            return RenderCommandResult::Skip;
        };
        let meta = meta.into_inner();
        let (Some(vertices), Some(indices)) = (meta.vertices.buffer(), meta.indices.buffer())
        else {
            return RenderCommandResult::Failure("the backdrop's corners are not written");
        };
        pass.set_vertex_buffer(0, vertices.slice(..));
        pass.set_index_buffer(indices.slice(..), IndexFormat::Uint32);
        pass.draw_indexed(batch.range.clone(), 0, 0..1);
        RenderCommandResult::Success
    }
}

#[cfg(test)]
mod tests;
