//! The lights in a sky: which a camera sees, exposed as Bevy exposes it; the sun, which lights every
//! moon and turns the stars, whichever camera sees it; the air's sun; the key light the clouds and
//! the shafts are lit by; and the scene lit by each light's own color tinted, set and never
//! multiplied into what Bevy copied.

use bevy_camera::Exposure;
use bevy_camera::visibility::{RenderLayers, ViewVisibility};
use bevy_color::{Color, LinearRgba};
use bevy_ecs::system::RunSystemOnce;
use bevy_ecs::world::World;
use bevy_light::DirectionalLight;
use bevy_math::{Quat, Vec3};
use bevy_pbr::ExtractedDirectionalLight;
use bevy_render::sync_world::MainEntity;
use bevy_transform::components::{GlobalTransform, Transform};

use super::{
    Body, SceneColors, Seen, SeenLight, SkyLight, SkyLights, exposure_of, light_scene, scene_color,
};
use crate::air::sunlight;
use crate::moon::Moon;
use crate::sun::Sun;

/// Where a directional light shining from `toward` is placed.
fn shining_from(toward: Vec3) -> GlobalTransform {
    GlobalTransform::from(Transform::default().looking_to(-toward, Vec3::Y))
}

/// A light seen toward `toward`, `light` before the air and `air` of it left there.
fn seen(toward: Vec3, body: Body, light: f32, air: f32) -> SeenLight {
    SeenLight {
        toward,
        turn: Quat::IDENTITY,
        body,
        source: Vec3::splat(light),
        air: Vec3::splat(air),
    }
}

fn near(a: Vec3, b: Vec3) -> bool {
    a.distance(b) < 1e-5
}

/// A camera sees the lights shown on a layer of its, in the world's order, each toward its back,
/// which is where it shines from, the sun or the moon it is, a light that is both a sun, its light
/// exposed, and what the air leaves of it where the camera is, by its own disk, where it goes
/// through the air.
#[test]
fn a_camera_sees_the_lights_shown_on_its_layers() {
    let white =
        DirectionalLight { color: Color::WHITE, illuminance: 1_000.0, ..Default::default() };
    let down = shining_from(Vec3::Y);
    let low = Vec3::new(0.0, 5f32.to_radians().sin(), 5f32.to_radians().cos());
    let setting = shining_from(low);
    let (shown, hidden) = (ViewVisibility::VISIBLE, ViewVisibility::HIDDEN);
    let elsewhere = RenderLayers::layer(5);
    let sun = Sun::default();
    let airless = Sun { through_the_air: false, ..sun };
    let moon = Moon { disk_size: 4.0, ..Moon::default() };

    let lights = SkyLights::shown([
        (&white, &down, Some(&shown), None, Some(&sun), None),
        (&white, &down, Some(&hidden), None, Some(&sun), None),
        (&white, &down, None, Some(&elsewhere), None, None),
        (&white, &setting, None, None, None, None),
        (&white, &setting, None, None, Some(&sun), None),
        (&white, &setting, None, None, Some(&airless), None),
        (&white, &setting, None, None, None, Some(&moon)),
        (&white, &setting, None, None, Some(&sun), Some(&moon)),
    ]);
    let seen = lights.seen_by(&RenderLayers::default(), 300.0, 0.5);
    assert_eq!(seen.lights.len(), 6, "the shown ones on the camera's layer");
    assert!(near(seen.lights[0].toward, Vec3::Y), "{}", seen.lights[0].toward);
    assert!(seen.lights[0].turn.abs_diff_eq(down.rotation(), 1e-6), "turned as the light is");
    assert_eq!(seen.lights[0].source, Vec3::splat(500.0), "its light times the exposure");
    assert_eq!(seen.lights[0].body, Body::Sun(sun));
    assert!(near(seen.lights[0].air, Vec3::ONE), "overhead, all of it");
    assert_eq!((seen.lights[1].body, seen.lights[1].air), (Body::Plain, Vec3::ONE));

    let wide = crate::sun::disk_radius(&sun);
    assert!(near(seen.lights[2].air, sunlight(300.0, low.y, wide)), "{}", seen.lights[2].air);
    assert!(seen.lights[2].air.z < 0.2, "low, orange: {}", seen.lights[2].air);
    assert_eq!(seen.lights[2].lit(), seen.lights[2].source * seen.lights[2].air);
    assert_eq!(seen.lights[3].air, Vec3::ONE, "not through the air");
    let moonlight = sunlight(300.0, low.y, crate::moon::disk_radius(&moon));
    assert_eq!(seen.lights[4].body, Body::Moon(moon));
    assert!(near(seen.lights[4].air, moonlight), "a moon through the air");
    assert_eq!(seen.lights[5].body, Body::Sun(sun), "a sun, no moon too");

    let on_five = lights.seen_by(&elsewhere, 0.0, 1.0);
    assert_eq!(on_five.lights.len(), 1, "only the light on layer 5");
    assert_eq!(on_five.sun, lights.seen_by(&RenderLayers::default(), 0.0, 1.0).sun);
}

