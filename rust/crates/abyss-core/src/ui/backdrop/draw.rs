//! What draws a [`BackdropFilter`]: each camera's picture copied and halved into a chain once a
//! frame, the interface drawn in parts with a copy of its own between them where an element shows
//! the interface under it, and each element drawn under its background from the chain it reads.
//!
//! # The chain
//!
//! For each camera with an element over the scene alone, after the camera's effects and before its
//! interface (Bevy draws the interface `.after(Core3dSystems::PostProcess).before(upscaling)`,
//! bevy_ui_render 0.20.1, `src/lib.rs:296-303`): the camera's picture copied as it is, then halved
//! again and again, each half read from the one before by thirteen weighed reads (`chain.wesl`).
//! Only as many halves as the most blurred element needs are made, so a camera whose glass is
//! barely blurred makes the copy alone; and none at all with no element to draw.
//!
//! # The interface in parts
//!
//! For a camera with an element that shows the interface under it ([`layers`]): its interface is
//! drawn here, before Bevy's own pass, in parts cut just before each copy's first element
//! ([`cuts`]), each copy made between two of them, of its area alone ([`shrunk`]); and Bevy's pass
//! is then given nothing more to draw ([`forget_layered`]). A camera with no such element is drawn
//! by Bevy alone, in one pass, as it is with no glass.
//!
//! # An element
//!
//! Drawn among the interface as Bevy draws its box shadows (`src/box_shadow.rs`): an item of the
//! interface's sorted phase, between the element's shadow and its background, so its own color,
//! border, picture and text are drawn over it (`glass.wesl`). Its blur reads the two pictures of
//! the chain it falls between, mixed: picture `n` spreads about `2^n` pixels, as a Gaussian of that
//! standard deviation does, the copy none ([`SPREADS`], [`level`]).

use std::sync::atomic::{AtomicBool, Ordering};

use bevy_app::{App, Plugin};
use bevy_asset::{Assets, Handle};
use bevy_camera::visibility::InheritedVisibility;
use bevy_color::Alpha;
use bevy_core_pipeline::schedule::{Core2d, Core2dSystems, Core3d, Core3dSystems};
use bevy_ecs::prelude::*;
use bevy_ecs::system::SystemParamItem;
use bevy_ecs::system::lifetimeless::{Read, SRes};

use bevy_math::{Affine2, FloatOrd, Rect, URect, UVec2, Vec2};
use bevy_mesh::VertexBufferLayout;
use bevy_platform::collections::HashMap;
use bevy_render::camera::ExtractedCamera;
use bevy_render::diagnostic::RecordDiagnostics;
use bevy_render::render_phase::{
    AddRenderCommand, DrawFunctions, PhaseItem, PhaseItemExtraIndex, RenderCommand,
    RenderCommandResult, SetItemPipeline, TrackedRenderPass, ViewSortedRenderPhases,
};
use bevy_render::render_resource::binding_types::{sampler, texture_2d, uniform_buffer};
use bevy_render::render_resource::{
    BindGroup, BindGroupEntries, BindGroupLayoutDescriptor, BindGroupLayoutEntries, BlendState,
    BufferUsages, CachedRenderPipelineId, ColorTargetState, ColorWrites, Extent3d, FilterMode,
    FragmentState, IndexFormat, Operations, PipelineCache, RawBufferVec, RenderPassColorAttachment,
    RenderPassDescriptor, RenderPipeline, RenderPipelineDescriptor, Sampler, SamplerBindingType,
    SamplerDescriptor, ShaderStages, SpecializedRenderPipeline, SpecializedRenderPipelines,
    TextureDescriptor, TextureDimension, TextureFormat, TextureSampleType, TextureUsages,
    TextureView, VertexFormat, VertexState, VertexStepMode,
};
use bevy_render::renderer::{RenderContext, RenderDevice, RenderQueue, ViewQuery};
use bevy_render::sync_world::{MainEntity, TemporaryRenderEntity};
use bevy_render::texture::{CachedTexture, TextureCache};
use bevy_render::view::{ExtractedView, ViewTarget, ViewUniform, ViewUniformOffset, ViewUniforms};
use bevy_render::{
    Extract, ExtractSchedule, GpuResourceAppExt, Render, RenderApp, RenderStartup, RenderSystems,
};
use bevy_shader::Shader;
use bevy_ui::widget::{ImageNode, Text};
use bevy_ui::{
    BackgroundColor, BackgroundGradient, BorderColor, BorderGradient, BoxShadow, CalculatedClip,
    ComputedNode, ComputedStackIndex, ComputedUiRenderTargetInfo, ComputedUiTargetCamera,
    ResolvedBorderRadius, UiGlobalTransform,
};
use bevy_ui_render::clipping::clip_polygon;
use bevy_ui_render::ui_material::MaterialNode;
use bevy_ui_render::{RenderUiSystems, TransparentUi, UiCameraMap, UiCameraView, stack_z_offsets};
use bytemuck::{Pod, Zeroable};

