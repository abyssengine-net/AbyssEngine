//! Bevy's sprites in every world with assets, the Scene panel's 2D camera following the 3D one, the
//! five white shapes, and the image an entity's sprite draws.

use bevy_app::App;
use bevy_asset::{Assets, Handle};
use bevy_camera::visibility::RenderLayers;
use bevy_camera::visibility::Visibility;
use bevy_camera::{
    Camera, Camera2d, Camera3d, ClearColorConfig, OrthographicProjection, PerspectiveProjection,
    Projection, RenderTarget, Viewport,
};
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_math::{UVec2, Vec2, Vec3};
use bevy_sprite::{Anchor, Sprite};
use bevy_transform::components::GlobalTransform;
use bevy_transform::components::Transform;
use bevy_window::WindowRef;

use super::{ENGINE_2D_ORDER, EngineCamera2d, Shape, follow, spawn_camera};
use crate::asset::{AssetRegistry, NO_ASSET, set_sprite_image, sprite_image};
use crate::engine::EngineOwned;
use crate::render::EngineCamera;

/// Each shape is named as its type, and only its type names it.
#[test]
fn the_shapes_are_named_as_their_types() {
    let names: Vec<_> = Shape::ALL.iter().map(|shape| shape.name()).collect();
    assert_eq!(names, ["Square", "Circle", "Capsule", "Triangle", "Hexagon"]);
    for shape in Shape::ALL {
        assert_eq!(Shape::named(shape.name()), Some(shape));
    }
    assert_eq!(Shape::named("square"), None, "matched exactly");
    assert_eq!(Shape::named("Cube"), None, "a mesh's name is not a shape's");
}

/// White, opaque where each shape covers a pixel, clear where it does not, and in between along its
/// edge; 128 pixels across, a capsule twice as high and a triangle and a hexagon sqrt(3)/2 as high.
#[test]
fn each_shape_is_white_where_it_covers() {
    let alpha = |shape: Shape, x: u32, y: u32| {
        let (width, _) = shape.size();
        shape.pixels()[((y * width + x) * 4 + 3) as usize]
    };

    assert_eq!(Shape::Square.size(), (128, 128));
    assert_eq!(Shape::Circle.size(), (128, 128));
    assert_eq!(Shape::Capsule.size(), (128, 256));
    assert_eq!(Shape::Triangle.size(), (128, 111));
    assert_eq!(Shape::Hexagon.size(), (128, 111));

    for shape in Shape::ALL {
        let (width, height) = shape.size();
        let pixels = shape.pixels();
        assert_eq!(pixels.len(), (width * height * 4) as usize);
        assert!(pixels.chunks(4).all(|pixel| pixel[..3] == [255, 255, 255]), "{shape:?} is white");
        assert_eq!(alpha(shape, width / 2, height / 2), 255, "{shape:?} covers its middle");
    }

    assert!(Shape::Square.pixels().chunks(4).all(|pixel| pixel[3] == 255), "a square, every pixel");

    assert_eq!(alpha(Shape::Circle, 0, 0), 0, "a circle's corner");
    assert_eq!(alpha(Shape::Circle, 1, 64), 255, "a circle's side");
    let edge = alpha(Shape::Circle, 109, 109);
    // Its middle 45.5 pixels along each axis from the circle's, 64.35 out: 0.15 of it covered.
    assert_eq!(edge, 39, "a circle's edge is softened over a pixel");

    assert_eq!(alpha(Shape::Capsule, 0, 0), 0, "a capsule's corner");
    assert_eq!(alpha(Shape::Capsule, 64, 1), 255, "the top of its cap");
    assert_eq!(alpha(Shape::Capsule, 1, 128), 255, "its side, half way down");
    assert_eq!(alpha(Shape::Capsule, 0, 30), 0, "beside its cap");

    assert_eq!(alpha(Shape::Triangle, 0, 0), 0, "a triangle's top corner");
    assert_eq!(alpha(Shape::Triangle, 64, 2), 255, "its tip");
    assert_eq!(alpha(Shape::Triangle, 64, 108), 255, "the middle of its base");
    assert_eq!(alpha(Shape::Triangle, 10, 30), 0, "outside its left side");
    assert_eq!(alpha(Shape::Triangle, 117, 30), 0, "outside its right side");

    assert_eq!(alpha(Shape::Hexagon, 10, 0), 0, "a hexagon's corner");
    assert_eq!(alpha(Shape::Hexagon, 64, 2), 255, "its flat top");
    assert_eq!(alpha(Shape::Hexagon, 2, 55), 255, "its left corner");
    assert_eq!(alpha(Shape::Hexagon, 10, 100), 0, "outside its lower left side");

    let image = Shape::Hexagon.image();
    assert_eq!((image.width(), image.height()), (128, 111));
    assert!(image.texture_descriptor.format.is_srgb());
}

