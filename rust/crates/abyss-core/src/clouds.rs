//! Clouds in the sky a 3D camera sees: one band of them high over the world, between two
//! altitudes, marched through by a ray for each pixel, lit by the sun the camera sees and by the
//! sky around them, drifting with the wind and thinning out into the sky far away.
//!
//! # A band around a curved world
//!
//! The band curves down with a world the size of the Earth whose middle lies straight below the
//! camera, so its clouds keep their height above the ground under the camera and meet the horizon
//! far away, as a real sky's do. A camera below the band sees their bases, one in it flies through
//! them, one above it sees their tops. A ray stops at the scene's depth, so a mountain rises into
//! them.
//!
//! # Their shape
//!
//! Each point of the band reads a large 3D noise, Perlin-Worley, for the billows and a small one,
//! Worley, that eats into their edges (Schneider, "The Real-Time Volumetric Cloudscapes of Horizon
//! Zero Dawn", SIGGRAPH 2015). Coverage, how much of the sky is cloud, varies over the world by a
//! broad slice of the large noise, or by a Weather Texture's red. The noise is the engine's own,
//! made on the GPU the first time a camera draws clouds ([`noise`]), unless a camera's clouds name
//! 3D textures of the game's own: a few passes, once, so no game waits for it and a game without
//! clouds carries none of it. The wind moves the noise through the world, the small noise a
//! little faster, so the shapes change as they drift.
//!
//! # Their light
//!
//! The sun is the brightest directional light the camera sees, as its sky glows toward
//! (`crate::sky`), at its color and illuminance times the camera's exposure. Light from it is
//! traced through the cloud toward each point, scattered many times as Hillaire approximates it
//! (SIGGRAPH 2016 course "Physically Based Shading in Theory and Practice"). The light around them
//! is the camera's Sky, its top's color over their tops and its horizon's under their bases; a
//! camera with a Skybox lighting its scene uses that sky's own light instead.
//!
//! # Their shadows
//!
//! Each frame a square of the ground around the camera is worked out as the sun sees it through
//! the band, and each surface the camera drew is darkened by the clouds between it and the sun, by
//! Shadow Strength. It is drawn after the opaque pass, over all of a surface's light, so a cloud's
//! shadow dims the surface's light from the sky too: the one way Bevy's sun takes a texture of
//! the engine's, its light textures, needs binding arrays, which macOS, iOS, browsers and many
//! phones lack (bevy_pbr 0.20.1, `src/decal/clustered.rs:575-584`). Water and glass, drawn later,
//! get none.
//!
//! # Drawn in five passes, at fewer pixels
//!
//! See [`draw`]: the shadow and the shade, then a smaller target marched each frame - on Low a
//! quarter of it each frame, in turn - blended with the frames before it found where they were,
//! widened to the camera's size and blended over what it drew, after its sky and before its
//! transmissive and transparent passes. Bevy's volumetric fog is drawn after the whole main pass,
//! so a fog bank in front of them covers them.
//!
//! # Only in a game with clouds
//!
//! Clouds are the engine's `clouds` module, which a game's build leaves out where nothing in it
//! uses them (`EngineModules` in the editor's view models).

#![cfg_attr(
    not(feature = "clouds"),
    allow(
        dead_code,
        unused_imports,
        reason = "clouds are drawn only in a game with the clouds module"
    )
)]

use bevy_asset::Handle;
use bevy_color::{Color, ColorToComponents, LinearRgba, Luminance};
use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_math::{Vec2, Vec3, Vec4};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use crate::asset::AssetRegistry;
use crate::error::{AbyssError, AbyssResult};
use crate::hint::{ColorUsage, Range, Tooltip};

#[cfg(feature = "clouds")]
pub(crate) mod draw;
#[cfg(feature = "clouds")]
pub(crate) mod noise;

#[cfg(test)]
mod tests;

/// The world's radius under the band, in meters: the Earth's, so the band meets the horizon as a
/// real sky's clouds do, and the air's, whose sunlight lights them.
pub const WORLD_RADIUS: f32 = crate::air::WORLD_RADIUS;

