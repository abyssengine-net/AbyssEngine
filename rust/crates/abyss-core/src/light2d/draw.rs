//! What draws the 2D lights: each lit camera's light texture, and that texture laid over what the
//! camera drew.
//!
//! # Into the light texture
//!
//! A texture the size of the camera's view, floating point so a light can be brighter than what
//! is drawn, cleared to the base light. Where the GPU cannot render to floating point and blend
//! there (WebGL 2 without the extension for it), it is eight bits per channel holding half the
//! light, read back doubled: as bright, in coarser steps. Every polygon of every light the camera
//! sees is drawn into it with the camera's projection, added to what is there: each vertex carries
//! the light's [`Shine`], one buffer of them per polygon, so a light costs only its triangles and
//! one more row. Its falloff and cone are computed per pixel, from the light's center.
//!
//! # Over what the camera drew
//!
//! After the camera's sprites and before its post effects, a triangle over the view multiplies
//! every pixel by the light texture's by blending: the GPU's own multiply where the camera draws
//! in HDR; twice it, from half the light, where it does not, so a light can brighten what is
//! drawn to twice as bright and no more. It is drawn into the camera's samples where it uses
//! several, so a camera drawing after it into the same window loads them lit. Where the camera
//! blends in sRGB or Oklab (Bevy's `CompositingSpace`), the light is converted as that space would
//! scale its color: to the power of 1 / 2.2, or by the cube root of its brightness.
//!
//! In art pixels where the camera asks for it (`super::PixelPerfectCamera`): each pixel looks up
//! the light at the center of the art pixel under it (the square of the world plane, its Pixels
//! Per Unit across, that the pixel's line of sight meets), so every pixel of one art pixel gets
//! the same light, wherever the camera is and however it looks.
//!
//! # Among what is unlit
//!
//! Where some of what a lit camera draws is unlit (`super::Unlit2D`), its sorted 2D phase is cut
//! into runs of lit and unlit items in draw order, with an item that draws nothing starting each
//! run after the first, so Bevy batches no sprites or meshes across two (`split_runs`). The first
//! run is lit: where the first thing drawn is unlit, an empty lit run comes before it. Bevy's pass
//! draws the first run with the light over it; each later run is drawn after it (`draw_runs`): an
//! unlit one straight into the camera's texture, a lit one into its own cleared texture, which the
//! light multiplies and which is then composited over the camera's as if drawn there. So the clear
//! color, and a 3D image under the camera's, are lit whatever the camera sees first, not lit or
//! unlit as a lit Tilemap enters or leaves its view; an unlit background under the level costs one
//! more texture, and each change from unlit back to lit after it another.

use bevy_app::{App, Plugin};
use bevy_asset::{Assets, Handle};
use bevy_camera::visibility::RenderLayers;
use bevy_camera::{Camera, Camera2d, CompositingSpace, MainPassResolutionOverride, Viewport};
use bevy_color::{Alpha, LinearRgba};
use bevy_core_pipeline::core_2d::{Transparent2d, main_transparent_pass_2d};
use bevy_core_pipeline::schedule::{Core2d, Core2dSystems};
use bevy_ecs::prelude::*;
use bevy_math::{FloatOrd, Vec4};
use bevy_mesh::VertexBufferLayout;
use bevy_platform::collections::{HashMap, HashSet};
use bevy_render::camera::ExtractedCamera;
use bevy_render::diagnostic::RecordDiagnostics;
use bevy_render::extract_component::{
    ComponentUniforms, DynamicUniformIndex, UniformComponentPlugin,
};
use bevy_render::render_phase::{
    Draw, DrawError, DrawFunctionId, DrawFunctions, PhaseItem, PhaseItemExtraIndex,
    SortedRenderPhase, TrackedRenderPass, ViewSortedRenderPhases,
};
use bevy_render::render_resource::binding_types::{sampler, texture_2d, uniform_buffer};
use bevy_render::render_resource::{
    BindGroup, BindGroupEntries, BindGroupLayoutDescriptor, BindGroupLayoutEntries, BlendComponent,
    BlendFactor, BlendOperation, BlendState, BufferUsages, CachedRenderPipelineId,
    ColorTargetState, ColorWrites, Extent3d, FilterMode, FragmentState, LoadOp, MultisampleState,
    Operations, PipelineCache, RawBufferVec, RenderPassColorAttachment, RenderPassDescriptor,
    RenderPipelineDescriptor, Sampler, SamplerBindingType, SamplerDescriptor, ShaderStages,
    ShaderType, SpecializedRenderPipeline, SpecializedRenderPipelines, StoreOp, TextureDescriptor,
    TextureDimension, TextureFormat, TextureFormatFeatureFlags, TextureSampleType, TextureUsages,
    VertexAttribute, VertexFormat, VertexState, VertexStepMode,
};
use bevy_render::renderer::{RenderAdapter, RenderContext, RenderDevice, RenderQueue, ViewQuery};
use bevy_render::sync_world::{MainEntity, RenderEntity};
use bevy_render::texture::{CachedTexture, TextureCache};
use bevy_render::view::{
    ExtractedView, Msaa, RetainedViewEntity, ViewDepthStencilTexture, ViewTarget, ViewUniform,
    ViewUniformOffset, ViewUniforms,
};
use bevy_render::{
    Extract, ExtractSchedule, GpuResourceAppExt, Render, RenderApp, RenderStartup, RenderSystems,
};
use bevy_shader::{Shader, ShaderDefVal};

use super::{LitFrame, PixelPerfectCamera, SceneLights2D, Shine, Unlit2D};
use crate::engine::EngineOwned;
use crate::parallax::ParallaxCopy;
use crate::particles::draw::ParticleSurface;
use crate::sprite::EngineCamera2d;
use crate::tilemap::TileChunk;

pub(super) struct Lights2dPlugin;