/// A world with assets has Bevy's sprites, with no renderer: a sprite brings its pivot, and what
/// shows of it is kept until its image changes, which the world hears of by itself.
#[test]
fn a_world_with_assets_holds_sprites() {
    let mut app = App::new();
    crate::render::enable_assets(&mut app, None);
    assert!(app.is_plugin_added::<bevy_sprite::SpritePlugin>());

    let sprite = app.world_mut().spawn(Sprite::default()).id();
    assert_eq!(app.world().get::<Anchor>(sprite), Some(&Anchor::CENTER));

    let image = app.world_mut().resource_mut::<Assets<Image>>().add(Shape::Circle.image());
    let circle =
        app.world_mut().spawn((Sprite::from_image(image.clone()), GlobalTransform::IDENTITY)).id();
    app.update();
    // Near a corner of the 128-pixel image, 1.28 units across at a hundred pixels a unit.
    let corner = Vec2::new(-0.6, 0.6);
    assert!(!super::shows_at(app.world(), circle, corner));

    *app.world_mut().resource_mut::<Assets<Image>>().get_mut(&image).unwrap() =
        Shape::Square.image();
    app.update();
    app.update();
    assert!(super::shows_at(app.world(), circle, corner), "read again once it changed");
}

/// A game's sprites none of its cameras draws are counted: every one shown, while no 2D camera of
/// the game's is drawing - none with one, and all again once it stops - and neither the engine's
/// own sprites nor its own 2D camera count.
#[test]
fn a_games_sprites_with_no_2d_camera_are_counted() {
    let mut world = World::new();
    world.spawn(Sprite::default());
    world.spawn(Sprite::default());
    world.spawn((Sprite::default(), Visibility::Hidden));
    world.spawn((Sprite::default(), EngineOwned));
    world.spawn((Camera::default(), Camera2d, EngineOwned));
    world.spawn((Camera::default(), Camera3d::default()));

    assert_eq!(super::unseen(&mut world), 2);

    let camera = world.spawn((Camera::default(), Camera2d)).id();
    assert_eq!(super::unseen(&mut world), 0);

    world.get_mut::<Camera>(camera).unwrap().is_active = false;
    assert_eq!(super::unseen(&mut world), 2);

    let mut none = World::new();
    assert_eq!(super::unseen(&mut none), 0, "no sprites");
}

/// A sprite's table leaves nothing out: its image is kept by the world as a choice, its atlas waits
/// for sprite sheets, and the rest are fields and choices - its color, size and how it is drawn.
#[test]
fn a_sprites_table_leaves_nothing_out() {
    let mut world = crate::world::AbyssWorld::new();
    let (sprite, ..) = world.component_lookup("Sprite").unwrap();
    assert_eq!(world.component_traits(sprite).unwrap() & crate::inspect::COMPONENT_IS_PARTIAL, 0);

    let choices: Vec<_> =
        world.component_choices(sprite).unwrap().iter().map(|choice| choice.path.clone()).collect();
    for kept in ["color", "custom_size", "image_mode", "image"] {
        assert!(choices.iter().any(|path| path == kept), "{kept} in {choices:?}");
    }
    assert!(!choices.iter().any(|path| path == "texture_atlas"), "{choices:?}");
}

/// A world with the engine's 3D camera, looking from `at` in perspective, with its 2D twin.
fn world_with_twins(at: Vec3) -> (World, Entity, Entity) {
    let mut world = World::new();
    let camera = world
        .spawn((
            Camera3d::default(),
            Transform::from_translation(at),
            Projection::Perspective(PerspectiveProjection { fov: 1.0, ..Default::default() }),
            EngineOwned,
        ))
        .id();
    world.insert_resource(EngineCamera { entity: camera, shown: true });
    let flat = spawn_camera(&mut world, camera);
    (world, camera, flat)
}

