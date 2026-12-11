//! Text drawn by a material: an element whose material runs a text shader has its letters drawn by
//! that shader, in place of Bevy's own, and its box drawn as without a material.
//!
//! # One material slot
//!
//! An element has one material, Bevy's `MaterialNode`, and what it draws is what its shader says it
//! draws ([`crate::shading::ShaderKind`]): a UI shader its box, a text shader, one importing
//! `abyss::text`, its letters. So a text element is given a text material as any element is given a
//! material, by its Material, and a document, a scene and a pack keep it as they keep any.
//!
//! # Where its letters go
//!
//! Bevy extracts an element's letters in batches it draws with its own UI shader
//! (bevy_ui_render 0.20.1, `src/lib.rs:1469-1610`), after their effects and opacity are applied
//! (`super::text_effects::apply_looks`, `super::opacity`). For an element with a text material,
//! the batches of its text, not of its shadow ([`super::text_effects::ShadowGlyphs`]), are taken
//! out of Bevy's, kept as the element's here ([`TextMaterialNodes`]) as long as Bevy keeps its own
//! (`src/lib.rs:439-712`), and drawn in the same phase at the same depth, by a pipeline of the
//! engine's ([`TextMaterialPipeline`]) whose vertex stage places each letter as Bevy would and
//! whose fragment stage is the material's shader, as a UI material's is
//! (`src/ui_material_pipeline.rs`). Bevy's own pipeline draws the element's box material, which a
//! text material is not, so it is taken out of what Bevy draws with materials too
//! ([`unboxed`]).
//!
//! # What the shader is given
//!
//! `abyss::text` (`shaders/text.wesl`): each pixel's place in the font's atlas, its place on the
//! letter from 0, 0 to 1, 1, the letter's color, size and index, the view and the time at group 0,
//! the material at group 1 as a UI material's, and the atlas at group 2 with `glyph()` to read it.

use core::ops::Range;

use bevy_app::App;
use bevy_asset::{AssetEvent, AssetId, Assets, Handle};
use bevy_ecs::prelude::*;
use bevy_ecs::query::ROQueryItem;
use bevy_ecs::system::SystemParamItem;
use bevy_ecs::system::lifetimeless::{Read, SRes};
use bevy_image::Image;
use bevy_math::{Affine2, FloatOrd, Vec2};
use bevy_mesh::VertexBufferLayout;
use bevy_platform::collections::HashMap;
use bevy_render::globals::{GlobalsBuffer, GlobalsUniform};
use bevy_render::render_asset::RenderAssets;
use bevy_render::render_phase::{
    AddRenderCommand, DrawFunctions, PhaseItem, PhaseItemExtraIndex, RenderCommand,
    RenderCommandResult, SetItemPipeline, TrackedRenderPass, ViewSortedRenderPhases,
};
use bevy_render::render_resource::binding_types::{sampler, texture_2d, uniform_buffer};
use bevy_render::render_resource::{
    AsBindGroup, BindGroup, BindGroupEntries, BindGroupLayoutDescriptor, BindGroupLayoutEntries,
    BlendState, BufferUsages, ColorTargetState, ColorWrites, FragmentState, PipelineCache,
    RawBufferVec, RenderPipelineDescriptor, SamplerBindingType, ShaderStages,
    SpecializedRenderPipeline, SpecializedRenderPipelines, TextureFormat, TextureSampleType,
    VertexFormat, VertexState, VertexStepMode,
};
use bevy_render::renderer::{RenderDevice, RenderQueue};
use bevy_render::sync_world::MainEntityHashMap;
use bevy_render::texture::GpuImage;
use bevy_render::view::{ExtractedView, ViewUniformOffset, ViewUniforms};
use bevy_render::{Extract, ExtractSchedule, Render, RenderApp, RenderStartup, RenderSystems};
use bevy_shader::Shader;
use bevy_ui::widget::Text;
use bevy_ui::{CalculatedClip, ComputedNode};
use bevy_ui_render::ui_material::MaterialNode;
use bevy_ui_render::{
    ExtractedGlyph, ExtractedUiItem, ExtractedUiMaterialNodes, ExtractedUiNodes,
    PreparedUiMaterial, RenderUiSystems, TransparentUi, UiCameraView,
};