impl Plugin for Lights2dPlugin {
    fn build(&self, app: &mut App) {
        app.add_plugins(UniformComponentPlugin::<LightsUniform>::default());

        let Some(render_app) = app.get_sub_app_mut(RenderApp) else {
            return;
        };

        render_app
            .init_resource::<ExtractedLights>()
            .init_resource::<LightBuffers>()
            .init_resource::<UnlitItems>()
            .init_resource::<LitRuns>()
            .init_resource::<HeldItems>()
            .init_gpu_resource::<SpecializedRenderPipelines<LightsPipeline>>()
            .add_systems(ExtractSchedule, (extract, extract_unlit))
            .add_systems(RenderStartup, (init_pipeline, init_boundary))
            .add_systems(
                Render,
                (
                    split_runs.in_set(RenderSystems::PhaseSort).after(crate::sprite::sort_by_keys),
                    (prepare_buffers, prepare_pictures).in_set(RenderSystems::PrepareResources),
                    prepare_pipelines.in_set(RenderSystems::Prepare),
                    prepare_bind_groups.in_set(RenderSystems::PrepareBindGroups),
                ),
            )
            .add_systems(
                Core2d,
                (
                    hold.before(main_transparent_pass_2d),
                    draw.after(main_transparent_pass_2d),
                    put_back.after(draw),
                    draw_runs.after(put_back),
                )
                    .in_set(Core2dSystems::MainPass),
            );
    }

    fn finish(&self, app: &mut App) {
        // Last, after every plugin that might have made the collection again; as the sky's shader
        // is put (see `crate::sky`).
        if let Some(mut shaders) = app.world_mut().get_resource_mut::<Assets<Shader>>() {
            shaders
                .insert(
                    SHADER.id(),
                    Shader::from_wesl(SHADER_SOURCE, "embedded://abyss_core/lights_2d.wesl"),
                )
                .ok();
        }
    }
}

/// The lights' shader: the light picture's two entry points and the laying over's two.
const SHADER: Handle<Shader> = bevy_asset::uuid_handle!("8b3f1d27-6c4e-4a95-b1d8-2e7f90a4c635");

/// This frame's polygons, as the main world worked them out.
#[derive(Resource, Default)]
struct ExtractedLights {
    corners: Vec<[f32; 2]>,
    polygons: Vec<std::ops::Range<u32>>,
    shines: Vec<Shine>,
}

/// A camera lit this frame: the polygons it sees, by their place among the frame's, and the light
/// everything starts in, linear.
#[derive(Component)]
struct LitView {
    polygons: Vec<u32>,
    ambient: LinearRgba,
}

/// What laying a camera's light picture over its picture is told: its Pixels Per Unit first, none
/// for smooth light.
#[derive(Component, ShaderType, Clone, Copy)]
struct LightsUniform {
    settings: Vec4,
}

/// Each camera's lights: which of them it sees, the light everything starts in, and the art pixels
/// it steps by - the Scene panel's those of the first camera of the game's that is pixel perfect. A
/// camera that sees none is let go of, and so is the Scene panel's while the editor has its lights
/// off ([`SceneLights2D`]).
#[allow(
    clippy::type_complexity,
    reason = "what a camera's lights are worked out from, as Bevy writes a query of it"
)]
fn extract(
    mut commands: Commands,
    frame: Extract<Res<LitFrame>>,
    engine: Extract<Option<Res<EngineCamera2d>>>,
    scene_lights: Extract<Option<Res<SceneLights2D>>>,
    cameras: Extract<
        Query<
            (
                Entity,
                RenderEntity,
                &Camera,
                Option<&RenderLayers>,
                Option<&PixelPerfectCamera>,
                Has<EngineOwned>,
            ),
            With<Camera2d>,
        >,
    >,
    mut extracted: ResMut<ExtractedLights>,
) {
    extracted.corners.clone_from(&frame.corners);
    extracted.polygons.clone_from(&frame.polygons);
    extracted.shines.clone_from(&frame.shines);

    let scene_panel = engine.as_ref().map(|engine| engine.entity);
    let scene_lit = scene_lights.as_ref().is_none_or(|lights| lights.shown);
    let pixels = |camera: Option<&PixelPerfectCamera>| {
        camera
            .map(|camera| camera.pixels_per_unit)
            .filter(|pixels| pixels.is_finite() && *pixels > 0.0)
    };
    let game_pixels = cameras
        .iter()
        .filter(|(_, _, camera, _, _, owned)| !owned && camera.is_active)
        .find_map(|(.., pixel, _)| pixels(pixel));

    for (entity, render, camera, layers, pixel, owned) in &cameras {
        let in_scene_panel = Some(entity) == scene_panel;
        let seen = (camera.is_active && (!owned || (in_scene_panel && scene_lit)))
            .then(|| seen_by(&frame, &layers.cloned().unwrap_or_default()))
            .flatten();
        let Some((polygons, ambient)) = seen else {
            commands.entity(render).try_remove::<(
                LitView,
                LightsUniform,
                LightPicture,
                LaidPicture,
                LightsPipelines,
                LightsBindGroups,
            )>();
            continue;
        };

        let pixels = if in_scene_panel { game_pixels } else { pixels(pixel) };
        commands.entity(render).try_insert((
            LitView { polygons, ambient },
            LightsUniform { settings: Vec4::new(pixels.unwrap_or(0.0), 0.0, 0.0, 0.0) },
        ));
    }
}

/// What of `frame` a camera drawing `layers` sees: the polygons of the lights on one of them, and
/// the light everything starts in, its Global Lights' together, linear; none where it sees no
/// light.
pub(super) fn seen_by(frame: &LitFrame, layers: &RenderLayers) -> Option<(Vec<u32>, LinearRgba)> {
    let polygons: Vec<u32> = frame
        .lights
        .iter()
        .filter(|(_, light)| light.intersects(layers))
        .flat_map(|(polygons, _)| polygons.clone())
        .collect();
    let globals: Vec<LinearRgba> = frame
        .globals
        .iter()
        .filter(|(_, light)| light.intersects(layers))
        .map(|(light, _)| *light)
        .collect();
    if polygons.is_empty() && globals.is_empty() {
        return None;
    }

    let ambient = globals.into_iter().fold(LinearRgba::BLACK, |sum, light| {
        LinearRgba::rgb(sum.red + light.red, sum.green + light.green, sum.blue + light.blue)
    });
    Some((polygons, ambient))
}

/// What is drawn unlit this frame, by its entity: what an Unlit 2D is on, the copies a Parallax 2D
/// layer repeats of it, and their squares of tiles and particle meshes.
#[derive(Resource, Default)]
struct UnlitItems(HashSet<MainEntity>);