/// The sun is the brightest Sun shown, by its light before the air, gone down or up, on any layer:
/// no moon and no plain light is it, however bright; with no sun there is none.
#[test]
fn the_sun_is_the_brightest_sun_shown_whichever_camera_sees_it() {
    let light = |lux: f32, toward: Vec3, body: Body| {
        let light = DirectionalLight { illuminance: lux, ..Default::default() };
        SkyLight::of(&light, &shining_from(toward), body)
    };
    let elsewhere = RenderLayers::layer(3);
    let set = light(5_000.0, Vec3::new(1.0, -0.1, 0.0).normalize(), Body::Sun(Sun::default()));
    let lights = SkyLights::new([
        (light(9_000.0, Vec3::Z, Body::Plain), RenderLayers::default()),
        (light(20_000.0, Vec3::X, Body::Moon(Moon::default())), RenderLayers::default()),
        (light(2_000.0, Vec3::Y, Body::Sun(Sun::default())), RenderLayers::default()),
        (set, elsewhere),
    ]);
    assert_eq!(lights.sun(), Some(&set), "5000 lux, gone down, on another layer");
    let seen = lights.seen_by(&RenderLayers::default(), 0.0, 1.0);
    assert_eq!(seen.sun, Some(set), "the camera's sun, though it does not see it");

    let sunless = SkyLights::new([(light(9_000.0, Vec3::Z, Body::Plain), RenderLayers::default())]);
    assert_eq!(sunless.sun(), None);
}

/// The sun lights every moon, gone down or up: full opposite it, half beside it, new toward it;
/// full with no sun; and the suns and plain lights are left as they are.
#[test]
fn the_sun_lights_every_moon() {
    let light = |toward: Vec3, body: Body| SkyLight {
        toward: toward.normalize(),
        turn: Quat::IDENTITY,
        light: Vec3::new(0.5, 0.5, 0.6),
        body,
    };
    let moon = Body::Moon(Moon::default());
    let toward_sun = Vec3::new(1.0, -0.1, 0.0);
    let lights = SkyLights::new(
        [
            light(toward_sun, Body::Sun(Sun::default())),
            light(Vec3::Z, Body::Plain),
            light(-toward_sun, moon),
            light(Vec3::new(0.1, 1.0, 0.0), moon),
            light(toward_sun, moon),
        ]
        .map(|light| (light, RenderLayers::default())),
    );
    let seen = lights.seen_by(&RenderLayers::default(), 0.0, 1.0);
    let dimmed: Vec<f32> = seen.lights.iter().map(|light| light.source.x / 0.5).collect();
    for (have, want) in dimmed.iter().zip([1.0, 1.0, 1.0, 0.5, 0.0]) {
        assert!((have - want).abs() < 0.01, "{dimmed:?}");
    }

    let sunless = SkyLights::new([(light(toward_sun, moon), RenderLayers::default())]);
    let seen = sunless.seen_by(&RenderLayers::default(), 0.0, 1.0);
    assert_eq!(seen.lights[0].source, Vec3::new(0.5, 0.5, 0.6), "full");
}

/// A camera's air's sun is the brightest of the suns going through the air it sees, by its light
/// as the air leaves it there; none where none goes through the air.
#[test]
fn the_airs_sun_is_the_brightest_sun_through_the_air_there() {
    let sun = |air: bool| Body::Sun(Sun { through_the_air: air, ..Sun::default() });
    let lights = vec![
        seen(Vec3::Z, Body::Plain, 9_000.0, 1.0),
        seen(Vec3::X, sun(true), 5_000.0, 0.1),
        seen(Vec3::Y, sun(true), 2_000.0, 1.0),
        seen(Vec3::NEG_X, sun(false), 7_000.0, 1.0),
    ];
    let both = Seen { lights: lights.clone(), sun: None };
    assert_eq!(
        both.air_sun().map(|sun| sun.toward),
        Some(Vec3::Y),
        "500 lux of 5000, 2000 of 2000"
    );
    let airless = Seen { lights: vec![lights[0], lights[3]], sun: None };
    assert_eq!(airless.air_sun(), None);
}

