use bevy_asset::Assets;
use bevy_camera::{
    Camera, Camera2d, ImageRenderTarget, Projection, RenderTarget, RenderTargetInfo,
};
use bevy_ecs::system::RunSystemOnce;
use bevy_image::Image;
use bevy_math::{Rect, UVec2, Vec2, Vec3};
use bevy_mesh::Mesh;
use bevy_sprite_render::ColorMaterial;
use bevy_transform::components::{GlobalTransform, Transform};

use super::*;

/// The picture enlarged by the largest whole number that fits, the rest bars, at the sizes a
/// player's screen is; more of the level in the room left, or stretched, as asked; and shrunk to fit
/// a window smaller than it.
#[test]
fn a_picture_fits_its_window_as_its_fit_says() {
    let reference = UVec2::new(640, 360);
    let at = |w, h, fit| fitted(UVec2::new(w, h), reference, fit).unwrap();

    let full = at(1920, 1080, PixelFit::Bars);
    assert_eq!(
        (full.scale, full.shown, full.corner, full.size),
        (3.0, reference, UVec2::ZERO, UVec2::new(1920, 1080))
    );
    assert_eq!(at(2560, 1440, PixelFit::Bars).scale, 4.0);
    assert_eq!(at(3840, 2160, PixelFit::Bars).scale, 6.0);

    let laptop = at(1366, 768, PixelFit::Bars);
    assert_eq!(
        (laptop.scale, laptop.corner, laptop.size),
        (2.0, UVec2::new(43, 24), UVec2::new(1280, 720))
    );

    let browser = at(1000, 700, PixelFit::Bars);
    assert_eq!(
        (browser.scale, browser.corner, browser.size),
        (1.0, UVec2::new(180, 170), reference)
    );

    let small = at(600, 300, PixelFit::Bars);
    assert!((small.scale - 300.0 / 360.0).abs() < 1e-6, "shrunk to fit");
    assert_eq!((small.size, small.corner), (UVec2::new(533, 300), UVec2::new(33, 0)));

    let more = at(1366, 768, PixelFit::MoreOfTheLevel);
    assert_eq!(
        (more.scale, more.shown, more.corner, more.size),
        (2.0, UVec2::new(683, 384), UVec2::ZERO, UVec2::new(1366, 768))
    );

    let stretched = at(1366, 768, PixelFit::Stretch);
    assert!((stretched.scale - 768.0 / 360.0).abs() < 1e-6);
    assert_eq!((stretched.shown, stretched.size), (reference, UVec2::new(1365, 768)));

    assert!(fitted(UVec2::ZERO, reference, PixelFit::Bars).is_none());
    assert!(fitted(UVec2::new(10, 10), UVec2::new(0, 4), PixelFit::Bars).is_none());
}

/// Wherever the camera is, its picture's edges are on the art's grid in the world, the picture
/// one art pixel bigger each way than what it shows; the part of a pixel it is between is said.
#[test]
fn a_cameras_picture_is_on_the_arts_grid() {
    let shown = UVec2::new(640, 360);
    let (area, between) = view_area(Vec2::ZERO, 32.0, shown);
    assert_eq!(between, Vec2::ZERO);
    assert_eq!(area, Rect::new(-321.0 / 32.0, -181.0 / 32.0, 321.0 / 32.0, 181.0 / 32.0));

    for at in
        [Vec2::new(0.5 / 32.0, 0.25 / 32.0), Vec2::new(-3.71, 12.06), Vec2::new(100.013, -0.4)]
    {
        let (area, between) = view_area(at, 32.0, shown);
        let edges = [at + area.min, at + area.max].map(|edge| edge * 32.0);
        for edge in edges {
            assert!(
                (edge - edge.round()).abs().max_element() < 1e-2,
                "{edge} on the grid for {at}"
            );
        }
        assert!((area.size() * 32.0 - Vec2::new(642.0, 362.0)).abs().max_element() < 1e-3);
        assert!(between.cmpge(Vec2::ZERO).all() && between.cmplt(Vec2::ONE).all());
    }
    let (_, between) = view_area(Vec2::new(0.5 / 32.0, 0.25 / 32.0), 32.0, shown);
    assert!((between - Vec2::new(0.5, 0.25)).abs().max_element() < 1e-4);
}

