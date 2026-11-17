//! The editor's Scene panel's lighting: the scene lit by its own lights, as the game lights it, or
//! by the editor's, to work on a dark level or a night scene in light.
//!
//! # Switched off for the Scene panel alone
//!
//! Bevy's lights light every view of a world, and the Game panel keeps the game's lights while the
//! Scene panel's camera sees by the editor's. So each kind of light is kept from the Scene panel's
//! view its own way, none of them a change to anything a scene keeps:
//!
//! - **Directional lights** reach a view whose render layers they share, matched in the render
//!   world (bevy_pbr 0.20.1, `src/render/light.rs:1734-1771`). Once Bevy has copied the Scene panel's
//!   camera there (bevy_render 0.20.1, `src/camera.rs:679-683`), its view is given
//!   [`SCENE_LIGHT_LAYER`] alone, which only the editor's lights are on ([`extract_layers`]). What it
//!   draws was worked out in the main world, so it draws everything it did.
//! - **A sky's light**, which the Scene panel's Sky switch gives it, is left out (`crate::scene_sky`).
//! - **The 2D lights** are switched with the rest (`crate::light2d::SceneLights2D`): off, a scene's
//!   art is drawn as it is.
//!
//! # Point and spot lights still light it
//!
//! They reach a view through its clusters, which Bevy works out on the GPU on a desktop, every
//! view given every such light (bevy_pbr 0.20.1, `src/cluster/gpu.rs`, which reads no render
//! layers). The one way to give a camera none, clusters of `ClusterConfig::None`, has Bevy make the
//! view a texture of no width there (`src/cluster/gpu.rs:1446-1449`), which wgpu refuses, stopping
//! the renderer. So the Scene panel's camera's clusters are never touched, and a lamp of the
//! scene's still lights what is near it while the editor's lights light the rest.
//!
//! # The editor's light
//!
//! Two directional lights that turn with the Scene panel's camera, casting no shadow: a key light
//! over its left shoulder, down and to the right of where it looks, and a fill a third as bright
//! from below on the other side, so a face turned from the key is still seen. The world's ambient
//! light is added as it is to any view.

use bevy_camera::visibility::{RenderLayers, Visibility};
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::prelude::*;
use bevy_light::DirectionalLight;
use bevy_math::Quat;
use bevy_render::sync_world::RenderEntity;
use bevy_render::{Extract, ExtractSchedule, RenderApp};
use bevy_transform::components::Transform;

use crate::engine::EngineOwned;
use crate::render::EngineCamera;

/// The render layer the editor's lights are on, which the Scene panel's view alone is given while
/// its lighting is off: after the pixel camera's (8), before a window's first (16).
pub const SCENE_LIGHT_LAYER: usize = 9;

/// How bright the editor's key light is, in lux: the engine's own sun's.
const KEY_LUX: f32 = 10_000.0;

/// How bright its fill light is, in lux.
const FILL_LUX: f32 = KEY_LUX / 3.0;

/// Whether the Scene panel is lit by the scene's lights, and the editor's lights for when it is not.
#[derive(Resource, Debug)]
pub struct SceneLighting {
    /// Whether the scene's own lights light it.
    shown: bool,
    /// The editor's key light and fill light.
    lights: [Entity; 2],
}

impl SceneLighting {
    /// Whether the scene's own lights light the Scene panel.
    pub fn shown(&self) -> bool {
        self.shown
    }

    /// The editor's key light and fill light.
    pub fn lights(&self) -> [Entity; 2] {
        self.lights
    }
}

/// Has the Scene panel lit by the scene's own lights, as the game is, or by the editor's; the
/// editor's lights made the first time it is asked to. Writes nothing where nothing changes, so
/// asking every frame costs nothing. Nothing in a world with no renderer.
pub fn set_scene_lighting(world: &mut World, shown: bool) {
    crate::light2d::set_scene_lights(world, shown);
    let Some(camera) = world.get_resource::<EngineCamera>().map(|camera| camera.entity) else {
        return;
    };
    if world.get_resource::<SceneLighting>().is_some_and(|lighting| lighting.shown == shown) {
        return;
    }
    if world.get_resource::<SceneLighting>().is_none() {
        if shown {
            return;
        }
        let lights = [key_light(), fill_light()].map(|(light, turn)| {
            world
                .spawn((
                    light,
                    Transform::from_rotation(turn),
                    RenderLayers::layer(SCENE_LIGHT_LAYER),
                    Visibility::Hidden,
                    EngineOwned,
                    ChildOf(camera),
                ))
                .id()
        });
        world.insert_resource(SceneLighting { shown: true, lights });
    }

    let mut lighting = world.resource_mut::<SceneLighting>();
    lighting.shown = shown;
    let lights = lighting.lights;
    let visibility = if shown { Visibility::Hidden } else { Visibility::Inherited };
    for light in lights {
        if let Ok(mut entity) = world.get_entity_mut(light) {
            entity.insert(visibility);
        }
    }
}

/// Whether the Scene panel is lit by the scene's own lights: true where it was never switched.
pub fn scene_lighting_shown(world: &World) -> bool {
    world.get_resource::<SceneLighting>().is_none_or(|lighting| lighting.shown)
}

/// The key light, and how it is turned from the camera: down and to the right of where it looks.
fn key_light() -> (DirectionalLight, Quat) {
    let light =
        DirectionalLight { illuminance: KEY_LUX, shadow_maps_enabled: false, ..Default::default() };
    (
        light,
        Quat::from_rotation_y((-25f32).to_radians()) * Quat::from_rotation_x((-35f32).to_radians()),
    )
}

/// The fill light, and how it is turned from the camera: up and to the left of where it looks.
fn fill_light() -> (DirectionalLight, Quat) {
    let light = DirectionalLight {
        illuminance: FILL_LUX,
        shadow_maps_enabled: false,
        ..Default::default()
    };
    (light, Quat::from_rotation_y(30f32.to_radians()) * Quat::from_rotation_x(20f32.to_radians()))
}

/// Gives the render world what keeps the scene's directional lights from the Scene panel's view
/// while its lighting is off: [`extract_layers`].
pub(crate) fn install_rendering(app: &mut bevy_app::App) {
    if let Some(render_app) = app.get_sub_app_mut(RenderApp) {
        render_app.add_systems(
            ExtractSchedule,
            extract_layers.after(bevy_render::camera::extract_cameras),
        );
    }
}

/// While the Scene panel's lighting is off, its view is given [`SCENE_LIGHT_LAYER`] alone in the
/// render world, after Bevy copied its own there; see the module's notes.
fn extract_layers(
    mut commands: Commands,
    lighting: Extract<Option<Res<SceneLighting>>>,
    engine: Extract<Option<Res<EngineCamera>>>,
    cameras: Extract<Query<RenderEntity>>,
) {
    let (Some(lighting), Some(engine)) = (lighting.as_deref(), engine.as_deref()) else {
        return;
    };
    if lighting.shown {
        return;
    }
    if let Ok(render) = cameras.get(engine.entity) {
        commands.entity(render).try_insert(RenderLayers::layer(SCENE_LIGHT_LAYER));
    }
}

#[cfg(test)]
mod tests;
