//! Preparing: what a batch is given made the engine's and put where only the copies of the cameras
//! see it, the copies holding what decides how the camera draws and nothing of the game's, and all
//! of it gone once the batch is done.

use std::time::Duration;

use bevy_camera::visibility::RenderLayers;
use bevy_camera::{Camera, Camera3d};
use bevy_ecs::component::Component;
use bevy_ecs::entity::Entity;
use bevy_transform::components::{GlobalTransform, Transform};

use super::{FRAMES, PARTICLES, PREPARE_RENDER_LAYER, PrepareCamera, begin, done};
use crate::engine::EngineOwned;
use crate::error::AbyssError;
use crate::game::GameMode;
use crate::particles::ParticleEmitter;
use crate::world::{AbyssWorld, WorldSetup};

/// A world with assets whose frames each take a tenth of a second.
fn world() -> AbyssWorld {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world
        .bevy_world_mut()
        .insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(Duration::from_millis(100)));
    world
}

/// `count` frames.
fn frames(world: &mut AbyssWorld, count: u32) {
    for _ in 0..count {
        world.update_bevy().unwrap();
        world.tick();
    }
}

/// What a game puts on a camera of its own.
#[derive(Component)]
struct Follows;

/// What a batch is given is the engine's, on the layer only the copies see, until the batch is done
/// after its frames, when it is despawned, children and all.
#[test]
fn a_batch_is_drawn_apart_and_gone_once_done() {
    let mut world = world();
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn(Transform::default()).id();
    let child = bevy.spawn(bevy_ecs::hierarchy::ChildOf(root)).id();

    let batch = begin(bevy, Vec::new(), &[root]).unwrap();
    for entity in [root, child] {
        assert!(bevy.get::<EngineOwned>(entity).is_some());
        assert_eq!(
            bevy.get::<RenderLayers>(entity),
            Some(&RenderLayers::layer(PREPARE_RENDER_LAYER))
        );
    }
    assert!(!done(bevy, batch));

    frames(&mut world, FRAMES - 1);
    assert!(!done(world.bevy_world(), batch), "not before its frames");
    frames(&mut world, 1);
    assert!(done(world.bevy_world(), batch));
    assert!(world.bevy_world().get_entity(root).is_err());
    assert!(world.bevy_world().get_entity(child).is_err());
}

/// An entity that is not there is refused, and nothing is started.
#[test]
fn a_missing_root_is_refused() {
    let mut world = world();
    let bevy = world.bevy_world_mut();
    let gone = bevy.spawn_empty().id();
    bevy.despawn(gone);

    assert!(matches!(begin(bevy, Vec::new(), &[gone]), Err(AbyssError::EntityNotFound(_))));
    assert!(done(bevy, 1), "no batch began");
}

