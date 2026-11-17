//! What a plugin draws in the editor's Scene panel itself: triangles in one color and lines in
//! another — a navmesh's floor and its edges — kept by a name the plugin gives it.
//!
//! # In the world, seen by the Scene panel's camera alone
//!
//! Drawn over the panel's picture, as the lines of a game's gizmos are, a floor would show through
//! the walls in front of it. So a drawing is in the world, as the grid is ([`crate::scene_grid`]):
//! depth-tested as anything is, unlit, blended, on the grid's render layer ([`SCENE_GRID_LAYER`]),
//! which the engine's camera — the Scene panel's — sees and no game's camera does. Its triangles
//! are one mesh and its lines another, a `LineList`, each with its color in its corners; the
//! triangles are drawn a little toward the camera ([`DEPTH_BIAS`]), so a floor drawn where the
//! scene's floor is shows over it rather than through it in stripes. Lines are not: the GPU refuses
//! a depth bias for them, so a plugin lifts its own where they lie on something.
//!
//! # Flat, in 2D
//!
//! In the panel's 2D view a scene's sprites and Tilemaps are drawn by a 2D camera over everything
//! the 3D camera drew (`crate::sprite`), so a drawing in the world would lie under the very floor
//! it shows. A flat drawing ([`set_scene_drawing_2d`]) is 2D meshes instead, on the same layer,
//! which the 2D camera sees as its 3D twin does, drawn after everything a scene draws in 2D
//! (`crate::sprite::DrawKey::over_all`): see-through over the floor and what stands on it, its
//! corners on the XY plane at the depth it is given.
//!
//! # The engine's, and nothing of the scene's
//!
//! Each mesh is on an entity of the engine's ([`EngineOwned`]): not saved with a scene, not put
//! back by Stop, never picked, and not in the Hierarchy. Drawn again under the same name, a drawing
//! is replaced; forgotten, it is gone. Only in the editor.

use std::collections::HashMap;

use bevy_asset::{Assets, Handle, RenderAssetUsages};
use bevy_camera::visibility::{NoFrustumCulling, RenderLayers, Visibility};
use bevy_color::{Color, ColorToComponents};
use bevy_ecs::prelude::*;
use bevy_light::{NotShadowCaster, NotShadowReceiver};
use bevy_material::AlphaMode;
use bevy_math::{Vec2, Vec3};
use bevy_mesh::{Mesh, Mesh2d, Mesh3d, PrimitiveTopology};
use bevy_pbr::wireframe::NoWireframe;
use bevy_pbr::{MeshMaterial3d, StandardMaterial};
use bevy_sprite_render::{AlphaMode2d, ColorMaterial, MeshMaterial2d};
use bevy_transform::components::Transform;

use crate::engine::EngineOwned;
use crate::render::EngineCamera;
use crate::scene_grid::SCENE_GRID_LAYER;

/// How far a drawing's triangles are drawn toward the camera, in the depth buffer's own units:
/// enough that a floor drawn on the scene's floor wins, as Bevy's depth bias takes it.
pub const DEPTH_BIAS: f32 = 100.0;

/// The drawings, by their names, each its entities; the two materials every one in the world is
/// drawn with, and the one a flat one is.
#[derive(Resource, Default)]
pub struct SceneDrawings {
    drawn: HashMap<String, Vec<Entity>>,
    fill: Option<Handle<StandardMaterial>>,
    lines: Option<Handle<StandardMaterial>>,
    flat: Option<Handle<ColorMaterial>>,
}

/// Marks a drawing's entities.
#[derive(Component, Debug, Clone, Copy, Default)]
pub struct SceneDrawing;

/// Draws `triangles` — three corners each — in `fill`, and `lines` — two corners each — in
/// `line_color`, both sRGB red, green, blue and alpha, under `name`, replacing what was drawn under
/// it. Nothing in a world with no renderer; corners past the last whole triangle or line are left
/// out.
pub fn set_scene_drawing(
    world: &mut World,
    name: &str,
    triangles: &[Vec3],
    fill: [f32; 4],
    lines: &[Vec3],
    line_color: [f32; 4],
) {
    if world.get_resource::<Assets<StandardMaterial>>().is_none() || !sees_drawings(world) {
        return;
    }

    forget_scene_drawing(world, name);
    let (fill_material, line_material) = materials(world);

    let mut made = Vec::new();
    let triangles = &triangles[..triangles.len() / 3 * 3];
    if !triangles.is_empty() {
        let mesh = colored(PrimitiveTopology::TriangleList, triangles, fill);
        made.push(spawn(world, mesh, fill_material));
    }

    let lines = &lines[..lines.len() / 2 * 2];
    if !lines.is_empty() {
        let mesh = colored(PrimitiveTopology::LineList, lines, line_color);
        made.push(spawn(world, mesh, line_material));
    }

    world.get_resource_or_insert_with(SceneDrawings::default).drawn.insert(name.to_owned(), made);
}

