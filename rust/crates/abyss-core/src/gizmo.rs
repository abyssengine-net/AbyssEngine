//! What the editor draws over its Scene panel: where each light and camera is, and the outline of
//! the selection.
//!
//! # Markers
//!
//! A light, a camera or a sound source draws nothing, so in the Scene panel it would be invisible
//! and unclickable. The editor draws an icon at each one, and its shape when selected: a light's
//! range, a camera's frustum, the distances a sound is heard over. [`scene_markers`] gives what
//! the editor needs for both, one row per light or camera: its position, direction, color and
//! range, or its projection. The editor draws the icons and shapes itself, over the scene.
//!
//! A Particle Emitter is marked the same way, since what it draws comes and goes: its row gives
//! the shape its particles come from, which the editor draws in the emitter's own space (its XY
//! plane for one drawn flat, as the particles are placed; see [`crate::particles`]).
//!
//! A Fog Volume is marked too: its fog shows only through a camera with volumetric fog (see
//! [`crate::volumetric`]), so its box, a unit across scaled by its transform, is how it is found
//! and placed.
//!
//! So is a Camera Shot, where its view is rather than where its entity is placed: while the game is
//! edited, where it would put a camera as play starts, at its target's eyes or behind it (see
//! [`crate::camera_shots`]), with the field of view it gives and, for a Third Person shot, the pivot
//! it turns about and its Distance.
//!
//! What is listed is what the Scene panel shows: not the engine's own camera and light, which the
//! hierarchy does not list either, and nothing hidden or disabled, by the rules a click in the
//! panel follows (see [`crate::pick`]).
//!
//! # The outline
//!
//! The Scene panel outlines the selection in orange and its descendants in blue-gray: each mesh
//! of a selected entity in the first color, and every mesh under one in the second unless it is
//! selected itself. The outline follows the mesh's silhouette on screen, not every face, and
//! shows through whatever is in front.
//!
//! [`outline`] computes that line from the mesh on the CPU, as the engine clips its UI triangles
//! (see [`crate::paint`]): each group's triangles are rasterized into a mask of the view, one bit
//! per group, and a triangle edge is on the outline where the mask, a pixel and a half beyond it
//! on its outer side, holds nothing of that group. An edge shared by two drawn faces is never on
//! it, since each finds the other there; an edge between a drawn face and an undrawn one (a
//! mesh's edge against the background) is. The result is the exact edge, which the editor draws
//! as a line on its outer side. Faces are culled as the renderer culls them: only the side its
//! material draws, by screen winding, the other face for a mesh its transform mirrors (see
//! [`crate::mirror`]).
//!
//! Geometry clipped by the camera's near plane is clipped here too, and the cut is not a mesh
//! edge, so it is not outlined.
//!
//! A sprite is outlined around its visible part, from either side: its triangles follow its
//! image's alpha, and each says which of its edges are that shape's boundary, so no others are
//! tested (see [`crate::sprite::world_triangles`]).
//!
//! # Bones
//!
//! A skin's joints draw nothing either, so the Scene panel can draw its bones over the scene: a
//! bone from each joint to each of its child joints. [`scene_bones`] gives what the editor needs,
//! one row per joint: its position, its rotation, and the joint its bone starts from. The editor
//! draws the bones itself.

use std::collections::{HashMap, HashSet};

use bevy_asset::Assets;
use bevy_camera::visibility::RenderLayers;
use bevy_camera::{Camera, Projection};
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::{ChildOf, Children};
use bevy_ecs::query::{Has, Or, With, Without};
use bevy_ecs::world::World;
use bevy_light::{DirectionalLight, PointLight, SpotLight};
use bevy_math::{Quat, Vec2, Vec3, Vec4};
use bevy_mesh::skinning::SkinnedMesh;
use bevy_mesh::{Mesh, Mesh3d};
use bevy_pbr::MeshMaterial3d;
use bevy_sprite::Sprite;
use bevy_transform::components::GlobalTransform;

use crate::audio::AudioSource;
use crate::camera_shots::{CameraDirector, CameraShot};
use crate::engine::EngineOwned;
use crate::pick::Sides;
use crate::surface::SurfaceMaterial;
use crate::ui::panel::UiPanel;

/// [`SceneMarker::kind`] of a directional light.
pub const MARKER_DIRECTIONAL_LIGHT: u32 = 0;
/// [`SceneMarker::kind`] of a point light.
pub const MARKER_POINT_LIGHT: u32 = 1;
/// [`SceneMarker::kind`] of a spot light.
pub const MARKER_SPOT_LIGHT: u32 = 2;
/// [`SceneMarker::kind`] of a camera.
pub const MARKER_CAMERA: u32 = 3;
/// [`SceneMarker::kind`] of an [`AudioSource`].
pub const MARKER_AUDIO_SOURCE: u32 = 4;
/// [`SceneMarker::kind`] of a [`UiPanel`], its rectangle in [`SceneMarker::area`].
pub const MARKER_UI_PANEL: u32 = 5;
/// [`SceneMarker::kind`]: a Particle Plane, its rectangle in [`SceneMarker::area`] in its own XZ
/// plane, X then Z; none for one that goes on for ever.
pub const MARKER_PARTICLE_PLANE: u32 = 6;
/// [`SceneMarker::kind`]: a Particle Emitter, the shape its particles come from in
/// [`SceneMarker::shape`] and [`SceneMarker::area`].
pub const MARKER_PARTICLE_EMITTER: u32 = 7;
/// [`SceneMarker::kind`]: a Trail, drawn flat where [`SceneMarker::flat`] says.
pub const MARKER_TRAIL: u32 = 8;
/// [`SceneMarker::kind`]: a Line, drawn flat where [`SceneMarker::flat`] says.
pub const MARKER_LINE: u32 = 9;
/// [`SceneMarker::kind`]: a Particle Force Field, its shape in [`SceneMarker::shape`] - a sphere, a
/// hemisphere, a cylinder or a box - and its Start Range, End Range and Length in
/// [`SceneMarker::area`], in its own units.
pub const MARKER_FORCE_FIELD: u32 = 10;

