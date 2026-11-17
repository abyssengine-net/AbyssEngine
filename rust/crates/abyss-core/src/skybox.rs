//! A sky from an image: a camera's [`Skybox`] draws a cubemap behind everything it sees, a texture
//! imported as a Cubemap (`crate::texture::cube`).
//!
//! # Drawn by Bevy's own skybox
//!
//! The engine gives the camera Bevy's skybox for it (bevy_light 0.20.1, `src/probe.rs:235`), which
//! Bevy draws in its opaque pass where nothing else was drawn, at the far plane (bevy_core_pipeline
//! 0.20.1, `src/skybox/mod.rs`) — but only while its image is a cube texture in hand ([`show`]).
//! Bevy's binds a cube texture, and a flat image there would stop the renderer; so where the image
//! is not imported as a Cubemap, or its import has not landed, the camera draws its clear color, and
//! the log says why ([`crate::asset::AssetRegistry::load_cubemap`]).
//!
//! # One name
//!
//! Bevy's skybox is the engine's to work out from this one, never listed, inspected or saved
//! (`crate::computed`), and the name a scene writes, `Skybox`, names this one
//! (`crate::reflect`, `PREFERRED`).
//!
//! # Its image, kept by the world
//!
//! [`Skybox::image`] is a handle, which reflection cannot write out; it is kept by the world as one
//! of its choices, as a sprite's image is, the file by its path and its identity
//! ([`image_choice`], [`choose_image`]), and read as the cubemap the file is imported as, never as
//! the flat image.
//!
//! # Turned about the up axis
//!
//! [`Skybox::turn`] turns the sky as the same turn about Y turns an entity: Bevy samples the cubemap
//! along the view's ray turned back by the skybox's rotation (bevy_core_pipeline 0.20.1,
//! `src/skybox/mod.rs:80`), and an environment map's light the same way (bevy_pbr 0.20.1,
//! `src/light_probe/mod.rs:540`), so a sky and the light from it turn together.
//!
//! # A camera has a Sky or a Skybox
//!
//! A camera's gradient [`crate::sky::Sky`] is drawn over everything behind it, a skybox included,
//! so an editor offers a camera one or the other.

use bevy_app::{App, PostUpdate};
use bevy_asset::{Assets, Handle};
use bevy_ecs::component::{Component, ComponentId};
use bevy_ecs::entity::Entity;
use bevy_ecs::lifecycle::RemovedComponents;
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_math::Quat;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use crate::asset::AssetRegistry;
use crate::error::{AbyssError, AbyssResult};
use crate::hint::Tooltip;

#[cfg(test)]
mod tests;

/// Where a Skybox keeps its image among its choices.
pub const IMAGE_CHOICE: &str = "image";

/// How bright a sky is drawn when nothing says, in candela per square meter: a clear day's at a
/// camera's own exposure, as Bevy's examples draw one.
pub const DEFAULT_BRIGHTNESS: f32 = 1000.0;

/// A sky drawn from a cubemap behind everything the camera it is on sees; see the module's notes.
#[derive(Component, Reflect, Debug, Clone, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct Skybox {
    /// The cubemap the sky is drawn from: an image imported as a Cubemap. Kept by the world as one
    /// of its choices, as a sprite's image is.
    pub image: Handle<Image>,
    /// How bright the sky is drawn, in candela per square meter.
    #[reflect(@Tooltip("How bright the sky is drawn, in candela per square meter: about 1,000 for a clear day at a camera's own exposure."))]
    pub brightness: f32,
    /// How far the sky is turned about the up axis, in degrees, as the same turn about Y turns an
    /// entity.
    #[reflect(@Tooltip("How far the sky is turned about the up axis, in degrees."))]
    pub turn: f32,
}

impl Default for Skybox {
    fn default() -> Self {
        Self { image: Handle::default(), brightness: DEFAULT_BRIGHTNESS, turn: 0.0 }
    }
}