/// Where a camera's clouds keep the 3D texture their billows are made of, among their choices.
pub const SHAPE_CHOICE: &str = "shape_texture";

/// Where a camera's clouds keep the 3D texture that erodes their edges, among their choices.
pub const DETAIL_CHOICE: &str = "detail_texture";

/// Where a camera's clouds keep the flat texture that says where they gather, among their choices.
pub const WEATHER_CHOICE: &str = "weather_texture";

/// The most meters a band may reach above the world's zero: past it, a band would sit above
/// where a sky is drawn from in any game.
pub const MOST_ALTITUDE: f32 = 100_000.0;

/// How many pixels and steps a camera's clouds are drawn with: how much they cost.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum CloudQuality {
    /// A sixteenth of the pixels, a quarter of them each frame in turn, few steps: for phones.
    Low = 0,
    /// A quarter of the pixels.
    #[default]
    Medium = 1,
    /// A quarter of the pixels, twice the steps.
    High = 2,
}

impl CloudQuality {
    /// How many of the camera's pixels across, and down, each pixel of the march stands for.
    pub fn reduction(self) -> u32 {
        match self {
            Self::Low => 4,
            Self::Medium | Self::High => 2,
        }
    }

    /// How many texels across, and down, the march works out one of each frame, in turn: on Low
    /// one of each two by two, as a phone reads the noise too slowly to march every texel each
    /// frame; the others are gathered from the frames before.
    pub fn interleave(self) -> u32 {
        match self {
            Self::Low => 2,
            Self::Medium | Self::High => 1,
        }
    }

    /// How many steps each ray takes through the band, and how many toward the sun from each.
    pub fn steps(self) -> (u32, u32) {
        match self {
            Self::Low => (32, 3),
            Self::Medium => (48, 4),
            Self::High => (96, 6),
        }
    }

    /// How many texels across and down the clouds' shadow is worked out at, and how many steps
    /// each takes through the band toward the sun.
    pub fn shadow(self) -> (u32, u32) {
        match self {
            Self::Low => (256, 12),
            Self::Medium => (512, 24),
            Self::High => (512, 32),
        }
    }

    /// The quality a number from C# names; none for a number that names none.
    pub fn from_number(number: u32) -> Option<Self> {
        match number {
            0 => Some(Self::Low),
            1 => Some(Self::Medium),
            2 => Some(Self::High),
            _ => None,
        }
    }
}