/// [`SceneMarker::kind`]: a Point Light 2D, its radius in [`SceneMarker::range`] and its inner
/// radius, outer angle and inner angle, in degrees, in [`SceneMarker::area`]; it shines in the
/// world's XY plane, about its entity's up.
pub const MARKER_POINT_LIGHT_2D: u32 = 11;
/// [`SceneMarker::kind`]: a Global Light 2D.
pub const MARKER_GLOBAL_LIGHT_2D: u32 = 12;
/// [`SceneMarker::kind`]: a Camera Bounds 2D, its box in [`SceneMarker::area`] about where it is -
/// left, bottom, right, top, in world units, its entity's scale with it - and turned nowhere, as a
/// following camera keeps to it.
pub const MARKER_CAMERA_BOUNDS_2D: u32 = 13;
/// [`SceneMarker::kind`]: a Fog Volume, Bevy's box of fog a unit across about where it is, turned
/// as its entity is and sized by its scale in the world, [`SceneMarker::scale`].
pub const MARKER_FOG_VOLUME: u32 = 14;
/// [`SceneMarker::kind`]: a Camera Shot, where its view is and how it is turned, its field of view
/// in [`SceneMarker::angle`] and the width over the height of the first camera that shows shots in
/// [`SceneMarker::aspect`]; a Third Person shot's Distance in [`SceneMarker::range`] and its pivot
/// in the first three of [`SceneMarker::area`], in the world.
pub const MARKER_CAMERA_SHOT: u32 = 15;
/// [`SceneMarker::kind`]: a Spline, where its entity is; its curve is drawn as a game's gizmos are
/// (see `crate::spline`).
pub const MARKER_SPLINE: u32 = 16;

/// [`SceneMarker::shape`] of a cone, [`SceneMarker::area`] its angle, radius and thickness.
pub const SHAPE_CONE: u32 = 0;
/// [`SceneMarker::shape`] of a sphere, [`SceneMarker::area`] its radius and thickness.
pub const SHAPE_SPHERE: u32 = 1;
/// [`SceneMarker::shape`] of a hemisphere, [`SceneMarker::area`] its radius and thickness.
pub const SHAPE_HEMISPHERE: u32 = 2;
/// [`SceneMarker::shape`] of a box, [`SceneMarker::area`] its width, height and depth.
pub const SHAPE_BOX: u32 = 3;
/// [`SceneMarker::shape`] of a circle, [`SceneMarker::area`] its radius, thickness and arc.
pub const SHAPE_CIRCLE: u32 = 4;
/// [`SceneMarker::shape`] of an edge, [`SceneMarker::area`] its length.
pub const SHAPE_EDGE: u32 = 5;
/// [`SceneMarker::shape`] of a Particle Force Field's cylinder, standing along its Y.
pub const SHAPE_CYLINDER: u32 = 6;

/// [`SceneMarker::projection`] of a camera projecting some way of its own, which has no shape here.
pub const PROJECTION_OTHER: u32 = 0;
/// [`SceneMarker::projection`] of a perspective camera.
pub const PROJECTION_PERSPECTIVE: u32 = 1;
/// [`SceneMarker::projection`] of an orthographic camera.
pub const PROJECTION_ORTHOGRAPHIC: u32 = 2;
/// [`SceneMarker::projection`] of a Pixel Perfect Camera: orthographic, what it sees the engine's
/// own from its Reference Resolution ([`crate::pixel_camera::shown_area`]), so nothing drags it.
pub const PROJECTION_PIXEL: u32 = 3;

/// One light or camera, as the Scene panel marks it. `#[repr(C)]`, 120 bytes, mirrored in C#.
///
/// An entity that is a light and a camera both has a row for each.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct SceneMarker {
    /// The entity, as [`Entity::to_bits`] packs it.
    pub entity: u64,
    /// What it is: one of the `MARKER_` constants.
    pub kind: u32,
    /// How a camera projects: one of the `PROJECTION_` constants. Zero for a light.
    pub projection: u32,
    /// A light's color, in sRGB, as a person picks it. Zero for a camera.
    pub color: [f32; 4],
    /// Where it is, in world space.
    pub position: [f32; 3],
    /// How far a point or spot light reaches, a Point Light 2D's radius, or how far a Third Person
    /// shot is from its pivot, in world units. Zero otherwise.
    pub range: f32,
    /// Which way it is turned, as a quaternion, `x`, `y`, `z`, `w`. A light shines, and a camera
    /// looks, along its `-Z`.
    pub rotation: [f32; 4],
    /// A spot light's outer angle, from its middle to its edge, or a perspective camera's or a
    /// Camera Shot's field of view, from the top of what it sees to the bottom; in radians. Zero
    /// otherwise.
    pub angle: f32,
    /// A perspective camera's width over its height, or a Camera Shot's. Zero otherwise.
    pub aspect: f32,
    /// How far in front of a camera its near plane is, in world units, or how near a source of
    /// sound is heard whole. Zero for a light.
    pub near: f32,
    /// How far in front of a camera its far plane is, in world units, or how far a source of sound
    /// falls off to. Zero for a light.
    pub far: f32,
    /// What an orthographic camera sees, in its own space: left, bottom, right, top, in world
    /// units; or a UI panel's rectangle the same way, its entity's scale with it; or a Particle
    /// Emitter's shape's numbers, in the order its [`SceneMarker::shape`] says, in the emitter's
    /// own units, its scale not with them; or a Point Light 2D's inner radius, outer angle and
    /// inner angle, in degrees; or a Third Person shot's pivot, in the world, then zero. Zero
    /// otherwise.
    pub area: [f32; 4],
    /// How big it is along its own X, Y and Z, as its entity's scale says in the world.
    pub scale: [f32; 3],
    /// A Particle Emitter's shape: one of the `SHAPE_` constants. Zero otherwise.
    pub shape: u32,
    /// One for a Particle Emitter drawn flat, which lays its shape in its XY plane. Zero
    /// otherwise.
    pub flat: u32,
    /// Nothing; the layout's padding, written as zero.
    pub reserved: u32,
}

