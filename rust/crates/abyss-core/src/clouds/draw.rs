//! What draws a camera's clouds, in the render world: three passes each frame, after its sky and
//! before its transmissive and transparent passes.
//!
//! 1. **March**: a target a quarter or a sixteenth the camera's size (its Quality), a ray for each
//!    texel stepped through the band as far as the scene's depth, each frame's steps starting a
//!    little further along ([`march_start`]; [`super::noise`] holds the noise it reads).
//! 2. **Gather**: each texel blended with the frames before, found where they were by last frame's
//!    clip space; where the camera moved far or what stands in front of the clouds changed, this
//!    frame's texel and its neighbors, averaged, stand in for them.
//! 3. **Blend**: what was gathered, widened to the camera's size and blended over what it drew.
//!
//! # The scene's depth
//!
//! The march and the blend read the camera's depth, which Bevy's main pass is made to leave
//! readable, as Bevy's own volumetric fog makes it (bevy_pbr 0.20.1,
//! `src/volumetric_fog/render.rs:698-711`). WebGL2 cannot read a multisampled texture, so a WebGL2
//! camera with MSAA marches the whole band and blends only where nothing was drawn, the far
//! plane, as its sky is drawn (`crate::sky`).

use std::collections::HashMap;
use std::f32::consts::FRAC_PI_2;

use bevy_app::{App, Plugin};
use bevy_asset::{AssetId, Assets, Handle};
use bevy_camera::visibility::{RenderLayers, ViewVisibility};
use bevy_camera::{Camera3d, MainPassResolutionOverride, Viewport};
use bevy_color::LinearRgba;
use bevy_core_pipeline::core_3d::{
    CORE_3D_DEPTH_FORMAT, main_opaque_pass_3d, main_transparent_pass_3d,
};
use bevy_core_pipeline::schedule::{Core3d, Core3dSystems};
use bevy_core_pipeline::tonemapping::{
    DebandDither, Tonemapping, TonemappingLuts, get_lut_bind_group_layout_entries, get_lut_bindings,
};
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_light::{DirectionalLight, EnvironmentMapLight};
use bevy_math::{Mat4, UVec2, Vec3, Vec4, proj};
use bevy_render::camera::ExtractedCamera;
use bevy_render::extract_component::{
    ComponentUniforms, DynamicUniformIndex, UniformComponentPlugin,
};
use bevy_render::render_asset::RenderAssets;
use bevy_render::render_resource::binding_types::{
    sampler, texture_2d, texture_3d, texture_cube, texture_depth_2d_multisampled, uniform_buffer,
};
use bevy_render::render_resource::{
    AddressMode, BindGroup, BindGroupEntries, BindGroupLayoutDescriptor, BindGroupLayoutEntries,
    BindingResource, BlendComponent, BlendFactor, BlendOperation, BlendState,
    CachedRenderPipelineId, ColorTargetState, ColorWrites, CompareFunction, DepthBiasState,
    DepthStencilState, Extent3d, FilterMode, FragmentState, LoadOp, MultisampleState, Operations,
    PipelineCache, RenderPassColorAttachment, RenderPassDescriptor, RenderPipelineDescriptor,
    Sampler, SamplerBindingType, SamplerDescriptor, ShaderStages, ShaderType,
    SpecializedRenderPipeline, SpecializedRenderPipelines, StencilState, StoreOp, Texture,
    TextureDescriptor, TextureDimension, TextureFormat, TextureSampleType, TextureUsages,
    TextureView, TextureViewDescriptor, VertexState,
};
use bevy_render::renderer::{RenderContext, RenderDevice, ViewQuery};
use bevy_render::sync_component::{SyncComponent, SyncComponentPlugin};
use bevy_render::sync_world::RenderEntity;
use bevy_render::texture::{FallbackImage, GpuImage};
use bevy_render::view::{
    ExtractedView, Msaa, ViewDepthStencilTexture, ViewTarget, ViewUniform, ViewUniformOffset,
    ViewUniforms,
};
use bevy_render::{
    Extract, ExtractSchedule, GpuResourceAppExt, Render, RenderApp, RenderStartup, RenderSystems,
};
use bevy_shader::{Shader, ShaderDefVal};
use bevy_time::Time;
use bevy_transform::components::GlobalTransform;

use super::noise::{self, CloudNoise};
use super::{Around, Clouds, Worked, sun_of, worked};
use crate::sky::Sky;

/// The passes' shared module: the uniform, which way a pixel looks, where a ray crosses the band.
const COMMON_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("2b8f6a14-73c9-4e05-a1d6-5c9e0f3b7d82");
const MARCH_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("8d41c7e2-0f5a-4b93-9e6d-3a7b2c18f450");
const GATHER_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("c6e2093b-5d1f-4a87-b3c4-91f0e7a5d26b");
const BLEND_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("47a9d1f3-e86b-4c25-8f0a-b2d3c6e91745");
/// The engine's noise for clouds ([`super::noise`]).
pub(crate) const NOISE_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("e3b5a720-9c4d-4f18-86e1-0d7f2a3c5b94");