/// Clouds drawn in the sky of the 3D camera it is on; see the module's notes.
#[derive(Component, Reflect, Debug, Clone, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct Clouds {
    /// How much of the sky is cloud, from 0 (clear) to 1 (overcast).
    #[reflect(@Range(0.0, 1.0))]
    #[reflect(@Tooltip("How much of the sky is cloud: 0 clear, 1 overcast."))]
    pub coverage: f32,
    /// How thick each cloud is: 1 as thick as a fair-weather cloud, higher hiding more of what is
    /// behind it.
    #[reflect(@Tooltip("How thick each cloud is: 1 a fair-weather cloud, higher hides more of what is behind it."))]
    pub density: f32,
    /// What the clouds are like, from 0 (flat sheets) to 1 (towering heaps).
    #[reflect(@Range(0.0, 1.0))]
    #[reflect(@Tooltip("What the clouds are like: 0 flat sheets, 1 towering heaps."))]
    pub cloud_type: f32,
    /// The band's bottom, in meters above the world's zero.
    #[reflect(@Tooltip("The bottom of the band of clouds, in meters above the world's zero."))]
    pub bottom: f32,
    /// The band's top, in meters above the world's zero.
    #[reflect(@Tooltip("The top of the band of clouds, in meters above the world's zero."))]
    pub top: f32,
    /// Where the wind blows the clouds, in meters a second along the world's X and Z.
    #[reflect(@Tooltip("Where the wind blows the clouds, in meters a second along X and Z."))]
    pub wind: Vec2,
    /// How large the billows are, in meters: how far the shape noise reaches before it repeats.
    #[reflect(@Tooltip("How large the billows are, in meters before the shape noise repeats."))]
    pub shape_size: f32,
    /// How large the eroded edges are, in meters: how far the detail noise reaches before it
    /// repeats.
    #[reflect(@Tooltip("How large the frayed edges are, in meters before the detail noise repeats."))]
    pub detail_size: f32,
    /// How much the detail noise eats into the edges, from 0 to 1.
    #[reflect(@Range(0.0, 1.0))]
    #[reflect(@Tooltip("How much the detail noise frays the edges: 0 smooth, 1 frayed."))]
    pub erosion: f32,
    /// How far the weather reaches before it repeats, in meters: where clouds gather and where the
    /// sky is clear.
    #[reflect(@Tooltip("How far the weather reaches before it repeats, in meters: where clouds gather and where the sky is clear."))]
    pub weather_size: f32,
    /// The clouds' color, sRGB, which the light they scatter is tinted by.
    #[reflect(@Tooltip("The clouds' color, tinting the light they scatter."))]
    #[reflect(@ColorUsage(false, false))]
    pub color: Color,
    /// How brightly their edges glow looking toward the sun, from 0 to 1.
    #[reflect(@Range(0.0, 1.0))]
    #[reflect(@Tooltip("How brightly their edges glow looking toward the sun."))]
    pub silver_lining: f32,
    /// How dark their shadows on the ground are, from 0 (none) to 1 (as dark as the cloud above
    /// is thick).
    #[reflect(@Range(0.0, 1.0))]
    #[reflect(@Tooltip("How dark their shadows on the ground are: 0 none, 1 as dark as the cloud above is thick."))]
    pub shadow_strength: f32,
    /// How far away the clouds have thinned out into the sky behind them, in meters: no farther
    /// are they drawn.
    #[reflect(@Tooltip("How far away the clouds have thinned out into the sky, in meters."))]
    pub fade_distance: f32,
    /// How many pixels and steps they are drawn with.
    #[reflect(@Tooltip("Low: a sixteenth of the pixels, for phones. Medium: a quarter. High: a quarter, twice the steps."))]
    pub quality: CloudQuality,
    /// A 3D texture of the game's own the billows are made of, its red read; the engine's
    /// Perlin-Worley noise where it is none. Kept by the world as one of its choices.
    pub shape_texture: Handle<Image>,
    /// A 3D texture of the game's own that erodes the edges, its red read; the engine's Worley
    /// noise where it is none. Kept by the world as one of its choices.
    pub detail_texture: Handle<Image>,
    /// A flat texture of the game's own whose red says where clouds gather, times Coverage; a
    /// broad slice of the shape noise where it is none. Kept by the world as one of its choices.
    pub weather_texture: Handle<Image>,
}

impl Default for Clouds {
    fn default() -> Self {
        Self {
            coverage: 0.45,
            density: 1.0,
            cloud_type: 0.75,
            bottom: 1500.0,
            top: 4000.0,
            wind: Vec2::new(8.0, 3.0),
            shape_size: 9000.0,
            detail_size: 700.0,
            erosion: 0.45,
            weather_size: 40000.0,
            color: Color::WHITE,
            silver_lining: 0.6,
            shadow_strength: 0.6,
            fade_distance: 40000.0,
            quality: CloudQuality::Medium,
            shape_texture: Handle::default(),
            detail_texture: Handle::default(),
            weather_texture: Handle::default(),
        }
    }
}

/// A camera's clouds as a game gives them: [`Clouds`]' numbers, their color sRGB. `#[repr(C)]`,
/// 72 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct CameraClouds {
    /// How much of the sky is cloud, from 0 to 1.
    pub coverage: f32,
    /// How thick each cloud is.
    pub density: f32,
    /// From 0 (flat sheets) to 1 (towering heaps).
    pub cloud_type: f32,
    /// The band's bottom, in meters.
    pub bottom: f32,
    /// The band's top, in meters.
    pub top: f32,
    /// The wind, in meters a second along X and Z.
    pub wind: [f32; 2],
    /// How large the billows are, in meters.
    pub shape_size: f32,
    /// How large the eroded edges are, in meters.
    pub detail_size: f32,
    /// How much the detail noise eats into the edges, from 0 to 1.
    pub erosion: f32,
    /// How far the weather reaches before it repeats, in meters.
    pub weather_size: f32,
    /// The clouds' color, sRGB.
    pub color: [f32; 3],
    /// How brightly their edges glow toward the sun, from 0 to 1.
    pub silver_lining: f32,
    /// How dark their shadows on the ground are, from 0 to 1.
    pub shadow_strength: f32,
    /// How far away they have thinned out into the sky, in meters.
    pub fade_distance: f32,
    /// How many pixels and steps they are drawn with: 0 Low, 1 Medium, 2 High.
    pub quality: u32,
}

