//! A directional light seen in the sky as the moon: [`Moon`] on a `DirectionalLight` draws a disk
//! where its light comes from, lit as the brightest sun lights it, in the sky of every 3D camera
//! with a [`crate::sky::Sky`] that sees the light.
//!
//! # The disk
//!
//! The Sky's pass draws it as it draws a sun's ([`crate::sun`]): hills and buildings hide it, and
//! clouds cover it. Its lit part is its Color times its Disk Brightness, drawn as the sky's colors
//! are, not by the camera's exposure: the moon's light is a few millionths of the sun's, and a
//! camera exposed for the day would show none of it. The light's own Color lights the scene alone,
//! so a white moon may light the night blue. It adds to the sky as much of its light as it is
//! brighter than the sky behind it, its color kept whole, so by day it shows pale against the
//! blue, at night bright on the dark. Its surface, darker seas and craters among mottled highlands,
//! is made in the shader from noise fixed to the light, turning as it turns, the craters' slopes
//! lit toward the sun and shaded away from it, most along the line between light and dark. The
//! finer of it fades where the disk is too few pixels across to show it. Its dark part sends no
//! light, so it shows the sky behind it and hides the stars there: any glow of its own, however
//! faint, would show the whole disk pale on a night sky darker still.
//!
//! # The phase
//!
//! The sun, the brightest Sun shown ([`crate::sky::lights`]), lights it, under the horizon as over
//! it: a moon opposite the sun is full, one beside it new, and between the two its lit part is what
//! the sun lights of a ball, the line between light and dark softened a little. With no sun it is
//! full. Every camera's sky draws it lit by that sun, and the scene is lit by its light times how
//! much of it that sun lights ([`phase`]), so its Illuminance is the full moon's.
//!
//! # Through the air
//!
//! A moon going Through the Air reddens and dims near the horizon and is gone below it, as a sun
//! does, its light and each point of its disk as [`crate::air`] works out; it tints neither the
//! sky's colors nor the fog, which keep the night's. A light that is a [`Sun`] is no moon: a game
//! makes a light one or the other.

use bevy_color::{Color, ColorToComponents};
use bevy_ecs::prelude::*;
use bevy_light::DirectionalLight;
use bevy_math::Vec3;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use crate::error::{AbyssError, AbyssResult};
use crate::hint::{ColorUsage, Tooltip};
use crate::sun::{Sun, WIDEST_DISK};

/// How wide the real moon is across, seen from the Earth, in degrees.
pub const REAL_MOON_SIZE: f32 = 0.52;

/// A directional light seen in the sky as the moon; see the module's notes.
#[derive(Component, Reflect, Debug, Clone, Copy, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct Moon {
    /// How wide the disk is across, in degrees: the real moon's [`REAL_MOON_SIZE`] at first.
    #[reflect(@Tooltip("How wide the disk is across, in degrees: the real moon is 0.52."))]
    pub disk_size: f32,
    /// How bright the disk's lit part is, times its [`Self::color`], as the sky's colors are
    /// drawn; 0 draws none.
    #[reflect(@Tooltip("How bright the disk's lit part is, in its Color: 0 draws no disk."))]
    pub disk_brightness: f32,
    /// The disk's color, white at first; the light's own Color lights the scene, not the disk.
    #[reflect(@Tooltip("The disk's color. The light's Color lights the scene, not the disk."))]
    #[reflect(@ColorUsage(false, false))]
    pub color: Color,
    /// Whether its light reddens and dims as it nears the horizon and is gone below it, its Color
    /// and Illuminance being the moon straight overhead; see the module's notes.
    #[reflect(@Tooltip("Whether its light reddens near the horizon and is gone below it."))]
    pub through_the_air: bool,
}

impl Default for Moon {
    fn default() -> Self {
        Self {
            disk_size: REAL_MOON_SIZE,
            disk_brightness: 2.0,
            // sRGB, as a game gives it: Bevy's `Color::WHITE` is linear, read back a hair under 1.
            color: Color::srgb(1.0, 1.0, 1.0),
            through_the_air: true,
        }
    }
}

/// A moon as a game gives one: [`Moon`]'s numbers, its color sRGB. `#[repr(C)]`, 28 bytes,
/// mirrored in C#: `through_the_air` a byte, and three left after it, in both.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct LightMoon {
    /// How wide the disk is across, in degrees.
    pub disk_size: f32,
    /// How bright the disk's lit part is, times its color.
    pub disk_brightness: f32,
    /// The disk's color, sRGB, alpha last.
    pub color: [f32; 4],
    /// Whether its light goes through the air: 1, or 0; any other number is taken as 1.
    pub through_the_air: u8,
}

