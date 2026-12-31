//! The thumbnails' camera and the spheres it draws: each the engine's, on a layer of its own and far
//! below the origin, drawn in turn once what it is drawn with is loaded, and its picture kept with
//! its edges its own color.

use std::path::Path;

use bevy_asset::{Assets, Handle};
use bevy_camera::visibility::{RenderLayers, Visibility};
use bevy_camera::{Camera, RenderTarget};
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::world::World;
use bevy_image::Image;
use bevy_mesh::{Mesh, Mesh3d};
use bevy_pbr::{MeshMaterial3d, StandardMaterial};
use bevy_render::render_resource::TextureFormat;
use bevy_render::view::screenshot::Screenshot;
use bevy_transform::components::Transform;

use super::{
    Finished, SETTLE_FRAMES, STAGE, THUMBNAIL_RENDER_LAYER, Thumbnails, advance, drawn, loaded,
    picture, take, take_finished, waiting,
};
use crate::engine::EngineOwned;
use crate::surface::{SurfaceMaterial, surface};

/// A world keeping images, meshes and materials, as one that draws does.
fn world() -> World {
    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    world.init_resource::<Assets<Mesh>>();
    world.init_resource::<Assets<SurfaceMaterial>>();
    world
}

/// A sphere drawn with a material whose color is `image`, with a child, as the editor makes one;
/// its mesh, its material and the image kept where `kept` says.
fn sphere(world: &mut World, kept: bool) -> (bevy_ecs::entity::Entity, Handle<Image>) {
    let image = if kept {
        world.resource_mut::<Assets<Image>>().add(Image::default())
    } else {
        Handle::<Image>::Uuid(bevy_asset::uuid::Uuid::from_u128(7), std::marker::PhantomData)
    };
    let material = world.resource_mut::<Assets<SurfaceMaterial>>().add(surface(
        StandardMaterial { base_color_texture: Some(image.clone()), ..Default::default() },
        false,
    ));
    let mesh = world.resource_mut::<Assets<Mesh>>().add(Mesh::from(bevy_shape::Sphere::new(0.5)));
    let root = world
        .spawn((
            Transform::default(),
            Visibility::Inherited,
            Mesh3d(mesh),
            MeshMaterial3d(material),
        ))
        .id();
    world.spawn((Transform::default(), ChildOf(root)));
    (root, image)
}

/// How many screenshots are waiting to be taken.
fn shots(world: &mut World) -> usize {
    world.query::<&Screenshot>().iter(world).count()
}

/// Asked for, a sphere and what is under it are the engine's and on the thumbnails' layer, and it
/// stands on the stage, hidden; the camera is made once, the engine's and on that layer, drawing
/// into an image of the thumbnail's size, and off. Its turn come, it is shown and the camera
/// switched on; another asked for waits its turn hidden. One not there is refused.
#[test]
fn a_sphere_asked_for_is_the_engines_and_waits_its_turn_hidden() {
    let mut world = world();
    let (first, _) = sphere(&mut world, true);
    let (second, _) = sphere(&mut world, true);
    take(&mut world, first, Path::new("thumbs/first.png")).unwrap();
    take(&mut world, second, Path::new("thumbs/second.png")).unwrap();

    let layer = Some(RenderLayers::layer(THUMBNAIL_RENDER_LAYER));
    let child = world.get::<bevy_ecs::hierarchy::Children>(first).unwrap()[0];
    for entity in [first, child] {
        assert!(world.get::<EngineOwned>(entity).is_some());
        assert_eq!(world.get::<RenderLayers>(entity).cloned(), layer);
    }
    assert_eq!(world.get::<Transform>(first).unwrap().translation, STAGE);
    assert_eq!(world.get::<Visibility>(first), Some(&Visibility::Hidden));

    let camera = world.resource::<Thumbnails>().camera();
    assert!(world.get::<EngineOwned>(camera).is_some());
    assert_eq!(world.get::<RenderLayers>(camera).cloned(), layer);
    let Some(RenderTarget::Image(target)) = world.get::<RenderTarget>(camera) else {
        panic!("the camera draws into an image");
    };
    let size = world.resource::<Assets<Image>>().get(&target.handle).unwrap().size();
    assert_eq!((size.x, size.y), (super::SIDE, super::SIDE));
    assert!(!world.get::<Camera>(camera).unwrap().is_active);
    assert_eq!(waiting(&world), 2);

    advance(&mut world);
    assert_eq!(world.get::<Visibility>(first), Some(&Visibility::Inherited));
    assert_eq!(world.get::<Visibility>(second), Some(&Visibility::Hidden), "waiting its turn");
    assert!(world.get::<Camera>(camera).unwrap().is_active);

    let gone = world.spawn_empty().id();
    world.despawn(gone);
    assert!(take(&mut world, gone, Path::new("thumbs/gone.png")).is_err());
}