use crate::shading::{ShaderKey, ShaderKind, ShaderMaterial};

/// `abyss::text`, what a text shader imports: by its path among the embedded shaders, so its
/// module is `abyss::text` (bevy_shader 0.20.1, `src/shader.rs:176-190`), and a variant compiled
/// ahead finds it among the world's shaders (`crate::asset::shaders`).
pub const LIBRARY: Handle<Shader> =
    bevy_asset::uuid_handle!("2f6c8a41-93d7-4e2b-8b15-7c0e4d9a6f32");

/// The library's path among the embedded shaders.
pub const LIBRARY_PATH: &str = "embedded://abyss/text.wesl";

/// The vertex stage of letters drawn by a material.
pub const VERTEX: Handle<Shader> = bevy_asset::uuid_handle!("a4d17e90-5b3c-4f86-9e21-0c6b8f3d2a75");

/// The vertex stage's path among the embedded shaders, beside the library it imports.
const VERTEX_PATH: &str = "embedded://abyss/text_vertex.wesl";

/// The library and the vertex stage, put among a world's shaders as it is made.
pub(crate) fn install_shaders(app: &mut App) {
    let mut shaders = app.world_mut().resource_mut::<Assets<Shader>>();
    shaders
        .insert(LIBRARY.id(), Shader::from_wesl(include_str!("shaders/text.wesl"), LIBRARY_PATH))
        .ok();
    shaders
        .insert(
            VERTEX.id(),
            Shader::from_wesl(include_str!("shaders/text_vertex.wesl"), VERTEX_PATH),
        )
        .ok();
}

/// Adds text materials to a world with an interface: the main world's part, which tells Bevy to
/// extract a text again as its material changes.
pub(crate) fn install(app: &mut App) {
    app.add_systems(
        bevy_app::PostUpdate,
        redrawn.after(bevy_ui::UiSystems::PostLayout).after(super::text_effects::look),
    );
}

/// Adds text materials' drawing to the render world.
pub(crate) fn install_rendering(app: &mut App) {
    let Some(render) = app.get_sub_app_mut(RenderApp) else {
        return;
    };
    render
        .init_resource::<TextMaterialNodes>()
        .init_resource::<TextMaterialMeta>()
        .init_resource::<SpecializedRenderPipelines<TextMaterialPipeline>>()
        .add_render_command::<TransparentUi, DrawTextMaterial>()
        .add_systems(RenderStartup, init_pipeline)
        .add_systems(
            ExtractSchedule,
            (
                unboxed.after(RenderUiSystems::ExtractBackgrounds),
                taken
                    .after(RenderUiSystems::ExtractText)
                    .after(super::text_effects::apply_looks)
                    .after(super::opacity::fade_extracted),
            ),
        )
        .add_systems(
            Render,
            (
                // After Bevy's, so a text's shadow, of the same depth, is put in the phase first
                // and drawn under its letters: the phase keeps the order of the same depths
                // (bevy_ui_render 0.20.1, `src/render_pass.rs:133-135`).
                queue.in_set(RenderSystems::Queue).after(bevy_ui_render::queue_uinodes),
                prepare.in_set(RenderSystems::PrepareBindGroups),
            ),
        );
}

/// Marks a text changed, for Bevy to extract it again, as its material comes, goes or changes, or
/// the material asset it runs changes or loads: its letters are taken as they are extracted.
///
/// Only texts with a material are looked at, and nothing is kept from frame to frame.
fn redrawn(
    mut events: bevy_ecs::message::MessageReader<AssetEvent<ShaderMaterial>>,
    mut removed: RemovedComponents<MaterialNode<ShaderMaterial>>,
    materials: Query<(Entity, Ref<MaterialNode<ShaderMaterial>>), With<Text>>,
    mut nodes: Query<&mut ComputedNode, With<Text>>,
) {
    let mut redraw = |entity: Entity| {
        if let Ok(mut node) = nodes.get_mut(entity) {
            node.set_changed();
        }
    };
    for entity in removed.read() {
        redraw(entity);
    }
    for event in events.read() {
        let (AssetEvent::Added { id }
        | AssetEvent::Modified { id }
        | AssetEvent::LoadedWithDependencies { id }) = event
        else {
            continue;
        };
        for (entity, material) in &materials {
            if material.0.id() == *id {
                redraw(entity);
            }
        }
    }
    for (entity, material) in &materials {
        if material.is_changed() {
            redraw(entity);
        }
    }
}

