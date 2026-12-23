//! The Scene panel's sky: the game's camera drawn first gives its sky to the engine's camera while
//! the switch is on, follows it as it changes, and takes it away again; an orthographic view keeps
//! the gradient and leaves the skybox out.

use bevy_camera::{Camera, Camera3d, OrthographicProjection, PerspectiveProjection, Projection};
use bevy_color::Color;
use bevy_ecs::prelude::*;
use bevy_ecs::system::RunSystemOnce;

use super::{follow, scene_sky_shown, set_scene_sky};
use crate::engine::EngineOwned;
use crate::render::EngineCamera;
use crate::sky::Sky;

fn skybox(brightness: f32) -> bevy_light::Skybox {
    bevy_light::Skybox { brightness, ..Default::default() }
}

fn camera(world: &mut World, order: isize) -> Entity {
    world.spawn((Camera3d::default(), Camera { order, ..Default::default() })).id()
}

/// The engine's camera, as the editor's Scene panel has it, perspective.
fn engine(world: &mut World) -> Entity {
    let entity = world
        .spawn((
            Camera3d::default(),
            Camera { order: -10, ..Default::default() },
            Projection::Perspective(PerspectiveProjection::default()),
            EngineOwned,
        ))
        .id();
    world.insert_resource(EngineCamera { entity, shown: true });
    entity
}

/// What the engine's camera draws behind the scene after a frame: its Sky's top and its skybox's
/// brightness.
fn drawn(world: &mut World, engine: Entity) -> (Option<Color>, Option<f32>) {
    world.run_system_once(follow).expect("it runs");
    (
        world.get::<Sky>(engine).map(|sky| sky.top),
        world.get::<bevy_light::Skybox>(engine).map(|skybox| skybox.brightness),
    )
}

/// Nothing until the switch is on; then the sky of the game's camera drawn first, by its order;
/// another's once that one is switched off; followed as it changes; never a sky of one of the
/// engine's other cameras; and nothing again once the switch is off.
#[test]
fn the_scene_panel_draws_the_sky_of_the_game_s_camera_drawn_first() {
    let mut world = World::new();
    let engine = engine(&mut world);
    let day = Sky { top: Color::srgb(0.1, 0.4, 0.9), ..Default::default() };
    let later = camera(&mut world, 1);
    world.entity_mut(later).insert((day, skybox(700.0)));
    let first = camera(&mut world, 0);
    world.entity_mut(first).insert(skybox(500.0));
    world.spawn((
        Camera3d::default(),
        Camera { order: -5, ..Default::default() },
        Sky::default(),
        EngineOwned,
    ));

    assert_eq!(drawn(&mut world, engine), (None, None), "not until the switch is on");
    assert!(!scene_sky_shown(&world));

    set_scene_sky(&mut world, true);
    assert!(scene_sky_shown(&world));
    assert_eq!(drawn(&mut world, engine), (None, Some(500.0)), "the one drawn first, alone");

    world.get_mut::<Camera>(first).unwrap().is_active = false;
    assert_eq!(
        drawn(&mut world, engine),
        (Some(day.top), Some(700.0)),
        "one switched off is passed by"
    );

    world.get_mut::<bevy_light::Skybox>(later).unwrap().brightness = 900.0;
    world.entity_mut(later).remove::<Sky>();
    assert_eq!(drawn(&mut world, engine), (None, Some(900.0)), "followed as it changes");

    world.entity_mut(later).remove::<bevy_light::Skybox>();
    assert_eq!(
        drawn(&mut world, engine),
        (None, None),
        "none where no camera of the game's draws one"
    );

    world.entity_mut(later).insert(skybox(700.0));
    assert_eq!(drawn(&mut world, engine), (None, Some(700.0)));
    set_scene_sky(&mut world, false);
    assert_eq!(drawn(&mut world, engine), (None, None), "and none once the switch is off");
}

/// An orthographic view draws the game's gradient but not its skybox, which only a perspective
/// shows; back in perspective, it draws both again.
#[test]
fn an_orthographic_view_leaves_the_skybox_out() {
    let mut world = World::new();
    let engine = engine(&mut world);
    let day = Sky { top: Color::srgb(0.2, 0.5, 0.8), ..Default::default() };
    let game = camera(&mut world, 0);
    world.entity_mut(game).insert((day, skybox(1000.0)));
    set_scene_sky(&mut world, true);
    assert_eq!(drawn(&mut world, engine), (Some(day.top), Some(1000.0)));

    world.entity_mut(engine).insert(Projection::Orthographic(OrthographicProjection::default_3d()));
    assert_eq!(drawn(&mut world, engine), (Some(day.top), None));

    world.entity_mut(engine).insert(Projection::Perspective(PerspectiveProjection::default()));
    assert_eq!(drawn(&mut world, engine), (Some(day.top), Some(1000.0)));
}

