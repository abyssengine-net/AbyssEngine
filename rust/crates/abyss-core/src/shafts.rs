//! Light shafts: rays of a sun's light fanning out through gaps in the clouds and around the hills
//! and buildings in front of it, drawn on the picture from where the sun is on it (Kenny Mitchell,
//! "Volumetric Light Scattering as a Post-Process", GPU Gems 3, chapter 13, 2007). A 3D camera
//! with a [`crate::sky::Sky`] draws them for its key light, the light its clouds are lit by
//! ([`crate::sky::lights`]), where that is a [`crate::sun::Sun`] whose Shafts is above 0, in the
//! color its light has at the camera's height ([`crate::air`]).
//!
//! # What shines
//!
//! A smaller target than the camera's, half its texels each way and fewer on a large screen
//! ([`size_of`]), is filled with how brightly the sky shines around the sun, read from the picture
//! the camera drew: at four of its pixels spread over each texel, how bright each shows where
//! nothing was drawn (the camera's depth at the far plane), squared, so the white around the sun
//! and the sunlit edges of clouds shine most and a blue sky a fifth as much, and nothing where
//! something was drawn; times how near the sun the texel looks. So whatever covers the sky shines as brightly as it shows - clouds and the gaps
//! between them, volumetric fog, a sunset's dimmer sky - and a camera in HDR has its picture mapped
//! as it will show first, so it shines as one that maps its colors as it draws them.
//!
//! # Toward the sun
//!
//! Each texel then takes the average of that along its line toward the sun's place on the
//! picture, in three passes of [`READS`] reads each. Each read of a pass moves on by a share of
//! what is left of the way ([`shares`]): the first pass's by a 1024th, less than a texel across the
//! widest picture, so it averages over the nearest 65th of the way; each pass after reads the one
//! before where each of those stretches ends, so its reads leave no gap. Together they average 98%
//! of the way as 4096 reads would, skipping no texel of it, so a sharp edge in front of the sun
//! casts smooth shafts rather than copies of itself. The part of the way outside the picture counts
//! as nothing, as what shines there is not known: a sun just outside the view casts shafts from as
//! much of the sky near it as shows, growing as more comes into view, rather than from its edge's
//! texels stood for the rest of the way.
//!
//! # Taken in
//!
//! How bright the shafts are over the whole picture is measured each frame, and what they are drawn
//! at eases toward it over a fraction of a second ([`EASING`]), as an eye takes in a bright sky it
//! turned to: a sun swung into view, or coming out from behind a building, brightens its shafts
//! rather than lighting them all at once, while their shape stays the frame's, so nothing trails
//! behind the camera. What they have eased to fades while they are not drawn, the sun out of view,
//! so turning back to it brightens them again; dimming, they show as they are. It eases by the
//! time that passed, not the game's, which stops while a game is paused. A camera's first frame,
//! or its first after its size changed, takes them as they are.
//!
//! # Over the picture
//!
//! The result, widened to the camera's size and times how much of the sun's light the air sends
//! toward the camera by how far from the sun each pixel looks, most toward it, adds the sun's color
//! times Shafts ([`SHAFTS_SHARE`]): as bright as the picture shows around the sun, so a sunset's
//! shafts are as dim as its sky. It is added after the camera's transparent objects and before
//! Bevy's Bloom (bevy_post_process 0.20.1, `src/bloom/mod.rs:79`), so water and glass are lit by
//! it too. A camera in HDR adds it as light. One that maps its colors as each is drawn maps the
//! shafts' light as the sky does (`crate::sky`) and screens it over the picture, so it brightens
//! without clipping. They fade as the sun leaves the view, and none are drawn with the sun behind
//! the camera or far outside the view; for an orthographic camera, which sees no place a sun
//! stands at; or where the camera's depth cannot be read, as in a WebGL2 build with MSAA, whose
//! multisampled depth GLSL ES cannot read.

// What draws the shafts is installed only in a game built with 3D (`crate::render`); without it,
// that half of this file is unused, and not linked.
#![cfg_attr(
    not(feature = "3d"),
    allow(dead_code, unused_imports, reason = "light shafts are drawn only by a 3D camera")
)]

use std::collections::HashMap;