/// A camera the game draws with is copied as it draws, where it stands in the world, under no
/// parent, drawing only the layer what
/// is prepared is on, the engine's, with nothing of the game's on it; what is prepared stands in
/// front of it; the copy goes with the last batch.
#[test]
fn a_camera_is_copied_as_it_draws_and_nothing_more() {
    let mut world = world();
    let bevy = world.bevy_world_mut();
    let player = bevy.spawn(Transform::from_xyz(10.0, 0.0, 0.0)).id();
    let place = Transform::from_xyz(13.0, 2.0, 1.0);
    let camera = bevy
        .spawn((
            Camera3d::default(),
            Camera { order: 2, ..Default::default() },
            bevy_render::view::Msaa::Off,
            bevy_light::VolumetricFog { step_count: 32, ..Default::default() },
            crate::clouds::Clouds { coverage: 0.6, ..Default::default() },
            Transform::from_xyz(3.0, 2.0, 1.0),
            GlobalTransform::from(place),
            bevy_ecs::hierarchy::ChildOf(player),
            Follows,
        ))
        .id();
    let root = bevy.spawn(Transform::default()).id();

    begin(bevy, Vec::new(), &[root]).unwrap();
    let copies: Vec<Entity> =
        bevy.query_filtered::<Entity, bevy_ecs::query::With<PrepareCamera>>().iter(bevy).collect();
    assert_eq!(copies.len(), 1);
    let copy = bevy.entity(copies[0]);
    assert!(copy.contains::<Camera3d>() && copy.contains::<EngineOwned>());
    assert_eq!(copy.get::<bevy_render::view::Msaa>(), Some(&bevy_render::view::Msaa::Off));
    assert_eq!(
        copy.get::<bevy_light::VolumetricFog>().map(|fog| fog.step_count),
        Some(32),
        "its fog's pipelines are made with the rest"
    );
    assert_eq!(
        copy.get::<crate::clouds::Clouds>().map(|clouds| clouds.coverage),
        Some(0.6),
        "and its clouds'"
    );
    assert_eq!(copy.get::<Camera>().map(|copied| copied.order), Some(2 - 1_000));
    assert_eq!(copy.get::<Transform>(), Some(&place), "where the camera is in the world");
    assert!(!copy.contains::<bevy_ecs::hierarchy::ChildOf>());
    assert_eq!(copy.get::<RenderLayers>(), Some(&RenderLayers::layer(PREPARE_RENDER_LAYER)));
    assert!(!copy.contains::<Follows>(), "nothing of the game's");
    assert!(bevy.entity(camera).contains::<Follows>(), "the camera is as it was");

    let ahead = bevy.get::<Transform>(root).unwrap().translation;
    assert!((ahead - place.translation).length() > 3.9 && ahead.z < place.translation.z, "{ahead}");

    frames(&mut world, FRAMES);
    let bevy = world.bevy_world_mut();
    assert!(
        bevy.query_filtered::<(), bevy_ecs::query::With<PrepareCamera>>()
            .iter(bevy)
            .next()
            .is_none()
    );
}

/// Each emitter among what is prepared sends particles out, as a game's emitters are drawn only
/// while they have some.
#[test]
fn a_prepared_emitter_sends_particles_out() {
    let mut world = world();
    world.set_game_mode(GameMode::Playing).unwrap();
    let emitter = ParticleEmitter { play_on_awake: false, ..Default::default() };
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn((Transform::default(), GlobalTransform::default())).id();
    let sparks = bevy
        .spawn((
            emitter,
            Transform::default(),
            GlobalTransform::default(),
            bevy_ecs::hierarchy::ChildOf(root),
        ))
        .id();

    begin(bevy, Vec::new(), &[root]).unwrap();
    frames(&mut world, 1);

    let runs = world.bevy_world().resource::<crate::particles::simulate::ParticleRuns>();
    let out = runs.get(sparks).map_or(0, |run| run.particles.len());
    assert_eq!(out, PARTICLES as usize);
}

/// A batch waits while the material file one of its emitters names is not read, its particles drawn
/// with another meanwhile, and is done its frames after it is; one never read is waited for no
/// longer than the most a batch is.
#[test]
fn a_batch_waits_for_its_emitters_files() {
    use crate::particles::EmitterMaterial;

    let mut world = world();
    let file: bevy_asset::Handle<bevy_pbr::StandardMaterial> =
        bevy_asset::Handle::from(bevy_asset::uuid::Uuid::from_u128(7));
    let never: bevy_asset::Handle<bevy_pbr::StandardMaterial> =
        bevy_asset::Handle::from(bevy_asset::uuid::Uuid::from_u128(8));
    let emitter = |material| ParticleEmitter { material, ..Default::default() };
    let bevy = world.bevy_world_mut();
    let read_later =
        bevy.spawn((emitter(EmitterMaterial::Standard(file.clone())), Transform::default())).id();
    let unread = bevy.spawn((emitter(EmitterMaterial::Standard(never)), Transform::default())).id();

    let waits = begin(bevy, Vec::new(), &[read_later]).unwrap();
    let gives_up = begin(world.bevy_world_mut(), Vec::new(), &[unread]).unwrap();
    frames(&mut world, FRAMES + 2);
    assert!(!done(world.bevy_world(), waits), "its file is not read");

    world
        .bevy_world_mut()
        .resource_mut::<bevy_asset::Assets<bevy_pbr::StandardMaterial>>()
        .insert(file.id(), bevy_pbr::StandardMaterial::default())
        .unwrap();
    frames(&mut world, FRAMES);
    assert!(done(world.bevy_world(), waits));
    assert!(!done(world.bevy_world(), gives_up));

    frames(&mut world, super::MOST_FRAMES);
    assert!(done(world.bevy_world(), gives_up));
}