/// Gives the world what draws a camera's skybox: [`show`], after the frame's own changes and
/// before Bevy works out what is drawn.
pub fn install(app: &mut App) {
    // After the animators and the interface, which reach every component by reflection and so
    // must be in an order with whatever reads one; nothing it writes is read before rendering.
    app.add_systems(
        PostUpdate,
        show.after(crate::animation::AnimatorsSettled)
            .after(bevy_transform::TransformSystems::Propagate),
    );
}

/// Gives each camera with a [`Skybox`] Bevy's for it while its image is a cube texture in hand, and
/// takes Bevy's away where it is not, or where the camera's Skybox has gone. Nothing is written
/// where Bevy's says as much already, so a frame that changes nothing changes nothing.
pub(crate) fn show(
    mut commands: Commands,
    images: Option<Res<Assets<Image>>>,
    skies: Query<(Entity, &Skybox, Option<&bevy_light::Skybox>)>,
    mut gone: RemovedComponents<Skybox>,
    left: Query<(), (With<bevy_light::Skybox>, Without<Skybox>)>,
) {
    for (entity, sky, drawn) in &skies {
        let cube = images
            .as_deref()
            .and_then(|images| images.get(&sky.image))
            .is_some_and(crate::texture::is_cube);
        let wanted = cube.then(|| bevy_light::Skybox {
            image: Some(sky.image.clone()),
            brightness: sky.brightness,
            rotation: Quat::from_rotation_y(sky.turn.to_radians()),
        });

        match (wanted, drawn) {
            (Some(wanted), Some(drawn)) if same(&wanted, drawn) => {}
            (Some(wanted), _) => {
                commands.entity(entity).insert(wanted);
            }
            (None, Some(_)) => {
                commands.entity(entity).remove::<bevy_light::Skybox>();
            }
            (None, None) => {}
        }
    }

    for entity in gone.read() {
        if left.contains(entity) {
            commands.entity(entity).try_remove::<bevy_light::Skybox>();
        }
    }
}

/// Whether two of Bevy's skyboxes draw alike: Bevy's is no `PartialEq`.
pub(crate) fn same(one: &bevy_light::Skybox, other: &bevy_light::Skybox) -> bool {
    one.image == other.image && one.brightness == other.brightness && one.rotation == other.rotation
}

/// Whether `component` is the Skybox.
pub(crate) fn is_skybox(world: &World, component: ComponentId) -> bool {
    world.components().get_info(component).and_then(|info| info.type_id())
        == Some(core::any::TypeId::of::<Skybox>())
}

/// Whether two entities' Skyboxes draw the same image, or neither has a Skybox (`crate::implied`).
pub(crate) fn same_image(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<Skybox>(entity).map(|sky| &sky.image);
    drawn(entity) == drawn(other)
}

/// The image a Skybox draws, as a scene keeps it: `null` for none, and a file as a sprite's is
/// written, by its path and its identity. `None` for an entity with no Skybox, and for an image the
/// engine neither made nor read from a file.
pub(crate) fn image_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let sky = world.get_entity(entity).ok()?.get::<Skybox>()?;
    crate::sprite::image_written(registry, &sky.image, &Handle::default())
        .map(|written| written.to_string())
}

