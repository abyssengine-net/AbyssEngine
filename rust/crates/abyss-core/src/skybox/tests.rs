//! A camera's Skybox: offered and written by its own name, over Bevy's; Bevy's given while its
//! cubemap is in hand and only then; its image read as the cubemap its file is imported as, never
//! the flat image, and kept by its file; told and read back as a game gives it, and refused where it
//! cannot be drawn.

use std::path::{Path, PathBuf};

use bevy_asset::Assets;
use bevy_camera::Camera3d;
use bevy_ecs::change_detection::DetectChanges as _;
use bevy_ecs::entity::Entity;
use bevy_image::Image;
use bevy_math::Quat;

use super::{CameraSkybox, IMAGE_CHOICE, Skybox};
use crate::asset::AssetState;
use crate::error::AbyssError;
use crate::import::{ImportSettings, ImportTextureType};
use crate::world::{AbyssWorld, WorldSetup};

/// The day's sky the tests' projects hold.
const DAY: &str = "skies/day.png";

/// A project of its own, its assets holding a panorama, `skies/day.png`, and a world reading them.
fn project(name: &str) -> (AbyssWorld, PathBuf) {
    let root = std::env::temp_dir().join(format!("abyss-skybox-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets/skies")).unwrap();
    image::RgbImage::from_fn(64, 32, |x, _| image::Rgb([x as u8 * 4, 120, 200]))
        .save(root.join("assets").join(DAY))
        .unwrap();
    let assets = root.join("assets");
    let world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    (world, root)
}

/// Settings importing an image as a cubemap.
fn cubemap() -> ImportSettings {
    ImportSettings { texture_type: ImportTextureType::Cubemap as u32, ..Default::default() }
}

/// Imports the day's sky as `settings` say, and tells the world, as the editor does.
fn imported(world: &mut AbyssWorld, root: &Path, settings: ImportSettings) {
    let artifact = root.join(format!("cache/day-{}.ktx2", settings.texture_type));
    crate::texture::import(&root.join("assets").join(DAY), &settings, &artifact).unwrap();
    world.use_imported(DAY, &artifact, settings).unwrap();
}

/// `count` frames.
fn frames(world: &mut AbyssWorld, count: u32) {
    for _ in 0..count {
        world.update_bevy().unwrap();
        world.tick();
    }
}

fn camera(world: &mut AbyssWorld) -> Entity {
    world.bevy_world_mut().spawn(Camera3d::default()).id()
}

/// The day's sky, as a game gives one.
fn day(world: &mut AbyssWorld, brightness: f32, turn: f32) -> CameraSkybox {
    CameraSkybox { image: world.load_cubemap(DAY).unwrap(), brightness, turn }
}

/// Gives `camera` the day's sky, as bright and as turned as asked, and says what it was given.
fn tell(world: &mut AbyssWorld, camera: Entity, brightness: f32, turn: f32) -> CameraSkybox {
    let sky = day(world, brightness, turn);
    world.set_skybox_of(camera.to_bits(), Some(&sky)).unwrap();
    sky
}

/// Bevy's skybox on `camera`, as the engine gave it.
fn drawn(world: &AbyssWorld, camera: Entity) -> Option<&bevy_light::Skybox> {
    world.bevy_world().get::<bevy_light::Skybox>(camera)
}

/// The inspector's Add Component offers one Skybox, the engine's, which starts at a clear day's
/// brightness, unturned; a scene writes it by its short name, though Bevy's has the same.
#[test]
fn a_skybox_is_offered_and_written_by_its_own_name() {
    let (mut world, _) = project("named");
    let offered: Vec<String> =
        world.addable_components().unwrap().into_iter().map(|(name, _)| name).collect();
    let skyboxes: Vec<&String> = offered.iter().filter(|name| name.contains("Skybox")).collect();
    assert_eq!(skyboxes, ["Skybox"], "offered by the name that finds it, though Bevy has one too");

    let skybox = world.component_by_name("Skybox").unwrap();
    let camera = camera(&mut world);
    assert!(world.add_component(camera.to_bits(), skybox).unwrap());
    assert_eq!(world.bevy_world().get::<Skybox>(camera), Some(&Skybox::default()));
    assert_eq!(Skybox::default().brightness, 1000.0);
    assert_eq!(world.component_name(skybox).as_deref(), Some("Skybox"));
}

/// A camera's Skybox is drawn by Bevy's only while its cubemap is in hand: none before the file is
/// imported, Bevy's once the cubemap lands, as bright and as turned as the Skybox says, the cubemap
/// loaded then and only then; none again once the file is imported flat, and none once the Skybox
/// is taken away.
#[test]
fn bevys_skybox_is_given_only_while_its_cubemap_is_in_hand() {
    let (mut world, root) = project("drawn");
    let camera = camera(&mut world);
    let sky = tell(&mut world, camera, 500.0, 90.0);
    frames(&mut world, 2);
    assert!(drawn(&world, camera).is_none(), "no cubemap yet");
    assert_eq!(world.asset_state(sky.image).unwrap(), AssetState::NotLoaded);

    imported(&mut world, &root, cubemap());
    frames(&mut world, 2);
    let image = world.bevy_world().get::<Skybox>(camera).unwrap().image.clone();
    let given = drawn(&world, camera).expect("drawn once its cubemap landed");
    assert_eq!(world.asset_state(sky.image).unwrap(), AssetState::Loaded);
    assert_eq!(given.image.as_ref(), Some(&image));
    assert_eq!(given.brightness, 500.0);
    assert!(given.rotation.abs_diff_eq(Quat::from_rotation_y(90f32.to_radians()), 1e-6));
    let images = world.bevy_world().resource::<Assets<Image>>();
    assert!(crate::texture::is_cube(images.get(&image).unwrap()));

    imported(&mut world, &root, ImportSettings::default());
    frames(&mut world, 2);
    assert!(drawn(&world, camera).is_none(), "a flat import is no sky");
    assert_eq!(world.asset_state(sky.image).unwrap(), AssetState::NotLoaded);

    imported(&mut world, &root, cubemap());
    frames(&mut world, 2);
    assert!(drawn(&world, camera).is_some());
    world.set_skybox_of(camera.to_bits(), None).unwrap();
    frames(&mut world, 2);
    assert!(drawn(&world, camera).is_none());
    assert!(world.bevy_world().get::<Skybox>(camera).is_none());
}

