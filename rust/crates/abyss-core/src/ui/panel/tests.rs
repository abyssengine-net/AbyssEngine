//! A document shown in the world on a panel: what is made to show it and made again as it changes,
//! the camera drawing it and the scale it is laid out at, and the engine's pointer put on it.

use bevy_asset::Assets;
use bevy_camera::CameraProjection;
use bevy_camera::primitives::MeshAabb;
use bevy_camera::visibility::RenderLayers;
use bevy_camera::{
    Camera, Camera2d, Camera3d, ClearColorConfig, PerspectiveProjection, Projection, RenderTarget,
    RenderTargetInfo,
};
use bevy_color::{Alpha, Color};
use bevy_ecs::prelude::*;
use bevy_ecs::system::RunSystemOnce;
use bevy_image::Image;
use bevy_math::{Quat, UVec2, Vec2, Vec3};
use bevy_mesh::{Mesh, Mesh2d, Mesh3d};
use bevy_pbr::MeshMaterial3d;
use bevy_render::render_resource::TextureUsages;
use bevy_sprite_render::MeshMaterial2d;
use bevy_transform::components::{GlobalTransform, Transform};
use bevy_ui::{
    BackgroundColor, ComputedNode, Node, UiGlobalTransform, UiScale, UiTargetCamera, Val,
};

use super::{
    FlatPanelMaterial, PANEL_RENDER_LAYER, PanelCamera, PanelMaterial, PanelParts, PanelRoute,
    PanelSurface, UiPanel, pixels_of,
};
use crate::engine::EngineOwned;
use crate::input::actions::{Devices, InputActions};
use crate::input::mouse_button;
use crate::ui::{UiDocument, UiReference, document, pointer, show};
use crate::world::{AbyssWorld, WorldSetup};

fn world() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

/// What was made for a panel, as it is now.
fn parts(world: &World, panel: Entity) -> PanelParts {
    world.get::<PanelParts>(panel).cloned().unwrap()
}

/// The scale a panel's camera is given, as its target says.
fn scale_of(world: &World, camera: Entity) -> f32 {
    match world.get::<RenderTarget>(camera) {
        Some(RenderTarget::Image(image)) => image.scale_factor,
        other => panic!("{other:?}"),
    }
}

/// Play names nothing of a panel's parts as lost, the engine's to make; and a panel the game
/// despawned is brought back by Stop and made its parts again, its old camera gone with it.
#[test]
fn play_names_nothing_of_a_panels_parts_and_stop_brings_them_back() {
    let mut abyss = world();
    let bevy = abyss.bevy_world_mut();
    let panel = bevy
        .spawn(UiPanel { size: Vec2::new(2.0, 1.0), pixels_per_unit: 100.0, ..UiPanel::default() })
        .id();
    bevy.run_system_once(super::make).unwrap();
    let before = parts(bevy, panel);

    let mut snapshot = abyss.snapshot(&[]).unwrap();
    assert!(
        !snapshot.unkept().iter().any(|name| name.contains("PanelParts")),
        "{:?}",
        snapshot.unkept()
    );

    abyss.bevy_world_mut().despawn(panel);
    let restored = abyss.restore(&mut snapshot).unwrap();
    let back = restored.respawned.iter().find(|(was, _)| *was == panel).map(|&(_, now)| now);
    let back = back.expect("brought back");
    let bevy = abyss.bevy_world_mut();
    bevy.run_system_once(super::make).unwrap();

    let again = parts(bevy, back);
    assert_eq!(again.pixels, UVec2::new(200, 100));
    assert!(bevy.entity(again.camera).contains::<PanelCamera>(), "a camera of its own again");
    assert!(bevy.get_entity(before.camera).is_err(), "the camera it had gone with it");
}

/// A panel's picture its size by its pixels per unit, one pixel at least and 4096 at most.
#[test]
fn a_panels_picture_is_as_many_pixels_as_its_size_holds() {
    let pixels = |x: f32, y: f32, per: f32| {
        pixels_of(&UiPanel { size: Vec2::new(x, y), pixels_per_unit: per, ..UiPanel::default() })
    };
    assert_eq!(pixels(1.6, 0.9, 400.0), UVec2::new(640, 360));
    assert_eq!(pixels(0.0, -1.0, 100.0), UVec2::new(1, 1));
    assert_eq!(pixels(f32::NAN, 100.0, 100.0), UVec2::new(1, 4096));
    assert_eq!(pixels_of(&UiPanel::default()), UVec2::new(640, 360));
}