/// The light the game's camera's sky gives lights the Scene panel too, in an orthographic view as
/// in any, and goes with the switch.
#[test]
fn the_scene_panel_is_lit_by_the_game_s_sky() {
    let mut world = World::new();
    let engine = engine(&mut world);
    let game = camera(&mut world, 0);
    let light = bevy_light::EnvironmentMapLight { intensity: 700.0, ..Default::default() };
    world.entity_mut(game).insert((skybox(1000.0), light));
    let lit = |world: &mut World| {
        world.run_system_once(follow).expect("it runs");
        world.get::<bevy_light::EnvironmentMapLight>(engine).map(|light| light.intensity)
    };

    assert_eq!(lit(&mut world), None, "not until the switch is on");
    set_scene_sky(&mut world, true);
    assert_eq!(lit(&mut world), Some(700.0));
    world.entity_mut(engine).insert(Projection::Orthographic(OrthographicProjection::default_3d()));
    assert_eq!(lit(&mut world), Some(700.0), "orthographic too");
    set_scene_sky(&mut world, false);
    assert_eq!(lit(&mut world), None);
}

/// The fog of the game's camera drawn first, distance and volumetric, is drawn in the Scene panel
/// while the switch is on, from a camera that draws fog and no sky too; followed as it changes; not
/// in an orthographic view; and gone with the switch.
#[test]
fn the_scene_panel_draws_the_game_s_fog() {
    let mut world = World::new();
    let engine = engine(&mut world);
    let game = camera(&mut world, 0);
    let haze = bevy_pbr::DistanceFog { color: Color::srgb(0.6, 0.7, 0.8), ..Default::default() };
    let thick = bevy_light::VolumetricFog { step_count: 32, ..Default::default() };
    world.entity_mut(game).insert((haze.clone(), thick));
    let fogged = |world: &mut World| {
        world.run_system_once(follow).expect("it runs");
        (
            world.get::<bevy_pbr::DistanceFog>(engine).map(|fog| fog.color),
            world.get::<bevy_light::VolumetricFog>(engine).map(|fog| fog.step_count),
        )
    };

    assert_eq!(fogged(&mut world), (None, None), "not until the switch is on");
    set_scene_sky(&mut world, true);
    assert_eq!(fogged(&mut world), (Some(haze.color), Some(32)), "a camera with fog and no sky");

    world.get_mut::<bevy_light::VolumetricFog>(game).unwrap().step_count = 96;
    world.entity_mut(game).remove::<bevy_pbr::DistanceFog>();
    assert_eq!(fogged(&mut world), (None, Some(96)), "followed as it changes");

    world.entity_mut(engine).insert(Projection::Orthographic(OrthographicProjection::default_3d()));
    assert_eq!(fogged(&mut world), (None, None), "not in an orthographic view");
    world.entity_mut(engine).insert(Projection::Perspective(PerspectiveProjection::default()));
    assert_eq!(fogged(&mut world), (None, Some(96)));

    set_scene_sky(&mut world, false);
    assert_eq!(fogged(&mut world), (None, None), "gone with the switch");
}

/// The Scene panel draws the clouds of the game's camera while the switch is on, from a camera that
/// draws clouds and no sky too; followed as they change; not in an orthographic view, which stands
/// far from where the game's camera sees them; and gone with the switch.
#[test]
fn the_scene_panel_draws_the_game_s_clouds() {
    let mut world = World::new();
    let engine = engine(&mut world);
    let game = camera(&mut world, 0);
    world.entity_mut(game).insert(crate::clouds::Clouds { coverage: 0.7, ..Default::default() });
    let clouded = |world: &mut World| {
        world.run_system_once(follow).expect("it runs");
        world.get::<crate::clouds::Clouds>(engine).map(|clouds| clouds.coverage)
    };

    assert_eq!(clouded(&mut world), None, "not until the switch is on");
    set_scene_sky(&mut world, true);
    assert_eq!(clouded(&mut world), Some(0.7), "a camera with clouds and no sky");

    world.get_mut::<crate::clouds::Clouds>(game).unwrap().coverage = 0.2;
    assert_eq!(clouded(&mut world), Some(0.2), "followed as they change");

    world.entity_mut(engine).insert(Projection::Orthographic(OrthographicProjection::default_3d()));
    assert_eq!(clouded(&mut world), None, "not in an orthographic view");
    world.entity_mut(engine).insert(Projection::Perspective(PerspectiveProjection::default()));
    assert_eq!(clouded(&mut world), Some(0.2));

    set_scene_sky(&mut world, false);
    assert_eq!(clouded(&mut world), None, "gone with the switch");
}

/// While the Scene panel's own lighting is off, the sky's light is left out of it, the sky still
/// drawn; switched on again, the sky lights it again.
#[test]
fn switched_off_the_scene_panel_is_not_lit_by_the_sky() {
    let mut world = World::new();
    let engine = engine(&mut world);
    let game = camera(&mut world, 0);
    let light = bevy_light::EnvironmentMapLight { intensity: 700.0, ..Default::default() };
    world.entity_mut(game).insert((skybox(1000.0), light));
    set_scene_sky(&mut world, true);

    crate::scene_lighting::set_scene_lighting(&mut world, false);
    world.run_system_once(follow).expect("it runs");
    assert!(world.get::<bevy_light::EnvironmentMapLight>(engine).is_none());
    assert!(world.get::<bevy_light::Skybox>(engine).is_some(), "the sky still drawn");

    crate::scene_lighting::set_scene_lighting(&mut world, true);
    world.run_system_once(follow).expect("it runs");
    assert!(world.get::<bevy_light::EnvironmentMapLight>(engine).is_some());
}