/// Whether the material `id` draws letters, as the world's materials say.
fn draws_letters(materials: &Assets<ShaderMaterial>, id: AssetId<ShaderMaterial>) -> bool {
    materials.get(id).is_some_and(|material| material.kind == ShaderKind::Text)
}

/// Takes what Bevy would draw with a text material, as an element's box, out of what it draws with
/// materials: as it is extracted, since Bevy keeps what it extracted until the element changes
/// (bevy_ui_render 0.20.1, `src/ui_material_pipeline.rs:328-468`).
pub(crate) fn unboxed(
    mut commands: Commands,
    materials: Extract<Res<Assets<ShaderMaterial>>>,
    mut boxes: ResMut<ExtractedUiMaterialNodes<ShaderMaterial>>,
) {
    boxes.uinodes.retain(|_, (_, nodes)| {
        nodes.retain(|render, node| {
            let letters = draws_letters(&materials, node.material);
            if letters {
                commands.entity(*render).despawn();
            }
            !letters
        });
        !nodes.is_empty()
    });
}

/// A run of an element's letters drawn by its material: what Bevy extracted as one of its batches,
/// with the material and each letter's index among the element's letters.
pub(crate) struct MaterialGlyphs {
    z_order: f32,
    image: AssetId<Image>,
    clip: Option<CalculatedClip>,
    transform: Affine2,
    material: AssetId<ShaderMaterial>,
    glyphs: Vec<(ExtractedGlyph, u32)>,
}

/// Each element's letters drawn by its material, by its main entity: the camera it is drawn by, and
/// its runs by the render entity Bevy extracted each as. Kept, as Bevy keeps its own, until the
/// element changes.
#[derive(Resource, Default)]
pub(crate) struct TextMaterialNodes {
    nodes: MainEntityHashMap<(Entity, Vec<(Entity, MaterialGlyphs)>)>,
}

/// Takes the letters of each element with a text material, as Bevy extracts them again, out of what
/// Bevy draws, and keeps them to draw by the material; drops what was kept of an element that
/// changed.
pub(crate) fn taken(
    mut commands: Commands,
    texts: Extract<Query<&MaterialNode<ShaderMaterial>, With<Text>>>,
    materials: Extract<Res<Assets<ShaderMaterial>>>,
    shadows: Res<super::text_effects::ShadowGlyphs>,
    mut nodes: ResMut<ExtractedUiNodes>,
    mut kept: ResMut<TextMaterialNodes>,
) {
    // No text has a material, nor had one: nothing to take or drop.
    if texts.is_empty() && kept.nodes.is_empty() {
        return;
    }
    let nodes = nodes.as_mut();
    for main in &nodes.changed {
        let main = *main;
        if let Some((_, old)) = kept.nodes.remove(&main) {
            for (render, _) in old {
                commands.entity(render).despawn();
            }
        }
        let Ok(material) = texts.get(main.id()) else {
            continue;
        };
        if !draws_letters(&materials, material.0.id()) {
            continue;
        }
        let Some((camera, extracted)) = nodes.uinodes.get_mut(&main) else {
            continue;
        };
        let shadow = super::text_effects::shadows_of(&shadows, main);
        let letters: Vec<Entity> = extracted
            .iter()
            .filter(|(render, node)| {
                matches!(node.item, ExtractedUiItem::Glyphs { .. }) && !shadow.contains(render)
            })
            .map(|(render, _)| *render)
            .collect();
        let mut index = 0u32;
        let mut runs = Vec::with_capacity(letters.len());
        for render in letters {
            let Some(node) = extracted.shift_remove(&render) else {
                continue;
            };
            let ExtractedUiItem::Glyphs { glyphs } = node.item else {
                continue;
            };
            let glyphs = glyphs
                .into_iter()
                .map(|glyph| {
                    index += 1;
                    (glyph, index - 1)
                })
                .collect();
            runs.push((
                render,
                MaterialGlyphs {
                    z_order: node.z_order,
                    image: node.image,
                    clip: node.clip,
                    transform: node.transform,
                    material: material.0.id(),
                    glyphs,
                },
            ));
        }
        if !runs.is_empty() {
            kept.nodes.insert(main, (*camera, runs));
        }
    }
}

