//! The Scene panel's grid: its spacing by distance, its lines fading out, made once for the engine's
//! camera alone, shown and hidden, put under the camera on the ground or upright, and drawn over the
//! picture behind it.

use bevy_asset::Assets;
use bevy_camera::visibility::{RenderLayers, Visibility};
use bevy_camera::{OrthographicProjection, Projection};
use bevy_ecs::prelude::*;
use bevy_ecs::system::RunSystemOnce;
use bevy_math::{Quat, Vec3};
use bevy_mesh::{Mesh, PrimitiveTopology, VertexAttributeValues};
use bevy_pbr::{Material, MeshMaterial3d, ScreenSpaceTransmission};
use bevy_transform::components::Transform;

use super::{
    SCENE_GRID_LAYER, SceneGrid, SceneGridMaterial, follow, grid_mesh, grid_shown, set_scene_grid,
    spacing,
};
use crate::render::EngineCamera;

/// A tenth of a unit close to the ground, then a unit, ten and a hundred, ten times as far each.
#[test]
fn the_lines_are_further_apart_the_further_the_camera_is() {
    assert_eq!(spacing(0.5), 0.1);
    assert_eq!(spacing(2.0), 0.1);
    assert_eq!(spacing(5.0), 1.0);
    assert_eq!(spacing(29.0), 1.0);
    assert_eq!(spacing(31.0), 10.0);
    assert_eq!(spacing(400.0), 100.0);
    assert_eq!(spacing(1.0e6), 100.0, "no further apart than a hundred");
    assert_eq!(spacing(0.0), 0.1, "on the ground");
}

/// Lines a unit apart on the ground, each in pieces: whole near the middle, gone at their ends,
/// every tenth stronger.
#[test]
fn the_grids_lines_fade_toward_their_ends() {
    let mesh = grid_mesh();
    assert_eq!(mesh.primitive_topology(), PrimitiveTopology::LineList);
    let Some(VertexAttributeValues::Float32x3(positions)) =
        mesh.attribute(Mesh::ATTRIBUTE_POSITION)
    else {
        panic!("no positions");
    };
    let Some(VertexAttributeValues::Float32x4(colors)) = mesh.attribute(Mesh::ATTRIBUTE_COLOR)
    else {
        panic!("no colors");
    };
    assert_eq!(positions.len(), 201 * 2 * 40 * 2);
    assert!(positions.iter().all(|at| at[1] == 0.0), "on the ground");

    let alpha = |wanted: [f32; 3]| {
        let at = positions.iter().position(|at| *at == wanted).unwrap();
        colors[at][3]
    };
    assert_eq!(alpha([-100.0, 0.0, 3.0]), 0.0, "gone at its end");
    assert!(alpha([0.0, 0.0, 10.0]) > alpha([0.0, 0.0, 3.0]), "every tenth stronger");
    assert!(alpha([5.0, 0.0, 5.0]) < alpha([5.0, 0.0, 4.0]), "and no other");
    assert!(alpha([0.0, 0.0, 3.0]) > alpha([0.0, 0.0, 50.0]), "fainter further out");
    assert!(
        (alpha([0.0, 0.0, 50.0]) - super::STRONG * 0.25).abs() < 1e-6,
        "half way out, a quarter"
    );
}

/// A world with the engine's camera, as a world that renders has, looking from `at`.
fn world_with_camera(at: Vec3, projection: Projection) -> (World, Entity) {
    let mut world = World::new();
    world.init_resource::<Assets<Mesh>>();
    world.init_resource::<Assets<SceneGridMaterial>>();
    let camera = world.spawn((Transform::from_translation(at), projection)).id();
    world.insert_resource(EngineCamera { entity: camera, shown: true });
    (world, camera)
}

/// Asked for the first time, the grid is made on its own layer, which the engine's camera is
/// given beside its own, with the copy of its picture the lines are drawn over; hidden and shown
/// again as asked, and made once.
#[test]
fn the_grid_is_made_once_for_the_engines_camera() {
    let (mut world, camera) = world_with_camera(Vec3::new(0.0, 5.0, 8.0), Projection::default());
    assert!(!grid_shown(&world));
    assert!(world.get::<ScreenSpaceTransmission>(camera).is_none(), "no copy without a grid");

    set_scene_grid(&mut world, true, false);
    let grid = world.resource::<SceneGrid>().entity;
    assert!(grid_shown(&world));
    assert_eq!(world.get::<Visibility>(grid), Some(&Visibility::Inherited));
    assert_eq!(world.get::<RenderLayers>(grid), Some(&RenderLayers::layer(SCENE_GRID_LAYER)));
    assert_eq!(
        world.get::<RenderLayers>(camera),
        Some(&RenderLayers::from_layers(&[0, SCENE_GRID_LAYER]))
    );
    let copied = world.get::<ScreenSpaceTransmission>(camera).expect("the camera copies");
    assert_eq!(copied.steps, 1, "once a frame");
    let material = world.get::<MeshMaterial3d<SceneGridMaterial>>(grid).expect("its material");
    let material = world.resource::<Assets<SceneGridMaterial>>().get(&material.0).unwrap();
    assert!(material.reads_view_transmission_texture(), "drawn over the copy");

    set_scene_grid(&mut world, false, false);
    assert!(!grid_shown(&world));
    assert_eq!(world.get::<Visibility>(grid), Some(&Visibility::Hidden));

    set_scene_grid(&mut world, true, false);
    assert_eq!(world.resource::<SceneGrid>().entity, grid, "made once");
    assert_eq!(world.query::<&super::SceneGridLines>().iter(&world).count(), 1);

    // No camera, no grid.
    let mut bare = World::new();
    set_scene_grid(&mut bare, true, false);
    assert!(bare.get_resource::<SceneGrid>().is_none());
}

