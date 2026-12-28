//! What draws a camera's clouds, in the render world: up to five passes each frame, after its sky
//! and before its transmissive and transparent passes, the first two only where a shadow is drawn.
//!
//! 1. **Shadow**: a square of the ground around the camera, [`SHADOW_REACH`] each way, as the sun
//!    sees it through the band: each texel stepped from the band's bottom up toward the sun.
//! 2. **Shade**: each pixel the camera drew darkened by the shadow where its ray toward the sun
//!    leaves the band's bottom, by Shadow Strength as the sun stands ([`shadow_strength`]). A
//!    pass of its own only for a multisampled camera, which darkens only the samples that show a
//!    surface; a camera of one sample is shaded by the blend, so the picture is read and written
//!    once, as each pass over all of a phone's pixels costs it milliseconds.
//! 3. **March**: a target a quarter or a sixteenth the camera's size (its Quality), a ray for each
//!    texel stepped through the band as far as the scene's depth, each frame's steps starting a
//!    little further along ([`march_start`]; [`super::noise`] holds the noise it reads). On Low a
//!    quarter of that, each texel marching one of a block of two by two in turn ([`turn_of`]), as
//!    a phone reads the noise too slowly to march them all each frame.
//! 4. **Gather**: each texel blended with the frames before, found where they were by last frame's
//!    clip space, and how far away its clouds are, alike; where the camera moved far or what
//!    stands in front of the clouds changed, the texels marched around it this frame, averaged,
//!    stand in for them. A texel not marched this frame keeps what the frames before found.
//! 5. **Blend**: what was gathered, widened to the camera's size and blended over what it drew,
//!    shaded first by the shadow for a camera of one sample.
//!
//! # The scene's depth
//!
//! The shade, the march, the gather and the blend read the camera's depth, which Bevy's main pass
//! is made to leave readable, as Bevy's own volumetric fog makes it (bevy_pbr 0.20.1,
//! `src/volumetric_fog/render.rs:698-711`). WebGL2 cannot read a multisampled texture, so a WebGL2
//! camera with MSAA marches the whole band and blends only where nothing was drawn, the far plane,
//! as its sky is drawn (`crate::sky`), and its clouds cast no shadow.

use std::collections::HashMap;
use std::f32::consts::FRAC_PI_2;

use bevy_app::{App, Plugin};
use bevy_asset::{AssetId, Assets, Handle};
use bevy_camera::visibility::RenderLayers;
use bevy_camera::{Camera3d, Exposure, MainPassResolutionOverride, Viewport};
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
use bevy_light::EnvironmentMapLight;
use bevy_math::{Mat4, UVec2, Vec2, Vec3, Vec4, proj};
use bevy_render::camera::ExtractedCamera;
use bevy_render::diagnostic::RecordDiagnostics;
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
use bevy_render::renderer::{RenderContext, RenderDevice, RenderQueue, ViewQuery};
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

use super::noise::{self, CloudNoise};
use super::{Around, Clouds, Worked, sun_of, worked};
use crate::air::AirTableTexture;
use crate::sky::lights::SkyLights;
use crate::sky::{Sky, SkyAir};

/// The passes' shared module: the uniform, which way a pixel looks, where a ray crosses the band.
const COMMON_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("2b8f6a14-73c9-4e05-a1d6-5c9e0f3b7d82");
const MARCH_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("8d41c7e2-0f5a-4b93-9e6d-3a7b2c18f450");
const GATHER_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("c6e2093b-5d1f-4a87-b3c4-91f0e7a5d26b");
const BLEND_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("47a9d1f3-e86b-4c25-8f0a-b2d3c6e91745");
/// How dense the clouds are at a point, which the march and the shadow share.
const DENSITY_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("5f1c8e39-a2d7-4b60-93e4-7c0b6d2f18a5");
const SHADOW_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("b8d4f61a-3c95-4e27-a0f8-61e2c7d9b304");
/// How the clouds' shadow darkens what the camera drew, which the shade and the blend share.
const SHADING_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("a36f2d84-7b1e-4c59-8e02-d5c9f1b7a634");
const SHADE_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("0e7a95c2-d14b-4f86-b5a3-9c28f4e1d6b7");
/// Where a ray stops at the scene's depth, which the march and the gather share.
const SCENE_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("71c3e0b8-5a26-4d9f-8b14-e6f2a093c5d7");
/// The engine's noise for clouds ([`super::noise`]).
pub(crate) const NOISE_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("e3b5a720-9c4d-4f18-86e1-0d7f2a3c5b94");

