use bevy_asset::RenderAssetUsages;
use bevy_ecs::system::RunSystemOnce;
use bevy_render::batching::gpu_preprocessing::GpuPreprocessingMode;

use super::*;

/// A world that draws lines, or does not, with Bevy's wireframe switch as it starts.
fn world(lines: bool) -> World {
    let mut world = World::new();
    world.insert_resource(WireframeSupport(lines));
    world.insert_resource(WireframeConfig::default());
    world
}

/// Each way of drawing goes across the boundary as its number and back; no other number is one.
#[test]
fn a_way_of_drawing_crosses_the_boundary_as_its_number() {
    for draw in [SceneDraw::Shaded, SceneDraw::Wireframe, SceneDraw::ShadedWireframe] {
        assert_eq!(SceneDraw::from_code(draw.code()), Some(draw));
    }

    assert_eq!(
        [SceneDraw::Shaded.code(), SceneDraw::Wireframe.code(), SceneDraw::ShadedWireframe.code()],
        [0, 1, 2]
    );
    assert_eq!(SceneDraw::from_code(3), None);
}

/// Where the GPU draws lines, a wireframe switches Bevy's on, in white, nearly whole alone and faint
/// over the shading; shaded switches it off again.
#[test]
fn a_wireframe_switches_bevys_on_in_its_color() {
    let mut world = world(true);

    assert_eq!(set_scene_draw(&mut world, SceneDraw::Wireframe), SceneDraw::Wireframe);
    let config = world.resource::<WireframeConfig>();
    assert!(config.global);
    assert_eq!(config.default_color, Color::srgba(1.0, 1.0, 1.0, 0.75));
    assert!(config.default_line_width > 1.0, "a pixel or less is drawn opaque");
    assert_eq!(*world.resource::<SceneDraw>(), SceneDraw::Wireframe);

    assert_eq!(set_scene_draw(&mut world, SceneDraw::ShadedWireframe), SceneDraw::ShadedWireframe);
    let config = world.resource::<WireframeConfig>();
    assert!(config.global);
    assert_eq!(config.default_color, Color::srgba(1.0, 1.0, 1.0, 0.30));

    assert_eq!(set_scene_draw(&mut world, SceneDraw::Shaded), SceneDraw::Shaded);
    assert!(!world.resource::<WireframeConfig>().global);
    assert_eq!(*world.resource::<SceneDraw>(), SceneDraw::Shaded);
}

/// Where the GPU draws no lines, or before the renderer knows, the scene stays shaded and Bevy's
/// switch off; and in a world with no renderer at all, which has no switch.
#[test]
fn without_lines_the_scene_stays_shaded() {
    let mut world = world(false);
    assert_eq!(set_scene_draw(&mut world, SceneDraw::Wireframe), SceneDraw::Shaded);
    assert!(!world.resource::<WireframeConfig>().global);
    assert_eq!(*world.resource::<SceneDraw>(), SceneDraw::Shaded);

    let mut bare = World::new();
    assert_eq!(set_scene_draw(&mut bare, SceneDraw::ShadedWireframe), SceneDraw::Shaded);
    assert_eq!(*bare.resource::<SceneDraw>(), SceneDraw::Shaded);
}

/// Asked again with what it is already drawn as, nothing is written, so asking every frame does not
/// have every mesh's wireframe worked out again.
#[test]
fn the_same_way_again_writes_nothing() {
    let mut world = world(true);
    set_scene_draw(&mut world, SceneDraw::Wireframe);
    world.clear_trackers();

    set_scene_draw(&mut world, SceneDraw::Wireframe);
    assert!(!world.is_resource_changed::<WireframeConfig>());
    assert!(!world.is_resource_changed::<SceneDraw>());

    set_scene_draw(&mut world, SceneDraw::ShadedWireframe);
    assert!(world.is_resource_changed::<WireframeConfig>());
    assert!(world.is_resource_changed::<SceneDraw>());
}