/// The 2D camera is spawned where the 3D one is and projecting as it does, after it and clearing
/// nothing, and is the engine's.
#[test]
fn the_2d_camera_is_spawned_as_the_3d_ones_twin() {
    let (world, camera, flat) = world_with_twins(Vec3::new(1.0, 2.0, 3.0));

    assert_eq!(world.resource::<EngineCamera2d>().entity, flat);
    assert!(world.get::<Camera2d>(flat).is_some());
    assert!(world.get::<EngineOwned>(flat).is_some());
    let drawn = world.get::<Camera>(flat).unwrap();
    assert_eq!(drawn.order, ENGINE_2D_ORDER);
    assert!(drawn.order > world.get::<Camera>(camera).unwrap().order, "after the 3D camera");
    assert!(matches!(drawn.clear_color, ClearColorConfig::None));
    assert_eq!(world.get::<Transform>(flat).unwrap().translation, Vec3::new(1.0, 2.0, 3.0));
    assert!(matches!(
        world.get::<Projection>(flat),
        Some(Projection::Perspective(projection)) if projection.fov == 1.0
    ));
}

/// The twin copies the 3D camera's picture into its samples only while the 3D camera draws
/// volumetric fog, which Bevy draws after the samples are resolved; without fog it copies nothing.
#[test]
fn the_2d_camera_keeps_the_3d_ones_fog() {
    let (mut world, camera, flat) = world_with_twins(Vec3::ZERO);
    let mut frame = Schedule::default();
    frame.add_systems(follow);
    let writeback = |world: &World| world.get::<Camera>(flat).unwrap().msaa_writeback;

    frame.run(&mut world);
    assert_eq!(writeback(&world), bevy_camera::MsaaWriteback::Off);
    world.entity_mut(camera).insert(bevy_light::VolumetricFog::default());
    frame.run(&mut world);
    assert_eq!(writeback(&world), bevy_camera::MsaaWriteback::Auto);
    world.entity_mut(camera).remove::<bevy_light::VolumetricFog>();
    frame.run(&mut world);
    assert_eq!(writeback(&world), bevy_camera::MsaaWriteback::Off);
}

/// The twin copies the 3D camera's picture into its samples while the 3D camera draws a sky whose
/// sun casts light shafts, which are drawn after the samples are resolved too; not for a sky with
/// no such sun, nor for such a sun with no sky.
#[test]
fn the_2d_camera_keeps_the_3d_ones_light_shafts() {
    let (mut world, camera, flat) = world_with_twins(Vec3::ZERO);
    let mut frame = Schedule::default();
    frame.add_systems(follow);
    let writeback = |world: &World| world.get::<Camera>(flat).unwrap().msaa_writeback;

    world.entity_mut(camera).insert(crate::sky::Sky::default());
    frame.run(&mut world);
    assert_eq!(writeback(&world), bevy_camera::MsaaWriteback::Off, "no sun");

    let none = crate::sun::Sun { shafts: 0.0, ..Default::default() };
    let light = world.spawn((bevy_light::DirectionalLight::default(), none)).id();
    frame.run(&mut world);
    assert_eq!(writeback(&world), bevy_camera::MsaaWriteback::Off, "a sun with no shafts");

    world.get_mut::<crate::sun::Sun>(light).unwrap().shafts = 1.0;
    frame.run(&mut world);
    assert_eq!(writeback(&world), bevy_camera::MsaaWriteback::Auto);

    world.entity_mut(camera).remove::<crate::sky::Sky>();
    frame.run(&mut world);
    assert_eq!(writeback(&world), bevy_camera::MsaaWriteback::Off, "no sky");
}

