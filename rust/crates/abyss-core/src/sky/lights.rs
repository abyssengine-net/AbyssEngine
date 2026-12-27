//! The lights in a sky, worked out once a frame in the render world for every pass drawn by them:
//! the sky ([`crate::sky`]), its clouds ([`crate::clouds`]), its shafts ([`crate::shafts`]), its
//! fog, and the scene's own light. Each asks here, so all of them pick by the same rules.
//!
//! # Which lights a camera sees
//!
//! The directional lights shown that are on a layer of the camera's, in the world's order, as Bevy
//! gives a view its lights (bevy_pbr 0.20.1, `src/render/light.rs:1763-1773`), and only those shown
//! (`:895-934` extracts no other). Each is a [`Sun`], a [`Moon`] or neither; a light that is both
//! is a sun.
//!
//! # The sun
//!
//! The brightest Sun shown, by its light before the air, under the horizon as over it, whichever
//! camera sees it: every moon is lit by it, in each sky and on the scene, and the stars turn as it
//! is turned. The scene's light is one for every camera, so the moons' phase must be too.
//!
//! # The air's sun
//!
//! A camera's sky colors and fog are tinted by the air of the brightest Sun going Through the Air
//! the camera sees, by its light as the air leaves it at the camera.
//!
//! # The key light
//!
//! The clouds and the shafts are lit by one light: the brightest Sun or Moon the camera sees, by
//! its light as the air leaves it where it is seen from (the clouds from the middle of their band,
//! the shafts from the camera), so a sun gone down gives way to a moon still up. Where the camera
//! sees neither, the brightest of its directional lights.
//!
//! # Units
//!
//! A light seen is given as the picture shows it: its color, linear, times its illuminance, in lux,
//! times the camera's exposure, as Bevy works the exposure out (bevy_render 0.20.1,
//! `src/camera.rs:642-644`), so no shader multiplies the exposure in. The Sky's colors, its night,
//! its stars and a moon's disk are drawn as they are given, as a clear color is, at any exposure.
//!
//! # The scene's light
//!
//! The scene is lit by each light in its own Color tinted: a sun's by its air at the ground where it
//! goes Through the Air ([`crate::sun::scene_tint`]), a moon's by its phase and its air
//! ([`crate::moon::scene_tint`]). The color is set from the light's own each frame, never multiplied
//! into the one Bevy copied: Bevy copies a light again only when it changed (bevy_pbr 0.20.1,
//! `src/render/light.rs:395-416`), so a tint multiplied in would grow each frame it did not. A light
//! that stops being a sun or a moon gets its own color back the same way.

use bevy_app::App;
use bevy_camera::Exposure;
use bevy_camera::visibility::{RenderLayers, ViewVisibility};
use bevy_color::{ColorToComponents, LinearRgba};
use bevy_ecs::entity::EntityHashMap;
use bevy_ecs::prelude::*;
use bevy_light::DirectionalLight;
use bevy_math::{Quat, Vec3};
use bevy_pbr::ExtractedDirectionalLight;
use bevy_render::sync_world::MainEntity;
use bevy_render::{Extract, ExtractSchedule, Render, RenderApp, RenderSystems};
use bevy_transform::components::GlobalTransform;

use crate::moon::Moon;
use crate::sun::Sun;

#[cfg(test)]
mod tests;

/// How much each of linear red, green and blue adds to how bright a light looks (Rec. 709), as
/// Bevy's `Luminance` weighs them and the sky's shader does.
const LUMINANCE: Vec3 = Vec3::new(0.2126, 0.7152, 0.0722);

/// How bright `light`, linear, looks.
fn brightness(light: Vec3) -> f32 {
    light.dot(LUMINANCE)
}

/// What a directional light is in the sky.
#[derive(Debug, Clone, Copy, PartialEq)]
pub enum Body {
    /// Neither a sun nor a moon: it lights the scene and a sky glows toward it, with no disk.
    Plain,
    /// A sun.
    Sun(Sun),
    /// A moon.
    Moon(Moon),
}

impl Body {
    /// What a light with `sun` and `moon` is: a sun where it has both.
    pub fn of(sun: Option<&Sun>, moon: Option<&Moon>) -> Self {
        match (sun, moon) {
            (Some(sun), _) => Self::Sun(*sun),
            (None, Some(moon)) => Self::Moon(*moon),
            (None, None) => Self::Plain,
        }
    }

    /// How far from its middle its disk reaches, in radians, where its light goes through the air;
    /// none where it does not.
    pub fn air_radius(&self) -> Option<f32> {
        match self {
            Self::Plain => None,
            Self::Sun(sun) => sun.through_the_air.then(|| crate::sun::disk_radius(sun)),
            Self::Moon(moon) => moon.through_the_air.then(|| crate::moon::disk_radius(moon)),
        }
    }
}

