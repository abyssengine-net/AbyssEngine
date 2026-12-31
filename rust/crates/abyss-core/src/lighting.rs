//! A scene's lights as a game changes them while it plays: a light's color and strength, and the
//! ambient light a camera sees by.
//!
//! A light is Bevy's `DirectionalLight`, `PointLight` or `SpotLight`, its strength in lux for a
//! directional light and lumens for the others, as Bevy keeps them (bevy_light 0.20.1,
//! `src/directional_light.rs:73-93`, `src/point_light.rs:49-71`, `src/spot_light.rs:34-64`). The
//! ambient light a camera sees by is its own `AmbientLight`, in candela per square meter, or, with
//! none, the world's `GlobalAmbientLight` (`src/ambient_light.rs:12-80`). Colors are sRGB, as a
//! person picks them. What a game asks for is written only where it differs from what is there, so
//! a game may ask every frame - a sun going down, the sky darkening with it.

use bevy_color::{Color, ColorToComponents};
use bevy_ecs::entity::Entity;
use bevy_ecs::world::World;
use bevy_light::{AmbientLight, DirectionalLight, PointLight, SpotLight};

use crate::error::{AbyssError, AbyssResult};

/// The kinds of light [`SceneLight::kind`] names.
pub mod light_kind {
    /// A `DirectionalLight`: the sun, its strength in lux.
    pub const DIRECTIONAL: u32 = 0;
    /// A `PointLight`, its strength in lumens.
    pub const POINT: u32 = 1;
    /// A `SpotLight`, its strength in lumens.
    pub const SPOT: u32 = 2;
}

/// A light's color and strength. `#[repr(C)]`, 24 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct SceneLight {
    /// Which kind of light it is ([`light_kind`]): the light's own, which setting it does not change.
    pub kind: u32,
    /// Its color, sRGB, its alpha last, which a light does not use.
    pub color: [f32; 4],
    /// How strong it is: lux for a directional light, lumens for a point or a spot light.
    pub intensity: f32,
}

/// The ambient light a camera sees by. `#[repr(C)]`, 20 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct AmbientLighting {
    /// Its color, sRGB, its alpha last, which an ambient light does not use.
    pub color: [f32; 4],
    /// How bright it is, in candela per square meter.
    pub brightness: f32,
}

/// Gives a light the color and strength `light` says; its kind is the light's own. Nothing is
/// written where it is so already.
///
/// # Errors
///
/// [`AbyssError::InvalidLight`] for an entity that is no light, a strength less than nothing, or a
/// number that is not one.
pub fn set_light(world: &mut World, entity: Entity, light: &SceneLight) -> AbyssResult<()> {
    if !light.color.iter().chain(&[light.intensity]).all(|number| number.is_finite()) {
        return Err(AbyssError::InvalidLight("a number that is not one".into()));
    }
    if light.intensity < 0.0 {
        return Err(AbyssError::InvalidLight(format!(
            "a light is no less strong than nothing, not {}",
            light.intensity
        )));
    }

    let [r, g, b, _] = light.color;
    let color = Color::srgb(r, g, b);
    let mut found = world.get_entity_mut(entity).map_err(|_| {
        AbyssError::InvalidLight(format!("there is no entity {}", entity.to_bits()))
    })?;
    if let Some(mut sun) = found.get_mut::<DirectionalLight>() {
        if srgb(sun.color) != [r, g, b] || sun.illuminance != light.intensity {
            (sun.color, sun.illuminance) = (color, light.intensity);
        }
    } else if let Some(mut point) = found.get_mut::<PointLight>() {
        if srgb(point.color) != [r, g, b] || point.intensity != light.intensity {
            (point.color, point.intensity) = (color, light.intensity);
        }
    } else if let Some(mut spot) = found.get_mut::<SpotLight>() {
        if srgb(spot.color) != [r, g, b] || spot.intensity != light.intensity {
            (spot.color, spot.intensity) = (color, light.intensity);
        }
    } else {
        return Err(no_light(entity));
    }
    Ok(())
}