/// What a sphere is drawn with is loaded once its mesh, its material and its material's images
/// are; its picture is asked for that many settling frames after, and not before.
#[test]
fn a_sphere_is_pictured_once_what_it_is_drawn_with_is_loaded() {
    let mut world = world();
    let (root, image) = sphere(&mut world, false);
    assert!(!loaded(&world, root), "its image is not loaded");
    world.resource_mut::<Assets<Image>>().insert(image.id(), Image::default()).unwrap();
    assert!(loaded(&world, root));

    take(&mut world, root, Path::new("thumbs/rock.png")).unwrap();
    for _ in 0..SETTLE_FRAMES {
        advance(&mut world);
        assert_eq!(shots(&mut world), 0, "settling");
    }
    advance(&mut world);
    assert_eq!(shots(&mut world), 1, "its picture asked for");
    advance(&mut world);
    assert_eq!(shots(&mut world), 1, "once");
}

/// A sprite is pictured by the thumbnails' 2D camera, into the same picture, looking at the stage:
/// switched on with the 3D camera while the sprite is drawn, and off for a sphere and when nothing
/// is. It is loaded once its image and the material it is drawn with are.
#[test]
fn a_sprite_is_pictured_by_the_2d_camera_once_its_image_and_material_are_loaded() {
    use crate::shading::ShaderMaterial;
    use crate::sprite::material::SpriteShading;

    let mut world = world();
    world.init_resource::<Assets<ShaderMaterial>>();
    let image =
        Handle::<Image>::Uuid(bevy_asset::uuid::Uuid::from_u128(8), std::marker::PhantomData);
    let material = Handle::<ShaderMaterial>::Uuid(
        bevy_asset::uuid::Uuid::from_u128(9),
        std::marker::PhantomData,
    );
    let sprite = world
        .spawn((
            bevy_sprite::Sprite { image: image.clone(), ..Default::default() },
            SpriteShading { material: material.clone() },
            Transform::default(),
            Visibility::Inherited,
        ))
        .id();
    let (sphere, _) = sphere(&mut world, true);

    assert!(!loaded(&world, sprite), "neither");
    world.resource_mut::<Assets<Image>>().insert(image.id(), Image::default()).unwrap();
    assert!(!loaded(&world, sprite), "its material is not loaded");
    let read = crate::shading::layout::read("").unwrap();
    world
        .resource_mut::<Assets<ShaderMaterial>>()
        .insert(material.id(), ShaderMaterial::new(Handle::default(), &read))
        .unwrap();
    assert!(loaded(&world, sprite));

    take(&mut world, sprite, Path::new("thumbs/flash.png")).unwrap();
    take(&mut world, sphere, Path::new("thumbs/rock.png")).unwrap();
    let (camera, sprites) = {
        let thumbnails = world.resource::<Thumbnails>();
        (thumbnails.camera(), thumbnails.sprite_camera())
    };
    let on = |world: &World, camera| world.get::<Camera>(camera).unwrap().is_active;
    assert_eq!(world.get::<Transform>(sprites).map(|at| at.translation), Some(STAGE));
    let target = |camera| match world.get::<RenderTarget>(camera) {
        Some(RenderTarget::Image(target)) => Some(target.handle.clone()),
        _ => None,
    };
    assert!(target(sprites).is_some());
    assert_eq!(target(sprites), target(camera));

    advance(&mut world);
    assert!(on(&world, camera) && on(&world, sprites), "drawing the sprite");
    world.entity_mut(sprite).despawn();
    advance(&mut world);
    advance(&mut world);
    assert!(on(&world, camera) && !on(&world, sprites), "drawing the sphere");
    world.entity_mut(sphere).despawn();
    for _ in 0..3 {
        advance(&mut world);
    }
    assert!(!on(&world, camera) && !on(&world, sprites), "drawing nothing");
}