/// A directional light shown this frame.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct SkyLight {
    /// Toward it, in the world, of length one: its back, as Bevy gives its own lights toward them
    /// (bevy_pbr 0.20.1, `src/render/light.rs:1733`).
    pub toward: Vec3,
    /// How it is turned in the world.
    pub turn: Quat,
    /// Its color, linear, times its illuminance, in lux; a moon's also times how much of it the
    /// sun lights ([`crate::moon::phase`]).
    pub light: Vec3,
    /// The sun or the moon it is.
    pub body: Body,
}

impl SkyLight {
    /// `light` turned as `placed` says, and the sun or the moon it is.
    pub fn of(light: &DirectionalLight, placed: &GlobalTransform, body: Body) -> Self {
        Self {
            toward: Vec3::from(placed.back()).normalize_or(Vec3::Y),
            turn: placed.rotation(),
            light: LinearRgba::from(light.color).to_vec3().max(Vec3::ZERO)
                * light.illuminance.max(0.0),
            body,
        }
    }
}

/// A directional light as the main world holds it: its light, where it is, whether it is shown,
/// the layers it is on, and the sun or the moon it is.
pub type WorldLight<'a> = (
    &'a DirectionalLight,
    &'a GlobalTransform,
    Option<&'a ViewVisibility>,
    Option<&'a RenderLayers>,
    Option<&'a Sun>,
    Option<&'a Moon>,
);

/// This frame's lights, in the render world: each shown, in the world's order, with the layers it
/// is on, and the sun among them; see the module's notes.
#[derive(Resource, Debug, Clone, Default, PartialEq)]
pub struct SkyLights {
    lights: Vec<(SkyLight, RenderLayers)>,
    sun: Option<SkyLight>,
}

impl SkyLights {
    /// `lights`, each shown, in the world's order, with the layers it is on: their sun the
    /// brightest of them that is a sun, and each moon lit by it.
    pub fn new(lights: impl IntoIterator<Item = (SkyLight, RenderLayers)>) -> Self {
        let mut lights: Vec<_> = lights.into_iter().collect();
        let sun = lights
            .iter()
            .map(|(light, _)| *light)
            .filter(|light| matches!(light.body, Body::Sun(_)))
            .max_by(|a, b| brightness(a.light).total_cmp(&brightness(b.light)));
        for (light, _) in &mut lights {
            if matches!(light.body, Body::Moon(_)) {
                light.light *= crate::moon::phase(light.toward, sun.map(|sun| sun.toward));
            }
        }
        Self { lights, sun }
    }

    /// The lights shown among `lights`, in their order: one with no visibility of its own is shown,
    /// and one with no layers is on the first.
    pub fn shown<'a>(lights: impl IntoIterator<Item = WorldLight<'a>>) -> Self {
        Self::new(
            lights
                .into_iter()
                .filter(|(_, _, shown, ..)| shown.is_none_or(|shown| shown.get()))
                .map(|(light, placed, _, layers, sun, moon)| {
                    let light = SkyLight::of(light, placed, Body::of(sun, moon));
                    (light, layers.cloned().unwrap_or_default())
                }),
        )
    }

    /// The sun: the brightest Sun shown, by its light before the air; none where none is.
    pub fn sun(&self) -> Option<&SkyLight> {
        self.sun.as_ref()
    }

    /// The lights a camera on `layers` sees from `altitude` meters up, exposed by `exposure`.
    pub fn seen_by(&self, layers: &RenderLayers, altitude: f32, exposure: f32) -> Seen {
        let lights = self
            .lights
            .iter()
            .filter(|(_, on)| on.intersects(layers))
            .map(|(light, _)| SeenLight {
                toward: light.toward,
                turn: light.turn,
                body: light.body,
                source: light.light * exposure.max(0.0),
                air: light.body.air_radius().map_or(Vec3::ONE, |radius| {
                    crate::air::sunlight(altitude, light.toward.y, radius)
                }),
            })
            .collect();
        Seen { lights, sun: self.sun }
    }
}

/// A light as a camera sees it from some height.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct SeenLight {
    /// Toward it, in the world, of length one.
    pub toward: Vec3,
    /// How it is turned in the world.
    pub turn: Quat,
    /// The sun or the moon it is.
    pub body: Body,
    /// Its light before the air, as the picture shows it: [`SkyLight::light`] times the camera's
    /// exposure.
    pub source: Vec3,
    /// What the air leaves of its light where it is seen from, per color: all of it where it does
    /// not go through the air.
    pub air: Vec3,
}

impl SeenLight {
    /// Its light as the air leaves it where it is seen from, as the picture shows it.
    pub fn lit(&self) -> Vec3 {
        self.source * self.air
    }

    /// The sun it is; none where it is none.
    pub fn sun(&self) -> Option<&Sun> {
        match &self.body {
            Body::Sun(sun) => Some(sun),
            _ => None,
        }
    }