pub(crate) const COMMON_SOURCE: &str = include_str!("shaders/clouds.wesl");
pub(crate) const MARCH_SOURCE: &str = include_str!("shaders/clouds_march.wesl");
pub(crate) const GATHER_SOURCE: &str = include_str!("shaders/clouds_gather.wesl");
pub(crate) const BLEND_SOURCE: &str = include_str!("shaders/clouds_blend.wesl");
pub(crate) const NOISE_SOURCE: &str = include_str!("shaders/clouds_noise.wesl");

/// Each shader, its source and the path its module is named by.
const SHADERS: [(Handle<Shader>, &str, &str); 5] = [
    (COMMON_SHADER, COMMON_SOURCE, "embedded://abyss_core/clouds.wesl"),
    (MARCH_SHADER, MARCH_SOURCE, "embedded://abyss_core/clouds_march.wesl"),
    (GATHER_SHADER, GATHER_SOURCE, "embedded://abyss_core/clouds_gather.wesl"),
    (BLEND_SHADER, BLEND_SOURCE, "embedded://abyss_core/clouds_blend.wesl"),
    (NOISE_SHADER, NOISE_SOURCE, "embedded://abyss_core/clouds_noise.wesl"),
];

/// What the march writes the clouds' light and what still shows behind them into.
const LIGHT_FORMAT: TextureFormat = TextureFormat::Rgba16Float;

/// What the march writes how far away the clouds are into, and how far each ray went, in meters:
/// past what a half float keeps of a band tens of kilometers away.
const DISTANCE_FORMAT: TextureFormat = TextureFormat::Rg32Float;

/// The golden ratio's fraction, which each frame's march starts that much further along its step
/// by ([`march_start`]): any run of frames it steps through spreads evenly over the step.
const GOLDEN_FRACTION: f64 = 0.618_033_988_749_895;

pub(crate) fn install(app: &mut App) {
    app.add_plugins(CloudsPlugin);
}

struct CloudsPlugin;

impl SyncComponent<RenderApp> for Clouds {
    type Target = (ExtractedClouds, CloudsUniform, CloudsPipelines, CloudsBindGroups);
}

impl Plugin for CloudsPlugin {
    fn build(&self, app: &mut App) {
        app.add_plugins((
            SyncComponentPlugin::<Clouds>::default(),
            UniformComponentPlugin::<CloudsUniform>::default(),
        ));

        let Some(render_app) = app.get_sub_app_mut(RenderApp) else {
            return;
        };

        render_app
            .init_gpu_resource::<SpecializedRenderPipelines<CloudsPipeline>>()
            .init_resource::<CloudsTargets>()
            .init_resource::<CloudNoise>()
            .add_systems(ExtractSchedule, extract)
            .add_systems(RenderStartup, (init_pipeline, noise::init))
            .add_systems(Render, prepare_views.in_set(RenderSystems::Queue))
            .add_systems(Render, (prepare_pipelines, noise::make).in_set(RenderSystems::Prepare))
            .add_systems(Render, prepare_bind_groups.in_set(RenderSystems::PrepareBindGroups))
            .add_systems(
                Core3d,
                draw.after(main_opaque_pass_3d)
                    .after(crate::sky::draw)
                    .before(bevy_pbr::main_transmissive_pass_3d)
                    .before(main_transparent_pass_3d)
                    .in_set(Core3dSystems::MainPass),
            );
    }

    fn finish(&self, app: &mut App) {
        // Last, after every plugin that might have made the collection again, as the sky's shader
        // is put (`crate::sky`).
        if let Some(mut shaders) = app.world_mut().get_resource_mut::<Assets<Shader>>() {
            for (handle, source, path) in SHADERS {
                shaders.insert(handle.id(), Shader::from_wesl(source, path)).ok();
            }
        }
    }
}

/// A camera's clouds in the render world, as the main world gives them.
#[derive(Component, Clone)]
pub struct ExtractedClouds {
    worked: Worked,
    reduction: u32,
    shape: Option<AssetId<Image>>,
    detail: Option<AssetId<Image>>,
    weather: Option<AssetId<Image>>,
    /// A Skybox's diffuse light the camera is lit by, and how strong it is.
    sky_light: Option<(AssetId<Image>, f32)>,
}