use super::layers::{self, Drawn};
use super::{BackdropFilter, BackdropSettings, BackdropSource};
use crate::shading::ShaderMaterial;
use crate::ui::opacity::Faded;

/// How many pictures a camera's chain holds at most: its copy and seven halves, the last 1/128 of
/// its size across, which spreads about 126 pixels ([`SPREADS`]).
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

/// How far each picture of a chain spreads what is behind, in screen pixels, from the copy's none:
/// a step drawn through picture `n` rises from 15.9% to 84.1% of the way over twice this, as one
/// blurred by a Gaussian of this standard deviation does - which is what CSS's `blur()` names, and
/// what a browser draws. About `2^n`, as each picture is half the one before; measured through
/// `chain.wesl`'s halving and `glass.wesl`'s read, as `a_blur_spreads_as_far_as_a_browsers` does.
pub(crate) const SPREADS: [f32; LEVELS] = [0.0, 1.88, 3.89, 7.85, 15.74, 31.51, 63.03, 126.07];

/// Which picture of a chain a blur whose Gaussian's standard deviation is `spread` screen pixels
/// reads, between two ([`SPREADS`]): a spread smaller than the first half's is a mix of the copy
/// and it; past it, the two pictures it falls between are mixed by how many doublings it is past
/// the first, which a step drawn so rises over within about a percent of the spread asked for
/// (mixed by their spreads alone, it was 6% short between two, and by their variances 12%).
pub(crate) fn level(spread: f32) -> f32 {
    let spread = spread.max(0.0);
    if spread <= SPREADS[1] {
        return spread / SPREADS[1];
    }

    let last = LEVELS - 1;
    let below = SPREADS.iter().rposition(|&each| each <= spread).unwrap_or(1).min(last);
    if below == last {
        return last as f32 + (spread / SPREADS[last]).log2();
    }

    below as f32 + (spread / SPREADS[below]).log2() / (SPREADS[below + 1] / SPREADS[below]).log2()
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
                (blur_behind, draw_layered, forget_layered)
                    .chain()
                    .after(Core3dSystems::PostProcess)
                    .before(bevy_ui_render::ui_pass),
            )
            .add_systems(
                Core2d,
                (blur_behind, draw_layered, forget_layered)
                    .chain()
                    .after(Core2dSystems::PostProcess)
                    .before(bevy_ui_render::ui_pass),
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
    /// The area it reads the picture behind it in, in the screen's pixels ([`layers::reach`]).
    pub(crate) area: Rect,
    /// The last thing of the interface drawn under it, by its place in the order: none where it
    /// shows the scene alone, or nothing of the interface is under it ([`layers::under`]).
    pub(crate) under: Option<u32>,
    /// Which of its camera's copies it reads: none for the camera's chain ([`layers::plan`]).
    pub(crate) reads: Option<usize>,
}

/// The elements to draw this frame.
#[derive(Resource, Default)]
pub(crate) struct ExtractedBackdrops {
    pub(crate) items: Vec<ExtractedBackdrop>,
}

