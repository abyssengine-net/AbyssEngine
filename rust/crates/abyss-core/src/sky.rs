//! A sky behind everything a camera sees: a color straight up, one at the horizon and one straight
//! down, blended by the view's elevation, a glow toward each directional light, and the disk of
//! each that is a [`Sun`] (see [`crate::sun`]).
//!
//! # Through the air
//!
//! Where the brightest of the suns a camera sees goes Through the Air, its colors are tinted by
//! how much sunlight reaches the air each way the camera looks ([`crate::air`]), so they darken
//! and warm as the sun sets, and each sun going through the air glows in the color its light has
//! at the camera's height, and shows each point of its disk in the light that point sends along
//! its own way, read from the air's table on the GPU: a wide disk reddens from its bottom up and
//! sinks behind the world's edge. A camera's fog is tinted as the horizon all the way
//! around is, in the render world each frame Bevy extracts it (bevy_render 0.20.1's
//! `ExtractComponent`, which inserts it anew, bevy_extract 0.20.1, `src/extract_component.rs:101-115`),
//! so a fog of the horizon's color still fogs the world into the sky; and the clouds' light around
//! them as the sky's top and horizon are.
//!
//! # Where and how it is drawn
//!
//! [`Sky`] on a 3D camera draws it. After the camera's opaque pass and before its transmissive and
//! transparent passes, a triangle covering the view is drawn at the far plane, depth-tested and
//! writing no depth: it shows where nothing opaque was drawn, where the clear color would have
//! shown, and water or a window drawn after it blends over it as over the clear color. That is how
//! Bevy draws its own skybox, inside its opaque pass (bevy_core_pipeline 0.20.1,
//! `src/skybox/mod.rs:183-205`, `src/core_3d/main_opaque_pass_3d_node.rs:99-110`), and its
//! atmosphere, in its own pass between the same two (bevy_pbr 0.20.1,
//! `src/atmosphere/mod.rs:197-199`). A sky drawn over a skybox covers it. A 2D camera draws no sky.
//!
//! # The fog's colors and glow
//!
//! The three colors are sRGB, as a person picks them, and drawn as given, like the clear color, so
//! a fog of the horizon's color fogs the distant world into the sky. Its glow is the fog's
//! (bevy_pbr 0.20.1, `src/render/pbr_functions.wesl:890-910`, `src/render/fog.wesl:12-25`):
//! toward each directional light the camera sees, as tight as its exponent, the light's color
//! times its illuminance times the camera's exposure, times the glow's color and alpha. So a sky
//! and a fog with the same glow glow alike, and a world fully fogged at the horizon matches the sky
//! there to the pixel. Up to [`LIGHTS`] lights glow, in the world's order; the fog's glow is
//! shadowed where the fogged surface is, and the sky's is not, since nothing stands between the
//! sky and the sun.
//!
//! # Tone-mapped as the camera maps
//!
//! A camera in HDR tone-maps everything it drew after its passes, the sky included. One that is
//! not maps its materials as each is drawn and its clear color not at all, so a fog of the sky's
//! color would look darker than the sky behind it. So the sky is mapped as those materials are
//! (the camera's Tonemapping in the shader, through Bevy's own `tone_mapping` and its lookup
//! tables, then its Deband Dither), and it and its fog match whatever the camera maps with (as
//! bevy_pbr 0.20.1 keys its meshes, `src/render/mesh.rs:485-493`, and maps them,
//! `src/render/pbr_functions.wesl:996-1007`).
//!
//! # Which way a pixel looks
//!
//! From the eye through the near plane at the pixel, as Bevy's skybox computes it
//! (`src/skybox/skybox.wgsl:19-47`). An orthographic camera looks the same way at every pixel,
//! which would make its sky one color, so it gets the sky a 90-degree perspective camera would see
//! there instead.

// What draws the sky is installed only in a game built with 3D (`crate::render`); without it, that
// half of this file is unused, and not linked.
#![cfg_attr(
    not(feature = "3d"),
    allow(dead_code, unused_imports, reason = "a sky is drawn only by a 3D camera")
)]

