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
    CameraSkybox {
        image: world.load_cubemap(DAY).unwrap(),
        brightness,
        turn,
        lights_scene: 1,
        light_intensity: 700.0,
    }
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
/// brightness, unturned, lighting what its camera sees; a scene writes it by its short name,
/// though Bevy's has the same.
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
    assert!(Skybox::default().lights_scene);
    assert_eq!(Skybox::default().light_intensity, 900.0);
    assert_eq!(world.component_name(skybox).as_deref(), Some("Skybox"));
}

/// A Skybox's table leaves nothing out: its cubemap is kept by the world as a choice, as a sprite's
/// image is, so a scene saving one has nothing to warn of.
#[test]
fn a_skyboxs_table_leaves_nothing_out() {
    let (mut world, _) = project("whole");
    let skybox = world.component_by_name("Skybox").unwrap();
    assert_eq!(world.component_traits(skybox).unwrap() & crate::inspect::COMPONENT_IS_PARTIAL, 0);
    assert!(
        world.component_choices(skybox).unwrap().iter().any(|choice| choice.path == IMAGE_CHOICE)
    );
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
/// told it again nothing is written. What is no camera, a brightness or a light below none, what is
/// not a number and a flat image's id are refused.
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
        (camera.to_bits(), CameraSkybox { light_intensity: -1.0, ..sky }),
        (camera.to_bits(), CameraSkybox { light_intensity: f32::INFINITY, ..sky }),
        (camera.to_bits(), CameraSkybox { image: flat, ..sky }),
    ] {
        match world.set_skybox_of(on, Some(&sky)) {
            Err(AbyssError::InvalidSky(_)) => {}
            other => panic!("{sky:?} on {on} refused, not {other:?}"),
        }
    }
}

/// Bevy's environment map light on `camera`, as the engine or a game gave it.
fn lit(world: &AbyssWorld, camera: Entity) -> Option<&bevy_light::EnvironmentMapLight> {
    world.bevy_world().get::<bevy_light::EnvironmentMapLight>(camera)
}

/// A Skybox lights what its camera sees once its cubemap and the light beside it are in hand: the
/// two cubes of its import, as strong as the Skybox says, turned as the sky is; no more once it is
/// told not to light the scene, the sky still drawn, nor once the Skybox is taken away.
#[test]
fn the_sky_lights_what_its_camera_sees() {
    let (mut world, root) = project("lit");
    let camera = camera(&mut world);
    let sky = tell(&mut world, camera, 1000.0, 30.0);
    frames(&mut world, 2);
    assert!(lit(&world, camera).is_none(), "no light before the import");

    imported(&mut world, &root, cubemap());
    frames(&mut world, 2);
    let image = world.bevy_world().get::<Skybox>(camera).unwrap().image.clone();
    let maps = world.bevy_world().resource::<super::SkyLights>().of(&image).cloned().unwrap();
    let light = lit(&world, camera).expect("lit once the import landed");
    assert_eq!((&light.diffuse_map, &light.specular_map), (&maps[0], &maps[1]));
    assert_eq!(light.intensity, 700.0);
    assert_eq!(light.rotation, drawn(&world, camera).unwrap().rotation);
    let images = world.bevy_world().resource::<Assets<Image>>();
    for map in &maps {
        assert!(crate::texture::is_cube(images.get(map).unwrap()));
    }
    let specular = images.get(&maps[1]).unwrap();
    assert!(specular.texture_descriptor.mip_level_count > 1, "a level for each roughness");

    world.set_skybox_of(camera.to_bits(), Some(&CameraSkybox { lights_scene: 0, ..sky })).unwrap();
    frames(&mut world, 2);
    assert!(lit(&world, camera).is_none(), "told not to light the scene");
    assert!(drawn(&world, camera).is_some(), "the sky still drawn");

    world.set_skybox_of(camera.to_bits(), Some(&sky)).unwrap();
    frames(&mut world, 2);
    assert!(lit(&world, camera).is_some());
    world.set_skybox_of(camera.to_bits(), None).unwrap();
    frames(&mut world, 2);
    assert!(lit(&world, camera).is_none(), "nor once the Skybox is gone");
}

/// An environment map light a game's own code gave a camera is its own: kept beside a Skybox that
/// does not light the scene, and where the camera has none.
#[test]
fn a_games_own_light_is_left_as_it_is() {
    let (mut world, root) = project("own");
    imported(&mut world, &root, cubemap());
    let own = bevy_light::EnvironmentMapLight { intensity: 42.0, ..Default::default() };
    let alone = camera(&mut world);
    world.bevy_world_mut().entity_mut(alone).insert(own.clone());
    let skied = camera(&mut world);
    world.bevy_world_mut().entity_mut(skied).insert(own);
    let sky = day(&mut world, 1000.0, 0.0);
    world.set_skybox_of(skied.to_bits(), Some(&CameraSkybox { lights_scene: 0, ..sky })).unwrap();
    frames(&mut world, 2);
    world.set_skybox_of(skied.to_bits(), None).unwrap();
    frames(&mut world, 2);

    assert_eq!(lit(&world, alone).map(|light| light.intensity), Some(42.0));
    assert_eq!(lit(&world, skied).map(|light| light.intensity), Some(42.0));
}