/// Draws `triangles` and `lines` as [`set_scene_drawing`] does, but flat: corners on the XY plane
/// at `depth` along Z, drawn by the Scene panel's 2D camera after everything a scene draws in 2D
/// (see the module's notes). Under the same names as the drawings in the world: one replaces the
/// other. Nothing in a world that draws no sprites.
pub fn set_scene_drawing_2d(
    world: &mut World,
    name: &str,
    triangles: &[Vec2],
    fill: [f32; 4],
    lines: &[Vec2],
    line_color: [f32; 4],
    depth: f32,
) {
    if world.get_resource::<Assets<ColorMaterial>>().is_none() || !sees_drawings(world) {
        return;
    }

    forget_scene_drawing(world, name);
    let material = flat_material(world);
    let flat =
        |corners: &[Vec2]| corners.iter().map(|corner| corner.extend(0.0)).collect::<Vec<_>>();

    let mut made = Vec::new();
    let triangles = &triangles[..triangles.len() / 3 * 3];
    if !triangles.is_empty() {
        let mesh = colored(PrimitiveTopology::TriangleList, &flat(triangles), fill);
        made.push(spawn_2d(world, mesh, material.clone(), depth));
    }

    let lines = &lines[..lines.len() / 2 * 2];
    if !lines.is_empty() {
        let mesh = colored(PrimitiveTopology::LineList, &flat(lines), line_color);
        made.push(spawn_2d(world, mesh, material, depth));
    }

    world.get_resource_or_insert_with(SceneDrawings::default).drawn.insert(name.to_owned(), made);
}

/// Whether there is an engine's camera to see a drawing, given the grid's layer beside the
/// scene's, as it is once the grid is made, which its 2D twin then sees too (`crate::sprite`).
fn sees_drawings(world: &mut World) -> bool {
    let Some(camera) = world.get_resource::<EngineCamera>().map(|camera| camera.entity) else {
        return false;
    };
    if world.get_resource::<Assets<Mesh>>().is_none() {
        return false;
    }

    let seen = world.get::<RenderLayers>(camera).cloned().unwrap_or_default();
    if !seen.intersects(&RenderLayers::layer(SCENE_GRID_LAYER)) {
        world.entity_mut(camera).insert(seen.with(SCENE_GRID_LAYER));
    }

    true
}

/// Takes away what was drawn under `name`; nothing where nothing was.
pub fn forget_scene_drawing(world: &mut World, name: &str) {
    let Some(entities) = world
        .get_resource_mut::<SceneDrawings>()
        .and_then(|mut drawings| drawings.drawn.remove(name))
    else {
        return;
    };

    for entity in entities {
        let _ = world.try_despawn(entity);
    }
}

/// The names of the drawings there are, in no order.
pub fn scene_drawing_names(world: &World) -> Vec<String> {
    world
        .get_resource::<SceneDrawings>()
        .map(|drawings| drawings.drawn.keys().cloned().collect())
        .unwrap_or_default()
}

/// The two materials, made the first time: corners' colors as they are, unlit and blended, both
/// faces; the triangles' drawn toward the camera.
fn materials(world: &mut World) -> (Handle<StandardMaterial>, Handle<StandardMaterial>) {
    if let Some(SceneDrawings { fill: Some(fill), lines: Some(lines), .. }) =
        world.get_resource::<SceneDrawings>()
    {
        return (fill.clone(), lines.clone());
    }

    let mut assets = world.resource_mut::<Assets<StandardMaterial>>();
    let plain = StandardMaterial {
        base_color: Color::WHITE,
        unlit: true,
        alpha_mode: AlphaMode::Blend,
        fog_enabled: false,
        cull_mode: None,
        ..StandardMaterial::default()
    };
    let fill = assets.add(StandardMaterial { depth_bias: DEPTH_BIAS, ..plain.clone() });
    let lines = assets.add(plain);

    let mut drawings = world.get_resource_or_insert_with(SceneDrawings::default);
    drawings.fill = Some(fill.clone());
    drawings.lines = Some(lines.clone());
    (fill, lines)
}

/// The flat drawings' material, made the first time: corners' colors as they are, blended.
fn flat_material(world: &mut World) -> Handle<ColorMaterial> {
    if let Some(SceneDrawings { flat: Some(flat), .. }) = world.get_resource::<SceneDrawings>() {
        return flat.clone();
    }

    let flat = world.resource_mut::<Assets<ColorMaterial>>().add(ColorMaterial {
        color: Color::WHITE,
        alpha_mode: AlphaMode2d::Blend,
        ..ColorMaterial::default()
    });
    world.get_resource_or_insert_with(SceneDrawings::default).flat = Some(flat.clone());
    flat
}

