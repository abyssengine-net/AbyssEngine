//! A sky from an image: a camera's [`Skybox`] draws a cubemap behind everything it sees, from a
//! texture imported as a Cubemap (`crate::texture::cube`).
//!
//! # Drawn by Bevy's skybox
//!
//! The engine gives the camera Bevy's own skybox (bevy_light 0.20.1, `src/probe.rs:235`), which
//! Bevy draws in its opaque pass wherever nothing else was drawn, at the far plane
//! (bevy_core_pipeline 0.20.1, `src/skybox/mod.rs`), but only while its image is a loaded cube
//! texture ([`show`]). Bevy's skybox binds a cube texture, and a flat image there would stop the
//! renderer, so where the image is not imported as a Cubemap, or its import has not loaded, the
//! camera draws its clear color and the log says why
//! ([`crate::asset::AssetRegistry::load_cubemap`]).
//!
//! # One name
//!
//! Bevy's skybox is computed by the engine from this one, never listed, inspected or saved
//! (`crate::computed`), and the name a scene writes, `Skybox`, means this one (`crate::reflect`,
//! `PREFERRED`).
//!
//! # Its image, kept by the world
//!
//! [`Skybox::image`] is a handle, which reflection cannot serialize, so the world keeps it as one
//! of its choices, as it keeps a sprite's image: the file by its path and id ([`image_choice`],
//! [`choose_image`]), always read as the cubemap the file is imported as, never as a flat image.
//!
//! # Rotated about the up axis
//!
//! [`Skybox::turn`] rotates the sky as the same rotation about Y rotates an entity: Bevy samples
//! the cubemap along the view ray rotated back by the skybox's rotation (bevy_core_pipeline 0.20.1,
//! `src/skybox/mod.rs:80`), and an environment map's light the same way (bevy_pbr 0.20.1,
//! `src/light_probe/mod.rs:540`), so a sky and its light rotate together.
//!
//! # A camera has a Sky or a Skybox
//!
//! A camera's gradient [`crate::sky::Sky`] is drawn over everything behind it, a skybox included,
//! so an editor offers a camera one or the other.
//!
//! # Lighting what the camera sees
//!
//! A cubemap's import also holds its sky's light, two cube textures beside it (see
//! `crate::texture::cube::light`), which the engine loads with the sky ([`SkyLights`]). While a
//! Skybox's [`Skybox::lights_scene`] is set and both are loaded, its camera gets Bevy's
//! environment map light from them (bevy_light 0.20.1, `src/probe.rs:107`), rotated as the sky
//! is: every surface the camera sees is lit by the surrounding sky, matte ones by the light from
//! the way they face and shiny ones reflecting it, as bright as [`Skybox::light_intensity`].
//! Bevy's environment map light is also computed from the Skybox, never inspected or saved; one a
//! game's code gave a camera is left alone unless the camera's Skybox lights the scene.
//!
//! The sky's light replaces the world's flat ambient light for that camera, which Bevy would
//! otherwise add to every surface, mirrors included, as a gray wash ([`extract_ambient`]). An
//! Ambient Light someone put on the camera itself is still added.

use std::collections::HashMap;
#[cfg(feature = "3d")]
use std::collections::HashSet;

use bevy_app::{App, PostUpdate};
use bevy_asset::{AssetId, Assets, Handle};
use bevy_ecs::component::{Component, ComponentId};
use bevy_ecs::entity::Entity;
use bevy_ecs::lifecycle::RemovedComponents;
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_math::Quat;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
// What gives a camera the sky's light in the render world, there only with 3D.
#[cfg(feature = "3d")]
use bevy_render::{Extract, ExtractSchedule, RenderApp, sync_world::RenderEntity};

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

/// How strong the light a sky gives is when nothing says, in candela per square meter: as Bevy's
/// examples light a scene beside a sky drawn at [`DEFAULT_BRIGHTNESS`].
pub const DEFAULT_LIGHT_INTENSITY: f32 = 900.0;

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
    /// Whether the sky lights what the camera sees; see the module's notes.
    #[reflect(@Tooltip("Whether the sky lights what the camera sees: each surface by the sky round it, a shiny one reflecting it."))]
    pub lights_scene: bool,
    /// How strong the light the sky gives is, in candela per square meter.
    #[reflect(@Tooltip("How strong the light the sky gives is, in candela per square meter: about 900 beside a sky drawn at 1,000."))]
    pub light_intensity: f32,
}

impl Default for Skybox {
    fn default() -> Self {
        Self {
            image: Handle::default(),
            brightness: DEFAULT_BRIGHTNESS,
            turn: 0.0,
            lights_scene: true,
            light_intensity: DEFAULT_LIGHT_INTENSITY,
        }
    }
}