/// Every light, camera, source of sound, UI panel, Particle Plane, Particle Emitter, Trail, Line,
/// Particle Force Field, 2D light, Camera Bounds 2D, Fog Volume, Camera Shot and Spline the Scene
/// panel marks, by entity, and on one entity in that order; see the module's notes.
pub fn scene_markers(world: &mut World) -> Vec<SceneMarker> {
    let mut query = world.query_filtered::<(
        Entity,
        &GlobalTransform,
        Option<&DirectionalLight>,
        Option<&PointLight>,
        Option<&SpotLight>,
        Has<Camera>,
        Option<&Projection>,
        Option<&AudioSource>,
        Option<&UiPanel>,
        Option<&crate::particles::collision::ParticlePlane>,
        Option<&crate::particles::ParticleEmitter>,
        Option<&crate::trail::Trail>,
        Option<&crate::line::Line>,
        Option<&crate::particles::field::ParticleForceField>,
        (
            Option<&crate::light2d::PointLight2D>,
            Has<crate::light2d::GlobalLight2D>,
            Option<&crate::camera_follow::CameraBounds2D>,
            Has<bevy_light::FogVolume>,
        ),
    ), (
        Or<(
            With<DirectionalLight>,
            With<PointLight>,
            With<SpotLight>,
            With<Camera>,
            With<AudioSource>,
            With<UiPanel>,
            With<crate::particles::collision::ParticlePlane>,
            With<crate::particles::ParticleEmitter>,
            With<crate::trail::Trail>,
            With<crate::line::Line>,
            With<crate::particles::field::ParticleForceField>,
            With<crate::light2d::PointLight2D>,
            With<crate::light2d::GlobalLight2D>,
            With<crate::camera_follow::CameraBounds2D>,
            With<bevy_light::FogVolume>,
        )>,
        Without<EngineOwned>,
    )>();
    // Apart from the rest, which fill all fifteen places Bevy gives a query's `Or`.
    let mut shots = world.query_filtered::<Entity, (With<CameraShot>, Without<EngineOwned>)>();
    let mut splines = world.query_filtered::<(Entity, &GlobalTransform), (
        With<crate::spline::Spline>,
        Without<EngineOwned>,
    )>();
    let mut directors = world.query_filtered::<&Projection, (With<CameraDirector>, With<Camera>)>();

    let world = &*world;
    let mut markers = Vec::new();

    for (
        entity,
        transform,
        directional,
        point,
        spot,
        camera,
        projection,
        source,
        panel,
        plane,
        emitter,
        trail,
        line,
        field,
        (light_2d, global_2d, bounds, fog),
    ) in query.iter(world)
    {
        if !crate::pick::shown(world, entity) {
            continue;
        }

        let (scale, rotation, position) = transform.to_scale_rotation_translation();
        let at = SceneMarker {
            entity: entity.to_bits(),
            position: position.to_array(),
            rotation: rotation.to_array(),
            scale: scale.to_array(),
            ..SceneMarker::default()
        };

        if let Some(light) = directional {
            markers.push(SceneMarker {
                kind: MARKER_DIRECTIONAL_LIGHT,
                color: srgb(light.color),
                ..at
            });
        }

        if let Some(light) = point {
            markers.push(SceneMarker {
                kind: MARKER_POINT_LIGHT,
                color: srgb(light.color),
                range: light.range,
                ..at
            });
        }

        if let Some(light) = spot {
            markers.push(SceneMarker {
                kind: MARKER_SPOT_LIGHT,
                color: srgb(light.color),
                range: light.range,
                angle: light.outer_angle,
                ..at
            });
        }

        if camera {
            let at = match crate::camera_shots::said_while_looking_through(world, entity) {
                Some(said) => {
                    let (scale, rotation, position) = said.to_scale_rotation_translation();
                    SceneMarker {
                        position: position.to_array(),
                        rotation: rotation.to_array(),
                        scale: scale.to_array(),
                        ..at
                    }
                }
                None => at,
            };
            let mut marker = camera_marker(at, projection);
            if let Some(area) = crate::pixel_camera::shown_area(world, entity) {
                marker.area = area;
                marker.projection = PROJECTION_PIXEL;
            }
            markers.push(marker);
        }

        if let Some(source) = source {
            markers.push(SceneMarker {
                kind: MARKER_AUDIO_SOURCE,
                near: source.min_distance,
                far: source.max_distance,
                ..at
            });
        }

        if let Some(panel) = panel {
            let half = panel.size * scale.truncate() / 2.0;
            markers.push(SceneMarker {
                kind: MARKER_UI_PANEL,
                area: [-half.x, -half.y, half.x, half.y],
                ..at
            });
        }

        if let Some(plane) = plane {
            let half = plane.size * Vec2::new(scale.x, scale.z).abs() / 2.0;
            markers.push(SceneMarker {
                kind: MARKER_PARTICLE_PLANE,
                area: if plane.infinite { [0.0; 4] } else { [-half.x, -half.y, half.x, half.y] },
                ..at
            });
        }

        if let Some(emitter) = emitter {
            let (shape, area) = shape_marked(emitter.shape);
            markers.push(SceneMarker {
                kind: MARKER_PARTICLE_EMITTER,
                shape,
                area,
                flat: emitter.flat.into(),
                ..at
            });
        }

        if let Some(trail) = trail {
            markers.push(SceneMarker { kind: MARKER_TRAIL, flat: trail.flat.into(), ..at });
        }

        if let Some(line) = line {
            markers.push(SceneMarker { kind: MARKER_LINE, flat: line.flat.into(), ..at });
        }

        if let Some(field) = field {
            use crate::particles::field::ForceFieldShape;
            let shape = match field.shape {
                ForceFieldShape::Sphere => SHAPE_SPHERE,
                ForceFieldShape::Hemisphere => SHAPE_HEMISPHERE,
                ForceFieldShape::Cylinder => SHAPE_CYLINDER,
                ForceFieldShape::Box => SHAPE_BOX,
            };
            markers.push(SceneMarker {
                kind: MARKER_FORCE_FIELD,
                shape,
                area: [field.start_range, field.end_range, field.length, 0.0],
                ..at
            });
        }

        if let Some(light) = light_2d {
            markers.push(SceneMarker {
                kind: MARKER_POINT_LIGHT_2D,
                color: srgb(light.color),
                range: light.radius,
                area: [light.inner_radius, light.outer_angle, light.inner_angle, 0.0],
                ..at
            });
        }

        if global_2d {
            let color = world
                .get::<crate::light2d::GlobalLight2D>(entity)
                .map_or([1.0; 4], |light| srgb(light.color));
            markers.push(SceneMarker { kind: MARKER_GLOBAL_LIGHT_2D, color, ..at });
        }

        if let Some(bounds) = bounds {
            let half = (bounds.size * scale.truncate().abs()).max(bevy_math::Vec2::ZERO) / 2.0;
            markers.push(SceneMarker {
                kind: MARKER_CAMERA_BOUNDS_2D,
                rotation: bevy_math::Quat::IDENTITY.to_array(),
                area: [-half.x, -half.y, half.x, half.y],
                ..at
            });
        }

        if fog {
            markers.push(SceneMarker { kind: MARKER_FOG_VOLUME, ..at });
        }
    }

    let shots: Vec<Entity> = shots.iter(world).collect();
    if !shots.is_empty() {
        let aspect = directors
            .iter(world)
            .find_map(|projection| match projection {
                Projection::Perspective(perspective) => Some(perspective.aspect_ratio),
                _ => None,
            })
            .unwrap_or(16.0 / 9.0);
        for shot in shots {
            if !crate::pick::shown(world, shot) {
                continue;
            }
            let Some(mark) = crate::camera_shots::mark_of(world, shot) else {
                continue;
            };
            let (pivot, distance) = mark.orbit.unwrap_or_default();
            markers.push(SceneMarker {
                entity: shot.to_bits(),
                kind: MARKER_CAMERA_SHOT,
                projection: PROJECTION_PERSPECTIVE,
                position: mark.at.to_array(),
                rotation: mark.turn.to_array(),
                angle: mark.fov,
                aspect,
                range: distance,
                area: [pivot.x, pivot.y, pivot.z, 0.0],
                scale: [1.0; 3],
                ..SceneMarker::default()
            });
        }
    }

    for (spline, transform) in splines.iter(world) {
        if crate::pick::shown(world, spline) {
            let (scale, rotation, position) = transform.to_scale_rotation_translation();
            markers.push(SceneMarker {
                entity: spline.to_bits(),
                kind: MARKER_SPLINE,
                position: position.to_array(),
                rotation: rotation.to_array(),
                scale: scale.to_array(),
                ..SceneMarker::default()
            });
        }
    }

    // By index, which is the order the entities were made in, as a packed id is not.
    markers.sort_by_key(|marker| (Entity::from_bits(marker.entity).index().index(), marker.kind));
    markers
}