/// While the Scene panel draws a wireframe, only its camera keeps one to draw; shaded, every camera
/// keeps its own, the game's wireframes being the game's.
#[test]
fn only_the_scene_panels_camera_keeps_a_wireframe() {
    let mut world = World::new();
    let scene = world.spawn_empty().id();
    let game = world.spawn_empty().id();
    let view = |entity: Entity| RetainedViewEntity::new(MainEntity::from(entity), None, 0);

    let mut phases = ViewBinnedRenderPhases::<Wireframe3d>::default();
    phases.prepare_for_new_frame(view(scene), GpuPreprocessingMode::None);
    phases.prepare_for_new_frame(view(game), GpuPreprocessingMode::None);
    world.insert_resource(phases);

    for draw in [SceneDraw::Shaded, SceneDraw::Wireframe, SceneDraw::ShadedWireframe] {
        let drawn = SceneDrawn { draw, camera: MainEntity::from(scene) };
        assert!(keeps(&drawn, &view(scene)), "{draw:?}");
        assert_eq!(keeps(&drawn, &view(game)), draw == SceneDraw::Shaded, "{draw:?}");
    }

    world.run_system_once(keep_scene_wireframes).unwrap();
    assert_eq!(
        world.resource::<ViewBinnedRenderPhases<Wireframe3d>>().len(),
        2,
        "nothing said yet"
    );

    world.insert_resource(SceneDrawn { draw: SceneDraw::Shaded, camera: MainEntity::from(scene) });
    world.run_system_once(keep_scene_wireframes).unwrap();
    assert_eq!(world.resource::<ViewBinnedRenderPhases<Wireframe3d>>().len(), 2, "shaded");

    world.insert_resource(SceneDrawn {
        draw: SceneDraw::Wireframe,
        camera: MainEntity::from(scene),
    });
    world.run_system_once(keep_scene_wireframes).unwrap();
    let phases = world.resource::<ViewBinnedRenderPhases<Wireframe3d>>();
    assert_eq!(phases.len(), 1);
    assert!(phases.contains_key(&view(scene)));
}

/// Bevy's wireframe is added where a game has not added it, and not again where it has, which would
/// be a panic.
#[test]
fn bevys_wireframe_is_added_once() {
    for by_the_game in [false, true] {
        let mut app = App::new();
        crate::render::enable_assets(&mut app, None);
        if by_the_game {
            app.add_plugins(WireframePlugin::default());
        }

        enable(&mut app);

        assert!(app.is_plugin_added::<WireframePlugin>());
        assert!(app.is_plugin_added::<SceneDrawPlugin>());
        assert_eq!(*app.world().resource::<SceneDraw>(), SceneDraw::Shaded);
    }
}

/// What a world's embedded assets hold at Bevy's wireframe shader's path, taken out.
fn wireframe_shader(app: &App) -> Option<Vec<u8>> {
    app.world()
        .resource::<EmbeddedAssetRegistry>()
        .remove_asset(std::path::Path::new(WIREFRAME_SHADER))
        .map(|kept| kept.value().to_vec())
}

/// Bevy's wireframe plugin keeps its shader where the engine puts its own: were it moved, the
/// engine's would be put beside it and never read.
#[test]
fn bevys_wireframe_shader_is_where_the_engines_goes() {
    let mut app = App::new();
    crate::render::enable_assets(&mut app, None);
    app.add_plugins(WireframePlugin::default());

    let bevys = wireframe_shader(&app).expect("Bevy's shader at the path");
    assert_ne!(bevys.as_slice(), include_bytes!("wireframe.wesl").as_slice());
}

