//! A material drawn with an image imported again binds the texture the image is now, whichever kind
//! of material draws it: a sliced or tiled sprite's, and a 2D mesh's, as well as the 3D ones.

use std::path::Path;
use std::time::Duration;

use bevy_asset::{AssetApp as _, AssetEvent, Assets, Handle};
use bevy_ecs::message::Messages;
use bevy_image::Image;
use bevy_sprite::{Sprite, SpriteImageMode, TextureSlicer};
use bevy_sprite_render::{ColorMaterial, SpriteMeshMaterial};

use crate::import::{ImportCompression, ImportSettings};
use crate::world::{AbyssWorld, WorldSetup};

/// A PNG 4 by 4 of one color.
fn png(path: &Path, color: [u8; 3]) {
    std::fs::create_dir_all(path.parent().unwrap()).unwrap();
    image::RgbaImage::from_pixel(4, 4, image::Rgba([color[0], color[1], color[2], 255]))
        .save(path)
        .unwrap();
}

/// The changes to materials of kind `M` said since the last update.
fn changes<M: bevy_asset::Asset>(world: &AbyssWorld) -> Vec<AssetEvent<M>> {
    world
        .bevy_world()
        .resource::<Messages<AssetEvent<M>>>()
        .iter_current_update_messages()
        .copied()
        .collect()
}

/// A sliced sprite's material and a 2D mesh's, drawn with an image as it is imported again, are
/// marked changed, so each binds the texture the image is now, as a paint program saving over the
/// file shows; a sprite's drawn with another image is not.
#[test]
fn a_sprites_and_a_2d_meshs_material_are_bound_again_as_their_image_is_imported() {
    let root = std::env::temp_dir().join("abyss-rebind-2d");
    let _ = std::fs::remove_dir_all(&root);
    png(&root.join("assets/tiles/stone.png"), [255, 0, 0]);
    png(&root.join("assets/tiles/grass.png"), [0, 255, 0]);
    let mut world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    let app = world.app_mut().unwrap();
    app.init_asset::<SpriteMeshMaterial>();
    app.init_asset::<ColorMaterial>();

    let stone = world.load_image("tiles/stone.png").unwrap();
    let grass = world.load_image("tiles/grass.png").unwrap();
    let stone: Handle<Image> = world.assets().image(stone).unwrap();
    let grass: Handle<Image> = world.assets().image(grass).unwrap();
    let deadline = std::time::Instant::now() + Duration::from_secs(10);
    while std::time::Instant::now() < deadline
        && [&stone, &grass]
            .iter()
            .any(|image| world.bevy_world().resource::<Assets<Image>>().get(*image).is_none())
    {
        world.update_bevy().unwrap();
        world.tick();
        std::thread::sleep(Duration::from_millis(2));
    }

    let sliced = |image: &Handle<Image>| {
        SpriteMeshMaterial::from_sprite(Sprite {
            image: image.clone(),
            image_mode: SpriteImageMode::Sliced(TextureSlicer::default()),
            ..Sprite::default()
        })
    };
    let bevy = world.bevy_world_mut();
    let sprite = bevy.resource_mut::<Assets<SpriteMeshMaterial>>().add(sliced(&stone));
    let other = bevy.resource_mut::<Assets<SpriteMeshMaterial>>().add(sliced(&grass));
    let mesh = bevy
        .resource_mut::<Assets<ColorMaterial>>()
        .add(ColorMaterial { texture: Some(stone.clone()), ..ColorMaterial::default() });
    world.update_bevy().unwrap();
    world.bevy_world_mut().resource_mut::<Messages<AssetEvent<SpriteMeshMaterial>>>().clear();
    world.bevy_world_mut().resource_mut::<Messages<AssetEvent<ColorMaterial>>>().clear();

    // The stone saved over and imported again.
    png(&root.join("assets/tiles/stone.png"), [0, 0, 255]);
    let settings = ImportSettings {
        compression: ImportCompression::Uncompressed as u32,
        ..Default::default()
    };
    let artifact = root.join("cache/stone.ktx2");
    std::fs::create_dir_all(artifact.parent().unwrap()).unwrap();
    crate::texture::import(&root.join("assets/tiles/stone.png"), &settings, &artifact).unwrap();
    world.use_imported("tiles/stone.png", &artifact, settings).unwrap();
    world.update_bevy().unwrap();

    assert_eq!(changes::<SpriteMeshMaterial>(&world), [AssetEvent::Modified { id: sprite.id() }]);
    assert_eq!(changes::<ColorMaterial>(&world), [AssetEvent::Modified { id: mesh.id() }]);
    assert!(world.bevy_world().resource::<Assets<SpriteMeshMaterial>>().contains(&other));
    let _ = std::fs::remove_dir_all(root);
}