/// What of the interface is looked at for whether it draws something an element showing what is
/// under it would show: where it is, and each thing it could draw.
type Drawing = (
    Entity,
    &'static ComputedNode,
    &'static ComputedStackIndex,
    &'static UiGlobalTransform,
    &'static InheritedVisibility,
    &'static ComputedUiTargetCamera,
    Option<&'static CalculatedClip>,
    (
        Option<&'static BackgroundColor>,
        Option<&'static BorderColor>,
        Has<Text>,
        Has<ImageNode>,
        Has<BoxShadow>,
        Has<BackgroundGradient>,
        Has<BorderGradient>,
        Has<MaterialNode<ShaderMaterial>>,
        Option<&'static BackdropFilter>,
    ),
);

/// How far past an element's box its shadow may be drawn, in the screen's pixels: what is under an
/// element is looked for that far around a shadowed one.
const SHADOW_REACH: f32 = 64.0;

/// Every element drawn with a backdrop filter that does something, each frame: few elements are,
/// and an element's picture changes as everything behind it does. Each that shows everything behind
/// it, where the player's settings let it, is given the last thing of its camera's interface drawn
/// under it; the interface is looked through only where one such element is.
#[allow(clippy::type_complexity, reason = "what draws an element, as Bevy writes a query of it")]
#[allow(
    clippy::too_many_arguments,
    reason = "the elements, the interface under them and how they are"
)]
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
    drawing: Extract<Query<Drawing>>,
    settings: Extract<Option<Res<BackdropSettings>>>,
    faded: Extract<Option<Res<Faded>>>,
    camera_map: Extract<UiCameraMap>,
) {
    extracted.items.clear();
    let shows_interface = settings.as_ref().is_none_or(|settings| settings.shows_interface);
    let faded_by = |entity: Entity| {
        faded.as_ref().and_then(|faded| faded.0.get(&entity).copied()).unwrap_or(1.0)
    };
    let mut mapping = camera_map.get_mapper();
    // What of the interface draws, gathered once a frame where an element would read it.
    let mut drawn: Option<Vec<Drawn<Entity>>> = None;
    for (entity, filter, node, stack, transform, visibility, clip, camera, target) in &elements {
        if !visibility.get() || filter.is_nothing() || node.is_empty() {
            continue;
        }
        let alpha = faded_by(entity);
        if alpha <= 0.0 {
            continue;
        }
        let Some(main_camera) = camera.get() else {
            continue;
        };
        let Some(render_camera) = mapping.map(camera) else {
            continue;
        };
        let scale = target.scale_factor();
        let transform = Affine2::from(transform);
        let level = level(filter.blur.max(0.0) * scale);
        let rim = filter.liquid.max(0.0) * scale;
        let shown = clipped(layers::placed(transform, node.size()), clip);
        let under = shown
            .filter(|_| shows_interface && filter.source == BackdropSource::All)
            .and_then(|shown| {
                let drawn = drawn.get_or_insert_with(|| drawing_of(&drawing, &faded_by));
                layers::under(&main_camera, stack.0, shown, drawn)
            });
        extracted.items.push(ExtractedBackdrop {
            entity: commands.spawn(TemporaryRenderEntity::default()).id(),
            main: MainEntity::from(entity),
            camera: render_camera,
            stack_index: stack.0,
            transform,
            size: node.size(),
            radius: node.border_radius,
            clip: clip.cloned(),
            level,
            saturation: filter.saturation.max(0.0),
            brightness: filter.brightness.max(0.0),
            rim,
            alpha,
            area: layers::reach(transform, node.size(), level, rim),
            under,
            reads: None,
        });
    }
}

/// What of the interface draws something, seen, and not faded out: where each is, clipped, by its
/// camera and its place in the order.
fn drawing_of(drawing: &Query<Drawing>, faded_by: &dyn Fn(Entity) -> f32) -> Vec<Drawn<Entity>> {
    let mut drawn = Vec::new();
    for (entity, node, stack, transform, visibility, camera, clip, looks) in drawing {
        let (background, border, text, image, shadow, gradient, border_gradient, material, filter) =
            looks;
        let bordered =
            node.border.min_inset.max_element() > 0.0 || node.border.max_inset.max_element() > 0.0;
        let draws = background.is_some_and(|color| color.0.alpha() > 0.0)
            || border.is_some_and(|color| {
                bordered
                    && [color.top, color.right, color.bottom, color.left]
                        .iter()
                        .any(|side| side.alpha() > 0.0)
            })
            || node.outline_width() > 0.0
            || text
            || image
            || shadow
            || gradient
            || border_gradient
            || material
            || filter.is_some_and(|filter| !filter.is_nothing());
        if !draws || !visibility.get() || node.is_empty() || faded_by(entity) <= 0.0 {
            continue;
        }
        let Some(camera) = camera.get() else {
            continue;
        };
        let mut grow = if shadow { SHADOW_REACH } else { 0.0 };
        if node.outline_width() > 0.0 {
            grow = grow.max(node.outline_width() + node.outline_offset().max(0.0));
        }
        let area = layers::placed(Affine2::from(transform), node.size()).inflate(grow);
        if let Some(area) = clipped(area, clip) {
            drawn.push(Drawn { camera, stack: stack.0, area });
        }
    }
    drawn
}