/// A corner of a letter drawn by a material, as the vertex stage takes it.
#[repr(C)]
#[derive(Copy, Clone, bytemuck::Pod, bytemuck::Zeroable)]
struct TextVertex {
    position: [f32; 3],
    uv: [f32; 2],
    color: [f32; 4],
    point: [f32; 2],
    size: [f32; 2],
    index: u32,
}

/// The pipeline letters are drawn by with a material: the view and time, the material, and the
/// font's atlas, and the engine's vertex stage.
#[derive(Resource)]
pub(crate) struct TextMaterialPipeline {
    view_layout: BindGroupLayoutDescriptor,
    material_layout: BindGroupLayoutDescriptor,
    glyph_layout: BindGroupLayoutDescriptor,
}

/// What a pipeline drawing letters with a material is told apart by: what it draws into, and the
/// material's own key, its shader's.
#[derive(Clone, PartialEq, Eq, Hash)]
pub(crate) struct TextMaterialKey {
    target_format: TextureFormat,
    material: ShaderKey,
}

fn init_pipeline(mut commands: Commands, render_device: Res<RenderDevice>) {
    let view_layout = BindGroupLayoutDescriptor::new(
        "abyss_text_view_layout",
        &BindGroupLayoutEntries::sequential(
            ShaderStages::VERTEX_FRAGMENT,
            (
                uniform_buffer::<bevy_render::view::ViewUniform>(true),
                uniform_buffer::<GlobalsUniform>(false),
            ),
        ),
    );
    let glyph_layout = BindGroupLayoutDescriptor::new(
        "abyss_text_glyph_layout",
        &BindGroupLayoutEntries::sequential(
            ShaderStages::FRAGMENT,
            (
                texture_2d(TextureSampleType::Float { filterable: true }),
                sampler(SamplerBindingType::Filtering),
            ),
        ),
    );
    // The same layout the UI material pipeline prepares each material's bind group for
    // (bevy_ui_render 0.20.1, `src/ui_material_pipeline.rs:166`), so a prepared one binds here.
    let material_layout = ShaderMaterial::bind_group_layout_descriptor(&render_device);
    commands.insert_resource(TextMaterialPipeline { view_layout, material_layout, glyph_layout });
}

impl SpecializedRenderPipeline for TextMaterialPipeline {
    type Key = TextMaterialKey;

    fn specialize(&self, key: Self::Key) -> RenderPipelineDescriptor {
        let vertex_layout = VertexBufferLayout::from_vertex_formats(
            VertexStepMode::Vertex,
            vec![
                VertexFormat::Float32x3,
                VertexFormat::Float32x2,
                VertexFormat::Float32x4,
                VertexFormat::Float32x2,
                VertexFormat::Float32x2,
                VertexFormat::Uint32,
            ],
        );
        let mut descriptor = RenderPipelineDescriptor {
            label: Some("abyss_text_material_pipeline".into()),
            layout: vec![
                self.view_layout.clone(),
                self.material_layout.clone(),
                self.glyph_layout.clone(),
            ],
            vertex: VertexState {
                shader: VERTEX,
                buffers: vec![vertex_layout],
                ..Default::default()
            },
            fragment: Some(FragmentState {
                shader: crate::shading::TEXT_PLACEHOLDER,
                targets: vec![Some(ColorTargetState {
                    format: key.target_format,
                    blend: Some(BlendState::ALPHA_BLENDING),
                    write_mask: ColorWrites::ALL,
                })],
                ..Default::default()
            }),
            ..Default::default()
        };
        crate::shading::run_text(&mut descriptor, &key.material);
        descriptor
    }
}