/// What the clouds' shaders are given for a camera: as `struct Clouds` in `shaders/clouds.wesl`.
#[derive(Component, ShaderType, Clone, Debug, Default)]
pub struct CloudsUniform {
    band: Vec4,
    shape: Vec4,
    scale: Vec4,
    shape_offset: Vec4,
    detail_offset: Vec4,
    weather_offset: Vec4,
    toward: Vec4,
    sun: Vec4,
    ambient_top: Vec4,
    ambient_bottom: Vec4,
    color: Vec4,
    march: Vec4,
    frame: Vec4,
    previous_clip_from_world: Mat4,
}

/// A handle's asset, where it names one.
fn named(handle: &Handle<Image>) -> Option<AssetId<Image>> {
    (*handle != Handle::default()).then(|| handle.id())
}

#[allow(
    clippy::type_complexity,
    reason = "a camera's clouds and the lights it sees, as Bevy writes a query of them"
)]
fn extract(
    mut commands: Commands,
    time: Extract<Res<Time>>,
    cameras: Extract<
        Query<(
            RenderEntity,
            &Clouds,
            Option<&Sky>,
            Option<&EnvironmentMapLight>,
            Option<&RenderLayers>,
        )>,
    >,
    lights: Extract<
        Query<(
            &DirectionalLight,
            &GlobalTransform,
            Option<&ViewVisibility>,
            Option<&RenderLayers>,
        )>,
    >,
) {
    for (entity, clouds, sky, light, layers) in &cameras {
        let sun = sun_of(
            crate::sky::seen_by(layers, lights.iter())
                .map(|glowing| (glowing.toward, glowing.light)),
        );
        let around = sky.map_or_else(Around::default, |sky| Around {
            top: LinearRgba::from(sky.top),
            bottom: LinearRgba::from(sky.horizon),
        });
        let sky_light = match (sky, light) {
            (None, Some(light)) => Some((light.diffuse_map.id(), light.intensity)),
            _ => None,
        };
        commands.entity(entity).try_insert((
            ExtractedClouds {
                worked: worked(clouds, time.elapsed_secs_f64(), sun, around),
                reduction: clouds.quality.reduction(),
                shape: named(&clouds.shape_texture),
                detail: named(&clouds.detail_texture),
                weather: named(&clouds.weather_texture),
                sky_light,
            },
            CloudsUniform::default(),
        ));
    }
}

/// How a camera's clouds read its depth.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
enum DepthUse {
    /// Not at all: the band is marched whole and blended only over the far plane.
    Tested,
    /// A depth texture of one sample, bound as an unfilterable float texture and read through a
    /// nearest sampler, as WebGL2 reads it; see the march shader's notes.
    Single,
    /// A multisampled depth texture, its first sample.
    Multisampled,
}

impl DepthUse {
    fn of(samples: u32) -> Self {
        if samples <= 1 {
            Self::Single
        } else if cfg!(feature = "webgl2") {
            Self::Tested
        } else {
            Self::Multisampled
        }
    }

    fn index(self) -> usize {
        self as usize
    }

    fn defs(self) -> Vec<ShaderDefVal> {
        match self {
            Self::Tested => Vec::new(),
            Self::Single => vec!["DEPTH_SINGLE".into()],
            Self::Multisampled => vec!["DEPTH_MULTISAMPLED".into()],
        }
    }
}

/// A camera's targets, kept from frame to frame: the march's light, its distances last frame and
/// this one, and what was gathered last frame and this one, in turn.
struct Targets {
    size: UVec2,
    light: (Texture, TextureView),
    distance: [(Texture, TextureView); 2],
    gathered: [(Texture, TextureView); 2],
    /// Which of `distance` and `gathered` this frame writes.
    now: usize,
    frame: u32,
    /// Last frame's clip space, as the clouds are looked through, and where the camera was.
    previous: Option<(Mat4, Vec3)>,
    seen: bool,
}

/// Each camera's targets, by its view's entity in the render world.
#[derive(Resource, Default)]
struct CloudsTargets(HashMap<Entity, Targets>);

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

