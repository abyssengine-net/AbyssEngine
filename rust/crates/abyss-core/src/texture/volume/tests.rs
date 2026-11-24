//! A 3D texture imported from a grid of slices: each slice where the grid has it, as deep as the
//! grid holds slices, one channel or four; read as a 3D texture and refused where a flat image is
//! wanted, and the other way; and previewed a slice at a time.

use std::path::{Path, PathBuf};

use bevy_image::CompressedImageFormats;
use bevy_render::render_resource::{TextureDimension, TextureFormat};

use crate::error::AbyssError;
use crate::import::{ImportSettings, ImportShape, ImportTextureType};
use crate::texture::{
    ImportedFormat, PreviewChannel, import, is_volume, preview, preview_volume, read, read_volume,
};

/// A folder of its own for one test, empty.
fn folder(name: &str) -> PathBuf {
    let root = std::env::temp_dir().join(format!("abyss-volume-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).expect("a temp directory");
    root
}

/// Settings importing an image as a 3D texture of `columns` by `rows` slices, of `texture_type`.
fn volume(columns: u32, rows: u32, texture_type: ImportTextureType) -> ImportSettings {
    ImportSettings {
        shape: ImportShape::Volume as u32,
        columns,
        rows,
        texture_type: texture_type as u32,
        ..Default::default()
    }
}

/// The gray each slice of a grid is filled with, the slice's number counted in it: slice 0 is 10,
/// slice 7 is 80.
fn gray_of(slice: u32) -> u8 {
    (slice as u8 + 1) * 10
}

/// Writes a grid `columns` by `rows` of slices `side` texels square, each slice its own gray in
/// red, the slice's number times 10 in green, and its texel's column in blue.
fn grid(path: &Path, columns: u32, rows: u32, side: u32) {
    image::RgbImage::from_fn(columns * side, rows * side, |x, y| {
        let slice = (y / side) * columns + x / side;
        image::Rgb([gray_of(slice), slice as u8 * 10, (x % side) as u8])
    })
    .save(path)
    .unwrap();
}

/// Each slice of a grid four across and two down is cut where the grid has it, left to right and
/// then top to bottom, and stacked in that order: a KTX2 file eight slices deep, one level, its
/// texels as the image holds them.
#[test]
fn a_grid_is_stacked_slice_by_slice() {
    let root = folder("grid");
    let source = root.join("smoke.png");
    grid(&source, 4, 2, 2);
    let artifact = root.join("smoke.ktx2");
    let made = import(&source, &volume(4, 2, ImportTextureType::Default), &artifact).unwrap();
    assert_eq!(
        (made.width, made.height, made.depth, made.levels, made.source_width, made.source_height),
        (2, 2, 8, 1, 8, 4)
    );
    assert_eq!(made.format, ImportedFormat::Rgba8Srgb as u32);
    assert_eq!(made.bytes, 2 * 2 * 8 * 4);

    let bytes = std::fs::read(&artifact).unwrap();
    let reader = ktx2::Reader::new(&bytes[..]).unwrap();
    assert_eq!(
        (reader.header().pixel_depth, reader.header().level_count, reader.header().face_count),
        (8, 1, 1)
    );
    let data = reader.levels().next().unwrap().data;
    for slice in 0..8u32 {
        let first = (slice * 2 * 2 * 4) as usize;
        assert_eq!(
            &data[first..first + 8],
            &[gray_of(slice), slice as u8 * 10, 0, 255, gray_of(slice), slice as u8 * 10, 1, 255],
            "slice {slice}'s first row"
        );
    }
}

/// A Single Channel volume keeps its red alone, a byte a texel, as numbers.
#[test]
fn a_single_channel_volume_keeps_its_red() {
    let root = folder("single");
    let source = root.join("density.png");
    grid(&source, 2, 2, 4);
    let artifact = root.join("density.ktx2");
    let made = import(&source, &volume(2, 2, ImportTextureType::SingleChannel), &artifact).unwrap();
    assert_eq!((made.width, made.depth, made.format), (4, 4, ImportedFormat::R8 as u32));

    let bytes = std::fs::read(&artifact).unwrap();
    let reader = ktx2::Reader::new(&bytes[..]).unwrap();
    let data = reader.levels().next().unwrap().data;
    assert_eq!(data.len(), 4 * 4 * 4);
    for slice in 0..4u32 {
        let slice_data = &data[(slice * 16) as usize..((slice + 1) * 16) as usize];
        assert!(slice_data.iter().all(|&red| red == gray_of(slice)), "slice {slice}");
    }
}

/// An image the grid does not divide into whole slices the same size is refused, saying its size
/// and the grid, as is a grid of one slice.
#[test]
fn a_grid_that_does_not_divide_the_image_is_refused() {
    let root = folder("uneven");
    let source = root.join("uneven.png");
    grid(&source, 3, 1, 4);
    let artifact = root.join("uneven.ktx2");
    match import(&source, &volume(5, 1, ImportTextureType::Default), &artifact) {
        Err(AbyssError::InvalidImage(why)) => {
            assert!(why.contains("12×4") && why.contains("5 columns"), "{why}");
        }
        other => panic!("refused, not {other:?}"),
    }
    assert!(!artifact.exists(), "nothing is written");

    // A grid of one slice, said or not, is no 3D texture.
    for (columns, rows) in [(1, 1), (0, 0)] {
        match import(&source, &volume(columns, rows, ImportTextureType::Default), &artifact) {
            Err(AbyssError::InvalidImage(why)) => assert!(why.contains("two slices"), "{why}"),
            other => panic!("refused, not {other:?}"),
        }
    }
}

/// Read back, a volume is a 3D texture as deep as its slices; what reads a flat image refuses it,
/// so a material or a sprite set to draw it is never handed one; and what reads a volume refuses a
/// flat import.
#[test]
fn a_volume_is_read_as_one_and_refused_where_a_flat_image_is() {
    let root = folder("read");
    let source = root.join("mist.png");
    grid(&source, 4, 4, 2);
    let settings = volume(4, 4, ImportTextureType::SingleChannel);
    let artifact = root.join("mist.ktx2");
    import(&source, &settings, &artifact).unwrap();
    let sampler = settings.image().unwrap().sampler();

    let read_back =
        read_volume(&artifact, false, sampler.clone(), CompressedImageFormats::all()).unwrap();
    assert!(is_volume(&read_back));
    assert_eq!(read_back.texture_descriptor.dimension, TextureDimension::D3);
    assert_eq!(read_back.texture_descriptor.format, TextureFormat::R8Unorm);
    assert_eq!(
        (
            read_back.texture_descriptor.size.width,
            read_back.texture_descriptor.size.height,
            read_back.texture_descriptor.size.depth_or_array_layers
        ),
        (2, 2, 16)
    );

    match read(&artifact, false, sampler.clone(), CompressedImageFormats::all()) {
        Err(AbyssError::InvalidImage(why)) => assert!(why.contains("3D texture"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }

    let flat = root.join("flat.ktx2");
    import(&source, &ImportSettings::default(), &flat).unwrap();
    match read_volume(&flat, false, sampler, CompressedImageFormats::all()) {
        Err(AbyssError::InvalidImage(why)) => assert!(why.contains("Texture Shape"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
}

/// A volume's preview is one slice of it, the one asked for; a slice past its depth is refused,
/// and a flat texture has slice 0 alone.
#[test]
fn a_volumes_preview_is_one_slice() {
    let root = folder("preview");
    let source = root.join("cloud.png");
    grid(&source, 4, 2, 2);
    let artifact = root.join("cloud.ktx2");
    import(&source, &volume(4, 2, ImportTextureType::Default), &artifact).unwrap();

    for slice in [0, 3, 7] {
        let shown = preview(&artifact, 0, slice, PreviewChannel::Red, 2).unwrap();
        assert_eq!((shown.width, shown.height), (2, 2));
        assert_eq!(shown.pixels[0], gray_of(slice), "slice {slice}");
    }
    match preview(&artifact, 0, 8, PreviewChannel::Rgb, 2) {
        Err(AbyssError::InvalidImage(why)) => assert!(why.contains("slice 8"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }

    let flat = root.join("flat.ktx2");
    import(&source, &ImportSettings::default(), &flat).unwrap();
    assert!(preview(&flat, 0, 0, PreviewChannel::Rgb, 8).is_ok());
    assert!(preview(&flat, 0, 1, PreviewChannel::Rgb, 8).is_err());
}

/// What makes no 3D texture is refused by the settings themselves: a type whose texels are not as
/// the image holds them, a grid past the most slices across, a shape this build does not name.
#[test]
fn settings_that_make_no_volume_are_refused() {
    let refused = |settings: ImportSettings, said: &str| match settings.image() {
        Err(AbyssError::InvalidImportSettings(why)) => assert!(why.contains(said), "{why}"),
        other => panic!("refused, not {other:?}"),
    };
    for texture_type in
        [ImportTextureType::NormalMap, ImportTextureType::Sprite, ImportTextureType::Cubemap]
    {
        refused(volume(4, 4, texture_type), "Default or Single Channel");
    }
    refused(
        volume(ImportSettings::MOST_SLICES_ACROSS + 1, 1, ImportTextureType::Default),
        "columns",
    );
    refused(volume(2, ImportSettings::MOST_SLICES_ACROSS + 1, ImportTextureType::Default), "rows");
    refused(ImportSettings { shape: 2, ..Default::default() }, "shape");

    let read = volume(8, 0, ImportTextureType::Default).image().unwrap();
    assert_eq!((read.shape, read.columns, read.rows), (ImportShape::Volume, 8, 1), "zero is one");
    let flat = ImportSettings::default().image().unwrap();
    assert_eq!((flat.shape, flat.columns, flat.rows), (ImportShape::Flat, 1, 1));
}

/// Writes a grid of four by four slices four texels square, each slice gray `value_of` says of it.
fn slices(path: &Path, value_of: impl Fn(u32) -> u8) {
    image::GrayImage::from_fn(16, 16, |x, y| image::Luma([value_of((y / 4) * 4 + x / 4)]))
        .save(path)
        .unwrap();
}

/// The red of pixel `x`, `y` of a preview `size` pixels square.
fn red_at(pixels: &[u8], size: usize, x: usize, y: usize) -> u8 {
    pixels[(y * size + x) * 4]
}

/// A volume's preview is a cube of smoke, the size asked for: a full one's middle near white, the
/// ground round it dark; an empty one nowhere bright; and one thick only by its first slice bright
/// through the middle seen from the front, which a turn to its side looks past.
#[test]
fn a_volumes_preview_is_a_cube_of_smoke() {
    let root = folder("cube");
    let single = volume(4, 4, ImportTextureType::SingleChannel);
    let made = |name: &str, value_of: &dyn Fn(u32) -> u8| {
        let source = root.join(format!("{name}.png"));
        slices(&source, value_of);
        let artifact = root.join(format!("{name}.ktx2"));
        import(&source, &single, &artifact).unwrap();
        artifact
    };

    let full = made("full", &|_| 255);
    let shown = preview_volume(&full, PreviewChannel::Rgb, 35.0, 25.0, 32).unwrap();
    assert_eq!((shown.width, shown.height, shown.pixels.len()), (32, 32, 32 * 32 * 4));
    assert!(red_at(&shown.pixels, 32, 16, 16) > 220, "{}", red_at(&shown.pixels, 32, 16, 16));
    assert_eq!(&shown.pixels[..4], &[24, 24, 28, 255], "the ground at a corner");

    let empty = made("empty", &|_| 0);
    let shown = preview_volume(&empty, PreviewChannel::Rgb, 35.0, 25.0, 32).unwrap();
    assert!(shown.pixels.chunks(4).all(|pixel| pixel[0] < 120), "nothing but ground and edges");

    // Thick in its first four slices alone: the quarter of the cube farthest at a yaw of 0.
    let front = made("front", &|slice| if slice < 4 { 255 } else { 0 });
    let ahead = preview_volume(&front, PreviewChannel::Rgb, 0.0, 0.0, 32).unwrap();
    let aside = preview_volume(&front, PreviewChannel::Rgb, 90.0, 0.0, 32).unwrap();
    // A quarter of the cube thick hides about 1 - e^-1 of what is behind it.
    assert!(red_at(&ahead.pixels, 32, 16, 16) > 150, "{}", red_at(&ahead.pixels, 32, 16, 16));
    assert!(red_at(&aside.pixels, 32, 16, 16) < 60, "{}", red_at(&aside.pixels, 32, 16, 16));
}

/// A flat texture has no cube to show, and a preview of no pixels is refused.
#[test]
fn a_flat_textures_cube_is_refused() {
    let root = folder("flat-cube");
    let source = root.join("flat.png");
    slices(&source, |_| 128);
    let artifact = root.join("flat.ktx2");
    import(&source, &ImportSettings::default(), &artifact).unwrap();
    match preview_volume(&artifact, PreviewChannel::Rgb, 0.0, 0.0, 16) {
        Err(AbyssError::InvalidImage(why)) => assert!(why.contains("not a 3D texture"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }

    let volume_at = root.join("volume.ktx2");
    import(&source, &volume(4, 4, ImportTextureType::SingleChannel), &volume_at).unwrap();
    assert!(preview_volume(&volume_at, PreviewChannel::Rgb, 0.0, 0.0, 0).is_err());
}