/// Puts each run of letters drawn by a material in its camera's UI phase, at the depth Bevy would
/// have drawn it at.
#[allow(clippy::too_many_arguments, reason = "a system, given what it reads")]
fn queue(
    kept: Res<TextMaterialNodes>,
    draw_functions: Res<DrawFunctions<TransparentUi>>,
    pipeline: Res<TextMaterialPipeline>,
    mut pipelines: ResMut<SpecializedRenderPipelines<TextMaterialPipeline>>,
    pipeline_cache: Res<PipelineCache>,
    materials: Res<RenderAssets<PreparedUiMaterial<ShaderMaterial>>>,
    mut phases: ResMut<ViewSortedRenderPhases<TransparentUi>>,
    render_views: Query<&UiCameraView, With<ExtractedView>>,
    camera_views: Query<&ExtractedView>,
) {
    let draw_function = draw_functions.read().id::<DrawTextMaterial>();
    for (main, (camera, runs)) in &kept.nodes {
        let Some(view) = render_views.get(*camera).ok().and_then(|ui| camera_views.get(ui.0).ok())
        else {
            continue;
        };
        let Some(phase) = phases.get_mut(&view.retained_view_entity) else {
            continue;
        };
        for (render, run) in runs {
            let Some(material) = materials.get(run.material) else {
                continue;
            };
            let id = pipelines.specialize(
                &pipeline_cache,
                &pipeline,
                TextMaterialKey {
                    target_format: view.target_format,
                    material: material.key.clone(),
                },
            );
            phase.add_transient(TransparentUi {
                draw_function,
                pipeline: id,
                entity: (*render, *main),
                sort_key: FloatOrd(run.z_order),
                batch_range: 0..0,
                extra_index: PhaseItemExtraIndex::None,
                indexed: false,
            });
        }
    }
}

/// What letters drawn by a material are drawn from this frame: their corners, and the bind groups
/// of the view and of each font atlas they read.
#[derive(Resource)]
pub(crate) struct TextMaterialMeta {
    vertices: RawBufferVec<TextVertex>,
    view: Option<BindGroup>,
    atlases: HashMap<AssetId<Image>, BindGroup>,
}

impl Default for TextMaterialMeta {
    fn default() -> Self {
        Self {
            vertices: RawBufferVec::new(BufferUsages::VERTEX),
            view: None,
            atlases: HashMap::default(),
        }
    }
}

/// A draw of letters with one material from one atlas: its corners in [`TextMaterialMeta`].
#[derive(Component)]
pub(crate) struct TextMaterialBatch {
    range: Range<u32>,
    material: AssetId<ShaderMaterial>,
    image: AssetId<Image>,
}

/// The corners of a letter's square, about its middle, as Bevy's (bevy_ui_render 0.20.1,
/// `src/lib.rs:2013-2018`).
const CORNERS: [Vec2; 4] =
    [Vec2::new(-0.5, -0.5), Vec2::new(0.5, -0.5), Vec2::new(0.5, 0.5), Vec2::new(-0.5, 0.5)];