/// Gives a camera the clouds `clouds` says, keeping the textures it has, or takes its clouds away
/// for none; nothing is written where it has those clouds already, so a game may ask every frame.
///
/// # Errors
///
/// [`AbyssError::InvalidClouds`] for an entity that is no camera, a number that is not one, a
/// share outside 0 to 1, a density, size or fade distance that is not above zero, a top not above
/// the bottom, a band below the world's zero or above [`MOST_ALTITUDE`], or a quality that names
/// none.
pub fn set_clouds(
    world: &mut World,
    camera: Entity,
    clouds: Option<&CameraClouds>,
) -> AbyssResult<()> {
    if crate::render::projection_of(world, camera).is_err() {
        return Err(AbyssError::InvalidClouds(format!("entity {} is no camera", camera.to_bits())));
    }

    let Some(clouds) = clouds else {
        world.entity_mut(camera).remove::<Clouds>();
        return Ok(());
    };
    let quality = checked(clouds)?;

    let mut entity = world.entity_mut(camera);
    match entity.get_mut::<Clouds>() {
        Some(now) if clouds_as(&now) == *clouds => {}
        Some(mut now) => {
            let kept = now.clone();
            *now = Clouds {
                shape_texture: kept.shape_texture,
                detail_texture: kept.detail_texture,
                weather_texture: kept.weather_texture,
                ..clouds_from(clouds, quality)
            };
        }
        None => {
            entity.insert(clouds_from(clouds, quality));
        }
    }
    Ok(())
}

/// The clouds a camera has, as [`set_clouds`] takes them; none where it has none.
///
/// # Errors
///
/// [`AbyssError::InvalidClouds`] for an entity that is no camera.
pub fn clouds_of(world: &World, camera: Entity) -> AbyssResult<Option<CameraClouds>> {
    if crate::render::projection_of(world, camera).is_err() {
        return Err(AbyssError::InvalidClouds(format!("entity {} is no camera", camera.to_bits())));
    }
    Ok(world.get::<Clouds>(camera).map(clouds_as))
}

/// `clouds`' quality, where every number of them is one a band can be drawn with.
fn checked(clouds: &CameraClouds) -> AbyssResult<CloudQuality> {
    let numbers = [
        clouds.coverage,
        clouds.density,
        clouds.cloud_type,
        clouds.bottom,
        clouds.top,
        clouds.shape_size,
        clouds.detail_size,
        clouds.erosion,
        clouds.weather_size,
        clouds.silver_lining,
        clouds.shadow_strength,
        clouds.fade_distance,
    ];
    if !numbers.iter().chain(&clouds.wind).chain(&clouds.color).all(|number| number.is_finite()) {
        return Err(AbyssError::InvalidClouds("a number that is not one".into()));
    }
    for (name, share) in [
        ("coverage", clouds.coverage),
        ("cloud type", clouds.cloud_type),
        ("erosion", clouds.erosion),
        ("silver lining", clouds.silver_lining),
        ("shadow strength", clouds.shadow_strength),
    ] {
        if !(0.0..=1.0).contains(&share) {
            return Err(AbyssError::InvalidClouds(format!(
                "a {name} of {share}, where it is from 0 to 1"
            )));
        }
    }
    for (name, size) in [
        ("density", clouds.density),
        ("shape size", clouds.shape_size),
        ("detail size", clouds.detail_size),
        ("weather size", clouds.weather_size),
        ("fade distance", clouds.fade_distance),
    ] {
        if size <= 0.0 {
            return Err(AbyssError::InvalidClouds(format!(
                "a {name} of {size}, where it is above 0"
            )));
        }
    }
    if clouds.bottom < 0.0 || clouds.top > MOST_ALTITUDE {
        return Err(AbyssError::InvalidClouds(format!(
            "a band from {} to {} meters, where it lies from 0 to {MOST_ALTITUDE}",
            clouds.bottom, clouds.top
        )));
    }
    if clouds.top <= clouds.bottom {
        return Err(AbyssError::InvalidClouds(format!(
            "a top at {} meters, not above the bottom at {}",
            clouds.top, clouds.bottom
        )));
    }
    CloudQuality::from_number(clouds.quality).ok_or_else(|| {
        AbyssError::InvalidClouds(format!(
            "a quality of {}, where 0, 1 and 2 name one",
            clouds.quality
        ))
    })
}

