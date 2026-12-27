//! The sky's finished picture, drawn on this machine's GPU and read back: what no test of its
//! numbers sees. A clear night shows a moon in its own color, a moon's dark side shows the sky
//! behind it, an opaque cloud hides a moon and a sun, and a sun half under the horizon shows its
//! top. They need a GPU, so a plain `cargo test` leaves them out; `tools/build.ps1` runs them
//! (`cargo test -p abyss-core --lib pictures -- --ignored`).

use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

use bevy_asset::{Assets, Handle};
use bevy_camera::{
    Camera, Camera3d, ImageRenderTarget, PerspectiveProjection, Projection, RenderTarget,
};
use bevy_color::Color;
use bevy_core_pipeline::tonemapping::{DebandDither, Tonemapping};
use bevy_ecs::observer::On;
use bevy_ecs::schedule::IntoScheduleConfigs;
use bevy_ecs::system::Res;
use bevy_image::Image;
use bevy_light::DirectionalLight;
use bevy_math::Vec3;
use bevy_render::gpu_readback::{Readback, ReadbackComplete};
use bevy_render::render_resource::{PipelineCache, TextureFormat, TextureUsages};
use bevy_render::view::Msaa;
use bevy_render::{Render, RenderApp, RenderSystems};
use bevy_transform::components::Transform;

use crate::clouds::Clouds;
use crate::moon::Moon;
use crate::render::RenderSpec;
use crate::sky::Sky;
use crate::sun::Sun;
use crate::world::{AbyssWorld, AssetSpec, WorldSetup};

/// How many pixels across and down a picture is.
const SIZE: u32 = 64;

/// How many frames a picture is drawn for, after the last of its pipelines is compiled, before it
/// is read: the clouds' noise made and their light gathered over the frames.
const FRAMES: u32 = 120;

/// What a picture is drawn of: a camera at `from` looking along `looking`, `fov` degrees high,
/// with `sky`, its clouds, and the directional lights in `lights`.
struct Scene {
    from: Vec3,
    looking: Vec3,
    fov: f32,
    sky: Sky,
    clouds: Option<Clouds>,
    lights: Vec<Light>,
}

/// A directional light of `color` shining from `toward`, `lux` bright, as a sun or a moon.
struct Light {
    toward: Vec3,
    lux: f32,
    color: Color,
    sun: Option<Sun>,
    moon: Option<Moon>,
}

/// A picture, row by row from the top, each pixel its sRGB bytes.
struct Picture(Vec<[u8; 4]>);

impl Picture {
    /// The pixel `x` across and `y` down.
    fn at(&self, x: u32, y: u32) -> [u8; 4] {
        self.0[(y * SIZE + x) as usize]
    }

    /// The pixel `x` across and `y` down, in linear light.
    fn linear(&self, x: u32, y: u32) -> Vec3 {
        let [r, g, b, _] = self.at(x, y);
        let linear = Color::srgb_u8(r, g, b).to_linear();
        Vec3::new(linear.red, linear.green, linear.blue)
    }

    /// The luminance of the pixel `x` across and `y` down, by Rec. 709's weights, as the sky's
    /// shader weighs a color: a channel past 1 is cut off at it, so one alone says less.
    fn luminance(&self, x: u32, y: u32) -> f32 {
        self.linear(x, y).dot(Vec3::new(0.2126, 0.7152, 0.0722))
    }
}