/// A light's kind, color and strength, as [`set_light`] takes them.
///
/// # Errors
///
/// [`AbyssError::InvalidLight`] for an entity that is no light.
pub fn light_of(world: &World, entity: Entity) -> AbyssResult<SceneLight> {
    let found = world.get_entity(entity).map_err(|_| no_light(entity))?;
    let (kind, color, intensity) = if let Some(sun) = found.get::<DirectionalLight>() {
        (light_kind::DIRECTIONAL, sun.color, sun.illuminance)
    } else if let Some(point) = found.get::<PointLight>() {
        (light_kind::POINT, point.color, point.intensity)
    } else if let Some(spot) = found.get::<SpotLight>() {
        (light_kind::SPOT, spot.color, spot.intensity)
    } else {
        return Err(no_light(entity));
    };
    Ok(SceneLight { kind, color: color.to_srgba().to_f32_array(), intensity })
}

/// Lights what `camera` sees by `ambient`, or by the world's ambient light again for none. Nothing
/// is written where it is so already.
///
/// # Errors
///
/// [`AbyssError::InvalidLight`] for an entity that is no camera, a brightness less than nothing, or
/// a number that is not one.
pub fn set_ambient(
    world: &mut World,
    camera: Entity,
    ambient: Option<&AmbientLighting>,
) -> AbyssResult<()> {
    if crate::render::projection_of(world, camera).is_err() {
        return Err(no_camera(camera));
    }
    let Some(ambient) = ambient else {
        world.entity_mut(camera).remove::<AmbientLight>();
        return Ok(());
    };
    if !ambient.color.iter().chain(&[ambient.brightness]).all(|number| number.is_finite()) {
        return Err(AbyssError::InvalidLight("a number that is not one".into()));
    }
    if ambient.brightness < 0.0 {
        return Err(AbyssError::InvalidLight(format!(
            "an ambient light is no less bright than nothing, not {}",
            ambient.brightness
        )));
    }

    let [r, g, b, _] = ambient.color;
    let mut entity = world.entity_mut(camera);
    match entity.get_mut::<AmbientLight>() {
        Some(now) if srgb(now.color) == [r, g, b] && now.brightness == ambient.brightness => {}
        Some(mut now) => (now.color, now.brightness) = (Color::srgb(r, g, b), ambient.brightness),
        None => {
            entity.insert(AmbientLight {
                color: Color::srgb(r, g, b),
                brightness: ambient.brightness,
                ..AmbientLight::default()
            });
        }
    }
    Ok(())
}

/// The ambient light a camera sees by as its own; none where it sees by the world's.
///
/// # Errors
///
/// [`AbyssError::InvalidLight`] for an entity that is no camera.
pub fn ambient_of(world: &World, camera: Entity) -> AbyssResult<Option<AmbientLighting>> {
    if crate::render::projection_of(world, camera).is_err() {
        return Err(no_camera(camera));
    }
    Ok(world.get::<AmbientLight>(camera).map(|light| AmbientLighting {
        color: light.color.to_srgba().to_f32_array(),
        brightness: light.brightness,
    }))
}

fn srgb(color: Color) -> [f32; 3] {
    color.to_srgba().to_f32_array_no_alpha()
}

fn no_light(entity: Entity) -> AbyssError {
    AbyssError::InvalidLight(format!(
        "entity {} is no directional, point or spot light",
        entity.to_bits()
    ))
}

fn no_camera(camera: Entity) -> AbyssError {
    AbyssError::InvalidLight(format!("entity {} is no camera", camera.to_bits()))
}

#[cfg(test)]
mod tests {
    use bevy_camera::Camera3d;
    use bevy_color::Color;
    use bevy_ecs::change_detection::DetectChanges;
    use bevy_ecs::world::World;
    use bevy_light::{AmbientLight, DirectionalLight, PointLight, SpotLight};

    use super::{
        AmbientLighting, SceneLight, ambient_of, light_kind, light_of, set_ambient, set_light,
    };
    use crate::error::AbyssError;

    fn light(kind: u32, [r, g, b]: [f32; 3], intensity: f32) -> SceneLight {
        SceneLight { kind, color: [r, g, b, 1.0], intensity }
    }