/// A game with nothing but its pack lights its scene by the sky as the editor does: the cubemap and
/// the light beside it read from the pack, under the cubemap's path and its two names after it.
#[test]
fn a_packed_sky_lights_the_scene() {
    let (_, root) = project("packed");
    let artifact = root.join("cache/day.ktx2");
    crate::texture::import(&root.join("assets").join(DAY), &cubemap(), &artifact).unwrap();
    let pack = root.join(crate::pack::MAIN);
    let mut writer = crate::pack::PackWriter::create(&pack, crate::pack::Codec::Lz4).unwrap();
    let [diffuse, specular] = crate::texture::light_maps_of(&artifact);
    let id = crate::asset::index::FileId([7; 16]);
    for (index, (name, file)) in [
        (DAY.to_owned(), artifact.clone()),
        (format!("{DAY}{}", crate::texture::LIGHT_SUFFIXES[0]), diffuse),
        (format!("{DAY}{}", crate::texture::LIGHT_SUFFIXES[1]), specular),
    ]
    .into_iter()
    .enumerate()
    {
        let entry = crate::pack::image_entry(cubemap(), &std::fs::read(file).unwrap()).unwrap();
        writer.add(id, index as u32, crate::pack::EntryKind::Image, &name, &entry, &[]).unwrap();
    }
    writer.finish().unwrap();

    let empty = root.join("game/assets");
    std::fs::create_dir_all(&empty).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(empty.to_str().unwrap()))).unwrap();
    world.mount_pack(&pack).unwrap();
    let camera = camera(&mut world);
    tell(&mut world, camera, 1000.0, 0.0);
    frames(&mut world, 2);
    assert!(drawn(&world, camera).is_some(), "the sky drawn from the pack");
    assert!(lit(&world, camera).is_some(), "and lighting the scene");
}

/// In the render world, a camera the engine gave a sky's light sees no flat ambient light beside
/// it, and one with an Ambient Light of its own keeps it; a camera with a game's own environment
/// light, or none, is left as Bevy has it; and once the sky's light is gone, the ambient is back.
#[test]
fn a_skys_light_takes_the_place_of_the_flat_ambient_light() {
    use bevy_light::{AmbientLight, EnvironmentMapLight};
    use bevy_render::sync_world::RenderEntity;

    let images = Assets::<Image>::default();
    let (sky, maps) = (images.reserve_handle(), [images.reserve_handle(), images.reserve_handle()]);
    let ours = EnvironmentMapLight {
        diffuse_map: maps[0].clone(),
        specular_map: maps[1].clone(),
        ..Default::default()
    };
    let theirs = EnvironmentMapLight { diffuse_map: images.reserve_handle(), ..Default::default() };

    let mut render = bevy_ecs::world::World::new();
    let [lit, own, game, plain] = std::array::from_fn(|_| render.spawn_empty().id());
    let mut main = bevy_ecs::world::World::new();
    let mut lights = super::SkyLights::default();
    lights.keep(&sky, maps);
    main.insert_resource(lights);
    let mut camera = |light: Option<EnvironmentMapLight>, render: Entity| {
        let mut made = main.spawn((bevy_camera::Camera::default(), RenderEntity::from(render)));
        if let Some(light) = light {
            made.insert(light);
        }
        made.id()
    };
    let lit_camera = camera(Some(ours.clone()), lit);
    let own_camera = camera(Some(ours), own);
    camera(Some(theirs), game);
    camera(None, plain);
    main.entity_mut(own_camera).insert(AmbientLight::default());
    let mut extracted = bevy_render::MainWorld::default();
    *extracted = main;
    render.insert_resource(extracted);

    let extract = render.register_system(super::extract_ambient);
    render.run_system(extract).unwrap();
    assert_eq!(render.get::<AmbientLight>(lit).map(|light| light.brightness), Some(0.0));
    for left in [own, game, plain] {
        assert!(render.get::<AmbientLight>(left).is_none(), "left as Bevy has it");
    }

    render
        .resource_mut::<bevy_render::MainWorld>()
        .entity_mut(lit_camera)
        .remove::<EnvironmentMapLight>();
    render.run_system(extract).unwrap();
    assert!(
        render.get::<AmbientLight>(lit).is_none(),
        "the world's ambient once the sky's light is gone"
    );
}