/// `scene` drawn on this machine's GPU and read back.
fn drawn(scene: &Scene) -> Picture {
    let folder = std::env::temp_dir().join(format!("abyss-pictures-{}", std::process::id()));
    std::fs::create_dir_all(&folder).unwrap();
    let setup = WorldSetup {
        assets: Some(AssetSpec { root: Some(folder.to_string_lossy().into_owned()) }),
        rendering: Some(RenderSpec { camera_msaa: Some(Msaa::Off), ..RenderSpec::default() }),
        ..WorldSetup::default()
    };
    // With no game's plugins, and no window: `AbyssWorld::with` refuses a renderer without one, as
    // a game presents into it, and a picture is drawn into an image.
    let mut world = AbyssWorld::built(&setup, |_| {});

    let read = Arc::new(Mutex::new(None::<Vec<u8>>));
    {
        let bevy = world.bevy_world_mut();
        let mut target = Image::new_target_texture(SIZE, SIZE, TextureFormat::Rgba8UnormSrgb, None);
        target.texture_descriptor.usage |= TextureUsages::COPY_SRC;
        let target: Handle<Image> = bevy.resource_mut::<Assets<Image>>().add(target);

        let mut camera = bevy.spawn((
            Camera3d::default(),
            Camera { order: 10, ..Camera::default() },
            RenderTarget::Image(ImageRenderTarget { handle: target.clone(), scale_factor: 1.0 }),
            Msaa::Off,
            Tonemapping::None,
            DebandDither::Disabled,
            Projection::Perspective(PerspectiveProjection {
                fov: scene.fov.to_radians(),
                ..PerspectiveProjection::default()
            }),
            Transform::from_translation(scene.from).looking_to(scene.looking, Vec3::Y),
            scene.sky,
        ));
        if let Some(clouds) = scene.clouds.clone() {
            camera.insert(clouds);
        }
        for light in &scene.lights {
            let mut spawned = bevy.spawn((
                DirectionalLight {
                    color: light.color,
                    illuminance: light.lux,
                    ..DirectionalLight::default()
                },
                Transform::default().looking_to(-light.toward, Vec3::Y),
            ));
            if let Some(sun) = light.sun {
                spawned.insert(sun);
            }
            if let Some(moon) = light.moon {
                spawned.insert(moon);
            }
        }

        let kept = read.clone();
        bevy.spawn(Readback::texture(target)).observe(move |done: On<ReadbackComplete>| {
            *kept.lock().unwrap() = Some(done.data.clone());
        });
    }

    // Bevy compiles a pipeline on its task pools, and the clouds' are asked for only once their
    // camera is seen: the frames are counted from when none is waiting. The render world says so
    // from its own thread, where Bevy moves it as the app is first cleaned up (bevy_render 0.20.1,
    // `src/pipelined_rendering.rs:156-166`), so it is asked now, while it is still the app's.
    let waiting = Arc::new(AtomicBool::new(true));
    let told = waiting.clone();
    world.app_mut().unwrap().sub_app_mut(RenderApp).add_systems(
        Render,
        (move |cache: Res<PipelineCache>| {
            told.store(cache.waiting_pipelines().next().is_some(), Ordering::Relaxed);
        })
        .in_set(RenderSystems::Cleanup),
    );
    let started = Instant::now();
    let mut frames = 0;
    while frames < FRAMES || read.lock().unwrap().is_none() {
        assert!(started.elapsed() < Duration::from_secs(180), "drawn in time");
        if !world.update_bevy().unwrap() {
            continue;
        }
        frames = if waiting.load(Ordering::Relaxed) { 0 } else { frames + 1 };
    }
    let bytes = read.lock().unwrap().take().unwrap();
    assert_eq!(bytes.len(), (SIZE * SIZE * 4) as usize, "a row is 256 bytes, so none padded");
    Picture(bytes.as_chunks::<4>().0.to_vec())
}

/// The way `elevation` degrees over the horizon and `around` degrees from +Z toward +X.
fn way(elevation: f32, around: f32) -> Vec3 {
    let (elevation, around) = (elevation.to_radians(), around.to_radians());
    Vec3::new(elevation.cos() * around.sin(), elevation.sin(), elevation.cos() * around.cos())
}

/// A night with no stars, which would put a dot where a pixel is read.
fn starless() -> Sky {
    Sky { stars: 0.0, ..Sky::default() }
}

/// A sun of a clear day's light shining from `toward`.
fn sun(toward: Vec3, sun: Sun) -> Light {
    Light { toward, lux: 100_000.0, color: Color::WHITE, sun: Some(sun), moon: None }
}

/// A moon of a full moon's light shining from `toward`, in a pale blue: its disk is in its own
/// Color.
fn moon(toward: Vec3, moon: Moon) -> Light {
    Light { toward, lux: 0.3, color: Color::srgb(0.6, 0.7, 1.0), sun: None, moon: Some(moon) }
}

/// The middle pixel, where the camera looks.
const MIDDLE: u32 = SIZE / 2;

/// How far apart two pixels are, in their largest byte's difference.
fn apart(a: [u8; 4], b: [u8; 4]) -> u8 {
    (0..3).map(|channel| a[channel].abs_diff(b[channel])).max().unwrap()
}

/// A clear night shows a full moon in its own Color, not its light's: what it adds over the sky,
/// which the air in front of it still shows, as the sky beside it shows.
#[test]
#[ignore = "draws on the GPU: run with --ignored"]
fn a_clear_night_shows_the_moon_in_its_own_color() {
    let toward = way(30.0, 0.0);
    let orange = Moon {
        disk_size: 12.0,
        disk_brightness: 0.5,
        color: Color::srgb(1.0, 0.5, 0.25),
        through_the_air: false,
    };
    let picture = drawn(&Scene {
        from: Vec3::new(0.0, 2.0, 0.0),
        looking: toward,
        fov: 40.0,
        sky: starless(),
        clouds: None,
        lights: vec![sun(-toward, Sun::default()), moon(toward, orange)],
    });

    // The disk is 6 degrees across its radius, 9.6 pixels: 13 aside is the sky past its rim.
    let seen = picture.linear(MIDDLE, MIDDLE);
    let beside = picture.linear(MIDDLE + 13, MIDDLE);
    let added = seen - beside;
    assert!(added.x > 0.15 && added.x > 5.0 * beside.x, "bright on the night: {seen} by {beside}");
    let own = Color::srgb(1.0, 0.5, 0.25).to_linear();
    assert!((added.y / added.x - own.green).abs() < 0.03, "its own green: {added}");
    assert!((added.z / added.x - own.blue).abs() < 0.02, "its own blue: {added}");
}