/// Writes the corners of every run of letters drawn by a material in the order the phases draw
/// them, a draw for each run of runs with one material and atlas, and the bind groups they need.
#[allow(clippy::too_many_arguments, reason = "a system, given what it reads")]
fn prepare(
    mut commands: Commands,
    render_device: Res<RenderDevice>,
    render_queue: Res<RenderQueue>,
    pipeline_cache: Res<PipelineCache>,
    pipeline: Res<TextMaterialPipeline>,
    kept: Res<TextMaterialNodes>,
    view_uniforms: Res<ViewUniforms>,
    globals: Res<GlobalsBuffer>,
    gpu_images: Res<RenderAssets<GpuImage>>,
    mut meta: ResMut<TextMaterialMeta>,
    mut phases: ResMut<ViewSortedRenderPhases<TransparentUi>>,
) {
    let (Some(view_binding), Some(globals_binding)) =
        (view_uniforms.uniforms.binding(), globals.buffer.binding())
    else {
        return;
    };
    // Nothing drawn with a material, the usual case: nothing made.
    if kept.nodes.is_empty() {
        return;
    }
    let meta = meta.as_mut();
    meta.vertices.clear();
    meta.atlases.clear();
    meta.view = Some(render_device.create_bind_group(
        "abyss_text_view_bind_group",
        &pipeline_cache.get_bind_group_layout(&pipeline.view_layout),
        &BindGroupEntries::sequential((view_binding, globals_binding)),
    ));
    let runs: HashMap<Entity, &MaterialGlyphs> = kept
        .nodes
        .values()
        .flat_map(|(_, runs)| runs.iter().map(|(render, run)| (*render, run)))
        .collect();

    let mut batches: Vec<(Entity, TextMaterialBatch)> = Vec::new();
    let mut at = 0u32;
    for phase in phases.values_mut() {
        let mut open: Option<(usize, AssetId<ShaderMaterial>, AssetId<Image>)> = None;
        for item_index in 0..phase.items.len() {
            let item = &mut phase.items[item_index];
            let Some(run) = runs.get(&item.entity()) else {
                open = None;
                continue;
            };
            let Some(atlas) = gpu_images.get(run.image) else {
                open = None;
                continue;
            };
            item.batch_range = (item_index as u32)..(item_index as u32);
            let joins = open
                .is_some_and(|(_, material, image)| material == run.material && image == run.image);
            if !joins {
                open = Some((item_index, run.material, run.image));
                batches.push((
                    item.entity(),
                    TextMaterialBatch { range: at..at, material: run.material, image: run.image },
                ));
                meta.atlases.entry(run.image).or_insert_with(|| {
                    render_device.create_bind_group(
                        "abyss_text_glyph_bind_group",
                        &pipeline_cache.get_bind_group_layout(&pipeline.glyph_layout),
                        &BindGroupEntries::sequential((&atlas.texture_view, &atlas.sampler)),
                    )
                });
            }
            let extent = atlas.size_2d().as_vec2();
            for (glyph, index) in &run.glyphs {
                at += corners(&mut meta.vertices, run, glyph, *index, extent);
            }
            if let Some((_, batch)) = batches.last_mut() {
                batch.range.end = at;
            }
            let first = open.map_or(item_index, |(first, ..)| first);
            phase.items[first].batch_range_mut().end += 1;
        }
    }
    meta.vertices.write_buffer(&render_device, &render_queue);
    commands.try_insert_batch(batches);
}

/// Writes the corners of `glyph`, a letter of `run`, as triangles cut to the run's clip; the
/// vertices written.
fn corners(
    vertices: &mut RawBufferVec<TextVertex>,
    run: &MaterialGlyphs,
    glyph: &ExtractedGlyph,
    index: u32,
    extent: Vec2,
) -> u32 {
    let size = glyph.rect.size();
    let square: [(Vec2, (Vec2, Vec2)); 4] = core::array::from_fn(|corner| {
        let along = CORNERS[corner] + 0.5;
        let position = run.transform.transform_point2(glyph.translation + CORNERS[corner] * size);
        let uv = (glyph.rect.min + along * size) / extent;
        (position, (uv, along))
    });
    let cut = bevy_ui_render::clipping::clip_polygon(
        run.clip.as_ref(),
        &square,
        |(uv_a, point_a), (uv_b, point_b), t| (uv_a.lerp(uv_b, t), point_a.lerp(point_b, t)),
    );
    if cut.len() < 3 {
        return 0;
    }
    let color = [glyph.color.red, glyph.color.green, glyph.color.blue, glyph.color.alpha];
    for i in 1..cut.len() - 1 {
        for (position, (uv, point)) in [cut[0], cut[i], cut[i + 1]] {
            vertices.push(TextVertex {
                position: position.extend(0.0).into(),
                uv: uv.into(),
                color,
                point: point.into(),
                size: size.into(),
                index,
            });
        }
    }
    3 * (cut.len() as u32 - 2)
}