pub(crate) const COMMON_SOURCE: &str = include_str!("shaders/clouds.wesl");
pub(crate) const MARCH_SOURCE: &str = include_str!("shaders/clouds_march.wesl");
pub(crate) const GATHER_SOURCE: &str = include_str!("shaders/clouds_gather.wesl");
pub(crate) const BLEND_SOURCE: &str = include_str!("shaders/clouds_blend.wesl");
pub(crate) const NOISE_SOURCE: &str = include_str!("shaders/clouds_noise.wesl");
pub(crate) const DENSITY_SOURCE: &str = include_str!("shaders/clouds_density.wesl");
pub(crate) const SHADOW_SOURCE: &str = include_str!("shaders/clouds_shadow.wesl");
pub(crate) const SHADING_SOURCE: &str = include_str!("shaders/clouds_shading.wesl");
pub(crate) const SHADE_SOURCE: &str = include_str!("shaders/clouds_shade.wesl");
pub(crate) const SCENE_SOURCE: &str = include_str!("shaders/clouds_scene.wesl");

/// Each shader, its source and the path its module is named by: the air's too, which the march
/// lights by.
const SHADERS: [(Handle<Shader>, &str, &str); 11] = [
    (COMMON_SHADER, COMMON_SOURCE, "embedded://abyss_core/clouds.wesl"),
    (MARCH_SHADER, MARCH_SOURCE, "embedded://abyss_core/clouds_march.wesl"),
    (GATHER_SHADER, GATHER_SOURCE, "embedded://abyss_core/clouds_gather.wesl"),
    (BLEND_SHADER, BLEND_SOURCE, "embedded://abyss_core/clouds_blend.wesl"),
    (NOISE_SHADER, NOISE_SOURCE, "embedded://abyss_core/clouds_noise.wesl"),
    (DENSITY_SHADER, DENSITY_SOURCE, "embedded://abyss_core/clouds_density.wesl"),
    (SHADOW_SHADER, SHADOW_SOURCE, "embedded://abyss_core/clouds_shadow.wesl"),
    (SHADING_SHADER, SHADING_SOURCE, "embedded://abyss_core/clouds_shading.wesl"),
    (SHADE_SHADER, SHADE_SOURCE, "embedded://abyss_core/clouds_shade.wesl"),
    (SCENE_SHADER, SCENE_SOURCE, "embedded://abyss_core/clouds_scene.wesl"),
    (crate::air::SHADER, crate::air::SHADER_SOURCE, crate::air::SHADER_PATH),
];

/// What the march writes the clouds' light and what still shows behind them into.
pub(super) const LIGHT_FORMAT: TextureFormat = TextureFormat::Rgba16Float;

/// What the march writes how far away the clouds are into, and how far each ray went, in meters:
/// past what a half float keeps of a band tens of kilometers away.
pub(super) const DISTANCE_FORMAT: TextureFormat = TextureFormat::Rg32Float;

/// What the gather keeps how far away the clouds are in, times the share of what is behind that
/// they hide, how far each ray went, and that share, in meters as [`DISTANCE_FORMAT`] is.
pub(super) const GATHERED_DISTANCE_FORMAT: TextureFormat = TextureFormat::Rgba32Float;

/// The golden ratio's fraction, which each frame's march starts that much further along its step
/// by ([`march_start`]): any run of frames it steps through spreads evenly over the step.
const GOLDEN_FRACTION: f64 = 0.618_033_988_749_895;

/// What the shadow keeps the share of the sun's light that comes through the clouds in, 0 to 1:
/// every backend draws into it and filters it, and a byte is finer than the shade it darkens by.
const SHADOW_FORMAT: TextureFormat = TextureFormat::R8Unorm;

/// How far the clouds' shadow reaches from its middle along X and Z, in meters: as far as most
/// games' ground is seen; it fades out toward there.
pub(super) const SHADOW_REACH: f32 = 10_000.0;

/// The lowest the sun may stand for the clouds to cast a shadow, as the sine of its height over
/// the horizon, about 3 degrees: lower, each cloud's shadow is stretched over tens of kilometers.
/// `LOWEST_SUN` in `shaders/clouds.wesl` is the same.
pub(super) const LOWEST_SHADOW_SUN: f32 = 0.05;

/// How much higher the sun stands, as the sine of its height, when its shadow is at full strength
/// than when it has none: it fades in over about 6 degrees.
const SHADOW_SUN_FADE: f32 = 0.1;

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
            .init_resource::<AirTableTexture>()
            .add_systems(ExtractSchedule, extract.after(crate::sky::lights::ExtractLights))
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
    /// How many texels across and down the march works out one of each frame, in turn.
    interleave: u32,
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
    shadow: Vec4,
    shadow_march: Vec4,
    turn: Vec4,
    previous_clip_from_world: Mat4,
}