/// One file drawn flat, as a material draws it, and as a sky are two images: the flat one is never
/// the cubemap, and the cubemap, asked for after it, is still the file's import.
#[test]
fn a_flat_image_and_a_cubemap_of_one_file_never_take_each_others_texture() {
    let (mut world, root) = project("apart");
    imported(&mut world, &root, cubemap());
    let flat = world.load_image(DAY).unwrap();

    let camera = camera(&mut world);
    tell(&mut world, camera, 1000.0, 0.0);
    let cube = world.bevy_world().get::<Skybox>(camera).unwrap().image.clone();

    for _ in 0..200 {
        if world.asset_state(flat).unwrap() == crate::asset::AssetState::Loaded {
            break;
        }
        frames(&mut world, 1);
    }

    // The source, flat, at its own size: a cube's faces keep no pixels a flat image is read from.
    let (width, height, _) = world.image_pixels(flat).expect("the source, read flat");
    assert_eq!((width, height), (64, 32));
    let images = world.bevy_world().resource::<Assets<Image>>();
    assert!(crate::texture::is_cube(images.get(&cube).unwrap()));
}

/// A Skybox's image is kept by its file: written by its path, and another camera given what was
/// written draws the same cubemap; none is none, and one of the engine's shapes, which are flat, is
/// refused.
#[test]
fn a_skyboxs_image_is_kept_by_its_file() {
    let (mut world, root) = project("kept");
    imported(&mut world, &root, cubemap());
    let camera = camera(&mut world);
    tell(&mut world, camera, 1000.0, 0.0);

    let skybox = world.component_by_name("Skybox").unwrap();
    let choices = world.read_choices(camera.to_bits(), skybox).unwrap();
    let (_, json) = choices.iter().find(|(path, _)| path == IMAGE_CHOICE).unwrap();
    let written: serde_json::Value = serde_json::from_str(json).unwrap();
    assert_eq!(written["image"], DAY);

    let other = self::camera(&mut world);
    assert!(world.add_component(other.to_bits(), skybox).unwrap());
    world.write_choice(other.to_bits(), skybox, IMAGE_CHOICE, json).unwrap();
    let image = |world: &AbyssWorld, entity| {
        world.bevy_world().get::<Skybox>(entity).unwrap().image.clone()
    };
    assert_eq!(image(&world, other), image(&world, camera));

    world.write_choice(other.to_bits(), skybox, IMAGE_CHOICE, "null").unwrap();
    assert_eq!(image(&world, other), bevy_asset::Handle::default());
    match world.write_choice(other.to_bits(), skybox, IMAGE_CHOICE, r#"{"shape":"Circle"}"#) {
        Err(AbyssError::InvalidChoice(why)) => assert!(why.contains("cubemap"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
}

/// A camera has no skybox until told one, then the one it is told, its cubemap read back by its id;
/// told it again nothing is written. What is no camera, a brightness below none, what is not a
/// number and a flat image's id are refused.
#[test]
fn a_skybox_is_told_and_read_back_as_a_game_gives_it() {
    let (mut world, root) = project("told");
    imported(&mut world, &root, cubemap());
    let camera = camera(&mut world);
    assert_eq!(world.skybox_of(camera.to_bits()).unwrap(), None);

    let sky = tell(&mut world, camera, 800.0, -45.0);
    assert_eq!(world.skybox_of(camera.to_bits()).unwrap(), Some(sky));

    let told = world.bevy_world().entity(camera).get_ref::<Skybox>().unwrap().last_changed();
    world.bevy_world_mut().increment_change_tick();
    tell(&mut world, camera, 800.0, -45.0);
    let again = world.bevy_world().entity(camera).get_ref::<Skybox>().unwrap().last_changed();
    assert_eq!(again, told, "the same skybox is not written again");

    let thing = world.bevy_world_mut().spawn_empty().id().to_bits();
    let flat = world.load_image(DAY).unwrap();
    for (on, sky) in [
        (thing, sky),
        (camera.to_bits(), CameraSkybox { brightness: -1.0, ..sky }),
        (camera.to_bits(), CameraSkybox { turn: f32::NAN, ..sky }),
        (camera.to_bits(), CameraSkybox { image: flat, ..sky }),
    ] {
        match world.set_skybox_of(on, Some(&sky)) {
            Err(AbyssError::InvalidSky(_)) => {}
            other => panic!("{sky:?} on {on} refused, not {other:?}"),
        }
    }
}