/// The smallest rectangle holding what `clip` leaves of `area`, as Bevy clips what it draws: none
/// where it leaves nothing.
fn clipped(area: Rect, clip: Option<&CalculatedClip>) -> Option<Rect> {
    let corners =
        [area.min, Vec2::new(area.max.x, area.min.y), area.max, Vec2::new(area.min.x, area.max.y)];
    let left = clip_polygon(clip, &corners.map(|corner| (corner, ())), |_, _, _| ());
    let (first, rest) = left.split_first()?;
    let held = rest
        .iter()
        .fold(Rect::from_corners(first.0, first.0), |held, corner| held.union_point(corner.0));
    (left.len() >= 3 && !held.is_empty()).then_some(held)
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

/// The copies a camera's interface is drawn between, each with its chain, which its elements that
/// show the interface under them read ([`layers`]); and the pipelines that make them.
#[derive(Component)]
pub(crate) struct BackdropLayers {
    layers: Vec<LayerChain>,
    copy: CachedRenderPipelineId,
    halve: CachedRenderPipelineId,
    /// Whether its interface was drawn this frame between its copies, so Bevy's own pass draws none
    /// of it again.
    drawn: AtomicBool,
}

/// One copy of a camera's picture, taken as its interface is drawn: just before the element at
/// `stack` is drawn, of `area` of the picture, in its pixels; and its chain.
pub(crate) struct LayerChain {
    stack: u32,
    area: URect,
    levels: Vec<CachedTexture>,
}

/// A camera as its chains are made: where it draws, and the chains it had.
type ChainedView = (
    Entity,
    &'static ViewTarget,
    Option<&'static ExtractedCamera>,
    Has<BackdropChain>,
    Has<BackdropLayers>,
);

/// A camera's chains as its elements read them: its own, and its copies'.
type ChainsRead = (
    Option<(&'static BackdropChain, &'static BackdropGroups)>,
    Option<(&'static BackdropLayers, &'static LayerGroups)>,
);

/// Gives each camera with an element to draw the chains its elements read this frame: its own,
/// copied before its interface is drawn, for those that read the scene; and a copy for each layer
/// the others are drawn over ([`layers::plan`]). A camera with none of either has it taken away.
#[allow(clippy::too_many_arguments, reason = "what a camera's chains are made of")]
fn prepare_chains(
    mut commands: Commands,
    mut cache: ResMut<TextureCache>,
    device: Res<RenderDevice>,
    pipeline_cache: Res<PipelineCache>,
    pipeline: Res<ChainPipeline>,
    mut pipelines: ResMut<SpecializedRenderPipelines<ChainPipeline>>,
    mut extracted: ResMut<ExtractedBackdrops>,
    views: Query<ChainedView>,
) {
    for (entity, target, camera, had_chain, had_layers) in &views {
        let mine: Vec<usize> =
            (0..extracted.items.len()).filter(|&at| extracted.items[at].camera == entity).collect();
        // What a chain is read through holds its pictures, so it goes with them.
        if mine.is_empty() {
            if had_chain {
                commands.entity(entity).remove::<(BackdropChain, BackdropGroups)>();
            }
            if had_layers {
                commands.entity(entity).remove::<(BackdropLayers, LayerGroups)>();
            }
            continue;
        }
        let size = target.main_texture().size();
        let format = target.main_texture_format();
        let most = fits(size.width, size.height);
        let mut levels_of = |count: usize| -> Vec<CachedTexture> {
            (0..count.min(most))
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
                            usage: TextureUsages::RENDER_ATTACHMENT
                                | TextureUsages::TEXTURE_BINDING,
                            view_formats: &[],
                        },
                    )
                })
                .collect()
        };
        let copy =
            pipelines.specialize(&pipeline_cache, &pipeline, ChainKey { format, halve: false });
        let halve =
            pipelines.specialize(&pipeline_cache, &pipeline, ChainKey { format, halve: true });

        let elements: Vec<(u32, Option<u32>, Rect)> = mine
            .iter()
            .map(|&at| {
                let item = &extracted.items[at];
                (item.stack_index, item.under, item.area)
            })
            .collect();
        let (planned, reads) = layers::plan(&elements);
        for (&at, read) in mine.iter().zip(&reads) {
            extracted.items[at].reads = *read;
        }
        let deepest = |reading: Option<usize>| {
            mine.iter()
                .map(|&at| &extracted.items[at])
                .filter(|item| item.reads == reading)
                .map(|item| needed(item.level))
                .max()
        };

        match deepest(None) {
            Some(wanted) => {
                let levels = levels_of(wanted);
                commands.entity(entity).insert(BackdropChain { levels, copy, halve });
            }
            None if had_chain => {
                commands.entity(entity).remove::<(BackdropChain, BackdropGroups)>();
            }
            None => {}
        }

        if planned.is_empty() {
            if had_layers {
                commands.entity(entity).remove::<(BackdropLayers, LayerGroups)>();
            }
            continue;
        }
        // An element's area is where the interface is laid out, which a camera drawing into part of
        // its target puts at its viewport's corner.
        let corner = camera
            .and_then(|camera| camera.viewport.as_ref())
            .map_or(Vec2::ZERO, |viewport| viewport.physical_position.as_vec2());
        let whole = Rect::new(0.0, 0.0, size.width as f32, size.height as f32);
        let layers = planned
            .iter()
            .enumerate()
            .map(|(index, layer)| {
                let area = Rect::from_corners(layer.area.min + corner, layer.area.max + corner)
                    .intersect(whole);
                LayerChain {
                    stack: layer.stack,
                    area: URect::new(
                        area.min.x.floor().max(0.0) as u32,
                        area.min.y.floor().max(0.0) as u32,
                        area.max.x.ceil().max(0.0) as u32,
                        area.max.y.ceil().max(0.0) as u32,
                    ),
                    levels: levels_of(deepest(Some(index)).unwrap_or(1)),
                }
            })
            .collect();
        commands.entity(entity).insert(BackdropLayers {
            layers,
            copy,
            halve,
            drawn: AtomicBool::new(false),
        });
    }
}

