//! A localized image, sound and font: its default until C# says otherwise, then the file it is told
//! to show, in place, under the id it has.

use std::path::{Path, PathBuf};
use std::time::Duration;

use bevy_asset::{AssetEvent, AssetServer, Assets, Handle};
use bevy_ecs::message::Messages;
use bevy_image::Image;
use bevy_text::{Font, FontCx};

use super::localized::{default_in, is_localized};
use crate::asset::{AssetState, MaterialSpec};
use crate::error::AbyssError;
use crate::import::{ImportCompression, ImportSettings};
use crate::surface::SurfaceMaterial;
use crate::world::{AbyssWorld, WorldSetup};

const FLAG: &str =
    r#"{ "abyssLocalized": 1, "default": "ui/flag.png", "languages": { "ru": "ui/flag-ru.png" } }"#;

/// A project's assets for one test: `ui/flag.png` 4 by 4, `ui/flag-ru.png` 8 by 8, and
/// `ui/flag.localized` naming the first as its default.
fn project(name: &str) -> (AbyssWorld, PathBuf) {
    let root = std::env::temp_dir().join(format!("abyss-localized-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    let assets = root.join("assets");
    png(&assets.join("ui/flag.png"), 4);
    png(&assets.join("ui/flag-ru.png"), 8);
    std::fs::write(assets.join("ui/flag.localized"), FLAG).unwrap();
    let world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    (world, root)
}

/// A PNG `size` by `size`, red.
fn png(path: &Path, size: u32) {
    std::fs::create_dir_all(path.parent().unwrap()).unwrap();
    image::RgbaImage::from_pixel(size, size, image::Rgba([255, 0, 0, 255])).save(path).unwrap();
}

/// Imports the project's image at `path` into the cache and tells the world.
fn imported(world: &mut AbyssWorld, root: &Path, path: &str) {
    let settings = ImportSettings {
        compression: ImportCompression::Uncompressed as u32,
        ..Default::default()
    };
    let artifact = root.join("cache").join(path.replace('/', "_") + ".ktx2");
    std::fs::create_dir_all(artifact.parent().unwrap()).unwrap();
    crate::texture::import(&root.join("assets").join(path), &settings, &artifact).unwrap();
    world.use_imported(path, &artifact, settings).unwrap();
}

/// How wide the image `id` is now; 0 while nothing is in it.
fn width(world: &AbyssWorld, id: u64) -> u32 {
    let handle = world.assets().image(id).unwrap();
    world.bevy_world().resource::<Assets<Image>>().get(&handle).map_or(0, Image::width)
}

/// Runs frames and ticks until `done`, or long enough that it never will.
fn until(world: &mut AbyssWorld, done: impl Fn(&mut AbyssWorld) -> bool) {
    let deadline = std::time::Instant::now() + Duration::from_secs(10);
    while std::time::Instant::now() < deadline && !done(world) {
        world.update_bevy().unwrap();
        world.tick();
        std::thread::sleep(Duration::from_millis(2));
    }
    assert!(done(world), "it never happened");
}

/// A localized asset's extension is what makes it one, in either case.
#[test]
fn a_localized_asset_is_known_by_its_extension() {
    assert!(is_localized("ui/flag.localized"));
    assert!(is_localized("ui/Flag.LOCALIZED"));
    assert!(!is_localized("ui/flag.png"));
    assert!(!is_localized("ui/localized"));
}

/// Its default is what its file names, a path inside the assets that is not another localized asset.
#[test]
fn a_localized_assets_default_is_read_from_its_file() {
    assert_eq!(default_in("ui/flag.localized", FLAG).unwrap(), "ui/flag.png");
    for (text, said) in [
        ("not json", "is not JSON"),
        (r#"{ "languages": {} }"#, "names no default"),
        (r#"{ "default": "" }"#, "names no default"),
        (r#"{ "default": "ui/other.localized" }"#, "another localized asset"),
    ] {
        let Err(AbyssError::InvalidAssetPath(why)) = default_in("ui/flag.localized", text) else {
            panic!("{text} refused");
        };
        assert!(why.contains(said), "{text}: {why}");
    }
    assert!(default_in("ui/flag.localized", r#"{ "default": "../out.png" }"#).is_err());
}

/// Loaded with its files imported, a localized image is its default at once, under a path of its
/// own; told another file, the same id shows it, and told nothing, its default again.
#[test]
fn a_localized_image_shows_the_file_it_is_told_in_place() {
    let (mut world, root) = project("image");
    imported(&mut world, &root, "ui/flag.png");
    imported(&mut world, &root, "ui/flag-ru.png");

    let id = world.load_image("ui/flag.localized").unwrap();
    assert_eq!(world.asset_state(id).unwrap(), AssetState::Loaded, "at once");
    assert_eq!(world.asset_path(id).unwrap(), "ui/flag.localized");
    assert_eq!(width(&world, id), 4, "its default");
    let flag = world.load_image("ui/flag.png").unwrap();
    assert_ne!(flag, id, "the default is an image of its own");

    world.use_localized("ui/flag.localized", Some("ui/flag-ru.png")).unwrap();
    assert_eq!(width(&world, id), 8);
    assert_eq!(world.load_image("ui/flag.localized").unwrap(), id, "one path, one image");
    assert_eq!(width(&world, flag), 4, "the default as it was");

    // Told another file after, it shows that one, the default named too.
    world.use_localized("ui/flag.localized", Some("ui/flag.png")).unwrap();
    assert_eq!(width(&world, id), 4);
    world.use_localized("ui/flag.localized", Some("ui/flag-ru.png")).unwrap();
    assert_eq!(width(&world, id), 8);

    world.use_localized("ui/flag.localized", None).unwrap();
    assert_eq!(width(&world, id), 4);
    let _ = std::fs::remove_dir_all(root);
}

/// One told its file before it is loaded is loaded showing it.
#[test]
fn a_localized_image_told_before_it_is_loaded_shows_its_file() {
    let (mut world, root) = project("told-first");
    imported(&mut world, &root, "ui/flag-ru.png");
    world.use_localized("ui/flag.localized", Some("ui/flag-ru.png")).unwrap();

    let id = world.load_image("ui/flag.localized").unwrap();
    assert_eq!(width(&world, id), 8);
    let _ = std::fs::remove_dir_all(root);
}

/// Shown from its source, the file is read by Bevy's loader and copied in once it is; imported
/// after, the import is shown at once.
#[test]
fn a_localized_image_read_from_its_source_is_copied_in() {
    let (mut world, root) = project("source");
    let id = world.load_image("ui/flag.localized").unwrap();
    assert_eq!(world.asset_state(id).unwrap(), AssetState::Loading);
    until(&mut world, |world| width(world, id) == 4);
    assert_eq!(world.asset_state(id).unwrap(), AssetState::Loaded);

    world.use_localized("ui/flag.localized", Some("ui/flag-ru.png")).unwrap();
    assert_eq!(width(&world, id), 4, "what it showed, until the file is read");
    until(&mut world, |world| width(world, id) == 8);

    // The default imported changes nothing shown, as it is not shown; the file shown imported is.
    let png = root.join("assets/ui/flag-ru.png");
    image::RgbaImage::from_pixel(16, 16, image::Rgba([0, 0, 255, 255])).save(&png).unwrap();
    imported(&mut world, &root, "ui/flag.png");
    assert_eq!(width(&world, id), 8);
    imported(&mut world, &root, "ui/flag-ru.png");
    assert_eq!(width(&world, id), 16, "its import, at once");
    let _ = std::fs::remove_dir_all(root);
}

/// A material drawn with a localized image is marked changed as the image shows another file, so it
/// binds the texture it is now.
#[test]
fn a_material_with_a_localized_image_is_bound_again_as_it_changes() {
    let (mut world, root) = project("material");
    imported(&mut world, &root, "ui/flag.png");
    imported(&mut world, &root, "ui/flag-ru.png");
    let id = world.load_image("ui/flag.localized").unwrap();
    let material = world
        .create_material(&MaterialSpec { base_color_texture: id, ..MaterialSpec::default() })
        .unwrap();
    let handle = world.assets().material(material).unwrap();
    world.update_bevy().unwrap();
    world.bevy_world_mut().resource_mut::<Messages<AssetEvent<SurfaceMaterial>>>().clear();

    world.use_localized("ui/flag.localized", Some("ui/flag-ru.png")).unwrap();
    world.update_bevy().unwrap();
    let changed = world
        .bevy_world()
        .resource::<Messages<AssetEvent<SurfaceMaterial>>>()
        .iter_current_update_messages()
        .any(|event| *event == AssetEvent::Modified { id: handle.id() });
    assert!(changed, "the material marked changed");
    let _ = std::fs::remove_dir_all(root);
}

/// What is not a localized asset, or names one as what it shows, is refused.
#[test]
fn only_a_localized_asset_is_told_a_file() {
    let (mut world, root) = project("refused");
    let Err(AbyssError::InvalidAssetPath(why)) =
        world.use_localized("ui/flag.png", Some("ui/flag-ru.png"))
    else {
        panic!("a picture is not localized");
    };
    assert!(why.contains("not a localized asset"), "{why}");
    let Err(AbyssError::InvalidAssetPath(why)) =
        world.use_localized("ui/flag.localized", Some("ui/other.localized"))
    else {
        panic!("one cannot show another");
    };
    assert!(why.contains("localized asset itself"), "{why}");
    assert!(world.use_localized("ui/flag.localized", Some("../out.png")).is_err());
    let _ = std::fs::remove_dir_all(root);
}

/// A WAV of `seconds` of silence, one channel of 16 bits at 8,000 a second.
fn wav(seconds: f32) -> Vec<u8> {
    let rate = 8_000_u32;
    #[allow(clippy::cast_possible_truncation, clippy::cast_sign_loss)]
    let data = (seconds * rate as f32) as u32 * 2;
    let mut bytes = Vec::new();
    bytes.extend_from_slice(b"RIFF");
    bytes.extend_from_slice(&(36 + data).to_le_bytes());
    bytes.extend_from_slice(b"WAVEfmt ");
    bytes.extend_from_slice(&16_u32.to_le_bytes());
    bytes.extend_from_slice(&1_u16.to_le_bytes());
    bytes.extend_from_slice(&1_u16.to_le_bytes());
    bytes.extend_from_slice(&rate.to_le_bytes());
    bytes.extend_from_slice(&(rate * 2).to_le_bytes());
    bytes.extend_from_slice(&2_u16.to_le_bytes());
    bytes.extend_from_slice(&16_u16.to_le_bytes());
    bytes.extend_from_slice(b"data");
    bytes.extend_from_slice(&data.to_le_bytes());
    bytes.resize(bytes.len() + data as usize, 0);
    bytes
}

/// How long the clip `id` plays, once it has landed.
fn length(world: &mut AbyssWorld, id: u64) -> Option<f64> {
    world.audio_info(id).unwrap().map(|(seconds, _)| seconds)
}

/// A localized clip is heard as its default, and read again into its clip as it is told another
/// file; read again too as that file's import changes.
#[test]
fn a_localized_clip_is_read_again_as_it_is_told_a_file() {
    let root = std::env::temp_dir().join("abyss-localized-clip");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("voices")).unwrap();
    std::fs::write(root.join("voices/intro.wav"), wav(0.5)).unwrap();
    std::fs::write(root.join("voices/intro-ru.wav"), wav(2.0)).unwrap();
    std::fs::write(
        root.join("voices/intro.localized"),
        r#"{ "default": "voices/intro.wav", "languages": { "ru": "voices/intro-ru.wav" } }"#,
    )
    .unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();

    let id = world.load_audio("voices/intro.localized").unwrap();
    until(&mut world, |world| {
        length(world, id).is_some_and(|seconds| (seconds - 0.5).abs() < 0.01)
    });

    world.use_localized("voices/intro.localized", Some("voices/intro-ru.wav")).unwrap();
    until(&mut world, |world| {
        length(world, id).is_some_and(|seconds| (seconds - 2.0).abs() < 0.01)
    });
    assert_eq!(world.load_audio("voices/intro.localized").unwrap(), id);

    // Its import read in its place, as the editor says it has one.
    std::fs::write(root.join("intro-ru.import.wav"), wav(3.0)).unwrap();
    world
        .use_imported_audio("voices/intro-ru.wav", Some(&root.join("intro-ru.import.wav")))
        .unwrap();
    until(&mut world, |world| {
        length(world, id).is_some_and(|seconds| (seconds - 3.0).abs() < 0.01)
    });
    let _ = std::fs::remove_dir_all(root);
}

/// Whether bevy_text knows a family of fonts whose name has `name` in it.
fn known_family(world: &mut AbyssWorld, name: &str) -> bool {
    let mut fonts = world.bevy_world_mut().resource_mut::<FontCx>();
    fonts.collection.family_names().any(|family| family.contains(name))
}

/// A localized font is read through the asset server as its default, and again as it is told
/// another file: bevy_text reads it as it is now, and the font of its own it read it by is gone.
#[test]
fn a_localized_font_is_read_again_and_registered_as_it_is_told_a_file() {
    let root = std::env::temp_dir().join("abyss-localized-font");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("fonts")).unwrap();
    let fonts = Path::new(env!("CARGO_MANIFEST_DIR")).join("../../../assets/fonts");
    let roboto = std::fs::read(fonts.join("Roboto/Roboto-VariableFont_wdth,wght.ttf")).unwrap();
    let phosphor = std::fs::read(fonts.join("Phosphor/Phosphor-Fill.ttf")).unwrap();
    std::fs::write(root.join("fonts/Roboto.ttf"), &roboto).unwrap();
    std::fs::write(root.join("fonts/Phosphor.ttf"), &phosphor).unwrap();
    std::fs::write(root.join("fonts/Body.localized"), r#"{ "default": "fonts/Roboto.ttf" }"#)
        .unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();

    let font: Handle<Font> =
        world.bevy_world().resource::<AssetServer>().load("fonts/Body.localized");
    let data = |world: &mut AbyssWorld| {
        world.bevy_world().resource::<Assets<Font>>().get(&font).map(|font| font.data.len())
    };
    until(&mut world, |world| data(world) == Some(roboto.len()));
    assert!(!known_family(&mut world, "Phosphor"));
    let count = world.bevy_world().resource::<Assets<Font>>().len();

    world.use_localized("fonts/Body.localized", Some("fonts/Phosphor.ttf")).unwrap();
    until(&mut world, |world| data(world) == Some(phosphor.len()));
    until(&mut world, |world| known_family(world, "Phosphor"));
    until(&mut world, |world| world.bevy_world().resource::<Assets<Font>>().len() == count);
    let _ = std::fs::remove_dir_all(root);
}

/// A built game reads a localized image's file and the files it shows out of its pack, with no
/// file in its folder: its default before C# says, and the file it says after.
#[test]
fn a_localized_image_is_read_out_of_a_pack() {
    use crate::asset::index::FileId;
    use crate::pack::{EntryKind, PackWriter, image_entry};

    let (_, built) = project("built");
    let settings = ImportSettings {
        compression: ImportCompression::Uncompressed as u32,
        ..Default::default()
    };
    let pack = built.join("game.abypack");
    let mut writer = PackWriter::create(&pack, crate::pack::Codec::Lz4).unwrap();
    for (at, path) in [(1u8, "ui/flag.png"), (2, "ui/flag-ru.png")] {
        let artifact = built.join(format!("{at}.ktx2"));
        crate::texture::import(&built.join("assets").join(path), &settings, &artifact).unwrap();
        let ktx2 = std::fs::read(&artifact).unwrap();
        writer
            .add(
                FileId([at; 16]),
                0,
                EntryKind::Image,
                path,
                &image_entry(settings, &ktx2).unwrap(),
                &[],
            )
            .unwrap();
    }
    writer
        .add(FileId([3; 16]), 0, EntryKind::Localized, "ui/flag.localized", FLAG.as_bytes(), &[])
        .unwrap();
    writer.finish().unwrap();

    let root = std::env::temp_dir().join("abyss-localized-built-empty");
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    world.mount_pack(&pack).unwrap();

    let id = world.load_image("ui/flag.localized").unwrap();
    assert_eq!(width(&world, id), 4, "its default, as the pack's file names it");
    world.use_localized("ui/flag.localized", Some("ui/flag-ru.png")).unwrap();
    assert_eq!(width(&world, id), 8);
    let _ = std::fs::remove_dir_all(root);
    let _ = std::fs::remove_dir_all(built);
}