/// A handle's asset, where it names one.
fn named(handle: &Handle<Image>) -> Option<AssetId<Image>> {
    (*handle != Handle::default()).then(|| handle.id())
}

#[allow(
    clippy::type_complexity,
    reason = "a camera's clouds and what lights them, as Bevy writes a query of them"
)]
fn extract(
    mut commands: Commands,
    time: Extract<Res<Time>>,
    lights: Res<SkyLights>,
    cameras: Extract<
        Query<(
            RenderEntity,
            &Clouds,
            Option<&Sky>,
            Option<&EnvironmentMapLight>,
            Option<&RenderLayers>,
            Option<&Exposure>,
        )>,
    >,
) {
    let first = RenderLayers::default();
    for (entity, clouds, sky, light, layers, exposure) in &cameras {
        let exposure = crate::sky::lights::exposure_of(exposure);
        // Seen from halfway up the band, where the air leaves the clouds most of their light.
        let middle = (clouds.bottom + clouds.top) * 0.5;
        let seen = lights.seen_by(layers.unwrap_or(&first), middle, exposure);
        let sun = sun_of(seen.key());
        let around = sky.map_or_else(Around::default, |sky| Around {
            top: LinearRgba::from(sky.top),
            bottom: LinearRgba::from(sky.horizon),
        });
        // A Skybox's light, as bright as it lights the scene: exposed, as the sun is.
        let sky_light = match (sky, light) {
            (None, Some(light)) => Some((light.diffuse_map.id(), light.intensity * exposure)),
            _ => None,
        };
        commands.entity(entity).try_insert((
            ExtractedClouds {
                worked: worked(clouds, time.elapsed_secs_f64(), sun, around),
                reduction: clouds.quality.reduction(),
                interleave: clouds.quality.interleave(),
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

/// A camera's targets, kept from frame to frame: the march's light and distances, what was
/// gathered and how far away it is, last frame's and this one's in turn, and the shadow where one
/// is drawn.
struct Targets {
    /// The gathered clouds' texels across and down.
    size: UVec2,
    /// The march's: fewer where it works out each block of texels in turn.
    marched: UVec2,
    /// The shadow and its texels across and down; none where the camera's clouds cast none.
    shadow: Option<(u32, (Texture, TextureView))>,
    light: (Texture, TextureView),
    distance: (Texture, TextureView),
    gathered: [(Texture, TextureView); 2],
    /// How far away what was gathered is, gathered over the frames as its light is
    /// ([`GATHERED_DISTANCE_FORMAT`]).
    gathered_distance: [(Texture, TextureView); 2],
    /// Which of `gathered` and `gathered_distance` this frame writes.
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
/// the march's size, the frame's number and turn, last frame's clip space. Its depth is left
/// readable where its clouds read it.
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
        Option<&SkyAir>,
    )>,
) {
    for kept in targets.0.values_mut() {
        kept.seen = false;
    }

    for (entity, clouds, view, camera, msaa, mut uniform, camera_3d, air) in &mut views {
        let Some(full) = camera.physical_viewport_size.filter(|size| size.x > 0 && size.y > 0)
        else {
            continue;
        };
        let size = (full + UVec2::splat(clouds.reduction - 1)) / clouds.reduction;
        let side = clouds.interleave;
        let marched = (size + UVec2::splat(side - 1)) / side;
        let made = targets.0.entry(entity).or_insert_with(|| made(&device, size, marched));
        if made.size != size || made.marched != marched {
            *made = self::made(&device, size, marched);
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
        let (strength, shadow_side, shadow_steps) = worked.shadow;
        let turn = turn_of(made.frame, side);
        let depth = DepthUse::of(msaa.samples());
        let strength =
            if depth == DepthUse::Tested { 0.0 } else { shadow_strength(strength, worked.toward) };
        if strength <= 0.0 {
            made.shadow = None;
        } else if made.shadow.as_ref().is_none_or(|(made_side, _)| *made_side != shadow_side) {
            let square = UVec2::splat(shadow_side);
            made.shadow =
                Some((shadow_side, target(&device, square, SHADOW_FORMAT, "abyss_clouds_shadow")));
        }
        let middle = shadow_middle(
            position,
            worked.toward.truncate(),
            worked.band.x,
            2.0 * SHADOW_REACH / shadow_side as f32,
        );

        let own_weather = clouds.weather.is_some_and(|id| is_flat(images.get(id)));
        // The sky's colors around them, as the air tints them with its sun low or gone.
        let air = air.unwrap_or(&SkyAir::NONE);
        *uniform = CloudsUniform {
            band: worked.band,
            shape: worked.shape,
            scale: worked.scale.truncate().extend(if own_weather { 1.0 } else { 0.0 }),
            shape_offset: worked.shape_offset,
            detail_offset: worked.detail_offset,
            weather_offset: worked.weather_offset,
            toward: worked.toward,
            sun: worked.sun,
            ambient_top: (worked.ambient_top.truncate() * air.zenith)
                .extend(if clouds.sky_light.is_some() { 1.0 } else { 0.0 }),
            ambient_bottom: (worked.ambient_bottom.truncate() * air.horizon)
                .extend(clouds.sky_light.map_or(0.0, |(_, strength)| strength)),
            color: worked.color,
            march: Vec4::new(
                worked.steps.0 as f32,
                worked.steps.1 as f32,
                size.x as f32,
                size.y as f32,
            ),
            // Each texel's marches start along the golden ratio's fractions in turn, one each time
            // it is marched.
            frame: Vec4::new(
                march_start(made.frame / (side * side)),
                if gathered { 1.0 } else { 0.0 },
                worked.band.w,
                moved * texels_per_radian(projection, size.y),
            ),
            shadow: Vec4::new(middle.x, middle.y, SHADOW_REACH, strength),
            shadow_march: Vec4::new(shadow_steps as f32, shadow_side as f32, 0.0, 0.0),
            turn: turn.as_vec2().extend(side as f32).extend(0.0),
            previous_clip_from_world: previous,
        };
        made.previous = Some((now, position));
        made.frame = made.frame.wrapping_add(1);

        if depth != DepthUse::Tested
            && let Some(mut camera_3d) = camera_3d
        {
            camera_3d.depth_texture_usages.0 |= TextureUsages::TEXTURE_BINDING.bits();
        }
    }

    targets.0.retain(|_, kept| kept.seen);
}

fn made(device: &RenderDevice, size: UVec2, marched: UVec2) -> Targets {
    Targets {
        size,
        marched,
        shadow: None,
        light: target(device, marched, LIGHT_FORMAT, "abyss_clouds_light"),
        distance: target(device, marched, DISTANCE_FORMAT, "abyss_clouds_distance"),
        gathered: [
            target(device, size, LIGHT_FORMAT, "abyss_clouds_gathered_a"),
            target(device, size, LIGHT_FORMAT, "abyss_clouds_gathered_b"),
        ],
        gathered_distance: [
            target(device, size, GATHERED_DISTANCE_FORMAT, "abyss_clouds_gathered_distance_a"),
            target(device, size, GATHERED_DISTANCE_FORMAT, "abyss_clouds_gathered_distance_b"),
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

/// Which texel of each block `side` texels across and down the march works out in frame `frame`,
/// from the block's corner: each in turn over `side` squared frames - for two by two, one corner
/// and the one across from it, then the other two, as a Bayer matrix orders them, so what a few
/// frames found is spread over the block.
pub(super) fn turn_of(frame: u32, side: u32) -> UVec2 {
    let turn = frame % (side * side);
    let across = turn % side;
    UVec2::new(across, (turn / side + across) % side)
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

/// How dark the clouds' shadow is drawn, from Shadow Strength `strength` and toward the sun
/// `toward`, its w 1 where there is one: none with no sun, fading out as the sun sinks to
/// [`LOWEST_SHADOW_SUN`], where the sky's light outshines what little of the sun comes through.
pub(super) fn shadow_strength(strength: f32, toward: Vec4) -> f32 {
    if toward.w < 0.5 {
        return 0.0;
    }
    strength * ((toward.y - LOWEST_SHADOW_SUN) / SHADOW_SUN_FADE).clamp(0.0, 1.0)
}

/// The middle of the ground the shadow covers, along X and Z, for a camera at `camera`, toward
/// the sun `toward`, under a band whose bottom is `bottom`: where the ray toward the sun from the
/// ground under the camera, at the camera's height, leaves the band's bottom, so the ground the
/// camera sees around it is in the shadow's middle however the sun stands. Kept on whole texels
/// `texel` meters wide, so the texels stay on the same ground as the camera moves and the
/// shadow's edges do not crawl.
pub(super) fn shadow_middle(camera: Vec3, toward: Vec3, bottom: f32, texel: f32) -> Vec2 {
    let below = (bottom - camera.y.min(bottom)).max(0.0);
    let along = below / toward.y.max(LOWEST_SHADOW_SUN);
    let middle = Vec2::new(camera.x + toward.x * along, camera.z + toward.z * along);
    (middle / texel).round() * texel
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

/// The bind group layouts of the five passes, the march's, the gather's and the blend's for each
/// way of reading depth.
#[derive(Resource)]
struct CloudsPipeline {
    shadow: BindGroupLayoutDescriptor,
    /// A multisampled camera's, the only one with a shade pass.
    shade: BindGroupLayoutDescriptor,
    march: [BindGroupLayoutDescriptor; 3],
    gather: [BindGroupLayoutDescriptor; 3],
    blend: [BindGroupLayoutDescriptor; 3],
    /// The blend's for a camera of one sample whose clouds cast a shadow, which it shades by.
    shaded_blend: BindGroupLayoutDescriptor,
    repeating: Sampler,
    clamped: Sampler,
    /// What one sample's depth is read through; see [`DepthUse::Single`].
    nearest: Sampler,
}

fn init_pipeline(mut commands: Commands, device: Res<RenderDevice>) {
    let filtered = || TextureSampleType::Float { filterable: true };
    let unfiltered = || TextureSampleType::Float { filterable: false };
    // The camera's depth at `binding`, and one sample's nearest sampler at 8.
    let depth_entries = |depth: DepthUse, binding: u32| match depth {
        DepthUse::Tested => Vec::new(),
        DepthUse::Single => vec![
            texture_2d(unfiltered()).build(binding, ShaderStages::FRAGMENT),
            sampler(SamplerBindingType::NonFiltering).build(8, ShaderStages::FRAGMENT),
        ],
        DepthUse::Multisampled => {
            vec![texture_depth_2d_multisampled().build(binding, ShaderStages::FRAGMENT)]
        }
    };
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
                // The air's table and its sampler, at the bindings `air.wesl` names.
                (9, texture_2d(filtered())),
                (10, sampler(SamplerBindingType::Filtering)),
            ),
        );
        let mut entries = entries.to_vec();
        entries.extend(depth_entries(depth, 6));
        BindGroupLayoutDescriptor::new("abyss_clouds_march_layout", &entries)
    };
    let gather = |depth: DepthUse| {
        let entries = BindGroupLayoutEntries::with_indices(
            ShaderStages::FRAGMENT,
            (
                (0, uniform_buffer::<ViewUniform>(true)),
                (1, uniform_buffer::<CloudsUniform>(true)),
                (2, texture_2d(filtered())),
                (3, texture_2d(unfiltered())),
                (4, texture_2d(filtered())),
                (5, sampler(SamplerBindingType::Filtering)),
                (7, texture_2d(unfiltered())),
            ),
        );
        let mut entries = entries.to_vec();
        entries.extend(depth_entries(depth, 6));
        BindGroupLayoutDescriptor::new("abyss_clouds_gather_layout", &entries)
    };
    // The shadow and its filter, at the bindings `shaders/clouds_shading.wesl` names.
    let shading = || {
        [
            texture_2d(filtered()).build(9, ShaderStages::FRAGMENT),
            sampler(SamplerBindingType::Filtering).build(10, ShaderStages::FRAGMENT),
        ]
    };
    let blend_entries = |depth: DepthUse| {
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
        entries.extend(depth_entries(depth, 7));
        entries
    };
    let blend = |depth: DepthUse| {
        BindGroupLayoutDescriptor::new("abyss_clouds_blend_layout", &blend_entries(depth))
    };
    let mut shaded_blend = blend_entries(DepthUse::Single);
    shaded_blend.extend(shading());
    let shadow = BindGroupLayoutDescriptor::new(
        "abyss_clouds_shadow_layout",
        &BindGroupLayoutEntries::sequential(
            ShaderStages::FRAGMENT,
            (
                uniform_buffer::<ViewUniform>(true),
                uniform_buffer::<CloudsUniform>(true),
                texture_3d(filtered()),
                texture_3d(filtered()),
                texture_2d(filtered()),
                sampler(SamplerBindingType::Filtering),
            ),
        ),
    );
    let mut shade = BindGroupLayoutEntries::with_indices(
        ShaderStages::FRAGMENT,
        (
            (0, uniform_buffer::<ViewUniform>(true)),
            (1, uniform_buffer::<CloudsUniform>(true)),
            (4, texture_depth_2d_multisampled()),
        ),
    )
    .to_vec();
    shade.extend(shading());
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
        shadow,
        shade: BindGroupLayoutDescriptor::new("abyss_clouds_shade_layout", &shade),
        march: every.map(march),
        gather: every.map(gather),
        blend: every.map(blend),
        shaded_blend: BindGroupLayoutDescriptor::new(
            "abyss_clouds_shaded_blend_layout",
            &shaded_blend,
        ),
        repeating: linear(AddressMode::Repeat, "abyss_clouds_repeating"),
        clamped: linear(AddressMode::ClampToEdge, "abyss_clouds_clamped"),
        nearest: device.create_sampler(&SamplerDescriptor {
            label: Some("abyss_clouds_nearest"),
            ..Default::default()
        }),
    });
}

/// Which pipeline is wanted: a pass's, and for the shade and the blend, how the camera draws.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
enum CloudsKey {
    Shadow,
    /// A multisampled camera's shade.
    Shade {
        format: TextureFormat,
        samples: u32,
    },
    March(DepthUse),
    Gather(DepthUse),
    Blend {
        format: TextureFormat,
        samples: u32,
        tonemapping: Option<Tonemapping>,
        dither: bool,
        depth: DepthUse,
        /// Whether it shades what is behind the clouds by their shadow: only with
        /// [`DepthUse::Single`].
        shaded: bool,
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
            CloudsKey::Shadow => RenderPipelineDescriptor {
                label: Some("abyss_clouds_shadow".into()),
                layout: vec![self.shadow.clone()],
                vertex: vertex(&[]),
                fragment: Some(FragmentState {
                    shader: SHADOW_SHADER,
                    targets: vec![target_of(SHADOW_FORMAT)],
                    ..Default::default()
                }),
                ..Default::default()
            },
            CloudsKey::Shade { format, samples } => {
                let depth = DepthUse::Multisampled;
                // What the camera drew times the share of it kept; its alpha kept.
                let blend = BlendState {
                    color: BlendComponent {
                        src_factor: BlendFactor::Zero,
                        dst_factor: BlendFactor::Src,
                        operation: BlendOperation::Add,
                    },
                    alpha: BlendComponent {
                        src_factor: BlendFactor::Zero,
                        dst_factor: BlendFactor::One,
                        operation: BlendOperation::Add,
                    },
                };
                RenderPipelineDescriptor {
                    label: Some("abyss_clouds_shade".into()),
                    layout: vec![self.shade.clone()],
                    vertex: vertex(&depth.defs()),
                    fragment: Some(FragmentState {
                        shader: SHADE_SHADER,
                        shader_defs: depth.defs(),
                        targets: vec![Some(ColorTargetState {
                            format,
                            blend: Some(blend),
                            write_mask: ColorWrites::ALL,
                        })],
                        ..Default::default()
                    }),
                    multisample: MultisampleState {
                        count: samples,
                        mask: !0,
                        alpha_to_coverage_enabled: false,
                    },
                    ..Default::default()
                }
            }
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
            CloudsKey::Gather(depth) => RenderPipelineDescriptor {
                label: Some("abyss_clouds_gather".into()),
                layout: vec![self.gather[depth.index()].clone()],
                vertex: vertex(&depth.defs()),
                fragment: Some(FragmentState {
                    shader: GATHER_SHADER,
                    shader_defs: depth.defs(),
                    targets: vec![target_of(LIGHT_FORMAT), target_of(GATHERED_DISTANCE_FORMAT)],
                    ..Default::default()
                }),
                ..Default::default()
            },
            CloudsKey::Blend { format, samples, tonemapping, dither, depth, shaded } => {
                // Where the lookup tables are, which Bevy's mapping reads by these two switches
                // (bevy_core_pipeline 0.20.1, `src/tonemapping/lut_bindings.wesl`).
                let mut defs = depth.defs();
                if shaded {
                    defs.push("SHADED".into());
                }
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
                    layout: vec![if shaded {
                        self.shaded_blend.clone()
                    } else {
                        self.blend[depth.index()].clone()
                    }],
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
    /// The shadow's and what shades by it: none where the camera's clouds have no Shadow Strength
    /// or its depth cannot be read, so a game with none compiles neither.
    shadow: Option<(CachedRenderPipelineId, Shading)>,
    march: CachedRenderPipelineId,
    gather: CachedRenderPipelineId,
    /// The blend that shades nothing, as where the sun stands too low for a shadow.
    blend: CachedRenderPipelineId,
    depth: DepthUse,
}

/// What darkens what a camera drew by its clouds' shadow.
#[derive(Debug, Clone, Copy)]
enum Shading {
    /// A shade pass of its own before the march, for a multisampled camera.
    Pass(CachedRenderPipelineId),
    /// The blend, shading as it blends, for a camera of one sample.
    Blend(CachedRenderPipelineId),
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
    views: Query<(
        Entity,
        &ExtractedClouds,
        &ExtractedView,
        &ExtractedCamera,
        &Msaa,
        Option<&Tonemapping>,
        Option<&DebandDither>,
    )>,
) {
    for (entity, clouds, view, camera, msaa, tonemapping, dither) in &views {
        let depth = DepthUse::of(msaa.samples());
        let mapped = !camera.hdr;
        let blend = |shaded: bool| CloudsKey::Blend {
            format: view.target_format,
            samples: msaa.samples(),
            tonemapping: tonemapping.copied().filter(|_| mapped),
            dither: mapped && dither == Some(&DebandDither::Enabled),
            depth,
            shaded,
        };
        // Whatever the sun, so a sunrise does not wait for them.
        let shadow = (clouds.worked.shadow.0 > 0.0 && depth != DepthUse::Tested).then(|| {
            let shading = if depth == DepthUse::Multisampled {
                let shade =
                    CloudsKey::Shade { format: view.target_format, samples: msaa.samples() };
                Shading::Pass(pipelines.specialize(&cache, &pipeline, shade))
            } else {
                Shading::Blend(pipelines.specialize(&cache, &pipeline, blend(true)))
            };
            (pipelines.specialize(&cache, &pipeline, CloudsKey::Shadow), shading)
        });
        commands.entity(entity).insert(CloudsPipelines {
            shadow,
            march: pipelines.specialize(&cache, &pipeline, CloudsKey::March(depth)),
            gather: pipelines.specialize(&cache, &pipeline, CloudsKey::Gather(depth)),
            blend: pipelines.specialize(&cache, &pipeline, blend(false)),
            depth,
        });
    }
}

/// What a camera draws its clouds with bound, in the render world: each pass's.
#[derive(Component)]
pub struct CloudsBindGroups {
    /// The shadow's and what shades by it, the shade pass or the blend ([`Shading`]), where a
    /// shadow is drawn.
    shadow: Option<(BindGroup, BindGroup)>,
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
    queue: Res<RenderQueue>,
    mut air: ResMut<AirTableTexture>,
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
    if views.is_empty() {
        return;
    }
    let air = air.view(&device, &queue);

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
            (9, air),
            (10, &pipeline.clamped),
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
                (3, &made.gathered_distance[made.now].1),
                (4, &pipeline.clamped),
                (5, lut_texture),
                (6, lut_sampler),
            ))
            .to_vec()
        };
        let mut gather_entries = BindGroupEntries::with_indices((
            (0, view_binding.clone()),
            (1, clouds_binding.clone()),
            (2, &made.light.1),
            (3, &made.distance.1),
            (4, &made.gathered[1 - made.now].1),
            (5, &pipeline.clamped),
            (7, &made.gathered_distance[1 - made.now].1),
        ))
        .to_vec();
        if pipelines.depth != DepthUse::Tested {
            let Some(depth_view) = depth_view else {
                commands.entity(entity).remove::<CloudsBindGroups>();
                continue;
            };
            for entries in [&mut march_entries, &mut gather_entries] {
                entries.push(bevy_render::render_resource::BindGroupEntry {
                    binding: 6,
                    resource: BindingResource::TextureView(depth_view),
                });
            }
            blend_entries.push(bevy_render::render_resource::BindGroupEntry {
                binding: 7,
                resource: BindingResource::TextureView(depth_view),
            });
        }
        if pipelines.depth == DepthUse::Single {
            for entries in [&mut march_entries, &mut gather_entries, &mut blend_entries] {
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
            &cache.get_bind_group_layout(&pipeline.gather[pipelines.depth.index()]),
            &gather_entries,
        );
        let blend = device.create_bind_group(
            "abyss_clouds_blend_bind_group",
            &cache.get_bind_group_layout(&pipeline.blend[pipelines.depth.index()]),
            &blend_entries,
        );
        let shadow = match (&made.shadow, pipelines.shadow, depth_view) {
            (Some((_, (_, shadow_view))), Some((_, shading)), Some(depth_view)) => {
                let shadow = device.create_bind_group(
                    "abyss_clouds_shadow_bind_group",
                    &cache.get_bind_group_layout(&pipeline.shadow),
                    &BindGroupEntries::sequential((
                        view_binding.clone(),
                        clouds_binding.clone(),
                        shape,
                        detail,
                        weather,
                        &pipeline.repeating,
                    )),
                );
                let shading_entries = [
                    bevy_render::render_resource::BindGroupEntry {
                        binding: 9,
                        resource: BindingResource::TextureView(shadow_view),
                    },
                    bevy_render::render_resource::BindGroupEntry {
                        binding: 10,
                        resource: BindingResource::Sampler(&pipeline.clamped),
                    },
                ];
                let shading = match shading {
                    Shading::Pass(_) => {
                        let mut entries = BindGroupEntries::with_indices((
                            (0, view_binding.clone()),
                            (1, clouds_binding.clone()),
                            (4, depth_view),
                        ))
                        .to_vec();
                        entries.extend(shading_entries);
                        device.create_bind_group(
                            "abyss_clouds_shade_bind_group",
                            &cache.get_bind_group_layout(&pipeline.shade),
                            &entries,
                        )
                    }
                    Shading::Blend(_) => {
                        let mut entries = blend_entries.clone();
                        entries.extend(shading_entries);
                        device.create_bind_group(
                            "abyss_clouds_shaded_blend_bind_group",
                            &cache.get_bind_group_layout(&pipeline.shaded_blend),
                            &entries,
                        )
                    }
                };
                Some((shadow, shading))
            }
            _ => None,
        };
        commands.entity(entity).insert(CloudsBindGroups { shadow, march, gather, blend });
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
    let viewport = Viewport::from_viewport_and_override(camera.viewport.as_ref(), resolution);
    // One span for every pass, as a frame has room for a few hundred timestamps in all.
    let diagnostics = ctx.diagnostic_recorder();
    let diagnostics = diagnostics.as_deref();
    let span = diagnostics.time_span(ctx.command_encoder(), "abyss_clouds");

    // The shadow, then what shades by it: a multisampled camera's shade pass over what it drew,
    // before the clouds are blended over it, as their light is not shaded; a camera of one
    // sample's blend, below. Left out until both pipelines are made, as Bevy makes them while the
    // game runs, so a camera of one sample blends unshaded until then.
    let mut shaded_blend = None;
    if let (
        Some((shadow, shading)),
        Some((_, (_, shadow_view))),
        Some((shadow_bound, shading_bound)),
    ) = (pipelines.shadow, &made.shadow, &bind_groups.shadow)
        && let Shading::Pass(shading_id) | Shading::Blend(shading_id) = shading
        && let (Some(shadow), Some(shading_pipeline)) =
            (cache.get_render_pipeline(shadow), cache.get_render_pipeline(shading_id))
    {
        {
            let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
                label: Some("abyss_clouds_shadow"),
                color_attachments: &[cleared(shadow_view)],
                depth_stencil_attachment: None,
                timestamp_writes: None,
                occlusion_query_set: None,
                multiview_mask: None,
            });
            pass.set_render_pipeline(shadow);
            pass.set_bind_group(0, shadow_bound, &offsets);
            pass.draw(0..3, 0..1);
        }
        match shading {
            Shading::Pass(_) => {
                let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
                    label: Some("abyss_clouds_shade"),
                    color_attachments: &[Some(target.get_color_attachment())],
                    depth_stencil_attachment: None,
                    timestamp_writes: None,
                    occlusion_query_set: None,
                    multiview_mask: None,
                });
                if let Some(viewport) = &viewport {
                    pass.set_camera_viewport(viewport);
                }
                pass.set_render_pipeline(shading_pipeline);
                pass.set_bind_group(0, shading_bound, &offsets);
                pass.draw(0..3, 0..1);
            }
            Shading::Blend(_) => shaded_blend = Some((shading_pipeline, shading_bound)),
        }
    }

    {
        let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
            label: Some("abyss_clouds_march"),
            color_attachments: &[cleared(&made.light.1), cleared(&made.distance.1)],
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
            color_attachments: &[
                cleared(&made.gathered[made.now].1),
                cleared(&made.gathered_distance[made.now].1),
            ],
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
    {
        let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
            label: Some("abyss_clouds_blend"),
            color_attachments: &[Some(target.get_color_attachment())],
            depth_stencil_attachment: tested.then(|| depth.get_attachment(StoreOp::Store)),
            timestamp_writes: None,
            occlusion_query_set: None,
            multiview_mask: None,
        });
        if let Some(viewport) = &viewport {
            pass.set_camera_viewport(viewport);
        }
        let (blend, blend_bound) = shaded_blend.unwrap_or((blend, &bind_groups.blend));
        pass.set_render_pipeline(blend);
        pass.set_bind_group(0, blend_bound, &offsets);
        pass.draw(0..3, 0..1);
    }
    span.end(ctx.command_encoder());
}