use bevy_app::{App, Plugin};
use bevy_asset::{Assets, Handle};
use bevy_camera::visibility::{RenderLayers, ViewVisibility};
use bevy_camera::{MainPassResolutionOverride, Viewport};
use bevy_color::{Color, ColorToComponents, LinearRgba, Luminance};
use bevy_core_pipeline::core_3d::{
    CORE_3D_DEPTH_FORMAT, main_opaque_pass_3d, main_transparent_pass_3d,
};
use bevy_core_pipeline::schedule::{Core3d, Core3dSystems};
use bevy_core_pipeline::tonemapping::{
    DebandDither, Tonemapping, TonemappingLuts, get_lut_bind_group_layout_entries, get_lut_bindings,
};
use bevy_ecs::prelude::*;
use bevy_light::DirectionalLight;
use bevy_math::{Vec3, Vec4};
use bevy_pbr::DistanceFog;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_render::camera::ExtractedCamera;
use bevy_render::extract_component::{
    ComponentUniforms, DynamicUniformIndex, UniformComponentPlugin,
};
use bevy_render::render_asset::RenderAssets;
use bevy_render::render_resource::binding_types::{sampler, texture_2d, uniform_buffer};
use bevy_render::render_resource::{
    AddressMode, BindGroup, BindGroupEntries, BindGroupLayoutDescriptor, BindGroupLayoutEntries,
    CachedRenderPipelineId, ColorTargetState, ColorWrites, CompareFunction, DepthBiasState,
    DepthStencilState, FilterMode, FragmentState, MultisampleState, PipelineCache,
    RenderPassDescriptor, RenderPipelineDescriptor, Sampler, SamplerBindingType, SamplerDescriptor,
    ShaderStages, ShaderType, SpecializedRenderPipeline, SpecializedRenderPipelines, StencilState,
    StoreOp, TextureFormat, TextureSampleType, VertexState,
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
use bevy_transform::components::GlobalTransform;

use crate::air::{AirTableTexture, SkyTint, TINT_COLUMNS, TINT_ROWS};
use crate::hint::{ColorUsage, Range, Tooltip};
use crate::sun::Sun;

/// How many directional lights a sky glows toward, the first the world holds that the camera sees.
pub const LIGHTS: usize = 4;

/// A sky drawn behind everything the camera it is on sees; see the module's notes.
#[derive(Component, Reflect, Debug, Clone, Copy, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct Sky {
    /// The color straight up, sRGB.
    #[reflect(@Tooltip("The color straight up."))]
    #[reflect(@ColorUsage(false, false))]
    pub top: Color,
    /// The color at the horizon, sRGB: what a fog fogging the world into the sky is.
    #[reflect(@Tooltip("The color at the horizon: give a fog this color and the far world fades into the sky."))]
    #[reflect(@ColorUsage(false, false))]
    pub horizon: Color,
    /// The color straight down, sRGB.
    #[reflect(@Tooltip("The color straight down, under the horizon."))]
    #[reflect(@ColorUsage(false, false))]
    pub bottom: Color,
    /// How far above and below the horizon its color reaches, in degrees: past it the sky is the
    /// top's color or the bottom's, and between the two blend smoothly.
    #[reflect(@Range(1.0, 90.0))]
    #[reflect(@Tooltip("How far above and below the horizon, in degrees, its color blends into the top's and the bottom's."))]
    pub horizon_reach: f32,
    /// What the sky glows toward each directional light, sRGB, its alpha how strongly; none for no
    /// glow. Give the fog the same glow and the two glow alike.
    #[reflect(@Tooltip("What the sky glows looking toward a directional light, its alpha how strongly: the fog's Sun Color, so the two glow alike."))]
    #[reflect(@ColorUsage(true, false))]
    pub sun_color: Color,
    /// How tight the glow is: higher, a smaller glow.
    #[reflect(@Range(1.0, 256.0))]
    #[reflect(@Tooltip("How tight the glow is: higher, a smaller glow."))]
    pub sun_exponent: f32,
}

impl Default for Sky {
    fn default() -> Self {
        Self {
            top: Color::srgb(0.25, 0.47, 0.86),
            horizon: Color::srgb(0.68, 0.81, 0.95),
            bottom: Color::srgb(0.32, 0.34, 0.38),
            horizon_reach: 45.0,
            sun_color: Color::srgba(1.0, 0.9, 0.7, 0.0),
            sun_exponent: 8.0,
        }
    }
}

/// A sky as a game gives one: [`Sky`]'s numbers, its colors sRGB. `#[repr(C)]`, 60 bytes,
/// mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct CameraSky {
    /// The color straight up.
    pub top: [f32; 3],
    /// The color at the horizon.
    pub horizon: [f32; 3],
    /// The color straight down.
    pub bottom: [f32; 3],
    /// What it glows toward a directional light, its alpha how strongly.
    pub sun_color: [f32; 4],
    /// How tight the glow is.
    pub sun_exponent: f32,
    /// How far above and below the horizon its color reaches, in degrees.
    pub horizon_reach: f32,
}

/// Gives a camera the sky `sky` says, or takes its sky away for none; nothing is written where it
/// has that sky already, so a game may ask every frame.
///
/// # Errors
///
/// [`AbyssError::InvalidSky`] for an entity that is no camera, a reach outside 1 to 90 degrees, an
/// exponent below 1, or a number that is not one.
///
/// [`AbyssError::InvalidSky`]: crate::error::AbyssError::InvalidSky
pub fn set_sky(
    world: &mut World,
    camera: Entity,
    sky: Option<&CameraSky>,
) -> crate::error::AbyssResult<()> {
    use crate::error::AbyssError;

    if crate::render::projection_of(world, camera).is_err() {
        return Err(AbyssError::InvalidSky(format!("entity {} is no camera", camera.to_bits())));
    }

    let Some(sky) = sky else {
        world.entity_mut(camera).remove::<Sky>();
        return Ok(());
    };

    let numbers = sky
        .top
        .iter()
        .chain(&sky.horizon)
        .chain(&sky.bottom)
        .chain(&sky.sun_color)
        .chain(&[sky.sun_exponent, sky.horizon_reach])
        .all(|number| number.is_finite());
    if !numbers {
        return Err(AbyssError::InvalidSky("a number that is not one".into()));
    }
    if !(1.0..=90.0).contains(&sky.horizon_reach) {
        return Err(AbyssError::InvalidSky(format!(
            "the horizon reaches {} degrees, where it reaches from 1 to 90",
            sky.horizon_reach
        )));
    }
    if sky.sun_exponent < 1.0 {
        return Err(AbyssError::InvalidSky(format!(
            "a glow's exponent of {} is below 1, which would light the sky behind the light too",
            sky.sun_exponent
        )));
    }

    let srgb = |[r, g, b]: [f32; 3]| Color::srgb(r, g, b);
    let [sr, sg, sb, sa] = sky.sun_color;
    let wanted = Sky {
        top: srgb(sky.top),
        horizon: srgb(sky.horizon),
        bottom: srgb(sky.bottom),
        horizon_reach: sky.horizon_reach,
        sun_color: Color::srgba(sr, sg, sb, sa),
        sun_exponent: sky.sun_exponent,
    };

    let mut entity = world.entity_mut(camera);
    match entity.get_mut::<Sky>() {
        Some(now) if sky_as(&now) == *sky => {}
        Some(mut now) => *now = wanted,
        None => {
            entity.insert(wanted);
        }
    }

    Ok(())
}