/// What a chain is read through: by each half, the picture before it; and by its elements, all of
/// it.
pub(crate) struct ChainGroups {
    halves: Vec<BindGroup>,
    glass: BindGroup,
}

/// What a camera's own chain is read through.
#[derive(Component)]
pub(crate) struct BackdropGroups(ChainGroups);

/// What each of a camera's copies is read through, in the order of its [`BackdropLayers`].
#[derive(Component)]
pub(crate) struct LayerGroups(Vec<ChainGroups>);

fn prepare_groups(
    mut commands: Commands,
    device: Res<RenderDevice>,
    pipeline_cache: Res<PipelineCache>,
    chain_pipeline: Res<ChainPipeline>,
    glass_pipeline: Res<GlassPipeline>,
    chains: Query<(Entity, &BackdropChain)>,
    copies: Query<(Entity, &BackdropLayers)>,
) {
    let chain_layout = pipeline_cache.get_bind_group_layout(&chain_pipeline.layout);
    let glass_layout = pipeline_cache.get_bind_group_layout(&glass_pipeline.chain_layout);
    let groups_of = |levels: &[CachedTexture]| -> ChainGroups {
        let halves = levels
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
        let view =
            |at: usize| -> &TextureView { &levels.get(at).unwrap_or(&levels[0]).default_view };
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
        ChainGroups { halves, glass }
    };
    for (entity, chain) in &chains {
        commands.entity(entity).insert(BackdropGroups(groups_of(&chain.levels)));
    }
    for (entity, layers) in &copies {
        let groups = layers.layers.iter().map(|layer| groups_of(&layer.levels)).collect();
        commands.entity(entity).insert(LayerGroups(groups));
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
    let diagnostics = ctx.diagnostic_recorder();
    let diagnostics = diagnostics.as_deref();
    let span = diagnostics.time_span(ctx.command_encoder(), "abyss_backdrop");
    make_chain(&mut ctx, &chain.levels, &groups.0, &source, (copy, halve), None);
    span.end(ctx.command_encoder());
}

/// Copies `source` into a chain's first picture, then halves it into each next; all of each, or
/// only `area` of the first, in its pixels, and as much of each next as holds it.
fn make_chain(
    ctx: &mut RenderContext,
    levels: &[CachedTexture],
    groups: &ChainGroups,
    source: &BindGroup,
    (copy, halve): (&RenderPipeline, &RenderPipeline),
    area: Option<URect>,
) {
    let encoder = ctx.command_encoder();
    encoder.push_debug_group("abyss_backdrop_chain");
    for (at, level) in levels.iter().enumerate() {
        let scissor = match area {
            Some(area) => {
                let size = level.texture.size();
                let part = shrunk(area, at as u32, UVec2::new(size.width, size.height));
                if part.is_empty() {
                    continue;
                }
                Some(part)
            }
            None => None,
        };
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
        if let Some(part) = scissor {
            pass.set_scissor_rect(part.min.x, part.min.y, part.width(), part.height());
        }
        if at == 0 {
            pass.set_pipeline(copy);
            pass.set_bind_group(0, source, &[]);
        } else {
            pass.set_pipeline(halve);
            pass.set_bind_group(0, &groups.halves[at - 1], &[]);
        }
        pass.draw(0..3, 0..1);
    }
    encoder.pop_debug_group();
}

/// The part of picture `level` of a chain that holds `area` of its first, within the picture's
/// `size`: two pixels more each way, so each half reads its picture before it whole where it is
/// read (a half's thirteen reads reach two pixels of the picture before it either side).
pub(crate) fn shrunk(area: URect, level: u32, size: UVec2) -> URect {
    let min = (area.min >> level).saturating_sub(UVec2::splat(2));
    let max = ((area.max + UVec2::splat((1 << level) - 1)) >> level) + UVec2::splat(2);
    URect::from_corners(min.min(size), max.min(size))
}

/// Where a camera's interface, sorted, is cut for each of its copies: before the first item at or
/// past the copy's element (its shadow, if it has one), moved on past any batch the cut would fall
/// inside, as Bevy draws a batch from its first item (bevy_render 0.20.1,
/// `src/render_phase/mod.rs:1996-2008`). `items` are each one's sort key and batch, `stacks` each
/// copy's element's place in the order, in order.
pub(crate) fn cuts(items: &[(f32, std::ops::Range<u32>)], stacks: &[u32]) -> Vec<usize> {
    let mut heads = vec![false; items.len() + 1];
    heads[items.len()] = true;
    let mut index = 0;
    while index < items.len() {
        heads[index] = true;
        index += items[index].1.len().max(1);
    }
    let mut cuts: Vec<usize> = Vec::with_capacity(stacks.len());
    for &stack in stacks {
        // Every item of an element sorts within half a place of its own (bevy_ui_render 0.20.1,
        // `src/lib.rs:117-130`).
        let from = stack as f32 - 0.5;
        let mut cut = items.iter().position(|item| item.0 >= from).unwrap_or(items.len());
        cut = cut.max(cuts.last().copied().unwrap_or(0));
        while !heads[cut] {
            cut += 1;
        }
        cuts.push(cut);
    }
    cuts
}

/// Draws a camera's interface between the copies its elements read: what is drawn before each
/// copy's first element, then the copy and its chain, and on; then the rest. Bevy's own pass then
/// draws none of it again ([`forget_layered`]).
#[allow(clippy::too_many_arguments, reason = "the interface and the copies it is drawn between")]
fn draw_layered(
    world: &World,
    view: ViewQuery<(&UiCameraView, &ViewTarget, &ExtractedCamera, &BackdropLayers, &LayerGroups)>,
    ui_views: Query<&ExtractedView>,
    phases: Res<ViewSortedRenderPhases<TransparentUi>>,
    pipeline_cache: Res<PipelineCache>,
    pipeline: Res<ChainPipeline>,
    mut ctx: RenderContext,
) {
    let (ui_camera, target, camera, layers, groups) = view.into_inner();
    let Ok(ui_view) = ui_views.get(ui_camera.0) else {
        return;
    };
    let Some(phase) = phases.get(&ui_view.retained_view_entity) else {
        return;
    };
    let (Some(copy), Some(halve)) = (
        pipeline_cache.get_render_pipeline(layers.copy),
        pipeline_cache.get_render_pipeline(layers.halve),
    ) else {
        return;
    };
    if phase.items.is_empty() || groups.0.len() != layers.layers.len() {
        return;
    }
    let items: Vec<(f32, std::ops::Range<u32>)> =
        phase.items.values().map(|item| (item.sort_key.0, item.batch_range().clone())).collect();
    let stacks: Vec<u32> = layers.layers.iter().map(|layer| layer.stack).collect();
    let cuts = cuts(&items, &stacks);
    // The picture the interface is drawn into, which no effect swaps while it is.
    let source = ctx.render_device().create_bind_group(
        "abyss_backdrop_copy_group",
        &pipeline_cache.get_bind_group_layout(&pipeline.layout),
        &BindGroupEntries::sequential((target.main_texture_view(), &pipeline.sampler)),
    );
    let draw = |ctx: &mut RenderContext, range: std::ops::Range<usize>| {
        if range.is_empty() {
            return;
        }
        let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
            label: Some("ui"),
            color_attachments: &[Some(target.get_unsampled_color_attachment())],
            depth_stencil_attachment: None,
            timestamp_writes: None,
            occlusion_query_set: None,
            multiview_mask: None,
        });
        if let Some(viewport) = camera.viewport.as_ref() {
            pass.set_camera_viewport(viewport);
        }
        if let Err(error) = phase.render_range(&mut pass, world, ui_camera.0, range) {
            bevy_log::error!("the interface could not be drawn under its glass: {error:?}");
        }
    };
    let diagnostics = ctx.diagnostic_recorder();
    let diagnostics = diagnostics.as_deref();
    let span = diagnostics.time_span(ctx.command_encoder(), "abyss_ui_layered");
    let mut from = 0;
    for ((layer, chain), &cut) in layers.layers.iter().zip(&groups.0).zip(&cuts) {
        draw(&mut ctx, from..cut);
        make_chain(&mut ctx, &layer.levels, chain, &source, (copy, halve), Some(layer.area));
        from = cut;
    }
    draw(&mut ctx, from..phase.items.len());
    span.end(ctx.command_encoder());
    layers.drawn.store(true, Ordering::Release);
}