#[allow(
    clippy::type_complexity,
    reason = "extracted queries of a few terms, as Bevy's own extract systems take"
)]
fn extract_unlit(
    marked: Extract<Query<Entity, With<Unlit2D>>>,
    copies: Extract<Query<(Entity, &ParallaxCopy)>>,
    chunks: Extract<Query<(Entity, &TileChunk)>>,
    surfaces: Extract<Query<(Entity, &ParticleSurface)>>,
    mut unlit: ResMut<UnlitItems>,
) {
    unlit.0.clear();
    if marked.is_empty() {
        return;
    }

    let is_unlit = |entity: Entity| {
        marked.contains(entity)
            || copies.get(entity).is_ok_and(|(_, copy)| marked.contains(copy.of))
    };
    let copied = copies.iter().filter(|(_, copy)| marked.contains(copy.of)).map(|(copy, _)| copy);
    let tiles = chunks.iter().filter(|(_, chunk)| is_unlit(chunk.tilemap)).map(|(chunk, _)| chunk);
    let meshes =
        surfaces.iter().filter(|(_, surface)| is_unlit(surface.of)).map(|(surface, _)| surface);
    unlit.0.extend(marked.iter().chain(copied).chain(tiles).chain(meshes).map(MainEntity::from));
}

/// A run of a lit camera's 2D phase: its items, by their places in it, and whether they are lit.
#[derive(Clone, Debug, PartialEq, Eq)]
pub(super) struct Run {
    pub items: std::ops::Range<usize>,
    pub lit: bool,
}

/// The runs of items each lit or not as `lit` says, in their order.
pub(super) fn runs_of(lit: impl IntoIterator<Item = bool>) -> Vec<Run> {
    let mut runs: Vec<Run> = Vec::new();
    for (place, lit) in lit.into_iter().enumerate() {
        match runs.last_mut() {
            Some(run) if run.lit == lit => run.items.end = place + 1,
            _ => runs.push(Run { items: place..place + 1, lit }),
        }
    }
    runs
}

/// Each lit camera's runs this frame, by its view, where any of what it draws is unlit; a camera
/// whose every item is lit has none, and is drawn as one.
#[derive(Resource, Default)]
struct LitRuns(HashMap<RetainedViewEntity, Vec<Run>>);

/// The draw function of the item starting each run after the first.
#[derive(Resource)]
struct Boundary(DrawFunctionId);

/// What the item starting a run draws: nothing. It is there for Bevy's batching, which starts a
/// batch of sprites, and of meshes, at an item that is neither.
struct DrawsNothing;

impl Draw<Transparent2d> for DrawsNothing {
    fn draw<'w>(
        &mut self,
        _world: &'w World,
        _pass: &mut TrackedRenderPass<'w>,
        _view: Entity,
        _item: &Transparent2d,
    ) -> Result<(), DrawError> {
        Ok(())
    }
}

fn init_boundary(mut commands: Commands, functions: Res<DrawFunctions<Transparent2d>>) {
    commands.insert_resource(Boundary(functions.write().add(DrawsNothing)));
}

/// Cuts each lit camera's sorted 2D phase into its runs where any of its items is unlit, an item
/// drawing nothing put before each run after the first, gone again next frame; see the module's
/// notes.
fn split_runs(
    mut commands: Commands,
    views: Query<&ExtractedView, With<LitView>>,
    mut phases: ResMut<ViewSortedRenderPhases<Transparent2d>>,
    unlit: Res<UnlitItems>,
    boundary: Option<Res<Boundary>>,
    mut runs: ResMut<LitRuns>,
    mut starts: Local<Vec<Entity>>,
) {
    runs.0.clear();
    let Some(boundary) = boundary else {
        return;
    };
    if unlit.0.is_empty() {
        return;
    }

    for view in &views {
        let Some(phase) = phases.get_mut(&view.retained_view_entity) else {
            continue;
        };
        let start = |index: usize| {
            while starts.len() <= index {
                starts.push(commands.spawn_empty().id());
            }
            starts[index]
        };
        if let Some(cut) = cut(phase, &unlit.0, boundary.0, start) {
            runs.0.insert(view.retained_view_entity, cut);
        }
    }
}

/// Cuts `phase` into its runs where any of its items is in `unlit`, putting an item that draws
/// nothing, by `boundary`, before each run after the first, gone again next frame; the `index`th of
/// those is keyed by `start(index)`. Its runs, each after the first starting at its own item, the
/// first lit - an empty one before what is unlit where that comes first; none where every item is
/// lit.
pub(super) fn cut(
    phase: &mut SortedRenderPhase<Transparent2d>,
    unlit: &HashSet<MainEntity>,
    boundary: DrawFunctionId,
    mut start: impl FnMut(usize) -> Entity,
) -> Option<Vec<Run>> {
    let mut found = runs_of(phase.items.values().map(|item| !unlit.contains(&item.main_entity())));
    if found.iter().all(|run| run.lit) {
        return None;
    }

    // The clear color lit whatever comes first: the light laid over it before what is unlit.
    if found.first().is_some_and(|run| !run.lit) {
        found.insert(0, Run { items: 0..0, lit: true });
    }

    // From the last back, so the places of those before are as they were.
    for (index, run) in found.iter().enumerate().skip(1).rev() {
        let key = (start(index - 1), MainEntity::from(Entity::PLACEHOLDER));
        let item = Transparent2d {
            sort_key: FloatOrd(0.0),
            entity: key,
            pipeline: CachedRenderPipelineId::INVALID,
            draw_function: boundary,
            batch_range: 0..0,
            extracted_index: usize::MAX,
            extra_index: PhaseItemExtraIndex::None,
            indexed: false,
        };
        phase.items.shift_insert(run.items.start, key, item);
        phase.transient_items.push(key);
    }

    // Each run after the first moved on by the items put before it, its own at its start.
    let placed = found
        .into_iter()
        .enumerate()
        .map(|(index, run)| Run {
            items: run.items.start + index.saturating_sub(1)..run.items.end + index,
            lit: run.lit,
        })
        .collect();
    Some(placed)
}

/// An item of a camera's 2D phase as the phase keeps it: by its entities.
type HeldItem = ((Entity, MainEntity), Transparent2d);