    /// The moon it is; none where it is none.
    pub fn moon(&self) -> Option<&Moon> {
        match &self.body {
            Body::Moon(moon) => Some(moon),
            _ => None,
        }
    }
}

/// The lights a camera sees from some height, and the sun, which it may not see; see the module's
/// notes.
#[derive(Debug, Clone, Default, PartialEq)]
pub struct Seen {
    /// Each light it sees, in the world's order.
    pub lights: Vec<SeenLight>,
    /// The sun, seen or not: what lights the moons and turns the stars.
    pub sun: Option<SkyLight>,
}

impl Seen {
    /// The brightest light among `lights`, by its light as the air leaves it.
    fn brightest<'a>(lights: impl Iterator<Item = &'a SeenLight>) -> Option<&'a SeenLight> {
        lights.max_by(|a, b| brightness(a.lit()).total_cmp(&brightness(b.lit())))
    }

    /// The air's sun: the brightest Sun going through the air, by its light as the air leaves it;
    /// none where none goes through the air.
    pub fn air_sun(&self) -> Option<&SeenLight> {
        Self::brightest(
            self.lights.iter().filter(|light| light.sun().is_some_and(|sun| sun.through_the_air)),
        )
    }

    /// The key light: the brightest Sun or Moon, by its light as the air leaves it, or where there
    /// is neither, the brightest light; none for no light.
    pub fn key(&self) -> Option<&SeenLight> {
        Self::brightest(self.lights.iter().filter(|light| light.body != Body::Plain))
            .or_else(|| Self::brightest(self.lights.iter()))
    }
}

/// How much a camera with `exposure` exposes light, as Bevy works it out for the camera's view
/// (bevy_render 0.20.1, `src/camera.rs:642-644`).
pub fn exposure_of(exposure: Option<&Exposure>) -> f32 {
    exposure.map_or_else(|| Exposure::default().exposure(), Exposure::exposure)
}

/// Each directional light's color as the scene is lit by it this frame, linear, by its entity in
/// the main world; see the module's notes.
#[derive(Resource, Debug, Default)]
pub struct SceneColors(pub EntityHashMap<LinearRgba>);

/// The color the scene is lit by a light of `color` in, `toward` it, that is `body`, the sun
/// toward `sun`.
pub fn scene_color(color: LinearRgba, toward: Vec3, body: &Body, sun: Option<Vec3>) -> LinearRgba {
    let tint = match body {
        Body::Plain => Vec3::ONE,
        Body::Sun(sun) => crate::sun::scene_tint(sun, toward),
        Body::Moon(moon) => crate::moon::scene_tint(moon, toward, sun),
    };
    crate::sun::tinted(color, tint)
}

/// Where the lights are worked out each frame, before every extract that asks about them.
#[derive(SystemSet, Debug, Clone, PartialEq, Eq, Hash)]
pub(crate) struct ExtractLights;

/// Installs what works out the lights, and lights the scene by them; see the module's notes.
pub(crate) fn install_rendering(app: &mut App) {
    let Some(render_app) = app.get_sub_app_mut(RenderApp) else {
        return;
    };
    render_app
        .init_resource::<SkyLights>()
        .init_resource::<SceneColors>()
        .add_systems(ExtractSchedule, extract.in_set(ExtractLights))
        .add_systems(
            Render,
            light_scene.after(RenderSystems::ExtractCommands).before(RenderSystems::CreateViews),
        );
}

#[allow(clippy::type_complexity, reason = "the directional lights, as Bevy writes a query of them")]
fn extract(
    mut sky_lights: ResMut<SkyLights>,
    mut colors: ResMut<SceneColors>,
    lights: Extract<
        Query<(
            Entity,
            &DirectionalLight,
            &GlobalTransform,
            Option<&ViewVisibility>,
            Option<&RenderLayers>,
            Option<&Sun>,
            Option<&Moon>,
        )>,
    >,
) {
    *sky_lights =
        SkyLights::shown(lights.iter().map(|(_, light, placed, shown, layers, sun, moon)| {
            (light, placed, shown, layers, sun, moon)
        }));

    let sun = sky_lights.sun().map(|sun| sun.toward);
    colors.0.clear();
    for (entity, light, placed, _, _, sun_of, moon) in &lights {
        let toward = Vec3::from(placed.back()).normalize_or(Vec3::Y);
        let color = scene_color(light.color.into(), toward, &Body::of(sun_of, moon), sun);
        colors.0.insert(entity, color);
    }
}

/// Gives each light Bevy lights the scene by this frame its color of [`SceneColors`].
pub(crate) fn light_scene(
    colors: Res<SceneColors>,
    mut lights: Query<(&mut ExtractedDirectionalLight, &MainEntity)>,
) {
    for (mut light, main) in &mut lights {
        if let Some(color) = colors.0.get(&main.id()) {
            light.color = *color;
        }
    }
}