/// The engine's clouds as `clouds` says, with no textures of their own.
fn clouds_from(clouds: &CameraClouds, quality: CloudQuality) -> Clouds {
    let [r, g, b] = clouds.color;
    Clouds {
        coverage: clouds.coverage,
        density: clouds.density,
        cloud_type: clouds.cloud_type,
        bottom: clouds.bottom,
        top: clouds.top,
        wind: Vec2::from(clouds.wind),
        shape_size: clouds.shape_size,
        detail_size: clouds.detail_size,
        erosion: clouds.erosion,
        weather_size: clouds.weather_size,
        color: Color::srgb(r, g, b),
        silver_lining: clouds.silver_lining,
        shadow_strength: clouds.shadow_strength,
        fade_distance: clouds.fade_distance,
        quality,
        ..Clouds::default()
    }
}

/// The engine's clouds as the numbers a game gives them.
fn clouds_as(clouds: &Clouds) -> CameraClouds {
    let [r, g, b, _] = clouds.color.to_srgba().to_f32_array();
    CameraClouds {
        coverage: clouds.coverage,
        density: clouds.density,
        cloud_type: clouds.cloud_type,
        bottom: clouds.bottom,
        top: clouds.top,
        wind: clouds.wind.to_array(),
        shape_size: clouds.shape_size,
        detail_size: clouds.detail_size,
        erosion: clouds.erosion,
        weather_size: clouds.weather_size,
        color: [r, g, b],
        silver_lining: clouds.silver_lining,
        shadow_strength: clouds.shadow_strength,
        fade_distance: clouds.fade_distance,
        quality: clouds.quality as u32,
    }
}

/// How much light each meter of a fair-weather cloud takes from a ray at a Density of 1: about a
/// twenty-fifth, so a cloud a few hundred meters deep hides what is behind it.
pub const EXTINCTION: f32 = 0.04;

/// The light around a camera's clouds: the color over their tops and the color under their bases,
/// linear, as the sky is drawn.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Around {
    /// Over their tops.
    pub top: LinearRgba,
    /// Under their bases.
    pub bottom: LinearRgba,
}

impl Default for Around {
    /// A clear day's: the default Sky's top and horizon.
    fn default() -> Self {
        let sky = crate::sky::Sky::default();
        Self { top: LinearRgba::from(sky.top), bottom: LinearRgba::from(sky.horizon) }
    }
}

/// The numbers a camera's clouds give their shaders that come from the main world: their band,
/// shape, wind and light. What the render world adds each frame - the march's size, the frame's
/// number, last frame's clip space - is set there ([`draw`]).
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Worked {
    /// The bottom and top above the world's zero, the world's radius, the fade distance.
    pub band: Vec4,
    /// Coverage, extinction per meter, cloud type, erosion.
    pub shape: Vec4,
    /// One over the shape's, detail's and weather's sizes; w is set in the render world, 1 where a
    /// weather texture is bound.
    pub scale: Vec4,
    /// How far the wind has moved the shape noise, in its own repeats.
    pub shape_offset: Vec4,
    /// How far the wind has moved the detail noise, in its own repeats.
    pub detail_offset: Vec4,
    /// How far the wind has moved the weather, in its own repeats, in x and y.
    pub weather_offset: Vec4,
    /// Toward the sun; w 1 where there is one.
    pub toward: Vec4,
    /// The sun's color times its illuminance, linear: the shader multiplies the exposure in; w how
    /// far from its middle its disk reaches, in radians, where its light goes through the air,
    /// which the shader takes at each point it lights, and 0 where it does not.
    pub sun: Vec4,
    /// The light over the tops.
    pub ambient_top: Vec4,
    /// The light under the bases.
    pub ambient_bottom: Vec4,
    /// The color, linear, and the silver lining.
    pub color: Vec4,
    /// Steps along a ray, steps toward the sun.
    pub steps: (u32, u32),
    /// How dark the shadows on the ground are, and the texels across and steps toward the sun
    /// they are worked out with.
    pub shadow: (f32, u32, u32),
}

