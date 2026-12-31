//! A material whose image cannot be read is drawn without it, and with it again as it arrives.

use std::path::{Path, PathBuf};

use bevy_asset::Assets;
use bevy_pbr::StandardMaterial;
use serde_json::json;

use super::{AssetState, MaterialSpec, NO_ASSET};
use crate::import::{ImportCompression, ImportSettings};
use crate::surface::SurfaceMaterial;
use crate::world::{AbyssWorld, WorldSetup};

/// A world reading a project folder of its own, with `textures/brick.png` in it and the face's
/// picture not, and `materials/face.mat` naming both.
fn project(name: &str) -> (AbyssWorld, PathBuf) {
    let root = std::env::temp_dir().join(format!("abyss-unread-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    let assets = root.join("assets");
    png(&assets.join("textures/brick.png"));
    write_material(&root, "face.mat");

    let world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    (world, root)
}

/// Writes `materials/<name>`, its base color the face's picture and its normal map the brick.
fn write_material(root: &Path, name: &str) {
    let file = json!({
        "abyssMaterial": 1,
        "values": { "base_color": [1, 0.5, 0.5, 1] },
        "textures": { "base_color": "textures/face.png", "normal_map": "textures/brick.png" },
    });
    let path = root.join("assets").join("materials").join(name);
    std::fs::create_dir_all(path.parent().unwrap()).unwrap();
    std::fs::write(path, file.to_string()).unwrap();
}

fn png(path: &Path) {
    std::fs::create_dir_all(path.parent().unwrap()).unwrap();
    image::RgbaImage::from_fn(8, 8, |x, y| image::Rgba([(x * 30) as u8, (y * 30) as u8, 0, 255]))
        .save(path)
        .unwrap();
}

fn settings() -> ImportSettings {
    ImportSettings { compression: ImportCompression::Uncompressed as u32, ..Default::default() }
}

/// Runs frames until `done` says so, or ten seconds have gone.
fn until(world: &mut AbyssWorld, done: impl Fn(&mut AbyssWorld) -> bool) {
    let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);
    while std::time::Instant::now() < deadline && !done(world) {
        world.update_bevy().unwrap();
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    assert!(done(world), "not in ten seconds");
}

/// The standard material Bevy draws a material with.
fn drawn(world: &AbyssWorld, material: u64) -> StandardMaterial {
    let handle = world.assets().material(material).unwrap();
    world.bevy_world().resource::<Assets<SurfaceMaterial>>().get(&handle).unwrap().base.clone()
}

/// The image a material file names for its base color, by the id the world knows it by.
fn face(world: &mut AbyssWorld, material: u64) -> u64 {
    world.material_spec(material).unwrap().base_color_texture
}

/// A material naming an image whose file is not there is drawn without it, its other image kept,
/// while the engine still says it names it; the image put there and imported, it is drawn with it.
#[test]
fn a_material_whose_image_cannot_be_read_is_drawn_without_it_until_it_can_be() {
    let (mut world, root) = project("drawn-without");
    let material = world.load_material("materials/face.mat").unwrap();
    let image = face(&mut world, material);
    assert_ne!(image, NO_ASSET, "the file names it");

    until(&mut world, |world| world.asset_state(image).unwrap() == AssetState::Failed);
    until(&mut world, |world| drawn(world, material).base_color_texture.is_none());
    let without = drawn(&world, material);
    assert!(without.normal_map_texture.is_some(), "the image that is there is kept");
    assert_eq!(face(&mut world, material), image, "and the engine says what the file says");

    // A second material naming it after it failed is drawn without it too.
    write_material(&root, "other.mat");
    let other = world.load_material("materials/other.mat").unwrap();
    until(&mut world, |world| drawn(world, other).base_color_texture.is_none());

    let source = root.join("assets/textures/face.png");
    png(&source);
    let artifact = root.join("cache/face.ktx2");
    crate::texture::import(&source, &settings(), &artifact).unwrap();
    world.use_imported("textures/face.png", &artifact, settings()).unwrap();

    let id = |world: &AbyssWorld| world.assets().image(image).unwrap().id();
    until(&mut world, |world| {
        drawn(world, material).base_color_texture.as_ref().map(bevy_asset::Handle::id)
            == Some(id(world))
    });
    until(&mut world, |world| {
        drawn(world, other).base_color_texture.as_ref().map(bevy_asset::Handle::id)
            == Some(id(world))
    });
    assert!(drawn(&world, material).normal_map_texture.is_some());
}

/// A material changed while its image could not be read keeps what it was changed to as the image
/// arrives.
#[test]
fn a_material_changed_meanwhile_keeps_what_it_was_changed_to() {
    let (mut world, root) = project("changed-meanwhile");
    let material = world.load_material("materials/face.mat").unwrap();
    let image = face(&mut world, material);
    until(&mut world, |world| world.asset_state(image).unwrap() == AssetState::Failed);
    until(&mut world, |world| drawn(world, material).base_color_texture.is_none());

    let brick = world.load_image("textures/brick.png").unwrap();
    until(&mut world, |world| world.asset_state(brick).unwrap() == AssetState::Loaded);
    let spec = MaterialSpec { base_color_texture: brick, ..world.material_spec(material).unwrap() };
    world.update_material(material, &spec).unwrap();
    for _ in 0..3 {
        world.update_bevy().unwrap();
    }

    let source = root.join("assets/textures/face.png");
    png(&source);
    let artifact = root.join("cache/face.ktx2");
    crate::texture::import(&source, &settings(), &artifact).unwrap();
    world.use_imported("textures/face.png", &artifact, settings()).unwrap();
    for _ in 0..5 {
        world.update_bevy().unwrap();
    }

    let brick = world.assets().image(brick).unwrap().id();
    assert_eq!(
        drawn(&world, material).base_color_texture.as_ref().map(bevy_asset::Handle::id),
        Some(brick)
    );
}