/// Gives a Skybox the image `json` names, as [`image_choice`] writes one, read as the cubemap it
/// is imported as.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no file that way, or one of the engine's shapes,
/// which are flat; and what loading the file refuses.
pub(crate) fn choose_image(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| AbyssError::InvalidChoice(format!("a Skybox's image {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let handle = match &value {
        serde_json::Value::Null => Handle::default(),
        serde_json::Value::Object(named) if !named.contains_key("shape") => {
            let known = named
                .get("guid")
                .and_then(serde_json::Value::as_str)
                .and_then(crate::asset::index::FileId::parse)
                .and_then(|id| registry.asset_index().path_of(id).map(str::to_owned));
            let path = known
                .or_else(|| {
                    named.get("image").and_then(serde_json::Value::as_str).map(str::to_owned)
                })
                .ok_or_else(|| invalid("names no file"))?;
            let id = registry.load_cubemap(world, &path)?;
            registry.image(id)?
        }
        _ => return Err(invalid("is neither none nor a file: a sky is drawn from a cubemap")),
    };

    let mut entity = world.get_entity_mut(entity).map_err(|_| invalid("is on no entity"))?;
    let mut sky = entity.get_mut::<Skybox>().ok_or_else(|| invalid("is on no Skybox"))?;
    if sky.image != handle {
        sky.image = handle;
    }
    Ok(())
}

/// A skybox as a game gives one: the cubemap it is drawn from, by the id
/// [`AssetRegistry::load_cubemap`] gives, how bright and how far turned. `#[repr(C)]`, 16 bytes,
/// mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct CameraSkybox {
    /// The cubemap, [`crate::asset::NO_ASSET`] for none.
    pub image: u64,
    /// How bright it is drawn, in candela per square meter.
    pub brightness: f32,
    /// How far it is turned about the up axis, in degrees.
    pub turn: f32,
}

/// Gives a camera the skybox `sky` says, or takes its skybox away for none; nothing is written where
/// it has that skybox already, so a game may ask every frame.
///
/// # Errors
///
/// [`AbyssError::InvalidSky`] for an entity that is no camera, an image that is no cubemap
/// [`AssetRegistry::load_cubemap`] gave, a brightness below zero or a number that is not one.
pub fn set_skybox(
    world: &mut World,
    registry: &AssetRegistry,
    camera: Entity,
    sky: Option<&CameraSkybox>,
) -> AbyssResult<()> {
    if crate::render::projection_of(world, camera).is_err() {
        return Err(AbyssError::InvalidSky(format!("entity {} is no camera", camera.to_bits())));
    }

    let Some(sky) = sky else {
        world.entity_mut(camera).remove::<Skybox>();
        return Ok(());
    };

    if !(sky.brightness.is_finite() && sky.turn.is_finite()) {
        return Err(AbyssError::InvalidSky("a number that is not one".into()));
    }
    if sky.brightness < 0.0 {
        return Err(AbyssError::InvalidSky(format!(
            "a brightness of {} candela per square meter is below none",
            sky.brightness
        )));
    }

    let image = if sky.image == crate::asset::NO_ASSET {
        Handle::default()
    } else if registry.is_cubemap(sky.image) {
        registry.image(sky.image)?
    } else {
        return Err(AbyssError::InvalidSky(format!(
            "image {} is no cubemap: a sky is drawn from the one loading a cubemap gives",
            sky.image
        )));
    };
    let wanted = Skybox { image, brightness: sky.brightness, turn: sky.turn };
    let mut entity = world.entity_mut(camera);
    match entity.get_mut::<Skybox>() {
        Some(now) if *now == wanted => {}
        Some(mut now) => *now = wanted,
        None => {
            entity.insert(wanted);
        }
    }
    Ok(())
}

/// The skybox a camera has, as [`set_skybox`] takes it; none where it has no Skybox.
///
/// # Errors
///
/// [`AbyssError::InvalidSky`] for an entity that is no camera.
pub fn skybox_of(
    world: &World,
    registry: &AssetRegistry,
    camera: Entity,
) -> AbyssResult<Option<CameraSkybox>> {
    if crate::render::projection_of(world, camera).is_err() {
        return Err(AbyssError::InvalidSky(format!("entity {} is no camera", camera.to_bits())));
    }

    Ok(world.get::<Skybox>(camera).map(|sky| CameraSkybox {
        image: registry.image_id(&sky.image).unwrap_or(crate::asset::NO_ASSET),
        brightness: sky.brightness,
        turn: sky.turn,
    }))
}