/// Takes from Bevy's own pass the interface of a camera drawn between its copies already.
fn forget_layered(
    view: ViewQuery<(&UiCameraView, &BackdropLayers)>,
    ui_views: Query<&ExtractedView>,
    mut phases: ResMut<ViewSortedRenderPhases<TransparentUi>>,
) {
    let (ui_camera, layers) = view.into_inner();
    if !layers.drawn.swap(false, Ordering::Acquire) {
        return;
    }
    let Ok(ui_view) = ui_views.get(ui_camera.0) else {
        return;
    };
    // Each item is put again next frame: every item of the interface's is (bevy_ui_render 0.20.1,
    // `add_transient` throughout), and one put for a frame and gone is passed over.
    if let Some(phase) = phases.get_mut(&ui_view.retained_view_entity) {
        phase.items.clear();
    }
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
    chains: Query<ChainsRead>,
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
            let Ok((own, copies)) = chains.get(item.camera) else {
                continue;
            };
            let read = match item.reads {
                None => own.map(|(chain, groups)| (&chain.levels, &groups.0)),
                Some(at) => copies.and_then(|(copies, groups)| {
                    Some((&copies.layers.get(at)?.levels, groups.0.get(at)?))
                }),
            };
            let Some((levels, groups)) = read else {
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
            let last = (levels.len() - 1) as f32;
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