/// Each camera's targets made for its size, and its uniform filled with what changes each frame:
/// the march's size, the frame's number, last frame's clip space. Its depth is left readable
/// where its clouds read it.
#[allow(
    clippy::type_complexity,
    reason = "what a camera's clouds are drawn into, as Bevy writes a query of it"
)]
fn prepare_views(
    mut targets: ResMut<CloudsTargets>,
    device: Res<RenderDevice>,
    images: Res<RenderAssets<GpuImage>>,
    mut views: Query<(
        Entity,
        &ExtractedClouds,
        &ExtractedView,
        &ExtractedCamera,
        &Msaa,
        &mut CloudsUniform,
        Option<&mut Camera3d>,
    )>,
) {
    for kept in targets.0.values_mut() {
        kept.seen = false;
    }

    for (entity, clouds, view, camera, msaa, mut uniform, camera_3d) in &mut views {
        let Some(full) = camera.physical_viewport_size.filter(|size| size.x > 0 && size.y > 0)
        else {
            continue;
        };
        let size = (full + UVec2::splat(clouds.reduction - 1)) / clouds.reduction;
        let made = targets.0.entry(entity).or_insert_with(|| made(&device, size));
        if made.size != size {
            *made = self::made(&device, size);
        }
        made.seen = true;

        let projection = cloud_projection(view.clip_from_view, full.x as f32 / full.y as f32);
        let now = projection * view.world_from_view.to_matrix().inverse();
        let position = view.world_from_view.translation();
        let gathered = made.previous.is_some();
        let (previous, moved) =
            made.previous.map_or((now, 0.0), |(clip, was)| (clip, was.distance(position)));
        made.now = (made.frame % 2) as usize;

        let worked = &clouds.worked;
        let own_weather = clouds.weather.is_some_and(|id| is_flat(images.get(id)));
        *uniform = CloudsUniform {
            band: worked.band,
            shape: worked.shape,
            scale: worked.scale.truncate().extend(if own_weather { 1.0 } else { 0.0 }),
            shape_offset: worked.shape_offset,
            detail_offset: worked.detail_offset,
            weather_offset: worked.weather_offset,
            toward: worked.toward,
            sun: worked.sun,
            ambient_top: worked.ambient_top.truncate().extend(if clouds.sky_light.is_some() {
                1.0
            } else {
                0.0
            }),
            ambient_bottom: worked
                .ambient_bottom
                .truncate()
                .extend(clouds.sky_light.map_or(0.0, |(_, strength)| strength)),
            color: worked.color,
            march: Vec4::new(
                worked.steps.0 as f32,
                worked.steps.1 as f32,
                size.x as f32,
                size.y as f32,
            ),
            frame: Vec4::new(
                march_start(made.frame),
                if gathered { 1.0 } else { 0.0 },
                worked.band.w,
                moved * texels_per_radian(projection, size.y),
            ),
            previous_clip_from_world: previous,
        };
        made.previous = Some((now, position));
        made.frame = made.frame.wrapping_add(1);

        if DepthUse::of(msaa.samples()) != DepthUse::Tested
            && let Some(mut camera_3d) = camera_3d
        {
            camera_3d.depth_texture_usages.0 |= TextureUsages::TEXTURE_BINDING.bits();
        }
    }

    targets.0.retain(|_, kept| kept.seen);
}

fn made(device: &RenderDevice, size: UVec2) -> Targets {
    Targets {
        size,
        light: target(device, size, LIGHT_FORMAT, "abyss_clouds_light"),
        distance: [
            target(device, size, DISTANCE_FORMAT, "abyss_clouds_distance_a"),
            target(device, size, DISTANCE_FORMAT, "abyss_clouds_distance_b"),
        ],
        gathered: [
            target(device, size, LIGHT_FORMAT, "abyss_clouds_gathered_a"),
            target(device, size, LIGHT_FORMAT, "abyss_clouds_gathered_b"),
        ],
        now: 0,
        frame: 0,
        previous: None,
        seen: true,
    }
}

/// How far along its first step every pixel's march starts in frame `frame`, from 0 to 1, before
/// its own spread (`jitter` in `shaders/clouds.wesl`): the golden ratio's fraction further each
/// frame. Worked out in f64, as f32 keeps little of the fraction of a frame's number times it
/// after a few hours of frames.
pub(super) fn march_start(frame: u32) -> f32 {
    (f64::from(frame) * GOLDEN_FRACTION).fract() as f32
}

/// The projection a camera's clouds are drawn through, which last frame's are looked for by: the
/// camera's own, or for an orthographic camera a perspective one of 90 degrees, `aspect` wide for
/// each unit high, as its sky is drawn (`looking` in `shaders/clouds.wesl`).
pub(super) fn cloud_projection(clip_from_view: Mat4, aspect: f32) -> Mat4 {
    // An orthographic projection keeps w at 1, a perspective one makes it the depth: the test
    // `looking` makes too.
    if clip_from_view.w_axis.w == 1.0 {
        proj::perspective_infinite_reverse(FRAC_PI_2, aspect, 1.0)
    } else {
        clip_from_view
    }
}

/// How many texels of a march `height` texels high one radian spans at the middle of the view,
/// through `projection`: what a camera's move is scaled by to say how far the clouds it sees may
/// seem to shift.
pub(super) fn texels_per_radian(projection: Mat4, height: u32) -> f32 {
    // The projection's y scale is one over the tangent of half the field of view, which spans
    // the height's two halves.
    projection.y_axis.y * height as f32 / 2.0
}

/// Whether `image` is a 3D texture a cloud's noise can be read from.
fn is_volume(image: Option<&GpuImage>) -> bool {
    image.is_some_and(|image| image.texture.dimension() == TextureDimension::D3)
}