/// What a lit view's pipelines are specialized by: its target and samples, its camera's HDR, and
/// the space its colors are blended in.
type LitViewItem<'a> = (
    Entity,
    &'a ExtractedView,
    &'a ExtractedCamera,
    &'a Msaa,
    Option<&'a bevy_render::view::ResolvedCompositingSpace>,
);

/// The runs after a camera's first, held out of its phase while Bevy's pass draws the first.
#[derive(Resource, Default)]
struct HeldItems(HashMap<RetainedViewEntity, Vec<HeldItem>>);

/// Holds the runs after a camera's first out of its phase, for Bevy's pass to draw only the first.
fn hold(
    view: ViewQuery<&ExtractedView>,
    runs: Res<LitRuns>,
    mut phases: ResMut<ViewSortedRenderPhases<Transparent2d>>,
    mut held: ResMut<HeldItems>,
) {
    let retained = view.into_inner().retained_view_entity;
    let Some(second) = runs.0.get(&retained).and_then(|runs| runs.get(1)) else {
        return;
    };
    let Some(phase) = phases.get_mut(&retained) else {
        return;
    };
    held.0.insert(retained, phase.items.drain(second.items.start..).collect());
}

/// Puts the runs [`hold`] held back into the camera's phase, in their order.
fn put_back(
    view: ViewQuery<&ExtractedView>,
    mut phases: ResMut<ViewSortedRenderPhases<Transparent2d>>,
    mut held: ResMut<HeldItems>,
) {
    let retained = view.into_inner().retained_view_entity;
    let Some(after) = held.0.remove(&retained) else {
        return;
    };
    if let Some(phase) = phases.get_mut(&retained) {
        phase.items.extend(after);
    }
}

/// The frame's corners and shines on the GPU, as two vertex buffers.
#[derive(Resource)]
struct LightBuffers {
    corners: RawBufferVec<[f32; 2]>,
    shines: RawBufferVec<Shine>,
}

impl Default for LightBuffers {
    fn default() -> Self {
        Self {
            corners: RawBufferVec::new(BufferUsages::VERTEX),
            shines: RawBufferVec::new(BufferUsages::VERTEX),
        }
    }
}

fn prepare_buffers(
    device: Res<RenderDevice>,
    queue: Res<RenderQueue>,
    extracted: Res<ExtractedLights>,
    mut buffers: ResMut<LightBuffers>,
) {
    let buffers = &mut *buffers;
    buffers.corners.clear();
    for &corner in &extracted.corners {
        buffers.corners.push(corner);
    }
    buffers.shines.clear();
    for &shine in &extracted.shines {
        buffers.shines.push(shine);
    }
    buffers.corners.write_buffer(&device, &queue);
    buffers.shines.write_buffer(&device, &queue);
}

/// A lit camera's light picture this frame.
#[derive(Component)]
struct LightPicture(CachedTexture);

/// What a lit camera draws each lit run after its first into, cleared each time: as its own picture
/// is, as many samples, and where it has several, resolved into one to be laid over its picture.
#[derive(Component)]
struct LaidPicture {
    drawn: CachedTexture,
    resolved: Option<CachedTexture>,
}

/// What is laid over the camera's picture: the picture resolved, or as drawn where there was
/// nothing to resolve.
fn laid_texture(picture: &LaidPicture) -> &CachedTexture {
    picture.resolved.as_ref().unwrap_or(&picture.drawn)
}

#[allow(
    clippy::type_complexity,
    reason = "what a camera's pictures are made by, as Bevy writes a query of it"
)]
fn prepare_pictures(
    mut commands: Commands,
    mut cache: ResMut<TextureCache>,
    device: Res<RenderDevice>,
    pipeline: Res<LightsPipeline>,
    runs: Res<LitRuns>,
    views: Query<(Entity, &ExtractedCamera, &ExtractedView, &ViewTarget, &Msaa), With<LitView>>,
) {
    for (entity, camera, view, target, msaa) in &views {
        let laid = runs
            .0
            .get(&view.retained_view_entity)
            .is_some_and(|runs| runs.iter().skip(1).any(|run| run.lit));
        if laid {
            // Read only once resolved where it has several samples: WebGL 2 reads no picture that
            // has.
            let samples = msaa.samples();
            let read = TextureUsages::RENDER_ATTACHMENT | TextureUsages::TEXTURE_BINDING;
            let mut described = TextureDescriptor {
                label: Some("abyss_lights_2d_laid"),
                size: target.main_texture().size(),
                mip_level_count: 1,
                sample_count: samples,
                dimension: TextureDimension::D2,
                format: view.target_format,
                usage: if samples > 1 { TextureUsages::RENDER_ATTACHMENT } else { read },
                view_formats: &[],
            };
            let drawn = cache.get(&device, described.clone());
            let resolved = (samples > 1).then(|| {
                described.sample_count = 1;
                described.usage = read;
                cache.get(&device, described)
            });
            commands.entity(entity).insert(LaidPicture { drawn, resolved });
        } else {
            commands.entity(entity).remove::<LaidPicture>();
        }

        let Some(size) = camera.physical_viewport_size.filter(|size| size.x > 0 && size.y > 0)
        else {
            continue;
        };
        let picture = cache.get(
            &device,
            TextureDescriptor {
                label: Some("abyss_lights_2d_picture"),
                size: Extent3d { width: size.x, height: size.y, depth_or_array_layers: 1 },
                mip_level_count: 1,
                sample_count: 1,
                dimension: TextureDimension::D2,
                format: pipeline.picture,
                usage: TextureUsages::RENDER_ATTACHMENT | TextureUsages::TEXTURE_BINDING,
                view_formats: &[],
            },
        );
        commands.entity(entity).insert(LightPicture(picture));
    }
}

#[derive(Resource)]
struct LightsPipeline {
    light_layout: BindGroupLayoutDescriptor,
    over_layout: BindGroupLayoutDescriptor,
    laid_layout: BindGroupLayoutDescriptor,
    sampler: Sampler,
    /// What the light pictures are: floating point, or eight bits a channel holding half the light.
    picture: TextureFormat,
}

impl LightsPipeline {
    /// Whether a light picture holds half the light, in eight bits a channel.
    fn halved(&self) -> bool {
        self.picture != TextureFormat::Rgba16Float
    }