use bevy_app::{App, Plugin};
use bevy_asset::{Assets, Handle};
use bevy_camera::{Camera3d, MainPassResolutionOverride, Viewport};
use bevy_core_pipeline::schedule::{Core3d, Core3dSystems};
use bevy_core_pipeline::tonemapping::{
    Tonemapping, TonemappingLuts, get_lut_bind_group_layout_entries, get_lut_bindings,
};
use bevy_ecs::prelude::*;
use bevy_math::{Mat4, UVec2, Vec2, Vec3, Vec4};
use bevy_platform::time::Instant;
use bevy_render::camera::ExtractedCamera;
use bevy_render::diagnostic::RecordDiagnostics;
use bevy_render::extract_component::{
    ComponentUniforms, DynamicUniformIndex, UniformComponentPlugin,
};
use bevy_render::render_asset::RenderAssets;
use bevy_render::render_resource::binding_types::{
    sampler, texture_2d, texture_depth_2d_multisampled, uniform_buffer,
};
use bevy_render::render_resource::{
    AddressMode, BindGroup, BindGroupEntries, BindGroupEntry, BindGroupLayoutDescriptor,
    BindGroupLayoutEntries, BindingResource, BlendComponent, BlendFactor, BlendOperation,
    BlendState, CachedRenderPipelineId, ColorTargetState, ColorWrites, Extent3d, FilterMode,
    FragmentState, LoadOp, Operations, PipelineCache, RenderPassColorAttachment,
    RenderPassDescriptor, RenderPipelineDescriptor, Sampler, SamplerBindingType, SamplerDescriptor,
    ShaderStages, ShaderType, SpecializedRenderPipeline, SpecializedRenderPipelines, StoreOp,
    Texture, TextureDescriptor, TextureDimension, TextureFormat, TextureSampleType, TextureUsages,
    TextureView, TextureViewDescriptor, VertexState,
};
use bevy_render::renderer::{RenderContext, RenderDevice, ViewQuery};
use bevy_render::texture::{FallbackImage, GpuImage};
use bevy_render::view::{
    ExtractedView, Msaa, ViewDepthStencilTexture, ViewTarget, ViewUniform, ViewUniformOffset,
    ViewUniforms,
};
use bevy_render::{GpuResourceAppExt, Render, RenderApp, RenderStartup, RenderSystems};
use bevy_shader::{Shader, ShaderDefVal};

use crate::sky::lights::SeenLight;

#[cfg(test)]
mod tests;

/// The shafts' shader: what shines, the three passes toward the sun, and the pass over the
/// picture.
const SHADER: Handle<Shader> = bevy_asset::uuid_handle!("3f8b1c62-d47e-4a95-b0c3-8e26f19a7d54");
pub(crate) const SHADER_SOURCE: &str = include_str!("shafts/shaders/shafts.wesl");

/// How many reads each pass toward the sun takes: `READS` in `shaders/shafts.wesl` is the same.
pub const READS: u32 = 16;

/// The share of what is left of the way toward the sun each read of the first pass moves on by: a
/// 1024th, less than a texel along the widest picture's diagonal the shafts are worked out over.
pub const FINE: f32 = 1.0 / 1024.0;

/// The share of what is left of the way each read of the three passes toward the sun moves on by:
/// the first pass's [`FINE`], and each pass after it what [`READS`] of the one before's cover, so
/// its reads fall where each of those stretches ends. `FINE`, `MIDDLE` and `COARSE` in
/// `shaders/shafts.wesl` are the same.
pub fn shares() -> [f32; 3] {
    let covered = |share: f32| 1.0 - (1.0 - share).powi(READS as i32);
    let middle = covered(FINE);
    [FINE, middle, covered(middle)]
}

/// The most texels the shafts are worked out over: about 680 by 380, a quarter of a 1360 by 760
/// picture's pixels. A larger screen's shafts are widened further, as they are soft, so they cost
/// the same on a phone's sharp screen as on a small one.
pub const MOST_TEXELS: u32 = 1 << 18;

/// How far outside the picture the sun may be, in its half sizes from its middle, before its
/// shafts are gone: they fade out from its edge to there.
pub const FADED_OUT: f32 = 1.8;

/// How bright a shaft is toward the sun, as the camera's exposure sees it, where every read along
/// its line shines as brightly as white, at Shafts 1: three times white, so shafts through the
/// gaps around a sun in a blue sky, which shines a fifth as brightly, show over sunlit ground.
pub const SHAFTS_SHARE: f32 = 3.0;

/// How long the shafts' brightness takes to ease most of the way toward how bright they are, in
/// seconds: 1 - 1/e of the way, about two thirds, in this long, and 95% in three times as long.
/// See the module's notes.
pub const EASING: f32 = 0.3;

/// How many reads across and down the shafts' brightness over the whole picture is measured from:
/// `MEASURED` in `shaders/shafts.wesl` is the same. Their average toward the sun is smooth, so this
/// few reads miss little of it.
pub const MEASURED: u32 = 16;

/// What the shafts are worked out in: one channel, a half float, which every backend draws into
/// and filters.
const FORMAT: TextureFormat = TextureFormat::R16Float;

/// What the shafts' brightness is measured and eased in, one texel: how bright they are and what
/// that has eased to, half floats.
const EASED_FORMAT: TextureFormat = TextureFormat::Rg16Float;

/// The sun a camera's shafts are drawn for, in the render world: toward it, its light as the air
/// leaves it at the camera, exposed, and its Shafts; none where Shafts is 0.
#[derive(Component, Clone, Copy, Debug, PartialEq)]
pub struct ShaftsLight {
    /// Toward the sun, in the world.
    pub toward: Vec3,
    /// Its light at the camera, exposed ([`crate::sky::lights`]).
    pub light: Vec3,
    /// How strong its shafts are: 0 draws none.
    pub strength: f32,
}

impl ShaftsLight {
    /// No shafts.
    pub const NONE: Self = Self { toward: Vec3::Y, light: Vec3::ZERO, strength: 0.0 };
}