/// Makes directional light `light` the moon `moon` says, or no moon for none; nothing is written
/// where it is so already, so a game may ask every frame.
///
/// # Errors
///
/// [`AbyssError::InvalidLight`] for an entity that is no directional light, a light that is a
/// [`Sun`], a disk not wider than nothing or wider than [`WIDEST_DISK`] degrees, a brightness less
/// than nothing, or a number that is not one.
pub fn set_moon(world: &mut World, light: Entity, moon: Option<&LightMoon>) -> AbyssResult<()> {
    if world.get::<DirectionalLight>(light).is_none() {
        return Err(no_directional_light(light));
    }

    let Some(moon) = moon else {
        world.entity_mut(light).remove::<Moon>();
        return Ok(());
    };

    if world.get::<Sun>(light).is_some() {
        return Err(AbyssError::InvalidLight(format!(
            "entity {} is a sun, which is no moon too",
            light.to_bits()
        )));
    }
    if ![moon.disk_size, moon.disk_brightness].iter().chain(&moon.color).all(|n| n.is_finite()) {
        return Err(AbyssError::InvalidLight("a number that is not one".into()));
    }
    if moon.disk_size <= 0.0 || moon.disk_size > WIDEST_DISK {
        return Err(AbyssError::InvalidLight(format!(
            "a moon's disk of {} degrees across, where it is wider than nothing and at most {}",
            moon.disk_size, WIDEST_DISK
        )));
    }
    if moon.disk_brightness < 0.0 {
        return Err(AbyssError::InvalidLight(format!(
            "a disk is no less bright than nothing, not {}",
            moon.disk_brightness
        )));
    }

    let asked = LightMoon { through_the_air: u8::from(moon.through_the_air != 0), ..*moon };
    let [r, g, b, a] = moon.color;
    let wanted = Moon {
        disk_size: moon.disk_size,
        disk_brightness: moon.disk_brightness,
        color: Color::srgba(r, g, b, a),
        through_the_air: moon.through_the_air != 0,
    };
    let mut entity = world.entity_mut(light);
    match entity.get_mut::<Moon>() {
        Some(now) if moon_as(&now) == asked => {}
        Some(mut now) => *now = wanted,
        None => {
            entity.insert(wanted);
        }
    }
    Ok(())
}

/// The moon directional light `light` is, as [`set_moon`] takes it; none where it is no moon.
///
/// # Errors
///
/// [`AbyssError::InvalidLight`] for an entity that is no directional light.
pub fn moon_of(world: &World, light: Entity) -> AbyssResult<Option<LightMoon>> {
    if world.get::<DirectionalLight>(light).is_none() {
        return Err(no_directional_light(light));
    }

    Ok(world.get::<Moon>(light).map(moon_as))
}

// A moon of the engine's as the numbers a game gives one.
fn moon_as(moon: &Moon) -> LightMoon {
    LightMoon {
        disk_size: moon.disk_size,
        disk_brightness: moon.disk_brightness,
        color: moon.color.to_srgba().to_f32_array(),
        through_the_air: u8::from(moon.through_the_air),
    }
}

fn no_directional_light(entity: Entity) -> AbyssError {
    AbyssError::InvalidLight(format!(
        "entity {} is no directional light, which alone is a moon",
        entity.to_bits()
    ))
}

/// How far from its middle a moon's disk reaches, in radians: half its Disk Size, kept within what
/// a game may ask for, as the Inspector may type anything.
pub fn disk_radius(moon: &Moon) -> f32 {
    (moon.disk_size.clamp(0.0, WIDEST_DISK) * 0.5).to_radians()
}

/// How much of a moon `toward` it a sun `sun` toward it lights, 0 new to 1 full: half of one less
/// the cosine between the two ways, the share of a ball's face lit from there. Full with no sun.
pub fn phase(toward: Vec3, sun: Option<Vec3>) -> f32 {
    sun.map_or(1.0, |sun| {
        let between = toward.normalize_or(Vec3::Y).dot(sun.normalize_or(Vec3::NEG_Y));
        ((1.0 - between) * 0.5).clamp(0.0, 1.0)
    })
}

/// How a moon's light is tinted where it lights the scene, its light coming `toward` it from
/// there: times how much of it the sun toward `sun` lights ([`phase`]), and through the air at the
/// ground where it goes through the air.
pub fn scene_tint(moon: &Moon, toward: Vec3, sun: Option<Vec3>) -> Vec3 {
    let lit = phase(toward, sun);
    if moon.through_the_air {
        crate::air::sunlight(0.0, toward.normalize_or(Vec3::Y).y, disk_radius(moon)) * lit
    } else {
        Vec3::splat(lit)
    }
}

#[cfg(test)]
mod tests;