/// The key light is the brightest Sun or Moon seen, by its light as the air leaves it there, so a
/// sun gone down gives way to a moon still up, and a plain light, however bright, is not it while
/// there is either; with neither, the brightest light; none for none.
#[test]
fn the_key_light_is_the_brightest_sun_or_moon_there() {
    let lamp = seen(Vec3::Z, Body::Plain, 90_000.0, 1.0);
    let set = seen(Vec3::X, Body::Sun(Sun::default()), 10_000.0, 0.0);
    let moon = seen(Vec3::Y, Body::Moon(Moon::default()), 0.3, 1.0);
    let risen = seen(Vec3::NEG_X, Body::Sun(Sun::default()), 2_000.0, 0.5);

    let key = |lights: Vec<SeenLight>| Seen { lights, sun: None }.key().map(|light| light.toward);
    assert_eq!(key(vec![lamp, set, moon, risen]), Some(Vec3::NEG_X), "1000 lux, up");
    assert_eq!(key(vec![lamp, set, moon]), Some(Vec3::Y), "the sun gone down");
    let dim = seen(Vec3::NEG_Z, Body::Plain, 100.0, 1.0);
    assert_eq!(key(vec![dim, lamp]), Some(Vec3::Z), "no sun or moon: the brightest light");
    assert_eq!(key(Vec::new()), None);
}

/// A camera's lights are exposed as Bevy exposes its view: by its Exposure, or Bevy's own where it
/// has none.
#[test]
fn lights_are_exposed_as_bevy_exposes_the_camera() {
    assert_eq!(exposure_of(None), Exposure::default().exposure());
    let bright = Exposure { ev100: 0.0 };
    assert!((exposure_of(Some(&bright)) - 1.0 / 1.2).abs() < 1e-6);
    assert!(exposure_of(None) < 0.01, "a sunny day's exposure");
}

/// The scene is lit by each light's own color, tinted: a plain light's as it is, a sun's by its air
/// at the ground where it goes through the air, a moon's by its phase and its air.
#[test]
fn the_scene_is_lit_by_each_lights_own_color_tinted() {
    let color = LinearRgba::new(0.5, 0.25, 1.0, 1.0);
    let low = Vec3::new(0.0, 3f32.to_radians().sin(), 3f32.to_radians().cos());
    assert_eq!(scene_color(color, low, &Body::Plain, None), color);

    let sun = Sun::default();
    let tint = crate::sun::scene_tint(&sun, low);
    assert!(tint.z < tint.x, "low, warmer: {tint}");
    assert_eq!(scene_color(color, low, &Body::Sun(sun), None), crate::sun::tinted(color, tint));

    let moon = Moon { through_the_air: false, ..Moon::default() };
    let half = scene_color(color, Vec3::Y, &Body::Moon(moon), Some(Vec3::X));
    assert_eq!(half, LinearRgba::new(0.25, 0.125, 0.5, 1.0), "half lit");
}

/// Each light Bevy copied is given its color, set from the light's own: given again with no new
/// copy from Bevy it stays the same, and a light that stopped being a sun gets its own color back;
/// a light with no color worked out is left as Bevy copied it.
#[test]
fn the_scene_lights_color_is_set_never_multiplied() {
    let copied = |color: LinearRgba| ExtractedDirectionalLight {
        color,
        illuminance: 1000.0,
        transform: Default::default(),
        shadow_maps_enabled: false,
        contact_shadows_enabled: false,
        volumetric: false,
        affects_lightmapped_mesh_diffuse: true,
        shadow_depth_bias: 0.0,
        shadow_normal_bias: 0.0,
        cascade_shadow_config: Default::default(),
        cascades: Default::default(),
        frusta: Default::default(),
        soft_shadow_size: None,
        occlusion_culling: false,
        sun_disk_angular_size: 0.0,
        sun_disk_intensity: 0.0,
    };
    let own = LinearRgba::new(2.0, 4.0, 6.0, 1.0);
    let tinted = LinearRgba::new(1.0, 1.0, 0.0, 1.0);
    let mut world = World::new();
    let (sun, other) = (world.spawn_empty().id(), world.spawn_empty().id());
    let mut colors = SceneColors::default();
    colors.0.insert(sun, tinted);
    world.insert_resource(colors);
    let lit = world.spawn((copied(own), MainEntity::from(sun))).id();
    let left = world.spawn((copied(own), MainEntity::from(other))).id();
    let color =
        |world: &World, entity| world.get::<ExtractedDirectionalLight>(entity).unwrap().color;

    world.run_system_once(light_scene).unwrap();
    world.run_system_once(light_scene).unwrap();
    assert_eq!(color(&world, lit), tinted, "twice with no new copy, the same");
    assert_eq!(color(&world, left), own);
    assert_eq!(world.get::<ExtractedDirectionalLight>(lit).unwrap().illuminance, 1000.0);

    world.resource_mut::<SceneColors>().0.insert(sun, own);
    world.run_system_once(light_scene).unwrap();
    assert_eq!(color(&world, lit), own, "no longer a sun: its own color, with no new copy");
}