/// A UI element is pictured by the thumbnails' 3D camera, which it is given, as a square in the
/// middle as much of the picture as a sprite is; it is not moved to the stage, and the 2D camera
/// stays off while it is drawn. It is loaded once the material it is drawn with is.
#[test]
fn a_ui_element_is_pictured_by_the_3d_camera_once_its_material_is_loaded() {
    use bevy_ui::{Node, UiRect, UiTargetCamera, Val};
    use bevy_ui_render::ui_material::MaterialNode;

    use crate::shading::ShaderMaterial;

    let mut world = world();
    world.init_resource::<Assets<ShaderMaterial>>();
    let material = Handle::<ShaderMaterial>::Uuid(
        bevy_asset::uuid::Uuid::from_u128(10),
        std::marker::PhantomData,
    );
    let element = world.spawn((Node::default(), MaterialNode(material.clone()))).id();

    assert!(!loaded(&world, element), "its material is not loaded");
    let read = crate::shading::layout::read("").unwrap();
    world
        .resource_mut::<Assets<ShaderMaterial>>()
        .insert(material.id(), ShaderMaterial::new(Handle::default(), &read))
        .unwrap();
    assert!(loaded(&world, element));

    take(&mut world, element, Path::new("thumbs/glow.png")).unwrap();
    let (camera, sprites) = {
        let thumbnails = world.resource::<Thumbnails>();
        (thumbnails.camera(), thumbnails.sprite_camera())
    };
    assert_eq!(world.get::<UiTargetCamera>(element), Some(&UiTargetCamera(camera)));
    let node = world.get::<Node>(element).unwrap();
    assert_eq!(node.width, Val::VMin(100.0 / super::MARGIN));
    assert_eq!(node.height, node.width);
    assert_eq!(node.margin, UiRect::all(Val::Auto));
    assert!(world.get::<Transform>(element).is_none(), "not moved to the stage");
    assert_eq!(world.get::<Visibility>(element), Some(&Visibility::Hidden));

    advance(&mut world);
    let on = |world: &World, camera| world.get::<Camera>(camera).unwrap().is_active;
    assert!(on(&world, camera) && !on(&world, sprites), "drawing the element");
    assert_eq!(world.get::<Visibility>(element), Some(&Visibility::Inherited));
}

/// A sphere taken away while it waits for its picture is done with, unwritten; with nothing left to
/// draw, the camera is switched off.
#[test]
fn a_sphere_taken_away_is_done_with_unwritten() {
    let mut world = world();
    let (root, _) = sphere(&mut world, true);
    take(&mut world, root, Path::new("thumbs/rock.png")).unwrap();
    advance(&mut world);
    assert_eq!(take_finished(&mut world), None);

    world.entity_mut(root).despawn();
    advance(&mut world);
    assert_eq!(take_finished(&mut world), Some(Finished { root, written: false }));
    assert_eq!(take_finished(&mut world), None, "said once");

    advance(&mut world);
    let camera = world.resource::<Thumbnails>().camera();
    assert!(!world.get::<Camera>(camera).unwrap().is_active);
    assert_eq!(waiting(&world), 0);
}

/// A picture keeps its alpha, and a pixel blended with the nothing round the sphere is its own
/// color again: half of a mid gray's light drawn at half alpha is that gray. BGRA is read in its
/// order; a picture of another size, or another format, is refused; and one with nothing drawn in
/// it is told apart.
#[test]
fn a_picture_is_its_own_colors_with_its_alpha() {
    let count = (super::SIDE * super::SIDE) as usize;
    let half_light =
        (bevy_color::Srgba::gamma_function_inverse(bevy_color::Srgba::gamma_function(0.5) * 0.5)
            * 255.0)
            .round() as u8;
    let mut pixels = vec![0u8; count * 4];
    pixels[..8].copy_from_slice(&[half_light, half_light, half_light, 128, 10, 20, 30, 255]);

    let made = picture(&pixels, TextureFormat::Rgba8UnormSrgb).unwrap();
    assert!((i32::from(made[0]) - 128).abs() <= 1, "{} is its own gray", made[0]);
    assert_eq!(made[3], 128, "its alpha kept");
    assert_eq!(&made[4..8], &[10, 20, 30, 255], "an opaque pixel as it is");
    assert!(drawn(&made));

    // Light added to the nothing, as an additive material adds it, its alpha left at none: a glow
    // as strong as its brightest channel, its color its own. Drawn, alone in a picture.
    let mut added = vec![0u8; count * 4];
    let bright = (bevy_color::Srgba::gamma_function_inverse(0.5) * 255.0).round() as u8;
    added[..4].copy_from_slice(&[bright, 0, 0, 0]);
    let glow = picture(&added, TextureFormat::Rgba8UnormSrgb).unwrap();
    assert_eq!(&glow[..4], &[255, 0, 0, 128]);
    assert!(drawn(&glow), "an additive sphere is something drawn");

    let bgra = picture(
        &pixels
            .iter()
            .enumerate()
            .map(|(at, &value)| match at {
                4 => 30,
                6 => 10,
                _ => value,
            })
            .collect::<Vec<_>>(),
        TextureFormat::Bgra8UnormSrgb,
    )
    .unwrap();
    assert_eq!(&bgra[4..8], &[10, 20, 30, 255]);

    assert!(!drawn(&picture(&vec![0u8; count * 4], TextureFormat::Rgba8UnormSrgb).unwrap()));
    assert!(picture(&[0u8; 16], TextureFormat::Rgba8UnormSrgb).is_err());
    assert!(picture(&pixels, TextureFormat::Rgba16Float).is_err());
}