/// A half moon's dark half shows the sky behind it, as dark as the sky beside the disk: no glow of
/// its own.
#[test]
#[ignore = "draws on the GPU: run with --ignored"]
fn a_moons_dark_side_shows_the_sky() {
    let toward = way(30.0, 0.0);
    let disk = Moon { disk_size: 12.0, through_the_air: false, ..Moon::default() };
    // At a right angle to the moon, under it: its lower half is lit, its upper half dark.
    let picture = drawn(&Scene {
        from: Vec3::new(0.0, 2.0, 0.0),
        looking: toward,
        fov: 40.0,
        sky: starless(),
        clouds: None,
        lights: vec![sun(way(-60.0, 0.0), Sun::default()), moon(toward, disk)],
    });

    // The disk is 6 degrees across its radius, 9.6 pixels: 6 up is inside its dark half, 13 aside
    // is the sky past its rim, as high.
    let lit = picture.at(MIDDLE, MIDDLE + 6);
    let dark = picture.at(MIDDLE, MIDDLE - 6);
    let beside = picture.at(MIDDLE + 13, MIDDLE - 6);
    assert!(apart(lit, beside) > 40, "the lit half shows: {lit:?} by {beside:?}");
    assert!(apart(dark, beside) <= 2, "the dark half is the sky: {dark:?} by {beside:?}");
}

/// An opaque cloud in front of the moon hides it: the cloud looks the same with the disk drawn
/// and with none; with no cloud the disk shows.
#[test]
#[ignore = "draws on the GPU: run with --ignored"]
fn an_opaque_cloud_hides_the_moon() {
    let toward = way(45.0, 0.0);
    let scene = |brightness: f32, clouds: Option<Clouds>| Scene {
        from: Vec3::new(0.0, 2.0, 0.0),
        looking: toward,
        fov: 40.0,
        sky: starless(),
        clouds,
        lights: vec![
            sun(-toward, Sun::default()),
            moon(toward, Moon { disk_size: 12.0, disk_brightness: brightness, ..Moon::default() }),
        ],
    };
    let thick =
        Clouds { coverage: 1.0, density: 4.0, wind: bevy_math::Vec2::ZERO, ..Clouds::default() };

    let clear = drawn(&scene(2.0, None));
    assert!(apart(clear.at(MIDDLE, MIDDLE), clear.at(2, 2)) > 100, "the disk shows with no cloud");
    let shown = drawn(&scene(2.0, Some(thick.clone())));
    let hidden = drawn(&scene(0.0, Some(thick)));
    let (with, without) = (shown.at(MIDDLE, MIDDLE), hidden.at(MIDDLE, MIDDLE));
    assert!(apart(with, without) <= 2, "the cloud hides the disk: {with:?} by {without:?}");
}

/// An opaque cloud in front of the sun hides its disk: the cloud looks the same with the disk
/// drawn and with none.
#[test]
#[ignore = "draws on the GPU: run with --ignored"]
fn an_opaque_cloud_hides_the_sun() {
    let toward = way(45.0, 0.0);
    let scene = |brightness: f32| Scene {
        from: Vec3::new(0.0, 2.0, 0.0),
        looking: toward,
        fov: 40.0,
        sky: Sky::default(),
        clouds: Some(Clouds {
            coverage: 1.0,
            density: 4.0,
            wind: bevy_math::Vec2::ZERO,
            ..Clouds::default()
        }),
        lights: vec![sun(
            toward,
            Sun { disk_size: 6.0, disk_brightness: brightness, glare: 0.0, ..Sun::default() },
        )],
    };
    let (shown, hidden) = (drawn(&scene(1.0)), drawn(&scene(0.0)));
    let (with, without) = (shown.at(MIDDLE, MIDDLE), hidden.at(MIDDLE, MIDDLE));
    assert!(apart(with, without) <= 2, "the cloud hides the disk: {with:?} by {without:?}");
}

/// A sun going through the air whose middle is on the horizon shows the top of its disk, brighter
/// than the sky beside it.
#[test]
#[ignore = "draws on the GPU: run with --ignored"]
fn a_sun_half_under_the_horizon_shows_its_top() {
    let picture = drawn(&Scene {
        from: Vec3::new(0.0, 2.0, 0.0),
        looking: way(0.0, 0.0),
        fov: 20.0,
        sky: Sky::default(),
        clouds: None,
        lights: vec![sun(way(0.0, 0.0), Sun { disk_size: 4.0, glare: 0.0, ..Sun::default() })],
    });

    // 3.2 pixels a degree: 1 degree up is inside the disk's top, 15 aside the sky past its rim.
    let top = picture.luminance(MIDDLE, MIDDLE - 3);
    let beside = picture.luminance(MIDDLE + 15, MIDDLE - 3);
    assert!(top > 2.0 * beside, "the top of the disk shows: {top} by {beside}");
}