/// A world showing its game in a Game view of 1920 by 1080, a camera of 32 pixels a unit in it.
fn world_with_camera() -> (World, Entity, bevy_asset::Handle<Image>) {
    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    world.init_resource::<Assets<Mesh>>();
    world.init_resource::<Assets<ColorMaterial>>();
    world.init_resource::<PixelCameras>();
    world.init_resource::<crate::render::GameView>();
    let view = world.resource_mut::<Assets<Image>>().add(picture(UVec2::new(1920, 1080)));
    crate::render::show_game_in(&mut world, view.clone(), 1.0).unwrap();
    let camera = world
        .spawn((
            Camera2d,
            Camera::default(),
            RenderTarget::default(),
            Projection::Orthographic(bevy_camera::OrthographicProjection::default_2d()),
            Transform::IDENTITY,
            GlobalTransform::IDENTITY,
            PixelPerfectCamera { pixels_per_unit: 32.0, ..Default::default() },
        ))
        .id();
    (world, camera, view)
}

/// The picture a camera is drawn into, as Bevy's camera system would say it is.
fn targeted(world: &mut World, camera: Entity) {
    let size = match world.get::<RenderTarget>(camera) {
        Some(RenderTarget::Image(target)) => {
            world.resource::<Assets<Image>>().get(&target.handle).unwrap().size()
        }
        _ => panic!("drawn into no picture"),
    };
    world.get_mut::<Camera>(camera).unwrap().computed.target_info =
        Some(RenderTargetInfo { physical_size: size, scale_factor: 1.0 });
}

