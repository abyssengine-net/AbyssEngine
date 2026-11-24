//! A camera's volumetric fog and a box of fog, as a game sets them: given, read back as given, changed
//! only where they differ, taken off, and refused outside their ranges; a box's density read from a
//! 3D texture alone, and kept by its file.

use std::path::PathBuf;

use bevy_asset::Assets;
use bevy_camera::{Camera2d, Camera3d};
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_light::{FogVolume, VolumetricFog};
use bevy_math::Vec3;

use super::{
    CameraVolumetricFog, DENSITY_CHOICE, FogVolumeSettings, MOST_FOG_STEPS, fog_volume_of,
    set_fog_volume, set_volumetric_fog, volumetric_fog_of,
};
use crate::asset::{AssetRegistry, NO_ASSET};
use crate::error::AbyssError;
use crate::import::{ImportSettings, ImportShape, ImportTextureType};
use crate::world::{AbyssWorld, WorldSetup};

fn thick() -> CameraVolumetricFog {
    CameraVolumetricFog {
        ambient_color: [0.6, 0.7, 0.8, 1.0],
        ambient_intensity: 0.2,
        jitter: 0.5,
        step_count: 96,
    }
}

fn mist() -> FogVolumeSettings {
    FogVolumeSettings {
        color: [0.9, 0.9, 1.0, 1.0],
        density: 0.4,
        absorption: 0.2,
        scattering: 0.6,
        asymmetry: 0.7,
        light_tint: [1.0, 0.9, 0.8, 1.0],
        light_intensity: 2.0,
        density_texture_offset: [0.0; 3],
        density_texture: NO_ASSET,
    }
}

/// A 3D camera is given fog, reads it back as given, keeps it untouched when asked for the same, is
/// changed when asked for another, and loses it for none.
#[test]
fn a_camera_s_fog_is_given_read_and_taken_off() {
    let mut world = World::new();
    let camera = world.spawn(Camera3d::default()).id();
    assert_eq!(volumetric_fog_of(&world, camera).unwrap(), None);

    set_volumetric_fog(&mut world, camera, Some(&thick())).unwrap();
    assert_eq!(volumetric_fog_of(&world, camera).unwrap(), Some(thick()));
    assert_eq!(world.get::<VolumetricFog>(camera).unwrap().step_count, 96);

    world.clear_trackers();
    set_volumetric_fog(&mut world, camera, Some(&thick())).unwrap();
    assert!(
        !world.entity(camera).get_ref::<VolumetricFog>().unwrap().is_changed(),
        "the same is no change"
    );

    let thinner = CameraVolumetricFog { step_count: 32, ..thick() };
    set_volumetric_fog(&mut world, camera, Some(&thinner)).unwrap();
    assert_eq!(volumetric_fog_of(&world, camera).unwrap(), Some(thinner));

    set_volumetric_fog(&mut world, camera, None).unwrap();
    assert!(!world.entity(camera).contains::<VolumetricFog>());
}

/// Only a 3D camera has volumetric fog, and a fog out of its ranges is refused, the camera's fog left
/// as it was.
#[test]
fn a_camera_s_fog_is_refused_outside_its_ranges() {
    let mut world = World::new();
    let camera = world.spawn(Camera3d::default()).id();
    let flat = world.spawn(Camera2d).id();
    let refused = |world: &mut World, entity: Entity, fog: CameraVolumetricFog| {
        matches!(set_volumetric_fog(world, entity, Some(&fog)), Err(AbyssError::InvalidFog(_)))
    };

    assert!(refused(&mut world, flat, thick()), "a 2D camera");
    assert!(matches!(volumetric_fog_of(&world, flat), Err(AbyssError::InvalidFog(_))));
    set_volumetric_fog(&mut world, camera, Some(&thick())).unwrap();
    for fog in [
        CameraVolumetricFog { step_count: 0, ..thick() },
        CameraVolumetricFog { step_count: MOST_FOG_STEPS + 1, ..thick() },
        CameraVolumetricFog { ambient_intensity: -0.1, ..thick() },
        CameraVolumetricFog { jitter: -1.0, ..thick() },
        CameraVolumetricFog { ambient_color: [f32::NAN, 0.0, 0.0, 1.0], ..thick() },
    ] {
        assert!(refused(&mut world, camera, fog), "{fog:?}");
    }
    assert_eq!(volumetric_fog_of(&world, camera).unwrap(), Some(thick()), "as it was");
    set_volumetric_fog(
        &mut world,
        camera,
        Some(&CameraVolumetricFog { step_count: MOST_FOG_STEPS, ..thick() }),
    )
    .unwrap();
}

