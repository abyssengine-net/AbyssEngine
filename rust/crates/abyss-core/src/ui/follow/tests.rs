//! A document on the screen following a point in the world.

use bevy_camera::visibility::InheritedVisibility;
use bevy_camera::{Camera, Camera3d, CameraProjection, PerspectiveProjection, RenderTargetInfo};
use bevy_ecs::prelude::*;
use bevy_math::{UVec2, Vec2, Vec3};
use bevy_transform::components::{GlobalTransform, Transform};
use bevy_ui::{ComputedNode, Node, UiGlobalTransform, UiTransform, Val, Val2};

use super::UiFollow;
use crate::ui::show;
use crate::world::{AbyssWorld, WorldSetup};

/// A camera at the origin looking down −Z, 800 by 600, and an entity five units in front of it with
/// a document following the point a unit over it: its top element 100 by 20 pixels.
fn stage() -> (AbyssWorld, Entity, Entity, Entity) {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let bevy = world.bevy_world_mut();
    let mut camera = Camera::default();
    camera.computed.target_info =
        Some(RenderTargetInfo { physical_size: UVec2::new(800, 600), scale_factor: 1.0 });
    camera.computed.clip_from_view =
        PerspectiveProjection { aspect_ratio: 800.0 / 600.0, ..PerspectiveProjection::default() }
            .get_clip_from_view();
    let camera = bevy.spawn((Camera3d::default(), camera, Transform::IDENTITY)).id();
    let owner = bevy
        .spawn((
            UiFollow { offset: Vec3::Y, ..UiFollow::default() },
            Transform::from_xyz(0.0, 0.0, -5.0),
            // Seen, as a world that draws works out; this one does not draw.
            InheritedVisibility::VISIBLE,
        ))
        .id();
    let root =
        bevy.spawn(Node { width: Val::Px(100.0), height: Val::Px(20.0), ..Node::default() }).id();
    show(bevy, root, owner).unwrap();
    frames(&mut world, 3);
    (world, camera, owner, root)
}

fn frames(world: &mut AbyssWorld, count: usize) {
    for _ in 0..count {
        world.update_bevy().unwrap();
    }
}

/// Where the element's top left is drawn, and how big it is, in physical pixels.
fn drawn(world: &AbyssWorld, root: Entity) -> (Vec2, Vec2) {
    let size = world.bevy_world().get::<ComputedNode>(root).unwrap().size();
    let middle = world.bevy_world().get::<UiGlobalTransform>(root).unwrap().translation;
    (middle - size / 2.0, size)
}

/// Where the camera draws `at`, in physical pixels.
fn seen(world: &AbyssWorld, camera: Entity, at: Vec3) -> Vec2 {
    let camera = world.bevy_world().get::<Camera>(camera).unwrap();
    camera.world_to_viewport(&GlobalTransform::IDENTITY, at).unwrap()
}

/// A followed document's top element is drawn with its pivot — its bottom middle to start — on
/// where the camera draws the point followed, on a whole pixel, and follows it as it moves, the
/// entity's place as it is this frame; behind the camera, or hidden, it is moved off the screen;
/// followed no more, it is where its layout puts it again.
#[test]
fn a_followed_document_is_drawn_where_its_point_is() {
    let (mut world, camera, owner, root) = stage();
    let (corner, size) = drawn(&world, root);
    assert!(size.x > 0.0 && size.y > 0.0);
    let point = seen(&world, camera, Vec3::new(0.0, 1.0, -5.0));
    assert!((corner - (point - Vec2::new(0.5, 1.0) * size).round()).length() < 0.01, "{corner}");
    assert_eq!(corner, corner.round(), "on a whole pixel");

    // Moved: there at once, in the frame it moved.
    world.bevy_world_mut().entity_mut(owner).insert(Transform::from_xyz(1.0, 0.5, -5.0));
    frames(&mut world, 1);
    let point = seen(&world, camera, Vec3::new(1.0, 1.5, -5.0));
    let (corner, size) = drawn(&world, root);
    assert!((corner - (point - Vec2::new(0.5, 1.0) * size).round()).length() < 0.01, "{corner}");

    // Its top left on it.
    world.bevy_world_mut().get_mut::<UiFollow>(owner).unwrap().pivot = Vec2::ZERO;
    frames(&mut world, 1);
    assert!((drawn(&world, root).0 - point.round()).length() < 0.01);

    // Behind the camera, or hidden: off the screen.
    world.bevy_world_mut().entity_mut(owner).insert(Transform::from_xyz(0.0, 0.0, 5.0));
    frames(&mut world, 1);
    assert!(drawn(&world, root).0.x < -1000.0, "behind");
    world.bevy_world_mut().entity_mut(owner).insert(Transform::from_xyz(0.0, 0.0, -5.0));
    frames(&mut world, 1);
    assert!(drawn(&world, root).0.x > 0.0, "back");
    world.bevy_world_mut().entity_mut(owner).insert(InheritedVisibility::HIDDEN);
    frames(&mut world, 1);
    assert!(drawn(&world, root).0.x < -1000.0, "hidden");

    // Drawn by a camera into part of the window: where it draws the point, in its part.
    world.bevy_world_mut().entity_mut(owner).insert(InheritedVisibility::VISIBLE);
    world.bevy_world_mut().get_mut::<Camera>(camera).unwrap().viewport =
        Some(bevy_camera::Viewport {
            physical_position: UVec2::new(200, 100),
            physical_size: UVec2::new(400, 300),
            ..bevy_camera::Viewport::default()
        });
    frames(&mut world, 2);
    let camera_now = world.bevy_world().get::<Camera>(camera).unwrap();
    let inside =
        camera_now.world_to_viewport(&GlobalTransform::IDENTITY, Vec3::new(0.0, 1.0, -5.0));
    let inside = inside.unwrap() - Vec2::new(200.0, 100.0);
    assert!((drawn(&world, root).0 - inside.round()).length() < 0.01, "{:?}", drawn(&world, root));
    world.bevy_world_mut().get_mut::<Camera>(camera).unwrap().viewport = None;

    // A panel's document is in the world already: not moved.
    world.bevy_world_mut().entity_mut(owner).insert(crate::ui::panel::UiPanel::default());
    frames(&mut world, 2);
    assert_eq!(world.bevy_world().get::<UiTransform>(root).unwrap().translation, Val2::ZERO);
    world.bevy_world_mut().entity_mut(owner).remove::<crate::ui::panel::UiPanel>();

    // Followed no more: where its layout puts it, at the top left of the screen.
    world.bevy_world_mut().entity_mut(owner).remove::<UiFollow>();
    frames(&mut world, 2);
    assert_eq!(world.bevy_world().get::<UiTransform>(root).unwrap().translation, Val2::ZERO);
    assert!(drawn(&world, root).0.length() < 0.01, "{:?}", drawn(&world, root));
}