/// A Pixel Perfect Camera draws into a picture a pixel bigger each way than what it shows, and an
/// engine camera of its own shows it three times larger over the whole Game view, after it, in its
/// own layer; its quad covers the rectangle the shown art pixels fill and shows the part of the
/// picture the view is, moved by the part of an art pixel the camera is between; a point on the
/// screen is the world's point under it and back; the Scene panel marks it as a Pixel Perfect Camera,
/// what it shows its frame; and taken off, the camera draws where it did, its parts gone.
#[test]
fn a_pixel_camera_is_drawn_small_and_shown_large() {
    let (mut world, camera, view) = world_with_camera();
    world.run_system_once(present).unwrap();

    let Some(RenderTarget::Image(target)) = world.get::<RenderTarget>(camera).cloned() else {
        panic!("drawn into a picture");
    };
    assert_eq!(target.scale_factor, 1.0);
    assert_eq!(
        world.resource::<Assets<Image>>().get(&target.handle).unwrap().size(),
        UVec2::new(642, 362)
    );
    assert_eq!(world.get::<PixelPerfectCamera>(camera).unwrap().scale, 3.0);

    let kept = world.resource::<PixelCameras>();
    let presenter = kept.presenter_of(camera).expect("a presenter");
    assert_eq!(kept.shown_by(camera), Some(UVec2::new(640, 360)));
    let shown = world.entity(presenter);
    assert!(crate::inspect::is_engine(&shown));
    let drawn = shown.get::<Camera>().unwrap();
    assert_eq!(drawn.order, 1, "just after its camera");
    assert!(drawn.viewport.is_none(), "the whole of it, cleared");
    assert!(
        matches!(shown.get::<RenderTarget>(), Some(RenderTarget::Image(ImageRenderTarget { handle, .. })) if *handle == view)
    );
    assert_eq!(shown.get::<RenderLayers>(), Some(&RenderLayers::layer(PIXEL_RENDER_LAYER)));

    // Where it is: the quad over what is shown, three times as large, in the middle, showing the
    // picture from a pixel in.
    world.run_system_once(snap).unwrap();
    let quad = |world: &mut World| {
        let mut quads = world
            .query_filtered::<(&Transform, &bevy_sprite_render::MeshMaterial2d<ColorMaterial>), With<PixelPicture>>();
        let (transform, material) = quads.single(world).unwrap();
        let showing =
            world.resource::<Assets<ColorMaterial>>().get(&material.0).unwrap().uv_transform;
        (
            *transform,
            showing.translation * Vec2::new(642.0, 362.0),
            showing.matrix2.x_axis.x * 642.0,
        )
    };
    let (still, from, across) = quad(&mut world);
    assert_eq!(still.scale, Vec3::new(1920.0, 1080.0, 1.0));
    assert_eq!(still.translation, Vec3::ZERO);
    assert!((from - Vec2::ONE).length() < 1e-3, "{from}");
    assert!((across - 640.0).abs() < 1e-3);
    let Projection::Orthographic(orthographic) = world.get::<Projection>(camera).unwrap() else {
        panic!("orthographic");
    };
    assert_eq!(
        orthographic.area,
        Rect::new(-321.0 / 32.0, -181.0 / 32.0, 321.0 / 32.0, 181.0 / 32.0)
    );

    // Half an art pixel along: the picture shown from half of three screen pixels further, rounded.
    let moved = GlobalTransform::from_translation(Vec3::new(0.5 / 32.0, 0.0, 0.0));
    world.entity_mut(camera).insert(moved);
    world.run_system_once(snap).unwrap();
    let (along, from, _) = quad(&mut world);
    assert_eq!(along.translation, Vec3::ZERO, "the quad stays");
    assert!((from - Vec2::new(5.0 / 3.0, 1.0)).length() < 1e-3, "{from}");

    // A point on the screen and back, through the enlargement.
    targeted(&mut world, camera);
    let middle = screen_to_world(&world, camera, Vec2::new(960.0, 540.0)).unwrap();
    assert!((middle - Vec2::new(0.5 / 32.0, 0.0)).length() < 0.6 / 32.0, "{middle}");
    let left = world_to_screen(&world, camera, Vec3::new(0.5 / 32.0 - 5.0, 0.0, 0.0)).unwrap();
    assert!((left - Vec2::new(960.0 - 5.0 * 32.0 * 3.0, 540.0)).length() < 3.0, "{left}");
    let back = screen_to_world(&world, camera, left).unwrap();
    assert!((back - Vec2::new(0.5 / 32.0 - 5.0, 0.0)).length() < 1.0 / 32.0, "{back}");
    let (through, along) = screen_ray(&world, camera, left).unwrap();
    assert!(
        (through.truncate() - back).length() < 1e-4,
        "a ray from where the point is, {through}"
    );
    assert!((along - Vec3::NEG_Z).length() < 1e-4, "{along}");
    assert_eq!(shown_area(&world, camera), Some([-10.0, -5.625, 10.0, 5.625]));
    let marked = crate::gizmo::scene_markers(&mut world)
        .into_iter()
        .find(|marker| marker.entity == camera.to_bits())
        .expect("marked");
    assert_eq!(
        (marked.projection, marked.area),
        (crate::gizmo::PROJECTION_PIXEL, [-10.0, -5.625, 10.0, 5.625])
    );

    // Not gliding, it is shown at the whole pixel.
    world.get_mut::<PixelPerfectCamera>(camera).unwrap().glide = false;
    world.run_system_once(snap).unwrap();
    assert!((quad(&mut world).1 - Vec2::ONE).length() < 1e-3);

    // A window of another size: twice as large, between bars, the quad over the middle of it.
    let view_now = world.resource_mut::<Assets<Image>>().add(picture(UVec2::new(1366, 769)));
    crate::render::show_game_in(&mut world, view_now, 1.0).unwrap();
    world.run_system_once(present).unwrap();
    world.run_system_once(snap).unwrap();
    assert_eq!(world.get::<PixelPerfectCamera>(camera).unwrap().scale, 2.0);
    let (barred, ..) = quad(&mut world);
    assert_eq!(barred.scale, Vec3::new(1280.0, 720.0, 1.0));
    assert_eq!(
        barred.translation,
        Vec3::new(0.0, 0.5, 0.0),
        "a whole pixel from the top: 24, not 24.5"
    );

    // Taken off: drawing where it did, its presenter, quad and picture gone.
    world.entity_mut(camera).remove::<PixelPerfectCamera>();
    world.run_system_once(present).unwrap();
    assert!(matches!(world.get::<RenderTarget>(camera), Some(RenderTarget::Window(_))));
    assert!(world.get_entity(presenter).is_err());
    assert_eq!(world.query_filtered::<(), With<PixelPicture>>().iter(&world).count(), 0);
    assert!(world.resource::<Assets<Image>>().get(&target.handle).is_none());
}