/// Each frame the grid is put under the camera, snapped to its stronger lines and scaled to its
/// spacing: on the ground by the camera's height, upright by its distance along Z, and by an
/// orthographic camera's size.
#[test]
fn the_grid_follows_the_camera() {
    let (mut world, camera) = world_with_camera(Vec3::new(37.0, 5.0, -12.0), Projection::default());
    set_scene_grid(&mut world, true, false);
    let grid = world.resource::<SceneGrid>().entity;

    world.run_system_once(follow).unwrap();
    let placed = *world.get::<Transform>(grid).unwrap();
    assert!(
        placed.translation.abs_diff_eq(Vec3::new(40.0, 0.002, -10.0), 1e-6),
        "under it, on the tens, lifted: {}",
        placed.translation
    );
    assert_eq!(placed.scale, Vec3::ONE);
    assert_eq!(placed.rotation, Quat::IDENTITY);

    // Below the ground, lifted toward it.
    world.get_mut::<Transform>(camera).unwrap().translation = Vec3::new(0.0, -5.0, 0.0);
    world.run_system_once(follow).unwrap();
    assert!(world.get::<Transform>(grid).unwrap().translation.y < 0.0, "lifted downward");

    // Upright, by its distance along Z, not its height: 50 is ten apart, snapped to the hundreds.
    world.get_mut::<Transform>(camera).unwrap().translation = Vec3::new(160.0, -4.0, 50.0);
    set_scene_grid(&mut world, true, true);
    world.run_system_once(follow).unwrap();
    let placed = *world.get::<Transform>(grid).unwrap();
    assert!(
        placed.translation.abs_diff_eq(Vec3::new(200.0, 0.0, 0.02), 1e-6),
        "lifted toward it along Z: {}",
        placed.translation
    );
    assert_eq!(placed.scale, Vec3::splat(10.0));
    assert!(placed.rotation.abs_diff_eq(Quat::from_rotation_x(core::f32::consts::FRAC_PI_2), 1e-6));

    // Orthographic, by half of how much it sees: twenty units, a unit apart.
    let mut ortho = OrthographicProjection::default_3d();
    ortho.area = bevy_math::Rect::new(-20.0, -20.0, 20.0, 20.0);
    *world.get_mut::<Projection>(camera).unwrap() = Projection::Orthographic(ortho);
    world.run_system_once(follow).unwrap();
    assert_eq!(world.get::<Transform>(grid).unwrap().scale, Vec3::ONE);

    // Hidden, it is left where it was.
    let was = world.get::<Transform>(grid).unwrap().translation;
    set_scene_grid(&mut world, false, true);
    world.get_mut::<Transform>(camera).unwrap().translation = Vec3::new(1000.0, 0.0, 50.0);
    world.run_system_once(follow).unwrap();
    assert_eq!(world.get::<Transform>(grid).unwrap().translation, was);
}

/// The grid's stages compose and are WGSL naga takes, given what they read of Bevy's in place of
/// Bevy's own (bevy_pbr 0.20.1, `src/render/`): over the picture behind where the camera copies
/// one, and gray where it does not.
#[test]
fn the_grids_shaders_are_valid() {
    use crate::shading::composed::{composed, module, valid};

    let stand_ins: [(&[&str], &str); 5] = [
        (&["mesh_functions"], "@group(2) @binding(0) var<storage> mesh: array<mat4x4<f32>>;
            fn get_world_from_local(instance_index: u32) -> mat4x4<f32> { return mesh[instance_index]; }
            fn mesh_position_local_to_world(world_from_local: mat4x4<f32>, vertex_position: vec4<f32>) -> vec4<f32> { return world_from_local * vertex_position; }"),
        (&["view_transformations"], "fn position_world_to_clip(world_pos: vec3<f32>) -> vec4<f32> { return vec4<f32>(world_pos, 1.0); }"),
        (&["pbr_types"], "struct PbrInput { frag_coord: vec4<f32>, world_position: vec4<f32>, }
            fn pbr_input_new() -> PbrInput { var pbr_input: PbrInput; return pbr_input; }"),
        (&["pbr_functions"], "import bevy_pbr::render::pbr_types::PbrInput;
            fn main_pass_post_lighting_processing(pbr_input: PbrInput, input_color: vec4<f32>) -> vec4<f32> { return input_color; }"),
        (&["mesh_view_bindings"], "@if(VIEW_TRANSMISSION_TEXTURE)
            @group(0) @binding(24) var view_transmission_texture: texture_2d<f32>;"),
    ];
    let mut modules: Vec<(wesl::syntax::ModulePath, &str)> = stand_ins
        .iter()
        .map(|(path, source)| (module("bevy_pbr", &[&["render"][..], path].concat()), *source))
        .collect();
    modules.push((module("abyss_core", &["grid_lines"]), super::LINES_SOURCE));
    let grid = module("abyss_core", &["scene_grid"]);
    modules.push((grid.clone(), super::GRID_SOURCE));

    for flags in [&[][..], &["VIEW_TRANSMISSION_TEXTURE"]] {
        let shader = composed(&grid, &modules, flags, "");
        assert_eq!(valid(&shader, &format!("the grid {flags:?}")), ["vertex", "fragment"]);
        assert_eq!(
            shader.contains("view_transmission_texture"),
            !flags.is_empty(),
            "reads the copy only where there is one"
        );
    }
}
