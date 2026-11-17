//! The Scene panel's lighting: switched off, the editor's two lights shown, turned with its camera,
//! and its view the editor's layer alone, its camera's clusters never touched; switched on, all of it
//! as it was, the 2D lights with it.

use bevy_camera::Camera3d;
use bevy_camera::visibility::{RenderLayers, Visibility};
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::prelude::*;
use bevy_light::DirectionalLight;
use bevy_light::cluster::ClusterConfig;

use bevy_render::sync_world::RenderEntity;
use bevy_transform::components::Transform;

use super::{SCENE_LIGHT_LAYER, SceneLighting, scene_lighting_shown, set_scene_lighting};
use crate::engine::EngineOwned;
use crate::render::EngineCamera;

/// A world with the engine's camera, as the editor's Scene panel has it.
fn world() -> (World, Entity) {
    let mut world = World::new();
    let camera = world.spawn((Camera3d::default(), EngineOwned)).id();
    world.insert_resource(EngineCamera { entity: camera, shown: true });
    (world, camera)
}

/// Switched off, the editor's key and fill lights are shown, children of the Scene panel's camera,
/// on its layer alone, casting no shadow, the key from above and to the left of where it looks;
/// the 2D lights are off. Switched on again, the lights are hidden and the 2D lights on. The camera's
/// clusters are never touched: a view of `ClusterConfig::None` stops Bevy's GPU clustering, which
/// makes it a texture of no width.
#[test]
fn switched_off_the_scene_panel_is_lit_by_the_editors_lights() {
    let (mut world, camera) = world();
    assert!(scene_lighting_shown(&world));

    set_scene_lighting(&mut world, false);
    assert!(!scene_lighting_shown(&world));
    assert!(!crate::light2d::scene_lights_shown(&world));
    let lights = world.resource::<SceneLighting>().lights();
    for light in lights {
        let entity = world.entity(light);
        assert_eq!(entity.get::<ChildOf>().map(ChildOf::parent), Some(camera));
        assert_eq!(entity.get::<Visibility>(), Some(&Visibility::Inherited));
        assert_eq!(entity.get::<RenderLayers>(), Some(&RenderLayers::layer(SCENE_LIGHT_LAYER)));
        assert!(entity.contains::<EngineOwned>());
        assert!(!entity.get::<DirectionalLight>().unwrap().shadow_maps_enabled);
    }
    let shines = world.get::<Transform>(lights[0]).unwrap().forward();
    assert!(
        shines.z < 0.0 && shines.y < 0.0 && shines.x > 0.0,
        "{shines}: on what the camera looks at, from above and to its left"
    );
    let [key, fill] = lights.map(|light| world.get::<DirectionalLight>(light).unwrap().illuminance);
    assert!(fill < key);
    assert!(world.get::<ClusterConfig>(camera).is_none(), "its clusters never touched");

    set_scene_lighting(&mut world, true);
    assert!(scene_lighting_shown(&world));
    assert!(crate::light2d::scene_lights_shown(&world));
    for light in lights {
        assert_eq!(world.get::<Visibility>(light), Some(&Visibility::Hidden));
    }
    assert!(world.get::<ClusterConfig>(camera).is_none());
    set_scene_lighting(&mut world, false);
    set_scene_lighting(&mut world, true);
    assert_eq!(world.resource::<SceneLighting>().lights(), lights, "made once");
}

/// Nothing is made while the lighting is never switched off, but the 2D lights are told.
#[test]
fn nothing_is_made_until_it_is_switched_off() {
    let (mut world, camera) = world();
    set_scene_lighting(&mut world, true);
    assert!(world.get_resource::<SceneLighting>().is_none());
    assert!(world.get::<ClusterConfig>(camera).is_none());
    assert_eq!(world.query::<&DirectionalLight>().iter(&world).count(), 0);
}

/// In the render world, while the lighting is off, the Scene panel's view is given the editor's
/// layer alone, after Bevy's copy of its camera's own; while it is on, its layers are left as Bevy
/// copied them, and so are every other camera's.
#[test]
fn switched_off_the_scene_panels_view_sees_the_editors_layer_alone() {
    let (mut main, camera) = world();
    let mut render = World::new();
    let [view, other_view] = std::array::from_fn(|_| render.spawn(RenderLayers::layer(0)).id());
    main.entity_mut(camera).insert(RenderEntity::from(view));
    main.spawn((Camera3d::default(), RenderEntity::from(other_view)));
    set_scene_lighting(&mut main, true);
    let mut extracted = bevy_render::MainWorld::default();
    *extracted = main;
    render.insert_resource(extracted);
    let extract = render.register_system(super::extract_layers);

    render.run_system(extract).unwrap();
    assert_eq!(
        render.get::<RenderLayers>(view),
        Some(&RenderLayers::layer(0)),
        "on: as Bevy copied it"
    );

    set_scene_lighting(&mut render.resource_mut::<bevy_render::MainWorld>(), false);
    render.run_system(extract).unwrap();
    assert_eq!(render.get::<RenderLayers>(view), Some(&RenderLayers::layer(SCENE_LIGHT_LAYER)));
    assert_eq!(
        render.get::<RenderLayers>(other_view),
        Some(&RenderLayers::layer(0)),
        "a game's camera"
    );
}
