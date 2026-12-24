//! A directional light seen in the sky as the sun: [`Sun`] on a `DirectionalLight` draws a disk
//! where its light comes from, in the sky of every 3D camera with a [`crate::sky::Sky`] that sees
//! the light.
//!
//! # The disk
//!
//! The Sky's pass draws it (`crate::sky`), so it shows only where nothing was drawn: hills and
//! buildings hide it, and clouds and volumetric fog, drawn after the sky, cover it as much as they
//! hide what is behind them. A camera with a Skybox and no Sky draws none, as a skybox's picture
//! holds its own sun. Up to [`crate::sky::LIGHTS`] lights glow in a sky, and each of those that is
//! a sun has its disk.
//!
//! Its light is the light's color times its illuminance times the camera's exposure, as the Sky's
//! glow toward the light is, times Disk Brightness: far brighter than the sky's colors, white once
//! mapped. It is kept below the largest half float, which an HDR camera's target holds, however
//! bright it is asked to be. It darkens toward its rim as the real sun's does, by the Eddington
//! approximation, `(2 + 3 cos)/5` of the middle's light where the sun's surface is seen at that
//! angle, and its edge is smoothed over a pixel.
//!
//! # The glare
//!
//! A disk alone is a dot a few pixels across: the real sun is half a degree wide. What shows it is
//! the sun is the glare an eye or a lens sees around it, and Bevy's Bloom barely makes one for a
//! spot this small, as its first downsample weighs each pixel by one over one plus its brightness
//! (bevy_post_process 0.20.1, `src/bloom/bloom.wesl:40-44`, `:113-131`). So the disk brings its
//! own, drawn with it: a bright falloff from its rim over a third of a degree and a faint one over
//! degrees, times Glare. It grows with the disk's light more slowly than the light does and stops
//! growing toward ten times white, as a scene's exposure and its light's illuminance differ by far
//! more than its look should: a disk as bright as most scenes make it glares alike, a dim one
//! hardly.

use bevy_ecs::prelude::*;
use bevy_light::DirectionalLight;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use crate::error::{AbyssError, AbyssResult};
use crate::hint::Tooltip;

/// How wide the real sun is across, seen from the Earth, in degrees.
pub const REAL_DISK_SIZE: f32 = 0.53;

/// The widest a disk may be across, in degrees.
pub const WIDEST_DISK: f32 = 90.0;

/// A directional light seen in the sky as the sun; see the module's notes.
#[derive(Component, Reflect, Debug, Clone, Copy, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct Sun {
    /// How wide the disk is across, in degrees: the real sun's [`REAL_DISK_SIZE`] at first.
    #[reflect(@Tooltip("How wide the disk is across, in degrees: the real sun is 0.53."))]
    pub disk_size: f32,
    /// How bright the disk is, times the light's color and illuminance as the camera's exposure
    /// sees them; 0 draws none.
    #[reflect(@Tooltip("How bright the disk is, times the light's own brightness: 0 draws no disk."))]
    pub disk_brightness: f32,
    /// How bright the glare around the disk is, times the disk's light; 0 draws none.
    #[reflect(@Tooltip("How bright the glare around the disk is: 0 draws none."))]
    pub glare: f32,
}

impl Default for Sun {
    fn default() -> Self {
        Self { disk_size: REAL_DISK_SIZE, disk_brightness: 1.0, glare: 1.0 }
    }
}

impl From<&LightSun> for Sun {
    fn from(sun: &LightSun) -> Self {
        Self { disk_size: sun.disk_size, disk_brightness: sun.disk_brightness, glare: sun.glare }
    }
}

impl From<&Sun> for LightSun {
    fn from(sun: &Sun) -> Self {
        Self { disk_size: sun.disk_size, disk_brightness: sun.disk_brightness, glare: sun.glare }
    }
}

/// A sun as a game gives one: [`Sun`]'s numbers. `#[repr(C)]`, 12 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct LightSun {
    /// How wide the disk is across, in degrees.
    pub disk_size: f32,
    /// How bright the disk is, times the light's own brightness.
    pub disk_brightness: f32,
    /// How bright the glare around the disk is, times the disk's light.
    pub glare: f32,
}

/// Makes directional light `light` the sun `sun` says, or no sun for none; nothing is written
/// where it is so already, so a game may ask every frame.
///
/// # Errors
///
/// [`AbyssError::InvalidLight`] for an entity that is no directional light, a disk not wider than
/// nothing or wider than [`WIDEST_DISK`] degrees, a brightness or a glare less than nothing, or a
/// number that is not one.
pub fn set_sun(world: &mut World, light: Entity, sun: Option<&LightSun>) -> AbyssResult<()> {
    if world.get::<DirectionalLight>(light).is_none() {
        return Err(no_directional_light(light));
    }

    let Some(sun) = sun else {
        world.entity_mut(light).remove::<Sun>();
        return Ok(());
    };

    if ![sun.disk_size, sun.disk_brightness, sun.glare].iter().all(|n| n.is_finite()) {
        return Err(AbyssError::InvalidLight("a number that is not one".into()));
    }
    if sun.disk_size <= 0.0 || sun.disk_size > WIDEST_DISK {
        return Err(AbyssError::InvalidLight(format!(
            "a sun's disk of {} degrees across, where it is wider than nothing and at most {}",
            sun.disk_size, WIDEST_DISK
        )));
    }
    if sun.disk_brightness < 0.0 {
        return Err(AbyssError::InvalidLight(format!(
            "a disk is no less bright than nothing, not {}",
            sun.disk_brightness
        )));
    }
    if sun.glare < 0.0 {
        return Err(AbyssError::InvalidLight(format!(
            "a disk glares no less than nothing, not {}",
            sun.glare
        )));
    }

    let wanted = Sun::from(sun);
    let mut entity = world.entity_mut(light);
    match entity.get_mut::<Sun>() {
        Some(now) if *now == wanted => {}
        Some(mut now) => *now = wanted,
        None => {
            entity.insert(wanted);
        }
    }
    Ok(())
}

/// The sun directional light `light` is, as [`set_sun`] takes it; none where it is no sun.
///
/// # Errors
///
/// [`AbyssError::InvalidLight`] for an entity that is no directional light.
pub fn sun_of(world: &World, light: Entity) -> AbyssResult<Option<LightSun>> {
    if world.get::<DirectionalLight>(light).is_none() {
        return Err(no_directional_light(light));
    }

    Ok(world.get::<Sun>(light).map(LightSun::from))
}

fn no_directional_light(entity: Entity) -> AbyssError {
    AbyssError::InvalidLight(format!(
        "entity {} is no directional light, which alone is a sun",
        entity.to_bits()
    ))
}

#[cfg(test)]
mod tests;