/// The sky a camera has, as [`set_sky`] takes it; none where it has none.
///
/// # Errors
///
/// [`AbyssError::InvalidSky`] for an entity that is no camera.
///
/// [`AbyssError::InvalidSky`]: crate::error::AbyssError::InvalidSky
pub fn sky_of(world: &World, camera: Entity) -> crate::error::AbyssResult<Option<CameraSky>> {
    if crate::render::projection_of(world, camera).is_err() {
        return Err(crate::error::AbyssError::InvalidSky(format!(
            "entity {} is no camera",
            camera.to_bits()
        )));
    }

    Ok(world.get::<Sky>(camera).map(sky_as))
}

// A sky of the engine's as the numbers a game gives one.
fn sky_as(sky: &Sky) -> CameraSky {
    let srgb = |color: Color| {
        let [r, g, b, _] = color.to_srgba().to_f32_array();
        [r, g, b]
    };
    CameraSky {
        top: srgb(sky.top),
        horizon: srgb(sky.horizon),
        bottom: srgb(sky.bottom),
        sun_color: sky.sun_color.to_srgba().to_f32_array(),
        sun_exponent: sky.sun_exponent,
        horizon_reach: sky.horizon_reach,
    }
}

/// What the sky's shader is given for a camera: its colors in linear light, the glow's color
/// already times its alpha, the lights it glows toward, and the disk of each that is a sun.
#[derive(Component, ShaderType, Clone, Debug, PartialEq)]
pub struct SkyUniform {
    /// Straight up, linear.
    pub top: Vec4,
    /// At the horizon, linear.
    pub horizon: Vec4,
    /// Straight down, linear.
    pub bottom: Vec4,
    /// The glow, linear, times its alpha.
    pub glow: Vec4,
    /// How far the horizon reaches, in radians; the glow's exponent; how many lights there are.
    pub shape: Vec4,
    /// Toward each light, in the world.
    pub toward: [Vec4; LIGHTS],
    /// Each light's color times its illuminance, in lux, as the air leaves it at the camera.
    pub light: [Vec4; LIGHTS],
    /// Each light's color times its illuminance, in lux, before the air: what each point of a disk
    /// going through the air shows, times what the air leaves of it along that point's way.
    pub source: [Vec4; LIGHTS],
    /// Each light's disk: how far from its middle its rim is, in radians, how bright it is times
    /// the light, how bright its glare is, and 1 where it goes through the air; no brightness and
    /// no glare where it is no sun.
    pub disk: [Vec4; LIGHTS],
    /// Toward the sun whose air tints the colors, w 1 where one does.
    pub air: Vec4,
    /// How the colors are tinted, as [`SkyTint::cells`].
    pub tint: [Vec4; TINT_ROWS * TINT_COLUMNS],
}

/// How the air tints the light around a camera's sky, the top's and the horizon's, which its
/// clouds' light around them and its fog take: no tint where its sun does not go through the air.
/// Made in the render world with its [`SkyUniform`].
#[derive(Component, Clone, Copy, Debug, PartialEq)]
pub struct SkyAir {
    /// Straight up.
    pub zenith: Vec3,
    /// At the horizon, all the way around.
    pub horizon: Vec3,
}

impl SkyAir {
    /// No tint.
    pub const NONE: Self = Self { zenith: Vec3::ONE, horizon: Vec3::ONE };
}

/// A light a sky glows toward: which way it is, its color times its illuminance, the sun it is, if
/// it is one, and what the air leaves of its light at the camera's height.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Glowing {
    /// Toward the light, in the world.
    pub toward: Vec3,
    /// Its color, linear, times its illuminance.
    pub light: LinearRgba,
    /// The sun it is; none where it is no sun.
    pub sun: Option<Sun>,
    /// What the air leaves of its light at the camera's height, per color: all of it where it is
    /// no sun going through the air.
    pub sunlight: Vec3,
}

impl Glowing {
    /// Whether it is a sun going through the air.
    pub fn through_the_air(&self) -> bool {
        self.sun.is_some_and(|sun| sun.through_the_air)
    }

    /// Its light as the air leaves it at the camera's height.
    pub fn lit(&self) -> LinearRgba {
        crate::sun::tinted(self.light, self.sunlight)
    }
}

/// The brightest of `lights` going through the air, by its light as the air leaves it, whose air
/// tints a camera's sky; none where none goes through the air.
pub fn air_sun<'a>(lights: impl IntoIterator<Item = &'a Glowing>) -> Option<&'a Glowing> {
    lights
        .into_iter()
        .filter(|glowing| glowing.through_the_air())
        .max_by(|a, b| a.lit().luminance().total_cmp(&b.lit().luminance()))
}