    /// The switches both pipelines are given: whether the picture holds half the light.
    fn picture_defs(&self) -> Vec<ShaderDefVal> {
        if self.halved() { vec!["LIGHTS_HALVED".into()] } else { Vec::new() }
    }
}

fn init_pipeline(mut commands: Commands, device: Res<RenderDevice>, adapter: Res<RenderAdapter>) {
    let light_layout = BindGroupLayoutDescriptor::new(
        "abyss_lights_2d_light_layout",
        &BindGroupLayoutEntries::single(ShaderStages::VERTEX, uniform_buffer::<ViewUniform>(true)),
    );
    let over_layout = BindGroupLayoutDescriptor::new(
        "abyss_lights_2d_over_layout",
        &BindGroupLayoutEntries::sequential(
            ShaderStages::FRAGMENT,
            (
                uniform_buffer::<ViewUniform>(true),
                uniform_buffer::<LightsUniform>(true),
                texture_2d(TextureSampleType::Float { filterable: true }),
                sampler(SamplerBindingType::Filtering),
            ),
        ),
    );
    // Its own binding, apart from the others the shader has.
    let laid_layout = BindGroupLayoutDescriptor::new(
        "abyss_lights_2d_laid_layout",
        &BindGroupLayoutEntries::with_indices(
            ShaderStages::FRAGMENT,
            ((4, texture_2d(TextureSampleType::Float { filterable: false })),),
        ),
    );
    // Nearest, so an art pixel takes the light at its middle and nothing between.
    let sampler = device.create_sampler(&SamplerDescriptor {
        label: Some("abyss_lights_2d_sampler"),
        mag_filter: FilterMode::Nearest,
        min_filter: FilterMode::Nearest,
        ..Default::default()
    });
    // Floating point where the GPU draws into it and blends there; see the module's notes.
    let features = adapter.get_texture_format_features(TextureFormat::Rgba16Float);
    let float = features
        .allowed_usages
        .contains(TextureUsages::RENDER_ATTACHMENT | TextureUsages::TEXTURE_BINDING)
        && features.flags.contains(TextureFormatFeatureFlags::BLENDABLE);
    let picture = if float { TextureFormat::Rgba16Float } else { TextureFormat::Rgba8Unorm };
    commands.insert_resource(LightsPipeline {
        light_layout,
        over_layout,
        laid_layout,
        sampler,
        picture,
    });
}

/// Which is drawn: the light picture; or the light laid over a camera's picture, into what, how
/// many samples, whether in HDR and blended in which space; or a lit run laid over it, into what
/// and how many samples.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
enum LightsKey {
    Light,
    Over { format: TextureFormat, samples: u32, hdr: bool, space: Option<CompositingSpace> },
    Laid { format: TextureFormat, samples: u32 },
}

impl SpecializedRenderPipeline for LightsPipeline {
    type Key = LightsKey;

    fn specialize(&self, key: Self::Key) -> RenderPipelineDescriptor {
        match key {
            LightsKey::Light => {
                let corners = VertexBufferLayout {
                    array_stride: size_of::<[f32; 2]>() as u64,
                    step_mode: VertexStepMode::Vertex,
                    attributes: vec![VertexAttribute {
                        format: VertexFormat::Float32x2,
                        offset: 0,
                        shader_location: 0,
                    }],
                };
                // One shine a polygon, as each polygon is drawn alone.
                let shines = VertexBufferLayout {
                    array_stride: size_of::<Shine>() as u64,
                    step_mode: VertexStepMode::Instance,
                    attributes: vec![
                        VertexAttribute {
                            format: VertexFormat::Float32x2,
                            offset: 0,
                            shader_location: 1,
                        },
                        VertexAttribute {
                            format: VertexFormat::Float32x2,
                            offset: 8,
                            shader_location: 2,
                        },
                        VertexAttribute {
                            format: VertexFormat::Float32x4,
                            offset: 16,
                            shader_location: 3,
                        },
                        VertexAttribute {
                            format: VertexFormat::Float32x4,
                            offset: 32,
                            shader_location: 4,
                        },
                    ],
                };
                let added = BlendComponent {
                    src_factor: BlendFactor::One,
                    dst_factor: BlendFactor::One,
                    operation: BlendOperation::Add,
                };

                RenderPipelineDescriptor {
                    label: Some("abyss_lights_2d_light".into()),
                    layout: vec![self.light_layout.clone()],
                    vertex: VertexState {
                        shader: SHADER,
                        shader_defs: self.picture_defs(),
                        entry_point: Some("light_vertex".into()),
                        constants: Vec::new(),
                        buffers: vec![corners, shines],
                    },
                    fragment: Some(FragmentState {
                        shader: SHADER,
                        shader_defs: self.picture_defs(),
                        entry_point: Some("light_fragment".into()),
                        constants: Vec::new(),
                        targets: vec![Some(ColorTargetState {
                            format: self.picture,
                            blend: Some(BlendState { color: added, alpha: added }),
                            write_mask: ColorWrites::ALL,
                        })],
                    }),
                    ..Default::default()
                }
            }
            LightsKey::Over { format, samples, hdr, space } => {
                let mut defs = self.picture_defs();
                if hdr {
                    defs.push("LIGHTS_HDR".into());
                }
                match space {
                    Some(CompositingSpace::Srgb) => defs.push("LIGHTS_SRGB".into()),
                    Some(CompositingSpace::Oklab) => defs.push("LIGHTS_OKLAB".into()),
                    Some(CompositingSpace::Linear) | None => {}
                }

                // What is there times the light: whole in HDR; twice half of it where the light
                // given is cut at one.
                let color = BlendComponent {
                    src_factor: BlendFactor::Dst,
                    dst_factor: if hdr { BlendFactor::Zero } else { BlendFactor::Src },
                    operation: BlendOperation::Add,
                };
                let alpha = BlendComponent {
                    src_factor: BlendFactor::Zero,
                    dst_factor: BlendFactor::One,
                    operation: BlendOperation::Add,
                };

                RenderPipelineDescriptor {
                    label: Some("abyss_lights_2d_over".into()),
                    layout: vec![self.over_layout.clone()],
                    vertex: VertexState {
                        shader: SHADER,
                        shader_defs: defs.clone(),
                        entry_point: Some("over_vertex".into()),
                        constants: Vec::new(),
                        ..Default::default()
                    },
                    fragment: Some(FragmentState {
                        shader: SHADER,
                        shader_defs: defs,
                        entry_point: Some("over_fragment".into()),
                        constants: Vec::new(),
                        targets: vec![Some(ColorTargetState {
                            format,
                            blend: Some(BlendState { color, alpha }),
                            write_mask: ColorWrites::ALL,
                        })],
                    }),
                    multisample: MultisampleState {
                        count: samples,
                        mask: !0,
                        alpha_to_coverage_enabled: false,
                    },
                    ..Default::default()
                }
            }
            LightsKey::Laid { format, samples } => RenderPipelineDescriptor {
                label: Some("abyss_lights_2d_laid".into()),
                layout: vec![self.laid_layout.clone()],
                vertex: VertexState {
                    shader: SHADER,
                    shader_defs: self.picture_defs(),
                    entry_point: Some("over_vertex".into()),
                    constants: Vec::new(),
                    ..Default::default()
                },
                fragment: Some(FragmentState {
                    shader: SHADER,
                    shader_defs: self.picture_defs(),
                    entry_point: Some("laid_fragment".into()),
                    constants: Vec::new(),
                    // What the run drew over nothing, its colors already times how much of it
                    // shows: over what is there as it would have been drawn over it.
                    targets: vec![Some(ColorTargetState {
                        format,
                        blend: Some(BlendState::PREMULTIPLIED_ALPHA_BLENDING),
                        write_mask: ColorWrites::ALL,
                    })],
                }),
                multisample: MultisampleState {
                    count: samples,
                    mask: !0,
                    alpha_to_coverage_enabled: false,
                },
                ..Default::default()
            },
        }
    }
}