/// Whether `image` is a flat texture a weather can be read from.
fn is_flat(image: Option<&GpuImage>) -> bool {
    image.is_some_and(|image| {
        image.texture.dimension() == TextureDimension::D2
            && image.texture.depth_or_array_layers() == 1
    })
}

/// The bind group layouts of the three passes, the march's and the blend's for each way of
/// reading depth.
#[derive(Resource)]
struct CloudsPipeline {
    march: [BindGroupLayoutDescriptor; 3],
    gather: BindGroupLayoutDescriptor,
    blend: [BindGroupLayoutDescriptor; 3],
    repeating: Sampler,
    clamped: Sampler,
    /// What one sample's depth is read through; see [`DepthUse::Single`].
    nearest: Sampler,
}

fn init_pipeline(mut commands: Commands, device: Res<RenderDevice>) {
    let filtered = || TextureSampleType::Float { filterable: true };
    let unfiltered = || TextureSampleType::Float { filterable: false };
    let march = |depth: DepthUse| {
        let entries = BindGroupLayoutEntries::with_indices(
            ShaderStages::FRAGMENT,
            (
                (0, uniform_buffer::<ViewUniform>(true)),
                (1, uniform_buffer::<CloudsUniform>(true)),
                (2, texture_3d(filtered())),
                (3, texture_3d(filtered())),
                (4, texture_2d(filtered())),
                (5, sampler(SamplerBindingType::Filtering)),
                (7, texture_cube(filtered())),
            ),
        );
        let mut entries = entries.to_vec();
        match depth {
            DepthUse::Tested => {}
            DepthUse::Single => {
                entries.push(texture_2d(unfiltered()).build(6, ShaderStages::FRAGMENT));
                entries.push(
                    sampler(SamplerBindingType::NonFiltering).build(8, ShaderStages::FRAGMENT),
                );
            }
            DepthUse::Multisampled => {
                entries.push(texture_depth_2d_multisampled().build(6, ShaderStages::FRAGMENT));
            }
        }
        BindGroupLayoutDescriptor::new("abyss_clouds_march_layout", &entries)
    };
    let blend = |depth: DepthUse| {
        let [lut_texture, lut_sampler] = get_lut_bind_group_layout_entries();
        let entries = BindGroupLayoutEntries::with_indices(
            ShaderStages::FRAGMENT,
            (
                (0, uniform_buffer::<ViewUniform>(true)),
                (1, uniform_buffer::<CloudsUniform>(true)),
                (2, texture_2d(filtered())),
                (3, texture_2d(unfiltered())),
                (4, sampler(SamplerBindingType::Filtering)),
                (5, lut_texture),
                (6, lut_sampler),
            ),
        );
        let mut entries = entries.to_vec();
        match depth {
            DepthUse::Tested => {}
            DepthUse::Single => {
                entries.push(texture_2d(unfiltered()).build(7, ShaderStages::FRAGMENT));
                entries.push(
                    sampler(SamplerBindingType::NonFiltering).build(8, ShaderStages::FRAGMENT),
                );
            }
            DepthUse::Multisampled => {
                entries.push(texture_depth_2d_multisampled().build(7, ShaderStages::FRAGMENT));
            }
        }
        BindGroupLayoutDescriptor::new("abyss_clouds_blend_layout", &entries)
    };
    let gather = BindGroupLayoutDescriptor::new(
        "abyss_clouds_gather_layout",
        &BindGroupLayoutEntries::sequential(
            ShaderStages::FRAGMENT,
            (
                uniform_buffer::<ViewUniform>(true),
                uniform_buffer::<CloudsUniform>(true),
                texture_2d(filtered()),
                texture_2d(unfiltered()),
                texture_2d(filtered()),
                sampler(SamplerBindingType::Filtering),
                texture_2d(unfiltered()),
            ),
        ),
    );
    let every = [DepthUse::Tested, DepthUse::Single, DepthUse::Multisampled];
    let linear = |address: AddressMode, label: &'static str| {
        device.create_sampler(&SamplerDescriptor {
            label: Some(label),
            address_mode_u: address,
            address_mode_v: address,
            address_mode_w: address,
            mag_filter: FilterMode::Linear,
            min_filter: FilterMode::Linear,
            ..Default::default()
        })
    };
    commands.insert_resource(CloudsPipeline {
        march: every.map(march),
        gather,
        blend: every.map(blend),
        repeating: linear(AddressMode::Repeat, "abyss_clouds_repeating"),
        clamped: linear(AddressMode::ClampToEdge, "abyss_clouds_clamped"),
        nearest: device.create_sampler(&SamplerDescriptor {
            label: Some("abyss_clouds_nearest"),
            ..Default::default()
        }),
    });
}

/// Which pipeline is wanted: a pass's, and for the blend, how the camera draws.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
enum CloudsKey {
    March(DepthUse),
    Gather,
    Blend {
        format: TextureFormat,
        samples: u32,
        tonemapping: Option<Tonemapping>,
        dither: bool,
        depth: DepthUse,
    },
}