/// What `sky` gives its shader, glowing toward the first [`LIGHTS`] of `lights`, its colors tinted
/// by `air`: toward its sun and how, or none.
pub fn uniform_of(
    sky: &Sky,
    lights: impl IntoIterator<Item = Glowing>,
    air: Option<(Vec3, &SkyTint)>,
) -> SkyUniform {
    let linear = |color: Color| LinearRgba::from(color).to_vec4().truncate().extend(1.0);
    let sun = LinearRgba::from(sky.sun_color);

    let mut uniform = SkyUniform {
        top: linear(sky.top),
        horizon: linear(sky.horizon),
        bottom: linear(sky.bottom),
        glow: (sun.to_vec4().truncate() * sun.alpha.max(0.0)).extend(0.0),
        shape: Vec4::ZERO,
        toward: [Vec4::ZERO; LIGHTS],
        light: [Vec4::ZERO; LIGHTS],
        source: [Vec4::ZERO; LIGHTS],
        disk: [Vec4::ZERO; LIGHTS],
        air: Vec4::ZERO,
        tint: [Vec4::ONE; TINT_ROWS * TINT_COLUMNS],
    };
    if let Some((toward, tint)) = air {
        uniform.air = toward.normalize_or(Vec3::Y).extend(1.0);
        uniform.tint = tint.cells.map(|cell| cell.extend(1.0));
    }

    let mut count = 0;
    for (place, glowing) in lights.into_iter().take(LIGHTS).enumerate() {
        uniform.toward[place] = glowing.toward.normalize_or_zero().extend(0.0);
        uniform.light[place] = glowing.lit().to_vec4().truncate().extend(0.0);
        uniform.source[place] = glowing.light.to_vec4().truncate().extend(0.0);
        if let Some(sun) = glowing.sun {
            uniform.disk[place] = Vec4::new(
                crate::sun::disk_radius(&sun),
                sun.disk_brightness.max(0.0),
                sun.glare.max(0.0),
                if sun.through_the_air { 1.0 } else { 0.0 },
            );
        }
        count = place + 1;
    }

    uniform.shape = Vec4::new(
        sky.horizon_reach.clamp(1.0, 90.0).to_radians(),
        sky.sun_exponent.max(1.0),
        count as f32,
        0.0,
    );
    uniform
}

/// Installs what draws a sky; see the module's notes. The renderer's, and after it.
pub(crate) fn install_rendering(app: &mut App) {
    app.add_plugins(SkyPlugin);
}

struct SkyPlugin;

impl SyncComponent<bevy_render::RenderApp> for Sky {
    type Target = (
        SkyUniform,
        SkyAir,
        SkyPipelineId,
        SkyBindGroup,
        crate::shafts::ShaftsLight,
        crate::shafts::ShaftsUniform,
        crate::shafts::ShaftsPipelines,
        crate::shafts::ShaftsBindGroups,
    );
}

impl Plugin for SkyPlugin {
    fn build(&self, app: &mut App) {
        app.add_plugins((
            SyncComponentPlugin::<Sky>::default(),
            UniformComponentPlugin::<SkyUniform>::default(),
        ));

        let Some(render_app) = app.get_sub_app_mut(RenderApp) else {
            return;
        };

        render_app
            .init_gpu_resource::<SpecializedRenderPipelines<SkyPipeline>>()
            .init_resource::<AirTableTexture>()
            .add_systems(ExtractSchedule, extract)
            .add_systems(RenderStartup, init_pipeline)
            .add_systems(
                Render,
                (
                    tint_fog.after(RenderSystems::ExtractCommands).before(RenderSystems::Prepare),
                    prepare_pipelines.in_set(RenderSystems::Prepare),
                    prepare_bind_groups.in_set(RenderSystems::PrepareBindGroups),
                ),
            )
            .add_systems(
                Core3d,
                draw.after(main_opaque_pass_3d)
                    .before(bevy_pbr::main_transmissive_pass_3d)
                    .before(main_transparent_pass_3d)
                    .in_set(Core3dSystems::MainPass),
            );
    }

    fn finish(&self, app: &mut App) {
        // Last, after every plugin that might have made the collection again; as the particles'
        // shaders are put (see `crate::particles::draw`).
        // The air's, which it reads each point of a disk through, as the clouds put it too.
        if let Some(mut shaders) = app.world_mut().get_resource_mut::<Assets<Shader>>() {
            shaders
                .insert(
                    SHADER.id(),
                    Shader::from_wesl(SHADER_SOURCE, "embedded://abyss_core/sky.wesl"),
                )
                .ok();
            shaders
                .insert(
                    crate::air::SHADER.id(),
                    Shader::from_wesl(crate::air::SHADER_SOURCE, crate::air::SHADER_PATH),
                )
                .ok();
        }
    }
}

/// The sky's shader.
const SHADER: Handle<Shader> = bevy_asset::uuid_handle!("5d2e8f41-9a7c-4b36-8e15-c0f3a6d9b247");

/// Each camera's sky, worked out for its shader from the main world: the directional lights it
/// glows toward are the ones its camera sees, as Bevy's lights are given to a view
/// (bevy_pbr 0.20.1, `src/render/light.rs:1763-1773`), and only those shown (`:895-934` extracts no
/// other).
#[allow(
    clippy::type_complexity,
    reason = "the lights a camera sees, as Bevy writes a query of them"
)]
fn extract(
    mut commands: Commands,
    mut tints: Local<TintCache>,
    skies: Extract<Query<(Entity, RenderEntity, &Sky, &GlobalTransform, Option<&RenderLayers>)>>,
    lights: Extract<
        Query<(
            &DirectionalLight,
            &GlobalTransform,
            Option<&ViewVisibility>,
            Option<&RenderLayers>,
            Option<&Sun>,
        )>,
    >,
) {
    let mut seen = Vec::new();
    for (camera, entity, sky, placed, layers) in &skies {
        let altitude = placed.translation().y;
        seen.clear();
        seen.extend(seen_by(layers, altitude, lights.iter()));
        let air = air_sun(&seen).map(|sun| (sun.toward, tints.tint(camera, sun, altitude)));
        let uniform = uniform_of(sky, seen.iter().copied(), air);
        let sky_air = air.map_or(SkyAir::NONE, |(_, tint)| SkyAir {
            zenith: tint.zenith,
            horizon: tint.horizon,
        });
        // Its light shafts are drawn for the brightest sun it sees, as its sky is lit by them.
        let shafts = crate::shafts::light_of(&seen);
        commands.entity(entity).try_insert((
            uniform,
            sky_air,
            shafts,
            crate::shafts::ShaftsUniform::default(),
        ));
    }
    tints.keep(skies.iter().map(|(camera, ..)| camera));
}