/// The light each sky gives, by its cubemap: the diffuse cube, then the specular one, each filled
/// as the sky is (see `crate::asset::AssetRegistry::load_cubemap`).
#[derive(Resource, Debug, Default)]
pub struct SkyLights {
    maps: HashMap<AssetId<Image>, [Handle<Image>; 2]>,
}

impl SkyLights {
    /// The light `sky`'s cubemap gives; none for an image that is no sky's.
    pub fn of(&self, sky: &Handle<Image>) -> Option<&[Handle<Image>; 2]> {
        self.maps.get(&sky.id())
    }

    /// Keeps `maps` as the light `sky`'s cubemap gives.
    pub(crate) fn keep(&mut self, sky: &Handle<Image>, maps: [Handle<Image>; 2]) {
        self.maps.insert(sky.id(), maps);
    }

    /// Whether `light` is one the engine gave a camera of a sky's, not one a game made itself.
    fn gave(&self, light: &bevy_light::EnvironmentMapLight) -> bool {
        self.maps.values().any(|[diffuse, _]| *diffuse == light.diffuse_map)
    }
}

/// Gives the world what draws a camera's skybox: [`show`], after the frame's own changes and
/// before Bevy works out what is drawn.
pub fn install(app: &mut App) {
    app.init_resource::<SkyLights>();
    // After the animators and the interface, which reach every component by reflection and so
    // must be in an order with whatever reads one; nothing it writes is read before rendering.
    app.add_systems(
        PostUpdate,
        show.after(crate::animation::AnimatorsSettled)
            .after(bevy_transform::TransformSystems::Propagate),
    );
}

/// Gives the render world what keeps the sky's light from being added to the world's flat ambient
/// light: [`extract_ambient`].
#[cfg(feature = "3d")]
pub(crate) fn install_rendering(app: &mut App) {
    if let Some(render_app) = app.get_sub_app_mut(RenderApp) {
        render_app.add_systems(ExtractSchedule, extract_ambient);
    }
}

/// A camera in the main world as [`extract_ambient`] reads it: where it is drawn, its environment
/// map light and whether it has an Ambient Light of its own.
#[cfg(feature = "3d")]
type Lit<'a> =
    (RenderEntity, Option<&'a bevy_light::EnvironmentMapLight>, Has<bevy_light::AmbientLight>);

/// A camera the engine gave a sky's light, and that has no Ambient Light of its own, is given one
/// of no brightness in the render world, where Bevy reads a view's own before the world's
/// (bevy_pbr 0.20.1, `src/render/light.rs:1063-1066`): the sky's light is that camera's ambient
/// light, not one more on top of the world's flat one, which Bevy would add to every surface, a
/// mirror's too (`src/render/pbr_functions.wesl:741-755`). Only in the render world, so nothing the
/// Inspector shows or a scene keeps changes; taken away again once the sky's light is.
#[cfg(feature = "3d")]
fn extract_ambient(
    mut commands: Commands,
    lights: Extract<Option<Res<SkyLights>>>,
    cameras: Extract<Query<Lit, With<bevy_camera::Camera>>>,
    mut given: Local<HashSet<Entity>>,
) {
    let mut now = HashSet::with_capacity(given.len());
    for (render, light, own) in &cameras {
        let lit =
            light.is_some_and(|light| lights.as_deref().is_some_and(|lights| lights.gave(light)));
        if lit && !own {
            if !given.contains(&render) {
                commands
                    .entity(render)
                    .try_insert(bevy_light::AmbientLight { brightness: 0.0, ..Default::default() });
            }
            now.insert(render);
        } else if given.contains(&render) && !own {
            commands.entity(render).try_remove::<bevy_light::AmbientLight>();
        }
    }
    *given = now;
}

/// A camera's Skybox, with Bevy's skybox and environment map light it has now.
type Drawn<'a> = (
    Entity,
    &'a Skybox,
    Option<&'a bevy_light::Skybox>,
    Option<&'a bevy_light::EnvironmentMapLight>,
);

