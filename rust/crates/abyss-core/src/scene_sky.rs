//! The editor's Scene panel sky and fog: what the game's camera draws in the air (its [`Sky`] or
//! skybox, its clouds, and its distance and volumetric fog), drawn in the Scene panel's view too
//! while the panel's Sky switch is on.
//!
//! # The game's camera
//!
//! Of the game's active 3D cameras that draw a sky, clouds or fog, excluding the engine's own
//! ([`EngineOwned`]), the one drawn first: the lowest `order`, as Bevy orders them, then the one
//! created first. Its sky is the one behind the rest.
//!
//! # Copied onto the engine's camera
//!
//! Its `Sky`, Bevy's skybox and environment map light (which [`crate::skybox`] made from its
//! Skybox), its [`Clouds`], and Bevy's `DistanceFog` and `VolumetricFog` are copied onto the engine's camera each
//! frame they differ from what that camera has, and removed while the switch is off or no camera
//! draws one. So a sky or fog changed in the Inspector, or by a playing game, shows in the Scene
//! panel the same frame, and so does the sky's light, unless the panel's own lighting is off
//! (`crate::scene_lighting`). A fog volume is drawn by every camera with volumetric fog, so the
//! Scene panel draws the game's fog volumes too. The engine's Skybox component, which a scene
//! saves, is never put on the engine's camera, which is in no scene.
//!
//! # Not in an orthographic view
//!
//! Bevy's skybox computes each pixel's view direction from its position on the near plane
//! (bevy_core_pipeline 0.20.1, `src/skybox/skybox.wesl:20-37`), which points away from the eye
//! only under perspective; an orthographic camera would see a ring around the middle of the view.
//! So the Scene panel's orthographic views leave the skybox out. A [`Sky`] is drawn in them as a
//! 90-degree perspective camera would see it (see [`crate::sky`]), and the sky's light lights them
//! like any view, by the direction each surface faces. They leave the fog out too: an
//! orthographic view stands far from what it shows, and fog thickens with distance from the
//! camera, so it would hide everything. And the clouds, which are seen from where the camera
//! stands, so from far off they would hang somewhere else than the game's camera sees them.

use bevy_camera::{Camera, Camera3d, Projection};
use bevy_ecs::prelude::*;
use bevy_light::VolumetricFog;
use bevy_pbr::DistanceFog;

use crate::clouds::Clouds;
use crate::engine::EngineOwned;
use crate::render::EngineCamera;
use crate::sky::Sky;

/// Whether the Scene panel draws the game's sky; not until an editor says.
#[derive(Resource, Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct SceneSky {
    /// Whether it is drawn.
    pub shown: bool,
}

/// Has the Scene panel draw the sky the game's camera draws, or not. Writes nothing where nothing
/// changes, so asking every frame costs nothing.
pub fn set_scene_sky(world: &mut World, shown: bool) {
    if world.get_resource::<SceneSky>().is_none_or(|sky| sky.shown != shown) {
        world.insert_resource(SceneSky { shown });
    }
}

/// Whether the Scene panel draws the game's sky.
pub fn scene_sky_shown(world: &World) -> bool {
    world.get_resource::<SceneSky>().is_some_and(|sky| sky.shown)
}

/// What a camera draws in the air, as [`follow`] copies it: its sky, skybox and the light that
/// gives, its distance and volumetric fog, and its clouds.
type Air<'a> = (
    Option<&'a Sky>,
    Option<&'a bevy_light::Skybox>,
    Option<&'a bevy_light::EnvironmentMapLight>,
    Option<&'a DistanceFog>,
    Option<&'a VolumetricFog>,
    Option<&'a Clouds>,
);

/// A camera as [`follow`] reads it.
type Seen<'a> = (Entity, &'a Camera, Option<&'a Projection>, Air<'a>, Has<EngineOwned>);

/// Gives the engine's camera the game's camera's sky and fog, or takes them away; see the module's
/// notes.
pub(crate) fn follow(
    mut commands: Commands,
    sky: Option<Res<SceneSky>>,
    lighting: Option<Res<crate::scene_lighting::SceneLighting>>,
    engine: Option<Res<EngineCamera>>,
    cameras: Query<Seen, With<Camera3d>>,
) {
    let Some(engine) = engine.as_deref() else {
        return;
    };
    let Ok((_, _, projection, had, _)) = cameras.get(engine.entity) else {
        return;
    };

    let game = sky.is_some_and(|sky| sky.shown).then(|| {
        cameras
            .iter()
            .filter(|(_, camera, _, (sky, skybox, _, fog, volumetric, clouds), owned)| {
                !owned
                    && camera.is_active
                    && (sky.is_some()
                        || skybox.is_some()
                        || fog.is_some()
                        || volumetric.is_some()
                        || clouds.is_some())
            })
            .min_by_key(|(entity, camera, ..)| (camera.order, *entity))
    });
    let (sky, skybox, light, fog, volumetric, clouds) =
        game.flatten().map_or((None, None, None, None, None, None), |(_, _, _, air, _)| air);
    let perspective = !matches!(projection, Some(Projection::Orthographic(_)));

    let mut camera = commands.entity(engine.entity);
    give(&mut camera, sky.copied(), had.0, |wanted, had| wanted == had);
    give(&mut camera, skybox.cloned().filter(|_| perspective), had.1, crate::skybox::same);
    // The scene lit by the editor's lights, not the sky's, while the panel's own are switched off.
    let lit = lighting.is_none_or(|lighting| lighting.shown());
    give(&mut camera, light.cloned().filter(|_| lit), had.2, crate::skybox::same_light);
    // An orthographic view stands far off what it shows, which distance fog would wash out.
    give(&mut camera, fog.cloned().filter(|_| perspective), had.3, same_reflected);
    give(&mut camera, volumetric.copied().filter(|_| perspective), had.4, same_reflected);
    give(&mut camera, clouds.cloned().filter(|_| perspective), had.5, |wanted, had| wanted == had);
}

/// Puts `wanted` on the camera where it differs from what it `had`, or takes it off for none.
fn give<T: Component>(
    camera: &mut EntityCommands,
    wanted: Option<T>,
    had: Option<&T>,
    same: impl Fn(&T, &T) -> bool,
) {
    match (wanted, had) {
        (Some(wanted), Some(had)) if same(&wanted, had) => {}
        (Some(wanted), _) => {
            camera.insert(wanted);
        }
        (None, Some(_)) => {
            camera.remove::<T>();
        }
        (None, None) => {}
    }
}

/// Whether two of a component Bevy declares no equality for hold the same, field for field.
fn same_reflected<T: bevy_reflect::PartialReflect>(wanted: &T, had: &T) -> bool {
    wanted.reflect_partial_eq(had) == Some(true)
}

#[cfg(test)]
mod tests;