fn target_of(format: TextureFormat) -> Option<ColorTargetState> {
    Some(ColorTargetState { format, blend: None, write_mask: ColorWrites::ALL })
}

impl SpecializedRenderPipeline for CloudsPipeline {
    type Key = CloudsKey;

    fn specialize(&self, key: Self::Key) -> RenderPipelineDescriptor {
        let vertex = |defs: &[ShaderDefVal]| VertexState {
            shader: COMMON_SHADER,
            shader_defs: defs.to_vec(),
            ..Default::default()
        };
        match key {
            CloudsKey::March(depth) => RenderPipelineDescriptor {
                label: Some("abyss_clouds_march".into()),
                layout: vec![self.march[depth.index()].clone()],
                vertex: vertex(&depth.defs()),
                fragment: Some(FragmentState {
                    shader: MARCH_SHADER,
                    shader_defs: depth.defs(),
                    targets: vec![target_of(LIGHT_FORMAT), target_of(DISTANCE_FORMAT)],
                    ..Default::default()
                }),
                ..Default::default()
            },
            CloudsKey::Gather => RenderPipelineDescriptor {
                label: Some("abyss_clouds_gather".into()),
                layout: vec![self.gather.clone()],
                vertex: vertex(&[]),
                fragment: Some(FragmentState {
                    shader: GATHER_SHADER,
                    targets: vec![target_of(LIGHT_FORMAT)],
                    ..Default::default()
                }),
                ..Default::default()
            },
            CloudsKey::Blend { format, samples, tonemapping, dither, depth } => {
                // Where the lookup tables are, which Bevy's mapping reads by these two switches
                // (bevy_core_pipeline 0.20.1, `src/tonemapping/lut_bindings.wesl`).
                let mut defs = depth.defs();
                defs.push(ShaderDefVal::UInt("TONEMAPPING_LUT_TEXTURE_BINDING_INDEX".into(), 5));
                defs.push(ShaderDefVal::UInt("TONEMAPPING_LUT_SAMPLER_BINDING_INDEX".into(), 6));
                if let Some(tonemapping) = tonemapping {
                    defs.push("TONEMAP_IN_SHADER".into());
                    defs.push(crate::sky::tonemapping_def(tonemapping).into());
                    if dither {
                        defs.push("DEBAND_DITHER".into());
                    }
                }
                // What is behind times what still shows, plus the clouds' light; its alpha kept.
                let blend = BlendState {
                    color: BlendComponent {
                        src_factor: BlendFactor::One,
                        dst_factor: BlendFactor::SrcAlpha,
                        operation: BlendOperation::Add,
                    },
                    alpha: BlendComponent {
                        src_factor: BlendFactor::Zero,
                        dst_factor: BlendFactor::One,
                        operation: BlendOperation::Add,
                    },
                };
                RenderPipelineDescriptor {
                    label: Some("abyss_clouds_blend".into()),
                    layout: vec![self.blend[depth.index()].clone()],
                    vertex: vertex(&defs),
                    fragment: Some(FragmentState {
                        shader: BLEND_SHADER,
                        shader_defs: defs,
                        targets: vec![Some(ColorTargetState {
                            format,
                            blend: Some(blend),
                            write_mask: ColorWrites::ALL,
                        })],
                        ..Default::default()
                    }),
                    // Only over the far plane, where nothing was drawn: reversed, nothing is as
                    // far as zero, as the sky is drawn.
                    depth_stencil: (depth == DepthUse::Tested).then_some(DepthStencilState {
                        format: CORE_3D_DEPTH_FORMAT,
                        depth_write_enabled: Some(false),
                        depth_compare: Some(CompareFunction::GreaterEqual),
                        stencil: StencilState::default(),
                        bias: DepthBiasState::default(),
                    }),
                    multisample: MultisampleState {
                        count: samples,
                        mask: !0,
                        alpha_to_coverage_enabled: false,
                    },
                    ..Default::default()
                }
            }
        }
    }
}

/// The pipelines a camera draws its clouds with, in the render world: public, as what clouds are
/// synced to there is named by Bevy's public `SyncComponent`, as the sky's are.
#[derive(Component)]
pub struct CloudsPipelines {
    march: CachedRenderPipelineId,
    gather: CachedRenderPipelineId,
    blend: CachedRenderPipelineId,
    depth: DepthUse,
}