/// Gives each camera with a [`Skybox`] Bevy's for it while its image is a cube texture in hand, and
/// the light it gives while the Skybox lights the scene and that is in hand too; takes them away
/// where they are not, or where the camera's Skybox has gone. Nothing is written where Bevy's say
/// as much already, so a frame that changes nothing changes nothing.
pub(crate) fn show(
    mut commands: Commands,
    images: Option<Res<Assets<Image>>>,
    lights: Option<Res<SkyLights>>,
    skies: Query<Drawn>,
    mut gone: RemovedComponents<Skybox>,
    left: Query<
        (Has<bevy_light::Skybox>, Option<&bevy_light::EnvironmentMapLight>),
        Without<Skybox>,
    >,
) {
    let held = |image: &Handle<Image>| {
        images.as_deref().and_then(|images| images.get(image)).is_some_and(crate::texture::is_cube)
    };
    let gave = |light: &bevy_light::EnvironmentMapLight| {
        lights.as_deref().is_some_and(|lights| lights.gave(light))
    };

    for (entity, sky, drawn, lit) in &skies {
        let rotation = Quat::from_rotation_y(sky.turn.to_radians());
        let cube = held(&sky.image);
        let wanted = cube.then(|| bevy_light::Skybox {
            image: Some(sky.image.clone()),
            brightness: sky.brightness,
            rotation,
        });
        let light = lights
            .as_deref()
            .and_then(|lights| lights.of(&sky.image))
            .filter(|[diffuse, specular]| {
                cube && sky.lights_scene && held(diffuse) && held(specular)
            })
            .map(|[diffuse, specular]| bevy_light::EnvironmentMapLight {
                diffuse_map: diffuse.clone(),
                specular_map: specular.clone(),
                intensity: sky.light_intensity,
                rotation,
                affects_lightmapped_mesh_diffuse: true,
            });

        let mut camera = commands.entity(entity);
        match (wanted, drawn) {
            (Some(wanted), Some(drawn)) if same(&wanted, drawn) => {}
            (Some(wanted), _) => {
                camera.insert(wanted);
            }
            (None, Some(_)) => {
                camera.remove::<bevy_light::Skybox>();
            }
            (None, None) => {}
        }
        match (light, lit) {
            (Some(light), Some(lit)) if same_light(&light, lit) => {}
            (Some(light), _) => {
                camera.insert(light);
            }
            (None, Some(lit)) if gave(lit) => {
                camera.remove::<bevy_light::EnvironmentMapLight>();
            }
            (None, _) => {}
        }
    }

    for entity in gone.read() {
        if let Ok((drawn, lit)) = left.get(entity) {
            let mut camera = commands.entity(entity);
            if drawn {
                camera.try_remove::<bevy_light::Skybox>();
            }
            if lit.is_some_and(gave) {
                camera.try_remove::<bevy_light::EnvironmentMapLight>();
            }
        }
    }
}

/// Whether two of Bevy's skyboxes draw alike: Bevy's is no `PartialEq`.
pub(crate) fn same(one: &bevy_light::Skybox, other: &bevy_light::Skybox) -> bool {
    one.image == other.image && one.brightness == other.brightness && one.rotation == other.rotation
}

/// Whether two of Bevy's environment map lights light alike: Bevy's is no `PartialEq`.
pub(crate) fn same_light(
    one: &bevy_light::EnvironmentMapLight,
    other: &bevy_light::EnvironmentMapLight,
) -> bool {
    one.diffuse_map == other.diffuse_map
        && one.specular_map == other.specular_map
        && one.intensity == other.intensity
        && one.rotation == other.rotation
        && one.affects_lightmapped_mesh_diffuse == other.affects_lightmapped_mesh_diffuse
}

/// Whether `component` is the Skybox.
pub(crate) fn is_skybox(world: &World, component: ComponentId) -> bool {
    crate::component::is_component::<Skybox>(world, component)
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
/// [`AssetRegistry::load_cubemap`] gives, how bright and how far turned, and the light it gives.
/// `#[repr(C)]`, 24 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct CameraSkybox {
    /// The cubemap, [`crate::asset::NO_ASSET`] for none.
    pub image: u64,
    /// How bright it is drawn, in candela per square meter.
    pub brightness: f32,
    /// How far it is turned about the up axis, in degrees.
    pub turn: f32,
    /// Whether it lights what the camera sees: 1, or 0.
    pub lights_scene: u32,
    /// How strong the light it gives is, in candela per square meter.
    pub light_intensity: f32,
}

/// Gives a camera the skybox `sky` says, or takes its skybox away for none; nothing is written
/// where it has that skybox already, so a game may ask every frame.
///
/// # Errors
///
/// [`AbyssError::InvalidSky`] for an entity that is no camera, an image that is no cubemap
/// [`AssetRegistry::load_cubemap`] gave, a brightness or a light below zero, or a number that is
/// not one.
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

    if !(sky.brightness.is_finite() && sky.turn.is_finite() && sky.light_intensity.is_finite()) {
        return Err(AbyssError::InvalidSky("a number that is not one".into()));
    }
    for (what, value) in [("brightness", sky.brightness), ("light", sky.light_intensity)] {
        if value < 0.0 {
            return Err(AbyssError::InvalidSky(format!(
                "a {what} of {value} candela per square meter is below none"
            )));
        }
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
    let wanted = Skybox {
        image,
        brightness: sky.brightness,
        turn: sky.turn,
        lights_scene: sky.lights_scene != 0,
        light_intensity: sky.light_intensity,
    };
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
        lights_scene: u32::from(sky.lights_scene),
        light_intensity: sky.light_intensity,
    }))
}