/// Any entity is made a box of fog, which Bevy places and sizes by a transform it brings; read back
/// as given; changed, its texture's offset with it; and taken away for none.
#[test]
fn an_entity_is_made_a_box_of_fog() {
    let mut world = World::new();
    let registry = AssetRegistry::default();
    let entity = world.spawn_empty().id();
    assert_eq!(fog_volume_of(&world, &registry, entity).unwrap(), None);

    set_fog_volume(&mut world, &registry, entity, Some(&mist())).unwrap();
    assert_eq!(fog_volume_of(&world, &registry, entity).unwrap(), Some(mist()));
    assert!(
        world.entity(entity).contains::<bevy_transform::components::Transform>(),
        "placed by a transform"
    );

    world.clear_trackers();
    set_fog_volume(&mut world, &registry, entity, Some(&mist())).unwrap();
    assert!(
        !world.entity(entity).get_ref::<FogVolume>().unwrap().is_changed(),
        "the same is no change"
    );

    let drifting =
        FogVolumeSettings { density: 0.9, density_texture_offset: [0.1, 0.0, 0.2], ..mist() };
    set_fog_volume(&mut world, &registry, entity, Some(&drifting)).unwrap();
    assert_eq!(fog_volume_of(&world, &registry, entity).unwrap(), Some(drifting));
    assert_eq!(
        world.get::<FogVolume>(entity).unwrap().density_texture_offset,
        Vec3::new(0.1, 0.0, 0.2)
    );

    set_fog_volume(&mut world, &registry, entity, None).unwrap();
    assert!(!world.entity(entity).contains::<FogVolume>());
}

/// A box of fog out of its ranges is refused, as is one for an entity that is not there.
#[test]
fn a_box_of_fog_is_refused_outside_its_ranges() {
    let mut world = World::new();
    let registry = AssetRegistry::default();
    let entity = world.spawn_empty().id();
    let gone = world.spawn_empty().id();
    world.despawn(gone);

    assert!(matches!(
        set_fog_volume(&mut world, &registry, gone, Some(&mist())),
        Err(AbyssError::EntityNotFound(_))
    ));
    assert!(matches!(fog_volume_of(&world, &registry, gone), Err(AbyssError::EntityNotFound(_))));
    for volume in [
        FogVolumeSettings { density: -0.1, ..mist() },
        FogVolumeSettings { light_intensity: -1.0, ..mist() },
        FogVolumeSettings { absorption: 1.5, ..mist() },
        FogVolumeSettings { scattering: -0.5, ..mist() },
        FogVolumeSettings { asymmetry: 1.0, ..mist() },
        FogVolumeSettings { asymmetry: -1.0, ..mist() },
        FogVolumeSettings { light_tint: [0.0, f32::INFINITY, 0.0, 1.0], ..mist() },
        FogVolumeSettings { density_texture_offset: [f32::NAN, 0.0, 0.0], ..mist() },
        FogVolumeSettings { density_texture: 77, ..mist() },
    ] {
        assert!(
            matches!(
                set_fog_volume(&mut world, &registry, entity, Some(&volume)),
                Err(AbyssError::InvalidFog(_))
            ),
            "{volume:?}"
        );
    }
    assert!(!world.entity(entity).contains::<FogVolume>(), "nothing given");
}

/// The grid of slices the tests' projects hold.
const SMOKE: &str = "volumes/smoke.png";

/// A project of its own, its assets holding a grid of slices four by four, `volumes/smoke.png`,
/// and a world reading them.
fn project(name: &str) -> (AbyssWorld, PathBuf) {
    let root = std::env::temp_dir().join(format!("abyss-fog-volume-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets/volumes")).unwrap();
    image::GrayImage::from_fn(32, 32, |x, y| image::Luma([((x / 8 + y / 8 * 4) * 16) as u8]))
        .save(root.join("assets").join(SMOKE))
        .unwrap();
    let assets = root.join("assets");
    let world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    (world, root)
}