/// How far the wind has carried something it moves at `speed` meters a second along X and Z, in
/// `seconds`, in repeats of `size` meters: kept within one repeat, worked out in f64 so a game
/// running for days keeps every meter.
pub fn drifted(speed: Vec2, seconds: f64, size: f32) -> Vec2 {
    let along =
        |speed: f32| ((f64::from(speed) * seconds) / f64::from(size)).rem_euclid(1.0) as f32;
    Vec2::new(along(speed.x), along(speed.y))
}

/// What `clouds` give their shaders at `seconds` into the game, lit by `sun` - toward it, its
/// color times its illuminance, and how far from its middle its disk reaches where its light goes
/// through the air - and by `around`.
pub fn worked(
    clouds: &Clouds,
    seconds: f64,
    sun: Option<(Vec3, LinearRgba, Option<f32>)>,
    around: Around,
) -> Worked {
    let linear = |color: LinearRgba| color.to_vec4().truncate().extend(1.0);
    // The shapes change as they drift: the shape noise also rises a little, the detail noise
    // moves half again as fast as the wind and rises faster.
    let shape = drifted(clouds.wind, seconds, clouds.shape_size);
    let rise = |speed: f32, size: f32| {
        ((f64::from(speed) * seconds) / f64::from(size)).rem_euclid(1.0) as f32
    };
    let detail = drifted(clouds.wind * 1.5, seconds, clouds.detail_size);
    let weather = drifted(clouds.wind, seconds, clouds.weather_size);
    let (toward, light) = match sun {
        Some((toward, light, radius)) => (
            toward.normalize_or_zero().extend(1.0),
            linear(light).truncate().extend(radius.unwrap_or(0.0)),
        ),
        None => (Vec4::new(0.0, 1.0, 0.0, 0.0), Vec4::ZERO),
    };
    Worked {
        band: Vec4::new(clouds.bottom, clouds.top, WORLD_RADIUS, clouds.fade_distance),
        shape: Vec4::new(
            clouds.coverage,
            clouds.density * EXTINCTION,
            clouds.cloud_type,
            clouds.erosion,
        ),
        scale: Vec4::new(
            clouds.shape_size.recip(),
            clouds.detail_size.recip(),
            clouds.weather_size.recip(),
            0.0,
        ),
        shape_offset: Vec4::new(shape.x, rise(0.4, clouds.shape_size), shape.y, 0.0),
        detail_offset: Vec4::new(detail.x, rise(2.0, clouds.detail_size), detail.y, 0.0),
        weather_offset: Vec4::new(weather.x, weather.y, 0.0, 0.0),
        toward,
        sun: light,
        ambient_top: linear(around.top),
        ambient_bottom: linear(around.bottom),
        color: LinearRgba::from(clouds.color).to_vec4().truncate().extend(clouds.silver_lining),
        steps: clouds.quality.steps(),
        shadow: {
            let (side, steps) = clouds.quality.shadow();
            (clouds.shadow_strength, side, steps)
        },
    }
}