/// Each camera's sky tint, kept while its sun, its disk's width and its height stay as they were:
/// working one out takes a fraction of a millisecond, and most frames' suns stand still.
#[derive(Default)]
struct TintCache(bevy_ecs::entity::EntityHashMap<(Vec3, f32, f32, SkyTint)>);

impl TintCache {
    /// Camera `camera`'s tint, its sun `sun` and it `altitude` meters up: worked out again only
    /// where any of them changed.
    fn tint(&mut self, camera: Entity, sun: &Glowing, altitude: f32) -> &SkyTint {
        let (toward, radius) = (sun.toward, sun.sun.as_ref().map_or(0.0, crate::sun::disk_radius));
        let kept = self.0.get(&camera).is_some_and(|(was, wide, height, _)| {
            // A thousandth of a radian, and a meter: less than a tint changes by.
            was.distance(toward) < 1e-3
                && (wide - radius).abs() < 1e-3
                && (height - altitude).abs() < 1.0
        });
        if !kept {
            let tint = crate::air::sky_tint(toward, altitude, radius);
            self.0.insert(camera, (toward, radius, altitude, tint));
        }
        &self.0[&camera].3
    }

    /// Forgets the tints of cameras that no longer have a sky.
    fn keep(&mut self, cameras: impl Iterator<Item = Entity>) {
        let kept: bevy_ecs::entity::EntityHashSet = cameras.collect();
        self.0.retain(|camera, _| kept.contains(camera));
    }
}

/// Tints each camera's fog as the air tints its sky's horizon all the way around, each frame Bevy
/// extracts it anew; see the module's notes.
fn tint_fog(mut fogs: Query<(&mut DistanceFog, &SkyAir)>) {
    for (mut fog, air) in &mut fogs {
        if *air != SkyAir::NONE {
            let linear = LinearRgba::from(fog.color);
            fog.color = crate::sun::tinted(linear, air.horizon).into();
        }
    }
}

/// The directional lights among `lights` a camera on `layers` `altitude` meters up sees, as a sky
/// glows toward them: those shown, on a layer of the camera's, each with the sun it is and what the
/// air leaves of its light there.
#[allow(
    clippy::type_complexity,
    reason = "the lights a camera sees, as Bevy writes a query of them"
)]
pub fn seen_by<'a>(
    layers: Option<&RenderLayers>,
    altitude: f32,
    lights: impl Iterator<
        Item = (
            &'a DirectionalLight,
            &'a GlobalTransform,
            Option<&'a ViewVisibility>,
            Option<&'a RenderLayers>,
            Option<&'a Sun>,
        ),
    >,
) -> impl Iterator<Item = Glowing> {
    let layers = layers.cloned().unwrap_or_default();
    lights
        .filter(|(_, _, shown, _, _)| shown.is_none_or(|shown| shown.get()))
        .filter(move |(_, _, _, light_layers, _)| {
            light_layers.cloned().unwrap_or_default().intersects(&layers)
        })
        .map(move |(light, placed, _, _, sun)| {
            // Its back, as Bevy gives its own lights toward them (`src/render/light.rs:1733`).
            let toward: Vec3 = placed.back().into();
            let sunlight = match sun {
                Some(sun) if sun.through_the_air => {
                    crate::air::sunlight(altitude, toward.y, crate::sun::disk_radius(sun))
                }
                _ => Vec3::ONE,
            };
            Glowing {
                toward,
                light: LinearRgba::from(light.color) * light.illuminance,
                sun: sun.copied(),
                sunlight,
            }
        })
}

#[derive(Resource)]
struct SkyPipeline {
    layout: BindGroupLayoutDescriptor,
    /// What the air's table is read through, between its texels and clamped to its edges.
    clamped: Sampler,
}

fn init_pipeline(mut commands: Commands, device: Res<RenderDevice>) {
    let [lut_texture, lut_sampler] = get_lut_bind_group_layout_entries();
    // The air's table at 9 and 10, where `crate::air`'s shader reads it.
    let layout = BindGroupLayoutDescriptor::new(
        "abyss_sky_layout",
        &BindGroupLayoutEntries::with_indices(
            ShaderStages::FRAGMENT,
            (
                (0, uniform_buffer::<ViewUniform>(true)),
                (1, uniform_buffer::<SkyUniform>(true)),
                (2, lut_texture),
                (3, lut_sampler),
                (9, texture_2d(TextureSampleType::Float { filterable: true })),
                (10, sampler(SamplerBindingType::Filtering)),
            ),
        ),
    );
    let clamped = device.create_sampler(&SamplerDescriptor {
        label: Some("abyss_sky_air"),
        address_mode_u: AddressMode::ClampToEdge,
        address_mode_v: AddressMode::ClampToEdge,
        address_mode_w: AddressMode::ClampToEdge,
        mag_filter: FilterMode::Linear,
        min_filter: FilterMode::Linear,
        ..Default::default()
    });
    commands.insert_resource(SkyPipeline { layout, clamped });
}

/// How a camera's sky is drawn: into what, how many samples, and mapped how, where it maps in its
/// shader.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
struct SkyKey {
    format: TextureFormat,
    samples: u32,
    tonemapping: Option<Tonemapping>,
    dither: bool,
}