/// A panel is drawn into a picture by a camera of its own - the engine's, before the game's, on a
/// layer of its own, clearing to nothing, laid out for the reference resolution over the picture
/// whatever the world's scale - and shown on a quad under it, the engine's, that draws the picture
/// with mipmaps. Made again as it changes, bigger, on top or flat, what was made before taken away;
/// not as nothing changes; and taken away as it is no panel, or no entity, any more.
#[test]
fn a_panel_is_drawn_into_a_picture_by_a_camera_of_its_own() {
    let mut abyss = world();
    let bevy = abyss.bevy_world_mut();
    let panel = bevy
        .spawn(UiPanel { size: Vec2::new(2.0, 1.0), pixels_per_unit: 100.0, ..UiPanel::default() })
        .id();
    assert!(bevy.get::<UiDocument>(panel).is_some(), "a UI Document with it");
    bevy.run_system_once(super::make).unwrap();

    let made = parts(bevy, panel);
    assert_eq!(made.pixels, UVec2::new(200, 100));
    let images = bevy.resource::<Assets<Image>>();
    let drawn = images.get(&made.drawn).unwrap();
    assert_eq!(
        (drawn.width(), drawn.height(), drawn.texture_descriptor.mip_level_count),
        (200, 100, 1)
    );
    assert!(
        drawn
            .texture_descriptor
            .usage
            .contains(TextureUsages::RENDER_ATTACHMENT | TextureUsages::COPY_SRC)
    );
    let picture = images.get(&made.picture).unwrap();
    assert_eq!(
        (picture.width(), picture.height(), picture.texture_descriptor.mip_level_count),
        (200, 100, 8)
    );
    assert!(
        picture
            .texture_descriptor
            .usage
            .contains(TextureUsages::STORAGE_BINDING | TextureUsages::COPY_DST)
    );

    let camera = bevy.entity(made.camera);
    assert!(camera.contains::<EngineOwned>() && camera.contains::<Camera2d>());
    let drawing = camera.get::<Camera>().unwrap();
    assert_eq!(drawing.order, -3);
    assert!(matches!(drawing.clear_color, ClearColorConfig::Custom(color) if color == Color::NONE));
    assert_eq!(camera.get::<RenderLayers>(), Some(&RenderLayers::layer(PANEL_RENDER_LAYER)));
    let told = camera.get::<PanelCamera>().unwrap();
    assert_eq!(
        (told.panel, told.drawn.clone(), told.picture.clone(), told.phase),
        (panel, made.drawn.clone(), made.picture.clone(), made.camera.index_u32())
    );
    let laid = UiReference::default().scale_for(Vec2::new(200.0, 100.0));
    assert!((scale_of(bevy, made.camera) - laid).abs() < 1e-6);

    let surface = bevy.entity(made.surface);
    assert_eq!(surface.get::<ChildOf>().map(ChildOf::parent), Some(panel));
    assert!(surface.contains::<EngineOwned>());
    assert_eq!(surface.get::<PanelSurface>().map(|surface| surface.panel), Some(panel));
    let quad = bevy.resource::<Assets<Mesh>>().get(&surface.get::<Mesh3d>().unwrap().0).unwrap();
    assert_eq!(Vec3::from(quad.get_aabb().unwrap().half_extents), Vec3::new(1.0, 0.5, 0.0));
    let material = surface.get::<MeshMaterial3d<PanelMaterial>>().unwrap().0.clone();
    let material = bevy.resource::<Assets<PanelMaterial>>().get(&material).unwrap();
    assert_eq!((material.picture.clone(), material.on_top), (made.picture.clone(), false));

    // The world drawn at twice the scale: the panel laid out as it was, its camera's projection
    // marked changed, without which Bevy works out nothing again for a target changed alone.
    let projected = |bevy: &World| {
        bevy.entity(made.camera).get_change_ticks::<Projection>().map(|ticks| ticks.changed)
    };
    let before = projected(bevy).unwrap();
    bevy.resource_mut::<UiScale>().0 = 2.0;
    bevy.run_system_once(super::make).unwrap();
    assert!((scale_of(bevy, made.camera) - laid / 2.0).abs() < 1e-6);
    assert!(projected(bevy).unwrap().is_newer_than(before, bevy.change_tick()), "worked out again");
    assert_eq!(parts(bevy, panel).camera, made.camera, "nothing made again");

    // The reference matched to the width, not the height: laid out for it, at once.
    let before = projected(bevy).unwrap();
    bevy.insert_resource(UiReference { match_height: 0.0, ..UiReference::default() });
    bevy.run_system_once(super::make).unwrap();
    let matched = UiReference { match_height: 0.0, ..UiReference::default() }
        .scale_for(Vec2::new(200.0, 100.0));
    assert!((matched - laid).abs() > 1e-3, "a picture not the reference's shape");
    assert!((scale_of(bevy, made.camera) - matched / 2.0).abs() < 1e-6);
    assert!(projected(bevy).unwrap().is_newer_than(before, bevy.change_tick()));
    bevy.insert_resource(UiReference::default());
    bevy.run_system_once(super::make).unwrap();

    // Nothing changed: nothing marked.
    let before = projected(bevy).unwrap();
    bevy.run_system_once(super::make).unwrap();
    assert!(!projected(bevy).unwrap().is_newer_than(before, bevy.change_tick()));

    bevy.get_mut::<UiPanel>(panel).unwrap().size = Vec2::new(4.0, 1.0);
    bevy.run_system_once(super::make).unwrap();
    let wider = parts(bevy, panel);
    assert_eq!(wider.pixels, UVec2::new(400, 100));
    assert!(bevy.get_entity(made.camera).is_err() && bevy.get_entity(made.surface).is_err());
    let quad =
        bevy.resource::<Assets<Mesh>>().get(&bevy.get::<Mesh3d>(wider.surface).unwrap().0).unwrap();
    assert_eq!(Vec3::from(quad.get_aabb().unwrap().half_extents), Vec3::new(2.0, 0.5, 0.0));

    bevy.get_mut::<UiPanel>(panel).unwrap().always_on_top = true;
    bevy.run_system_once(super::make).unwrap();
    let on_top = parts(bevy, panel);
    let material = bevy.get::<MeshMaterial3d<PanelMaterial>>(on_top.surface).unwrap().0.clone();
    assert!(bevy.resource::<Assets<PanelMaterial>>().get(&material).unwrap().on_top);

    bevy.get_mut::<UiPanel>(panel).unwrap().flat = true;
    bevy.run_system_once(super::make).unwrap();
    let flat = parts(bevy, panel);
    assert!(
        bevy.get::<Mesh3d>(flat.surface).is_none() && bevy.get::<Mesh2d>(flat.surface).is_some()
    );
    let material = bevy.get::<MeshMaterial2d<FlatPanelMaterial>>(flat.surface).unwrap().0.clone();
    assert_eq!(
        bevy.resource::<Assets<FlatPanelMaterial>>().get(&material).unwrap().picture,
        flat.picture
    );

    bevy.entity_mut(panel).remove::<UiPanel>();
    bevy.run_system_once(super::make).unwrap();
    assert!(bevy.get::<PanelParts>(panel).is_none());
    assert!(bevy.get_entity(flat.camera).is_err() && bevy.get_entity(flat.surface).is_err());

    let other = bevy.spawn(UiPanel::default()).id();
    bevy.run_system_once(super::make).unwrap();
    let camera = parts(bevy, other).camera;
    bevy.entity_mut(other).despawn();
    bevy.run_system_once(super::make).unwrap();
    assert!(bevy.get_entity(camera).is_err(), "gone with its panel");
}