/// A color in sRGB, as a person picks it and as an icon is drawn.
fn srgb(color: bevy_color::Color) -> [f32; 4] {
    let color = color.to_srgba();
    [color.red, color.green, color.blue, color.alpha]
}

/// A Particle Emitter's shape as its row says it: which shape, and its numbers in the order the
/// shape has them.
fn shape_marked(shape: crate::particles::ParticleShape) -> (u32, [f32; 4]) {
    use crate::particles::ParticleShape;

    match shape {
        ParticleShape::Cone { angle, radius, thickness } => {
            (SHAPE_CONE, [angle, radius, thickness, 0.0])
        }
        ParticleShape::Sphere { radius, thickness } => {
            (SHAPE_SPHERE, [radius, thickness, 0.0, 0.0])
        }
        ParticleShape::Hemisphere { radius, thickness } => {
            (SHAPE_HEMISPHERE, [radius, thickness, 0.0, 0.0])
        }
        ParticleShape::Box { width, height, depth } => (SHAPE_BOX, [width, height, depth, 0.0]),
        ParticleShape::Circle { radius, thickness, arc } => {
            (SHAPE_CIRCLE, [radius, thickness, arc, 0.0])
        }
        ParticleShape::Edge { length } => (SHAPE_EDGE, [length, 0.0, 0.0, 0.0]),
    }
}

/// A camera's row, with how it projects.
fn camera_marker(at: SceneMarker, projection: Option<&Projection>) -> SceneMarker {
    let camera = SceneMarker { kind: MARKER_CAMERA, ..at };

    match projection {
        Some(Projection::Perspective(perspective)) => SceneMarker {
            projection: PROJECTION_PERSPECTIVE,
            angle: perspective.fov,
            aspect: perspective.aspect_ratio,
            near: perspective.near,
            far: perspective.far,
            ..camera
        },
        Some(Projection::Orthographic(orthographic)) => SceneMarker {
            projection: PROJECTION_ORTHOGRAPHIC,
            near: orthographic.near,
            far: orthographic.far,
            area: [
                orthographic.area.min.x,
                orthographic.area.min.y,
                orthographic.area.max.x,
                orthographic.area.max.y,
            ],
            ..camera
        },
        Some(Projection::Custom(_)) | None => camera,
    }
}

