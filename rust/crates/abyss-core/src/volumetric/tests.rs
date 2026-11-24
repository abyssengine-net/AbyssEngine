//! A camera's volumetric fog and a box of fog, as a game sets them: given, read back as given, changed
//! only where they differ, taken off, and refused outside their ranges.

use bevy_camera::{Camera2d, Camera3d};
use bevy_ecs::prelude::*;
use bevy_light::{FogVolume, VolumetricFog};
use bevy_math::Vec3;

use super::{
    CameraVolumetricFog, FogVolumeSettings, MOST_FOG_STEPS, fog_volume_of, set_fog_volume,
    set_volumetric_fog, volumetric_fog_of,
};
use crate::error::AbyssError;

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
/// as given; changed, its density texture kept; and taken away for none.
#[test]
fn an_entity_is_made_a_box_of_fog_its_texture_kept() {
    let mut world = World::new();
    let entity = world.spawn_empty().id();
    assert_eq!(fog_volume_of(&world, entity).unwrap(), None);

    set_fog_volume(&mut world, entity, Some(&mist())).unwrap();
    assert_eq!(fog_volume_of(&world, entity).unwrap(), Some(mist()));
    assert!(
        world.entity(entity).contains::<bevy_transform::components::Transform>(),
        "placed by a transform"
    );

    let texture = bevy_asset::Handle::<bevy_image::Image>::default();
    {
        let mut volume = world.get_mut::<FogVolume>(entity).unwrap();
        volume.density_texture = Some(texture.clone());
        volume.density_texture_offset = Vec3::new(0.1, 0.0, 0.2);
    }
    let thicker = FogVolumeSettings { density: 0.9, ..mist() };
    set_fog_volume(&mut world, entity, Some(&thicker)).unwrap();
    assert_eq!(fog_volume_of(&world, entity).unwrap(), Some(thicker));
    let volume = world.get::<FogVolume>(entity).unwrap();
    assert_eq!(volume.density_texture.as_ref(), Some(&texture), "its texture kept");
    assert_eq!(volume.density_texture_offset, Vec3::new(0.1, 0.0, 0.2));

    set_fog_volume(&mut world, entity, None).unwrap();
    assert!(!world.entity(entity).contains::<FogVolume>());
}

/// A box of fog out of its ranges is refused, as is one for an entity that is not there.
#[test]
fn a_box_of_fog_is_refused_outside_its_ranges() {
    let mut world = World::new();
    let entity = world.spawn_empty().id();
    let gone = world.spawn_empty().id();
    world.despawn(gone);

    assert!(matches!(
        set_fog_volume(&mut world, gone, Some(&mist())),
        Err(AbyssError::EntityNotFound(_))
    ));
    assert!(matches!(fog_volume_of(&world, gone), Err(AbyssError::EntityNotFound(_))));
    for volume in [
        FogVolumeSettings { density: -0.1, ..mist() },
        FogVolumeSettings { light_intensity: -1.0, ..mist() },
        FogVolumeSettings { absorption: 1.5, ..mist() },
        FogVolumeSettings { scattering: -0.5, ..mist() },
        FogVolumeSettings { asymmetry: 1.0, ..mist() },
        FogVolumeSettings { asymmetry: -1.0, ..mist() },
        FogVolumeSettings { light_tint: [0.0, f32::INFINITY, 0.0, 1.0], ..mist() },
    ] {
        assert!(
            matches!(
                set_fog_volume(&mut world, entity, Some(&volume)),
                Err(AbyssError::InvalidFog(_))
            ),
            "{volume:?}"
        );
    }
    assert!(!world.entity(entity).contains::<FogVolume>(), "nothing given");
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