/// The shafts a camera's key light `key` has, seen from the camera ([`crate::sky::lights`]): its
/// own where it is a sun whose Shafts is above 0, none where it is not, so they come from the light
/// the clouds are lit by.
pub fn light_of(key: Option<&SeenLight>) -> ShaftsLight {
    key.and_then(|light| {
        let strength = light.sun().map_or(0.0, |sun| sun.shafts);
        (strength > 0.0).then(|| ShaftsLight { toward: light.toward, light: light.lit(), strength })
    })
    .unwrap_or(ShaftsLight::NONE)
}

/// How many texels across and down the shafts of a camera `viewport` pixels across and down are
/// worked out over: half each way, and no more than [`MOST_TEXELS`] in all, at least one each way.
pub fn size_of(viewport: UVec2) -> UVec2 {
    let half = ((viewport + UVec2::ONE) / 2).max(UVec2::ONE);
    let texels = half.x as f32 * half.y as f32;
    if texels <= MOST_TEXELS as f32 {
        return half;
    }
    let shrink = (MOST_TEXELS as f32 / texels).sqrt();
    (half.as_vec2() * shrink).floor().as_uvec2().max(UVec2::ONE)
}

/// Where a sun `toward` stands on a camera's picture, seen through `clip_from_world`, 0 to 1 across
/// and down from its top left corner, and how much its shafts are left as it leaves the view: 1
/// within the picture, none [`FADED_OUT`] half sizes from its middle. None behind the camera, for
/// an orthographic camera, whose picture shows no point at an endless distance, or once faded out.
pub fn on_screen(clip_from_world: Mat4, toward: Vec3) -> Option<(Vec2, f32)> {
    // A point at an endless distance: what is ahead of a perspective camera has a w above 0, and
    // every such point an orthographic camera's w of 0.
    let clip = clip_from_world * toward.extend(0.0);
    if clip.w <= 1e-6 {
        return None;
    }
    let ndc = Vec2::new(clip.x, clip.y) / clip.w;
    let outside = ndc.x.abs().max(ndc.y.abs());
    let t = ((outside - 1.0) / (FADED_OUT - 1.0)).clamp(0.0, 1.0);
    let left = 1.0 - t * t * (3.0 - 2.0 * t);
    (left > 0.0).then(|| (Vec2::new(ndc.x * 0.5 + 0.5, 0.5 - ndc.y * 0.5), left))
}

/// What a camera's shaders are given for its shafts: as `struct Shafts` in `shaders/shafts.wesl`.
#[derive(Component, ShaderType, Clone, Debug, Default, PartialEq)]
pub struct ShaftsUniform {
    /// Where the sun is on the picture, 0 to 1 across and down from its top left corner.
    pub sun: Vec4,
    /// Toward the sun, in the world.
    pub toward: Vec4,
    /// What the shafts add where every read along their line shines as brightly as white: the
    /// sun's color, its brightest channel 1, times Shafts, [`SHAFTS_SHARE`] and how much is left as
    /// the sun leaves the view, linear, as the camera's exposure sees it.
    pub light: Vec4,
    /// The shafts' texels across and down, and one over each.
    pub size: Vec4,
    /// How their brightness eases this frame ([`easing`]): what is left of what it had eased to
    /// after the frames between, what is left of that after this frame, and 1 for a first frame.
    pub easing: Vec4,
}

/// How the shafts' brightness eases in a frame `frame` seconds long, `since` seconds after the
/// last frame they were drawn in, none before they first are: what is left of what it had eased to
/// after the frames between, in which they shone not at all, and what is left of that after this
/// frame, as it eases toward how bright they are over [`EASING`]; or, for a first frame, 1 in the
/// third, which takes them as they are.
pub fn easing(since: Option<f32>, frame: f32) -> Vec4 {
    let left = |seconds: f32| (-seconds.max(0.0) / EASING).exp();
    since.map_or(Vec4::new(0.0, 0.0, 1.0, 0.0), |since| {
        Vec4::new(left(since - frame), left(frame), 0.0, 0.0)
    })
}

/// What the shaders are given for shafts of `light` on a picture seen through `clip_from_world`,
/// worked out over `size` texels, their brightness eased by `easing`; none where none are drawn.
pub fn uniform_of(
    light: &ShaftsLight,
    clip_from_world: Mat4,
    size: UVec2,
    easing: Vec4,
) -> Option<ShaftsUniform> {
    let brightest = light.light.max_element();
    if light.strength <= 0.0 || brightest <= 0.0 {
        return None;
    }
    let (place, left) = on_screen(clip_from_world, light.toward)?;
    let size = size.as_vec2();
    let color = light.light / brightest;
    Some(ShaftsUniform {
        sun: place.extend(0.0).extend(0.0),
        toward: light.toward.normalize_or(Vec3::Y).extend(0.0),
        light: (color * (light.strength * SHAFTS_SHARE * left)).extend(0.0),
        size: Vec4::new(size.x, size.y, size.x.recip(), size.y.recip()),
        easing,
    })
}

/// How a camera's shafts read its depth: one sample's as a float texture, as WebGL2 reads it, or a
/// multisampled one's first sample; none in a WebGL2 build with MSAA (see the module's notes).
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
enum DepthUse {
    Single,
    Multisampled,
}

impl DepthUse {
    fn of(samples: u32) -> Option<Self> {
        if samples <= 1 {
            Some(Self::Single)
        } else if cfg!(feature = "webgl2") {
            None
        } else {
            Some(Self::Multisampled)
        }
    }