#[allow(
    clippy::type_complexity,
    reason = "what a camera's pipelines are keyed by, as Bevy writes a query of it"
)]
fn prepare_pipelines(
    mut commands: Commands,
    cache: Res<PipelineCache>,
    mut pipelines: ResMut<SpecializedRenderPipelines<CloudsPipeline>>,
    pipeline: Res<CloudsPipeline>,
    views: Query<
        (
            Entity,
            &ExtractedView,
            &ExtractedCamera,
            &Msaa,
            Option<&Tonemapping>,
            Option<&DebandDither>,
        ),
        With<ExtractedClouds>,
    >,
) {
    for (entity, view, camera, msaa, tonemapping, dither) in &views {
        let depth = DepthUse::of(msaa.samples());
        let mapped = !camera.hdr;
        let blend = CloudsKey::Blend {
            format: view.target_format,
            samples: msaa.samples(),
            tonemapping: tonemapping.copied().filter(|_| mapped),
            dither: mapped && dither == Some(&DebandDither::Enabled),
            depth,
        };
        commands.entity(entity).insert(CloudsPipelines {
            march: pipelines.specialize(&cache, &pipeline, CloudsKey::March(depth)),
            gather: pipelines.specialize(&cache, &pipeline, CloudsKey::Gather),
            blend: pipelines.specialize(&cache, &pipeline, blend),
            depth,
        });
    }
}

/// What a camera draws its clouds with bound, in the render world: each pass's.
#[derive(Component)]
pub struct CloudsBindGroups {
    march: BindGroup,
    gather: BindGroup,
    blend: BindGroup,
}

#[allow(
    clippy::too_many_arguments,
    reason = "what the clouds' bind groups are made of, each a resource of Bevy's"
)]
#[allow(
    clippy::type_complexity,
    reason = "what a camera's clouds are bound with, as Bevy writes a query of it"
)]
fn prepare_bind_groups(
    mut commands: Commands,
    pipeline: Res<CloudsPipeline>,
    cache: Res<PipelineCache>,
    device: Res<RenderDevice>,
    view_uniforms: Res<ViewUniforms>,
    clouds_uniforms: Res<ComponentUniforms<CloudsUniform>>,
    targets: Res<CloudsTargets>,
    noise: Res<CloudNoise>,
    luts: Res<TonemappingLuts>,
    images: Res<RenderAssets<GpuImage>>,
    fallback: Res<FallbackImage>,
    views: Query<(
        Entity,
        &ExtractedClouds,
        &CloudsPipelines,
        &ViewDepthStencilTexture,
        Option<&Tonemapping>,
    )>,
) {
    let (Some(view_binding), Some(clouds_binding)) =
        (view_uniforms.uniforms.binding(), clouds_uniforms.uniforms().binding())
    else {
        return;
    };

    for (entity, clouds, pipelines, depth, tonemapping) in &views {
        let (Some(made), Some(noise)) = (targets.0.get(&entity), noise.made()) else {
            commands.entity(entity).remove::<CloudsBindGroups>();
            continue;
        };
        let shape = volume_or(&images, clouds.shape, &noise.shape);
        let detail = volume_or(&images, clouds.detail, &noise.detail);
        let weather = match clouds.weather.and_then(|id| images.get(id)) {
            Some(image) if is_flat(Some(image)) => &image.texture_view,
            _ => &fallback.d2.texture_view,
        };
        let sky_light = clouds
            .sky_light
            .and_then(|(id, _)| images.get(id))
            .filter(|image| image.texture.depth_or_array_layers() == 6)
            .map_or(&fallback.cube.texture_view, |image| &image.texture_view);
        let depth_view = depth.attachment.depth_stencil_views().depth_only_view();

        let mut march_entries = BindGroupEntries::with_indices((
            (0, view_binding.clone()),
            (1, clouds_binding.clone()),
            (2, shape),
            (3, detail),
            (4, weather),
            (5, &pipeline.repeating),
            (7, sky_light),
        ))
        .to_vec();
        let mut blend_entries = {
            let (lut_texture, lut_sampler) = get_lut_bindings(
                &images,
                &luts,
                tonemapping.unwrap_or(&Tonemapping::None),
                &fallback,
            );
            BindGroupEntries::with_indices((
                (0, view_binding.clone()),
                (1, clouds_binding.clone()),
                (2, &made.gathered[made.now].1),
                (3, &made.distance[made.now].1),
                (4, &pipeline.clamped),
                (5, lut_texture),
                (6, lut_sampler),
            ))
            .to_vec()
        };
        if pipelines.depth != DepthUse::Tested {
            let Some(depth_view) = depth_view else {
                commands.entity(entity).remove::<CloudsBindGroups>();
                continue;
            };
            march_entries.push(bevy_render::render_resource::BindGroupEntry {
                binding: 6,
                resource: BindingResource::TextureView(depth_view),
            });
            blend_entries.push(bevy_render::render_resource::BindGroupEntry {
                binding: 7,
                resource: BindingResource::TextureView(depth_view),
            });
        }
        if pipelines.depth == DepthUse::Single {
            for entries in [&mut march_entries, &mut blend_entries] {
                entries.push(bevy_render::render_resource::BindGroupEntry {
                    binding: 8,
                    resource: BindingResource::Sampler(&pipeline.nearest),
                });
            }
        }

        let march = device.create_bind_group(
            "abyss_clouds_march_bind_group",
            &cache.get_bind_group_layout(&pipeline.march[pipelines.depth.index()]),
            &march_entries,
        );
        let gather = device.create_bind_group(
            "abyss_clouds_gather_bind_group",
            &cache.get_bind_group_layout(&pipeline.gather),
            &BindGroupEntries::sequential((
                view_binding.clone(),
                clouds_binding.clone(),
                &made.light.1,
                &made.distance[made.now].1,
                &made.gathered[1 - made.now].1,
                &pipeline.clamped,
                &made.distance[1 - made.now].1,
            )),
        );
        let blend = device.create_bind_group(
            "abyss_clouds_blend_bind_group",
            &cache.get_bind_group_layout(&pipeline.blend[pipelines.depth.index()]),
            &blend_entries,
        );
        commands.entity(entity).insert(CloudsBindGroups { march, gather, blend });
    }
}

