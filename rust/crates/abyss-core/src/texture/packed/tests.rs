//! A packed texture: each channel read from the channel of an image it names, gray as luma, turned
//! over where it says, or its number; images of other sizes stretched to the largest; numbers alone
//! one block; channels not said right refused; and imported as numbers, a file of its own refused.

use std::path::{Path, PathBuf};

use image::{GrayImage, Luma, Rgba, RgbaImage};

use super::{ChannelSource, NUMBERS_SIDE, PackedChannel, channels, image};
use crate::error::AbyssError;
use crate::import::{ImportColor, ImportCompression, ImportSettings, ImportTarget};
use crate::texture::{
    ImportedFormat, PreviewChannel, import, import_packed_for, is_made, is_packed, preview, source,
};

/// A folder of its own for one test, empty.
fn folder(name: &str) -> PathBuf {
    let root = std::env::temp_dir().join(format!("abyss-packed-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).expect("a temp directory");
    root
}

/// A gray image `name` in `root`, every texel `value`.
fn gray(root: &Path, name: &str, size: (u32, u32), value: u8) -> PathBuf {
    let path = root.join(format!("{name}.png"));
    GrayImage::from_pixel(size.0, size.1, Luma([value])).save(&path).unwrap();
    path
}

/// A channel read from `file` as `from`.
fn read(file: &Path, from: ChannelSource) -> PackedChannel {
    PackedChannel { file: Some(file.to_owned()), from, invert: false, value: 1.0 }
}

/// A channel holding `value`.
fn number(value: f32) -> PackedChannel {
    PackedChannel { file: None, from: ChannelSource::Gray, invert: false, value }
}

/// Each texel of `made` the same, as a byte a channel.
fn texel(made: &image::Rgba32FImage) -> [u8; 4] {
    let first = made.get_pixel(0, 0).0.map(|value| (value * 255.0).round() as u8);
    assert!(
        made.pixels().all(|each| each.0.map(|value| (value * 255.0).round() as u8) == first),
        "every texel alike"
    );
    first
}

/// A roughness map and a metallic map, each gray, packed as a standard material reads them:
/// roughness in green, metallic in blue, the rest their numbers.
#[test]
fn two_gray_maps_pack_into_green_and_blue() {
    let root = folder("maps");
    let roughness = gray(&root, "roughness", (8, 8), 150);
    let metallic = gray(&root, "metallic", (8, 8), 255);
    let made = image(
        &[
            number(1.0),
            read(&roughness, ChannelSource::Gray),
            read(&metallic, ChannelSource::Gray),
            number(0.5),
        ],
        &root.join("road.texture"),
    )
    .unwrap();

    assert_eq!(made.dimensions(), (8, 8));
    assert_eq!(texel(&made), [255, 150, 255, 128]);
}

/// A channel reads the one of its image it names, alpha included; gray is the image's luma; and
/// one turned over reads one less it, as smoothness read as roughness.
#[test]
fn a_channel_reads_the_one_it_names() {
    let root = folder("names");
    let file = root.join("mask.png");
    RgbaImage::from_pixel(4, 4, Rgba([200, 100, 50, 60])).save(&file).unwrap();
    let name = root.join("mask.texture");

    let each = image(
        &[
            read(&file, ChannelSource::Alpha),
            read(&file, ChannelSource::Blue),
            read(&file, ChannelSource::Green),
            read(&file, ChannelSource::Red),
        ],
        &name,
    )
    .unwrap();
    assert_eq!(texel(&each), [60, 50, 100, 200]);

    let smoothness = PackedChannel { invert: true, ..read(&file, ChannelSource::Alpha) };
    let luma = (0.2126 * 200.0 + 0.7152 * 100.0 + 0.0722 * 50.0_f32).round() as u8;
    let turned =
        image(&[read(&file, ChannelSource::Gray), smoothness, number(0.0), number(1.0)], &name)
            .unwrap();
    assert_eq!(texel(&turned), [luma, 255 - 60, 0, 255]);
}

/// Images of different sizes make one as wide and as tall as the largest of them, a smaller one
/// stretched over it.
#[test]
fn a_smaller_image_is_stretched_to_the_largest() {
    let root = folder("sizes");
    let wide = gray(&root, "wide", (16, 4), 40);
    let tall = gray(&root, "tall", (2, 8), 220);
    let made = image(
        &[
            read(&wide, ChannelSource::Gray),
            read(&tall, ChannelSource::Gray),
            number(0.0),
            number(1.0),
        ],
        &root.join("both.texture"),
    )
    .unwrap();

    assert_eq!(made.dimensions(), (16, 8));
    assert_eq!(texel(&made), [40, 220, 0, 255]);
}

/// A packed texture of numbers alone is one block of them, four texels square.
#[test]
fn numbers_alone_make_one_block() {
    let made =
        image(&[number(1.0), number(0.25), number(0.0), number(1.0)], Path::new("plain.texture"))
            .unwrap();
    assert_eq!(made.dimensions(), (NUMBERS_SIDE, NUMBERS_SIDE));
    assert_eq!(texel(&made), [255, 64, 0, 255]);
}

/// Channels said wrong are refused, naming the texture and why: not four of them, a value outside 0
/// to 1, a word it does not know; and an image that cannot be read is refused naming it too.
#[test]
fn channels_not_said_right_are_refused() {
    let name = Path::new("odd.texture");
    let refused = |json: &str, wanted: &str| match channels(json, name) {
        Err(AbyssError::InvalidImage(why)) => {
            assert!(why.contains("odd.texture") && why.contains(wanted), "{why}");
        }
        other => panic!("{json} refused, not {other:?}"),
    };
    refused(r#"[{}, {}, {}]"#, "4 channels");
    refused(r#"[{}, {"value": 2}, {}, {}]"#, "from 0 to 1");
    refused(r#"[{}, {"from": "purple"}, {}, {}]"#, "not said right");
    refused(r#"[{}, {"colour": 1}, {}, {}]"#, "not said right");

    let said =
        channels(r#"[{}, {"file": "a.png", "from": "alpha", "invert": true}, {}, {}]"#, name)
            .unwrap();
    assert_eq!(said[0], number(1.0));
    assert_eq!(
        said[1],
        PackedChannel { invert: true, ..read(Path::new("a.png"), ChannelSource::Alpha) }
    );

    let root = folder("missing");
    let gone = root.join("gone.png");
    match image(&[read(&gone, ChannelSource::Gray), number(1.0), number(1.0), number(1.0)], name) {
        Err(AbyssError::InvalidImage(why)) => assert!(why.contains("gone.png"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
}

/// A packed texture is imported as numbers, mipmaps and all, its texels what its channels make; its
/// file alone is no image, to import or to show, which the registry never asks Bevy's loader for.
#[test]
fn a_packed_texture_is_imported_as_its_channels_make() {
    let root = folder("import");
    let roughness = gray(&root, "roughness", (16, 16), 100);
    let json = format!(
        r#"[{{}}, {{"file": {}}}, {{"value": 0}}, {{}}]"#,
        serde_json::to_string(&roughness).unwrap()
    );
    let name = root.join("road.texture");
    std::fs::write(&name, "{}").unwrap();
    let numbers = ImportSettings {
        color: ImportColor::Linear as u32,
        compression: ImportCompression::Uncompressed as u32,
        ..Default::default()
    };
    let artifact = root.join("road.ktx2");

    let made =
        import_packed_for(&json, &name, &numbers, &ImportTarget::DESKTOP, &artifact).unwrap();
    assert_eq!(
        (made.width, made.height, made.levels, made.format),
        (16, 16, 5, ImportedFormat::Rgba8 as u32)
    );
    let shown = preview(&artifact, 0, 0, PreviewChannel::Rgb, 16).unwrap();
    assert!(shown.pixels.chunks(4).all(|texel| texel[..3] == [255, 100, 0]), "numbers as stored");

    for refused in [import(&name, &numbers, &root.join("alone.ktx2")).err(), source(&name, 8).err()]
    {
        match refused {
            Some(AbyssError::InvalidImage(why)) => assert!(why.contains("channels"), "{why}"),
            other => panic!("its file alone refused, not {other:?}"),
        }
    }
    assert!(
        is_packed("road/Road.TEXTURE") && is_made("road/Road.texture") && is_made("mist.noise")
    );
    assert!(!is_made("road/Road.png"));
}

/// A packed texture's picture, as the Project panel shows its tile, is what its channels make, its
/// numbers as stored, made smaller to fit as an image's is, with its own size; a picture of no size,
/// and channels not said right, are refused.
#[test]
fn a_packed_textures_picture_is_what_its_channels_make() {
    let root = folder("picture");
    let roughness = gray(&root, "roughness", (32, 16), 100);
    let json = format!(
        r#"[{{}}, {{"file": {}}}, {{"value": 0}}, {{}}]"#,
        serde_json::to_string(&roughness).unwrap()
    );
    let name = root.join("road.texture");

    let shown = crate::texture::packed_source(&json, &name, 8).unwrap();
    assert_eq!(
        (shown.width, shown.height, shown.source_width, shown.source_height),
        (8, 4, 32, 16)
    );
    assert!(shown.pixels.chunks(4).all(|texel| texel == [255, 100, 0, 255]), "numbers as stored");

    assert!(crate::texture::packed_source(&json, &name, 0).is_err());
    assert!(crate::texture::packed_source("[]", &name, 8).is_err());
}
