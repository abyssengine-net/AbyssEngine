//! The images a stylesheet names, read as the engine reads an image.

use std::path::{Path, PathBuf};
use std::time::Duration;

use bevy_asset::{AssetServer, Assets, Handle};
use bevy_flair::parser::cssparser::ParserInput;
use bevy_ui::Node;
use bevy_ui::widget::ImageNode;

use super::*;
use crate::import::ImportCompression;
use crate::ui::{UiClasses, UiDocument, UiStyleSheets, show};
use crate::world::{AbyssWorld, WorldSetup};

const FLAG: &str =
    r#"{ "abyssLocalized": 1, "default": "ui/flag.png", "languages": { "ru": "ui/flag-ru.png" } }"#;

const SHEET: &str = ".panel { -bevy-image: url(\"/ui/panel.png\"); }\n\
                     .flag { background-image: url(flag.localized); }\n\
                     .both { background: #102030 \"panel.png\"; }\n";

/// A PNG `size` by `size`, red.
fn png(path: &Path, size: u32) {
    std::fs::create_dir_all(path.parent().unwrap()).unwrap();
    image::RgbaImage::from_pixel(size, size, image::Rgba([255, 0, 0, 255])).save(path).unwrap();
}

/// What an import of the tests is made with: uncompressed, with its mipmaps.
fn settings() -> ImportSettings {
    ImportSettings { compression: ImportCompression::Uncompressed as u32, ..Default::default() }
}