/// One joint of a skin, as the Scene panel draws a skin's bones. `#[repr(C)]`, 48 bytes, mirrored
/// in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct SceneBone {
    /// The joint, as [`Entity::to_bits`] packs it.
    pub entity: u64,
    /// The joint its bone starts from: the nearest above it that is a joint of a skin too, packed
    /// the same way; zero for one with none.
    pub parent: u64,
    /// Where it is, in world space.
    pub position: [f32; 3],
    /// Which way it is turned, as a quaternion, `x`, `y`, `z`, `w`.
    pub rotation: [f32; 4],
    /// Nothing; the layout's padding, written as zero.
    pub reserved: u32,
}

/// Every joint of every skin the Scene panel shows, each once, however many skins share it; see
/// the module's notes. A skin is shown as a mesh is (see [`crate::pick`]): not the engine's own,
/// nor one hidden or switched off, nor one drawn still while its joints are not bound.
pub fn scene_bones(world: &mut World) -> Vec<SceneBone> {
    let mut query = world.query_filtered::<
        (Entity, &SkinnedMesh),
        (Without<EngineOwned>, Without<crate::animation::SkinPending>),
    >();
    let world = &*world;

    let mut joints = Vec::new();
    let mut known = HashSet::new();
    for (entity, skin) in query.iter(world) {
        if !crate::pick::shown(world, entity) {
            continue;
        }

        for &joint in &skin.joints {
            if world.get::<GlobalTransform>(joint).is_some() && known.insert(joint) {
                joints.push(joint);
            }
        }
    }

    // By index, which is the order the entities were made in, as a packed id is not.
    joints.sort_by_key(|joint| joint.index().index());
    joints
        .iter()
        .map(|&joint| {
            let (_, rotation, position) = world
                .get::<GlobalTransform>(joint)
                .map(GlobalTransform::to_scale_rotation_translation)
                .unwrap_or_default();
            SceneBone {
                entity: joint.to_bits(),
                parent: joint_above(world, joint, &known).map_or(0, Entity::to_bits),
                position: position.to_array(),
                rotation: rotation.to_array(),
                reserved: 0,
            }
        })
        .collect()
}

/// The nearest entity above `joint` that is one of `joints`.
fn joint_above(world: &World, joint: Entity, joints: &HashSet<Entity>) -> Option<Entity> {
    let mut at = joint;

    // Bounded by the entities there are, so a parent chain that somehow looped would stop.
    for _ in 0..=world.entities().len() {
        at = world.get::<ChildOf>(at)?.parent();
        if joints.contains(&at) {
            return Some(at);
        }
    }

    None
}

/// How the Scene panel's camera sees, as the editor says it. `#[repr(C)]`, 48 bytes, mirrored in
/// C#.
///
/// As the engine's camera is (see [`crate::render::set_projection`]): where it is, which way it is
/// turned, how wide it sees and how near, and how big the view it draws into is, in the units the
/// outline is wanted in; for an orthographic camera, how tall a piece of the world it sees in
/// place of how wide an angle.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct Lens {
    /// Where the camera is, in world space.
    pub position: [f32; 3],
    /// Which way it is turned, as a quaternion, `x`, `y`, `z`, `w`; it looks along its `-Z`.
    pub rotation: [f32; 4],
    /// Its field of view, from the top of the view to the bottom, in radians.
    pub fov: f32,
    /// How far in front of it its near plane is, in world units.
    pub near: f32,
    /// How wide the view is.
    pub width: f32,
    /// How tall.
    pub height: f32,
    /// For an orthographic camera, half of how much of the world its view shows from its top to
    /// its bottom, in world units, its field of view zero; zero for a perspective one.
    pub half_height: f32,
}

/// One edge of an outline, on the screen. `#[repr(C)]`, 28 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct OutlineEdge {
    /// Where it starts, from the view's top-left corner, down being down, in the lens's units.
    pub from: [f32; 2],
    /// Where it ends.
    pub to: [f32; 2],
    /// Which way is out of the shape it goes round, of length one.
    pub outward: [f32; 2],
    /// Zero for an edge of what is picked; one for an edge of what is under it.
    pub child: u32,
}

/// How far beyond an edge, in the lens's units, the picture is asked whether anything of its group
/// is there: past the pixel the edge itself is in, whichever way it crosses it.
const PROBE: f32 = 1.5;

/// The largest view, across or down, an outline is worked out for: a picture of that many pixels
/// each way is a quarter of a gigabyte.
const LARGEST_VIEW: f32 = 16_384.0;

/// The outline of what `picked` draws, and of what is under it, seen through `lens`; see the
/// module's notes. None for a lens that sees nothing.
pub fn outline(world: &World, picked: &[Entity], lens: &Lens) -> Vec<OutlineEdge> {
    let Some(view) = View::new(lens) else {
        return Vec::new();
    };

    let meshes = world.get_resource::<Assets<Mesh>>();
    let materials = world.get_resource::<Assets<SurfaceMaterial>>();

    let (parents, children) = outlined(world, picked);
    let mut picture = Picture::new(view.size);
    let mut shapes: [Vec<Shape<Vec2>>; 2] = [Vec::new(), Vec::new()];

    for (group, entities) in [parents, children].iter().enumerate() {
        for &entity in entities {
            if let Some(triangles) = crate::sprite::world_triangles(world, entity) {
                for (triangle, edge) in triangles {
                    let seen = triangle.map(|corner| view.to_view(corner));
                    if let Some(mut shape) = clip_near(seen, view.near)
                        && drawn(&view, seen, Sides::Both)
                    {
                        shape.inside = edge.map(|edge| !edge);
                        let shape = shape.on_screen(&view);
                        picture.fill(&shape, 1 << group);
                        shapes[group].push(shape);
                    }
                }
                continue;
            }

            let (Some(mesh), Some(transform)) =
                (world.get::<Mesh3d>(entity), world.get::<GlobalTransform>(entity))
            else {
                continue;
            };

            let Some(mesh) = meshes.and_then(|meshes| meshes.get(&mesh.0)) else {
                continue;
            };

            let sides = world
                .get::<MeshMaterial3d<SurfaceMaterial>>(entity)
                .and_then(|material| materials?.get(&material.0))
                .map_or(Sides::Both, |material| {
                    Sides::drawn_through(material.base.cull_mode, transform)
                });

            let Some(triangles) = crate::pick::world_triangles(world, entity, mesh, transform)
            else {
                continue;
            };

            let first = shapes[group].len();
            let mut corners = Corners::default();
            let mut named = Vec::new();

            for triangle in triangles {
                let seen = triangle.map(|corner| view.to_view(corner));
                if !drawn(&view, seen, sides) {
                    continue;
                }

                if let Some(shape) = clip_near(seen, view.near) {
                    let shape = shape.on_screen(&view);
                    picture.fill(&shape, 1 << group);
                    shapes[group].push(shape);
                    named.push(triangle.map(|corner| corners.name(corner)));
                }
            }

            inside(&mut shapes[group][first..], &named);
        }
    }

    let mut edges = Vec::new();
    for (group, shapes) in shapes.iter().enumerate() {
        for shape in shapes {
            trace(shape, &picture, group as u32, &mut edges);
        }
    }

    edges
}