/// The shader's switch for each way Bevy maps a picture (bevy_core_pipeline 0.20.1,
/// `src/tonemapping/mod.rs:216-256`).
pub(crate) fn tonemapping_def(tonemapping: Tonemapping) -> &'static str {
    match tonemapping {
        Tonemapping::None | Tonemapping::Linear => "TONEMAP_METHOD_LINEAR",
        Tonemapping::Reinhard => "TONEMAP_METHOD_REINHARD",
        Tonemapping::ReinhardLuminance => "TONEMAP_METHOD_REINHARD_LUMINANCE",
        Tonemapping::AcesFitted => "TONEMAP_METHOD_ACES_FITTED",
        Tonemapping::AgX => "TONEMAP_METHOD_AGX",
        Tonemapping::SomewhatBoringDisplayTransform => {
            "TONEMAP_METHOD_SOMEWHAT_BORING_DISPLAY_TRANSFORM"
        }
        Tonemapping::TonyMcMapface => "TONEMAP_METHOD_TONY_MC_MAPFACE",
        Tonemapping::BlenderFilmic => "TONEMAP_METHOD_BLENDER_FILMIC",
        Tonemapping::KhronosPbrNeutral => "TONEMAP_METHOD_PBR_NEUTRAL",
    }
}

impl SpecializedRenderPipeline for SkyPipeline {
    type Key = SkyKey;

    fn specialize(&self, key: Self::Key) -> RenderPipelineDescriptor {
        // Where the lookup tables are, which Bevy's mapping reads by these two switches
        // (bevy_core_pipeline 0.20.1, `src/tonemapping/lut_bindings.wesl`).
        let mut defs: Vec<ShaderDefVal> = vec![
            ShaderDefVal::UInt("TONEMAPPING_LUT_TEXTURE_BINDING_INDEX".into(), 2),
            ShaderDefVal::UInt("TONEMAPPING_LUT_SAMPLER_BINDING_INDEX".into(), 3),
        ];
        if let Some(tonemapping) = key.tonemapping {
            defs.push("TONEMAP_IN_SHADER".into());
            defs.push(tonemapping_def(tonemapping).into());
            if key.dither {
                defs.push("DEBAND_DITHER".into());
            }
        }

        RenderPipelineDescriptor {
            label: Some("abyss_sky".into()),
            layout: vec![self.layout.clone()],
            vertex: VertexState { shader: SHADER, shader_defs: defs.clone(), ..Default::default() },
            fragment: Some(FragmentState {
                shader: SHADER,
                shader_defs: defs,
                targets: vec![Some(ColorTargetState {
                    format: key.format,
                    blend: None,
                    write_mask: ColorWrites::ALL,
                })],
                ..Default::default()
            }),
            // At the far plane, where nothing was drawn: reversed, nothing is as far as zero.
            depth_stencil: Some(DepthStencilState {
                format: CORE_3D_DEPTH_FORMAT,
                depth_write_enabled: Some(false),
                depth_compare: Some(CompareFunction::GreaterEqual),
                stencil: StencilState::default(),
                bias: DepthBiasState::default(),
            }),
            multisample: MultisampleState {
                count: key.samples,
                mask: !0,
                alpha_to_coverage_enabled: false,
            },
            ..Default::default()
        }
    }
}

/// The pipeline a camera draws its sky with, in the render world: public, as what a sky is synced
/// to there is named by Bevy's public `SyncComponent` (bevy_extract 0.20.1,
/// `src/sync_component.rs:49-53`).
#[derive(Component)]
pub struct SkyPipelineId(CachedRenderPipelineId);

/// What a camera draws its sky with bound, in the render world; public as [`SkyPipelineId`] is.
#[derive(Component)]
pub struct SkyBindGroup(BindGroup);

/// Each camera's pipeline, mapped in the shader as its materials are: by its Tonemapping and
/// Deband Dither, unless it draws in HDR, whose mapping comes after.
#[allow(
    clippy::type_complexity,
    reason = "what a camera's pipeline is keyed by, as Bevy writes a query of it"
)]
fn prepare_pipelines(
    mut commands: Commands,
    cache: Res<PipelineCache>,
    mut pipelines: ResMut<SpecializedRenderPipelines<SkyPipeline>>,
    pipeline: Res<SkyPipeline>,
    views: Query<
        (
            Entity,
            &ExtractedView,
            &ExtractedCamera,
            &Msaa,
            Option<&Tonemapping>,
            Option<&DebandDither>,
        ),
        With<SkyUniform>,
    >,
) {
    for (entity, view, camera, msaa, tonemapping, dither) in &views {
        let mapped = !camera.hdr;
        let key = SkyKey {
            format: view.target_format,
            samples: msaa.samples(),
            tonemapping: tonemapping.copied().filter(|_| mapped),
            dither: mapped && dither == Some(&DebandDither::Enabled),
        };
        let id = pipelines.specialize(&cache, &pipeline, key);
        commands.entity(entity).insert(SkyPipelineId(id));
    }
}

