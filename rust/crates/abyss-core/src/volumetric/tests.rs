//! A camera's volumetric fog and a box of fog, as a game sets them: given, read back as given, changed
//! only where they differ, taken off, and refused outside their ranges; a box's density read from a
//! 3D texture alone, and kept by its file; and a camera's fog and a light's part in it let go of by
//! the renderer once taken off.

use std::path::PathBuf;

use bevy_asset::Assets;
use bevy_camera::{Camera2d, Camera3d};
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_light::{
    DirectionalLight, FogVolume, PointLight, SpotLight, VolumetricFog, VolumetricLight,
};
use bevy_math::Vec3;
use bevy_render::RenderApp;
use bevy_render::sync_world::{RenderEntity, SyncToRenderWorld};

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

/// What Bevy's fog preparation puts beside a camera's fog on its render entity, as these tests
/// stand in for it: Bevy's own needs a GPU to make.
#[derive(Component)]
struct Prepared;

/// Bevy's fog preparation as far as these tests need it: [`Prepared`] put beside each render
/// entity's `VolumetricFog`, each frame (bevy_pbr 0.20.1, `src/volumetric_fog/render.rs:566-694`).
fn prepare_fog(mut commands: Commands, cameras: Query<Entity, With<VolumetricFog>>) {
    for camera in &cameras {
        commands.entity(camera).insert(Prepared);
    }
}

/// The render world's schedule in these tests: extraction's commands, then [`prepare_fog`], then
/// extraction's leftovers despawned.
#[derive(bevy_ecs::schedule::ScheduleLabel, Debug, Hash, PartialEq, Eq, Clone, Default)]
struct Drawn;

#[derive(bevy_ecs::schedule::SystemSet, Debug, Hash, PartialEq, Eq, Clone)]
enum DrawnSteps {
    Commands,
    Prepared,
    Despawned,
}

fn drawn() -> bevy_ecs::schedule::Schedule {
    let mut schedule = bevy_ecs::schedule::Schedule::new(Drawn);
    schedule.configure_sets(
        (DrawnSteps::Commands, DrawnSteps::Prepared, DrawnSteps::Despawned).chain(),
    );
    schedule.add_systems(prepare_fog.in_set(DrawnSteps::Prepared));
    schedule
}

/// A world with a render world, synced to it as Bevy's renderer syncs it, and Bevy's fog plugin,
/// its extraction run as the renderer runs it and its preparation as [`prepare_fog`] has it; with
/// what the engine adds where `engines`.
fn with_a_render_world(engines: bool) -> bevy_app::App {
    use bevy_ecs::schedule::{ScheduleLabel, SystemSet};

    let mut app = bevy_app::App::new();
    crate::render::enable_assets(&mut app, None);
    bevy_asset::AssetApp::init_asset::<bevy_mesh::Mesh>(&mut app);
    app.add_plugins(bevy_extract::extract_plugin::ExtractPlugin::<RenderApp>::new(
        |_, _| {},
        drawn,
        Drawn.intern(),
        DrawnSteps::Commands.intern(),
        DrawnSteps::Despawned.intern(),
    ));
    app.sub_app_mut(RenderApp).update_schedule = Some(Drawn.intern());
    app.add_plugins(bevy_pbr::VolumetricFogPlugin);
    if engines {
        super::forget_what_is_taken_off(&mut app);
        app.sub_app_mut(RenderApp)
            .insert_resource(super::FogLeftBehind::named(&[std::any::type_name::<Prepared>()]));
    }
    // Bevy's extraction puts a camera's fog in the render world only while some light is
    // volumetric (bevy_pbr 0.20.1, `src/volumetric_fog/render.rs:247-258`).
    app.world_mut().spawn((SyncToRenderWorld::default(), VolumetricLight));
    app
}

/// The entity of the render world `entity` is drawn by.
fn render_entity(app: &bevy_app::App, entity: Entity) -> Entity {
    app.world().get::<RenderEntity>(entity).expect("synced").id()
}