#[derive(Component)]
struct LightsPipelines {
    light: CachedRenderPipelineId,
    over: CachedRenderPipelineId,
    laid: CachedRenderPipelineId,
}

fn prepare_pipelines(
    mut commands: Commands,
    cache: Res<PipelineCache>,
    mut pipelines: ResMut<SpecializedRenderPipelines<LightsPipeline>>,
    pipeline: Res<LightsPipeline>,
    views: Query<LitViewItem, With<LitView>>,
) {
    for (entity, view, camera, msaa, resolved) in &views {
        let light = pipelines.specialize(&cache, &pipeline, LightsKey::Light);
        let over = pipelines.specialize(
            &cache,
            &pipeline,
            LightsKey::Over {
                format: view.target_format,
                samples: msaa.samples(),
                hdr: camera.hdr,
                space: bevy_render::view::ResolvedCompositingSpace::space(resolved),
            },
        );
        let laid = pipelines.specialize(
            &cache,
            &pipeline,
            LightsKey::Laid { format: view.target_format, samples: msaa.samples() },
        );
        commands.entity(entity).insert(LightsPipelines { light, over, laid });
    }
}

#[derive(Component)]
struct LightsBindGroups {
    light: BindGroup,
    over: BindGroup,
    /// The laid picture's, where the camera has one.
    laid: Option<BindGroup>,
}

fn prepare_bind_groups(
    mut commands: Commands,
    pipeline: Res<LightsPipeline>,
    cache: Res<PipelineCache>,
    device: Res<RenderDevice>,
    view_uniforms: Res<ViewUniforms>,
    lights: Res<ComponentUniforms<LightsUniform>>,
    views: Query<(Entity, &LightPicture, Option<&LaidPicture>), With<LitView>>,
) {
    let (Some(view_binding), Some(lights_binding)) =
        (view_uniforms.uniforms.binding(), lights.uniforms().binding())
    else {
        return;
    };

    let light = device.create_bind_group(
        "abyss_lights_2d_light_bind_group",
        &cache.get_bind_group_layout(&pipeline.light_layout),
        &BindGroupEntries::single(view_binding.clone()),
    );
    for (entity, picture, laid) in &views {
        let laid = laid.map(|laid| {
            device.create_bind_group(
                "abyss_lights_2d_laid_bind_group",
                &cache.get_bind_group_layout(&pipeline.laid_layout),
                &BindGroupEntries::with_indices(((4, &laid_texture(laid).default_view),)),
            )
        });
        let over = device.create_bind_group(
            "abyss_lights_2d_over_bind_group",
            &cache.get_bind_group_layout(&pipeline.over_layout),
            &BindGroupEntries::sequential((
                view_binding.clone(),
                lights_binding.clone(),
                &picture.0.default_view,
                &pipeline.sampler,
            )),
        );
        commands.entity(entity).insert(LightsBindGroups { light: light.clone(), over, laid });
    }
}

