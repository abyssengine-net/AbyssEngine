//! Vertex colors drawn on this machine's GPU and read back: what no test of the pipelines'
//! descriptions sees, that wgpu takes a pipeline with the colors left out, in the main pass and the
//! prepass, and the renderer draws a material's color untinted by them. It needs a GPU, so a plain
//! `cargo test` leaves it out; `tools/build.ps1` runs it with the sky's pictures
//! (`cargo test -p abyss-core --lib pictures -- --ignored`).

use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

use bevy_asset::{Assets, Handle};
use bevy_camera::{
    Camera, Camera3d, ClearColorConfig, ImageRenderTarget, PerspectiveProjection, Projection,
    RenderTarget,
};
use bevy_color::Color;
use bevy_core_pipeline::prepass::DepthPrepass;
use bevy_core_pipeline::tonemapping::{DebandDither, Tonemapping};
use bevy_ecs::observer::On;
use bevy_ecs::schedule::IntoScheduleConfigs;
use bevy_ecs::system::Res;
use bevy_image::Image;
use bevy_math::Vec3;
use bevy_mesh::Mesh3d;
use bevy_pbr::MeshMaterial3d;
use bevy_render::gpu_readback::{Readback, ReadbackComplete};
use bevy_render::render_resource::{PipelineCache, TextureFormat, TextureUsages};
use bevy_render::view::Msaa;
use bevy_render::{Render, RenderApp, RenderSystems};
use bevy_transform::components::Transform;

use super::*;
use crate::primitive::Primitive;
use crate::render::RenderSpec;
use crate::world::{AbyssWorld, AssetSpec, WorldSetup};

/// How many pixels across and down the picture is.
const SIZE: u32 = 64;

/// How many frames the picture is drawn for, after the last of its pipelines is compiled, before it
/// is read.
const FRAMES: u32 = 10;

/// Two quads whose corners are green, each drawn with an unlit white surface material, the left's
/// asking for vertex colors and the right's not, seen by a camera at `(0, 0, 5)` with a depth
/// prepass, on black; drawn on this machine's GPU and read back, row by row from the top, each
/// pixel its sRGB bytes.
fn drawn() -> Vec<[u8; 4]> {
    let folder = std::env::temp_dir().join(format!("abyss-vertex-colors-{}", std::process::id()));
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
            DepthPrepass,
            Projection::Perspective(PerspectiveProjection {
                fov: 40_f32.to_radians(),
                ..PerspectiveProjection::default()
            }),
            Transform::from_xyz(0.0, 0.0, 5.0).looking_to(Vec3::NEG_Z, Vec3::Y),
        ));

        let mut quad = Primitive::Quad.mesh();
        let corners = quad.count_vertices();
        quad.insert_attribute(Mesh::ATTRIBUTE_COLOR, vec![[0.0, 1.0, 0.0, 1.0]; corners]);
        let quad = bevy.resource_mut::<Assets<Mesh>>().add(quad);
        let white = StandardMaterial {
            base_color: Color::WHITE,
            unlit: true,
            ..StandardMaterial::default()
        };
        for (x, vertex_colors) in [(-0.8, true), (0.8, false)] {
            let material = bevy
                .resource_mut::<Assets<SurfaceMaterial>>()
                .add(surface(white.clone(), vertex_colors));
            bevy.spawn((
                Mesh3d(quad.clone()),
                MeshMaterial3d(material),
                Transform::from_xyz(x, 0.0, 0.0).with_scale(Vec3::splat(1.2)),
            ));
        }

        let kept = read.clone();
        bevy.spawn(Readback::texture(target)).observe(move |done: On<ReadbackComplete>| {
            *kept.lock().unwrap() = Some(done.data.clone());
        });
    }

    // Counted from when no pipeline is waiting to be compiled, as the sky's pictures are.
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

/// The quad that asks is drawn green, its white times its corners' green, and the one that does
/// not is drawn white, its corners' colors left out of both its passes.
#[test]
#[ignore = "draws on the GPU: run with --ignored"]
fn only_a_material_that_asks_is_tinted_by_vertex_colors() {
    let picture = drawn();
    let at = |x: u32| picture[(SIZE / 2 * SIZE + x) as usize];

    let [r, g, b, _] = at(SIZE / 4);
    assert!(r < 40 && g > 200 && b < 40, "the left quad, which asks, is green: {:?}", at(SIZE / 4));
    let [r, g, b, _] = at(SIZE * 3 / 4);
    assert!(
        r > 200 && g > 200 && b > 200,
        "the right one, which does not, is white: {:?}",
        at(SIZE * 3 / 4)
    );
}