/// A camera whose volumetric fog is taken off stops drawing it: its render entity, the same one,
/// loses the fog and what was prepared beside it, and nothing puts them back; given fog again, it
/// draws it again. A camera whose fog stays keeps it, and despawning a camera with fog, which takes
/// its fog off, is quiet.
#[test]
fn a_camera_whose_fog_is_taken_off_stops_drawing_it() {
    let mut app = with_a_render_world(true);
    let cleared =
        app.world_mut().spawn((SyncToRenderWorld::default(), VolumetricFog::default())).id();
    let foggy =
        app.world_mut().spawn((SyncToRenderWorld::default(), VolumetricFog::default())).id();
    app.update();
    let drawn_by = render_entity(&app, cleared);
    let stays = render_entity(&app, foggy);
    assert!(app.sub_app(RenderApp).world().get::<Prepared>(drawn_by).is_some());

    app.world_mut().entity_mut(cleared).remove::<VolumetricFog>();
    for _ in 0..2 {
        app.update();
        assert_eq!(render_entity(&app, cleared), drawn_by, "drawn by the same entity");
        let render = app.sub_app(RenderApp).world();
        assert!(render.get::<VolumetricFog>(drawn_by).is_none());
        assert!(render.get::<Prepared>(drawn_by).is_none());
        assert!(render.get::<VolumetricFog>(stays).is_some());
        assert!(render.get::<Prepared>(stays).is_some());
    }

    app.world_mut().entity_mut(cleared).insert(VolumetricFog::default());
    app.update();
    let render = app.sub_app(RenderApp).world();
    assert!(render.get::<VolumetricFog>(drawn_by).is_some());
    assert!(render.get::<Prepared>(drawn_by).is_some());

    app.world_mut().entity_mut(foggy).despawn();
    app.update();
    assert!(app.sub_app(RenderApp).world().get_entity(stays).is_err());
}

/// Bevy's fog plugin still leaves a camera's fog in the render world once it is taken off, which
/// is why the engine takes it off there. Once this fails, Bevy does it itself: take out
/// `forget_what_is_taken_off`'s fog, `FogTakenOff`, `FogLeftBehind` and `drop_fog_left_behind`.
#[test]
fn bevy_still_leaves_a_cameras_fog_behind() {
    let mut app = with_a_render_world(false);
    let camera =
        app.world_mut().spawn((SyncToRenderWorld::default(), VolumetricFog::default())).id();
    app.update();
    app.world_mut().entity_mut(camera).remove::<VolumetricFog>();
    app.update();
    let render = app.sub_app(RenderApp).world();
    assert!(
        render.get::<VolumetricFog>(render_entity(&app, camera)).is_some(),
        "Bevy lets go of a camera's fog itself now: take the engine's way out"
    );
}

/// Bevy's fog pass still keeps what it draws a camera's fog by under the names the engine takes it
/// off by: were one renamed or moved, as a new Bevy may, the engine would take nothing off and the
/// fog would stay. The render world registers them as the pass and its preparation are first made
/// ready to run.
#[test]
fn bevys_fog_is_prepared_under_the_names_the_engine_takes_off() {
    use bevy_ecs::schedule::ScheduleLabel;

    let mut app = with_a_render_world(false);
    super::forget_what_is_taken_off(&mut app);
    let render = app.sub_app_mut(RenderApp).world_mut();
    for label in [bevy_render::Render.intern(), bevy_core_pipeline::schedule::Core3d.intern()] {
        render.schedule_scope(label, |world, schedule| schedule.initialize(world).unwrap());
    }
    super::drop_fog_left_behind(render);
    let left = render.resource::<super::FogLeftBehind>();
    let mut names: Vec<String> = left
        .found
        .iter()
        .map(|(id, _)| render.components().get_name(*id).unwrap().to_string())
        .collect();
    names.sort();
    let mut wanted: Vec<String> =
        super::FOG_LEFT_BEHIND.iter().map(|name| name.to_string()).collect();
    wanted.sort();
    assert_eq!(names, wanted);
}

/// A light whose Volumetric is taken off is taken into the render world again, as a change of its
/// light, so it stops lighting the fog; a light that stays volumetric is not.
#[test]
fn a_light_no_longer_volumetric_is_taken_again() {
    let mut app = with_a_render_world(true);
    let world = app.world_mut();
    let sun = world.spawn((DirectionalLight::default(), VolumetricLight)).id();
    let lamp = world.spawn((PointLight::default(), VolumetricLight)).id();
    let spot = world.spawn((SpotLight::default(), VolumetricLight)).id();
    let kept = world.spawn((DirectionalLight::default(), VolumetricLight)).id();
    app.update();

    let world = app.world_mut();
    for light in [sun, lamp, spot] {
        world.entity_mut(light).remove::<VolumetricLight>();
    }
    world.flush();
    let mut changed = world.query_filtered::<Entity, Or<(
        Changed<DirectionalLight>,
        Changed<PointLight>,
        Changed<SpotLight>,
    )>>();
    let mut found: Vec<Entity> = changed.iter(world).collect();
    found.sort();
    let mut wanted = vec![sun, lamp, spot];
    wanted.sort();
    assert_eq!(found, wanted, "not {kept:?}, still volumetric");
}

/// The BLAKE3 hash of bevy_pbr 0.20.1's `src/volumetric_fog/volumetric_fog.wesl`, its lines ended
/// with `\n`, which `volumetric_fog.wesl` is written from.
const BEVYS_FOG_SHADER: &str = "c6bdb56a2b4eb739d411bb347aa343a2c3f37cbfd28bd1c53cb8a97f112e6875";