/// Draws a lit camera's light picture, then lays it over what the camera drew: its first run, lit,
/// over the clear color. See the module's notes.
#[allow(
    clippy::type_complexity,
    reason = "what a camera's lights are drawn with, as Bevy writes a query of it"
)]
fn draw(
    view: ViewQuery<(
        &ExtractedCamera,
        &ViewTarget,
        &ViewUniformOffset,
        &DynamicUniformIndex<LightsUniform>,
        &LitView,
        &LightPicture,
        &LightsPipelines,
        &LightsBindGroups,
        Option<&MainPassResolutionOverride>,
    )>,
    cache: Res<PipelineCache>,
    pipeline: Res<LightsPipeline>,
    buffers: Res<LightBuffers>,
    extracted: Res<ExtractedLights>,
    mut ctx: RenderContext,
) {
    let (camera, target, view_offset, lights_offset, lit, picture, pipelines, groups, resolution) =
        view.into_inner();
    // Both or neither: a picture laid over before its lights are drawn into it would be garbage.
    let (Some(light), Some(over)) =
        (cache.get_render_pipeline(pipelines.light), cache.get_render_pipeline(pipelines.over))
    else {
        return;
    };
    let diagnostics = ctx.diagnostic_recorder();
    let diagnostics = diagnostics.as_deref();
    let span = diagnostics.time_span(ctx.command_encoder(), "abyss_lights_2d");

    {
        let ambient = if pipeline.halved() { lit.ambient * 0.5 } else { lit.ambient };
        let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
            label: Some("abyss_lights_2d_light"),
            color_attachments: &[Some(RenderPassColorAttachment {
                view: &picture.0.default_view,
                depth_slice: None,
                resolve_target: None,
                ops: Operations {
                    load: LoadOp::Clear(ambient.with_alpha(1.0).into()),
                    store: StoreOp::Store,
                },
            })],
            depth_stencil_attachment: None,
            timestamp_writes: None,
            occlusion_query_set: None,
            multiview_mask: None,
        });

        if let (Some(corners), Some(shines)) = (buffers.corners.buffer(), buffers.shines.buffer())
            && !lit.polygons.is_empty()
        {
            let size = size_of::<Shine>() as u64;
            pass.set_render_pipeline(light);
            pass.set_bind_group(0, &groups.light, &[view_offset.offset]);
            pass.set_vertex_buffer(0, corners.slice(..));
            for &polygon in &lit.polygons {
                let Some(range) = extracted.polygons.get(polygon as usize) else {
                    continue;
                };
                let first = u64::from(polygon) * size;
                pass.set_vertex_buffer(1, shines.slice(first..first + size));
                pass.draw(range.clone(), 0..1);
            }
        }
    }

    {
        let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
            label: Some("abyss_lights_2d_over"),
            color_attachments: &[Some(target.get_color_attachment())],
            depth_stencil_attachment: None,
            timestamp_writes: None,
            occlusion_query_set: None,
            multiview_mask: None,
        });
        if let Some(viewport) =
            Viewport::from_viewport_and_override(camera.viewport.as_ref(), resolution)
        {
            pass.set_camera_viewport(&viewport);
        }
        pass.set_render_pipeline(over);
        pass.set_bind_group(0, &groups.over, &[view_offset.offset, lights_offset.index()]);
        pass.draw(0..3, 0..1);
    }
    span.end(ctx.command_encoder());
}

/// Draws a lit camera's runs after its first, each after the one before: an unlit run straight into
/// the camera's picture; a lit one into its laid picture, cleared, multiplied there by the light
/// `draw` drew, and laid over the camera's picture. A lit run is drawn as an unlit one the frames
/// the light's pipelines are not made yet, as the light is not drawn then either. See the module's
/// notes.
#[allow(
    clippy::type_complexity,
    reason = "what a camera's runs are drawn with, as Bevy writes a query of it"
)]
fn draw_runs(
    world: &World,
    view: ViewQuery<(
        &ExtractedCamera,
        &ExtractedView,
        &ViewTarget,
        &ViewDepthStencilTexture,
        &ViewUniformOffset,
        Option<(&DynamicUniformIndex<LightsUniform>, &LightsPipelines, &LightsBindGroups)>,
        Option<&LaidPicture>,
        Option<&MainPassResolutionOverride>,
    )>,
    runs: Res<LitRuns>,
    phases: Res<ViewSortedRenderPhases<Transparent2d>>,
    cache: Res<PipelineCache>,
    mut ctx: RenderContext,
) {
    let view_entity = view.entity();
    let (camera, extracted_view, target, depth, view_offset, lights, laid, resolution) =
        view.into_inner();
    let retained = extracted_view.retained_view_entity;
    let (Some(runs), Some(phase)) = (runs.0.get(&retained), phases.get(&retained)) else {
        return;
    };
    if runs.len() < 2 {
        return;
    }

    // How a lit run is lit: the light drawn and laid over by its pipelines, into and from the laid
    // picture.
    let lighting = lights.zip(laid).and_then(|((lights_offset, pipelines, groups), laid)| {
        cache.get_render_pipeline(pipelines.light)?;
        let over = cache.get_render_pipeline(pipelines.over)?;
        let laying = cache.get_render_pipeline(pipelines.laid)?;
        Some((lights_offset, groups, groups.laid.as_ref()?, over, laying, laid))
    });
    let viewport = Viewport::from_viewport_and_override(camera.viewport.as_ref(), resolution);
    let diagnostics = ctx.diagnostic_recorder();
    let diagnostics = diagnostics.as_deref();
    let span = diagnostics.time_span(ctx.command_encoder(), "abyss_lit_runs_2d");

    for run in runs.iter().skip(1) {
        let Some((lights_offset, groups, laid_group, over, laying, laid)) =
            lighting.filter(|_| run.lit)
        else {
            let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
                label: Some("abyss_lights_2d_unlit_run"),
                color_attachments: &[Some(target.get_color_attachment())],
                depth_stencil_attachment: Some(depth.get_attachment(StoreOp::Store)),
                timestamp_writes: None,
                occlusion_query_set: None,
                multiview_mask: None,
            });
            if let Some(viewport) = camera.viewport.as_ref() {
                pass.set_camera_viewport(viewport);
            }
            if let Err(error) = phase.render_range(&mut pass, world, view_entity, run.items.clone())
            {
                bevy_log::error!("an unlit run of a 2D camera's could not be drawn: {error:?}");
            }
            continue;
        };

        {
            let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
                label: Some("abyss_lights_2d_lit_run"),
                color_attachments: &[Some(RenderPassColorAttachment {
                    view: &laid.drawn.default_view,
                    depth_slice: None,
                    resolve_target: None,
                    ops: Operations {
                        load: LoadOp::Clear(LinearRgba::NONE.into()),
                        store: StoreOp::Store,
                    },
                })],
                depth_stencil_attachment: Some(depth.get_attachment(StoreOp::Store)),
                timestamp_writes: None,
                occlusion_query_set: None,
                multiview_mask: None,
            });
            if let Some(viewport) = camera.viewport.as_ref() {
                pass.set_camera_viewport(viewport);
            }
            if let Err(error) = phase.render_range(&mut pass, world, view_entity, run.items.clone())
            {
                bevy_log::error!("a lit run of a 2D camera's could not be drawn: {error:?}");
            }
        }

        {
            let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
                label: Some("abyss_lights_2d_lit_run_over"),
                color_attachments: &[Some(RenderPassColorAttachment {
                    view: &laid.drawn.default_view,
                    depth_slice: None,
                    resolve_target: laid.resolved.as_ref().map(|resolved| &*resolved.default_view),
                    ops: Operations { load: LoadOp::Load, store: StoreOp::Store },
                })],
                depth_stencil_attachment: None,
                timestamp_writes: None,
                occlusion_query_set: None,
                multiview_mask: None,
            });
            if let Some(viewport) = &viewport {
                pass.set_camera_viewport(viewport);
            }
            pass.set_render_pipeline(over);
            pass.set_bind_group(0, &groups.over, &[view_offset.offset, lights_offset.index()]);
            pass.draw(0..3, 0..1);
        }

        let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
            label: Some("abyss_lights_2d_lit_run_laid"),
            color_attachments: &[Some(target.get_color_attachment())],
            depth_stencil_attachment: None,
            timestamp_writes: None,
            occlusion_query_set: None,
            multiview_mask: None,
        });
        if let Some(viewport) = &viewport {
            pass.set_camera_viewport(viewport);
        }
        pass.set_render_pipeline(laying);
        pass.set_bind_group(0, laid_group, &[]);
        pass.draw(0..3, 0..1);
    }
    span.end(ctx.command_encoder());
}

