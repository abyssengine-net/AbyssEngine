//! The GPU's time over a picture drawn on this machine's GPU, which no test of the records sees, as
//! only a device measures it: a camera's passes told under it, named for where it draws, and the
//! triangles counted where the device counts them. It needs a GPU, so a plain `cargo test` leaves
//! it out; `tools/build.ps1` runs it with the sky's pictures
//! (`cargo test -p abyss-core --lib pictures -- --ignored`).

use bevy_asset::Assets;
use bevy_camera::{Camera3d, RenderTarget};
use bevy_ecs::name::Name;
use bevy_image::Image;
use bevy_light::DirectionalLight;
use bevy_math::Vec3;
use bevy_mesh::{Mesh, Mesh3d};
use bevy_pbr::{MeshMaterial3d, StandardMaterial};
use bevy_render::render_resource::TextureFormat;
use bevy_shape::Cuboid;
use bevy_transform::components::Transform;

use super::*;
use crate::render::RenderSpec;
use crate::sky::Sky;
use crate::world::{AbyssWorld, AssetSpec, WorldSetup};

/// A frame drawn while the GPU is timed is told once its times are read back: the camera's span,
/// named for the picture it draws into and by the camera's name, with its passes under it, the
/// sky's among them; the opaque pass's triangles counted where the device counts them. A device
/// that cannot time the GPU says so, and nothing is told of its passes.
#[test]
#[ignore = "draws on the GPU: run with --ignored"]
fn a_drawn_frames_passes_are_timed_under_its_camera() {
    let _serial = serial();
    let folder = std::env::temp_dir().join(format!("abyss-gpu-times-{}", std::process::id()));
    std::fs::create_dir_all(&folder).unwrap();
    let setup = WorldSetup {
        assets: Some(AssetSpec { root: Some(folder.to_string_lossy().into_owned()) }),
        rendering: Some(RenderSpec::default()),
        ..WorldSetup::default()
    };

    // Drawn into an image as the sky's pictures are, with the profile installed as a host's run
    // installs it, every plugin in.
    let mut world = AbyssWorld::built(&setup, |_| {});
    crate::profile::install(world.app_mut().unwrap());
    {
        let bevy = world.bevy_world_mut();
        let target = Image::new_target_texture(64, 64, TextureFormat::Rgba8UnormSrgb, None);
        let target = bevy.resource_mut::<Assets<Image>>().add(target);
        bevy.spawn((
            Camera3d::default(),
            RenderTarget::Image(ImageRenderTarget { handle: target, scale_factor: 1.0 }),
            Transform::from_xyz(0.0, 0.5, 4.0).looking_at(Vec3::ZERO, Vec3::Y),
            Sky::default(),
            Name::new("Picture camera"),
        ));
        let mesh = bevy.resource_mut::<Assets<Mesh>>().add(Cuboid::default());
        let material =
            bevy.resource_mut::<Assets<StandardMaterial>>().add(StandardMaterial::default());
        bevy.spawn((Mesh3d(mesh), MeshMaterial3d(material), Transform::default()));
        bevy.spawn((
            DirectionalLight::default(),
            Transform::default().looking_to(Vec3::new(-1.0, -1.0, -1.0), Vec3::Y),
        ));
        set_recording(bevy, true);
        set_gpu(bevy, true);
    }

    // The times come a few frames after their frame, and the first frames draw what their
    // pipelines are compiled for so far: read until one drew the cube and the sky, its triangles
    // counted where the device counts them. On a device that cannot time the GPU, a while of
    // frames tells nothing.
    let started = std::time::Instant::now();
    let mut names = Vec::new();
    let mut read = Read::default();
    let whole = loop {
        let counts = read.about.iter().any(|(flags, _)| flags & COUNTS != 0);
        if let Some(whole) = read.gpu.iter().find_map(|(_, spans)| drawn(spans, counts)) {
            break Some(whole);
        }
        let untimed = read.about.iter().any(|(flags, _)| flags & TIMES == 0);
        let waited = started.elapsed();
        if untimed && waited > Duration::from_secs(20) {
            break None;
        }
        assert!(
            waited < Duration::from_secs(180),
            "a whole frame's times told: {:?}",
            read.gpu.last()
        );
        world.update_bevy().unwrap();
        read_into(world.bevy_world(), &mut names, &mut read);
    };

    let [(flags, backend)] = read.about.as_slice() else {
        panic!("what the device can tell is told once: {:?}", read.about);
    };
    let Some((camera, pass)) = whole else {
        assert!(read.gpu.is_empty(), "no GPU times on {backend}");
        return;
    };
    assert_eq!(flags & TIMES, TIMES);
    assert_eq!(
        (camera.name.as_str(), camera.detail.as_deref(), camera.parent),
        ("Render texture", Some("Picture camera"), None),
    );
    assert!(camera.ns > 0, "the camera's time measured");
    assert!(pass.ns <= camera.ns, "a pass inside its camera's time");
    if flags & COUNTS != 0 {
        assert_eq!(pass.flags & TRIANGLES, TRIANGLES, "the opaque pass's triangles counted");
    }
}

/// A frame's camera span and its opaque pass, where the frame drew the cube and the sky under its
/// camera, and the cube's triangles where they are `counted`.
fn drawn(spans: &[Told], counted: bool) -> Option<(&Told, &Told)> {
    let at = spans.iter().position(|span| span.flags & CAMERA != 0)?;
    let under = |name: &str| spans.iter().find(|span| span.name == name && span.parent == Some(at));
    let pass = under("main_opaque_pass_3d")?;
    under("abyss_sky")?;
    (!counted || pass.triangles > 0).then_some((&spans[at], pass))
}