/// A mesh of `corners`, every one in `color` (sRGB), made linear as a mesh's colors are.
fn colored(topology: PrimitiveTopology, corners: &[Vec3], color: [f32; 4]) -> Mesh {
    let linear = Color::srgba(color[0], color[1], color[2], color[3]).to_linear().to_f32_array();
    let positions: Vec<[f32; 3]> = corners.iter().map(|corner| corner.to_array()).collect();
    let colors = vec![linear; corners.len()];
    Mesh::new(topology, RenderAssetUsages::RENDER_WORLD)
        .with_inserted_attribute(Mesh::ATTRIBUTE_POSITION, positions)
        .with_inserted_attribute(Mesh::ATTRIBUTE_COLOR, colors)
}

fn spawn(world: &mut World, mesh: Mesh, material: Handle<StandardMaterial>) -> Entity {
    let mesh = world.resource_mut::<Assets<Mesh>>().add(mesh);
    world
        .spawn((
            Mesh3d(mesh),
            MeshMaterial3d(material),
            Transform::default(),
            Visibility::Inherited,
            RenderLayers::layer(SCENE_GRID_LAYER),
            NotShadowCaster,
            NotShadowReceiver,
            NoWireframe,
            // Its corners leave the main world as it is drawn, so its bounds are never worked out.
            NoFrustumCulling,
            EngineOwned,
            SceneDrawing,
        ))
        .id()
}

fn spawn_2d(world: &mut World, mesh: Mesh, material: Handle<ColorMaterial>, depth: f32) -> Entity {
    let mesh = world.resource_mut::<Assets<Mesh>>().add(mesh);
    world
        .spawn((
            Mesh2d(mesh),
            MeshMaterial2d(material),
            Transform::from_xyz(0.0, 0.0, depth),
            Visibility::Inherited,
            RenderLayers::layer(SCENE_GRID_LAYER),
            NoFrustumCulling,
            EngineOwned,
            SceneDrawing,
        ))
        .id()
}

#[cfg(test)]
mod tests {
    use bevy_mesh::VertexAttributeValues;

    use super::*;

    /// A world with the engine's camera, as a world that renders has.
    fn world_with_camera() -> (World, Entity) {
        let mut world = World::new();
        world.init_resource::<Assets<Mesh>>();
        world.init_resource::<Assets<StandardMaterial>>();
        world.init_resource::<Assets<ColorMaterial>>();
        let camera = world.spawn(Transform::default()).id();
        world.insert_resource(EngineCamera { entity: camera, shown: true });
        (world, camera)
    }

    fn drawn(world: &mut World) -> Vec<(Entity, PrimitiveTopology)> {
        let mut found = world.query_filtered::<
            (Entity, &Mesh3d, &RenderLayers),
            (With<SceneDrawing>, With<EngineOwned>),
        >();
        let meshes = world.resource::<Assets<Mesh>>();
        found
            .iter(world)
            .map(|(entity, mesh, layers)| {
                assert_eq!(*layers, RenderLayers::layer(SCENE_GRID_LAYER), "on the grid's layer");
                (entity, meshes.get(&mesh.0).expect("its mesh").primitive_topology())
            })
            .collect()
    }

    /// A drawing is its triangles' mesh and its lines', the engine's, on the grid's layer, which
    /// the engine's camera is then given; its corners in its colors, made linear; drawn again under
    /// its name it is replaced, corners past the last whole triangle left out, and forgotten it is
    /// gone.
    #[test]
    fn a_drawing_is_kept_by_its_name_replaced_and_forgotten() {
        let (mut world, camera) = world_with_camera();
        let floor = [Vec3::ZERO, Vec3::X, Vec3::Z, Vec3::X];
        let edges = [Vec3::ZERO, Vec3::X];

        set_scene_drawing(
            &mut world,
            "navmesh",
            &floor,
            [1.0, 0.0, 0.0, 0.4],
            &edges,
            [0.5, 0.7, 1.0, 1.0],
        );
        let mut made = drawn(&mut world);
        made.sort_by_key(|(_, topology)| *topology as u8);
        assert_eq!(
            made.iter().map(|(_, topology)| *topology).collect::<Vec<_>>(),
            [PrimitiveTopology::LineList, PrimitiveTopology::TriangleList]
        );
        assert_eq!(scene_drawing_names(&world), ["navmesh"]);
        assert!(
            world
                .get::<RenderLayers>(camera)
                .is_some_and(|layers| layers.intersects(&RenderLayers::layer(SCENE_GRID_LAYER)))
        );

        let triangles = world.get::<Mesh3d>(made[1].0).expect("the triangles' mesh").0.clone();
        let mesh = world.resource::<Assets<Mesh>>().get(&triangles).expect("its mesh");
        let Some(VertexAttributeValues::Float32x3(positions)) =
            mesh.attribute(Mesh::ATTRIBUTE_POSITION)
        else {
            panic!("no positions");
        };
        assert_eq!(positions.len(), 3, "the corner past the last whole triangle left out");
        let Some(VertexAttributeValues::Float32x4(colors)) = mesh.attribute(Mesh::ATTRIBUTE_COLOR)
        else {
            panic!("no colors");
        };
        assert_eq!(colors[0], [1.0, 0.0, 0.0, 0.4], "pure red is the same made linear");

        set_scene_drawing(&mut world, "navmesh", &floor[..3], [0.2, 0.6, 1.0, 0.4], &[], [0.0; 4]);
        assert_eq!(drawn(&mut world).len(), 1, "replaced: the triangle alone, and no lines");
        assert!(world.get_entity(made[0].0).is_err(), "what it replaced is gone");

        forget_scene_drawing(&mut world, "navmesh");
        forget_scene_drawing(&mut world, "never drawn");
        assert!(drawn(&mut world).is_empty());
        assert!(scene_drawing_names(&world).is_empty());
    }