    fn index(self) -> usize {
        self as usize
    }

    fn def(self) -> ShaderDefVal {
        match self {
            Self::Single => "DEPTH_SINGLE".into(),
            Self::Multisampled => "DEPTH_MULTISAMPLED".into(),
        }
    }
}

/// Installs what draws light shafts; see the module's notes. The renderer's, and after the sky.
pub(crate) fn install_rendering(app: &mut App) {
    app.add_plugins(ShaftsPlugin);
}

struct ShaftsPlugin;

impl Plugin for ShaftsPlugin {
    fn build(&self, app: &mut App) {
        app.add_plugins(UniformComponentPlugin::<ShaftsUniform>::default());

        let Some(render_app) = app.get_sub_app_mut(RenderApp) else {
            return;
        };
        render_app
            .init_gpu_resource::<SpecializedRenderPipelines<ShaftsPipeline>>()
            .init_resource::<ShaftsTargets>()
            .add_systems(RenderStartup, init_pipeline)
            .add_systems(Render, prepare_views.in_set(RenderSystems::Queue))
            .add_systems(Render, prepare_pipelines.in_set(RenderSystems::Prepare))
            .add_systems(Render, prepare_bind_groups.in_set(RenderSystems::PrepareBindGroups))
            .add_systems(
                Core3d,
                draw.before(bevy_post_process::bloom::bloom).in_set(Core3dSystems::PostProcess),
            );
    }

    fn finish(&self, app: &mut App) {
        // Last, after every plugin that might have made the collection again, as the sky's shader
        // is put (`crate::sky`).
        if let Some(mut shaders) = app.world_mut().get_resource_mut::<Assets<Shader>>() {
            shaders
                .insert(
                    SHADER.id(),
                    Shader::from_wesl(SHADER_SOURCE, "embedded://abyss_core/shafts.wesl"),
                )
                .ok();
        }
    }
}

/// A camera's targets, kept while its sun has shafts: what shines, which the second pass toward
/// the sun writes over, the first and last passes' average, and their brightness measured and eased.
struct Targets {
    size: UVec2,
    depth: DepthUse,
    shining: (Texture, TextureView),
    spread: (Texture, TextureView),
    /// How bright the shafts are and what that has eased to, by turns: the frame before's, read as
    /// this frame's is written.
    eased: [(Texture, TextureView); 2],
    /// Which of `eased` this frame writes.
    now: usize,
    /// When they were last drawn; none before they first are.
    last_drawn: Option<Instant>,
    /// Whether they are drawn this frame: the sun is in view or near it.
    drawn: bool,
    seen: bool,
}

/// Each camera's targets, by its view's entity in the render world.
#[derive(Resource, Default)]
struct ShaftsTargets(HashMap<Entity, Targets>);

fn target(
    device: &RenderDevice,
    size: UVec2,
    format: TextureFormat,
    label: &'static str,
) -> (Texture, TextureView) {
    let texture = device.create_texture(&TextureDescriptor {
        label: Some(label),
        size: Extent3d { width: size.x, height: size.y, depth_or_array_layers: 1 },
        mip_level_count: 1,
        sample_count: 1,
        dimension: TextureDimension::D2,
        format,
        usage: TextureUsages::RENDER_ATTACHMENT | TextureUsages::TEXTURE_BINDING,
        view_formats: &[],
    });
    let view = texture.create_view(&TextureViewDescriptor::default());
    (texture, view)
}

fn made(device: &RenderDevice, size: UVec2, depth: DepthUse) -> Targets {
    Targets {
        size,
        depth,
        shining: target(device, size, FORMAT, "abyss_shafts_shining"),
        spread: target(device, size, FORMAT, "abyss_shafts_spread"),
        eased: [
            target(device, UVec2::ONE, EASED_FORMAT, "abyss_shafts_eased"),
            target(device, UVec2::ONE, EASED_FORMAT, "abyss_shafts_eased"),
        ],
        now: 0,
        last_drawn: None,
        drawn: false,
        seen: false,
    }
}

