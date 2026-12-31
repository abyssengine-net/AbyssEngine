//! Mirrored meshes drawn on this machine's GPU and read back: what no test of the copies sees, that
//! the renderer draws a mirrored one-sided surface's outside as it draws one not mirrored, and
//! culls its inside. It needs a GPU, so a plain `cargo test` leaves it out; `tools/build.ps1` runs
//! it with the sky's pictures (`cargo test -p abyss-core --lib pictures -- --ignored`).

use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

use bevy_asset::Handle;
use bevy_camera::{
    Camera, Camera3d, ClearColorConfig, ImageRenderTarget, PerspectiveProjection, Projection,
    RenderTarget,
};
use bevy_color::Color;
use bevy_core_pipeline::tonemapping::{DebandDither, Tonemapping};
use bevy_ecs::observer::On;
use bevy_ecs::schedule::IntoScheduleConfigs;
use bevy_image::Image;
use bevy_math::{Quat, Vec3};
use bevy_render::gpu_readback::{Readback, ReadbackComplete};
use bevy_render::render_resource::{PipelineCache, TextureFormat, TextureUsages};
use bevy_render::view::Msaa;
use bevy_render::{Render, RenderApp, RenderSystems};
use bevy_transform::components::Transform;

use super::*;
use crate::primitive::Primitive;
use crate::render::RenderSpec;
use crate::surface::surface;
use crate::world::{AbyssWorld, AssetSpec, WorldSetup};

/// How many pixels across and down the picture is.
const SIZE: u32 = 64;

/// How many frames the picture is drawn for, after the last of its pipelines is compiled, before it
/// is read: a copy made on one frame is drawn from the next.
const FRAMES: u32 = 10;

/// `quads`, each one-sided, unlit red and put where its transform says, seen by a camera at
/// `(0, 0, 5)` looking along `-Z`, 40 degrees high, on black; drawn on this machine's GPU and read
/// back, row by row from the top, each pixel its sRGB bytes.
fn drawn(quads: &[Transform]) -> Vec<[u8; 4]> {
    let folder = std::env::temp_dir().join(format!("abyss-mirrors-{}", std::process::id()));
    std::fs::create_dir_all(&folder).unwrap();
    let setup = WorldSetup {
        assets: Some(AssetSpec { root: Some(folder.to_string_lossy().into_owned()) }),
        rendering: Some(RenderSpec { camera_msaa: Some(Msaa::Off), ..RenderSpec::default() }),
        ..WorldSetup::default()
    };
    // With no game's plugins, and no window, as the sky's pictures are drawn.
    let mut world = AbyssWorld::built(&setup, |_| {});

    let read = Arc::new(Mutex::new(None::<Vec<u8>>));
    {
        let bevy = world.bevy_world_mut();
        let mut target = Image::new_target_texture(SIZE, SIZE, TextureFormat::Rgba8UnormSrgb, None);
        target.texture_descriptor.usage |= TextureUsages::COPY_SRC;
        let target: Handle<Image> = bevy.resource_mut::<Assets<Image>>().add(target);

        bevy.spawn((
            Camera3d::default(),
            Camera {
                order: 10,
                clear_color: ClearColorConfig::Custom(Color::BLACK),
                ..Camera::default()
            },
            RenderTarget::Image(ImageRenderTarget { handle: target.clone(), scale_factor: 1.0 }),
            Msaa::Off,
            Tonemapping::None,
            DebandDither::Disabled,
            Projection::Perspective(PerspectiveProjection {
                fov: 40_f32.to_radians(),
                ..PerspectiveProjection::default()
            }),
            Transform::from_xyz(0.0, 0.0, 5.0).looking_to(Vec3::NEG_Z, Vec3::Y),
        ));

        let mesh = bevy.resource_mut::<Assets<bevy_mesh::Mesh>>().add(Primitive::Quad.mesh());
        let red = StandardMaterial {
            base_color: Color::srgb(1.0, 0.0, 0.0),
            unlit: true,
            ..StandardMaterial::default()
        };
        let material = bevy.resource_mut::<Assets<SurfaceMaterial>>().add(surface(red, false));
        for &quad in quads {
            bevy.spawn((Mesh3d(mesh.clone()), MeshMaterial3d(material.clone()), quad));
        }

        let kept = read.clone();
        bevy.spawn(Readback::texture(target)).observe(move |done: On<ReadbackComplete>| {
            *kept.lock().unwrap() = Some(done.data.clone());
        });
    }

    // Counted from when no pipeline is waiting to be compiled, as the sky's pictures are, asked
    // while the render world is still the app's.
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
    bytes.as_chunks::<4>().0.to_vec()
}

/// Whether the pixel `x` across the middle row is the quads' red rather than the black behind.
fn red_at(picture: &[[u8; 4]], x: u32) -> bool {
    let [r, g, b, _] = picture[(SIZE / 2 * SIZE + x) as usize];
    r > 200 && g < 40 && b < 40
}

/// A one-sided quad mirrored by its scale is drawn facing the camera as one not mirrored is, and
/// one mirrored and turned away is not drawn: the side culled is the inside, as a mirror shows it.
/// Without the copy the first would show its culled back, the black behind it.
#[test]
#[ignore = "draws on the GPU: run with --ignored"]
fn a_mirrored_one_sided_quad_is_drawn_from_the_side_it_shows() {
    let quad = |x: f32, mirrored: bool, turned: bool| {
        let flip = if mirrored { -0.8 } else { 0.8 };
        let turn = if turned { core::f32::consts::PI } else { 0.0 };
        Transform::from_xyz(x, 0.0, 0.0)
            .with_rotation(Quat::from_rotation_y(turn))
            .with_scale(Vec3::new(flip, 0.8, 0.8))
    };
    let picture = drawn(&[quad(-1.2, true, false), quad(0.0, false, false), quad(1.2, true, true)]);

    // 5 away and 40 degrees high, 1.2 aside is 21 pixels from the middle, and each quad
    // reaches 7 pixels either side of its own.
    assert!(red_at(&picture, SIZE / 2 - 21), "mirrored, facing the camera");
    assert!(red_at(&picture, SIZE / 2), "not mirrored");
    assert!(!red_at(&picture, SIZE / 2 + 21), "mirrored, turned away");
}