/// The engine's wireframe shader is in Bevy's place once the Scene panel's ways of drawing are
/// added, whether the game added Bevy's plugin or the engine did.
#[test]
fn the_engines_wireframe_shader_takes_bevys_place() {
    for by_the_game in [false, true] {
        let mut app = App::new();
        crate::render::enable_assets(&mut app, None);
        if by_the_game {
            app.add_plugins(WireframePlugin::default());
        }

        enable(&mut app);

        let kept = wireframe_shader(&app).expect("a shader at the path");
        assert_eq!(kept.as_slice(), include_bytes!("wireframe.wesl").as_slice(), "{by_the_game}");
    }
}

/// A mesh of three triangles' corners, indexed as `indices` says or not at all, and drawn as
/// `topology`.
fn three(indices: Option<Indices>, topology: PrimitiveTopology) -> Mesh {
    let mut mesh = Mesh::new(topology, RenderAssetUsages::default());
    mesh.insert_attribute(
        Mesh::ATTRIBUTE_POSITION,
        vec![[0.0f32, 0.0, 0.0], [1.0, 0.0, 0.0], [0.0, 1.0, 0.0]],
    );
    if let Some(indices) = indices {
        mesh.insert_indices(indices);
    }
    mesh
}

/// 16-bit indices are widened to the same numbers, and a list of triangles with none is given
/// every vertex in turn; 32-bit indices, and lines with none, are left as they are.
#[test]
fn what_is_widened_is_the_same_triangles() {
    let list = PrimitiveTopology::TriangleList;
    assert_eq!(widened(&three(Some(Indices::U16(vec![2, 1, 0])), list)), Some(vec![2, 1, 0]));
    assert_eq!(widened(&three(None, list)), Some(vec![0, 1, 2]));
    assert_eq!(widened(&three(Some(Indices::U32(vec![0, 1, 2])), list)), None);
    assert_eq!(widened(&three(None, PrimitiveTopology::LineList)), None);
}

/// While the Scene panel draws a wireframe, a mesh with 16-bit indices has them made 32-bit, which
/// Bevy's wireframe reads; shaded, it is left alone.
#[test]
fn a_wireframe_widens_every_meshs_indices() {
    let mut world = World::new();
    world.init_resource::<Assets<Mesh>>();
    let narrow = world
        .resource_mut::<Assets<Mesh>>()
        .add(three(Some(Indices::U16(vec![0, 1, 2])), PrimitiveTopology::TriangleList));
    let indices =
        |world: &World| world.resource::<Assets<Mesh>>().get(&narrow).unwrap().indices().cloned();

    world.insert_resource(SceneDraw::Shaded);
    world.run_system_once(widen_indices).unwrap();
    assert!(matches!(indices(&world), Some(Indices::U16(_))));

    world.insert_resource(SceneDraw::Wireframe);
    world.run_system_once(widen_indices).unwrap();
    assert!(matches!(indices(&world), Some(Indices::U32(ref wide)) if wide == &[0, 1, 2]));
}

/// A world with Bevy's wireframe and the Scene panel's ways of drawing widens a mesh's indices at its
/// next frame once a wireframe is asked for, and not before.
#[test]
fn a_frame_widens_what_a_wireframe_draws() {
    let mut app = App::new();
    crate::render::enable_assets(&mut app, None);
    enable(&mut app);
    app.finish();
    app.cleanup();

    let narrow = app
        .world_mut()
        .resource_mut::<Assets<Mesh>>()
        .add(three(Some(Indices::U16(vec![0, 1, 2])), PrimitiveTopology::TriangleList));
    let indices =
        |app: &App| app.world().resource::<Assets<Mesh>>().get(&narrow).unwrap().indices().cloned();

    app.update();
    assert!(matches!(indices(&app), Some(Indices::U16(_))));

    set_scene_draw(app.world_mut(), SceneDraw::Wireframe);
    app.update();
    assert!(matches!(indices(&app), Some(Indices::U16(_))), "no lines, so shaded");

    app.world_mut().insert_resource(WireframeSupport(true));
    set_scene_draw(app.world_mut(), SceneDraw::Wireframe);
    app.update();
    assert!(matches!(indices(&app), Some(Indices::U32(_))));
}