/// Each camera's targets made for its size while its sun has shafts, and its uniform filled where
/// they are drawn this frame, their brightness eased by the time since the frame before (see the
/// module's notes). Its depth is left readable while its sun has shafts, so it is not made again
/// each time the sun comes into view.
#[allow(
    clippy::type_complexity,
    reason = "what a camera's shafts are drawn into, as Bevy writes a query of it"
)]
fn prepare_views(
    mut targets: ResMut<ShaftsTargets>,
    device: Res<RenderDevice>,
    mut last_frame: Local<Option<Instant>>,
    mut views: Query<(
        Entity,
        &ShaftsLight,
        &ExtractedView,
        &ExtractedCamera,
        &Msaa,
        &mut ShaftsUniform,
        Option<&mut Camera3d>,
    )>,
) {
    for kept in targets.0.values_mut() {
        kept.seen = false;
    }
    let now = Instant::now();
    let frame = last_frame.replace(now).map_or(0.0, |was| now.duration_since(was).as_secs_f32());

    for (entity, light, view, camera, msaa, mut uniform, camera_3d) in &mut views {
        if light.strength <= 0.0 {
            continue;
        }
        let (Some(depth), Some(full)) = (
            DepthUse::of(msaa.samples()),
            camera.physical_viewport_size.filter(|size| size.x > 0 && size.y > 0),
        ) else {
            continue;
        };
        let size = size_of(full);
        let made = targets.0.entry(entity).or_insert_with(|| made(&device, size, depth));
        if made.size != size || made.depth != depth {
            *made = self::made(&device, size, depth);
        }
        made.seen = true;
        if let Some(mut camera_3d) = camera_3d {
            camera_3d.depth_texture_usages.0 |= TextureUsages::TEXTURE_BINDING.bits();
        }

        let clip_from_world = view
            .clip_from_world
            .unwrap_or_else(|| view.clip_from_view * view.world_from_view.to_matrix().inverse());
        let since = made.last_drawn.map(|was| now.duration_since(was).as_secs_f32());
        let worked = uniform_of(light, clip_from_world, size, easing(since, frame));
        made.drawn = worked.is_some();
        if made.drawn {
            made.last_drawn = Some(now);
            made.now = 1 - made.now;
        }
        *uniform = worked.unwrap_or_default();
    }

    targets.0.retain(|_, kept| kept.seen);
}

#[derive(Resource)]
struct ShaftsPipeline {
    /// What shines, by how the depth is read ([`DepthUse::index`]).
    shining: [BindGroupLayoutDescriptor; 2],
    /// The picture what shines is read from, bound apart.
    picture: BindGroupLayoutDescriptor,
    toward: BindGroupLayoutDescriptor,
    /// The pass that measures and eases their brightness.
    eased: BindGroupLayoutDescriptor,
    over: BindGroupLayoutDescriptor,
    clamped: Sampler,
    /// What one sample's depth is read through.
    nearest: Sampler,
}

fn init_pipeline(mut commands: Commands, device: Res<RenderDevice>) {
    let filtered = || TextureSampleType::Float { filterable: true };
    let shining = |depth: DepthUse| {
        let [lut_texture, lut_sampler] = get_lut_bind_group_layout_entries();
        let entries = BindGroupLayoutEntries::with_indices(
            ShaderStages::FRAGMENT,
            (
                (0, uniform_buffer::<ViewUniform>(true)),
                (1, uniform_buffer::<ShaftsUniform>(true)),
                (8, lut_texture),
                (9, lut_sampler),
            ),
        );
        let mut entries = entries.to_vec();
        match depth {
            DepthUse::Single => entries.extend([
                texture_2d(TextureSampleType::Float { filterable: false })
                    .build(4, ShaderStages::FRAGMENT),
                sampler(SamplerBindingType::NonFiltering).build(5, ShaderStages::FRAGMENT),
            ]),
            DepthUse::Multisampled => {
                entries.push(texture_depth_2d_multisampled().build(4, ShaderStages::FRAGMENT));
            }
        }
        BindGroupLayoutDescriptor::new("abyss_shafts_shining_layout", &entries)
    };
    // Read texel by texel, so any format a camera draws into will do.
    let picture = BindGroupLayoutDescriptor::new(
        "abyss_shafts_picture_layout",
        &BindGroupLayoutEntries::single(
            ShaderStages::FRAGMENT,
            texture_2d(TextureSampleType::Float { filterable: false }),
        ),
    );
    let toward = BindGroupLayoutDescriptor::new(
        "abyss_shafts_toward_layout",
        &BindGroupLayoutEntries::with_indices(
            ShaderStages::FRAGMENT,
            (
                (1, uniform_buffer::<ShaftsUniform>(true)),
                (3, sampler(SamplerBindingType::Filtering)),
                (6, texture_2d(filtered())),
            ),
        ),
    );
    // The brightness measured and eased is read texel by texel.
    let loaded = || texture_2d(TextureSampleType::Float { filterable: false });
    let eased = BindGroupLayoutDescriptor::new(
        "abyss_shafts_eased_layout",
        &BindGroupLayoutEntries::with_indices(
            ShaderStages::FRAGMENT,
            (
                (1, uniform_buffer::<ShaftsUniform>(true)),
                (3, sampler(SamplerBindingType::Filtering)),
                (7, texture_2d(filtered())),
                (10, loaded()),
            ),
        ),
    );
    let [lut_texture, lut_sampler] = get_lut_bind_group_layout_entries();
    let over = BindGroupLayoutDescriptor::new(
        "abyss_shafts_over_layout",
        &BindGroupLayoutEntries::with_indices(
            ShaderStages::FRAGMENT,
            (
                (0, uniform_buffer::<ViewUniform>(true)),
                (1, uniform_buffer::<ShaftsUniform>(true)),
                (3, sampler(SamplerBindingType::Filtering)),
                (7, texture_2d(filtered())),
                (8, lut_texture),
                (9, lut_sampler),
                (10, loaded()),
            ),
        ),
    );
    let sampler_of = |filter: FilterMode, label: &'static str| {
        device.create_sampler(&SamplerDescriptor {
            label: Some(label),
            address_mode_u: AddressMode::ClampToEdge,
            address_mode_v: AddressMode::ClampToEdge,
            address_mode_w: AddressMode::ClampToEdge,
            mag_filter: filter,
            min_filter: filter,
            ..Default::default()
        })
    };
    commands.insert_resource(ShaftsPipeline {
        shining: [shining(DepthUse::Single), shining(DepthUse::Multisampled)],
        picture,
        toward,
        eased,
        over,
        clamped: sampler_of(FilterMode::Linear, "abyss_shafts_clamped"),
        nearest: sampler_of(FilterMode::Nearest, "abyss_shafts_nearest"),
    });
}