pub(super) const SHADER_SOURCE: &str = "import bevy_render::view::View;

@group(0) @binding(0) var<uniform> view: View;

struct Lights {
    // Its Pixels Per Unit, none for smooth light.
    settings: vec4<f32>,
}

@group(0) @binding(1) var<uniform> lights: Lights;
@group(0) @binding(2) var picture: texture_2d<f32>;
@group(0) @binding(3) var picture_sampler: sampler;

struct Corner {
    @location(0) position: vec2<f32>,
    @location(1) center: vec2<f32>,
    // Its radius and its inner radius.
    @location(2) reach: vec2<f32>,
    // Its color, and its fall-off.
    @location(3) color: vec4<f32>,
    // Which way it points, the cosines of half its inner and outer angles; the last below -1 all
    // round.
    @location(4) cone: vec4<f32>,
}

struct Lit {
    @builtin(position) clip: vec4<f32>,
    @location(0) world: vec2<f32>,
    @location(1) center: vec2<f32>,
    @location(2) reach: vec2<f32>,
    @location(3) color: vec4<f32>,
    @location(4) cone: vec4<f32>,
}

// A corner of a light's polygon, on the world's plane, where the camera sees it: held between its
// near and far planes, as nothing is depth-tested.
@vertex
fn light_vertex(corner: Corner) -> Lit {
    var clip = view.clip_from_world * vec4<f32>(corner.position, 0.0, 1.0);
    clip.z = 0.5 * clip.w;
    return Lit(clip, corner.position, corner.center, corner.reach, corner.color, corner.cone);
}

// The light at a pixel: falling off from its inner radius to its radius, and across its cone.
@fragment
fn light_fragment(lit: Lit) -> @location(0) vec4<f32> {
    let toward = lit.world - lit.center;
    let distance = length(toward);
    let along = clamp((distance - lit.reach.y) / max(lit.reach.x - lit.reach.y, 1e-4), 0.0, 1.0);
    var light = pow(1.0 - along, lit.color.a);
    if (lit.cone.w > -1.5) {
        var facing = 1.0;
        if (distance > 1e-5) {
            facing = dot(toward / distance, lit.cone.xy);
        }
        light = light * smoothstep(lit.cone.w, lit.cone.z, facing);
    }
    @if(LIGHTS_HALVED) {
        return vec4<f32>(lit.color.rgb * light * 0.5, 1.0);
    } @else {
        return vec4<f32>(lit.color.rgb * light, 1.0);
    }
}

@group(0) @binding(4) var laid: texture_2d<f32>;

// One triangle over the whole view: corners at -1 and 3 in x and y.
@vertex
fn over_vertex(@builtin(vertex_index) index: u32) -> @builtin(position) vec4<f32> {
    let corner = vec2<f32>(f32(index & 1u), f32((index >> 1u) & 1u)) * 4.0 - vec2<f32>(1.0);
    return vec4<f32>(corner, 0.0, 1.0);
}

// Where in the light picture the middle of the art pixel is that the pixel at `uv` shows: the
// square of the world's plane, `pixels` across a unit, that its line of sight meets.
fn stepped(uv: vec2<f32>, pixels: f32) -> vec2<f32> {
    let seen = vec2<f32>(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0);
    let near = view.world_from_clip * vec4<f32>(seen, 1.0, 1.0);
    let far = view.world_from_clip * vec4<f32>(seen, 0.5, 1.0);
    let start = near.xyz / near.w;
    let end = far.xyz / far.w;
    var world = start.xy;
    let across = end.z - start.z;
    if (abs(across) > 1e-6) {
        world = start.xy + (end.xy - start.xy) * (-start.z / across);
    }

    let middle = (floor(world * pixels) + 0.5) / pixels;
    let clip = view.clip_from_world * vec4<f32>(middle, 0.0, 1.0);
    let placed = clip.xy / clip.w;
    return vec2<f32>(placed.x * 0.5 + 0.5, 0.5 - placed.y * 0.5);
}

// What a lit run drew at a pixel, over nothing and lit: laid over the camera's picture as its
// blending says.
@fragment
fn laid_fragment(@builtin(position) position: vec4<f32>) -> @location(0) vec4<f32> {
    return textureLoad(laid, vec2<i32>(position.xy), 0);
}

// The light a pixel is multiplied by, as the camera's picture blends.
@fragment
fn over_fragment(@builtin(position) position: vec4<f32>) -> @location(0) vec4<f32> {
    var uv = (position.xy - view.viewport.xy) / view.viewport.zw;
    let pixels = lights.settings.x;
    if (pixels > 0.0) {
        uv = stepped(uv, pixels);
    }

    var light = max(textureSampleLevel(picture, picture_sampler, uv, 0.0).rgb, vec3<f32>(0.0));
    @if(LIGHTS_HALVED)
    light = light * 2.0;
    @if(LIGHTS_SRGB)
    light = pow(light, vec3<f32>(1.0 / 2.2));
    @if(LIGHTS_OKLAB)
    light = vec3<f32>(pow(dot(light, vec3<f32>(0.2126, 0.7152, 0.0722)), 1.0 / 3.0));
    @if(LIGHTS_HDR) {
        return vec4<f32>(light, 1.0);
    } @else {
        return vec4<f32>(light * 0.5, 1.0);
    }
}
";