/// A folder of `name`'s with `ui/panel.png` 4 by 4, `ui/flag.png` 4 by 4, `ui/flag-ru.png` 8 by 8,
/// `ui/flag.localized` naming the first flag as its default, and `ui/menu.css` naming them.
fn project(name: &str) -> PathBuf {
    let root =
        std::env::temp_dir().join(format!("abyss-sheet-image-{name}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    let assets = root.join("assets");
    png(&assets.join("ui/panel.png"), 4);
    png(&assets.join("ui/flag.png"), 4);
    png(&assets.join("ui/flag-ru.png"), 8);
    std::fs::write(assets.join("ui/flag.localized"), FLAG).unwrap();
    std::fs::write(assets.join("ui/menu.css"), SHEET).unwrap();
    root
}

/// Shows a document styled by `ui/menu.css` with an element of each class, and gives them.
fn shown(world: &mut AbyssWorld) -> [Entity; 3] {
    world.update_bevy().unwrap();
    let bevy = world.bevy_world_mut();
    let root =
        bevy.spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/menu.css".into()] })).id();
    let mut element =
        |class: &str| bevy.spawn((Node::default(), UiClasses(class.into()), ChildOf(root))).id();
    let elements = [element("panel"), element("flag"), element("both")];
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    elements
}

/// The image `element` draws: the path the asset server holds it by, `/` between its folders as on
/// every platform (Bevy joins a path a sheet names to the sheet's with Windows' own `\` there), and
/// how wide it is and how many levels it has, once it is read.
fn drawn(world: &AbyssWorld, element: Entity) -> Option<(String, u32, u32)> {
    let bevy = world.bevy_world();
    let handle: &Handle<Image> = &bevy.get::<ImageNode>(element)?.image;
    let path = bevy.resource::<AssetServer>().get_path(handle)?.to_string().replace('\\', "/");
    let image = bevy.resource::<Assets<Image>>().get(handle)?;
    Some((path, image.width(), image.texture_descriptor.mip_level_count))
}

/// Runs frames until `done`, or long enough that it never will.
fn until(world: &mut AbyssWorld, what: &str, done: impl Fn(&AbyssWorld) -> bool) {
    let deadline = std::time::Instant::now() + Duration::from_secs(10);
    while std::time::Instant::now() < deadline && !done(world) {
        world.update_bevy().unwrap();
        world.tick();
        std::thread::sleep(Duration::from_millis(2));
    }
    assert!(done(world), "{what} never happened");
}

/// An image a sheet names is named as one the engine reads, but for a part of a file; the path
/// read as nothing is only such a one.
#[test]
fn an_image_a_sheet_names_is_named_as_the_engines() {
    assert_eq!(named("ui/panel.png"), "ui/panel.png.sheet-image");
    assert_eq!(named("models/ship.gltf#Textures/Hull"), "models/ship.gltf#Textures/Hull");
    assert_eq!(image_named("ui/panel.png.sheet-image"), Some("ui/panel.png"));
    assert_eq!(image_named("ui/panel.png"), None);
    assert_eq!(image_named(".sheet-image"), None);
    assert!(reads_as_nothing(Path::new("ui/flag.localized.sheet-image")));
    assert!(!reads_as_nothing(Path::new("ui/flag.localized")));

    for written in ["url(\"ui/panel.png\")", "url(ui/panel.png)", "'ui/panel.png'"] {
        let mut input = ParserInput::new(written);
        let read = image_property(&mut Parser::new(&mut input)).unwrap();
        let PropertyValue::Value(read) = read else {
            panic!("{written} read as {read:?}");
        };
        assert_eq!(
            read.downcast_value::<AssetPathPlaceholder<Image>>().ok(),
            Some(AssetPathPlaceholder::new("ui/panel.png.sheet-image")),
            "{written}"
        );
    }
}

/// A sheet's images in the project's folder are read from their sources, then from their imports
/// once the editor says them, in place; a localized one is its default, then the file the language
/// shows. `-bevy-image`, `background-image` and `background` name them alike.
#[test]
fn a_sheets_images_are_read_as_the_engine_reads_them() {
    let root = project("folder");
    let assets = root.join("assets");
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    let [panel, flag, both] = shown(&mut world);

    until(&mut world, "the images read", |world| {
        [panel, flag, both].iter().all(|&element| drawn(world, element).is_some())
    });
    assert_eq!(drawn(&world, panel), Some(("ui/panel.png.sheet-image".into(), 4, 1)), "its source");
    assert_eq!(drawn(&world, flag), Some(("ui/flag.localized.sheet-image".into(), 4, 1)));
    assert_eq!(
        drawn(&world, both).map(|(path, ..)| path).as_deref(),
        Some("ui/panel.png.sheet-image")
    );
    // The Inspector says the rule's image from the asset root, as a sheet anywhere reads it.
    let handle = world.bevy_world().get::<ImageNode>(flag).unwrap().image.clone();
    let written = crate::ui::rules::written(&PropertyValue::Value(ReflectValue::new(handle)));
    assert_eq!(written, "\"/ui/flag.localized\"");

    let artifact = root.join("cache/panel.ktx2");
    std::fs::create_dir_all(artifact.parent().unwrap()).unwrap();
    crate::texture::import(&assets.join("ui/panel.png"), &settings(), &artifact).unwrap();
    world.use_imported("ui/panel.png", &artifact, settings()).unwrap();
    until(&mut world, "the import read", |world| {
        drawn(world, panel).is_some_and(|(_, width, levels)| width == 4 && levels > 1)
    });

    world.use_localized("ui/flag.localized", Some("ui/flag-ru.png")).unwrap();
    until(&mut world, "the language's file read", |world| {
        drawn(world, flag).is_some_and(|(_, width, levels)| width == 8 && levels == 1)
    });
    // The file it shows imported: read again, as its import.
    let artifact = root.join("cache/flag-ru.ktx2");
    crate::texture::import(&assets.join("ui/flag-ru.png"), &settings(), &artifact).unwrap();
    world.use_imported("ui/flag-ru.png", &artifact, settings()).unwrap();
    until(&mut world, "the language's file read as its import", |world| {
        drawn(world, flag).is_some_and(|(_, width, levels)| width == 8 && levels > 1)
    });
    world.use_localized("ui/flag.localized", None).unwrap();
    until(&mut world, "its default read again", |world| {
        drawn(world, flag).is_some_and(|(_, width, _)| width == 4)
    });
    let _ = std::fs::remove_dir_all(root);
}

/// A built game reads its sheet's images out of its pack, with no file in its folder, as their
/// imports: a localized one its default, then the file the language shows.
#[test]
fn a_built_games_sheet_images_are_read_out_of_its_pack() {
    use crate::asset::index::FileId;
    use crate::pack::{PackWriter, image_entry};

    let built = project("built");
    let assets = built.join("assets");
    let pack = built.join("game.abypack");
    let mut writer = PackWriter::create(&pack, crate::pack::Codec::Lz4).unwrap();
    for (at, path) in [(1u8, "ui/panel.png"), (2, "ui/flag.png"), (3, "ui/flag-ru.png")] {
        let artifact = built.join(format!("{at}.ktx2"));
        crate::texture::import(&assets.join(path), &settings(), &artifact).unwrap();
        let ktx2 = std::fs::read(&artifact).unwrap();
        writer
            .add(
                FileId([at; 16]),
                0,
                EntryKind::Image,
                path,
                &image_entry(settings(), &ktx2).unwrap(),
                &[],
            )
            .unwrap();
    }
    writer
        .add(FileId([4; 16]), 0, EntryKind::Localized, "ui/flag.localized", FLAG.as_bytes(), &[])
        .unwrap();
    writer
        .add(FileId([6; 16]), 0, EntryKind::StyleSheet, "ui/menu.css", SHEET.as_bytes(), &[])
        .unwrap();
    writer.finish().unwrap();

    let empty =
        std::env::temp_dir().join(format!("abyss-sheet-image-empty-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&empty);
    std::fs::create_dir_all(&empty).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(empty.to_str().unwrap()))).unwrap();
    world.mount_pack(&pack).unwrap();
    let [panel, flag, both] = shown(&mut world);

    until(&mut world, "the images read", |world| {
        [panel, flag, both].iter().all(|&element| drawn(world, element).is_some())
    });
    let levels = |world: &AbyssWorld, element| {
        drawn(world, element).map(|(_, width, levels)| (width, levels > 1))
    };
    assert_eq!(levels(&world, panel), Some((4, true)), "its import");
    assert_eq!(levels(&world, flag), Some((4, true)), "its default's import");
    assert_eq!(levels(&world, both), Some((4, true)));

    world.use_localized("ui/flag.localized", Some("ui/flag-ru.png")).unwrap();
    until(&mut world, "the language's file read", |world| levels(world, flag) == Some((8, true)));
    let _ = std::fs::remove_dir_all(empty);
    let _ = std::fs::remove_dir_all(built);
}