/// The pass toward the sun a pipeline draws: its entry point in `shaders/shafts.wesl`.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
enum Toward {
    Fine,
    Middle,
    Coarse,
}

impl Toward {
    fn entry(self) -> &'static str {
        match self {
            Self::Fine => "fine",
            Self::Middle => "middle",
            Self::Coarse => "coarse",
        }
    }
}

/// Which pipeline is wanted: a pass's, and for what shines and the pass over the picture, how the
/// camera draws.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
enum ShaftsKey {
    Shining {
        depth: DepthUse,
        /// How a camera in HDR maps its picture, which is mapped first to be read as it shows;
        /// none for one that maps as it draws, or does not map.
        map: Option<Tonemapping>,
    },
    Toward(Toward),
    /// The pass that measures and eases their brightness.
    Eased,
    Over {
        format: TextureFormat,
        /// Whether the camera maps its colors as each is drawn: not in HDR.
        mapped: bool,
        tonemapping: Option<Tonemapping>,
    },
}

/// Where the lookup tables Bevy's mapping reads are bound, by these two switches
/// (bevy_core_pipeline 0.20.1, `src/tonemapping/lut_bindings.wesl`), and how it maps.
fn mapping_defs(tonemapping: Option<Tonemapping>, switch: &'static str) -> Vec<ShaderDefVal> {
    let mut defs = vec![
        ShaderDefVal::UInt("TONEMAPPING_LUT_TEXTURE_BINDING_INDEX".into(), 8),
        ShaderDefVal::UInt("TONEMAPPING_LUT_SAMPLER_BINDING_INDEX".into(), 9),
    ];
    if let Some(tonemapping) = tonemapping {
        defs.push(switch.into());
        defs.push(crate::sky::tonemapping_def(tonemapping).into());
    }
    defs
}

impl SpecializedRenderPipeline for ShaftsPipeline {
    type Key = ShaftsKey;

    fn specialize(&self, key: Self::Key) -> RenderPipelineDescriptor {
        let vertex = VertexState { shader: SHADER, ..Default::default() };
        let pass =
            |label: &str, layout: Vec<BindGroupLayoutDescriptor>, entry: &str, defs, format| {
                RenderPipelineDescriptor {
                    label: Some(label.to_owned().into()),
                    layout,
                    vertex: vertex.clone(),
                    fragment: Some(FragmentState {
                        shader: SHADER,
                        shader_defs: defs,
                        entry_point: Some(entry.to_owned().into()),
                        targets: vec![Some(ColorTargetState {
                            format,
                            blend: None,
                            write_mask: ColorWrites::ALL,
                        })],
                        ..Default::default()
                    }),
                    ..Default::default()
                }
            };
        match key {
            ShaftsKey::Shining { depth, map } => {
                let mut defs = mapping_defs(map, "MAP_PICTURE");
                defs.push(depth.def());
                pass(
                    "abyss_shafts_shining",
                    vec![self.shining[depth.index()].clone(), self.picture.clone()],
                    "shining",
                    defs,
                    FORMAT,
                )
            }
            ShaftsKey::Toward(toward) => pass(
                "abyss_shafts_toward",
                vec![self.toward.clone()],
                toward.entry(),
                Vec::new(),
                FORMAT,
            ),
            ShaftsKey::Eased => pass(
                "abyss_shafts_eased",
                vec![self.eased.clone()],
                "ease",
                Vec::new(),
                EASED_FORMAT,
            ),
            ShaftsKey::Over { format, mapped, tonemapping } => {
                let defs = mapping_defs(tonemapping.filter(|_| mapped), "TONEMAP_IN_SHADER");
                // Light added in HDR; screened over colors already mapped, which it brightens by
                // its share of what is left below white. The alpha kept.
                let color = if mapped {
                    BlendComponent {
                        src_factor: BlendFactor::OneMinusDst,
                        dst_factor: BlendFactor::One,
                        operation: BlendOperation::Add,
                    }
                } else {
                    BlendComponent {
                        src_factor: BlendFactor::One,
                        dst_factor: BlendFactor::One,
                        operation: BlendOperation::Add,
                    }
                };
                let alpha = BlendComponent {
                    src_factor: BlendFactor::Zero,
                    dst_factor: BlendFactor::One,
                    operation: BlendOperation::Add,
                };
                RenderPipelineDescriptor {
                    label: Some("abyss_shafts_over".into()),
                    layout: vec![self.over.clone()],
                    vertex,
                    fragment: Some(FragmentState {
                        shader: SHADER,
                        shader_defs: defs,
                        entry_point: Some("over".into()),
                        targets: vec![Some(ColorTargetState {
                            format,
                            blend: Some(BlendState { color, alpha }),
                            write_mask: ColorWrites::ALL,
                        })],
                        ..Default::default()
                    }),
                    ..Default::default()
                }
            }
        }
    }
}