#[allow(
    clippy::too_many_arguments,
    reason = "what a sky's bind group is made of, each a resource of Bevy's"
)]
fn prepare_bind_groups(
    mut commands: Commands,
    pipeline: Res<SkyPipeline>,
    cache: Res<PipelineCache>,
    device: Res<RenderDevice>,
    queue: Res<RenderQueue>,
    mut air: ResMut<AirTableTexture>,
    view_uniforms: Res<ViewUniforms>,
    skies: Res<ComponentUniforms<SkyUniform>>,
    luts: Res<TonemappingLuts>,
    images: Res<RenderAssets<GpuImage>>,
    fallback: Res<FallbackImage>,
    views: Query<(Entity, Option<&Tonemapping>), With<SkyUniform>>,
) {
    let (Some(view_binding), Some(sky_binding)) =
        (view_uniforms.uniforms.binding(), skies.uniforms().binding())
    else {
        return;
    };
    if views.is_empty() {
        return;
    }
    let air = air.view(&device, &queue);

    for (entity, tonemapping) in &views {
        let (lut_texture, lut_sampler) =
            get_lut_bindings(&images, &luts, tonemapping.unwrap_or(&Tonemapping::None), &fallback);
        let bind_group = device.create_bind_group(
            "abyss_sky_bind_group",
            &cache.get_bind_group_layout(&pipeline.layout),
            &BindGroupEntries::with_indices((
                (0, view_binding.clone()),
                (1, sky_binding.clone()),
                (2, lut_texture),
                (3, lut_sampler),
                (9, air),
                (10, &pipeline.clamped),
            )),
        );
        commands.entity(entity).insert(SkyBindGroup(bind_group));
    }
}

/// Draws a camera's sky over what its opaque pass left clear; see the module's notes.
#[allow(
    clippy::type_complexity,
    reason = "what a camera's sky is drawn with, as Bevy writes a query of it"
)]
pub(crate) fn draw(
    view: ViewQuery<(
        &ExtractedCamera,
        &ViewTarget,
        &ViewDepthStencilTexture,
        &ViewUniformOffset,
        &DynamicUniformIndex<SkyUniform>,
        &SkyPipelineId,
        &SkyBindGroup,
        Option<&MainPassResolutionOverride>,
    )>,
    cache: Res<PipelineCache>,
    mut ctx: RenderContext,
) {
    let (camera, target, depth, view_offset, sky_offset, pipeline, bind_group, resolution) =
        view.into_inner();
    let Some(pipeline) = cache.get_render_pipeline(pipeline.0) else {
        return;
    };

    let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
        label: Some("abyss_sky"),
        color_attachments: &[Some(target.get_color_attachment())],
        depth_stencil_attachment: Some(depth.get_attachment(StoreOp::Store)),
        timestamp_writes: None,
        occlusion_query_set: None,
        multiview_mask: None,
    });
    if let Some(viewport) =
        Viewport::from_viewport_and_override(camera.viewport.as_ref(), resolution)
    {
        pass.set_camera_viewport(&viewport);
    }

    pass.set_render_pipeline(pipeline);
    pass.set_bind_group(0, &bind_group.0, &[view_offset.offset, sky_offset.index()]);
    pass.draw(0..3, 0..1);
}

const SHADER_SOURCE: &str = "import bevy_render::view::View;
import bevy_render::maths::powsafe;
import abyss_core::air::point_sunlight;
@if(TONEMAP_IN_SHADER)
import bevy_core_pipeline::tonemapping::{tone_mapping, screen_space_dither};

struct Sky {
    top: vec4<f32>,
    horizon: vec4<f32>,
    bottom: vec4<f32>,
    glow: vec4<f32>,
    // How far the horizon reaches in radians, the glow's exponent, how many lights.
    shape: vec4<f32>,
    toward: array<vec4<f32>, 4>,
    // Each light as the air leaves it at the camera.
    light: array<vec4<f32>, 4>,
    // Each light before the air.
    source: array<vec4<f32>, 4>,
    // How far from its middle each disk's rim is, in radians, how bright it is times its light, how
    // bright its glare is, and 1 where it goes through the air.
    disk: array<vec4<f32>, 4>,
    // Toward the sun whose air tints the colors, w 1 where one does.
    air: vec4<f32>,
    // How the colors are tinted, row by row from straight down, each row from toward the sun to
    // away from it (`crate::air::SkyTint`).
    tint: array<vec4<f32>, 78>,
}

@group(0) @binding(0) var<uniform> view: View;
@group(0) @binding(1) var<uniform> sky: Sky;

struct VertexOutput {
    @builtin(position) position: vec4<f32>,
}

// One triangle over the whole view, at the far plane: corners at -1 and 3 in x and y.
@vertex
fn vertex(@builtin(vertex_index) index: u32) -> VertexOutput {
    let corner = vec2<f32>(f32(index & 1u), f32((index >> 1u) & 1u)) * 4.0 - vec2<f32>(1.0);
    return VertexOutput(vec4<f32>(corner, 0.0, 1.0));
}

// Which way the pixel at `position` looks, in the world.
fn looking(position: vec2<f32>) -> vec3<f32> {
    let uv = (position - view.viewport.xy) / view.viewport.zw;
    let ndc = uv * vec2<f32>(2.0, -2.0) + vec2<f32>(-1.0, 1.0);
    var seen: vec3<f32>;
    if (view.clip_from_view[3][3] == 1.0) {
        // Orthographic: what a perspective camera of 90 degrees would see there.
        let aspect = view.viewport.z / view.viewport.w;
        seen = vec3<f32>(ndc.x * aspect, ndc.y, -1.0);
    } else {
        let near = view.view_from_clip * vec4<f32>(ndc, 1.0, 1.0);
        seen = near.xyz / near.w;
    }
    return normalize((view.world_from_view * vec4<f32>(seen, 0.0)).xyz);
}

// The three colors blended by how high the pixel looks: the horizon's within its reach, smoothly
// into the top's above it and the bottom's below.
fn gradient(ray: vec3<f32>) -> vec3<f32> {
    let height = asin(clamp(ray.y, -1.0, 1.0));
    let away = smoothstep(0.0, 1.0, min(abs(height) / sky.shape.x, 1.0));
    let beyond = select(sky.bottom.rgb, sky.top.rgb, height >= 0.0);
    return mix(sky.horizon.rgb, beyond, away);
}