/// What is outlined, in two groups: what is picked and draws a mesh or a sprite, and what draws one
/// under it and is not picked itself.
fn outlined(world: &World, picked: &[Entity]) -> (Vec<Entity>, Vec<Entity>) {
    let seen = crate::pick::seen(world);
    let unlayered = RenderLayers::default();
    let draws = |entity: Entity| {
        !crate::active::is_off(world, entity)
            && (world.get::<Mesh3d>(entity).is_some() || world.get::<Sprite>(entity).is_some())
            && world.get::<GlobalTransform>(entity).is_some()
            && world.get::<RenderLayers>(entity).unwrap_or(&unlayered).intersects(&seen)
            && crate::pick::shown(world, entity)
    };

    let mut parents = Vec::new();
    let mut known: HashSet<Entity> = HashSet::new();
    for &entity in picked {
        if known.insert(entity) && draws(entity) {
            parents.push(entity);
        }
        // A panel drawn by its surface, the engine's: outlined as the panel itself is.
        if let Some(parts) = world.get::<crate::ui::panel::PanelParts>(entity)
            && known.insert(parts.surface)
            && draws(parts.surface)
        {
            parents.push(parts.surface);
        }
    }

    // In the order the hierarchy lists them, each picked entity's in turn: what an undo puts back
    // where it was, as another entity, is drawn as it was, where the lines of one overlap
    // another's.
    let mut children = Vec::new();
    let mut visited: HashSet<Entity> = HashSet::new();
    let mut stack: Vec<Entity> = picked.iter().rev().copied().collect();

    while let Some(entity) = stack.pop() {
        if !known.contains(&entity) && visited.insert(entity) && draws(entity) {
            children.push(entity);
        }

        if let Some(under) = world.get::<Children>(entity) {
            stack.extend(under.iter().rev().filter(|child| !visited.contains(child)));
        }
    }

    (parents, children)
}

/// The corners of one mesh, each named by a number, the same for every triangle it is a corner of:
/// a mesh gives each triangle corners of its own where they differ in anything but where they are,
/// a cube's three at each of its corners, one for each face, and those are one corner here.
#[derive(Default)]
struct Corners {
    named: HashMap<[i64; 3], u32>,
}

impl Corners {
    /// How finely a corner is told apart from another, in the mesh's own units: two closer than
    /// this are the same corner.
    const APART: f32 = 1.0 / 65_536.0;

    fn name(&mut self, corner: Vec3) -> u32 {
        let at = (corner / Self::APART).round().to_array().map(|each| each as i64);
        let next = self.named.len() as u32;
        *self.named.entry(at).or_insert(next)
    }
}

/// Marks each side of these shapes, one mesh's, that two of them share from either side of it on
/// the screen: the side between two faces that are both drawn and turned the same way, a cube's
/// between two of the faces it shows. It is inside what the mesh draws, so it is never on the
/// outline, and it is not looked along; nor would a look along it near its ends find what is
/// inside, where its other side meets the outline at a corner. `named` is each shape's triangle's
/// corners.
fn inside(shapes: &mut [Shape<Vec2>], named: &[[u32; 3]]) {
    // Each side of each shape that is a side of its triangle: its two corners, the lower first, and
    // which side of it, going from that corner to the other, the shape is on.
    let mut sides: Vec<(u32, u32, bool, usize, usize)> = Vec::new();

    for (index, shape) in shapes.iter().enumerate() {
        let middle = shape.middle();

        for (from, to, side) in shape.sides() {
            let Some(side) = side else {
                continue;
            };

            let (start, end) = (named[index][side], named[index][(side + 1) % 3]);
            let turn = (to - from).perp_dot(middle - from);
            if turn == 0.0 {
                continue;
            }

            let left = (turn > 0.0) == (start < end);
            sides.push((start.min(end), start.max(end), left, index, side));
        }
    }

    sides.sort_unstable_by_key(|&(low, high, ..)| (low, high));

    for shared in sides.chunk_by(|a, b| (a.0, a.1) == (b.0, b.1)) {
        let left = shared.iter().any(|side| side.2);
        let right = shared.iter().any(|side| !side.2);

        if left && right {
            for &(.., index, side) in shared {
                shapes[index].inside[side] = true;
            }
        }
    }
}

/// Whether a triangle, in the camera's own space, is drawn with `sides`: the screen sees its front
/// where it winds counter-clockwise, which is where its normal faces the camera - toward the origin
/// for a perspective camera, and toward `+Z`, against where it looks, for an orthographic one.
pub(crate) fn drawn(view: &View, [a, b, c]: [Vec3; 3], sides: Sides) -> bool {
    let toward = if view.orthographic { Vec3::Z } else { -a };
    let facing = (b - a).cross(c - a).dot(toward);

    match sides {
        Sides::Front => facing > 0.0,
        Sides::Back => facing < 0.0,
        Sides::Both => facing != 0.0,
    }
}