/// Moved, projected, confined, aimed, switched off and seeing other layers, the 3D camera's twin is
/// all of those at the next frame; and asked again with nothing changed, it is written nothing.
#[test]
fn the_2d_camera_follows_the_3d_one() {
    let (mut world, camera, flat) = world_with_twins(Vec3::ZERO);
    // One system, run frame after frame, as the app runs it: one made afresh sees everything as changed.
    let mut frame = Schedule::default();
    frame.add_systems(follow);
    let window = world.spawn_empty().id();

    {
        let mut moved = world.entity_mut(camera);
        *moved.get_mut::<Transform>().unwrap() = Transform::from_xyz(4.0, 5.0, 6.0);
        *moved.get_mut::<Projection>().unwrap() =
            Projection::Orthographic(OrthographicProjection {
                scale: 3.0,
                ..OrthographicProjection::default_3d()
            });
        *moved.get_mut::<RenderTarget>().unwrap() = RenderTarget::Window(WindowRef::Entity(window));
        let mut lens = moved.get_mut::<Camera>().unwrap();
        lens.is_active = false;
        lens.viewport = Some(Viewport {
            physical_position: UVec2::new(10, 20),
            physical_size: UVec2::new(300, 200),
            ..Default::default()
        });
        moved.insert(RenderLayers::layer(0).with(4));
    }

    frame.run(&mut world);

    assert_eq!(world.get::<Transform>(flat).unwrap().translation, Vec3::new(4.0, 5.0, 6.0));
    assert!(matches!(
        world.get::<Projection>(flat),
        Some(Projection::Orthographic(projection)) if projection.scale == 3.0
    ));
    assert!(matches!(
        world.get::<RenderTarget>(flat),
        Some(RenderTarget::Window(WindowRef::Entity(aimed))) if *aimed == window
    ));
    let drawn = world.get::<Camera>(flat).unwrap();
    assert!(!drawn.is_active);
    let viewport = drawn.viewport.as_ref().unwrap();
    assert_eq!(
        (viewport.physical_position, viewport.physical_size),
        (UVec2::new(10, 20), UVec2::new(300, 200))
    );
    assert_eq!(world.get::<RenderLayers>(flat), Some(&RenderLayers::layer(0).with(4)));
    assert_eq!(world.get::<Camera>(flat).unwrap().order, ENGINE_2D_ORDER, "its own order kept");

    // Nothing changed since: nothing written.
    world.clear_trackers();
    let ticks = |world: &World| {
        let entity = world.entity(flat);
        [
            entity.get_change_ticks::<Transform>().unwrap().changed,
            entity.get_change_ticks::<Projection>().unwrap().changed,
            entity.get_change_ticks::<RenderTarget>().unwrap().changed,
            entity.get_change_ticks::<Camera>().unwrap().changed,
            entity.get_change_ticks::<RenderLayers>().unwrap().changed,
        ]
    };
    let before = ticks(&world);
    frame.run(&mut world);
    assert_eq!(ticks(&world), before);

    // Its view grown and nothing else: grown too.
    world.get_mut::<Camera>(camera).unwrap().viewport.as_mut().unwrap().physical_size =
        UVec2::new(400, 250);
    frame.run(&mut world);
    assert_eq!(
        world.get::<Camera>(flat).unwrap().viewport.as_ref().unwrap().physical_size,
        UVec2::new(400, 250)
    );

    // Aimed at another window and nothing else: aimed there too.
    *world.get_mut::<RenderTarget>(camera).unwrap() = RenderTarget::Window(WindowRef::Primary);
    frame.run(&mut world);
    assert!(matches!(
        world.get::<RenderTarget>(flat),
        Some(RenderTarget::Window(WindowRef::Primary))
    ));

    // Back on, and shown whole: the twin with it.
    {
        let mut moved = world.entity_mut(camera);
        let mut lens = moved.get_mut::<Camera>().unwrap();
        lens.is_active = true;
        lens.viewport = None;
        moved.remove::<RenderLayers>();
    }
    frame.run(&mut world);
    let drawn = world.get::<Camera>(flat).unwrap();
    assert!(drawn.is_active);
    assert!(drawn.viewport.is_none());
    assert_eq!(world.get::<RenderLayers>(flat), Some(&RenderLayers::default()));
}

/// A world with images, and the registry that names them.
fn world_with_images() -> (World, AssetRegistry) {
    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    (world, AssetRegistry::default())
}

/// A shape's image is made once, named as its type, and kept: asked again, the same one.
#[test]
fn a_shapes_image_is_made_once_and_named() {
    let (mut world, mut registry) = world_with_images();

    let circle = registry.shape_image(&mut world, Shape::Circle).unwrap();
    assert_eq!(registry.shape_image(&mut world, Shape::Circle).unwrap(), circle);
    assert_eq!(registry.image_by_name("Circle"), Some(circle));
    assert_eq!(registry.image_name(circle), Some("Circle"));
    assert_eq!(registry.image_by_name("Square"), None, "not asked for yet");

    let square = registry.shape_image(&mut world, Shape::Square).unwrap();
    assert_ne!(square, circle);
    let handle = registry.image(square).unwrap();
    assert_eq!(world.resource::<Assets<Image>>().get(&handle).unwrap().width(), 128);
    assert_eq!(registry.image_id(&handle), Some(square));

    let mut bare = World::new();
    assert!(AssetRegistry::default().shape_image(&mut bare, Shape::Square).is_err());
}