/// A panel's document is drawn by its panel's camera, and the screen's interface scaled for the
/// screen alone, whatever the panel's picture is.
#[test]
fn a_panels_document_is_drawn_by_its_camera_and_the_screen_scaled_without_it() {
    let mut abyss = world();
    let bevy = abyss.bevy_world_mut();
    let panel = bevy
        .spawn(UiPanel {
            size: Vec2::new(1.92, 1.08),
            pixels_per_unit: 1000.0,
            ..UiPanel::default()
        })
        .id();
    let panel_root = bevy.spawn(Node::default()).id();
    show(bevy, panel_root, panel).unwrap();
    bevy.run_system_once(super::make).unwrap();
    let made = parts(bevy, panel);
    let scale = scale_of(bevy, made.camera);
    bevy.get_mut::<Camera>(made.camera).unwrap().computed.target_info =
        Some(RenderTargetInfo { physical_size: made.pixels, scale_factor: scale });

    let mut screen = Camera::default();
    screen.computed.target_info =
        Some(RenderTargetInfo { physical_size: UVec2::new(960, 540), scale_factor: 1.0 });
    let screen = bevy.spawn((Camera2d, screen)).id();
    let owner = bevy.spawn(UiDocument::default()).id();
    let root = bevy.spawn(Node::default()).id();
    show(bevy, root, owner).unwrap();

    bevy.run_system_once(document::place).unwrap();
    bevy.run_system_once(pointer::scale).unwrap();
    assert_eq!(bevy.get::<UiTargetCamera>(panel_root).map(|camera| camera.0), Some(made.camera));
    assert_eq!(bevy.get::<UiTargetCamera>(root).map(|camera| camera.0), Some(screen));
    assert!((bevy.resource::<UiScale>().0 - 0.5).abs() < 1e-6, "{}", bevy.resource::<UiScale>().0);
}

/// A screen camera at the origin looking down -Z, 800 by 600, and a panel two by one five units in
/// front of it, facing it; the panel's camera sized as the renderer sizes one by its picture.
fn stage(bevy: &mut World) -> (Entity, Entity) {
    let mut camera = Camera::default();
    camera.computed.target_info =
        Some(RenderTargetInfo { physical_size: UVec2::new(800, 600), scale_factor: 1.0 });
    camera.computed.clip_from_view =
        PerspectiveProjection { aspect_ratio: 800.0 / 600.0, ..PerspectiveProjection::default() }
            .get_clip_from_view();
    let screen = bevy.spawn((Camera3d::default(), camera, GlobalTransform::IDENTITY)).id();
    let placed = Transform::from_xyz(0.0, 0.0, -5.0);
    let panel = bevy
        .spawn((
            UiPanel { size: Vec2::new(2.0, 1.0), pixels_per_unit: 100.0, ..UiPanel::default() },
            placed,
            GlobalTransform::from(placed),
            // As Bevy works it out, which a world that does not draw leaves alone.
            bevy_camera::visibility::InheritedVisibility::VISIBLE,
        ))
        .id();
    bevy.run_system_once(super::make).unwrap();
    let made = parts(bevy, panel);
    let scale = scale_of(bevy, made.camera);
    bevy.get_mut::<Camera>(made.camera).unwrap().computed.target_info =
        Some(RenderTargetInfo { physical_size: made.pixels, scale_factor: scale });
    (screen, panel)
}

/// Where the pointer goes with the cursor at `at`, buttons `mouse` held.
fn routed(bevy: &mut World, at: Vec2, mouse: u32) -> Option<(Entity, Vec2)> {
    bevy.resource_mut::<InputActions>()
        .advance(&Devices { cursor: Some(at), mouse, ..Devices::default() }, 0.1);
    bevy.run_system_once(super::route).unwrap();
    bevy.resource::<PanelRoute>().on.as_ref().map(|(panel, _, position)| (*panel, *position))
}