/// What a camera draws its shafts with, in the render world: each pass's pipeline. Public as
/// [`crate::sky::SkyPipelineId`] is, being among what the sky's sync takes off.
#[derive(Component)]
pub struct ShaftsPipelines {
    shining: CachedRenderPipelineId,
    fine: CachedRenderPipelineId,
    middle: CachedRenderPipelineId,
    coarse: CachedRenderPipelineId,
    eased: CachedRenderPipelineId,
    over: CachedRenderPipelineId,
}

fn prepare_pipelines(
    mut commands: Commands,
    cache: Res<PipelineCache>,
    mut pipelines: ResMut<SpecializedRenderPipelines<ShaftsPipeline>>,
    pipeline: Res<ShaftsPipeline>,
    targets: Res<ShaftsTargets>,
    views: Query<
        (Entity, &ExtractedView, &ExtractedCamera, Option<&Tonemapping>),
        With<ShaftsLight>,
    >,
) {
    for (entity, view, camera, tonemapping) in &views {
        // Whatever the sun's place, so the shafts do not wait for their pipelines once it is in
        // view.
        let Some(made) = targets.0.get(&entity) else {
            commands.entity(entity).remove::<(ShaftsPipelines, ShaftsBindGroups)>();
            continue;
        };
        let shining = ShaftsKey::Shining {
            depth: made.depth,
            map: tonemapping.copied().filter(|_| camera.hdr),
        };
        let over = ShaftsKey::Over {
            format: view.target_format,
            mapped: !camera.hdr,
            tonemapping: tonemapping.copied(),
        };
        let mut specialize = |key| pipelines.specialize(&cache, &pipeline, key);
        commands.entity(entity).insert(ShaftsPipelines {
            shining: specialize(shining),
            fine: specialize(ShaftsKey::Toward(Toward::Fine)),
            middle: specialize(ShaftsKey::Toward(Toward::Middle)),
            coarse: specialize(ShaftsKey::Toward(Toward::Coarse)),
            eased: specialize(ShaftsKey::Eased),
            over: specialize(over),
        });
    }
}

/// What a camera draws its shafts with bound, in the render world: each pass's, all but the
/// picture what shines is read from, which is bound as they are drawn. Public as
/// [`ShaftsPipelines`] is.
#[derive(Component)]
pub struct ShaftsBindGroups {
    shining: BindGroup,
    fine: BindGroup,
    middle: BindGroup,
    coarse: BindGroup,
    eased: BindGroup,
    over: BindGroup,
}

#[allow(
    clippy::too_many_arguments,
    reason = "what the shafts' bind groups are made of, each a resource of Bevy's"
)]
#[allow(
    clippy::type_complexity,
    reason = "what a camera's shafts are bound with, as Bevy writes a query of it"
)]
fn prepare_bind_groups(
    mut commands: Commands,
    pipeline: Res<ShaftsPipeline>,
    cache: Res<PipelineCache>,
    device: Res<RenderDevice>,
    view_uniforms: Res<ViewUniforms>,
    shafts_uniforms: Res<ComponentUniforms<ShaftsUniform>>,
    targets: Res<ShaftsTargets>,
    luts: Res<TonemappingLuts>,
    images: Res<RenderAssets<GpuImage>>,
    fallback: Res<FallbackImage>,
    views: Query<(Entity, &ViewDepthStencilTexture, Option<&Tonemapping>), With<ShaftsPipelines>>,
) {
    let (Some(view_binding), Some(shafts_binding)) =
        (view_uniforms.uniforms.binding(), shafts_uniforms.uniforms().binding())
    else {
        return;
    };

    for (entity, depth, tonemapping) in &views {
        let (Some(made), Some(depth_view)) =
            (targets.0.get(&entity), depth.attachment.depth_stencil_views().depth_only_view())
        else {
            commands.entity(entity).remove::<ShaftsBindGroups>();
            continue;
        };
        let (lut_texture, lut_sampler) =
            get_lut_bindings(&images, &luts, tonemapping.unwrap_or(&Tonemapping::None), &fallback);

        let mut shining_entries = BindGroupEntries::with_indices((
            (0, view_binding.clone()),
            (1, shafts_binding.clone()),
            (8, lut_texture),
            (9, lut_sampler),
        ))
        .to_vec();
        shining_entries.push(BindGroupEntry {
            binding: 4,
            resource: BindingResource::TextureView(depth_view),
        });
        if made.depth == DepthUse::Single {
            shining_entries.push(BindGroupEntry {
                binding: 5,
                resource: BindingResource::Sampler(&pipeline.nearest),
            });
        }
        let shining = device.create_bind_group(
            "abyss_shafts_shining_bind_group",
            &cache.get_bind_group_layout(&pipeline.shining[made.depth.index()]),
            &shining_entries,
        );
        let toward = |source: &TextureView, label: &'static str| {
            device.create_bind_group(
                label,
                &cache.get_bind_group_layout(&pipeline.toward),
                &BindGroupEntries::with_indices((
                    (1, shafts_binding.clone()),
                    (3, &pipeline.clamped),
                    (6, source),
                )),
            )
        };
        // What shines into the spread, back into the first target, then into the spread again.
        let fine = toward(&made.shining.1, "abyss_shafts_fine_bind_group");
        let middle = toward(&made.spread.1, "abyss_shafts_middle_bind_group");
        let coarse = toward(&made.shining.1, "abyss_shafts_coarse_bind_group");
        // This frame's brightness eased from the frame before's, then read over the picture.
        let (now, before) = (&made.eased[made.now].1, &made.eased[1 - made.now].1);
        let eased = device.create_bind_group(
            "abyss_shafts_eased_bind_group",
            &cache.get_bind_group_layout(&pipeline.eased),
            &BindGroupEntries::with_indices((
                (1, shafts_binding.clone()),
                (3, &pipeline.clamped),
                (7, &made.spread.1),
                (10, before),
            )),
        );
        let over = device.create_bind_group(
            "abyss_shafts_over_bind_group",
            &cache.get_bind_group_layout(&pipeline.over),
            &BindGroupEntries::with_indices((
                (0, view_binding.clone()),
                (1, shafts_binding.clone()),
                (3, &pipeline.clamped),
                (7, &made.spread.1),
                (8, lut_texture),
                (9, lut_sampler),
                (10, now),
            )),
        );
        commands.entity(entity).insert(ShaftsBindGroups {
            shining,
            fine,
            middle,
            coarse,
            eased,
            over,
        });
    }
}

