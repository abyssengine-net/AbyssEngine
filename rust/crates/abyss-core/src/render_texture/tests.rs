//! Render textures: their files, their pictures, and the cameras drawing into them.

use std::path::PathBuf;

use bevy_asset::AssetEvent;
use bevy_camera::{Camera, Camera3d, RenderTarget};
use bevy_ecs::message::Messages;
use bevy_pbr::StandardMaterial;
use bevy_render::render_resource::TextureFormat;
use bevy_ui::{Node, UiTargetCamera};

use super::*;
use crate::asset::index::{AssetIndex, FileId};
use crate::world::{AbyssWorld, WorldSetup};

const MONITOR: &str = "textures/monitor.rtex";
const MONITOR_ID: &str = "3f1c8a7e5b2d4c6f9a0b1c2d3e4f5a6b";

/// A world reading a folder of its own holding `monitor.rtex` as `text`, which the asset index
/// knows by [`MONITOR_ID`].
fn project(name: &str, text: &str) -> (AbyssWorld, PathBuf) {
    let root =
        std::env::temp_dir().join(format!("abyss-render-texture-{}-{name}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    let file = root.join(MONITOR);
    std::fs::create_dir_all(file.parent().unwrap()).unwrap();
    std::fs::write(&file, text).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    let mut index = AssetIndex::default();
    index.insert(FileId::parse(MONITOR_ID).unwrap(), MONITOR);
    world.use_asset_index(index);
    world.update_bevy().unwrap();
    (world, root)
}

/// The halves a Target Texture holds of a file's identity: what `crate::audio::file_of` reads back.
fn halves(file: FileId) -> [u64; 2] {
    let id = file.0;
    let mut held = id;
    held[..4].copy_from_slice(&[id[3], id[2], id[1], id[0]]);
    held[4..6].copy_from_slice(&[id[5], id[4]]);
    held[6..8].copy_from_slice(&[id[7], id[6]]);
    [
        u64::from_le_bytes(held[..8].try_into().unwrap()),
        u64::from_le_bytes(held[8..].try_into().unwrap()),
    ]
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

/// The picture an image id names: its size and format.
fn made(world: &AbyssWorld, id: u64) -> (UVec2, TextureFormat) {
    let handle = world.assets().image(id).unwrap();
    let image = world.bevy_world().resource::<Assets<Image>>().get(&handle).unwrap();
    (image.size(), image.texture_descriptor.format)
}

/// What the camera draws into: the picture's handle, or none for the screen.
fn drawn_into(world: &AbyssWorld, camera: Entity) -> Option<Handle<Image>> {
    match world.bevy_world().get::<RenderTarget>(camera) {
        Some(RenderTarget::Image(target)) => Some(target.handle.clone()),
        _ => None,
    }
}

/// A file says its size so many pixels, or a share of the screen, rounded and never nothing or
/// past the largest; what it leaves out is as a new one is.
#[test]
fn a_render_textures_file_says_its_size() {
    let fixed = RenderTextureFile::parse(
        "a.rtex",
        r#"{ "abyssRenderTexture": 1, "width": 320, "height": 200 }"#,
    )
    .unwrap();
    assert_eq!(
        (fixed.size, fixed.hdr, fixed.filter),
        (RenderTextureSize::Fixed, false, RenderTextureFilter::Linear)
    );
    assert_eq!(fixed.size_on(UVec2::new(1920, 1080)), UVec2::new(320, 200));

    let half = RenderTextureFile {
        size: RenderTextureSize::Screen,
        scale: 0.5,
        ..RenderTextureFile::default()
    };
    assert_eq!(half.size_on(UVec2::new(1921, 1080)), UVec2::new(961, 540));
    let none = RenderTextureFile { scale: 0.0, ..half };
    assert_eq!(none.size_on(UVec2::new(800, 600)), UVec2::ONE, "a pixel at least");
    let huge = RenderTextureFile { width: 100_000, ..fixed };
    assert_eq!(huge.size_on(UVec2::ONE), UVec2::new(LARGEST, 200));

    let read = RenderTextureFile::parse(
        "b.rtex",
        r#"{ "size": "screen", "hdr": true, "filter": "nearest" }"#,
    )
    .unwrap();
    assert_eq!(
        (read.size, read.hdr, read.filter, read.scale),
        (RenderTextureSize::Screen, true, RenderTextureFilter::Nearest, 1.0)
    );
    assert!(RenderTextureFile::parse("c.rtex", "not json").is_err());
    assert!(is_render_texture("ui/Monitor.RTEX") && !is_render_texture("ui/monitor.png"));
}

/// A render texture's path loads as a picture of the size its file says, made to be drawn into,
/// once for every load of it; read again, it is made again in place as the file now says.
#[test]
fn a_render_texture_loads_as_a_picture_and_is_read_again() {
    let (mut world, folder) =
        project("load", r#"{ "abyssRenderTexture": 1, "width": 256, "height": 128 }"#);
    let id = world.load_image(MONITOR).unwrap();
    assert_eq!(world.load_image(MONITOR).unwrap(), id, "one picture");
    assert_eq!(made(&world, id), (UVec2::new(256, 128), TextureFormat::Rgba8UnormSrgb));
    let handle = world.assets().image(id).unwrap();
    let usage = world
        .bevy_world()
        .resource::<Assets<Image>>()
        .get(&handle)
        .unwrap()
        .texture_descriptor
        .usage;
    assert!(usage.contains(TextureUsages::RENDER_ATTACHMENT | TextureUsages::TEXTURE_BINDING));

    std::fs::write(
        folder.join(MONITOR),
        r#"{ "abyssRenderTexture": 1, "width": 64, "height": 64, "hdr": true }"#,
    )
    .unwrap();
    world.reload_render_texture(MONITOR).unwrap();
    assert_eq!(made(&world, id), (UVec2::new(64, 64), TextureFormat::Rgba16Float));
    assert!(world.reload_render_texture("textures/monitor.png").is_err());
    let _ = std::fs::remove_dir_all(folder);
}

/// A camera whose Target Texture names a render texture draws into its picture once it is read, and
/// into the screen again once it names none; one naming no file draws nothing new.
#[test]
fn a_camera_draws_into_its_target_texture() {
    let (mut world, folder) = project("camera", r#"{ "abyssRenderTexture": 1 }"#);
    let file = halves(FileId::parse(MONITOR_ID).unwrap());
    let camera = world
        .bevy_world_mut()
        .spawn((Camera3d::default(), TargetTexture { texture: file, ..TargetTexture::default() }))
        .id();
    for _ in 0..3 {
        frame(&mut world);
    }
    let id = world.load_image(MONITOR).unwrap();
    assert_eq!(drawn_into(&world, camera), Some(world.assets().image(id).unwrap()));

    world.bevy_world_mut().entity_mut(camera).insert(TargetTexture::default());
    for _ in 0..2 {
        frame(&mut world);
    }
    assert_eq!(drawn_into(&world, camera), None, "the screen again");
    assert!(world.bevy_world().get::<DrawsInto>(camera).is_none());

    let nowhere = world
        .bevy_world_mut()
        .spawn((Camera3d::default(), TargetTexture { texture: [7, 7], ..TargetTexture::default() }))
        .id();
    for _ in 0..3 {
        frame(&mut world);
    }
    assert_eq!(drawn_into(&world, nowhere), None);
    let _ = std::fs::remove_dir_all(folder);
}

/// A picture sized by the screen is made for a screen of [`UNKNOWN_SCREEN`] until the window's size
/// is known, then for the window, and again as it changes.
#[test]
fn a_render_texture_sized_by_the_screen_follows_it() {
    let (mut world, folder) =
        project("screen", r#"{ "abyssRenderTexture": 1, "size": "screen", "scale": 0.5 }"#);
    let id = world.load_image(MONITOR).unwrap();
    assert_eq!(made(&world, id).0, UNKNOWN_SCREEN / 2);

    let mut window = Window::default();
    window.resolution.set_physical_resolution(800, 600);
    let shown = world.bevy_world_mut().spawn((window, PrimaryWindow)).id();
    frame(&mut world);
    assert_eq!(made(&world, id).0, UVec2::new(400, 300));

    world
        .bevy_world_mut()
        .get_mut::<Window>(shown)
        .unwrap()
        .resolution
        .set_physical_resolution(1000, 500);
    frame(&mut world);
    assert_eq!(made(&world, id).0, UVec2::new(500, 250));
    let _ = std::fs::remove_dir_all(folder);
}

/// A game's code points a camera at a render texture it made, over the camera's Target Texture, and
/// at the screen again; an image that is no render texture, and an entity that is no camera, are
/// refused.
#[test]
fn code_points_a_camera_at_a_render_texture() {
    let (mut world, folder) = project("code", r#"{ "abyssRenderTexture": 1 }"#);
    let file = halves(FileId::parse(MONITOR_ID).unwrap());
    let camera = world
        .bevy_world_mut()
        .spawn((Camera3d::default(), TargetTexture { texture: file, ..TargetTexture::default() }))
        .id();
    let made_by_code = world.create_render_texture(320, 180, true, false).unwrap();
    assert_eq!(made(&world, made_by_code), (UVec2::new(320, 180), TextureFormat::Rgba16Float));

    world.set_camera_texture(camera.to_bits(), Some(made_by_code), true).unwrap();
    for _ in 0..3 {
        frame(&mut world);
    }
    assert_eq!(drawn_into(&world, camera), Some(world.assets().image(made_by_code).unwrap()));
    assert!(
        world.bevy_world().get::<TargetTexture>(camera).is_none(),
        "the code's over the file's"
    );

    world.set_camera_texture(camera.to_bits(), None, true).unwrap();
    frame(&mut world);
    assert_eq!(drawn_into(&world, camera), None);

    let pixels = world.create_image(1, 1, &[0, 0, 0, 255], crate::asset::ImageColor::Srgb).unwrap();
    assert!(world.set_camera_texture(camera.to_bits(), Some(pixels), true).is_err());
    let nobody = world.bevy_world_mut().spawn_empty().id();
    assert!(world.set_camera_texture(nobody.to_bits(), Some(made_by_code), true).is_err());
    assert!(world.create_render_texture(0, 10, false, false).is_err());
    let _ = std::fs::remove_dir_all(folder);
}

/// A document that names no camera is drawn by the game's last camera that draws the screen, not one
/// drawing into a render texture after it, or waiting for one; one on that camera itself is drawn
/// into its picture.
#[test]
fn a_document_is_drawn_by_a_screens_camera_not_a_textures() {
    let (mut world, folder) = project("document", r#"{ "abyssRenderTexture": 1 }"#);
    let made_by_code = world.create_render_texture(64, 64, false, false).unwrap();
    let bevy = world.bevy_world_mut();
    let screen = bevy.spawn(Camera3d::default()).id();
    let monitor = bevy.spawn((Camera3d::default(), Camera { order: 5, ..Camera::default() })).id();
    // The last of all, but waiting for a picture that is never made.
    bevy.spawn((
        Camera3d::default(),
        Camera { order: 9, ..Camera::default() },
        TargetTexture { texture: [7, 7], ..TargetTexture::default() },
    ));
    world.set_camera_texture(monitor.to_bits(), Some(made_by_code), true).unwrap();

    let bevy = world.bevy_world_mut();
    let menu = bevy.spawn(Node::default()).id();
    let owner = bevy.spawn(crate::ui::UiDocument { document: [1, 1], ..Default::default() }).id();
    crate::ui::show(bevy, menu, owner).unwrap();
    let screen_of_monitor = bevy.spawn(Node::default()).id();
    bevy.entity_mut(monitor)
        .insert(crate::ui::UiDocument { document: [2, 2], ..Default::default() });
    crate::ui::show(bevy, screen_of_monitor, monitor).unwrap();
    for _ in 0..3 {
        frame(&mut world);
    }
    let drawn_by =
        |entity: Entity| world.bevy_world().get::<UiTargetCamera>(entity).map(|target| target.0);
    assert_eq!(drawn_by(menu), Some(screen));
    assert_eq!(drawn_by(screen_of_monitor), Some(monitor));
    let _ = std::fs::remove_dir_all(folder);
}

/// When a camera drawing into a picture draws, as the render world reads it.
fn when(world: &AbyssWorld, camera: Entity) -> Option<DrawWhen> {
    world.bevy_world().get::<DrawWhen>(camera).copied()
}

/// The changes to standard materials said in a frame, said ones forgotten first: Bevy moves its
/// messages on only after a fixed step, so the frame before's may still be there.
fn material_changes_in(world: &mut AbyssWorld) -> Vec<AssetEvent<StandardMaterial>> {
    world.bevy_world_mut().resource_mut::<Messages<AssetEvent<StandardMaterial>>>().clear();
    frame(world);
    world
        .bevy_world()
        .resource::<Messages<AssetEvent<StandardMaterial>>>()
        .iter_current_update_messages()
        .copied()
        .collect()
}

/// A camera drawing only when asked is given a new ask when it is given its picture, when the
/// picture is made again and when code asks, and keeps its ask between; one drawing at every frame
/// is never asked, and code asking it changes nothing. Until its picture is read, a camera naming
/// one draws nothing.
#[test]
fn a_camera_drawing_when_asked_is_asked_again_as_its_picture_changes() {
    let (mut world, folder) = project("asked", r#"{ "abyssRenderTexture": 1 }"#);
    let file = halves(FileId::parse(MONITOR_ID).unwrap());
    let camera = world
        .bevy_world_mut()
        .spawn((Camera3d::default(), TargetTexture { texture: file, every_frame: false }))
        .id();
    frame(&mut world);
    assert_eq!(when(&world, camera), Some(DrawWhen::Never), "its picture not read yet");
    frame(&mut world);
    let Some(DrawWhen::Asked(first)) = when(&world, camera) else {
        panic!("asked once its picture is read, not {:?}", when(&world, camera));
    };
    frame(&mut world);
    assert_eq!(when(&world, camera), Some(DrawWhen::Asked(first)), "until something changes");

    world.reload_render_texture(MONITOR).unwrap();
    frame(&mut world);
    let Some(DrawWhen::Asked(remade)) = when(&world, camera) else {
        panic!("asked as its picture is made again");
    };
    assert_ne!(remade, first);

    world.redraw_camera(camera.to_bits()).unwrap();
    let Some(DrawWhen::Asked(again)) = when(&world, camera) else {
        panic!("asked by code");
    };
    assert_ne!(again, remade);
    frame(&mut world);
    assert_eq!(when(&world, camera), Some(DrawWhen::Asked(again)));

    world.bevy_world_mut().get_mut::<TargetTexture>(camera).unwrap().every_frame = true;
    frame(&mut world);
    assert_eq!(when(&world, camera), Some(DrawWhen::EveryFrame));
    world.redraw_camera(camera.to_bits()).unwrap();
    assert_eq!(when(&world, camera), Some(DrawWhen::EveryFrame), "asking changes nothing");

    world.bevy_world_mut().entity_mut(camera).insert(TargetTexture::default());
    frame(&mut world);
    assert_eq!(when(&world, camera), None, "the screen's again");

    let made_by_code = world.create_render_texture(32, 32, false, false).unwrap();
    world.set_camera_texture(camera.to_bits(), Some(made_by_code), false).unwrap();
    frame(&mut world);
    assert!(matches!(when(&world, camera), Some(DrawWhen::Asked(_))), "as the code says");
    let nobody = world.bevy_world_mut().spawn_empty().id();
    assert!(world.redraw_camera(nobody.to_bits()).is_err());
    let _ = std::fs::remove_dir_all(folder);
}

/// A camera drawing only when asked is asked again as an editor plays the game and as it stops it,
/// paused or not, so it draws what the game starts with and then the scene put back, as a game on
/// its own draws as its scene loads; pausing and going on ask nothing.
#[test]
fn a_camera_drawing_when_asked_is_asked_again_at_play_and_at_stop() {
    use crate::game::GameMode;

    let asked = |world: &AbyssWorld, camera: Entity| match when(world, camera) {
        Some(DrawWhen::Asked(ask)) => ask,
        other => panic!("drawing when asked, not {other:?}"),
    };
    let (mut world, folder) = project("played", r#"{ "abyssRenderTexture": 1 }"#);
    world.set_game_mode(GameMode::Editing).unwrap();
    let file = halves(FileId::parse(MONITOR_ID).unwrap());
    let camera = world
        .bevy_world_mut()
        .spawn((Camera3d::default(), TargetTexture { texture: file, every_frame: false }))
        .id();
    frame(&mut world);
    frame(&mut world);
    let editing = asked(&world, camera);

    world.set_game_mode(GameMode::Playing).unwrap();
    frame(&mut world);
    let playing = asked(&world, camera);
    assert_ne!(playing, editing, "asked as it plays");

    for mode in [GameMode::Paused, GameMode::Playing, GameMode::Paused] {
        world.set_game_mode(mode).unwrap();
        frame(&mut world);
        assert_eq!(asked(&world, camera), playing, "{mode:?} asks nothing");
    }

    world.set_game_mode(GameMode::Editing).unwrap();
    frame(&mut world);
    let stopped = asked(&world, camera);
    assert_ne!(stopped, playing, "asked as it stops");
    frame(&mut world);
    assert_eq!(asked(&world, camera), stopped, "and not again until it plays");
    let _ = std::fs::remove_dir_all(folder);
}

/// A render texture with mipmaps is a picture with every level, 16 bits a channel, that its camera
/// draws into by way of a twin of one level, which the render world fills the picture from; read
/// again without mipmaps, the camera draws into the picture itself.
#[test]
fn a_render_texture_with_mipmaps_is_drawn_into_by_way_of_its_twin() {
    let (mut world, folder) = project(
        "mipmaps",
        r#"{ "abyssRenderTexture": 1, "width": 256, "height": 64, "mipmaps": true }"#,
    );
    let file = halves(FileId::parse(MONITOR_ID).unwrap());
    let camera = world
        .bevy_world_mut()
        .spawn((Camera3d::default(), TargetTexture { texture: file, ..TargetTexture::default() }))
        .id();
    for _ in 0..3 {
        frame(&mut world);
    }
    let id = world.load_image(MONITOR).unwrap();
    let picture = world.assets().image(id).unwrap();
    let images = world.bevy_world().resource::<Assets<Image>>();
    let made = images.get(&picture).unwrap();
    assert_eq!(
        (made.size(), made.texture_descriptor.format, made.texture_descriptor.mip_level_count),
        (UVec2::new(256, 64), TextureFormat::Rgba16Float, 9),
        "256 down to 1 across"
    );
    let usage = made.texture_descriptor.usage;
    assert!(usage.contains(TextureUsages::STORAGE_BINDING | TextureUsages::COPY_DST));
    assert!(usage.contains(TextureUsages::RENDER_ATTACHMENT), "a video draws into its first level");

    let twin = drawn_into(&world, camera).unwrap();
    assert_ne!(twin, picture);
    let drawn = images.get(&twin).unwrap();
    assert_eq!((drawn.size(), drawn.texture_descriptor.mip_level_count), (UVec2::new(256, 64), 1));
    let mipmapped = world.bevy_world().get::<Mipmapped>(camera).unwrap();
    assert_eq!((&mipmapped.drawn, &mipmapped.picture), (&twin, &picture));

    std::fs::write(
        folder.join(MONITOR),
        r#"{ "abyssRenderTexture": 1, "width": 256, "height": 64 }"#,
    )
    .unwrap();
    world.reload_render_texture(MONITOR).unwrap();
    frame(&mut world);
    assert_eq!(drawn_into(&world, camera), Some(picture));
    assert!(world.bevy_world().get::<Mipmapped>(camera).is_none());
    let _ = std::fs::remove_dir_all(folder);
}

/// A picture made again, as its file is read again or the screen it is sized by changes, is a new
/// texture, so each material showing it is bound to it again rather than keeping the old one.
#[test]
fn a_material_showing_a_picture_is_bound_again_as_it_is_made_again() {
    let (mut world, folder) =
        project("rebind", r#"{ "abyssRenderTexture": 1, "size": "screen", "scale": 0.5 }"#);
    let id = world.load_image(MONITOR).unwrap();
    let picture = world.assets().image(id).unwrap();
    let material = world
        .bevy_world_mut()
        .resource_mut::<Assets<StandardMaterial>>()
        .add(StandardMaterial { base_color_texture: Some(picture), ..StandardMaterial::default() });
    frame(&mut world);
    assert_eq!(material_changes_in(&mut world), [], "nothing made again");

    let mut window = Window::default();
    window.resolution.set_physical_resolution(800, 600);
    world.bevy_world_mut().spawn((window, PrimaryWindow));
    assert_eq!(material_changes_in(&mut world), [AssetEvent::Modified { id: material.id() }]);

    world.reload_render_texture(MONITOR).unwrap();
    assert_eq!(material_changes_in(&mut world), [AssetEvent::Modified { id: material.id() }]);
    let _ = std::fs::remove_dir_all(folder);
}