/// The camera, worked out from a [`Lens`].
pub(crate) struct View {
    position: Vec3,
    /// The camera's rotation undone.
    inverse: Quat,
    pub(crate) near: f32,
    /// What a point one unit in front of the camera and one unit right, or up, is across the view,
    /// as a fraction of half of it; for an orthographic camera, what a point one unit right, or up,
    /// is at any depth.
    scale: Vec2,
    pub(crate) size: Vec2,
    /// Whether the camera is orthographic, which sees no nearer what is nearer.
    pub(crate) orthographic: bool,
}

impl View {
    /// The camera a lens describes, or none where it sees nothing: a view with no size or too big
    /// to picture, a field of view that is not one, a perspective near plane at or behind it, an
    /// orthographic view no height of the world, or anything not a finite number.
    pub(crate) fn new(lens: &Lens) -> Option<Self> {
        let position = Vec3::from(lens.position);
        let size = Vec2::new(lens.width, lens.height);

        // A rotation of no length, or not a number, turns nothing; normalizing one would give
        // what is not a number, or panic where glam's asserts are built in.
        let rotation = Vec4::from_array(lens.rotation).try_normalize().map(Quat::from_vec4)?;

        let orthographic = lens.fov == 0.0;
        let projects = if orthographic {
            lens.half_height > 0.0 && lens.half_height.is_finite()
        } else {
            lens.fov > 0.0 && lens.fov < core::f32::consts::PI && lens.near > 0.0
        };
        let sees = position.is_finite()
            && projects
            && lens.near.is_finite()
            && size.cmpge(Vec2::ONE).all()
            && size.cmple(Vec2::splat(LARGEST_VIEW)).all();

        if !sees {
            return None;
        }

        // Half of what the view takes in from its middle to its top, a unit ahead or anywhere.
        let reach = if orthographic { lens.half_height } else { (lens.fov / 2.0).tan() };
        let aspect = size.x / size.y;

        Some(Self {
            position,
            inverse: rotation.inverse(),
            near: lens.near,
            scale: Vec2::new(1.0 / (reach * aspect), 1.0 / reach),
            size,
            orthographic,
        })
    }

    /// How near a point in the camera's own space is, as a number that is larger the nearer it is
    /// and goes along a line across a triangle on the screen: its depth's inverse for a perspective
    /// camera, and how far toward the camera it is for an orthographic one.
    pub(crate) fn nearness(&self, point: Vec3) -> f32 {
        if self.orthographic { point.z } else { 1.0 / -point.z }
    }

    /// A point of the world in the camera's own space: right is `+X`, up is `+Y`, and it looks
    /// along `-Z`.
    pub(crate) fn to_view(&self, point: Vec3) -> Vec3 {
        self.inverse * (point - self.position)
    }

    /// A point in the camera's own space, in front of it, on the screen.
    pub(crate) fn to_screen(&self, point: Vec3) -> Vec2 {
        let depth = if self.orthographic { 1.0 } else { -point.z };
        Vec2::new(
            (point.x * self.scale.x / depth + 1.0) * 0.5 * self.size.x,
            (1.0 - point.y * self.scale.y / depth) * 0.5 * self.size.y,
        )
    }
}

/// A triangle, or what is left of one in front of the near plane, which is at most four corners.
#[derive(Debug, Clone, Copy, PartialEq)]
pub(crate) struct Shape<T> {
    pub(crate) corners: [T; 4],
    /// Which side of the triangle the side from each corner to the next is, from its first corner
    /// to its second, its second to its third, or its third to its first; or none, where the near
    /// plane cut it.
    sides: [Option<usize>; 4],
    /// Whether each side of the triangle is inside what its mesh draws; see [`inside`].
    inside: [bool; 3],
    pub(crate) count: usize,
}

impl Shape<Vec3> {
    /// The same shape on the screen.
    fn on_screen(&self, view: &View) -> Shape<Vec2> {
        Shape {
            corners: self.corners.map(|corner| view.to_screen(corner)),
            sides: self.sides,
            inside: self.inside,
            count: self.count,
        }
    }
}

impl<T: Copy> Shape<T> {
    /// Its sides, each from a corner to the next, and which side of the triangle each is.
    fn sides(&self) -> impl Iterator<Item = (T, T, Option<usize>)> + '_ {
        (0..self.count)
            .map(|i| (self.corners[i], self.corners[(i + 1) % self.count], self.sides[i]))
    }
}

impl Shape<Vec2> {
    /// The middle of its corners, which is inside it.
    fn middle(&self) -> Vec2 {
        self.corners[..self.count].iter().copied().sum::<Vec2>() / self.count as f32
    }
}

/// What is left of a triangle, in the camera's own space, in front of its near plane, by
/// Sutherland and Hodgman's clipping against one plane; none where nothing is.
pub(crate) fn clip_near(triangle: [Vec3; 3], near: f32) -> Option<Shape<Vec3>> {
    let in_front = |point: Vec3| point.z <= -near;
    let mut shape =
        Shape { corners: [Vec3::ZERO; 4], sides: [None; 4], inside: [false; 3], count: 0 };
    let mut add = |corner: Vec3, side: Option<usize>| {
        shape.corners[shape.count] = corner;
        shape.sides[shape.count] = side;
        shape.count += 1;
    };

    for i in 0..3 {
        let from = triangle[i];
        let to = triangle[(i + 1) % 3];
        let crossing = || from + (to - from) * ((-near - from.z) / (to.z - from.z));

        match (in_front(from), in_front(to)) {
            (true, true) => add(from, Some(i)),
            // Out through the plane: the side runs to the plane, and the next one along it.
            (true, false) => {
                add(from, Some(i));
                add(crossing(), None);
            }
            // Back in: from the plane on.
            (false, true) => add(crossing(), Some(i)),
            (false, false) => {}
        }
    }

    (shape.count >= 3).then_some(shape)
}