/// Which of `lights`, as the air leaves each at the clouds' height, is their sun: the brightest
/// there, by its light's luminance, so a sun gone down gives way to a moon still up. Toward it, its
/// color times its illuminance, and how far from its middle its disk reaches, in radians, where its
/// light goes through the air.
pub fn sun_of(
    lights: impl IntoIterator<Item = crate::sky::Glowing>,
) -> Option<(Vec3, LinearRgba, Option<f32>)> {
    lights.into_iter().max_by(|a, b| a.lit().luminance().total_cmp(&b.lit().luminance())).map(
        |glowing| {
            let radius = glowing.sun.filter(|sun| sun.through_the_air).map(|sun| {
                // No narrower than the real sun, so the shader tells it from none.
                crate::sun::disk_radius(&sun).max(crate::air::SUN_RADIUS)
            });
            (glowing.toward, glowing.light, radius)
        },
    )
}

/// Whether `component` is [`Clouds`].
pub(crate) fn is_clouds(world: &World, component: ComponentId) -> bool {
    crate::component::is_component::<Clouds>(world, component)
}

/// The texture of `clouds` the choice at `path` stands for; none for a path that names none.
fn slot<'a>(clouds: &'a Clouds, path: &str) -> Option<&'a Handle<Image>> {
    match path {
        SHAPE_CHOICE => Some(&clouds.shape_texture),
        DETAIL_CHOICE => Some(&clouds.detail_texture),
        WEATHER_CHOICE => Some(&clouds.weather_texture),
        _ => None,
    }
}

/// Whether two entities' clouds name the same texture at `path`, or neither has clouds
/// (`crate::implied`).
pub(crate) fn same_texture(world: &World, entity: Entity, other: Entity, path: &str) -> bool {
    let held = |entity| world.get::<Clouds>(entity).and_then(|clouds| slot(clouds, path));
    held(entity) == held(other)
}

/// The texture at `path` of a camera's clouds as a scene keeps it: `null` for none, and a file as a
/// sprite's image is written, by its path and its identity. None for an entity with no clouds, a
/// path that names no texture of theirs, and a texture the engine did not read from a file.
pub(crate) fn texture_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
    path: &str,
) -> Option<String> {
    let clouds = world.get_entity(entity).ok()?.get::<Clouds>()?;
    crate::sprite::image_written(registry, slot(clouds, path)?, &Handle::default())
        .map(|written| written.to_string())
}

/// Gives a camera's clouds the texture at `path` that `json` names, as [`texture_choice`] writes
/// one: the shape's and the detail's read as the 3D textures they are imported as, the weather's
/// as a flat one.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no file that way, or one of the engine's shapes;
/// and what loading the file refuses.
pub(crate) fn choose_texture(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    path: &str,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| AbyssError::InvalidChoice(format!("a Clouds' {path} {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let texture = match &value {
        serde_json::Value::Null => Handle::default(),
        serde_json::Value::Object(named) if !named.contains_key("shape") => {
            let known = named
                .get("guid")
                .and_then(serde_json::Value::as_str)
                .and_then(crate::asset::index::FileId::parse)
                .and_then(|id| registry.asset_index().path_of(id).map(str::to_owned));
            let file = known
                .or_else(|| {
                    named.get("image").and_then(serde_json::Value::as_str).map(str::to_owned)
                })
                .ok_or_else(|| invalid("names no file"))?;
            let id = if path == WEATHER_CHOICE {
                registry.load_image(world, &file)?
            } else {
                registry.load_volume(world, &file)?
            };
            registry.image(id)?
        }
        _ => return Err(invalid("is neither none nor a file: it is a texture's")),
    };

    let mut entity = world.get_entity_mut(entity).map_err(|_| invalid("is on no entity"))?;
    let mut clouds = entity.get_mut::<Clouds>().ok_or_else(|| invalid("is on no Clouds"))?;
    if slot(&clouds, path).ok_or_else(|| invalid("names no texture of theirs"))? != &texture {
        let clouds = clouds.as_mut();
        match path {
            SHAPE_CHOICE => clouds.shape_texture = texture,
            DETAIL_CHOICE => clouds.detail_texture = texture,
            _ => clouds.weather_texture = texture,
        }
    }
    Ok(())
}

/// Installs what draws clouds; see the module's notes. The renderer's, and after it.
#[cfg(feature = "clouds")]
pub(crate) fn install_rendering(app: &mut bevy_app::App) {
    draw::install(app);
}