/// The pointer goes onto the panel the cursor's ray meets, at where on its picture, in the
/// picture's logical pixels, and the target its picture is; not beside it, nor onto one facing away;
/// nor onto one behind something drawn in front, unless it is on top of all; nor where an element
/// on the screen showing anything is under the cursor. Pressed on it, it stays on it, wherever on
/// its plane the cursor goes, until let go.
#[test]
fn the_pointer_goes_onto_a_panel_its_ray_meets() {
    let mut abyss = world();
    let bevy = abyss.bevy_world_mut();
    let (_, panel) = stage(bevy);
    let made = parts(bevy, panel);
    let logical = made.pixels.as_vec2() / scale_of(bevy, made.camera);

    let (on, at) = routed(bevy, Vec2::new(400.0, 300.0), 0).unwrap();
    assert_eq!(on, panel);
    assert!((at - logical / 2.0).length() < 0.01, "{at} in {logical}");
    let target = bevy.resource::<PanelRoute>().on.clone().unwrap().1;
    assert_eq!(
        Some(target),
        bevy.get::<RenderTarget>(made.camera).unwrap().normalize(None),
        "its camera's, as picking matches it"
    );
    // Left of the middle: on the picture's left half; above the panel: on nothing.
    let (_, left) = routed(bevy, Vec2::new(350.0, 300.0), 0).unwrap();
    assert!(left.x < logical.x / 2.0 && (left.y - logical.y / 2.0).abs() < 0.01, "{left}");
    assert_eq!(routed(bevy, Vec2::new(400.0, 100.0), 0), None);

    // Facing away, it is not there to use.
    bevy.entity_mut(panel).insert(GlobalTransform::from(
        Transform::from_xyz(0.0, 0.0, -5.0)
            .with_rotation(Quat::from_rotation_y(std::f32::consts::PI)),
    ));
    assert_eq!(routed(bevy, Vec2::new(400.0, 300.0), 0), None);
    bevy.entity_mut(panel).insert(GlobalTransform::from_xyz(0.0, 0.0, -5.0));

    // Behind another panel seen from behind, which draws nothing that way: reached through it.
    let away = Transform::from_xyz(0.0, 0.0, -3.0)
        .with_rotation(Quat::from_rotation_y(std::f32::consts::PI));
    let back = bevy
        .spawn((
            UiPanel { size: Vec2::new(2.0, 1.0), pixels_per_unit: 100.0, ..UiPanel::default() },
            GlobalTransform::from(away),
            bevy_camera::visibility::InheritedVisibility::VISIBLE,
        ))
        .id();
    bevy.run_system_once(super::make).unwrap();
    let surface = parts(bevy, back).surface;
    bevy.entity_mut(surface).insert(GlobalTransform::from(away));
    assert_eq!(
        routed(bevy, Vec2::new(400.0, 300.0), 0).map(|(on, _)| on),
        Some(panel),
        "through a panel seen from behind"
    );
    bevy.entity_mut(back).despawn();

    // Behind a box: hidden from the pointer, unless on top of all.
    let mesh = bevy.resource_mut::<Assets<Mesh>>().add(bevy_shape::Cuboid::new(1.0, 1.0, 1.0));
    let box_in_front = bevy.spawn((Mesh3d(mesh), GlobalTransform::from_xyz(0.0, 0.0, -2.0))).id();
    assert_eq!(routed(bevy, Vec2::new(400.0, 300.0), 0), None);
    bevy.get_mut::<UiPanel>(panel).unwrap().always_on_top = true;
    bevy.run_system_once(super::make).unwrap();
    let remade = parts(bevy, panel);
    let scale = scale_of(bevy, remade.camera);
    bevy.get_mut::<Camera>(remade.camera).unwrap().computed.target_info =
        Some(RenderTargetInfo { physical_size: remade.pixels, scale_factor: scale });
    assert_eq!(routed(bevy, Vec2::new(400.0, 300.0), 0).map(|(on, _)| on), Some(panel));
    bevy.entity_mut(box_in_front).despawn();

    // An element on the screen under the cursor that shows a color takes it; one showing nothing
    // does not.
    let owner = bevy.spawn(UiDocument::default()).id();
    let root = bevy
        .spawn((
            Node { width: Val::Percent(100.0), height: Val::Percent(100.0), ..Node::default() },
            ComputedNode { size: Vec2::new(800.0, 600.0), ..ComputedNode::default() },
            UiGlobalTransform::from_xy(400.0, 300.0),
            bevy_camera::visibility::InheritedVisibility::VISIBLE,
        ))
        .id();
    show(bevy, root, owner).unwrap();
    bevy.entity_mut(root).insert(UiTargetCamera(Entity::PLACEHOLDER));
    bevy.entity_mut(root).insert(BackgroundColor(Color::NONE));
    assert_eq!(
        routed(bevy, Vec2::new(400.0, 300.0), 0).map(|(on, _)| on),
        Some(panel),
        "nothing shown there"
    );
    bevy.entity_mut(root).insert(BackgroundColor(Color::BLACK.with_alpha(0.5)));
    assert_eq!(routed(bevy, Vec2::new(400.0, 300.0), 0), None, "a color shown there");
    bevy.entity_mut(root).despawn();

    // Pressed on it, kept while held, beyond its edge; let go, beside it is nothing again.
    assert!(routed(bevy, Vec2::new(400.0, 300.0), mouse_button::LEFT).is_some());
    let (kept, beyond) = routed(bevy, Vec2::new(400.0, 100.0), mouse_button::LEFT).unwrap();
    assert_eq!(kept, panel);
    assert!(beyond.y < 0.0, "above its top: {beyond}");
    // Out of the window while held, and back: on it still, as a slider dragged out and in follows.
    bevy.resource_mut::<InputActions>()
        .advance(&Devices { cursor: None, mouse: mouse_button::LEFT, ..Devices::default() }, 0.1);
    bevy.run_system_once(super::route).unwrap();
    assert!(bevy.resource::<PanelRoute>().on.is_none(), "no cursor, on nothing");
    assert_eq!(
        routed(bevy, Vec2::new(400.0, 100.0), mouse_button::LEFT).map(|(on, _)| on),
        Some(panel),
        "back in the window, on the panel it was pressed on"
    );
    assert_eq!(routed(bevy, Vec2::new(400.0, 100.0), 0), None);

    // Pressed beside it, on the screen: kept there while held, moved onto it.
    assert_eq!(routed(bevy, Vec2::new(400.0, 100.0), mouse_button::LEFT), None);
    assert_eq!(
        routed(bevy, Vec2::new(400.0, 300.0), mouse_button::LEFT),
        None,
        "held on the screen"
    );
    assert!(routed(bevy, Vec2::new(400.0, 300.0), 0).is_some());
}

/// A click from the mouse, the cursor over a panel's button in the world, goes all the way to the
/// button through the panel: the ray from the screen's camera, the engine's pointer on the panel's
/// picture, Bevy's picking over the panel's document as its camera lays it out, and the button's
/// `Activate`; and the pointer resting there hovers the button, which a sheet's `:hover` reads.
#[test]
fn a_click_on_a_panel_reaches_its_button() {
    use bevy_ui::{AlignItems, JustifyContent};

    let mut abyss = world();
    abyss.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
    let bevy = abyss.bevy_world_mut();
    bevy.resource_mut::<InputActions>().use_set(crate::input::actions::ActionSet::default());
    let window = bevy_window::Window::default();
    let size = Vec2::new(window.resolution.width(), window.resolution.height());
    bevy.spawn((window, bevy_window::PrimaryWindow));

    let mut camera = Camera::default();
    camera.computed.target_info =
        Some(RenderTargetInfo { physical_size: size.as_uvec2(), scale_factor: 1.0 });
    bevy.spawn((Camera3d::default(), camera, Transform::IDENTITY));
    let panel = bevy
        .spawn((
            UiPanel { size: Vec2::new(3.2, 1.8), pixels_per_unit: 200.0, ..UiPanel::default() },
            Transform::from_xyz(0.0, 0.0, -5.0),
        ))
        .id();
    let root = bevy
        .spawn(Node {
            width: Val::Percent(100.0),
            height: Val::Percent(100.0),
            justify_content: JustifyContent::Center,
            align_items: AlignItems::Center,
            ..Node::default()
        })
        .id();
    let button = bevy
        .spawn((
            Node { width: Val::Px(600.0), height: Val::Px(300.0), ..Node::default() },
            bevy_ui_widgets::Button,
            ChildOf(root),
        ))
        .id();
    show(bevy, root, panel).unwrap();

    // Its camera sized as the renderer sizes one by its picture, which a world that does not draw
    // leaves to whoever makes one.
    abyss.update_bevy().unwrap();
    let bevy = abyss.bevy_world_mut();
    let made = parts(bevy, panel);
    let scale = scale_of(bevy, made.camera);
    bevy.get_mut::<Camera>(made.camera).unwrap().computed.target_info =
        Some(RenderTargetInfo { physical_size: made.pixels, scale_factor: scale });

    let mut click = |at: Vec2| -> (Vec<(u64, u32)>, bool) {
        let mut windows = abyss
            .bevy_world_mut()
            .query_filtered::<&mut bevy_window::Window, With<bevy_window::PrimaryWindow>>();
        windows.single_mut(abyss.bevy_world_mut()).unwrap().set_cursor_position(Some(at));
        for _ in 0..4 {
            abyss.update_bevy().unwrap();
        }
        let hovered = abyss
            .bevy_world()
            .get::<bevy_picking::hover::Hovered>(button)
            .is_some_and(|hovered| hovered.0);
        for down in [true, false] {
            let bevy = abyss.bevy_world_mut();
            crate::input::actions::inject_mouse_button(bevy, mouse_button::LEFT, down).unwrap();
            abyss.update_bevy().unwrap();
            abyss.update_bevy().unwrap();
        }
        let mut events = abyss.bevy_world_mut().resource_mut::<crate::ui::UiEvents>();
        (events.take().iter().map(|event| (event.entity, event.kind)).collect(), hovered)
    };

    let (on, hovered_on) = click(size / 2.0);
    let (beside, hovered_beside) = click(Vec2::new(20.0, 20.0));
    let kinds =
        [crate::ui::document::ui_event_kind::PRESSED, crate::ui::document::ui_event_kind::CLICKED];
    assert_eq!(
        on,
        kinds.map(|kind| (button.to_bits(), kind)),
        "pressed and clicked on the panel's button"
    );
    assert!(beside.is_empty(), "beside the panel");
    assert_eq!([hovered_on, hovered_beside], [true, false], "hovered on it, not beside it");
}