/// A picture of the view, a byte for each pixel, a bit of it for each group of what is outlined.
struct Picture {
    width: usize,
    height: usize,
    pixels: Vec<u8>,
}

impl Picture {
    fn new(size: Vec2) -> Self {
        let width = size.x.ceil() as usize;
        let height = size.y.ceil() as usize;
        Self { width, height, pixels: vec![0; width * height] }
    }

    /// Marks the pixels whose middles a shape covers with `bit`, a row at a time.
    fn fill(&mut self, shape: &Shape<Vec2>, bit: u8) {
        for i in 1..shape.count - 1 {
            self.fill_triangle([shape.corners[0], shape.corners[i], shape.corners[i + 1]], bit);
        }
    }

    fn fill_triangle(&mut self, corners: [Vec2; 3], bit: u8) {
        let top = corners.iter().map(|corner| corner.y).fold(f32::INFINITY, f32::min);
        let bottom = corners.iter().map(|corner| corner.y).fold(f32::NEG_INFINITY, f32::max);

        // The rows whose middles are between the top and the bottom.
        let Some((first, last)) = span(top, bottom, self.height) else {
            return;
        };

        for row in first..=last {
            let y = row as f32 + 0.5;
            let mut left = f32::INFINITY;
            let mut right = f32::NEG_INFINITY;

            for i in 0..3 {
                let (a, b) = (corners[i], corners[(i + 1) % 3]);
                if a.y == b.y || y < a.y.min(b.y) || y > a.y.max(b.y) {
                    continue;
                }

                let x = a.x + (y - a.y) * (b.x - a.x) / (b.y - a.y);
                left = left.min(x);
                right = right.max(x);
            }

            // And the pixels of the row whose middles are between its left and its right.
            let Some((start, end)) = span(left, right, self.width) else {
                continue;
            };

            for pixel in &mut self.pixels[row * self.width + start..=row * self.width + end] {
                *pixel |= bit;
            }
        }
    }

    /// Whether `point` is in the view.
    fn holds(&self, point: Vec2) -> bool {
        point.x >= 0.0
            && point.y >= 0.0
            && point.x < self.width as f32
            && point.y < self.height as f32
    }

    /// Whether the pixel `point` is in has `bit`; not where it is outside the view.
    fn has(&self, point: Vec2, bit: u8) -> bool {
        self.holds(point)
            && self.pixels[point.y as usize * self.width + point.x as usize] & bit != 0
    }
}

/// The pixels of a row, or the rows of a picture, `count` of them, whose middles are from `low` to
/// `high`: the first and the last, or none where there are none.
pub(crate) fn span(low: f32, high: f32, count: usize) -> Option<(usize, usize)> {
    // Not a number at either end is no pixels, as a span the wrong way round is; asked here,
    // since the clamping below would take one for the picture's edge.
    if low.is_nan() || high.is_nan() {
        return None;
    }

    let first = (low - 0.5).ceil().max(0.0);
    let last = (high - 0.5).floor().min(count as f32 - 1.0);
    (first <= last).then_some((first as usize, last as usize))
}

/// Adds the parts of a shape's sides that are on the outline of `group` to `edges`: a pixel at a
/// time along each side of the mesh's that is in the view, where the picture has nothing of the
/// group [`PROBE`] beyond it.
fn trace(shape: &Shape<Vec2>, picture: &Picture, group: u32, edges: &mut Vec<OutlineEdge>) {
    let bit = 1 << group;
    let middle = shape.middle();
    let size = Vec2::new(picture.width as f32, picture.height as f32);

    for (from, to, side) in shape.sides() {
        let along = to - from;
        let outer = side.is_some_and(|side| !shape.inside[side]);
        if !outer || along.length_squared() < 1e-12 {
            continue;
        }

        let mut outward = Vec2::new(along.y, -along.x).normalize();
        if outward.dot(middle - from) > 0.0 {
            outward = -outward;
        }

        // Only what is in the view, so every point looked from is in it.
        let Some((start, end)) = within(from, along, Vec2::ZERO, size) else {
            continue;
        };

        let steps = (along.length() * (end - start)).ceil().max(1.0) as usize;
        let at = |step: usize| from + along * (start + (end - start) * step as f32 / steps as f32);

        let mut run = None;
        for step in 0..=steps {
            let on = step < steps && {
                let point =
                    from + along * (start + (end - start) * (step as f32 + 0.5) / steps as f32);
                !picture.has(point + outward * PROBE, bit)
            };

            match (run, on) {
                (None, true) => run = Some(step),
                (Some(first), false) => {
                    edges.push(OutlineEdge {
                        from: at(first).to_array(),
                        to: at(step).to_array(),
                        outward: outward.to_array(),
                        child: group,
                    });
                    run = None;
                }
                _ => {}
            }
        }
    }
}

/// How much of the line from `from` along `along` is within the rectangle from `low` to `high`, as
/// fractions of `along`, by Liang and Barsky's clipping; none where none of it is.
fn within(from: Vec2, along: Vec2, low: Vec2, high: Vec2) -> Option<(f32, f32)> {
    let mut start = 0.0f32;
    let mut end = 1.0f32;

    for (toward, room) in [
        (-along.x, from.x - low.x),
        (along.x, high.x - from.x),
        (-along.y, from.y - low.y),
        (along.y, high.y - from.y),
    ] {
        if toward == 0.0 {
            if room < 0.0 {
                return None;
            }
            continue;
        }

        let reached = room / toward;
        if toward < 0.0 {
            start = start.max(reached);
        } else {
            end = end.min(reached);
        }
    }

    (start < end).then_some((start, end))
}

#[cfg(test)]
mod tests;