const TINT_ROWS: u32 = 13u;
const TINT_COLUMNS: u32 = 6u;
const PI: f32 = 3.14159265;

// How the air tints the colors the ray looks at, between the tint's rows by how high it looks,
// the square root of its sine spaced evenly, and its columns by how far around from the sun.
fn tinted(ray: vec3<f32>) -> vec3<f32> {
    if (sky.air.w < 0.5) {
        return vec3<f32>(1.0);
    }
    let rise = clamp(ray.y, -1.0, 1.0);
    let row = (sign(rise) * sqrt(abs(rise)) + 1.0) * 0.5 * f32(TINT_ROWS - 1u);
    // Straight up or down, or the sun straight overhead, every way around is alike.
    let flat = vec2<f32>(ray.x, ray.z);
    let sun = sky.air.xz;
    var around = 0.0;
    if (dot(flat, flat) > 1e-8 && dot(sun, sun) > 1e-8) {
        around = acos(clamp(dot(normalize(flat), normalize(sun)), -1.0, 1.0));
    }
    let column = around / PI * f32(TINT_COLUMNS - 1u);
    let low = min(u32(row), TINT_ROWS - 2u);
    let near = min(u32(column), TINT_COLUMNS - 2u);
    let up = row - f32(low);
    let along = column - f32(near);
    let at = low * TINT_COLUMNS + near;
    let below = mix(sky.tint[at].rgb, sky.tint[at + 1u].rgb, along);
    let above = mix(sky.tint[at + TINT_COLUMNS].rgb, sky.tint[at + TINT_COLUMNS + 1u].rgb, along);
    return mix(below, above, up);
}

// The fog's glow toward each light, as the camera's exposure sees it.
fn glow(ray: vec3<f32>) -> vec3<f32> {
    var lit = vec3<f32>(0.0);
    let count = u32(sky.shape.z);
    for (var i = 0u; i < count; i = i + 1u) {
        lit += pow(max(dot(ray, sky.toward[i].xyz), 0.0), sky.shape.y) * sky.light[i].rgb;
    }
    return lit * view.exposure * sky.glow.rgb;
}

// The most the suns add: half the largest half float, 65504, so an HDR camera's target is given
// no infinity, with room left for the sky beneath and the clouds' light over them.
const BRIGHTEST_SUN: f32 = 32768.0;

// How far a glare's two falloffs reach past its disk's rim before they fall to 1/e of where they
// start, in radians: a third of a degree, and two and a half degrees.
const GLARE_NEAR: f32 = 0.0061087;
const GLARE_FAR: f32 = 0.0436332;
// A disk's exposed brightness, ten times white, past which its glare hardly grows: below it the
// glare grows as the disk's light does.
const GLARE_LEVEL: f32 = 10.0;

// The disk of each light that is a sun and its glare, as the camera's exposure sees them (see
// `crate::sun`). The disk darkens toward its rim by the Eddington approximation, (2 + 3 cos)/5 of
// its middle's light where its surface is seen at that angle, and its edge is smoothed over
// `pixel`, how far apart neighboring pixels look, in radians. Each point of a disk going through
// the air shows the light that point sends along its own way, none below the world's edge; the
// glare is the whole disk's, as the air leaves it at the camera.
fn suns(ray: vec3<f32>, pixel: f32) -> vec3<f32> {
    var lit = vec3<f32>(0.0);
    let count = u32(sky.shape.z);
    let soft = max(pixel, 1e-6);
    for (var i = 0u; i < count; i = i + 1u) {
        let disk = sky.disk[i];
        let toward = sky.toward[i].xyz;
        // How far from the disk's middle the ray looks, by its sine and cosine: an arccosine alone
        // loses the few thousandths of a radian a disk is across, so close to one is its cosine.
        let away = atan2(length(cross(ray, toward)), dot(ray, toward));
        let inside = 1.0 - smoothstep(disk.x - soft * 0.5, disk.x + soft * 0.5, away);
        let whole = disk.y * sky.light[i].rgb * view.exposure;
        if (inside > 0.0) {
            let across = min(away / max(disk.x, 1e-6), 1.0);
            let seen = sqrt(1.0 - across * across);
            var here = whole;
            if (disk.w > 0.5) {
                let sunlit = point_sunlight(view.world_position.y, ray.y, soft);
                here = disk.y * sky.source[i].rgb * sunlit * view.exposure;
            }
            lit += inside * (0.4 + 0.6 * seen) * here;
        }
        let beyond = max(away - disk.x, 0.0);
        let level = dot(whole, vec3<f32>(0.2126, 0.7152, 0.0722));
        let glare = disk.z * (0.5 * exp(-beyond / GLARE_NEAR) + 0.08 * exp(-beyond / GLARE_FAR))
            / (1.0 + level / GLARE_LEVEL);
        lit += glare * whole;
    }
    return min(lit, vec3<f32>(BRIGHTEST_SUN));
}

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    let ray = looking(in.position.xy);
    let pixel = max(length(dpdx(ray)), length(dpdy(ray)));
    var color = vec4<f32>(gradient(ray) * tinted(ray) + glow(ray) + suns(ray, pixel), 1.0);
    @if(TONEMAP_IN_SHADER) {
        color = tone_mapping(color, view.color_grading);
        @if(DEBAND_DITHER) {
            var rgb = powsafe(color.rgb, 1.0 / 2.2);
            rgb += screen_space_dither(in.position.xy);
            color = vec4<f32>(powsafe(rgb, 2.2), color.a);
        }
    }
    return color;
}
";

#[cfg(test)]
mod tests;