/// An entity's sprite draws the image it is given - a sprite given where there was none - and says
/// which; none draws Bevy's default, an image the engine did not make reads as none, and an id that
/// names nothing is refused.
#[test]
fn a_sprite_draws_the_image_it_is_given() {
    let (mut world, mut registry) = world_with_images();
    let square = registry.shape_image(&mut world, Shape::Square).unwrap();
    let entity = world.spawn(Transform::default()).id();

    assert_eq!(sprite_image(&world, &registry, entity), None, "no sprite");
    assert_eq!(set_sprite_image(&mut world, &registry, entity, square), Ok(true));
    assert_eq!(sprite_image(&world, &registry, entity), Some(square));
    assert_eq!(world.get::<Sprite>(entity).unwrap().image, registry.image(square).unwrap());

    // The rest of the sprite is kept.
    world.get_mut::<Sprite>(entity).unwrap().flip_x = true;
    let circle = registry.shape_image(&mut world, Shape::Circle).unwrap();
    set_sprite_image(&mut world, &registry, entity, circle).unwrap();
    assert_eq!(sprite_image(&world, &registry, entity), Some(circle));
    assert!(world.get::<Sprite>(entity).unwrap().flip_x);

    set_sprite_image(&mut world, &registry, entity, NO_ASSET).unwrap();
    assert_eq!(world.get::<Sprite>(entity).unwrap().image, Handle::default());
    assert_eq!(sprite_image(&world, &registry, entity), Some(NO_ASSET));

    let stranger = world.resource_mut::<Assets<Image>>().add(Shape::Square.image());
    world.get_mut::<Sprite>(entity).unwrap().image = stranger;
    assert_eq!(sprite_image(&world, &registry, entity), Some(NO_ASSET), "not the engine's");

    assert!(set_sprite_image(&mut world, &registry, entity, 999_999).is_err());
    world.despawn(entity);
    assert_eq!(set_sprite_image(&mut world, &registry, entity, square), Ok(false));
}

