//! The editor's Scene panel's sky: what the game's camera draws behind the scene, its [`Sky`] or its
//! skybox, drawn behind what the Scene panel's camera sees too while the panel's Sky switch is on.
//!
//! # The game's camera
//!
//! Of the game's 3D cameras drawing a sky — switched on, and not one of the engine's
//! ([`EngineOwned`]) — the one drawn first: the lowest `order`, as Bevy draws them, then the one
//! made first. Its sky is the one behind the rest.
//!
//! # Copied onto the engine's camera
//!
//! Its `Sky`, and Bevy's skybox and environment map light, which [`crate::skybox`] made from its
//! Skybox, are copied onto the engine's camera in each frame they differ from what that camera has,
//! and taken off while the switch is off or no camera draws one: a sky changed in the Inspector, or
//! by a game playing, shows in the Scene panel in the same frame, and so does the light it gives,
//! unless the panel's own lighting is switched off (`crate::scene_lighting`).
//! The engine's Skybox, which a scene keeps, is never put on the engine's camera, which is in no
//! scene.
//!
//! # Not in an orthographic view
//!
//! Bevy's skybox finds which way each pixel looks from its place on the near plane (bevy_core_pipeline
//! 0.20.1, `src/skybox/skybox.wesl:20-37`), which is a way from the eye only under a perspective; an
//! orthographic camera would see a ring round the middle of the view. So the Scene panel's
//! orthographic views leave the skybox out. A [`Sky`] is drawn in them as a perspective camera of
//! 90 degrees would see it (see [`crate::sky`]), and the sky's light lights them as any view, by
//! the way each surface faces.

use bevy_camera::{Camera, Camera3d, Projection};
use bevy_ecs::prelude::*;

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

/// A camera as [`follow`] reads it.
type Seen<'a> = (
    Entity,
    &'a Camera,
    Option<&'a Projection>,
    Option<&'a Sky>,
    Option<&'a bevy_light::Skybox>,
    Option<&'a bevy_light::EnvironmentMapLight>,
    Has<EngineOwned>,
);

/// Gives the engine's camera the game's camera's sky, or takes it away; see the module's notes.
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
    let Ok((_, _, projection, had_sky, had_box, had_light, _)) = cameras.get(engine.entity) else {
        return;
    };

    let game = sky.is_some_and(|sky| sky.shown).then(|| {
        cameras
            .iter()
            .filter(|(_, camera, _, sky, skybox, _, owned)| {
                !owned && camera.is_active && (sky.is_some() || skybox.is_some())
            })
            .min_by_key(|(entity, camera, ..)| (camera.order, *entity))
    });
    let (wanted_sky, wanted_box, wanted_light) = match game.flatten() {
        Some((_, _, _, sky, skybox, light, _)) => (sky.copied(), skybox.cloned(), light.cloned()),
        None => (None, None, None),
    };
    let perspective = !matches!(projection, Some(Projection::Orthographic(_)));
    let wanted_box = wanted_box.filter(|_| perspective);
    // The scene lit by the editor's lights, not the sky's, while the panel's own are switched off.
    let wanted_light = wanted_light.filter(|_| lighting.is_none_or(|lighting| lighting.shown()));

    let mut camera = commands.entity(engine.entity);
    match (wanted_sky, had_sky) {
        (Some(wanted), Some(had)) if wanted == *had => {}
        (Some(wanted), _) => {
            camera.insert(wanted);
        }
        (None, Some(_)) => {
            camera.remove::<Sky>();
        }
        (None, None) => {}
    }
    match (wanted_box, had_box) {
        (Some(wanted), Some(had)) if crate::skybox::same(&wanted, had) => {}
        (Some(wanted), _) => {
            camera.insert(wanted);
        }
        (None, Some(_)) => {
            camera.remove::<bevy_light::Skybox>();
        }
        (None, None) => {}
    }
    match (wanted_light, had_light) {
        (Some(wanted), Some(had)) if crate::skybox::same_light(&wanted, had) => {}
        (Some(wanted), _) => {
            camera.insert(wanted);
        }
        (None, Some(_)) => {
            camera.remove::<bevy_light::EnvironmentMapLight>();
        }
        (None, None) => {}
    }
}

#[cfg(test)]
mod tests;