    /// Each kind of light takes its color and strength and reads them back as given, its kind its
    /// own whatever was asked.
    #[test]
    fn a_light_takes_its_color_and_strength() {
        let mut world = World::new();
        let sun = world.spawn(DirectionalLight::default()).id();
        let lamp = world.spawn(PointLight::default()).id();
        let torch = world.spawn(SpotLight::default()).id();

        set_light(&mut world, sun, &light(light_kind::POINT, [1.0, 0.5, 0.25], 2000.0)).unwrap();
        set_light(&mut world, lamp, &light(light_kind::POINT, [0.0, 0.0, 1.0], 800.0)).unwrap();
        set_light(&mut world, torch, &light(light_kind::POINT, [1.0, 1.0, 0.0], 0.0)).unwrap();

        assert_eq!(
            light_of(&world, sun).unwrap(),
            light(light_kind::DIRECTIONAL, [1.0, 0.5, 0.25], 2000.0)
        );
        assert_eq!(world.get::<DirectionalLight>(sun).unwrap().color, Color::srgb(1.0, 0.5, 0.25));
        assert_eq!(
            light_of(&world, lamp).unwrap(),
            light(light_kind::POINT, [0.0, 0.0, 1.0], 800.0)
        );
        assert_eq!(light_of(&world, torch).unwrap(), light(light_kind::SPOT, [1.0, 1.0, 0.0], 0.0));
    }

    /// A light asked for as it is already is not written, so a game asking every frame changes
    /// nothing a frame it stays the same.
    #[test]
    fn a_light_as_it_is_is_not_written() {
        let mut world = World::new();
        let sun = world.spawn(DirectionalLight::default()).id();
        set_light(&mut world, sun, &light(0, [1.0, 0.9, 0.8], 1500.0)).unwrap();
        world.clear_trackers();

        set_light(&mut world, sun, &light(0, [1.0, 0.9, 0.8], 1500.0)).unwrap();
        assert!(!world.entity(sun).get_ref::<DirectionalLight>().unwrap().is_changed());
        set_light(&mut world, sun, &light(0, [1.0, 0.9, 0.8], 1400.0)).unwrap();
        assert!(world.entity(sun).get_ref::<DirectionalLight>().unwrap().is_changed());
    }

    /// What is no light, a strength below nothing and a number that is not one are refused, and the
    /// light is as it was.
    #[test]
    fn what_is_no_light_is_refused() {
        let mut world = World::new();
        let nothing = world.spawn_empty().id();
        let sun = world
            .spawn(DirectionalLight { illuminance: 700.0, ..DirectionalLight::default() })
            .id();

        for (entity, asked) in [
            (nothing, light(0, [1.0, 1.0, 1.0], 10.0)),
            (sun, light(0, [1.0, 1.0, 1.0], -1.0)),
            (sun, light(0, [f32::NAN, 1.0, 1.0], 10.0)),
            (sun, light(0, [1.0, 1.0, 1.0], f32::INFINITY)),
        ] {
            assert!(matches!(
                set_light(&mut world, entity, &asked),
                Err(AbyssError::InvalidLight(_))
            ));
        }
        assert!(matches!(light_of(&world, nothing), Err(AbyssError::InvalidLight(_))));
        assert_eq!(world.get::<DirectionalLight>(sun).unwrap().illuminance, 700.0);
    }

    /// A camera sees by an ambient light of its own as asked, written only where it changes, and by
    /// the world's again for none; what is no camera, or no brightness, is refused.
    #[test]
    fn a_camera_sees_by_its_own_ambient_light() {
        let mut world = World::new();
        let camera = world.spawn(Camera3d::default()).id();
        let nothing = world.spawn_empty().id();
        assert_eq!(ambient_of(&world, camera).unwrap(), None);

        let night = AmbientLighting { color: [0.3, 0.4, 0.8, 1.0], brightness: 60.0 };
        set_ambient(&mut world, camera, Some(&night)).unwrap();
        assert_eq!(ambient_of(&world, camera).unwrap(), Some(night));
        assert_eq!(world.get::<AmbientLight>(camera).unwrap().brightness, 60.0);

        world.clear_trackers();
        set_ambient(&mut world, camera, Some(&night)).unwrap();
        assert!(!world.entity(camera).get_ref::<AmbientLight>().unwrap().is_changed());

        assert!(matches!(
            set_ambient(&mut world, nothing, Some(&night)),
            Err(AbyssError::InvalidLight(_))
        ));
        assert!(matches!(ambient_of(&world, nothing), Err(AbyssError::InvalidLight(_))));
        let dark = AmbientLighting { color: [1.0, 1.0, 1.0, 1.0], brightness: -1.0 };
        assert!(matches!(
            set_ambient(&mut world, camera, Some(&dark)),
            Err(AbyssError::InvalidLight(_))
        ));

        set_ambient(&mut world, camera, None).unwrap();
        assert_eq!(ambient_of(&world, camera).unwrap(), None);
    }
}