/// The picture Bevy hands back for the screenshot waiting to be taken: `alpha` in every pixel of
/// a thumbnail's size, a mid gray where it is not see-through. The screenshot is taken away, as
/// Bevy takes one away once it is taken.
fn hand_back(world: &mut World, alpha: u8) {
    let shot = world
        .query_filtered::<bevy_ecs::entity::Entity, bevy_ecs::query::With<Screenshot>>()
        .single(world)
        .expect("a screenshot waiting");
    let side = super::SIDE;
    let gray = if alpha == 0 { 0 } else { 128 };
    let image = Image::new(
        bevy_render::render_resource::Extent3d {
            width: side,
            height: side,
            depth_or_array_layers: 1,
        },
        bevy_render::render_resource::TextureDimension::D2,
        [gray, gray, gray, alpha].repeat((side * side) as usize),
        TextureFormat::Rgba8UnormSrgb,
        bevy_asset::RenderAssetUsages::default(),
    );
    world.trigger(bevy_render::view::screenshot::ScreenshotCaptured { entity: shot, image });
    world.despawn(shot);
}

/// Advances until a screenshot is waiting, and says how many frames that took.
fn until_shot(world: &mut World) -> u32 {
    for frames in 1..=1000 {
        advance(world);
        if shots(world) > 0 {
            return frames;
        }
    }
    panic!("no screenshot asked for");
}

/// A picture with nothing drawn in it is taken again, a while on, as a pipeline compiling the first
/// time draws nothing; one with the sphere drawn in it is written as a PNG of the thumbnail's size,
/// and the sphere is done with, written.
#[test]
fn a_picture_with_nothing_drawn_is_taken_again_and_one_drawn_is_written() {
    let mut world = world();
    let (root, _) = sphere(&mut world, true);
    let folder = std::env::temp_dir().join(format!("abyss-thumbnail-{}", std::process::id()));
    let file = folder.join("b6").join("rock.png");
    let _ = std::fs::remove_dir_all(&folder);
    take(&mut world, root, &file).unwrap();

    until_shot(&mut world);
    // What asks for the picture is the engine's: no hierarchy lists it while it waits.
    let asking = world
        .query_filtered::<bevy_ecs::entity::Entity, bevy_ecs::query::With<Screenshot>>()
        .single(&world)
        .unwrap();
    assert!(crate::inspect::is_engine(&world.entity(asking)), "the engine's");
    hand_back(&mut world, 0);
    assert_eq!(take_finished(&mut world), None, "taken again");
    let waited = until_shot(&mut world);
    assert!(waited > super::RETRY_FRAMES, "a while on, not at once: {waited} frames");

    hand_back(&mut world, u8::MAX);
    assert_eq!(take_finished(&mut world), Some(Finished { root, written: true }));
    let written = image::open(&file).expect("its PNG").to_rgba8();
    assert_eq!(written.dimensions(), (super::SIDE, super::SIDE));
    assert_eq!(written.get_pixel(0, 0).0, [128, 128, 128, 255]);
    let _ = std::fs::remove_dir_all(&folder);
}

/// A sphere nothing is ever drawn of - a material see-through all over - is given up on after
/// the most tries, unwritten, and the next one's turn comes.
#[test]
fn a_sphere_nothing_is_drawn_of_is_given_up_on() {
    let mut world = world();
    let (root, _) = sphere(&mut world, true);
    let (next, _) = sphere(&mut world, true);
    let folder = std::env::temp_dir().join(format!("abyss-thumbnail-none-{}", std::process::id()));
    take(&mut world, root, &folder.join("none.png")).unwrap();
    take(&mut world, next, &folder.join("next.png")).unwrap();

    for _ in 0..super::MOST_TRIES {
        assert_eq!(take_finished(&mut world), None);
        until_shot(&mut world);
        hand_back(&mut world, 0);
    }
    assert_eq!(take_finished(&mut world), Some(Finished { root, written: false }));
    assert!(!folder.join("none.png").exists());

    advance(&mut world);
    assert_eq!(world.get::<Visibility>(next), Some(&Visibility::Inherited), "its turn");
}