/// The panel in front is the one the middle of the screen looks at; or else the one seen whose
/// middle is drawn nearest the middle of the screen - facing the camera, on the screen, shown and not
/// behind something unless on top of all; none where none is.
#[test]
fn the_panel_in_front_is_the_one_looked_at_or_seen_nearest_the_middle() {
    let mut abyss = world();
    let bevy = abyss.bevy_world_mut();
    let (_, panel) = stage(bevy);
    let at = |bevy: &mut World, panel: Entity, x: f32| {
        bevy.entity_mut(panel).insert(GlobalTransform::from_xyz(x, 0.0, -5.0));
    };
    assert_eq!(super::in_front(bevy), Some(panel), "looked at");

    // To the right, the middle of the screen beside it: still the one seen nearest the middle.
    at(bevy, panel, 2.0);
    assert_eq!(super::in_front(bevy), Some(panel), "seen");
    let other = bevy
        .spawn((
            UiPanel { size: Vec2::new(0.5, 0.5), pixels_per_unit: 100.0, ..UiPanel::default() },
            GlobalTransform::from_xyz(-1.6, 0.0, -5.0),
            bevy_camera::visibility::InheritedVisibility::VISIBLE,
        ))
        .id();
    bevy.run_system_once(super::make).unwrap();
    assert_eq!(super::in_front(bevy), Some(other), "nearer the middle");

    // Looked at, its middle beside the middle of the screen, the other's nearer it.
    at(bevy, panel, 0.9);
    at(bevy, other, -0.4);
    assert_eq!(super::in_front(bevy), Some(panel), "looked at, though another is nearer");
    at(bevy, panel, 2.0);
    at(bevy, other, -1.6);

    // Hidden, facing away, or off the screen: not the one.
    bevy.entity_mut(other).insert(bevy_camera::visibility::InheritedVisibility::HIDDEN);
    assert_eq!(super::in_front(bevy), Some(panel), "the other hidden");
    bevy.entity_mut(other).insert(bevy_camera::visibility::InheritedVisibility::VISIBLE);
    bevy.entity_mut(other).insert(GlobalTransform::from(
        Transform::from_xyz(-1.6, 0.0, -5.0)
            .with_rotation(Quat::from_rotation_y(std::f32::consts::PI)),
    ));
    assert_eq!(super::in_front(bevy), Some(panel), "the other facing away");
    bevy.entity_mut(other).despawn();
    at(bevy, panel, 30.0);
    assert_eq!(super::in_front(bevy), None, "off the screen");

    // Behind a box, looked at or seen: not the one, unless on top of all.
    at(bevy, panel, 0.0);
    let mesh = bevy.resource_mut::<Assets<Mesh>>().add(bevy_shape::Cuboid::new(1.0, 1.0, 1.0));
    let wall = bevy.spawn((Mesh3d(mesh), GlobalTransform::from_xyz(0.0, 0.0, -2.0))).id();
    assert_eq!(super::in_front(bevy), None, "looked at behind the box");
    at(bevy, panel, 2.0);
    bevy.entity_mut(wall).insert(GlobalTransform::from_xyz(0.8, 0.0, -2.0));
    assert_eq!(super::in_front(bevy), None, "seen behind the box");
    bevy.get_mut::<UiPanel>(panel).unwrap().always_on_top = true;
    bevy.run_system_once(super::make).unwrap();
    assert_eq!(super::in_front(bevy), Some(panel), "on top of all");
}

mod engaging {
    use bevy_camera::{
        Camera, Camera3d, CameraProjection, PerspectiveProjection, RenderTargetInfo,
    };
    use bevy_ecs::prelude::*;
    use bevy_input_focus::tab_navigation::TabGroup;
    use bevy_math::{UVec2, Vec2};
    use bevy_transform::components::Transform;
    use bevy_ui::{FlexDirection, Node, Val};
    use bevy_ui_widgets::Button;
    use serde_json::json;

    use super::{parts, scale_of, world};
    use crate::input::Key;
    use crate::input::actions::{ActionSet, InputActions, inject_key};
    use crate::ui::document::ui_event_kind;
    use crate::ui::panel::{UiPanel, engage, engaged, release};
    use crate::ui::{UiDocument, UiEvents, focus, focused, hide, show};
    use crate::world::AbyssWorld;