/// A sprite's image is the last of its choices, kept by the world: one of the engine's shapes by its
/// name, a file by its identity and its path - found by the identity where the index knows it - and
/// none as `null`; written whole, and what names no image refused.
#[test]
fn a_sprites_image_is_one_of_its_choices() {
    use crate::asset::index::{AssetIndex, FileId};
    use crate::world::{AbyssWorld, WorldSetup};

    let root = std::env::temp_dir().join(format!("abyss-sprite-choice-{}", std::process::id()));
    std::fs::create_dir_all(root.join("sprites")).unwrap();
    std::fs::write(
        root.join("sprites").join("hero.png"),
        include_bytes!("../../../../../assets/textures/checker.png"),
    )
    .unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    let hero = FileId([7; 16]);
    let mut index = AssetIndex::default();
    index.insert(hero, "sprites/hero.png");
    world.use_asset_index(index);

    let (sprite, ..) = world.component_lookup("Sprite").unwrap();
    let choices = world.component_choices(sprite).unwrap();
    let last = choices.last().unwrap();
    assert_eq!((last.path.as_str(), last.variants.len()), ("image", 0));

    let entity = world.bevy_world_mut().spawn(Sprite::default()).id();
    let bits = entity.to_bits();
    let image = |world: &AbyssWorld| {
        let read = world.read_choices(bits, sprite).unwrap();
        read.iter().find(|(path, _)| path == "image").map(|(_, json)| json.clone())
    };
    assert_eq!(image(&world).as_deref(), Some("null"), "none");

    world.write_choice(bits, sprite, "image", r#"{"shape":"Circle"}"#).unwrap();
    assert_eq!(image(&world).as_deref(), Some(r#"{"shape":"Circle"}"#));
    assert_eq!(world.sprite_image(bits), world.image_by_name("Circle"));

    // By its identity, where the file has moved since the scene was written.
    world
        .write_choice(
            bits,
            sprite,
            "image",
            &format!(r#"{{"image":"old/hero.png","guid":"{}"}}"#, hero.text()),
        )
        .unwrap();
    let read: serde_json::Value = serde_json::from_str(&image(&world).unwrap()).unwrap();
    assert_eq!(read, serde_json::json!({ "image": "sprites/hero.png", "guid": hero.text() }));

    // By its path, where nothing knows its identity.
    let other = world.bevy_world_mut().spawn(Sprite::default()).id().to_bits();
    world.write_choice(other, sprite, "image", r#"{"image":"sprites/hero.png"}"#).unwrap();
    assert_eq!(world.sprite_image(other), world.sprite_image(bits), "one image for one file");

    world.write_choice(bits, sprite, "image", "null").unwrap();
    assert_eq!(world.sprite_image(bits), Some(NO_ASSET));
    assert_eq!(image(&world).as_deref(), Some("null"));

    for refused in [r#"{"shape":"Star"}"#, "{}", "42", "not json"] {
        assert!(
            matches!(
                world.write_choice(bits, sprite, "image", refused),
                Err(crate::AbyssError::InvalidChoice(_))
            ),
            "{refused}"
        );
    }

    // Not through reflection, which cannot find a file.
    let id = bevy_ecs::component::ComponentId::new(sprite as usize);
    assert!(matches!(
        crate::choice::write(world.bevy_world_mut(), entity, id, "image", "null"),
        Err(crate::AbyssError::ChoiceNotFound(_))
    ));
    let probe = world.bevy_world_mut().spawn(Sprite::default()).id();
    assert_eq!(
        crate::choice::difference(world.bevy_world(), entity, probe, id, last),
        crate::choice::Written::Whole
    );

    // An image nobody could find again is not written down.
    let stranger =
        world.bevy_world_mut().resource_mut::<Assets<Image>>().add(Shape::Square.image());
    world.bevy_world_mut().get_mut::<Sprite>(entity).unwrap().image = stranger;
    assert_eq!(image(&world), None);

    let _ = std::fs::remove_dir_all(&root);
}

/// A sprite is drawn at its image's pixels over its Pixels Per Unit - a hundred where nothing says,
/// what its sheet says, and an import made smaller than its source counted as the source - at the
/// size it is given where it is given one, and an engine shape one unit across; Bevy's
/// `custom_size`, which it is drawn by, is the engine's to work out, and a scene leaves it out.
#[test]
fn a_sprite_is_drawn_at_its_pixels_over_its_pixels_per_unit() {
    use bevy_render::render_resource::{Extent3d, TextureDimension, TextureFormat};

    let mut app = App::new();
    crate::render::enable_assets(&mut app, None);
    let square = |side: u32| {
        Image::new_fill(
            Extent3d { width: side, height: side, depth_or_array_layers: 1 },
            TextureDimension::D2,
            &[255, 255, 255, 255],
            TextureFormat::Rgba8Unorm,
            bevy_asset::RenderAssetUsages::default(),
        )
    };

    let world = app.world_mut();
    let [plain, filed, shrunk] =
        [(); 3].map(|()| world.resource_mut::<Assets<Image>>().add(square(128)));
    let unsaid = world.spawn(Sprite::from_image(plain.clone())).id();
    let said = world.spawn(Sprite::from_image(filed)).id();
    let imported = world.spawn(Sprite::from_image(shrunk)).id();
    let given = world
        .spawn((Sprite::from_image(plain), super::SpriteSize { size: Some(Vec2::new(3.0, 2.0)) }))
        .id();

    // 64 pixels a unit; and a source of 512 imported at 128.
    super::sheet::use_sheet(world, "hero.png", Some(r#"{"pixelsPerUnit": 64}"#)).unwrap();
    super::sheet::show(world, said, "hero.png", None);
    super::sheet::use_sheet(world, "big.png", Some(r#"{"size": [512, 512]}"#)).unwrap();
    super::sheet::show(world, imported, "big.png", None);

    let mut registry = AssetRegistry::default();
    let circle = registry.shape_image(world, Shape::Circle).unwrap();
    let shape = world.spawn(Sprite::from_image(registry.image(circle).unwrap())).id();

    app.update();
    let drawn = |app: &App, entity| app.world().get::<Sprite>(entity).unwrap().custom_size.unwrap();
    let near = |a: Vec2, b: Vec2| (a - b).abs().max_element() < 1e-4;
    assert!(near(drawn(&app, unsaid), Vec2::splat(1.28)), "{}", drawn(&app, unsaid));
    assert!(near(drawn(&app, said), Vec2::splat(2.0)), "{}", drawn(&app, said));
    assert!(near(drawn(&app, imported), Vec2::splat(5.12)), "{}", drawn(&app, imported));
    assert_eq!(drawn(&app, given), Vec2::new(3.0, 2.0));
    assert_eq!(drawn(&app, shape), Vec2::ONE);
    assert!(near(super::natural_size(app.world(), said).unwrap(), Vec2::splat(2.0)));

    // Its size taken back: its image's again.
    app.world_mut().entity_mut(given).insert(super::SpriteSize::default());
    app.update();
    assert!(near(drawn(&app, given), Vec2::splat(1.28)), "{}", drawn(&app, given));

    let sprite = app.world().component_id::<Sprite>().unwrap();
    assert_eq!(crate::computed::computed_fields(app.world(), sprite), ["custom_size"]);
}

/// A Sliced or Tiled sprite's material takes its corner scale and stretches in world units, over its
/// image's pixels per unit, while the sprite keeps them as given: a tile of the image's own size, and
/// corners at most theirs. A stretch of none is one; a material is scaled once however often it is
/// looked at, and again as the image's pixels per unit change; a sprite drawn once is left as it is.
#[test]
fn a_sliced_or_tiled_sprites_material_measures_in_world_units() {
    use bevy_ecs::system::RunSystemOnce;
    use bevy_render::render_resource::{Extent3d, TextureDimension, TextureFormat};
    use bevy_sprite::{BorderRect, SliceScaleMode, SpriteImageMode, TextureSlicer};
    use bevy_sprite_render::{MeshMaterial2d, SpriteMeshMaterial};

    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    world.init_resource::<Assets<SpriteMeshMaterial>>();
    world.init_resource::<super::sheet::SpriteSheets>();
    let image = world.resource_mut::<Assets<Image>>().add(Image::new_fill(
        Extent3d { width: 64, height: 64, depth_or_array_layers: 1 },
        TextureDimension::D2,
        &[255, 255, 255, 255],
        TextureFormat::Rgba8Unorm,
        bevy_asset::RenderAssetUsages::default(),
    ));

    let tiled =
        |stretch_value| SpriteImageMode::Tiled { tile_x: true, tile_y: false, stretch_value };
    let sliced = |max_corner_scale, sides, center| {
        SpriteImageMode::Sliced(TextureSlicer {
            border: BorderRect::all(8.0),
            center_scale_mode: SliceScaleMode::Tile { stretch_value: center },
            sides_scale_mode: SliceScaleMode::Tile { stretch_value: sides },
            max_corner_scale,
        })
    };
    let spawn = |world: &mut World, image_mode: SpriteImageMode| {
        let sprite = Sprite { image: image.clone(), image_mode, ..Sprite::default() };
        let material = world
            .resource_mut::<Assets<SpriteMeshMaterial>>()
            .add(SpriteMeshMaterial::from_sprite(sprite.clone()));
        world.spawn((sprite, MeshMaterial2d(material))).id()
    };
    let twice = spawn(&mut world, tiled(2.0));
    let unsaid = spawn(&mut world, tiled(0.0));
    let corners = spawn(&mut world, sliced(1.0, 0.5, 3.0));
    let once = spawn(&mut world, SpriteImageMode::Auto);

    let drawn = |world: &mut World, entity| {
        let handle = world.get::<MeshMaterial2d<SpriteMeshMaterial>>(entity).unwrap().0.clone();
        world.resource::<Assets<SpriteMeshMaterial>>().get(&handle).unwrap().image_mode.clone()
    };
    for _ in 0..2 {
        world.run_system_once(super::scale_slices).unwrap();
    }
    assert_eq!(
        drawn(&mut world, twice),
        tiled(0.02),
        "a hundred pixels a unit, where nothing says"
    );
    assert_eq!(drawn(&mut world, unsaid), tiled(0.01));
    assert_eq!(drawn(&mut world, corners), sliced(0.01, 0.005, 0.03));
    assert_eq!(drawn(&mut world, once), SpriteImageMode::Auto);
    assert_eq!(
        world.get::<Sprite>(twice).unwrap().image_mode,
        tiled(2.0),
        "the sprite keeps its own"
    );

    world.resource_mut::<super::sheet::SpriteSheets>().name_made(image.id(), 50.0);
    world.run_system_once(super::scale_slices).unwrap();
    assert_eq!(drawn(&mut world, twice), tiled(0.04));
    assert_eq!(drawn(&mut world, corners), sliced(0.02, 0.01, 0.06));
}