/// A 3D texture the developer gave, or the engine's own where it gave none or it is no volume.
fn volume_or<'a>(
    images: &'a RenderAssets<GpuImage>,
    given: Option<AssetId<Image>>,
    built_in: &'a TextureView,
) -> &'a TextureView {
    match given.and_then(|id| images.get(id)) {
        Some(image) if is_volume(Some(image)) => &image.texture_view,
        _ => built_in,
    }
}

/// A target drawn into whole, cleared first.
fn cleared(view: &TextureView) -> Option<RenderPassColorAttachment<'_>> {
    Some(RenderPassColorAttachment {
        view,
        depth_slice: None,
        resolve_target: None,
        ops: Operations { load: LoadOp::Clear(Default::default()), store: StoreOp::Store },
    })
}

/// Draws a camera's clouds over what its opaque pass and its sky drew; see the module's notes.
#[allow(
    clippy::type_complexity,
    reason = "what a camera's clouds are drawn with, as Bevy writes a query of it"
)]
fn draw(
    view: ViewQuery<(
        Entity,
        &ExtractedCamera,
        &ViewTarget,
        &ViewDepthStencilTexture,
        &ViewUniformOffset,
        &DynamicUniformIndex<CloudsUniform>,
        &CloudsPipelines,
        &CloudsBindGroups,
        Option<&MainPassResolutionOverride>,
    )>,
    targets: Res<CloudsTargets>,
    cache: Res<PipelineCache>,
    mut ctx: RenderContext,
) {
    let (
        entity,
        camera,
        target,
        depth,
        view_offset,
        clouds_offset,
        pipelines,
        bind_groups,
        resolution,
    ) = view.into_inner();
    let (Some(made), Some(march), Some(gather), Some(blend)) = (
        targets.0.get(&entity),
        cache.get_render_pipeline(pipelines.march),
        cache.get_render_pipeline(pipelines.gather),
        cache.get_render_pipeline(pipelines.blend),
    ) else {
        return;
    };
    let offsets = [view_offset.offset, clouds_offset.index()];

    {
        let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
            label: Some("abyss_clouds_march"),
            color_attachments: &[cleared(&made.light.1), cleared(&made.distance[made.now].1)],
            depth_stencil_attachment: None,
            timestamp_writes: None,
            occlusion_query_set: None,
            multiview_mask: None,
        });
        pass.set_render_pipeline(march);
        pass.set_bind_group(0, &bind_groups.march, &offsets);
        pass.draw(0..3, 0..1);
    }
    {
        let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
            label: Some("abyss_clouds_gather"),
            color_attachments: &[cleared(&made.gathered[made.now].1)],
            depth_stencil_attachment: None,
            timestamp_writes: None,
            occlusion_query_set: None,
            multiview_mask: None,
        });
        pass.set_render_pipeline(gather);
        pass.set_bind_group(0, &bind_groups.gather, &offsets);
        pass.draw(0..3, 0..1);
    }

    let tested = pipelines.depth == DepthUse::Tested;
    let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
        label: Some("abyss_clouds_blend"),
        color_attachments: &[Some(target.get_color_attachment())],
        depth_stencil_attachment: tested.then(|| depth.get_attachment(StoreOp::Store)),
        timestamp_writes: None,
        occlusion_query_set: None,
        multiview_mask: None,
    });
    if let Some(viewport) =
        Viewport::from_viewport_and_override(camera.viewport.as_ref(), resolution)
    {
        pass.set_camera_viewport(&viewport);
    }
    pass.set_render_pipeline(blend);
    pass.set_bind_group(0, &bind_groups.blend, &offsets);
    pass.draw(0..3, 0..1);
}