    /// The Player map and the UI map, both on: Navigate on the arrows, Submit on Enter, Cancel on
    /// Escape.
    fn actions() -> ActionSet {
        let id = |n: u64| format!("{n:016x}");
        let file = json!({"abyssInput": 1, "maps": [
            {"id": id(1), "name": "Player", "priority": 0, "enabled": true, "actions": [
                {"id": id(2), "name": "Jump", "type": "Button", "bindings": [{"id": id(3), "key": "Space"}]},
            ]},
            {"id": id(4), "name": "UI", "priority": 10, "enabled": true, "actions": [
                {"id": id(5), "name": "Navigate", "type": "Vector2", "bindings": [
                    {"id": id(6), "composite": {"up": {"key": "ArrowUp"}, "down": {"key": "ArrowDown"}, "left": {"key": "ArrowLeft"}, "right": {"key": "ArrowRight"}}},
                ]},
                {"id": id(9), "name": "Submit", "type": "Button", "bindings": [{"id": id(10), "key": "Enter"}]},
                {"id": id(12), "name": "Cancel", "type": "Button", "bindings": [{"id": id(13), "key": "Escape"}]},
            ]},
        ]});
        ActionSet::parse(&file.to_string()).unwrap()
    }

    /// What is staged below.
    struct Stage {
        world: AbyssWorld,
        panel: Entity,
        root: Entity,
        first: Entity,
        second: Entity,
    }

    /// A window, a camera drawing it from the origin looking down -Z, the actions above, and a
    /// panel five units in front of it facing it, its document two buttons in a column laid out by
    /// the panel's camera.
    fn stage() -> Stage {
        let mut world = world();
        world.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
        let bevy = world.bevy_world_mut();
        bevy.resource_mut::<InputActions>().use_set(actions());
        let window = bevy_window::Window::default();
        let size = UVec2::new(window.resolution.width() as u32, window.resolution.height() as u32);
        bevy.spawn((window, bevy_window::PrimaryWindow));
        let mut camera = Camera::default();
        camera.computed.target_info =
            Some(RenderTargetInfo { physical_size: size, scale_factor: 1.0 });
        camera.computed.clip_from_view = PerspectiveProjection {
            aspect_ratio: size.x as f32 / size.y as f32,
            ..PerspectiveProjection::default()
        }
        .get_clip_from_view();
        bevy.spawn((Camera3d::default(), camera, Transform::IDENTITY));

        let panel = bevy
            .spawn((
                UiPanel { size: Vec2::new(2.0, 1.0), pixels_per_unit: 200.0, ..UiPanel::default() },
                Transform::from_xyz(0.0, 0.0, -5.0),
            ))
            .id();
        let root = bevy
            .spawn(Node {
                width: Val::Percent(100.0),
                height: Val::Percent(100.0),
                flex_direction: FlexDirection::Column,
                row_gap: Val::Px(40.0),
                ..Node::default()
            })
            .id();
        let button = |bevy: &mut World| {
            bevy.spawn((
                Node { width: Val::Px(400.0), height: Val::Px(120.0), ..Node::default() },
                Button,
                ChildOf(root),
            ))
            .id()
        };
        let (first, second) = (button(bevy), button(bevy));
        show(bevy, root, panel).unwrap();

        // Its camera sized as the renderer sizes one by its picture.
        world.update_bevy().unwrap();
        let bevy = world.bevy_world_mut();
        let made = parts(bevy, panel);
        let scale = scale_of(bevy, made.camera);
        bevy.get_mut::<Camera>(made.camera).unwrap().computed.target_info =
            Some(RenderTargetInfo { physical_size: made.pixels, scale_factor: scale });
        frames(&mut world, 3);
        Stage { world, panel, root, first, second }
    }

    fn frames(world: &mut AbyssWorld, count: usize) {
        for _ in 0..count {
            world.update_bevy().unwrap();
        }
    }

    /// A key pressed and let go of, a frame each.
    fn tap(world: &mut AbyssWorld, key: Key) {
        inject_key(world.bevy_world_mut(), key, true);
        frames(world, 1);
        inject_key(world.bevy_world_mut(), key, false);
        frames(world, 1);
    }

    /// Whether the Player map and the UI map are on.
    fn maps(world: &mut AbyssWorld) -> (bool, bool) {
        let mut actions = world.bevy_world_mut().resource_mut::<InputActions>();
        (actions.map_enabled(0, 0).unwrap(), actions.map_enabled(0, 1).unwrap())
    }

    fn heard(world: &mut AbyssWorld) -> Vec<(Entity, u32)> {
        let mut events = world.bevy_world_mut().resource_mut::<UiEvents>();
        events.take().iter().map(|event| (Entity::from_bits(event.entity), event.kind)).collect()
    }

    /// A node `width` by `height` pixels.
    fn sized(width: f32, height: f32) -> Node {
        Node { width: Val::Px(width), height: Val::Px(height), ..Node::default() }
    }