/// How a run of letters is drawn with a material.
type DrawTextMaterial =
    (SetItemPipeline, SetTextView<0>, SetTextMaterial<1>, SetTextAtlas<2>, DrawTextGlyphs);

/// Binds the view and the time.
struct SetTextView<const I: usize>;

impl<P: PhaseItem, const I: usize> RenderCommand<P> for SetTextView<I> {
    type Param = SRes<TextMaterialMeta>;
    type ViewQuery = Read<ViewUniformOffset>;
    type ItemQuery = ();

    fn render<'w>(
        _: &P,
        offset: &'w ViewUniformOffset,
        _: Option<()>,
        meta: SystemParamItem<'w, '_, Self::Param>,
        pass: &mut TrackedRenderPass<'w>,
    ) -> RenderCommandResult {
        let Some(view) = meta.into_inner().view.as_ref() else {
            return RenderCommandResult::Skip;
        };
        pass.set_bind_group(I, view, &[offset.offset]);
        RenderCommandResult::Success
    }
}

/// Binds the material, as the UI material pipeline prepared it.
struct SetTextMaterial<const I: usize>;

impl<P: PhaseItem, const I: usize> RenderCommand<P> for SetTextMaterial<I> {
    type Param = SRes<RenderAssets<PreparedUiMaterial<ShaderMaterial>>>;
    type ViewQuery = ();
    type ItemQuery = Read<TextMaterialBatch>;

    fn render<'w>(
        _: &P,
        _: (),
        batch: Option<ROQueryItem<'_, '_, Self::ItemQuery>>,
        materials: SystemParamItem<'w, '_, Self::Param>,
        pass: &mut TrackedRenderPass<'w>,
    ) -> RenderCommandResult {
        let Some(material) = batch.and_then(|batch| materials.into_inner().get(batch.material))
        else {
            return RenderCommandResult::Skip;
        };
        pass.set_bind_group(I, &material.bind_group, &[]);
        RenderCommandResult::Success
    }
}

/// Binds the font's atlas the letters are read from.
struct SetTextAtlas<const I: usize>;

impl<P: PhaseItem, const I: usize> RenderCommand<P> for SetTextAtlas<I> {
    type Param = SRes<TextMaterialMeta>;
    type ViewQuery = ();
    type ItemQuery = Read<TextMaterialBatch>;

    fn render<'w>(
        _: &P,
        _: (),
        batch: Option<ROQueryItem<'_, '_, Self::ItemQuery>>,
        meta: SystemParamItem<'w, '_, Self::Param>,
        pass: &mut TrackedRenderPass<'w>,
    ) -> RenderCommandResult {
        let Some(atlas) = batch.and_then(|batch| meta.into_inner().atlases.get(&batch.image))
        else {
            return RenderCommandResult::Skip;
        };
        pass.set_bind_group(I, atlas, &[]);
        RenderCommandResult::Success
    }
}

/// Draws a batch's letters.
struct DrawTextGlyphs;

impl<P: PhaseItem> RenderCommand<P> for DrawTextGlyphs {
    type Param = SRes<TextMaterialMeta>;
    type ViewQuery = ();
    type ItemQuery = Read<TextMaterialBatch>;

    fn render<'w>(
        _: &P,
        _: (),
        batch: Option<&'w TextMaterialBatch>,
        meta: SystemParamItem<'w, '_, Self::Param>,
        pass: &mut TrackedRenderPass<'w>,
    ) -> RenderCommandResult {
        let Some(batch) = batch else {
            return RenderCommandResult::Skip;
        };
        let Some(buffer) = meta.into_inner().vertices.buffer() else {
            return RenderCommandResult::Skip;
        };
        pass.set_vertex_buffer(0, buffer.slice(..));
        pass.draw(batch.range.clone(), 0..1);
        RenderCommandResult::Success
    }
}

#[cfg(test)]
mod tests;