fn cleared(view: &TextureView) -> Option<RenderPassColorAttachment<'_>> {
    Some(RenderPassColorAttachment {
        view,
        depth_slice: None,
        resolve_target: None,
        ops: Operations { load: LoadOp::Clear(Default::default()), store: StoreOp::Store },
    })
}

/// Draws a camera's shafts over its picture; see the module's notes. The picture what shines is
/// read from is bound here, as Bevy's Bloom binds it (`src/bloom/mod.rs:136-148`): which of the
/// camera's two main textures holds it depends on the effects drawn before.
#[allow(
    clippy::type_complexity,
    reason = "what a camera's shafts are drawn with, as Bevy writes a query of it"
)]
fn draw(
    view: ViewQuery<(
        Entity,
        &ExtractedCamera,
        &ViewTarget,
        &ViewUniformOffset,
        &DynamicUniformIndex<ShaftsUniform>,
        &ShaftsPipelines,
        &ShaftsBindGroups,
        Option<&MainPassResolutionOverride>,
    )>,
    targets: Res<ShaftsTargets>,
    pipeline: Res<ShaftsPipeline>,
    cache: Res<PipelineCache>,
    mut ctx: RenderContext,
) {
    let (entity, camera, target, view_offset, shafts_offset, pipelines, bind_groups, resolution) =
        view.into_inner();
    let (
        Some(made),
        Some(shining),
        Some(fine),
        Some(middle),
        Some(coarse),
        Some(eased),
        Some(over),
    ) = (
        targets.0.get(&entity).filter(|made| made.drawn),
        cache.get_render_pipeline(pipelines.shining),
        cache.get_render_pipeline(pipelines.fine),
        cache.get_render_pipeline(pipelines.middle),
        cache.get_render_pipeline(pipelines.coarse),
        cache.get_render_pipeline(pipelines.eased),
        cache.get_render_pipeline(pipelines.over),
    )
    else {
        return;
    };
    let offsets = [view_offset.offset, shafts_offset.index()];
    let diagnostics = ctx.diagnostic_recorder();
    let diagnostics = diagnostics.as_deref();
    let span = diagnostics.time_span(ctx.command_encoder(), "abyss_shafts");
    let picture = ctx.render_device().create_bind_group(
        "abyss_shafts_picture_bind_group",
        &cache.get_bind_group_layout(&pipeline.picture),
        &BindGroupEntries::single(target.main_texture_view()),
    );

    let passes = [
        ("abyss_shafts_shining", &made.shining.1, shining, &bind_groups.shining, &offsets[..]),
        ("abyss_shafts_fine", &made.spread.1, fine, &bind_groups.fine, &offsets[1..]),
        ("abyss_shafts_middle", &made.shining.1, middle, &bind_groups.middle, &offsets[1..]),
        ("abyss_shafts_coarse", &made.spread.1, coarse, &bind_groups.coarse, &offsets[1..]),
        ("abyss_shafts_eased", &made.eased[made.now].1, eased, &bind_groups.eased, &offsets[1..]),
    ];
    for (place, (label, into, pass_pipeline, bound, offsets)) in passes.into_iter().enumerate() {
        let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
            label: Some(label),
            color_attachments: &[cleared(into)],
            depth_stencil_attachment: None,
            timestamp_writes: None,
            occlusion_query_set: None,
            multiview_mask: None,
        });
        pass.set_render_pipeline(pass_pipeline);
        pass.set_bind_group(0, bound, offsets);
        if place == 0 {
            pass.set_bind_group(1, &picture, &[]);
        }
        pass.draw(0..3, 0..1);
    }

    {
        let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
            label: Some("abyss_shafts_over"),
            color_attachments: &[Some(target.get_unsampled_color_attachment())],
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
        pass.set_bind_group(0, &bind_groups.over, &offsets);
        pass.draw(0..3, 0..1);
    }
    span.end(ctx.command_encoder());
}