    /// Submit with nothing focused engages the panel in front: its first element given focus, the
    /// Enter that did it pressing nothing, the game held; the arrows move focus round it, and Tab
    /// goes round it alone; Cancel lets go of it, its document hearing Cancel, focus gone and the
    /// game's maps as they were.
    #[test]
    fn submit_engages_the_panel_in_front_and_cancel_lets_go_of_it() {
        let Stage { mut world, panel, root, first, second } = stage();
        // The window has it, as Bevy gives it as the game starts: no element.
        let window = focused(world.bevy_world());
        assert!(window.is_some_and(|window| {
            world.bevy_world().get::<bevy_window::PrimaryWindow>(window).is_some()
        }));
        assert!(![first, second].map(Some).contains(&window), "a panel takes none as it is shown");
        assert_eq!(maps(&mut world), (true, true));
        let group = world.bevy_world().get::<TabGroup>(root).unwrap();
        assert!(group.modal, "Tab goes round a panel alone, and into one from nothing never");
        let _ = heard(&mut world);

        tap(&mut world, Key::Enter);
        assert_eq!(engaged(world.bevy_world()), Some(panel));
        assert_eq!(focused(world.bevy_world()), Some(first), "its first element");
        let ring = world.bevy_world().resource::<bevy_input_focus::InputFocusVisible>().0;
        assert!(ring, "its ring shown, engaged by a key");
        assert_eq!(maps(&mut world), (false, true), "the game held");
        assert!(heard(&mut world).is_empty(), "the Enter that engaged it pressed nothing");

        tap(&mut world, Key::ArrowDown);
        assert_eq!(focused(world.bevy_world()), Some(second), "moved round the panel");
        tap(&mut world, Key::Enter);
        assert_eq!(heard(&mut world), [(second, ui_event_kind::CLICKED)], "and pressed there");
        assert!(engage(world.bevy_world_mut(), panel), "engaged already");
        assert_eq!(focused(world.bevy_world()), Some(second), "focus left where it is");

        // Focus lost while engaged - a click on nothing - and a direction from nothing goes round
        // the panel still.
        world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>().clear();
        frames(&mut world, 1);
        assert_eq!(engaged(world.bevy_world()), Some(panel), "nothing has focus: engaged still");
        tap(&mut world, Key::ArrowDown);
        assert_eq!(focused(world.bevy_world()), Some(first));

        tap(&mut world, Key::Escape);
        assert_eq!(engaged(world.bevy_world()), None);
        assert_eq!(focused(world.bevy_world()), window, "focus given back to the window");
        assert_eq!(maps(&mut world), (true, true), "the game's maps as they were");
        assert_eq!(heard(&mut world), [(root, ui_event_kind::CANCELED)], "its document hears it");

        // An element of it focused by a click: Enter presses it, and engages nothing.
        focus(world.bevy_world_mut(), first).unwrap();
        tap(&mut world, Key::Enter);
        assert_eq!(engaged(world.bevy_world()), None, "focus on an element: Submit presses it");
        assert_eq!(heard(&mut world), [(first, ui_event_kind::CLICKED)]);
        world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>().clear();

        // With the UI map off, as most games have it as they play: Submit is not heard.
        world.bevy_world_mut().resource_mut::<InputActions>().set_map_enabled(0, 1, false).unwrap();
        tap(&mut world, Key::Enter);
        assert_eq!(engaged(world.bevy_world()), None, "nothing heard");

        // Engaged from the game's code instead, and let go of the same way: the UI map off again.
        assert!(engage(world.bevy_world_mut(), panel));
        assert_eq!(maps(&mut world), (false, true));
        assert!(release(world.bevy_world_mut()));
        assert_eq!(maps(&mut world), (true, false), "as the game had them");
        assert!(!release(world.bevy_world_mut()), "nothing engaged to let go of");

        // The game's actions put in use again while engaged - every map as the file says, the UI
        // map on in this one - and the game held again.
        assert!(engage(world.bevy_world_mut(), panel));
        world.bevy_world_mut().resource_mut::<InputActions>().use_set(actions());
        frames(&mut world, 1);
        assert_eq!(engaged(world.bevy_world()), Some(panel));
        assert_eq!(maps(&mut world), (false, true), "held again");
        assert!(release(world.bevy_world_mut()));
        assert_eq!(maps(&mut world), (true, true), "as the file has them");
    }

    /// An engaged panel is let go of as a modal document is shown - before that document holds the
    /// game, which finds the maps as the game had them - as focus goes to an element of another
    /// document, as the panel is hidden, and as its document goes; what had focus before it was
    /// engaged has it again.
    #[test]
    fn an_engaged_panel_is_let_go_of_as_it_can_be_engaged_no_more() {
        let Stage { mut world, panel, root, first, .. } = stage();
        let bevy = world.bevy_world_mut();
        bevy.resource_mut::<InputActions>().set_map_enabled(0, 1, false).unwrap();
        let screen = bevy.spawn(sized(80.0, 30.0)).id();
        let pressed = bevy.spawn((sized(80.0, 30.0), Button, ChildOf(screen))).id();
        let owner = bevy.spawn(UiDocument { document: [2, 2], ..UiDocument::default() }).id();
        show(bevy, screen, owner).unwrap();
        let other = bevy.spawn((UiPanel::default(), Transform::from_xyz(3.0, 0.0, -5.0))).id();
        let elsewhere = bevy.spawn(sized(80.0, 30.0)).id();
        bevy.spawn((sized(80.0, 30.0), Button, ChildOf(elsewhere)));
        show(bevy, elsewhere, other).unwrap();
        frames(&mut world, 2);
        assert!(!engage(world.bevy_world_mut(), owner), "no panel");
        assert_eq!(engaged(world.bevy_world()), None);

        // Another engaged in its place: the first let go of, the maps held once.
        assert!(engage(world.bevy_world_mut(), panel));
        assert!(engage(world.bevy_world_mut(), other));
        assert_eq!(engaged(world.bevy_world()), Some(other));
        assert!(release(world.bevy_world_mut()));
        assert_eq!(maps(&mut world), (true, false), "as the game had them");

        // An element of it focused before: nothing has focus after, not that element.
        focus(world.bevy_world_mut(), first).unwrap();
        assert!(engage(world.bevy_world_mut(), panel));
        assert!(release(world.bevy_world_mut()));
        assert_eq!(focused(world.bevy_world()), None);

        // What had focus has it again.
        focus(world.bevy_world_mut(), pressed).unwrap();
        assert!(engage(world.bevy_world_mut(), panel));
        assert_eq!(focused(world.bevy_world()), Some(first));
        tap(&mut world, Key::Escape);
        assert_eq!(engaged(world.bevy_world()), None);
        assert_eq!(focused(world.bevy_world()), Some(pressed), "given back");

        // A modal document shown - one with nothing to focus, which takes no focus from the panel -
        // let go of first, so it holds the maps as the game has them.
        assert!(engage(world.bevy_world_mut(), panel));
        let bevy = world.bevy_world_mut();
        let top = bevy.spawn(sized(80.0, 30.0)).id();
        bevy.spawn((sized(60.0, 20.0), ChildOf(top)));
        let modal = bevy.spawn(UiDocument { document: [3, 3], sort_order: 5, modal: true }).id();
        show(bevy, top, modal).unwrap();
        frames(&mut world, 2);
        assert_eq!(engaged(world.bevy_world()), None, "let go of");
        assert_eq!(maps(&mut world), (false, true), "the modal one holds the game");
        assert!(!engage(world.bevy_world_mut(), panel), "nor engaged under it");
        assert!(hide(world.bevy_world_mut(), top));
        frames(&mut world, 2);
        assert_eq!(maps(&mut world), (true, false), "as the game had them, once it goes");

        // Focus given to the screen's element: let go of, focus left where it went, not given back
        // to what had it before, nothing.
        world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>().clear();
        assert!(engage(world.bevy_world_mut(), panel));
        focus(world.bevy_world_mut(), pressed).unwrap();
        frames(&mut world, 1);
        assert_eq!(engaged(world.bevy_world()), None);
        assert_eq!(focused(world.bevy_world()), Some(pressed));
        assert_eq!(maps(&mut world), (true, false));

        // The panel hidden, and its document gone.
        assert!(engage(world.bevy_world_mut(), panel));
        let mut hidden = world.bevy_world_mut().entity_mut(panel);
        hidden.insert(bevy_camera::visibility::Visibility::Hidden);
        frames(&mut world, 2);
        assert_eq!(engaged(world.bevy_world()), None, "hidden");
        let mut shown = world.bevy_world_mut().entity_mut(panel);
        shown.insert(bevy_camera::visibility::Visibility::Inherited);
        frames(&mut world, 2);
        assert!(engage(world.bevy_world_mut(), panel));
        assert!(hide(world.bevy_world_mut(), root));
        frames(&mut world, 1);
        assert_eq!(engaged(world.bevy_world()), None, "its document gone");
        assert!(!engage(world.bevy_world_mut(), panel), "no document to engage");
    }
}