/// Imports the grid as `settings` say, and tells the world, as the editor does.
fn imported(world: &mut AbyssWorld, root: &std::path::Path, settings: ImportSettings) {
    let artifact = root.join(format!("cache/smoke-{}.ktx2", settings.shape));
    crate::texture::import(&root.join("assets").join(SMOKE), &settings, &artifact).unwrap();
    world.use_imported(SMOKE, &artifact, settings).unwrap();
}

/// Settings importing the grid as a 3D texture of one channel.
fn volume() -> ImportSettings {
    ImportSettings {
        shape: ImportShape::Volume as u32,
        columns: 4,
        rows: 4,
        texture_type: ImportTextureType::SingleChannel as u32,
        ..Default::default()
    }
}

/// Whether image `id` is in the world, and a 3D texture there.
fn holds_volume(world: &AbyssWorld, id: u64) -> Option<bool> {
    let handle = world.assets().image(id).unwrap();
    world.bevy_world().resource::<Assets<Image>>().get(&handle).map(crate::texture::is_volume)
}

/// A 3D texture is read from its import alone, under an id apart from the flat image the same file
/// is: nothing in it before the import lands, the slices once it does, nothing again once the file
/// is imported flat. The flat image is never the 3D texture's: emptied as the file is imported as
/// one, the import again once it is flat, and a load of it refused meanwhile. A box of fog takes
/// its density from the 3D texture by its id, reads it back, and takes it off for none; a flat
/// image's id is refused.
#[test]
fn a_box_of_fog_takes_its_density_from_a_3d_texture() {
    let (mut world, root) = project("density");
    let id = world.load_volume(SMOKE).unwrap();
    assert_eq!(world.load_volume(SMOKE).unwrap(), id, "one id a path");
    assert_eq!(holds_volume(&world, id), None, "nothing before the import");
    imported(&mut world, &root, ImportSettings::default());
    let flat = world.load_image(SMOKE).unwrap();
    assert_ne!(flat, id, "its own, apart from the flat image");
    assert_eq!(holds_volume(&world, id), None, "a flat import fills no volume");
    assert_eq!(holds_volume(&world, flat), Some(false), "the flat image, its import");

    imported(&mut world, &root, volume());
    assert_eq!(holds_volume(&world, id), Some(true));
    assert_eq!(holds_volume(&world, flat), None, "the flat image emptied");
    match world.load_image(SMOKE) {
        Err(AbyssError::InvalidImage(why)) => assert!(why.contains("3D texture"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
    imported(&mut world, &root, ImportSettings::default());
    assert_eq!(holds_volume(&world, id), None, "a flat import fills no volume");
    assert_eq!(holds_volume(&world, flat), Some(false), "the flat image its import again");
    assert_eq!(world.load_image(SMOKE).unwrap(), flat);
    imported(&mut world, &root, volume());

    let entity = world.bevy_world_mut().spawn_empty().id().to_bits();
    let drifting = FogVolumeSettings {
        density_texture: id,
        density_texture_offset: [0.25, 0.0, 0.5],
        ..mist()
    };
    world.set_fog_volume_of(entity, Some(&drifting)).unwrap();
    assert_eq!(world.fog_volume_of(entity).unwrap(), Some(drifting));
    let given = world.bevy_world().get::<FogVolume>(Entity::from_bits(entity)).unwrap();
    assert_eq!(given.density_texture, Some(world.assets().image(id).unwrap()));

    let refused = FogVolumeSettings { density_texture: flat, ..mist() };
    match world.set_fog_volume_of(entity, Some(&refused)) {
        Err(AbyssError::InvalidFog(why)) => assert!(why.contains("no 3D texture"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
    assert_eq!(world.fog_volume_of(entity).unwrap(), Some(drifting), "as it was");

    world.set_fog_volume_of(entity, Some(&mist())).unwrap();
    let given = world.bevy_world().get::<FogVolume>(Entity::from_bits(entity)).unwrap();
    assert_eq!(given.density_texture, None, "none for none");
}

/// A Fog Volume's density texture is a choice its component keeps, written by its file and read
/// back as that file's 3D texture on another entity; none takes it away, and one of the engine's
/// shapes, which are flat, is refused.
#[test]
fn a_fog_volumes_density_is_kept_by_its_file() {
    let (mut world, root) = project("kept");
    imported(&mut world, &root, volume());
    let id = world.load_volume(SMOKE).unwrap();
    let entity = world.bevy_world_mut().spawn_empty().id();
    world
        .set_fog_volume_of(
            entity.to_bits(),
            Some(&FogVolumeSettings { density_texture: id, ..mist() }),
        )
        .unwrap();

    let component = world.component_by_name("FogVolume").unwrap();
    assert!(
        world
            .component_choices(component)
            .unwrap()
            .iter()
            .any(|choice| choice.path == DENSITY_CHOICE)
    );
    let choices = world.read_choices(entity.to_bits(), component).unwrap();
    let (_, json) = choices.iter().find(|(path, _)| path == DENSITY_CHOICE).unwrap();
    let written: serde_json::Value = serde_json::from_str(json).unwrap();
    assert_eq!(written["image"], SMOKE);

    let other = world.bevy_world_mut().spawn_empty().id();
    world.set_fog_volume_of(other.to_bits(), Some(&mist())).unwrap();
    world.write_choice(other.to_bits(), component, DENSITY_CHOICE, json).unwrap();
    let texture = |world: &AbyssWorld, entity| {
        world.bevy_world().get::<FogVolume>(entity).unwrap().density_texture.clone()
    };
    assert_eq!(texture(&world, other), texture(&world, entity));

    world.write_choice(other.to_bits(), component, DENSITY_CHOICE, "null").unwrap();
    assert_eq!(texture(&world, other), None);
    match world.write_choice(other.to_bits(), component, DENSITY_CHOICE, r#"{"shape":"Circle"}"#) {
        Err(AbyssError::InvalidChoice(why)) => assert!(why.contains("3D texture"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
}

/// What a world's embedded assets hold at Bevy's fog shader's path, taken out.
fn fog_shader(app: &bevy_app::App) -> Option<Vec<u8>> {
    app.world()
        .resource::<bevy_asset::io::embedded::EmbeddedAssetRegistry>()
        .remove_asset(std::path::Path::new(super::FOG_SHADER))
        .map(|kept| kept.value().to_vec())
}

/// A world with assets and Bevy's fog plugin, built as the engine's renderer builds it.
fn with_bevys_fog() -> bevy_app::App {
    let mut app = bevy_app::App::new();
    crate::render::enable_assets(&mut app, None);
    bevy_asset::AssetApp::init_asset::<bevy_mesh::Mesh>(&mut app);
    app.add_plugins(bevy_pbr::VolumetricFogPlugin);
    app
}

/// Bevy's fog plugin keeps its shader where the engine puts its own, and it is the very shader the
/// engine's is written from: were it moved, the engine's would be put beside it and never read; were
/// it changed, as a new Bevy may change it, the engine's would draw what the old one did. Read with
/// its lines ended as Git checks it out anywhere.
#[test]
fn bevys_fog_shader_is_the_one_the_engines_is_written_from() {
    let bevys = fog_shader(&with_bevys_fog()).expect("Bevy's shader at the path");
    let text = String::from_utf8(bevys).expect("text").replace("\r\n", "\n");
    assert_eq!(
        blake3::hash(text.as_bytes()).to_hex().as_str(),
        BEVYS_FOG_SHADER,
        "Bevy's fog shader changed: write the engine's again from it"
    );
}

/// The engine's fog shader is put where Bevy's was, which Bevy's pipeline then loads.
#[test]
fn the_engines_fog_shader_takes_bevys_place() {
    let mut app = with_bevys_fog();
    super::install_rendering(&mut app);
    assert_eq!(fog_shader(&app).as_deref(), Some(include_bytes!("volumetric_fog.wesl").as_slice()));
}

/// The BLAKE3 hash of bevy_pbr 0.20.1's `src/volumetric_fog/volumetric_fog.wesl`, its lines ended
/// with `\n`, which `volumetric_fog.wesl` is written from.
const BEVYS_FOG_SHADER: &str = "c6bdb56a2b4eb739d411bb347aa343a2c3f37cbfd28bd1c53cb8a97f112e6875";
