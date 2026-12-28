//! A sky behind everything a camera sees: a color straight up, one at the horizon and one straight
//! down, blended by the view's elevation, a glow toward each directional light, the disk of each
//! that is a [`Sun`](crate::sun::Sun) or a [`Moon`](crate::moon::Moon), and the stars at
//! night.
//!
//! # Through the air
//!
//! Which lights a camera sees, and which of them is its sun, its air's sun and its key light, is
//! worked out in one place for every pass drawn by them ([`lights`]).
//!
//! A camera's colors are tinted by its air's sun, the brightest sun going Through the Air it sees:
//! by how much sunlight reaches the air each way the camera looks ([`crate::air`]), so they darken
//! and warm as the sun sets. Each sun going through the air glows in the color its light has at the
//! camera's height, and shows each point of its disk in the light that point sends along its own
//! way, read from the air's table on the GPU: a wide disk reddens from its bottom up and sinks
//! behind the world's edge. A camera's fog is tinted as the horizon all the way around is, set from
//! the fog's own color each frame in the render world, so a fog of the horizon's color still fogs
//! the world into the sky; and the clouds' light around them as the sky's top and horizon are.
//!
//! No tint leaves less of the colors than the Sky's Night does, each color on its own, so after
//! sunset the sky is its own gradient dimmed and tinted, lighter toward the horizon as by day, and
//! the fog and the clouds' light around them keep the night's tint as they kept the air's. The
//! night is drawn as the colors are, not by the camera's exposure, so it shows at any exposure.
//!
//! # Stars
//!
//! Where the air's tint leaves under a thirtieth of the colors, the stars come out, each pixel by
//! its own tint, so they show first away from the sunset; they are drawn as the colors are, and
//! fade into the haze near the horizon. They are made in the shader, never stored: each cell of
//! two grids over a cube's faces holds a star or none by a hash of the cell (`pcg4d`, Jarzynski and
//! Olano, "Hash Functions for GPU Rendering", JCGT 2020), the cells nearer a cube's corners less
//! often by how much smaller they look, so the stars are as many each way. Each is a spot of the
//! same light whatever the screen's size, as wide as a pixel, so it neither shimmers nor grows as
//! the camera turns. They turn as the sun ([`lights`]) is turned, under the horizon as over it, so
//! a sun turned through the day turns the night's sky with it; a moon hides those behind it.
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
use bevy_camera::visibility::RenderLayers;
use bevy_camera::{Exposure, MainPassResolutionOverride, Viewport};
use bevy_color::{Color, ColorToComponents, LinearRgba};
use bevy_core_pipeline::core_3d::{
    CORE_3D_DEPTH_FORMAT, main_opaque_pass_3d, main_transparent_pass_3d,
};
use bevy_core_pipeline::schedule::{Core3d, Core3dSystems};
use bevy_core_pipeline::tonemapping::{
    DebandDither, Tonemapping, TonemappingLuts, get_lut_bind_group_layout_entries, get_lut_bindings,
};
use bevy_ecs::prelude::*;
use bevy_math::{Mat3, Quat, Vec3, Vec4};
use bevy_pbr::DistanceFog;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_render::camera::ExtractedCamera;
use bevy_render::diagnostic::RecordDiagnostics;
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
use lights::{Body, Seen, SeenLight, SkyLights};

pub mod lights;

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
    /// How much of the three colors is left where no sunlight reaches the air, sRGB: the sky is
    /// never darker than its colors times this, so a sun going Through the Air sets into a night of
    /// the day's colors, dimmed.
    #[reflect(@Tooltip("How much of the sky's colors is left at night, when no sunlight reaches the air."))]
    #[reflect(@ColorUsage(false, false))]
    pub night: Color,
    /// How bright the stars are where no sunlight reaches the air, as the colors are drawn; 0 draws
    /// none.
    #[reflect(@Tooltip("How bright the stars are at night: 0 draws none."))]
    pub stars: f32,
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
            night: DEFAULT_NIGHT,
            stars: 1.0,
        }
    }
}