/// A panel is hit by a ray, and seen in a rectangle, as itself where its surface draws - a quad from
/// the front alone, a flat one its rectangle - so the Scene panel picks the panel, not the engine's
/// surface; it is outlined, picked, in the picked color, its surface with it; and it is marked by
/// its rectangle, its entity's scale with it.
#[test]
fn a_panel_is_picked_seen_outlined_and_marked_as_itself() {
    use crate::gizmo::{Lens, MARKER_UI_PANEL, outline, scene_markers};

    let mut abyss = world();
    let bevy = abyss.bevy_world_mut();
    let (_, panel) = stage(bevy);
    let surface = parts(bevy, panel).surface;
    bevy.entity_mut(surface).insert(GlobalTransform::from_xyz(0.0, 0.0, -5.0));
    let first = |bevy: &mut World, from: Vec3, toward: Vec3| {
        crate::pick::cast_ray(bevy, from, toward).first().map(|hit| Entity::from_bits(hit.entity))
    };
    assert_eq!(first(bevy, Vec3::ZERO, Vec3::NEG_Z), Some(panel), "its surface hit as the panel");
    assert_eq!(
        first(bevy, Vec3::new(0.0, 0.0, -10.0), Vec3::Z),
        None,
        "from behind: drawn nothing"
    );
    assert_eq!(first(bevy, Vec3::new(3.0, 0.0, 0.0), Vec3::NEG_Z), None, "beside it");

    let lens = Lens {
        position: [0.0; 3],
        rotation: Quat::IDENTITY.to_array(),
        fov: std::f32::consts::FRAC_PI_4,
        near: 0.1,
        width: 200.0,
        height: 200.0,
        half_height: 0.0,
    };
    let middle = (Vec2::splat(90.0), Vec2::splat(110.0));
    assert_eq!(crate::seen::seen_in(bevy, &lens, middle.0, middle.1), [panel.to_bits()]);
    let behind = Lens {
        position: [0.0, 0.0, -10.0],
        rotation: Quat::from_rotation_y(std::f32::consts::PI).to_array(),
        ..lens
    };
    let unseen = crate::seen::seen_in(bevy, &behind, middle.0, middle.1);
    assert!(unseen.is_empty(), "from behind, which draws nothing: {unseen:?}");

    // Picked: outlined in the picked color, its surface as the panel itself.
    let edges = outline(bevy, &[panel], &lens);
    assert!(!edges.is_empty(), "outlined");
    assert!(edges.iter().all(|edge| edge.child == 0), "as picked, not as what is under it");

    // Marked by its rectangle, scaled as its entity is.
    let placed = Transform::from_xyz(0.0, 0.0, -5.0).with_scale(Vec3::new(2.0, 3.0, 1.0));
    bevy.entity_mut(panel).insert(GlobalTransform::from(placed));
    let marked = scene_markers(bevy);
    let mark = marked.iter().find(|marker| marker.entity == panel.to_bits()).unwrap();
    assert_eq!(mark.kind, MARKER_UI_PANEL);
    assert_eq!(mark.area, [-2.0, -1.5, 2.0, 1.5]);
    assert_eq!(mark.position, [0.0, 0.0, -5.0]);
    bevy.entity_mut(panel).insert(GlobalTransform::from_xyz(0.0, 0.0, -5.0));

    // Flat, for a 2D camera: hit and seen as its rectangle.
    let at = Transform::from_xyz(10.0, 0.0, 0.0);
    let flat = bevy
        .spawn((
            UiPanel {
                size: Vec2::new(2.0, 1.0),
                pixels_per_unit: 100.0,
                flat: true,
                ..UiPanel::default()
            },
            GlobalTransform::from(at),
            bevy_camera::visibility::InheritedVisibility::VISIBLE,
        ))
        .id();
    bevy.run_system_once(super::make).unwrap();
    let flat_surface = parts(bevy, flat).surface;
    bevy.entity_mut(flat_surface).insert(GlobalTransform::from(at));
    assert_eq!(first(bevy, Vec3::new(10.9, 0.4, 5.0), Vec3::NEG_Z), Some(flat), "inside its edges");
    assert_eq!(first(bevy, Vec3::new(11.1, 0.0, 5.0), Vec3::NEG_Z), None, "beside them");
    let above =
        Lens { position: [10.0, 0.0, 10.0], fov: 0.0, near: -1000.0, half_height: 2.0, ..lens };
    assert_eq!(crate::seen::seen_in(bevy, &above, middle.0, middle.1), [flat.to_bits()]);
    let corner = (Vec2::new(55.0, 80.0), Vec2::new(65.0, 90.0));
    let seen = crate::seen::seen_in(bevy, &above, corner.0, corner.1);
    assert_eq!(seen, [flat.to_bits()], "its top left, of its other triangle");
}