    /// A flat drawing is 2D meshes of the engine's on the grid's layer, at the depth it is given,
    /// its corners on the XY plane in its colors; it replaces a drawing in the world of its name,
    /// and is forgotten as one is.
    #[test]
    fn a_flat_drawing_is_2d_meshes_at_its_depth() {
        let (mut world, camera) = world_with_camera();
        set_scene_drawing(
            &mut world,
            "navmesh",
            &[Vec3::ZERO, Vec3::X, Vec3::Z],
            [1.0; 4],
            &[],
            [1.0; 4],
        );
        set_scene_drawing_2d(
            &mut world,
            "navmesh",
            &[Vec2::ZERO, Vec2::X, Vec2::Y, Vec2::ONE],
            [0.2, 0.6, 1.0, 0.4],
            &[Vec2::ZERO, Vec2::X],
            [1.0, 0.0, 0.0, 1.0],
            0.25,
        );
        assert!(drawn(&mut world).is_empty(), "the drawing in the world it replaced is gone");
        assert!(
            world
                .get::<RenderLayers>(camera)
                .is_some_and(|layers| layers.intersects(&RenderLayers::layer(SCENE_GRID_LAYER)))
        );

        let mut found = world.query_filtered::<
            (&Mesh2d, &Transform, &RenderLayers),
            (With<SceneDrawing>, With<EngineOwned>),
        >();
        let made: Vec<_> = found
            .iter(&world)
            .map(|(mesh, at, layers)| (mesh.0.clone(), *at, layers.clone()))
            .collect();
        assert_eq!(made.len(), 2, "its triangles' mesh and its lines'");
        let meshes = world.resource::<Assets<Mesh>>();
        let mut topologies = Vec::new();
        for (mesh, at, layers) in &made {
            assert_eq!(at.translation.z, 0.25, "at its depth");
            assert_eq!(*layers, RenderLayers::layer(SCENE_GRID_LAYER), "on the grid's layer");
            let mesh = meshes.get(mesh).expect("its mesh");
            let Some(VertexAttributeValues::Float32x3(positions)) =
                mesh.attribute(Mesh::ATTRIBUTE_POSITION)
            else {
                panic!("no positions");
            };
            assert!(positions.iter().all(|corner| corner[2] == 0.0), "flat on the XY plane");
            topologies.push((mesh.primitive_topology() as u8, positions.len()));
        }
        topologies.sort_unstable();
        assert_eq!(
            topologies,
            [(PrimitiveTopology::LineList as u8, 2), (PrimitiveTopology::TriangleList as u8, 3)],
            "the corner past the last whole triangle left out"
        );

        forget_scene_drawing(&mut world, "navmesh");
        assert_eq!(found.iter(&world).count(), 0);
        assert!(scene_drawing_names(&world).is_empty());
    }

    /// A world that draws nothing is given nothing to draw.
    #[test]
    fn nothing_is_drawn_without_a_renderer() {
        let mut world = World::new();
        set_scene_drawing(
            &mut world,
            "navmesh",
            &[Vec3::ZERO, Vec3::X, Vec3::Z],
            [1.0; 4],
            &[],
            [1.0; 4],
        );
        assert!(scene_drawing_names(&world).is_empty());

        set_scene_drawing_2d(
            &mut world,
            "navmesh",
            &[Vec2::ZERO, Vec2::X, Vec2::Y],
            [1.0; 4],
            &[],
            [1.0; 4],
            0.0,
        );
        assert!(scene_drawing_names(&world).is_empty());
    }
}