/// How much of a sky's colors is left at night at first: with the default colors, a navy top and a
/// blue-grey horizon.
pub const DEFAULT_NIGHT: Color = Color::srgb(0.20, 0.23, 0.33);

/// A sky as a game gives one: [`Sky`]'s numbers, its colors sRGB. `#[repr(C)]`, 76 bytes,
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
    /// How much of the three colors is left where no sunlight reaches the air.
    pub night: [f32; 3],
    /// How bright the stars are.
    pub stars: f32,
}

/// Gives a camera the sky `sky` says, or takes its sky away for none; nothing is written where it
/// has that sky already, so a game may ask every frame.
///
/// # Errors
///
/// [`AbyssError::InvalidSky`] for an entity that is no camera, a reach outside 1 to 90 degrees, an
/// exponent below 1, stars less bright than none, or a number that is not one.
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
        .chain(&sky.night)
        .chain(&[sky.sun_exponent, sky.horizon_reach, sky.stars])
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
    if sky.stars < 0.0 {
        return Err(AbyssError::InvalidSky(format!(
            "stars are no less bright than none, not {}",
            sky.stars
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
        night: srgb(sky.night),
        stars: sky.stars,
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
        night: srgb(sky.night),
        stars: sky.stars,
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
    /// Each light as the air leaves it at the camera, exposed ([`lights`]).
    pub light: [Vec4; LIGHTS],
    /// Each light before the air, exposed: what each point of a disk going through the air shows,
    /// times what the air leaves of it along that point's way.
    pub source: [Vec4; LIGHTS],
    /// Each light's disk: how far from its middle its rim is, in radians, how bright it is times
    /// the light, how bright its glare is, and 1 where it goes through the air; no glare where it
    /// is no sun. A moon's brightness is in its color ([`Self::moon`]).
    pub disk: [Vec4; LIGHTS],
    /// Toward the sun whose air tints the colors, w 1 where one does.
    pub air: Vec4,
    /// The least the air's tint leaves of the colors, linear: [`Sky::night`].
    pub night: Vec4,
    /// How bright the stars are, [`Sky::stars`], in x.
    pub stars: Vec4,
    /// The columns of what turns a way in the world into the same way among the stars.
    pub star_turn: [Vec4; 3],
    /// Each moon's own color, linear, times its Disk Brightness, w 1 where the light is a moon.
    pub moon: [Vec4; LIGHTS],
    /// What turns a way in the world into the same way on each moon, a quaternion.
    pub moon_turn: [Vec4; LIGHTS],
    /// Toward the sun that lights the moons, w 1 where there is one.
    pub moon_sun: Vec4,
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

/// What `sky` gives its shader, glowing toward the first [`LIGHTS`] of the lights `seen`, its
/// colors tinted by `air`: toward its sun and how, or none; its stars turned as the sun is turned
/// ([`lights`]), and its moons lit from it, or full where there is none.
pub fn uniform_of(sky: &Sky, seen: &Seen, air: Option<(Vec3, &SkyTint)>) -> SkyUniform {
    let linear = |color: Color| LinearRgba::from(color).to_vec4().truncate().extend(1.0);
    let sun = LinearRgba::from(sky.sun_color);
    // A way in the world turned back as the stars are turned is the way among them.
    let stars = seen.sun.map_or(Quat::IDENTITY, |sun| sun.turn.normalize());
    let turn = Mat3::from_quat(stars.inverse());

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
        night: night_of(sky).extend(0.0),
        stars: Vec4::new(sky.stars.max(0.0), 0.0, 0.0, 0.0),
        star_turn: [turn.x_axis, turn.y_axis, turn.z_axis].map(|column| column.extend(0.0)),
        moon: [Vec4::ZERO; LIGHTS],
        moon_turn: [Vec4::from(Quat::IDENTITY); LIGHTS],
        moon_sun: seen.sun.map_or(Vec4::ZERO, |sun| sun.toward.normalize_or(Vec3::Y).extend(1.0)),
        tint: [Vec4::ONE; TINT_ROWS * TINT_COLUMNS],
    };
    if let Some((toward, tint)) = air {
        uniform.air = toward.normalize_or(Vec3::Y).extend(1.0);
        uniform.tint = tint.cells.map(|cell| cell.extend(1.0));
    }

    let mut count = 0;
    for (place, light) in seen.lights.iter().take(LIGHTS).enumerate() {
        uniform.toward[place] = light.toward.normalize_or_zero().extend(0.0);
        uniform.light[place] = light.lit().extend(0.0);
        uniform.source[place] = light.source.extend(0.0);
        match &light.body {
            Body::Sun(sun) => {
                uniform.disk[place] = Vec4::new(
                    crate::sun::disk_radius(sun),
                    sun.disk_brightness.max(0.0),
                    sun.glare.max(0.0),
                    if sun.through_the_air { 1.0 } else { 0.0 },
                );
            }
            Body::Moon(moon) => {
                uniform.disk[place] = Vec4::new(
                    crate::moon::disk_radius(moon),
                    0.0,
                    0.0,
                    if moon.through_the_air { 1.0 } else { 0.0 },
                );
                // Its own color, never the light's, which lights the scene alone.
                let color = LinearRgba::from(moon.color).to_vec3().max(Vec3::ZERO);
                uniform.moon[place] = (color * moon.disk_brightness.max(0.0)).extend(1.0);
                uniform.moon_turn[place] = Vec4::from(light.turn.normalize().inverse());
            }
            Body::Plain => {}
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

/// How much of `sky`'s colors is left where no sunlight reaches the air, linear.
pub fn night_of(sky: &Sky) -> Vec3 {
    LinearRgba::from(sky.night).to_vec3().max(Vec3::ZERO)
}

/// How the air's `tint` tints the light around `sky`, never below its night.
pub fn sky_air_of(sky: &Sky, tint: &SkyTint) -> SkyAir {
    let night = night_of(sky);
    SkyAir { zenith: tint.zenith.max(night), horizon: tint.horizon.max(night) }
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
        SkyFog,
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
            .add_systems(ExtractSchedule, extract.after(lights::ExtractLights))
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
        if let Some(mut shaders) = app.world_mut().get_resource_mut::<Assets<Shader>>() {
            for (handle, source, path) in SHADERS {
                shaders.insert(handle.id(), Shader::from_wesl(source, path)).ok();
            }
        }
    }
}

/// The sky's shader, which draws it.
const SHADER: Handle<Shader> = bevy_asset::uuid_handle!("5d2e8f41-9a7c-4b36-8e15-c0f3a6d9b247");
/// The modules it imports.
const COMMON_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("fa0fa811-b45a-4996-b601-7d36bfe3d0aa");
const SUNS_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("3f3b909d-a067-437c-a985-cab324ee7637");
const STARS_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("884f9c32-400c-4f09-b23a-512a08727eeb");
const MOON_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("a38e53a0-bcda-4ed7-a831-496b129f47e7");

const DRAW_SOURCE: &str = include_str!("sky/shaders/sky_draw.wesl");
const COMMON_SOURCE: &str = include_str!("sky/shaders/sky.wesl");
const SUNS_SOURCE: &str = include_str!("sky/shaders/sky_suns.wesl");
const STARS_SOURCE: &str = include_str!("sky/shaders/sky_stars.wesl");
const MOON_SOURCE: &str = include_str!("sky/shaders/sky_moon.wesl");

/// Each shader, its source and the path its module is named by: the air's too, which each point of
/// a disk is read through, as the clouds put it.
const SHADERS: [(Handle<Shader>, &str, &str); 6] = [
    (SHADER, DRAW_SOURCE, "embedded://abyss_core/sky_draw.wesl"),
    (COMMON_SHADER, COMMON_SOURCE, "embedded://abyss_core/sky.wesl"),
    (SUNS_SHADER, SUNS_SOURCE, "embedded://abyss_core/sky_suns.wesl"),
    (STARS_SHADER, STARS_SOURCE, "embedded://abyss_core/sky_stars.wesl"),
    (MOON_SHADER, MOON_SOURCE, "embedded://abyss_core/sky_moon.wesl"),
    (crate::air::SHADER, crate::air::SHADER_SOURCE, crate::air::SHADER_PATH),
];

/// Each camera's sky, worked out for its shader from the main world and the lights its camera sees
/// from where it is ([`lights`]); its fog tinted from the fog's own color, and its shafts drawn
/// for its key light.
#[allow(
    clippy::type_complexity,
    reason = "a camera's sky and what it is drawn by, as Bevy writes a query of them"
)]
fn extract(
    mut commands: Commands,
    mut tints: Local<TintCache>,
    lights: Res<SkyLights>,
    skies: Extract<
        Query<(
            Entity,
            RenderEntity,
            &Sky,
            &GlobalTransform,
            Option<&RenderLayers>,
            Option<&Exposure>,
            Option<&DistanceFog>,
        )>,
    >,
) {
    let first = RenderLayers::default();
    for (camera, entity, sky, placed, layers, exposure, fog) in &skies {
        let altitude = placed.translation().y;
        let seen =
            lights.seen_by(layers.unwrap_or(&first), altitude, lights::exposure_of(exposure));
        let air = seen.air_sun().map(|sun| (sun.toward, tints.tint(camera, sun, altitude)));
        let uniform = uniform_of(sky, &seen, air);
        let sky_air = air.map_or(SkyAir::NONE, |(_, tint)| sky_air_of(sky, tint));
        let fog = sky_fog(fog, sky_air);
        let shafts = crate::shafts::light_of(seen.key());
        commands.entity(entity).try_insert((
            uniform,
            sky_air,
            fog,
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
    fn tint(&mut self, camera: Entity, sun: &SeenLight, altitude: f32) -> &SkyTint {
        let (toward, radius) = (sun.toward, sun.sun().map_or(0.0, crate::sun::disk_radius));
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

/// A camera's fog as the air tints its sky's horizon all the way around, from the fog's own
/// color, in the render world: none where nothing tints it.
#[derive(Component, Clone, Copy, Debug, PartialEq)]
pub struct SkyFog(pub Option<Color>);

/// A camera's fog `fog` tinted as `air` tints its sky's horizon all the way around; none for no fog
/// and no tint.
pub fn sky_fog(fog: Option<&DistanceFog>, air: SkyAir) -> SkyFog {
    SkyFog(
        fog.filter(|_| air != SkyAir::NONE)
            .map(|fog| crate::sun::tinted(LinearRgba::from(fog.color), air.horizon).into()),
    )
}

/// Gives each camera's fog its tinted color; see the module's notes. Set from the fog's own color
/// each frame, never multiplied into the one Bevy copied, so it is right whether Bevy copied it
/// again or not.
fn tint_fog(mut fogs: Query<(&mut DistanceFog, &SkyFog)>) {
    for (mut fog, tinted) in &mut fogs {
        if let Some(color) = tinted.0 {
            fog.color = color;
        }
    }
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

    let diagnostics = ctx.diagnostic_recorder();
    let diagnostics = diagnostics.as_deref();
    let mut pass = ctx.begin_tracked_render_pass(RenderPassDescriptor {
        label: Some("abyss_sky"),
        color_attachments: &[Some(target.get_color_attachment())],
        depth_stencil_attachment: Some(depth.get_attachment(StoreOp::Store)),
        timestamp_writes: None,
        occlusion_query_set: None,
        multiview_mask: None,
    });
    let span = diagnostics.pass_span(&mut pass, "abyss_sky");
    if let Some(viewport) =
        Viewport::from_viewport_and_override(camera.viewport.as_ref(), resolution)
    {
        pass.set_camera_viewport(&viewport);
    }

    pass.set_render_pipeline(pipeline);
    pass.set_bind_group(0, &bind_group.0, &[view_offset.offset, sky_offset.index()]);
    pass.draw(0..3, 0..1);
    span.end(&mut pass);
}

#[cfg(test)]
mod pictures;
#[cfg(test)]
mod tests;