/// What the renderer draws as a Pixel Perfect Camera draws with one sample, whatever MSAA it was
/// given; what else it draws, with what it was given.
#[test]
fn a_pixel_camera_draws_with_one_sample() {
    let mut world = World::new();
    let pixel = world.spawn((OneSample, Msaa::Sample4)).id();
    let other = world.spawn(Msaa::Sample8).id();
    world.run_system_once(one_sample).unwrap();
    assert_eq!(world.get::<Msaa>(pixel), Some(&Msaa::Off));
    assert_eq!(world.get::<Msaa>(other), Some(&Msaa::Sample8));
}

/// A camera that is not a Pixel Perfect Camera is asked through as Bevy's own; one with no
/// projection worked out yet answers nothing.
#[test]
fn any_cameras_screen_is_the_worlds() {
    let mut world = World::new();
    let mut camera = Camera::default();
    let mut projection = bevy_camera::OrthographicProjection::default_2d();
    bevy_camera::CameraProjection::update(&mut projection, 800.0, 600.0);
    camera.computed.clip_from_view = bevy_camera::CameraProjection::get_clip_from_view(&projection);
    camera.computed.target_info =
        Some(RenderTargetInfo { physical_size: UVec2::new(800, 600), scale_factor: 1.0 });
    let seen =
        world.spawn((camera, GlobalTransform::from_translation(Vec3::new(10.0, 0.0, 0.0)))).id();
    assert_eq!(screen_to_world(&world, seen, Vec2::new(400.0, 300.0)), Some(Vec2::new(10.0, 0.0)));
    assert_eq!(
        world_to_screen(&world, seen, Vec3::new(20.0, 0.0, 0.0)),
        Some(Vec2::new(410.0, 300.0))
    );

    let unready = world.spawn((Camera::default(), GlobalTransform::IDENTITY)).id();
    assert_eq!(screen_to_world(&world, unready, Vec2::ZERO), None);
    assert_eq!(screen_ray(&world, unready, Vec2::ZERO), None);
    let nothing = world.spawn_empty().id();
    assert_eq!(world_to_screen(&world, nothing, Vec3::ZERO), None);
}

/// A 3D camera looking straight down sees along a ray from above through the middle of its
/// screen straight down, and through its right edge out to the right as its field of view says;
/// the point a ray meets the ground at is drawn where the ray went through.
#[test]
fn a_ray_goes_through_a_point_of_a_3d_cameras_screen() {
    let mut world = World::new();
    let mut camera = Camera::default();
    let mut projection = bevy_camera::PerspectiveProjection {
        fov: core::f32::consts::FRAC_PI_2,
        ..Default::default()
    };
    bevy_camera::CameraProjection::update(&mut projection, 800.0, 800.0);
    camera.computed.clip_from_view = bevy_camera::CameraProjection::get_clip_from_view(&projection);
    camera.computed.target_info =
        Some(RenderTargetInfo { physical_size: UVec2::new(800, 800), scale_factor: 1.0 });
    let above = Transform::from_xyz(0.0, 10.0, 0.0).looking_at(Vec3::ZERO, Vec3::NEG_Z);
    let seen = world.spawn((camera, GlobalTransform::from(above))).id();

    let (origin, down) = screen_ray(&world, seen, Vec2::new(400.0, 400.0)).unwrap();
    assert!(origin.x.abs() < 1e-4 && origin.z.abs() < 1e-4 && origin.y > 9.0, "{origin}");
    assert!(down.abs_diff_eq(Vec3::NEG_Y, 1e-5), "{down}");

    // A quarter turn's field of view: the right edge is as far out as it is down.
    let (from, right) = screen_ray(&world, seen, Vec2::new(800.0, 400.0)).unwrap();
    assert!(right.abs_diff_eq(Vec3::new(1.0, -1.0, 0.0).normalize(), 1e-4), "{right}");
    let ground = from + right * (from.y / -right.y);
    let drawn = world_to_screen(&world, seen, ground).unwrap();
    assert!(drawn.abs_diff_eq(Vec2::new(800.0, 400.0), 1e-2), "{drawn}");
}
